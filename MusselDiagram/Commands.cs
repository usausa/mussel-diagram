namespace MusselDiagram;

using System.Diagnostics.CodeAnalysis;

public static class DiagramCommands
{
    public const string Undo = nameof(Undo);

    public const string Redo = nameof(Redo);

    public const string Delete = nameof(Delete);

    public const string DeleteAndReconnect = nameof(DeleteAndReconnect);

    public const string Cut = nameof(Cut);

    public const string Copy = nameof(Copy);

    public const string CopyImage = nameof(CopyImage);

    public const string Paste = nameof(Paste);

    public const string PasteInPlace = nameof(PasteInPlace);

    public const string Duplicate = nameof(Duplicate);

    public const string SelectAll = nameof(SelectAll);

    public const string ClearSelection = nameof(ClearSelection);

    public const string EditText = nameof(EditText);

    public const string QuickAdd = nameof(QuickAdd);

    public const string Group = nameof(Group);

    public const string Ungroup = nameof(Ungroup);

    public const string CreateOverlayGroup = nameof(CreateOverlayGroup);

    public const string AddMembers = nameof(AddMembers);

    public const string RemoveMembers = nameof(RemoveMembers);

    public const string BringToFront = nameof(BringToFront);

    public const string SendToBack = nameof(SendToBack);

    public const string BringForward = nameof(BringForward);

    public const string SendBackward = nameof(SendBackward);

    public const string AlignLeft = nameof(AlignLeft);

    public const string AlignCenter = nameof(AlignCenter);

    public const string AlignRight = nameof(AlignRight);

    public const string AlignTop = nameof(AlignTop);

    public const string AlignMiddle = nameof(AlignMiddle);

    public const string AlignBottom = nameof(AlignBottom);

    public const string DistributeHorizontally = nameof(DistributeHorizontally);

    public const string DistributeVertically = nameof(DistributeVertically);

    public const string ToggleLock = nameof(ToggleLock);

    public const string ResetLabels = nameof(ResetLabels);

    public const string ResetRoutes = nameof(ResetRoutes);

    public const string ToggleCollapse = nameof(ToggleCollapse);

    public const string ExpandAll = nameof(ExpandAll);

    public const string CollapseAll = nameof(CollapseAll);

    public const string EnterGroup = nameof(EnterGroup);

    public const string ExitGroup = nameof(ExitGroup);

    public const string ZoomIn = nameof(ZoomIn);

    public const string ZoomOut = nameof(ZoomOut);

    public const string ResetZoom = nameof(ResetZoom);

    public const string ZoomToFit = nameof(ZoomToFit);

    public const string ZoomToSelection = nameof(ZoomToSelection);

    public const string NextIssue = nameof(NextIssue);

    public const string PreviousIssue = nameof(PreviousIssue);

    public const string MoveLeft = nameof(MoveLeft);

    public const string MoveRight = nameof(MoveRight);

    public const string MoveUp = nameof(MoveUp);

    public const string MoveDown = nameof(MoveDown);

    public const string MoveLeftLarge = nameof(MoveLeftLarge);

    public const string MoveRightLarge = nameof(MoveRightLarge);

    public const string MoveUpLarge = nameof(MoveUpLarge);

    public const string MoveDownLarge = nameof(MoveDownLarge);

    public const string MoveLeftByPixel = nameof(MoveLeftByPixel);

    public const string MoveRightByPixel = nameof(MoveRightByPixel);

    public const string MoveUpByPixel = nameof(MoveUpByPixel);

    public const string MoveDownByPixel = nameof(MoveDownByPixel);

    public const string MoveBranchUp = nameof(MoveBranchUp);

    public const string MoveBranchDown = nameof(MoveBranchDown);

    public const string MoveBranchLeft = nameof(MoveBranchLeft);

    public const string MoveBranchRight = nameof(MoveBranchRight);

    public const string SelectNext = nameof(SelectNext);

    public const string SelectPrevious = nameof(SelectPrevious);

    public const string SelectLeft = nameof(SelectLeft);

    public const string SelectRight = nameof(SelectRight);

    public const string SelectUp = nameof(SelectUp);

    public const string SelectDown = nameof(SelectDown);

    public const string SelectParent = nameof(SelectParent);

    public const string SelectFirstChild = nameof(SelectFirstChild);

