namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal sealed record IconSymbol(string Id, double Width, double Height, string Body);

internal sealed class IconSymbols : IDisposable
{
    private readonly Func<Action, Task> invoke;

    private readonly CancellationTokenSource cancellation = new();

    private readonly List<string> wanted = [];

    private readonly HashSet<string> wantedReferences = new(StringComparer.Ordinal);

    private readonly Dictionary<DiagramIcon, IconContent?> contents = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<DiagramIcon, Task> loading = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<DiagramIcon, IconContent?> darkContents = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<DiagramIcon, Task> darkLoading = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<DiagramIcon, IconContent?> fallbacks = new(ReferenceEqualityComparer.Instance);

    private RenderContext? context;

    private ImmutableArray<IconSymbol>? symbols;

    private bool disposed;

    public IconSymbols(Func<Action, Task> invoke)
    {
        this.invoke = invoke;
    }

    public event Action? Changed;

    public int Version { get; private set; }

    public ImmutableArray<IconSymbol> Symbols => symbols ??= Build();

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        cancellation.Cancel();
        cancellation.Dispose();
    }

    public void Use(RenderContext renderContext)
    {
        context = renderContext;
        foreach (var reference in wanted)
        {
            Start(reference);
        }

        Invalidate();
    }

    public void Want(string reference)
    {
        if (!wantedReferences.Add(reference))
        {
            return;
        }

        wanted.Add(reference);
        if (Start(reference))
        {
            Invalidate();
        }
    }

    public Task WhenLoadedAsync() => Task.WhenAll(loading.Values.Concat(darkLoading.Values));

    private bool Start(string reference)
    {
        if (context?.FindIcon(reference) is not { } entry)
        {
            return false;
        }

        var dark = StartDark(entry);
        if (contents.TryGetValue(entry.Icon, out var content))
        {
            return (content is not null) || dark;
        }

        if (entry.Icon.Load is null)
        {
            contents[entry.Icon] = SvgSanitizer.Content(entry.Set, entry.Icon);
            return true;
        }

        if (!disposed && !loading.ContainsKey(entry.Icon))
        {
            var task = LoadAsync(entry);
            if (!task.IsCompleted)
            {
                loading[entry.Icon] = task;
            }
        }

        return false;
    }

    private bool StartDark(IconEntry entry)
    {
        var icon = entry.Icon;
        if (darkContents.ContainsKey(icon) || ((icon.DarkBody is null) && (icon.DarkLoad is null)))
        {
            return false;
        }

        if (icon.DarkLoad is null)
        {
            darkContents[icon] = SvgSanitizer.DarkContent(entry.Set, icon) is { Body.Length: > 0 } content ? content : null;
            return true;
        }

        if (!disposed && !darkLoading.ContainsKey(icon))
        {
            var task = LoadDarkAsync(entry);
            if (!task.IsCompleted)
            {
                darkLoading[icon] = task;
            }
        }

        return false;
    }

    private async Task LoadDarkAsync(IconEntry entry)
    {
        var content = await SvgSanitizer.LoadDarkAsync(entry.Set, entry.Icon, cancellation.Token).ConfigureAwait(false);
        await invoke(() =>
        {
            darkLoading.Remove(entry.Icon);
            darkContents[entry.Icon] = content;
            Invalidate();
        }).ConfigureAwait(false);
    }

    private async Task LoadAsync(IconEntry entry)
    {
        var content = await SvgSanitizer.LoadAsync(entry.Set, entry.Icon, cancellation.Token).ConfigureAwait(false);
        await invoke(() =>
        {
            loading.Remove(entry.Icon);
            contents[entry.Icon] = content;
            if (content is not null)
            {
                Invalidate();
            }
        }).ConfigureAwait(false);
    }

    private void Invalidate()
    {
        symbols = null;
        Version++;
        Changed?.Invoke();
    }

    private ImmutableArray<IconSymbol> Build()
    {
        var builder = ImmutableArray.CreateBuilder<IconSymbol>();
        foreach (var reference in wanted)
        {
            if (context?.FindIcon(reference) is not { } entry)
            {
                continue;
            }

            var content = contents.GetValueOrDefault(entry.Icon);
            if (content is not null)
            {
                builder.Add(new IconSymbol(entry.Id, content.Width, content.Height, content.Body));
            }

            if (darkContents.TryGetValue(entry.Icon, out var dark) && ((dark ?? Fallback(entry, content)) is { } shown))
            {
                builder.Add(new IconSymbol($"{entry.Id}-dark", shown.Width, shown.Height, shown.Body));
            }
        }

        return builder.ToImmutable();
    }

    private IconContent? Fallback(IconEntry entry, IconContent? light)
    {
        if (light is null)
        {
            return null;
        }

        if (!fallbacks.TryGetValue(entry.Icon, out var fallback))
        {
            fallback = SvgSanitizer.DarkFallback(entry.Set, entry.Icon, light);
            fallbacks[entry.Icon] = fallback;
        }

        return fallback;
    }
}
