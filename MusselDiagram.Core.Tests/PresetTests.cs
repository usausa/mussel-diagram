namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed class PresetTests
{
    [Fact]
    public void TypesTakeTheLookOfTheirPresetAndKeepTheirOwnValues()
    {
        var vpc = new DiagramGroupType { Name = "vpc", Look = new DiagramLook { Preset = "network", Fill = "#ffffff" } };
        var subnet = new DiagramGroupType { Name = "subnet", Look = new DiagramLook { Preset = "network", Dash = DiagramDash.Dotted, Stroke = "#00a4a6" } };
        var plain = new DiagramGroupType { Name = "plain", Look = new DiagramLook { Preset = "missing", Stroke = "#000000" } };
        var arrow = new DiagramLinkType { Name = "arrow", Look = new DiagramLook { Preset = "line" } };
        var index = SchemaIndex.For(new DiagramSchema
        {
            GroupTypes = [vpc, subnet, plain],
            LinkTypes = [arrow],
            Presets =
            [
                new DiagramPreset { Name = "network", Look = new DiagramLook { Stroke = "#8c4fff", StrokeWidth = 1.67, Dash = DiagramDash.Dashed, Icon = "aws:vpc" } },
                new DiagramPreset { Name = "line", Look = new DiagramLook { Stroke = "var(--app-line)", StrokeWidth = 1.67 } }
            ]
        });

        var vpcLook = index.LookOf(vpc);
        Assert.Equal("#8c4fff", vpcLook.Stroke);
        Assert.Equal("#ffffff", vpcLook.Fill);
        Assert.Equal(1.67, vpcLook.StrokeWidth);
        Assert.Equal(DiagramDash.Dashed, vpcLook.Dash);
        Assert.Equal("aws:vpc", vpcLook.Icon);

        var subnetLook = index.LookOf(subnet);
        Assert.Equal("#00a4a6", subnetLook.Stroke);
        Assert.Equal(DiagramDash.Dotted, subnetLook.Dash);

        var plainLook = index.LookOf(plain);
        Assert.Equal("#000000", plainLook.Stroke);
        Assert.Equal((DiagramShape.Rectangle, 0d, DiagramDash.Solid), (plainLook.Shape, plainLook.CornerRadius, plainLook.Dash));
        Assert.Equal("var(--app-line)", index.LookOf(arrow).Stroke);
    }

    [Fact]
    public void ATypeTurnsTheValuesOfItsPresetBackToTheDefaults()
    {
        var shaped = new DiagramNodeType { Name = "shaped", Look = new DiagramLook { Preset = "ellipse" } };
        var square = new DiagramNodeType { Name = "square", Look = new DiagramLook { Preset = "ellipse", Shape = DiagramShape.Rectangle, CornerRadius = 0, Dash = DiagramDash.Solid, Icon = string.Empty } };
        var bare = new DiagramNodeType { Name = "bare", Look = new DiagramLook { Preset = "bare" } };
        var index = SchemaIndex.For(new DiagramSchema
        {
            NodeTypes = [shaped, square, bare],
            Presets =
            [
                new DiagramPreset { Name = "ellipse", Look = new DiagramLook { Shape = DiagramShape.Ellipse, CornerRadius = 8, Dash = DiagramDash.Dashed, Icon = "aws:vpc" } },
                new DiagramPreset { Name = "bare", Look = new DiagramLook { Icon = string.Empty } }
            ]
        });

        var shapedLook = index.LookOf(shaped);
        Assert.Equal((DiagramShape.Ellipse, 8d, DiagramDash.Dashed, "aws:vpc"), (shapedLook.Shape, shapedLook.CornerRadius, shapedLook.Dash, shapedLook.Icon));
        var squareLook = index.LookOf(square);
        Assert.Equal((DiagramShape.Rectangle, 0d, DiagramDash.Solid, null), (squareLook.Shape, squareLook.CornerRadius, squareLook.Dash, squareLook.Icon));
        Assert.Null(index.LookOf(bare).Icon);
    }
}
