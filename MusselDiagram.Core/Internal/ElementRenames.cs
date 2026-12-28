namespace MusselDiagram.Internal;

using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization.Metadata;

internal sealed class ElementRenames(SchemaIndex source, SchemaIndex target)
{
    private readonly Dictionary<DiagramElement, DiagramElement> renamed = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<DataKey, object> converted = [];

    public static ImmutableArray<DiagramElement> Rename(ImmutableArray<DiagramElement> elements, SchemaIndex index)
    {
        if (index.Schema.Renames.IsEmpty)
        {
            return elements;
        }

        var renames = new ElementRenames(index, index);
        return [.. elements.Select(renames.Rename)];
    }

    public DiagramSnapshot Rename(DiagramSnapshot snapshot, long version, ChangeSet? changes = null)
    {
        var elements = snapshot.Elements.ToBuilder();
        var count = 0;
        var groups = All(snapshot.Groups);
        var nodes = All(snapshot.Nodes);
        var links = All(snapshot.Links);
        var sharedItems = All(snapshot.SharedItems);
        return count == 0
            ? snapshot
            : new DiagramSnapshot(version, elements.ToImmutable(), nodes, groups, links, sharedItems, manualLinks: snapshot.ManualLinks);

        ImmutableArray<T> All<T>(ImmutableArray<T> items)
            where T : DiagramElement
        {
            ImmutableArray<T>.Builder? builder = null;
            for (var i = 0; i < items.Length; i++)
            {
                var element = Rename(items[i]);
                if (ReferenceEquals(element, items[i]))
                {
                    continue;
                }

                builder ??= items.ToBuilder();
                builder[i] = element;
                elements[element.Id] = element;
                changes?.MarkUpdated(element.Id, DiagramChangeParts.None);
                count++;
            }

            return builder?.MoveToImmutable() ?? items;
        }
    }

    public T Rename<T>(T element)
        where T : DiagramElement
    {
        if (renamed.TryGetValue(element, out var known))
        {
            return (T)known;
        }

        var result = (T)Renamed(element);
        renamed[element] = result;
        return result;
    }

    private DiagramElement Renamed(DiagramElement element)
    {
        var type = element switch
        {
            DiagramGroup => target.GroupTypeNameOf(element.Type),
            DiagramNode => target.NodeTypeNameOf(element.Type),
            DiagramLink => target.LinkTypeNameOf(element.Type),
            _ => target.SharedItemTypeNameOf(element.Type)
        };
        var result = element;
        if (!String.Equals(type, element.Type, StringComparison.Ordinal))
        {
            result = element with { Type = type };
            result = result with { Data = DataOf(element, target.FindType(result)?.DataType) };
        }

        if (result is DiagramBox { Icon: { } icon } box)
        {
            var name = target.IconNameOf(icon);
            if (!String.Equals(name, icon, StringComparison.Ordinal))
            {
                result = box with { Icon = name };
            }
        }

        return result;
    }

    private object? DataOf(DiagramElement element, JsonTypeInfo? dataType)
    {
        if ((element.Data is not { } data) || (dataType is null) || dataType.Type.IsInstanceOfType(data))
        {
            return element.Data;
        }

        var key = new DataKey(data, dataType);
        if (!converted.TryGetValue(key, out var result))
        {
            result = DiagramJsonFormat.ConvertData(element, source, dataType);
            converted[key] = result;
        }

        return result;
    }

    private readonly record struct DataKey(object Data, JsonTypeInfo DataType)
    {
        public bool Equals(DataKey other) => ReferenceEquals(Data, other.Data) && ReferenceEquals(DataType, other.DataType);

        public override int GetHashCode() => RuntimeHelpers.GetHashCode(Data);
    }
}
