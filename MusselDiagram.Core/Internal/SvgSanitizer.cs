namespace MusselDiagram.Internal;

using System.Buffers;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

internal sealed record SanitizedSvg(string Body, double Width, double Height, IReadOnlyList<string> Removed, IReadOnlyList<string> RejectedUrls);

internal sealed record IconContent(string Body, double Width, double Height);

internal static partial class SvgSanitizer
{
    public const int MaxFileLength = 4 * 1024 * 1024;

    private const int MaxDepth = 256;

    private const int MaxAddedElements = 10_000;

    private static readonly XNamespace XLink = "http://www.w3.org/1999/xlink";

    private static readonly object Marker = new();

    private static readonly ConditionalWeakTable<DiagramIcon, object> Imported = [];

    private static readonly ConditionalWeakTable<DiagramIcon, StrongBox<string>> Cleaned = [];

    private static readonly ConditionalWeakTable<DiagramIcon, StrongBox<string>> CleanedDark = [];

    private static readonly HashSet<string> AllowedElements = new(StringComparer.Ordinal)
    {
        "svg", "g", "defs", "symbol", "use", "path", "rect", "circle", "ellipse", "line", "polyline", "polygon", "text", "tspan",
        "linearGradient", "radialGradient", "stop", "clipPath", "mask", "pattern",
        "filter", "feBlend", "feColorMatrix", "feComposite", "feFlood", "feGaussianBlur", "feMerge", "feMergeNode", "feOffset"
    };

    private static readonly HashSet<string> SilentElements = new(StringComparer.Ordinal) { "title", "desc", "metadata" };

    private static readonly HashSet<string> AllowedAttributes = new(StringComparer.Ordinal)
    {
        "id", "x", "y", "x1", "y1", "x2", "y2", "cx", "cy", "r", "rx", "ry", "fx", "fy", "fr", "width", "height", "d", "points", "transform", "viewBox",
        "preserveAspectRatio", "offset", "gradientUnits", "gradientTransform", "spreadMethod", "patternUnits", "patternContentUnits", "patternTransform",
        "clipPathUnits", "maskUnits", "maskContentUnits", "filterUnits", "primitiveUnits", "stdDeviation", "dx", "dy", "in", "in2", "result", "mode",
        "operator", "values", "type", "k1", "k2", "k3", "k4", "flood-color", "flood-opacity", "fill", "fill-opacity", "fill-rule", "stroke", "stroke-width",
        "stroke-linecap", "stroke-linejoin", "stroke-miterlimit", "stroke-dasharray", "stroke-dashoffset", "stroke-opacity", "opacity", "stop-color",
        "stop-opacity", "clip-path", "clip-rule", "mask", "filter", "color", "display", "visibility", "font-family", "font-size", "font-weight", "font-style",
        "text-anchor", "dominant-baseline", "letter-spacing", "vector-effect", "shape-rendering", "paint-order", "transform-origin", "style", "href"
    };

    private static readonly HashSet<string> RootOnlyAttributes = new(StringComparer.Ordinal) { "viewBox", "width", "height", "x", "y", "id" };

    private static readonly string[] ForbiddenStyle = ["expression", "javascript:", "@import", "behavior", "-moz-binding"];

    private static readonly SearchValues<string> HiddenUrls = SearchValues.Create(["\\", "image-set(", "image(", "src("], StringComparison.OrdinalIgnoreCase);

    public static SanitizedSvg? FromFile(string text, string idPrefix)
    {
        if (Parse(text) is not { } root)
        {
            return null;
        }

        var (width, height, minX, minY) = SizeOf(root);
        var sanitized = Sanitize(root, idPrefix);
        var body = (minX == 0) && (minY == 0) ? sanitized.Body : $"<g transform=\"translate({Number(-minX)},{Number(-minY)})\">{sanitized.Body}</g>";
        return sanitized with { Body = body, Width = width, Height = height };
    }

    public static string Body(DiagramIconSet set, DiagramIcon icon) =>
        Imported.TryGetValue(icon, out _)
            ? icon.Body
            : Cleaned.GetValue(icon, x => new StrongBox<string>(FromBody(x.Body, IdPrefix(set.Prefix, x.Id), x.Width, x.Height)?.Body ?? string.Empty)).Value!;

