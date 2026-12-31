namespace MusselDiagram;

using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.Json;

using Microsoft.JSInterop;

using MusselDiagram.Internal;

public sealed partial class MusselDiagramView
{
    private const long MaxExportSize = 1L << 30;

    private static readonly TimeSpan RouteWait = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan RoutePoll = TimeSpan.FromMilliseconds(50);

    private readonly List<TaskCompletionSource> exportRenders = [];

    private int exporting;

    private int exportCount;

    private bool exportRendered;

    public Task<DiagramExportResult> ExportSvgAsync(DiagramSvgExportOptions? options = null, CancellationToken cancellationToken = default)
    {
        options ??= new DiagramSvgExportOptions();
        return ExportAsync(
            new ScriptExportOptions
            {
                Format = "svg",
                Margin = Double.IsFinite(options.Margin) ? options.Margin : DiagramSvgExportOptions.DefaultMargin,
                Background = options.Background == DiagramExportBackground.Theme,
                Overlays = options.IncludeOverlays,
                Fonts = options.EmbedFonts,
                Ids = ExportIds(options.ElementIds),
                Bounds = BoundsOf(options.Bounds)
            },
            options.EmbedDiagram,
            false,
            cancellationToken);
    }

    public Task<DiagramExportResult> ExportImageAsync(DiagramImageExportOptions? options = null, CancellationToken cancellationToken = default)
    {
        options ??= new DiagramImageExportOptions();
        return ExportAsync(ImageOptions(options), options.EmbedDiagram && (options.Format != DiagramImageFormat.Jpeg), false, cancellationToken);
    }

    private ScriptExportOptions ImageOptions(DiagramImageExportOptions options)
    {
        var jpeg = options.Format == DiagramImageFormat.Jpeg;
        return new ScriptExportOptions
        {
            Format = jpeg ? "jpeg" : "png",
            Margin = Double.IsFinite(options.Margin) ? options.Margin : DiagramImageExportOptions.DefaultMargin,
            Background = jpeg || (options.Background == DiagramExportBackground.Theme),
            Overlays = options.IncludeOverlays,
            Fonts = true,
            Scale = Double.IsFinite(options.Scale) && (options.Scale > 0) ? options.Scale : DiagramImageExportOptions.DefaultScale,
            Quality = (options.Quality >= 0) && (options.Quality <= 1) ? options.Quality : DiagramImageExportOptions.DefaultQuality,
            Ids = ExportIds(options.ElementIds),
            Bounds = BoundsOf(options.Bounds)
        };
    }

    private static MemoryStream Embed(MemoryStream content, string format, string json)
    {
        using (content)
        {
            var bytes = content.GetBuffer().AsSpan(0, (int)content.Length);
            return format == "svg" ? EmbeddedDiagram.ToSvg(bytes, json) : EmbeddedDiagram.ToPng(bytes, json);
        }
    }

    private async Task<DiagramExportResult> ExportAsync(ScriptExportOptions options, bool embed, bool copy, CancellationToken cancellationToken)
    {
        var current = controller ?? throw new InvalidOperationException(IsDisposed ? "The view is disposed." : "The view is not shown yet.");
        WantIcons(null);
        await Symbols.WhenLoadedAsync().WaitAsync(cancellationToken).ConfigureAwait(true);
        await WaitForRoutesAsync(cancellationToken).ConfigureAwait(true);
        if (IsDisposed)
        {
            return new DiagramExportResult(null, null, []);
        }

        var rendered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        exportRenders.Add(rendered);
        exporting++;
        exportRendered = false;
        StateHasChanged();
        var pending = 0;
        try
        {
            await rendered.Task.WaitAsync(cancellationToken).ConfigureAwait(true);
            if (!IsDisposed)
            {
                await current.InvokeVoidAsync("whenFitted", cancellationToken).ConfigureAwait(true);
                await WaitForRoutesAsync(cancellationToken).ConfigureAwait(true);
            }

            if (IsDisposed)
            {
                return new DiagramExportResult(null, null, []);
            }

            var data = embed ? EmbeddedDiagram.ToJson(Snapshot, Diagram.Index, ShownIds(options.Ids)) : null;
            pending = ++exportCount;
            var json = await current.InvokeAsync<string>("exportDiagram", cancellationToken, ScriptJson.ToElement(options with { Number = pending })).ConfigureAwait(true);
            if (IsDisposed)
            {
                return new DiagramExportResult(null, null, []);
            }

            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var issues = MissingImages(root.GetProperty("missing"));
            if (root.GetProperty("empty").GetBoolean())
            {
                return new DiagramExportResult(null, null, issues);
            }

            if (root.GetProperty("tooLarge").GetBoolean())
            {
                return new DiagramExportResult(null, Options.Localize(new DiagramReason(DiagramReasonKind.TooLarge)), issues);
            }

            if (copy)
            {
                var copied = await ScriptCalls.TryInvokeAsync(current, "copyExport", pending).ConfigureAwait(true);
                pending = 0;
                return new DiagramExportResult(null, copied || IsDisposed ? null : Options.Localize(new DiagramReason(DiagramReasonKind.Clipboard)), issues);
            }

            if (await ScriptCalls.TakeExportAsync(current, pending).ConfigureAwait(true) is not { } reference)
            {
                return new DiagramExportResult(null, null, []);
            }

            pending = 0;
            await using (reference.ConfigureAwait(true))
            {
                if (IsDisposed)
                {
                    return new DiagramExportResult(null, null, []);
                }

                var source = await reference.OpenReadStreamAsync(MaxExportSize, cancellationToken).ConfigureAwait(true);
                await using (source.ConfigureAwait(true))
                {
                    var content = new MemoryStream();
                    await source.CopyToAsync(content, cancellationToken).ConfigureAwait(true);
                    content.Position = 0;
                    return new DiagramExportResult(data is null ? content : Embed(content, options.Format, data), null, issues);
                }
            }
        }
        catch (JSDisconnectedException)
        {
            return new DiagramExportResult(null, null, []);
        }
        catch (Exception ex) when (IsDisposed && (ex is ObjectDisposedException or JSException))
        {
            return new DiagramExportResult(null, null, []);
        }
        finally
        {
            exportRenders.Remove(rendered);
            exporting--;
            if (!IsDisposed)
            {
                if (pending > 0)
                {
                    _ = ScriptCalls.DropExportAsync(current, pending);
                }

                StateHasChanged();
            }
        }
    }

