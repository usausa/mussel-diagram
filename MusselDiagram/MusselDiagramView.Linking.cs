namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed partial class MusselDiagramView
{
    private (DiagramSnapshot Snapshot, SchemaIndex Index, IReadOnlyList<string> Selection, string? LinkType, Connection? Connection) connectable;

    private void RegisterSelections()
    {
        Register(DiagramCommands.InvertSelection, [], _ => SelectionEnabled, c => SelectWhereAsync(x => !c.SelectedIds.Contains(x.Id, StringComparer.Ordinal)));
        Register(DiagramCommands.SelectNodes, [], _ => SelectionEnabled && ((Snapshot.Nodes.Length > 0) || (Snapshot.Groups.Length > 0)), _ => SelectWhereAsync(static x => x is DiagramBox));
        Register(DiagramCommands.SelectLinks, [], _ => SelectionEnabled && (Snapshot.Links.Length > 0), _ => SelectWhereAsync(static x => x is DiagramLink));
        RegisterReach(DiagramCommands.SelectUpstream, DiagramLinkDirection.In);
        RegisterReach(DiagramCommands.SelectDownstream, DiagramLinkDirection.Out);
        RegisterReach(DiagramCommands.SelectConnected, DiagramLinkDirection.Both);
        Register(DiagramCommands.ConnectSelected, [], c => ConnectionOf(c.SelectedIds) is not null, c => ConnectSelectedAsync(c.SelectedIds));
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
            () => Diagram.Write(null, DiagramChangeOrigin.User, editor => editor.Retype(change!.Box, change.Links)),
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
            () => Diagram.Write(null, DiagramChangeOrigin.User, editor => editor.Retype(change!.Box, change.Links)),
            _ => UseTypeAsync(type));
    }

    private void RegisterReach(string name, DiagramLinkDirection direction) =>
        Register(
            name,
            [],
            c => SelectionEnabled && LinkedSelection.HasLinks(Snapshot, Diagram.Index, c.SelectedIds, direction),
            c => SelectAsync([.. c.SelectedIds, .. LinkedSelection.Reached(Snapshot, Diagram.Index, c.SelectedIds, direction)]));

    private Task SelectWhereAsync(Func<DiagramElement, bool> isTarget) =>
        SelectAsync(Snapshot.Groups.Concat<DiagramElement>(Snapshot.Nodes).Concat(Snapshot.Links).Where(x => ElementPermissions.Allows(x, Diagram.Index, DiagramPermissions.Select) && isTarget(x)).Select(static x => x.Id));

    private Connection? ConnectionOf(IReadOnlyList<string> selection)
    {
        if (ReadOnly || !ConnectEnabled)
        {
            return null;
        }

        if (!ReferenceEquals(connectable.Snapshot, Snapshot) || !ReferenceEquals(connectable.Index, Diagram.Index) || !ReferenceEquals(connectable.Selection, selection) || !String.Equals(connectable.LinkType, LinkType, StringComparison.Ordinal))
        {
            connectable = (Snapshot, Diagram.Index, selection, LinkType, FindConnection(selection));
        }

        return connectable.Connection;
    }

    private Connection? FindConnection(IReadOnlyList<string> selection)
    {
        if ((selection.Count != 2) || (Snapshot.Find(selection[0]) is not DiagramBox source) || (Snapshot.Find(selection[1]) is not DiagramBox target))
        {
            return null;
        }

        var index = Diagram.Index;
        var ends = DiagramRules.EndsOf(index, target);
        return DiagramRules.EndsOf(index, source)
            .SelectMany(x => ends.Select(y => (Connection: new Connection(x, y, index.FindPort(source, x.PortId)?.Definition.LinkType ?? LinkType ?? Diagram.Schema.DefaultLinkType ?? string.Empty), Ports: (x.PortId is null ? 0 : 1) + (y.PortId is null ? 0 : 1), Distance: Distance(index.EndOf(source, x.PortId).Reference, index.EndOf(target, y.PortId).Reference))))
            .OrderBy(static x => x.Ports)
            .ThenBy(static x => x.Distance)
            .Select(static x => x.Connection)
            .FirstOrDefault(x => CheckConnect(x.Source, x.Target, x.LinkType) is null);
    }

    private static double Distance(DiagramPoint from, DiagramPoint to) => Math.Sqrt(((from.X - to.X) * (from.X - to.X)) + ((from.Y - to.Y) * (from.Y - to.Y)));

    private Task ConnectSelectedAsync(IReadOnlyList<string> selection)
    {
        if (ConnectionOf(selection) is not { } connection)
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
            () => Diagram.Write(null, DiagramChangeOrigin.User, editor => editor.Add(NewLink(linkId, source, target, linkType))),
            snapshot => Connected.InvokeAsync(new DiagramConnectedEventArgs(linkId, source, target, linkType, null, snapshot)));
    }

    private sealed record Connection(DiagramLinkEnd Source, DiagramLinkEnd Target, string LinkType);
}