    public static IconContent Content(DiagramIconSet set, DiagramIcon icon) => new(Body(set, icon), icon.Width, icon.Height);

    public static IconContent? DarkContent(DiagramIconSet set, DiagramIcon icon) => icon.DarkBody is not { } body
        ? null
        : new IconContent(
            Imported.TryGetValue(icon, out _)
                ? body
                : CleanedDark.GetValue(icon, x => new StrongBox<string>(FromBody(x.DarkBody!, IdPrefix(set.Prefix, $"{x.Id}-dark"), x.Width, x.Height)?.Body ?? string.Empty)).Value!,
            icon.Width,
            icon.Height);

    public static async Task<IconContent?> LoadDarkAsync(DiagramIconSet set, DiagramIcon icon, CancellationToken cancellationToken)
    {
        var read = ReadAsync(icon.DarkLoad, cancellationToken);
        await ((Task)read).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (!read.IsCompletedSuccessfully || (await read.ConfigureAwait(false) is not { Length: <= MaxFileLength } text))
        {
            return null;
        }

        return FromFile(text, IdPrefix(set.Prefix, $"{icon.Id}-dark")) is { } svg ? new IconContent(svg.Body, svg.Width, svg.Height) : null;
    }

    public static async Task<IconContent?> LoadAsync(DiagramIconSet set, DiagramIcon icon, CancellationToken cancellationToken)
    {
        var read = ReadAsync(icon.Load, cancellationToken);
        await ((Task)read).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (!read.IsCompletedSuccessfully || (await read.ConfigureAwait(false) is not { Length: <= MaxFileLength } text))
        {
            return null;
        }

        return FromFile(text, IdPrefix(set.Prefix, icon.Id)) is { } svg ? new IconContent(svg.Body, svg.Width, svg.Height) : null;
    }

    public static IconContent? DarkFallback(DiagramIconSet set, DiagramIcon icon, IconContent light) =>
        FromBody(light.Body, IdPrefix(set.Prefix, $"{icon.Id}-dark"), light.Width, light.Height) is { } svg ? new IconContent(svg.Body, svg.Width, svg.Height) : null;

    public static string IdPrefix(string prefix, string id) => $"{SafeId(prefix)}-{SafeId(id)}-";

    public static DiagramIcon MarkImported(DiagramIcon icon)
    {
        Imported.AddOrUpdate(icon, Marker);
        return icon;
    }

    public static SanitizedSvg? FromBody(string body, string idPrefix, double width, double height)
    {
        if (Parse($"<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\">{body}</svg>") is not { } root)
        {
            return null;
        }

        return Sanitize(root, idPrefix) with { Width = width, Height = height };
    }

    public static string Number(double value) => value.ToString(CultureInfo.InvariantCulture);

