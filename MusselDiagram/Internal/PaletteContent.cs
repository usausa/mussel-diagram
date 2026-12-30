namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal sealed class PaletteContent
{
    private PaletteContent(string id, ClipboardContent? content, ImmutableArray<string> missingTypes)
    {
        Content = content;
        MissingTypes = missingTypes;
        Script = content is null ? null : ScriptOf(id, content);
    }

    public ClipboardContent? Content { get; }

    public ImmutableArray<string> MissingTypes { get; }

    public ScriptPaletteItem? Script { get; }

    public DiagramSnapshot? Snapshot => Content is null ? null : field ??= SnapshotOf(Content.Elements, Content.Index);

    public static PaletteContent Of(DiagramPaletteItem item, SchemaIndex index)
    {
        try
        {
            var elements = ElementRenames.Rename(item.Elements, index);
            ImmutableArray<string> missing = [.. elements.Where(x => index.FindType(x) is null).Select(static x => x.Type).Distinct(StringComparer.Ordinal)];
            return new PaletteContent(item.Id, missing.IsEmpty ? Clipboard.FromElements(elements, index) : null, missing);
        }
        catch (DiagramException)
        {
            return new PaletteContent(item.Id, null, []);
        }
    }

    public static DiagramSnapshot SnapshotOf(ImmutableArray<DiagramElement> elements, SchemaIndex index)
    {
        var editor = new SnapshotEditor(DiagramSnapshot.Empty, index) { SkipAppRouter = true };
        foreach (var element in elements.Where(static x => x is not DiagramLink))
        {
            editor.Add(element);
        }

        editor.Complete();
        foreach (var link in elements.OfType<DiagramLink>())
        {
            editor.AddWithRoute(link);
        }

        editor.Complete();
        return editor.Build(0);
    }

    private static ScriptPaletteItem ScriptOf(string id, ClipboardContent content)
    {
        var bounds = Clipboard.Bounds(content);
        var boxes = content.Elements.OfType<DiagramBox>().Where(static x => x is not DiagramGroup { Kind: DiagramGroupKind.Overlay }).ToList();
        return new ScriptPaletteItem(
            id,
            bounds.X,
            bounds.Y,
            bounds.Width,
            bounds.Height,
            [.. boxes.Where(static x => x.ParentId is null).Select(static x => x.Type).Distinct(StringComparer.Ordinal)],
            boxes.Count(static x => x.ParentId is null),
            boxes.Where(x => content.Index.FindBoxType(x) is { MaxCount: not null }).CountBy(static x => x.Type, StringComparer.Ordinal).ToDictionary(StringComparer.Ordinal));
    }
}