    public const string SelectPreviousSibling = nameof(SelectPreviousSibling);

    public const string SelectNextSibling = nameof(SelectNextSibling);

    public const string InvertSelection = nameof(InvertSelection);

    public const string SelectNodes = nameof(SelectNodes);

    public const string SelectLinks = nameof(SelectLinks);

    public const string SelectUpstream = nameof(SelectUpstream);

    public const string SelectDownstream = nameof(SelectDownstream);

    public const string SelectConnected = nameof(SelectConnected);

    public const string ConnectSelected = nameof(ConnectSelected);

    public const string ChangeType = nameof(ChangeType);
}

public sealed class DiagramCommandContext
{
    internal DiagramCommandContext(MusselDiagramView view, IReadOnlyList<string> selectedIds, object? argument)
    {
        View = view;
        SelectedIds = selectedIds;
        Argument = argument;
    }

    public MusselDiagramView View { get; }

    public Diagram Diagram => View.Diagram;

    public IReadOnlyList<string> SelectedIds { get; }

    public object? Argument { get; }
}

public sealed class DiagramCommand
{
    private Func<DiagramCommandContext, bool>? appCanExecute;

    private IReadOnlyList<string> keys = [];

    public required string Name { get; init; }

    public string? DisplayName { get => field ?? DefaultName?.Invoke(Name); init; }

    public IReadOnlyList<string> Keys { get => keys; init => keys = value; }

    public bool IsEnabled { get; internal set; }

    public bool IsChecked { get; internal set; }

    public Func<DiagramCommandContext, bool>? CanExecute { get; init; }

    public Func<DiagramCommandContext, bool>? GetIsChecked { get; init; }

    public required Func<DiagramCommandContext, Task> Execute { get; init; }

    internal bool Local { get; init; }

    internal bool Builtin { get; init; }

    internal Func<string, string>? DefaultName { get; init; }

    internal Func<DiagramCommandContext, Task>? Replacement { get; set; }

    internal bool RunsLocally => Local && (Replacement is null) && (appCanExecute is null);

    internal bool HasAppCanExecute => appCanExecute is not null;

    internal void ReplaceKeys(IReadOnlyList<string> value) => keys = value;

    internal void AddCanExecute(Func<DiagramCommandContext, bool> canExecute) => appCanExecute = canExecute;

    internal bool Evaluate(DiagramCommandContext context) =>
        (CanExecute?.Invoke(context) ?? true) && (appCanExecute?.Invoke(context) ?? true);

    internal Task RunAsync(DiagramCommandContext context) => (Replacement ?? Execute)(context);
}

public sealed class DiagramCommandRegistry
{
    private static readonly string[] KeyNames =
    [
        "Enter", "Tab", "Space", "Backspace", "Delete", "Insert", "Home", "End", "PageUp", "PageDown",
        "ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight", "Plus", "Minus", "ContextMenu"
    ];

    private readonly List<DiagramCommand> commands = [];

    private readonly Func<IReadOnlyList<string>?, object?, DiagramCommandContext> createContext;

    internal DiagramCommandRegistry(Func<IReadOnlyList<string>?, object?, DiagramCommandContext> createContext)
    {
        this.createContext = createContext;
    }

    public event EventHandler? Changed;

    internal event EventHandler? Edited;

    public IReadOnlyList<DiagramCommand> All => commands;

    public DiagramCommand this[string name] => TryGet(name, out var command) ? command : throw new KeyNotFoundException($"The command '{name}' is not registered.");

    public bool TryGet(string name, [NotNullWhen(true)] out DiagramCommand? command)
    {
        command = commands.Find(x => String.Equals(x.Name, name, StringComparison.Ordinal));
        return command is not null;
    }

    public void Add(DiagramCommand command)
    {
        if (TryGet(command.Name, out var existing))
        {
            commands.Remove(existing);
        }

        var keys = command.Keys;
        command.ReplaceKeys([]);
        commands.Add(command);
        SetKeys(command.Name, keys);
        Refresh();
    }