    public static string SafeId(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            if (Char.IsAsciiLetterOrDigit(c))
            {
                builder.Append(c);
            }
            else
            {
                builder.Append("_x").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture)).Append('_');
            }
        }

        return builder.ToString();
    }

    private static async Task<string?> ReadAsync(Func<CancellationToken, Task<string?>>? load, CancellationToken cancellationToken) =>
        load is null ? null : await load(cancellationToken).ConfigureAwait(false);

    private static XElement? Parse(string text)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
        try
        {
            using var reader = XmlReader.Create(new StringReader(text), settings);
            using var shallow = new ShallowReader(reader, MaxDepth);
            var root = XElement.Load(shallow);
            return String.Equals(root.Name.LocalName, "svg", StringComparison.Ordinal) ? root : null;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static (double Width, double Height, double MinX, double MinY) SizeOf(XElement root)
    {
        if (root.Attribute("viewBox")?.Value is { } viewBox)
        {
            var parts = viewBox.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
            if ((parts.Length == 4) &&
                Double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var minX) &&
                Double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var minY) &&
                Double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var width) &&
                Double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var height) &&
                Double.IsFinite(minX) && Double.IsFinite(minY) && Double.IsFinite(width) && Double.IsFinite(height) &&
                (width > 0) && (height > 0))
            {
                return (width, height, minX, minY);
            }
        }

        return (Length(root.Attribute("width")?.Value) ?? 24, Length(root.Attribute("height")?.Value) ?? 24, 0, 0);
    }

    private static double? Length(string? value)
    {
        if (value is null)
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.EndsWith("px", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[..^2];
        }

        return Double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) && Double.IsFinite(result) && (result > 0) ? result : null;
    }

    private static SanitizedSvg Sanitize(XElement root, string idPrefix)
    {
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var element in root.Descendants())
        {
            if (element.Attribute("id")?.Value is { Length: > 0 } id)
            {
                ids[id] = idPrefix + SafeId(id);
            }
        }

        var targets = WrittenTargets(root, []);
        var references = ReferencesOf(root, ids);
        var limit = CountWithoutUses(root) + MaxAddedElements;
        var cut = new Cut([], []);
        if (ExpandsTooFar(root, targets, references, cut, limit))
        {
            cut = Nested(root, targets, references);
            if (ExpandsTooFar(root, WrittenTargets(root, cut.Uses), references, cut, limit))
            {
                cut = new Cut([.. root.Descendants().Where(IsUse)], [.. references.SelectMany(static x => x.Value.Select(y => (x.Key, y.Name, y.InStyle)))]);
            }
        }

        var removed = new List<string>();
        var rejected = new List<string>();
        var builder = new StringBuilder("<g");
        WriteAttributes(root, builder, ids, cut, removed, rejected, RootOnlyAttributes);
        var wrapped = builder.Length > 2;
        if (wrapped)
        {
            builder.Append('>');
        }
        else
        {
            builder.Clear();
        }

        foreach (var child in root.Elements())
        {
            Write(child, 1, builder, ids, cut, removed, rejected);
        }

        if (wrapped)
        {
            builder.Append("</g>");
        }

        return new SanitizedSvg(builder.ToString(), 0, 0, removed, rejected);
    }

    private static IEnumerable<XElement> WrittenElements(XElement root, HashSet<XElement> cut)
    {
        var stack = new Stack<(XElement Element, int Depth)>();
        foreach (var child in root.Elements().Reverse())
        {
            stack.Push((child, 1));
        }

        while (stack.TryPop(out var item))
        {
            var (element, depth) = item;
            if ((depth > MaxDepth) || !InSvgNamespace(element) || !AllowedElements.Contains(element.Name.LocalName) || cut.Contains(element))
            {
                continue;
            }

            yield return element;
            foreach (var child in element.Elements().Reverse())
            {
                stack.Push((child, depth + 1));
            }
        }
    }

    private static Dictionary<string, XElement> WrittenTargets(XElement root, HashSet<XElement> cut)
    {
        var targets = new Dictionary<string, XElement>(StringComparer.Ordinal);
        foreach (var element in WrittenElements(root, cut))
        {
            if (element.Attribute("id")?.Value is { Length: > 0 } id)
            {
                targets.TryAdd(id, element);
            }
        }

        return targets;
    }

    private static Dictionary<XElement, List<Reference>> ReferencesOf(XElement root, Dictionary<string, string> ids)
    {
        var references = new Dictionary<XElement, List<Reference>>();
        foreach (var element in WrittenElements(root, []).Prepend(root))
        {
            var found = new List<Reference>();
            foreach (var attribute in element.Attributes())
            {
                if (attribute.IsNamespaceDeclaration || (AttributeNameOf(attribute) is not { } name) || !AllowedAttributes.Contains(name) || (name is "id" or "href"))
                {
                    continue;
                }

                if (!String.Equals(name, "style", StringComparison.Ordinal))
                {
                    if (!attribute.Value.AsSpan().ContainsAny(HiddenUrls) && (KeptUrls(attribute.Value, ids) is { Count: > 0 } urls))
                    {
                        found.Add(new Reference(name, false, urls));
                    }

                    continue;
                }

                foreach (var part in Declarations(attribute.Value))
                {
                    var declaration = part.Trim();
                    if (!ForbiddenStyle.Any(x => declaration.Contains(x, StringComparison.OrdinalIgnoreCase)) && !declaration.AsSpan().ContainsAny(HiddenUrls) && (KeptUrls(declaration, ids) is { Count: > 0 } urls))
                    {
                        found.Add(new Reference(PropertyOf(declaration), true, urls));
                    }
                }
            }

            if (found.Count > 0)
            {
                references[element] = found;
            }
        }

        return references;
    }

    private static List<string>? KeptUrls(string value, Dictionary<string, string> ids)
    {
        var found = new List<string>();
        foreach (Match match in UrlPattern().Matches(value))
        {
            if ((match.Groups[1].Value.Trim().Trim('\'', '"') is not ['#', .. var id]) || !ids.ContainsKey(id))
            {
                return null;
            }

            found.Add(id);
        }

        return UrlStart().Count(value) == found.Count ? found : null;
    }

    private static string PropertyOf(string declaration) => declaration.IndexOf(':', StringComparison.Ordinal) is var colon and > 0 ? declaration[..colon].Trim() : declaration;

    private static string? AttributeNameOf(XAttribute attribute) =>
        attribute.Name.Namespace == XLink ? attribute.Name.LocalName : attribute.Name.Namespace == XNamespace.None ? attribute.Name.LocalName : null;

    private static int CountWithoutUses(XElement root)
    {
        var count = 0;
        var stack = new Stack<XElement>();
        stack.Push(root);
        while (stack.TryPop(out var element))
        {
            if (IsUse(element))
            {
                continue;
            }

            count++;
            foreach (var child in element.Elements())
            {
                stack.Push(child);
            }
        }

        return count;
    }

    private static bool ExpandsTooFar(XElement root, Dictionary<string, XElement> targets, Dictionary<XElement, List<Reference>> references, Cut cut, int limit)
    {
        var counts = new Dictionary<XElement, int>();
        var stack = new Stack<XElement>();
        stack.Push(root);
        while (stack.TryPeek(out var element))
        {
            if (counts.TryAdd(element, -1))
            {
                foreach (var dependency in DependenciesOf(element, targets, references, cut))
                {
                    if (!counts.ContainsKey(dependency))
                    {
                        stack.Push(dependency);
                    }
                }

                continue;
            }

            stack.Pop();
            if (counts[element] >= 0)
            {
                continue;
            }

            var count = 1;
            foreach (var dependency in DependenciesOf(element, targets, references, cut))
            {
                var expanded = counts[dependency];
                count += expanded < 0 ? limit + 1 : expanded;
                if (count > limit)
                {
                    return true;
                }
            }

            counts[element] = count;
        }

        return false;
    }

    private static List<XElement> DependenciesOf(XElement element, Dictionary<string, XElement> targets, Dictionary<XElement, List<Reference>> references, Cut cut)
    {
        var dependencies = element.Elements().Where(x => !cut.Uses.Contains(x)).ToList();
        if ((TargetOf(element, targets) is { } target) && !cut.Uses.Contains(target))
        {
            dependencies.Add(target);
        }

        foreach (var reference in references.GetValueOrDefault(element) ?? [])
        {
            if (!cut.References.Contains((element, reference.Name, reference.InStyle)))
            {
                dependencies.AddRange(reference.Ids.Select(targets.GetValueOrDefault).OfType<XElement>().Where(x => !cut.Uses.Contains(x)));
            }
        }

        return dependencies;
    }

    private static Cut Nested(XElement root, Dictionary<string, XElement> targets, Dictionary<XElement, List<Reference>> references)
    {
        var holding = new HashSet<XElement>();
        foreach (var start in root.Descendants().Where(IsUse).Concat(references.Keys))
        {
            var element = start;
            while ((element is not null) && holding.Add(element))
            {
                element = element.Parent;
            }
        }

        return new Cut(
            [.. root.Descendants().Where(x => (TargetOf(x, targets) is { } target) && holding.Contains(target))],
            [.. references.SelectMany(x => x.Value.Where(y => y.Ids.Any(id => targets.TryGetValue(id, out var target) && holding.Contains(target))).Select(y => (x.Key, y.Name, y.InStyle)))]);
    }

    private static XElement? TargetOf(XElement element, Dictionary<string, XElement> targets) =>
        IsUse(element) &&
        ((element.Attribute("href") ?? element.Attribute(XLink + "href"))?.Value is ['#', .. var id]) &&
        targets.TryGetValue(id, out var target)
            ? target
            : null;

    private static bool IsUse(XElement element) => String.Equals(element.Name.LocalName, "use", StringComparison.Ordinal);

    private static bool InSvgNamespace(XElement element) =>
        (element.Name.Namespace == XNamespace.None) || (element.Name.Namespace == (XNamespace)"http://www.w3.org/2000/svg");

    private static void Write(XElement element, int depth, StringBuilder builder, Dictionary<string, string> ids, Cut cut, List<string> removed, List<string> rejected)
    {
        var name = element.Name.LocalName;
        if ((depth > MaxDepth) || !InSvgNamespace(element))
        {
            removed.Add(name);
            return;
        }

        if (!AllowedElements.Contains(name))
        {
            if (!SilentElements.Contains(name))
            {
                removed.Add(name);
            }

            return;
        }

        if (cut.Uses.Contains(element))
        {
            removed.Add(name);
            return;
        }

        builder.Append('<').Append(name);
        WriteAttributes(element, builder, ids, cut, removed, rejected, null);
        var children = element.Nodes().ToList();
        if (children.Count == 0)
        {
            builder.Append("/>");
            return;
        }

        builder.Append('>');
        foreach (var node in children)
        {
            switch (node)
            {
                case XElement child:
                    Write(child, depth + 1, builder, ids, cut, removed, rejected);
                    break;
                case XText text when name is "text" or "tspan":
                    builder.Append(Escape(text.Value));
                    break;
            }
        }

        builder.Append("</").Append(name).Append('>');
    }

    private static void WriteAttributes(XElement element, StringBuilder builder, Dictionary<string, string> ids, Cut cut, List<string> removed, List<string> rejected, HashSet<string>? skipped)
    {
        foreach (var attribute in element.Attributes())
        {
            if (attribute.IsNamespaceDeclaration)
            {
                continue;
            }

            var attributeName = AttributeNameOf(attribute);
            if ((attributeName is null) || !AllowedAttributes.Contains(attributeName))
            {
                if (attribute.Name.LocalName.StartsWith("on", StringComparison.OrdinalIgnoreCase))
                {
                    removed.Add(attribute.Name.LocalName);
                }

                continue;
            }

            if ((skipped is not null) && skipped.Contains(attributeName))
            {
                continue;
            }

            if ((attribute.Name.Namespace == XLink) && String.Equals(attributeName, "href", StringComparison.Ordinal) && (element.Attribute("href") is not null))
            {
                continue;
            }

            if (cut.References.Contains((element, attributeName, false)))
            {
                removed.Add(attributeName);
                continue;
            }

            var cleaned = String.Equals(attributeName, "style", StringComparison.Ordinal) ? CleanStyle(element, attribute.Value, ids, cut, removed, rejected) : Clean(attributeName, attribute.Value, ids, rejected);
            if (cleaned is { } value)
            {
                builder.Append(' ').Append(attributeName).Append("=\"").Append(Escape(value)).Append('"');
            }
        }
    }

    private static string? Clean(string name, string value, Dictionary<string, string> ids, List<string> rejected)
    {
        switch (name)
        {
            case "id":
                return ids.GetValueOrDefault(value, value);
            case "href":
#if NET11_0_OR_GREATER
                if (value.StartsWith('#', StringComparison.Ordinal) && ids.TryGetValue(value[1..], out var target))
#else
                if (value.StartsWith('#') && ids.TryGetValue(value[1..], out var target))
#endif
                {
                    return "#" + target;
                }

                rejected.Add(value);
                return null;
        }

        if (value.AsSpan().ContainsAny(HiddenUrls))
        {
            rejected.Add(value);
            return null;
        }

        var cleaned = CleanUrls(value, ids, rejected, out var ok);
        return ok ? cleaned : null;
    }

    private static string? CleanStyle(XElement element, string value, Dictionary<string, string> ids, Cut cut, List<string> removed, List<string> rejected)
    {
        var kept = new List<string>();
        foreach (var part in Declarations(value))
        {
            var declaration = part.Trim();
            if (declaration.Length == 0)
            {
                continue;
            }

            if (ForbiddenStyle.Any(x => declaration.Contains(x, StringComparison.OrdinalIgnoreCase)) || declaration.AsSpan().ContainsAny(HiddenUrls))
            {
                rejected.Add(declaration);
                continue;
            }

            if (cut.References.Contains((element, PropertyOf(declaration), true)))
            {
                removed.Add(PropertyOf(declaration));
                continue;
            }

            var cleaned = CleanUrls(declaration, ids, rejected, out var ok);
            if (ok)
            {
                kept.Add(cleaned);
            }
        }

        return kept.Count == 0 ? null : String.Join(';', kept);
    }

    private static IEnumerable<string> Declarations(string value)
    {
        var (start, depth, quote) = (0, 0, '\0');
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (quote != '\0')
            {
                quote = c == quote ? '\0' : quote;
            }
            else if (c is '\'' or '"')
            {
                quote = c;
            }
            else if (c == '(')
            {
                depth++;
            }
            else if ((c == ')') && (depth > 0))
            {
                depth--;
            }
            else if ((c == ';') && (depth == 0))
            {
                yield return value[start..i];
                start = i + 1;
            }
        }

        yield return value[start..];
    }

    private static string CleanUrls(string value, Dictionary<string, string> ids, List<string> rejected, out bool ok)
    {
        var valid = true;
        var matched = 0;
        var result = UrlPattern().Replace(value, match =>
        {
            matched++;
            var target = match.Groups[1].Value.Trim().Trim('\'', '"');
#if NET11_0_OR_GREATER
            if (target.StartsWith('#', StringComparison.Ordinal) && ids.TryGetValue(target[1..], out var id))
#else
            if (target.StartsWith('#') && ids.TryGetValue(target[1..], out var id))
#endif
            {
                return $"url(#{id})";
            }

            rejected.Add(target);
            valid = false;
            return match.Value;
        });
        if (valid && (UrlStart().Count(value) != matched))
        {
            rejected.Add(value);
            valid = false;
        }

        ok = valid;
        return result;
    }

    private static string Escape(string value) =>
        value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal);

    [GeneratedRegex(@"url\(([^)]*)\)", RegexOptions.IgnoreCase)]
    private static partial Regex UrlPattern();

    [GeneratedRegex(@"url\(", RegexOptions.IgnoreCase)]
    private static partial Regex UrlStart();

    private sealed record Reference(string Name, bool InStyle, List<string> Ids);

    private sealed record Cut(HashSet<XElement> Uses, HashSet<(XElement Element, string Name, bool InStyle)> References);

    private sealed class ShallowReader(XmlReader inner, int maxDepth) : XmlReader
    {
        private bool skipping;

        public override int AttributeCount => inner.AttributeCount;

        public override string BaseURI => inner.BaseURI;

        public override int Depth => inner.Depth;

        public override bool EOF => inner.EOF;

        public override bool IsEmptyElement => skipping || inner.IsEmptyElement;

        public override string LocalName => inner.LocalName;

        public override string NamespaceURI => inner.NamespaceURI;

        public override XmlNameTable NameTable => inner.NameTable;

        public override XmlNodeType NodeType => inner.NodeType;

        public override string Prefix => inner.Prefix;

        public override ReadState ReadState => inner.ReadState;

        public override string Value => inner.Value;

        public override string GetAttribute(int i) => inner.GetAttribute(i);

        public override string? GetAttribute(string name) => inner.GetAttribute(name);

        // ReSharper disable once InconsistentNaming
        public override string? GetAttribute(string name, string? namespaceURI) => inner.GetAttribute(name, namespaceURI);

        public override string? LookupNamespace(string prefix) => inner.LookupNamespace(prefix);

        public override bool MoveToAttribute(string name) => inner.MoveToAttribute(name);

        public override bool MoveToAttribute(string name, string? ns) => inner.MoveToAttribute(name, ns);

        public override bool MoveToElement() => inner.MoveToElement();

        public override bool MoveToFirstAttribute() => inner.MoveToFirstAttribute();

        public override bool MoveToNextAttribute() => inner.MoveToNextAttribute();

        public override bool ReadAttributeValue() => inner.ReadAttributeValue();

        public override void ResolveEntity() => inner.ResolveEntity();

        public override bool Read()
        {
            if (skipping)
            {
                skipping = false;
                inner.Skip();
            }
            else if (!inner.Read())
            {
                return false;
            }

            skipping = (inner.NodeType == XmlNodeType.Element) && (inner.Depth > maxDepth) && !inner.IsEmptyElement;
            return !inner.EOF;
        }
    }
}
