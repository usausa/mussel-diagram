namespace Example.Client.Components.Samples;

using Microsoft.AspNetCore.Components;

public sealed partial class LineageCard
{
    [Parameter]
    [EditorRequired]
    public DiagramTemplateContext Item { get; set; } = default!;

    [Parameter]
    public string Kind { get; set; } = string.Empty;

    private static string RowTransform(int row) =>
        String.Create(CultureInfo.InvariantCulture, $"translate(0,{LineageDiagrams.HeaderHeight + (row * LineageDiagrams.RowHeight)})");
}