    public bool Remove(string name)
    {
        if (!TryGet(name, out var command))
        {
            return false;
        }

        commands.Remove(command);
        Changed?.Invoke(this, EventArgs.Empty);
        Edited?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public void SetKeys(string name, IEnumerable<string> keys)
    {
        var command = this[name];
        string[] list = [.. keys.Select(Normalize).Distinct(StringComparer.OrdinalIgnoreCase)];
        foreach (var other in commands)
        {
            if (!ReferenceEquals(other, command) && other.Keys.Any(x => list.Contains(x, StringComparer.OrdinalIgnoreCase)))
            {
                other.ReplaceKeys([.. other.Keys.Where(x => !list.Contains(x, StringComparer.OrdinalIgnoreCase))]);
            }
        }

        command.ReplaceKeys(list);
        Changed?.Invoke(this, EventArgs.Empty);
        Edited?.Invoke(this, EventArgs.Empty);
    }

    public void SetCanExecute(string name, Func<DiagramCommandContext, bool> canExecute)
    {
        this[name].AddCanExecute(canExecute);
        Refresh();
        Edited?.Invoke(this, EventArgs.Empty);
    }

    public void SetExecute(string name, Func<DiagramCommandContext, Task> execute)
    {
        this[name].Replacement = execute;
        Changed?.Invoke(this, EventArgs.Empty);
        Edited?.Invoke(this, EventArgs.Empty);
    }

    public Task ExecuteAsync(string name, object? argument = null) => ExecuteCoreAsync(name, null, argument);

    internal Task ExecuteForSelectionAsync(string name, IReadOnlyList<string> selection, object? argument) => ExecuteCoreAsync(name, selection, argument);

    private async Task ExecuteCoreAsync(string name, IReadOnlyList<string>? selection, object? argument)
    {
        if (!TryGet(name, out var command))
        {
            return;
        }

        var context = createContext(selection, argument);
        if (command.Evaluate(context))
        {
            await command.RunAsync(context).ConfigureAwait(true);
        }
    }

    internal void NotifyChanged() => Changed?.Invoke(this, EventArgs.Empty);

    internal void Register(DiagramCommand command)
    {
        commands.Add(command);
        var keys = command.Keys;
        command.ReplaceKeys([]);
        SetKeys(command.Name, keys);
    }

    internal void Refresh()
    {
        var context = createContext(null, null);
        var changed = false;
        foreach (var command in commands)
        {
            var enabled = command.Evaluate(context);
            var isChecked = command.GetIsChecked?.Invoke(context) ?? false;
            if ((enabled != command.IsEnabled) || (isChecked != command.IsChecked))
            {
                command.IsEnabled = enabled;
                command.IsChecked = isChecked;
                changed = true;
            }
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private static string Normalize(string key)
    {
        var entries = key.Split('+', StringSplitOptions.TrimEntries);
        string[] parts = [.. entries.Where(static x => x.Length > 0)];
        if ((entries.Length >= 2) && (entries[^1].Length == 0) && (entries[^2].Length == 0))
        {
            parts = [.. parts, "+"];
        }

        if (parts.Length == 0)
        {
            return key;
        }

        var (ctrl, alt, shift) = (false, false, false);
        var others = new List<string>();
        foreach (var modifier in parts.AsSpan(0, parts.Length - 1))
        {
            switch (modifier.ToUpperInvariant())
            {
                case "CTRL" or "CONTROL" or "META" or "CMD":
                    ctrl = true;
                    break;
                case "ALT":
                    alt = true;
                    break;
                case "SHIFT":
                    shift = true;
                    break;
                default:
                    others.Add(modifier + "+");
                    break;
            }
        }

        return String.Concat(others) + (ctrl ? "Ctrl+" : string.Empty) + (alt ? "Alt+" : string.Empty) + (shift ? "Shift+" : string.Empty) + NameOf(parts[^1], ctrl);
    }

    private static string NameOf(string name, bool ctrl)
    {
        switch (name)
        {
            case "+":
                return "Plus";
            case "-":
                return "Minus";
            case "=" when ctrl:
                return "Plus";
            case "_" when ctrl:
                return "Minus";
        }

        if (name.Length == 1)
        {
            return name.ToUpperInvariant();
        }

        foreach (var known in KeyNames)
        {
            if (String.Equals(known, name, StringComparison.OrdinalIgnoreCase))
            {
                return known;
            }
        }

        return (name[0] == 'f') && !name.AsSpan(1).ContainsAnyExceptInRange('0', '9') ? String.Concat("F", name.AsSpan(1)) : name;
    }
}
