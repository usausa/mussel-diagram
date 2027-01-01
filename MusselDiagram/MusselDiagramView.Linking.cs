namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed partial class MusselDiagramView
{
    private (DiagramSnapshot Snapshot, SchemaIndex Index, IReadOnlyList<string> Selection, string? LinkType, bool IsAllowed) connectable;

    private void RegisterSelections()
    {
        Register(DiagramCommands.InvertSelection, [], _ => SelectionEnabled, c => SelectWhereAsync(x => !c.SelectedIds.Contains(x.Id, StringComparer.Ordinal)));
        Register(DiagramCommands.SelectNodes, [], _ => SelectionEnabled && ((Snapshot.Nodes.Length > 0) || (Snapshot.Groups.Length > 0)), _ => SelectWhereAsync(static x => x is DiagramBox));
        Register(DiagramCommands.SelectLinks, [], _ => SelectionEnabled && (Snapshot.Links.Length > 0), _ => SelectWhereAsync(static x => x is DiagramLink));
        RegisterReach(DiagramCommands.SelectUpstream, DiagramLinkDirection.In);
        RegisterReach(DiagramCommands.SelectDownstream, DiagramLinkDirection.Out);
        RegisterReach(DiagramCommands.SelectConnected, DiagramLinkDirection.Both);
        Register(DiagramCommands.ConnectSelected, [], c => CanConnect(c.SelectedIds), c => ConnectSelectedAsync(c.SelectedIds));
        Register(DiagramCommands.ChangeType, [], c => CanChangeType(c.SelectedIds, c.Argument as string), c => ChangeTypeAsync(c.SelectedIds, c.Argument as string));
    }

    internal Task<ScriptCommitResult> CommitTypeAsync(string id, string type, long startVersion, int rejectionsSeen)
    {
        TypeChange? change = null;
        return CommitAsync(
            DiagramOperation.Command,
            rejectionsSeen,
            startVersion,
            () => CheckType(id, type, out change),
            static () => Task.FromResult<DiagramReason?>(null),
            () => Write(editor => editor.Retype(change!.Box, change.Links)),
            _ => UseTypeAsync(type));
    }

    private DiagramReason? CheckType(string id, string type, out TypeChange? change)
    {
        change = null;
        if (Snapshot.Find(id) is not DiagramBox box)
        {
            return Reason(DiagramReasonKind.Changed);
        }

        if (!Editable || !DropEnabled || !TypeChanges.CanChange(box, Diagram.Index) || (Diagram.Index.FindBoxType(type) is not { } boxType))
        {
            return Reason(DiagramReasonKind.Permission);
        }

        (change, var reason) = TypeChanges.Find(Snapshot, Diagram.Index, box, boxType);
        return reason;
    }

    private DiagramBox? RetypedOf(IReadOnlyList<string> selection) =>
        Editable && DropEnabled && (selection.Count == 1) && (Snapshot.Find(selection[0]) is DiagramBox box) && TypeChanges.CanChange(box, Diagram.Index) ? box : null;

    private bool CanChangeType(IReadOnlyList<string> selection, string? type)
    {
        if (RetypedOf(selection) is not { } box)
        {
            return false;
        }

        return type is null ? TypeChanges.HasOthers(box, Diagram.Index) : CheckType(box.Id, type, out _) is null;
    }

    private Task ChangeTypeAsync(IReadOnlyList<string> selection, string? type)
    {
        if (RetypedOf(selection) is not { } box)
        {
            return Task.CompletedTask;
        }

        if (type is null)
        {
            string[] names = [.. TypeChanges.Candidates(Snapshot, Diagram.Index, box).Select(static x => x.Name)];
            return RunViewAsync("pickType", box.Id, names);
        }

        TypeChange? change = null;
        return RunCommandAsync(
            DiagramOperation.Command,
            () => CheckType(box.Id, type, out change),
            null,
            () => Write(editor => editor.Retype(change!.Box, change.Links)),
            _ => UseTypeAsync(type));
    }

    private void RegisterReach(string name, DiagramLinkDirection direction) =>
        Register(
            name,
            [],
            c => SelectionEnabled && LinkedSelection.HasLinks(Snapshot, Trees, c.SelectedIds, direction),
            c => SelectAsync([.. c.SelectedIds, .. LinkedSelection.Reached(Snapshot, Trees, c.SelectedIds, direction)]));

    private Task SelectWhereAsync(Func<DiagramElement, bool> isTarget) =>
        SelectAsync(Snapshot.Groups.Concat<DiagramElement>(Snapshot.Nodes).Concat(Snapshot.Links).Where(x => ElementPermissions.Allows(x, Diagram.Index, DiagramPermissions.Select) && isTarget(x)).Select(static x => x.Id));

    private bool CanConnect(IReadOnlyList<string> selection)
    {
        if (ReadOnly || !ConnectEnabled)
        {
            return false;
        }

        if (!ReferenceEquals(connectable.Snapshot, Snapshot) || !ReferenceEquals(connectable.Index, Diagram.Index) || !ReferenceEquals(connectable.Selection, selection) || !String.Equals(connectable.LinkType, LinkType, StringComparison.Ordinal))
        {
            connectable = (Snapshot, Diagram.Index, selection, LinkType, HasConnection(selection));
        }

        return connectable.IsAllowed;
    }

    private bool HasConnection(IReadOnlyList<string> selection)
    {
        if (BoxesOf(selection) is not var (source, target))
        {
            return false;
        }

        var ends = DiagramRules.EndsOf(Diagram.Index, target);
        return DiagramRules.EndsOf(Diagram.Index, source).Any(x => LinkTypeOf(source, x) is var type && ends.Exists(y => CheckConnect(x, y, type) is null));
    }

    private Connection? FindConnection(IReadOnlyList<string> selection)
    {
        if (BoxesOf(selection) is not var (source, target))
        {
            return null;
        }

        var ends = PlacesOf(target);
        Connection? nearest = null;
        var least = (Ports: Int32.MaxValue, Distance: Double.PositiveInfinity);
        foreach (var (from, fromAt) in PlacesOf(source))
        {
            var type = LinkTypeOf(source, from);
            foreach (var (to, toAt) in ends)
            {
                var rank = ((from.PortId is null ? 0 : 1) + (to.PortId is null ? 0 : 1), Distance(fromAt, toAt));
                if ((rank.CompareTo(least) < 0) && (CheckConnect(from, to, type) is null))
                {
                    (nearest, least) = (new Connection(from, to, type), rank);
                }
            }
        }

        return nearest;

        (DiagramLinkEnd End, DiagramPoint At)[] PlacesOf(DiagramBox box) => [.. DiagramRules.EndsOf(Diagram.Index, box).Select(x => (x, Diagram.Index.EndOf(box, x.PortId).Reference))];
    }

    private (DiagramBox Source, DiagramBox Target)? BoxesOf(IReadOnlyList<string> selection) =>
        (selection.Count == 2) && (Snapshot.Find(selection[0]) is DiagramBox source) && (Snapshot.Find(selection[1]) is DiagramBox target) ? (source, target) : null;

    private string LinkTypeOf(DiagramBox source, DiagramLinkEnd end) =>
        Diagram.Index.FindPort(source, end.PortId)?.Definition.LinkType ?? LinkType ?? Diagram.Schema.DefaultLinkType ?? string.Empty;

    private static double Distance(DiagramPoint from, DiagramPoint to) => Math.Sqrt(((from.X - to.X) * (from.X - to.X)) + ((from.Y - to.Y) * (from.Y - to.Y)));

    private Task ConnectSelectedAsync(IReadOnlyList<string> selection)
    {
        if (FindConnection(selection) is not { } connection)
        {
            return Task.CompletedTask;
        }

        var linkId = DiagramIds.Create();
        var (source, target, linkType) = connection;
        return RunCommandAsync(
            DiagramOperation.Connect,
            () => CheckConnect(source, target, linkType),
            async () =>
            {
                var args = new DiagramConnectingEventArgs(source, target, linkType, null);
                await Connecting.InvokeAsync(args).ConfigureAwait(true);
                return Canceled(args.Cancel, args.Reason);
            },
            () => Write(editor => editor.Add(NewLink(linkId, source, target, linkType))),
            snapshot => Connected.InvokeAsync(new DiagramConnectedEventArgs(linkId, source, target, linkType, null, snapshot)));
    }

    private sealed record Connection(DiagramLinkEnd Source, DiagramLinkEnd Target, string LinkType);
}