    private IEnumerable<string>? ShownIds(IReadOnlyList<string>? ids)
    {
        var trees = Trees;
        return trees.LeavesOut ? (ids ?? Snapshot.Elements.Keys).Where(x => !trees.IsLeftOut(x)) : ids;
    }

    private string[]? ExportIds(ImmutableArray<string> ids)
    {
        if (ids.IsDefaultOrEmpty)
        {
            return null;
        }

        var snapshot = Snapshot;
        var chosen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in ids)
        {
            switch (snapshot.Find(id))
            {
                case DiagramGroup { Kind: DiagramGroupKind.Overlay } overlay:
                    foreach (var member in overlay.MemberIds)
                    {
                        Choose(member);
                    }

                    break;
                case DiagramBox box:
                    Choose(box.Id);
                    break;
                case DiagramLink link:
                    chosen.Add(link.Id);
                    break;
            }
        }

        foreach (var group in snapshot.Groups)
        {
            if ((group.Kind == DiagramGroupKind.Overlay) && group.MemberIds.All(chosen.Contains))
            {
                chosen.Add(group.Id);
            }
        }

        foreach (var link in snapshot.Links)
        {
            if (chosen.Contains(link.Source.ElementId) && chosen.Contains(link.Target.ElementId))
            {
                chosen.Add(link.Id);
            }
        }

        return [.. chosen];

        void Choose(string id)
        {
            if (chosen.Add(id) && (snapshot.Find(id) is DiagramGroup))
            {
                snapshot.AddDescendants(id, chosen);
            }
        }
    }

    private async Task WaitForRoutesAsync(CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        while (!IsDisposed && HasProvisionalRoutes() && (Stopwatch.GetElapsedTime(started) < RouteWait))
        {
            await Task.Delay(RoutePoll, cancellationToken).ConfigureAwait(true);
        }
    }

    private bool HasProvisionalRoutes()
    {
        foreach (var link in Snapshot.Links)
        {
            if (link.RouteState == DiagramRouteState.Provisional)
            {
                return true;
            }
        }

        return false;
    }

    private void CompleteExportRender()
    {
        if (exportRendered)
        {
            exportRendered = false;
            EndExportRenders();
        }
    }

    private void EndExportRenders()
    {
        foreach (var rendered in exportRenders)
        {
            rendered.TrySetResult();
        }
    }

    private ImmutableArray<DiagramIssue> MissingImages(JsonElement missing)
    {
        var issues = ImmutableArray.CreateBuilder<DiagramIssue>();
        foreach (var item in missing.EnumerateArray())
        {
            var url = item.GetProperty("url").GetString() ?? string.Empty;
            string[] ids = [.. item.GetProperty("ids").EnumerateArray().Select(static x => x.GetString()).OfType<string>()];
            issues.Add(Options.Localize(DiagramValidator.Issue(DiagramIssueSeverity.Warning, DiagramIssueKind.ImageNotEmbedded, [.. ids], [url])));
        }

        return issues.ToImmutable();
    }
}
