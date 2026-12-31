# MusselDiagram - Diagram editor for Blazor

[![NuGet](https://img.shields.io/nuget/v/MusselDiagram.svg)](https://www.nuget.org/packages/MusselDiagram/)
[![NuGet](https://img.shields.io/nuget/v/MusselDiagram.Core.svg?label=MusselDiagram.Core)](https://www.nuget.org/packages/MusselDiagram.Core/)
[![Demo](https://img.shields.io/badge/demo-WebAssembly-blue.svg)](https://usausa.github.io/mussel-diagram/)

## 🐚 What is this?

A diagram editor for Blazor, made to be built into applications.  
Types and rules decide what can be placed where and what can be connected.  
The diagram itself is in `MusselDiagram.Core`, without UI, so a server can check and save diagrams too.  

| 🧩 Editing | 🏷️ States and issues | 🌙 Dark theme |
|:-:|:-:|:-:|
| <img src="Document/editing.png" width="240" /> | <img src="Document/overlays.png" width="240" /> | <img src="Document/dark.png" width="240" /> |

## 🚀 Quick Start

Link the stylesheet in the page head.  

```html
<link rel="stylesheet" href="_content/MusselDiagram/MusselDiagram.css" />
```

Register the types, create a `Diagram` and show it in an interactive component. The view fills the height of its parent.  

```razor
@page "/"
@using MusselDiagram

<div style="display: grid; grid-template-columns: 180px 1fr; height: 640px">
    <MusselDiagramPalette View="view" />
    <MusselDiagramView @ref="view" Diagram="diagram" Connected="OnConnected" />
</div>

@code {
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType
            {
                Name = "server",
                DisplayName = "Server",
                Ports = [new DiagramPortDefinition { Id = "out", Direction = DiagramPortDirection.Out, Side = DiagramSide.Right }]
            },
            new DiagramNodeType
            {
                Name = "database",
                DisplayName = "Database",
                Look = new DiagramLook { Shape = DiagramShape.Ellipse },
                Ports = [new DiagramPortDefinition { Id = "in", Direction = DiagramPortDirection.In, Side = DiagramSide.Left }]
            }
        ],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }],
        DefaultLinkType = "arrow"
    };

    private readonly Diagram diagram = new(Schema);

    private MusselDiagramView? view;

    protected override void OnAfterRender(bool firstRender)
    {
        if (firstRender)
        {
            StateHasChanged();
        }
    }

    private void OnConnected(DiagramConnectedEventArgs e) => Console.WriteLine($"{e.Source.ElementId} -> {e.Target.ElementId}");
}
```

The diagram works without a view as well: `diagram.Validate()` checks the whole diagram, and `diagram.ToJson()` and `diagram.LoadJson(json)` save and load it.  
The `Example` project shows the main features on Server and WebAssembly: a sample of shapes, groups and lines, a large office network, and sample apps for workflows, business flows with swimlanes, ER diagrams, data lineage, device monitoring, electrical single-line diagrams, mind maps, decision trees, state diagrams, capital relationship diagrams, logic circuits, seat assignments, server racks and AWS architecture diagrams.  

## 🗃️ Business data

Show a list of the app with `Merge`, and take the changes of the user back to it. A device of this list has one upstream, so only the first link to it stays.  

```csharp
public sealed record Device(string Id, string Name, double X, double Y, string? Upstream);

private List<Device> devices = [];

// From the list to the diagram, without an undo step
private void Show()
{
    DiagramElement[] elements = [.. devices.SelectMany(ToElements)];
    using (diagram.BeginUpdate(new DiagramWriteOptions { History = DiagramHistoryMode.Skip }))
    {
        diagram.Merge(elements);
        diagram.Delete(diagram.Snapshot.Nodes.Cast<DiagramElement>().Concat(diagram.Snapshot.Links).Select(x => x.Id).Except(elements.Select(x => x.Id)));
    }
}

private IEnumerable<DiagramElement> ToElements(Device device)
{
    var node = diagram.Find(device.Id) as DiagramNode ?? new DiagramNode { Id = device.Id, Type = "server", Bounds = new DiagramRect(0, 0, 120, 60) };
    yield return node with { Label = device.Name, Bounds = node.Bounds with { X = device.X, Y = device.Y } };
    if (devices.Find(x => x.Id == device.Upstream) is { } upstream)
    {
        var (source, target) = (new DiagramLinkEnd(upstream.Id), new DiagramLinkEnd(device.Id));
        var link = diagram.Find($"{device.Id}-upstream") as DiagramLink ?? new DiagramLink { Id = $"{device.Id}-upstream", Type = "arrow", Source = source, Target = target };
        yield return link with { Source = source, Target = target };
    }
}

// From the diagram to the list: diagram.Changed += OnChanged
private void OnChanged(object? sender, DiagramChangedEventArgs e)
{
    if (e.Origin is DiagramChangeOrigin.User or DiagramChangeOrigin.Undo or DiagramChangeOrigin.Redo)
    {
        devices = [.. e.After.Nodes.Select(x => new Device(x.Id, x.Label ?? string.Empty, x.Bounds.X, x.Bounds.Y, e.After.GetPredecessors(x.Id).FirstOrDefault()?.Id))];
    }
}
```

## 🎨 Look

| Part | Detail |
|---|---|
| Theme | CSS variables shared with the Mussel family (`--mussel-primary-text`, `--mussel-grid-line` and more), `--mussel-diagram-*` for the diagram, the dark `mussel-dark`, and system colors in high contrast (forced colors) |
| Types | Rectangles (also with rounded corners), ellipses, diamonds and paths, icons with forms for dark backgrounds, colors, strokes and dashes, presets, group headers and label slots with formats |
| Templates | Razor templates for node types that need their own drawing |
| Grid | Dots or lines behind the diagram, and page frames (`PageSize`) |
| Background | SVG of the app in diagram coordinates under the elements, such as a floor plan (`Background`) |
| Detail | Labels, ports and badges hidden below a zoom (`DetailZoom`) |
| States | Selection, ports shown on hover or while connecting, connection candidates, drop targets, errors and warnings, and states and badges of the app as overlays |
| Port kinds | Colors for the kinds of ports and their links, and an error color on links between two kinds (`PortKinds`) |

## ✅ Supported features

| Category | Detail |
|---|---|
| **Model** | Nodes, ports, links, tree groups, branches and groups that collapse and expand, nodes on the frames of groups, overlay groups that cross other groups, shared items, typed data, queries, undo and redo, merging lists of elements, and JSON with versions |
| **Rules** | Connection rules by port, direction, kind and type, nesting, counts (also of the elements in a group), permissions, locks, app rules and whole-diagram checks |
| **Editing** | Move (also with the nodes that tree links lead to, and onto another node of an arranged tree to change the parent), resize, connect and reconnect (also from input ports, and by a tool that draws links from the bodies of elements with a drag or two clicks), Shift to keep the aspect ratio or one axis, types that move only across or up and down, snapping and guides, box selection or panning by dragging the background, a hand tool, align and distribute, order, copy and paste (also between diagrams, browser tabs and other applications, and as an image), files, text and URLs dropped or pasted into the view for the app, placing templates, deleting a step and joining its neighbours, group and ungroup, text editing in place, and nodes that fit their text |
| **Keyboard** | Arrow keys to move on the grid, Tab and Ctrl+arrows to go to the next element or the neighbor (along links first), Ctrl+Shift+arrows to go to the parent, the children and the siblings, Alt+Shift+arrows to move a branch, typing to start editing (also with an IME), and keys that can be given to other commands |
| **Routes** | Orthogonal routes around obstacles and off the lines of other links, straight and curved lines, rounded corners, markers of any size, parallel links side by side, links that end at the frames of groups, ports that switch to the nearest side, links from an element to itself, jumps over crossing lines, routes edited by hand (Shift for angles of 45°), lines that stop in front of the names outside elements, and a router that can be replaced |
| **Layout** | Layered, tree, force and stack layouts in one undo step, trees and mind maps that their roots arrange again on every change, layouts inside groups from the inside out, groups that keep their children in a row or a column, and a layout that can be added by the app |
| **Palette** | Categories, type descriptions, recently used types, search, large previews, items of several elements made by users or the app, dragging from the palette, and from lists of the app into any view, placing with a press or with a dragged size, one after another when locked, dropping on links, quick add by keys, and icon sets from Iconify JSON, zip files and folders, with large sets read icon by icon when shown, and the comparison of two versions of a set |
| **Minimap** | The whole diagram in small, with a frame that moves the view |
| **Views** | Hiding elements (`HiddenIds`), dimming the others (`HighlightedIds`), and entering a group to edit only what is in it (`RootId`), without a change to the diagram |
| **Commands** | A registry of commands with keys for toolbars and menus of the app, a context menu event for right-click, long press and the menu keys, and a template of buttons beside the selection, buttons of node types (`Buttons`), and asking the user for an element (`PickAsync`) |
| **Export** | SVG, PNG and JPEG of the whole diagram, the chosen elements or an area, with images and fonts embedded, and SVG and PNG that carry the diagram and open again |
| **Touch** | Pan, pinch zoom, long press, and dragging from the palette or placing with taps |
| **Languages** | English and Japanese built in, others as data of the same shape |
| **Hosting** | Interactive Server, WebAssembly (also trimmed) and Auto; the core also runs without UI and with Native AOT |

## ☁️ AWS architecture diagrams

The Example shows how to draw AWS architecture diagrams with the official icons.  
The icons are not included. Download them and place them in the Example:  

1. Download the "Icon package" zip from [AWS Architecture Icons](https://aws.amazon.com/architecture/icons/).
2. Extract the SVG files into `AwsIcons/` at the root of the repository. Git ignores the folder.
3. Build and run the Example. The build copies the service, resource and group icons to the output folder, and the AWS page reads each icon when it is shown.

A zip can also be chosen with the file button on the page. When it replaces the icons, the page tells how many icons were added and removed, and how many elements use the removed ones.  
The page also makes a diagram from a list of resources in JSON (`Example.Client/Models/AwsInventory.cs`).  
Copy `Example.Client/Models/AwsDiagrams.cs` to use the same group looks, arrows, numbered callouts and rules in an application.  

## 📖 API

See the [API reference](Document/API.md) and the [specification](Document/SPEC.md).  

## 🌊 Mussel family

- [MusselChart](https://github.com/usausa/mussel-chart) - Charts
- [MusselSheet](https://github.com/usausa/mussel-sheet) - Input sheet
- [MusselCalendar](https://github.com/usausa/mussel-calendar) - Calendar
- [MusselDiagram](https://github.com/usausa/mussel-diagram) - Diagram editor
- [MusselGantt](https://github.com/usausa/mussel-gantt) - Gantt chart
