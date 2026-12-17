namespace Example.Client.Models;

using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

public sealed record AwsResource(string? Id, string? Type, string? Name, string? Region, string? Parent, string? Zone, ImmutableArray<string> Links);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip)]
[JsonSerializable(typeof(AwsResource[]))]
public sealed partial class AwsJsonContext : JsonSerializerContext;

public static class AwsInventory
{
    public const string Sample =
        """
        [
          { "id": "cdn", "type": "AWS::CloudFront::Distribution", "name": "CDN", "links": ["alb", "files"] },
          { "id": "files", "type": "AWS::S3::Bucket", "name": "Static files", "region": "ap-northeast-1" },
          { "id": "vpc", "type": "AWS::EC2::VPC", "name": "VPC 10.0.0.0/16", "region": "ap-northeast-1" },
          { "id": "alb", "type": "AWS::ElasticLoadBalancingV2::LoadBalancer", "name": "Load balancer", "parent": "vpc", "links": ["web-a", "web-c"] },

          { "id": "public-a", "type": "AWS::EC2::Subnet", "name": "Public subnet", "parent": "vpc", "zone": "ap-northeast-1a" },
          { "id": "app-a", "type": "AWS::EC2::Subnet", "name": "App subnet", "parent": "vpc", "zone": "ap-northeast-1a" },
          { "id": "data-a", "type": "AWS::EC2::Subnet", "name": "Data subnet", "parent": "vpc", "zone": "ap-northeast-1a" },
          { "id": "web-a", "type": "AWS::EC2::Instance", "name": "Web 1", "parent": "public-a", "links": ["api-a"] },
          { "id": "api-a", "type": "AWS::EC2::Instance", "name": "App 1", "parent": "app-a", "links": ["db-a"] },
          { "id": "db-a", "type": "AWS::RDS::DBInstance", "name": "Database 1", "parent": "data-a" },

          { "id": "public-c", "type": "AWS::EC2::Subnet", "name": "Public subnet", "parent": "vpc", "zone": "ap-northeast-1c" },
          { "id": "app-c", "type": "AWS::EC2::Subnet", "name": "App subnet", "parent": "vpc", "zone": "ap-northeast-1c" },
          { "id": "data-c", "type": "AWS::EC2::Subnet", "name": "Data subnet", "parent": "vpc", "zone": "ap-northeast-1c" },
          { "id": "web-c", "type": "AWS::EC2::Instance", "name": "Web 2", "parent": "public-c", "links": ["api-c"] },
          { "id": "api-c", "type": "AWS::EC2::Instance", "name": "App 2", "parent": "app-c", "links": ["db-c"] },
          { "id": "db-c", "type": "AWS::RDS::DBInstance", "name": "Database 2", "parent": "data-c" }
        ]
        """;

    private const string VpcType = "AWS::EC2::VPC";

    private const string SubnetType = "AWS::EC2::Subnet";

    private const string CloudId = "group:cloud";

    private static readonly DiagramLayeredLayout Layout = new() { Direction = DiagramLayoutDirection.Right };

    public static IReadOnlyList<AwsResource?>? Read(string json)
    {
        try
        {
            return JsonSerializer.Deserialize(json, AwsJsonContext.Default.AwsResourceArray);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static async Task<(DiagramSnapshot Snapshot, int Mistakes)> CreateAsync(IEnumerable<AwsResource?> list, DiagramSchema schema)
    {
        var diagram = new Diagram(schema);
        var mistakes = Build(diagram, list);
        await diagram.ArrangeAsync(Layout).ConfigureAwait(true);
        return (diagram.Snapshot, mistakes);
    }

    public static void Replace(Diagram diagram, DiagramSnapshot next)
    {
        var current = diagram.Snapshot;
        using (diagram.BeginUpdate())
        {
            diagram.Delete([.. ElementsOf(current).Select(static x => x.Id)]);
            foreach (var element in ElementsOf(next))
            {
                diagram.Add(element);
            }
        }
    }

    private static IEnumerable<DiagramElement> ElementsOf(DiagramSnapshot snapshot) => [.. snapshot.Groups, .. snapshot.Nodes, .. snapshot.Links];

    private static int Build(Diagram diagram, IEnumerable<AwsResource?> list)
    {
        var resources = new Dictionary<string, AwsResource>(StringComparer.Ordinal);
        var mistakes = 0;
        foreach (var item in list)
        {
            if ((item is not { Id.Length: > 0, Type.Length: > 0 }) || !resources.TryAdd(item.Id, item))
            {
                mistakes++;
            }
        }

        using var update = diagram.BeginUpdate();
        AddGroup(CloudId, "aws-cloud", null, "AWS Cloud");
        foreach (var (id, vpc) in resources.Where(static x => x.Value.Type == VpcType))
        {
            AddGroup(id, "aws-vpc", ParentOf(vpc), vpc.Name);
        }

        foreach (var (id, subnet) in resources.Where(static x => x.Value.Type == SubnetType))
        {
            var name = subnet.Name ?? id;
            AddGroup(id, name.Contains("public", StringComparison.OrdinalIgnoreCase) ? "aws-public-subnet" : "aws-private-subnet", ZoneOf(subnet, ParentOf(subnet, VpcType)), name);
        }

        foreach (var (id, resource) in resources.Where(static x => x.Value.Type is not (VpcType or SubnetType)))
        {
            var type = AwsDiagrams.FindResourceType(diagram.Schema, resource.Type!);
            diagram.Add(new DiagramNode
            {
                Id = id,
                Type = type.Name,
                Bounds = new DiagramRect(0, 0, type.Size.Width, type.Size.Height),
                ParentId = ParentOf(resource, VpcType, SubnetType),
                Label = resource.Name ?? id,
                Texts = type.Name == AwsDiagrams.ResourceType ? ImmutableDictionary<string, string>.Empty.Add(AwsDiagrams.ResourceSlot, AwsDiagrams.ShortName(resource.Type!)) : []
            });
        }

        foreach (var (id, resource) in resources)
        {
            foreach (var target in resource.Links.IsDefault ? [] : resource.Links.Distinct(StringComparer.Ordinal))
            {
                if (resources.ContainsKey(target))
                {
                    diagram.Connect(new DiagramLink { Type = "aws-arrow", Source = new DiagramLinkEnd(id), Target = new DiagramLinkEnd(target) });
                }
                else
                {
                    mistakes++;
                }
            }
        }

        return mistakes;

        void AddGroup(string id, string type, string? parent, string? name) =>
            diagram.Add(new DiagramGroup { Id = id, Type = type, Bounds = new DiagramRect(0, 0, 100, 100), ParentId = parent, Label = name ?? id });

        string ParentOf(AwsResource resource, params ReadOnlySpan<string> types)
        {
            if (!String.IsNullOrEmpty(resource.Parent))
            {
                if (resources.TryGetValue(resource.Parent, out var parent) && types.Contains(parent.Type!))
                {
                    return resource.Parent;
                }

                mistakes++;
            }

            return String.IsNullOrEmpty(resource.Region) ? CloudId : Ensure($"group:{resource.Region}", "aws-region", CloudId, resource.Region);
        }

        string ZoneOf(AwsResource subnet, string parent) =>
            String.IsNullOrEmpty(subnet.Zone) || (parent != subnet.Parent) ? parent : Ensure($"group:{parent}:{subnet.Zone}", "aws-availability-zone", parent, subnet.Zone);

        string Ensure(string id, string type, string parent, string name)
        {
            if (diagram.Find(id) is null)
            {
                AddGroup(id, type, parent, name);
            }

            return id;
        }
    }
}
