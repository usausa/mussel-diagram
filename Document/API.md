# MusselDiagram API reference

The components, `AddMusselDiagram` and what only the view uses (commands, templates, overlays, export, the viewport and the event arguments of the view) are in `MusselDiagram`. Everything else is in `MusselDiagram.Core`, which has no UI and also works on a server.

The behaviour is in the [specification](SPEC.md). Coordinates and sizes are in world coordinates (CSS pixels at 100% zoom, y pointing down) unless a row says screen pixels.

## 📋 MusselDiagramView

The view component. `Diagram` is required, and other attributes such as `class` and `id` go to the root element. Templates go in the child content. The root gets `data-attached` once its script is attached and the calls made before are applied, and loses it when the script is disposed. The roots of `MusselDiagramPalette`, `MusselDiagramMinimap` and `MusselDiagramDragSource` get it once their scripts are attached, and lose it when their scripts are disposed.

| Name | Type | Default | Description |
|---|---|---|---|
| `Diagram` | `Diagram` | required | The diagram to show and edit |
| `ReadOnly` | `bool` | `false` | Takes no editing operations |
| `PanEnabled`, `ZoomEnabled`, `SelectionEnabled`, `BoxSelectionEnabled`, `MoveEnabled`, `ResizeEnabled`, `ConnectEnabled`, `DropEnabled`, `TextEditEnabled`, `TooltipEnabled` | `bool` | `true` | Turn each built-in operation off |
| `CommitMode` | `DiagramCommitMode` | `Optimistic` | `Optimistic` shows the result without waiting for C#; `Wait` waits for the answer |
| `LinkType` | `string?` | `null` | The type of links drawn from ports that declare none; `null` uses `DefaultLinkType` of the schema, then the first link type |
| `WheelMode` | `DiagramWheelMode` | `Pan` | What the plain wheel does: `Pan` or `Zoom` |
| `WheelRequiresFocus` | `bool` | `false` | The view takes the wheel only while it has the focus, and leaves it to the page otherwise |
| `ViewportAnimationDuration` | `TimeSpan` | 200 ms | The time over which the zoom commands, fitting and centering move the view. `TimeSpan.Zero` moves it at once, and so does the OS setting for reduced motion |
| `ScrollBarsVisible` | `bool` | `false` | Bars that show which part of the diagram is visible. Dragging one pans |
| `BackgroundDragMode` | `DiagramBackgroundDragMode` | `BoxSelect` | What a left drag on the background does with a mouse or a pen: `BoxSelect`, `Pan` or `None`. Touch keeps its gestures |
| `Tool` | `DiagramTool` | `Select` | `@bind-Tool` follows the tool that the user picks in the palette. `Pan` pans with a left drag or a one-finger drag from anywhere, and clicks neither select nor edit. `BackgroundDragMode` is then not used. `Connect` draws links from the bodies of elements, by dragging or with two presses. `Place` places an element of `PlacingType` with a press, or with the dragged size by a drag, and returns to `Select` |
| `PlacingType` | `string?` | `null` | The name of the node or group type that `Tool` `Place` places; `@bind-PlacingType` follows the type that the user picks in the palette |
| `PlacingItem` | `DiagramPaletteItem?` | `null` | The palette item that `Tool` `Place` places, before `PlacingType`; `@bind-PlacingItem` follows the item that the user picks. Setting `PlacingType` to a name clears it |
| `ToolLocked` | `bool` | `false` | Keeps `Place` after an element is placed. Holding Ctrl (Cmd on Mac) does so for one press |
| `MinZoom`, `MaxZoom` | `double` | `0.05`, `8` | Zoom limits; `MinZoom` is greater than 0 |
| `DetailZoom` | `double` | `0` | Below this zoom, labels, ports, badges, element buttons and collapse buttons are hidden (`mussel-diagram-low-detail`) |
| `PageSize` | `DiagramSize?` | `null` | Page frames from the origin that cover the nodes and groups. Only the frames in view are drawn, and only the outer frame when a page is under 4 px on screen. Exports, fitting and snapping ignore them |
| `PanBounds` | `DiagramRect?` | `null` | The visible area stays inside this rectangle, which is centered when it is smaller than the view. Without a finite area, nothing is limited |
| `Background` | `RenderFragment?` | `null` | SVG of the app in diagram coordinates, above the grid and under the page frames and groups. The pointer does not hit it, fitting ignores it, and exports include it |
| `GridVisible` | `bool` | `false` | Shows the grid |
| `GridStyle` | `DiagramGridStyle` | `Dots` | `Dots` or `Lines` |
| `GridMajorInterval` | `int` | `4` | Every how many grid lines (and dots in both directions) a major line is drawn. `0` draws none |
| `GridMajorLineWidth` | `double` | `1` | Width in screen pixels of the major lines |
| `SnapToGrid`, `SnapToElements` | `bool` | `true` | Snapping to the grid, and to other elements with guides |
| `SnapTolerance` | `double` | `8` | Snapping distance in screen pixels |
| `ConnectionRadius` | `double` | `20` | Distance in screen pixels within which a port becomes the target of a connection |
| `LinkHitWidth` | `double` | `10` | Width in screen pixels of the hit area of links |
| `LivePreviewLimit` | `int` | `32` | Above this number of moving elements, only the frame of their bounds moves while dragging |
| `QuickAddSpacing` | `double` | `80` | Distance of an element added from a connect arrow or a port, and the space `InsertShiftEnabled` leaves |
| `InsertShiftEnabled` | `bool` | `false` | A node spliced into a link that is too short moves what follows it, by the missing space |
| `SearchNormalizer` | `Func<string, string>?` | `null` | Normalizes text before the palette and the type picker compare it |
| `RecentTypes` | `IReadOnlyList<string>?` | `null` | The names of the recently used types, newest first; `@bind-RecentTypes` keeps them in the app |
| `RecentTypeCount` | `int` | `5` | How many recently used types the palette and the type picker show; `0` turns them off |
| `Clipboard` | `DiagramClipboard?` | `null` | The clipboard of copy, cut and paste. Views given the same `new DiagramClipboard()` share it, also between diagrams with other schemas; `null` gives the view its own |
| `OsClipboardEnabled` | `bool` | `true` | Copy and cut also write to the OS clipboard, and paste reads it. `false` keeps them inside `Clipboard` |
| `Issues` | `IReadOnlyList<DiagramIssue>?` | `null` | Issues to show on the elements |
| `Overlays` | `IReadOnlyDictionary<string, DiagramOverlay>?` | `null` | State overlays by element ID |
| `HiddenIds` | `IReadOnlyCollection<string>?` | `null` | Elements the view leaves out, with their descendants and links; see Views of a diagram |
| `HighlightedIds` | `IReadOnlyCollection<string>?` | `null` | Dims every other element |
| `RootId` | `string?` | `null` | Shows only what is in this tree group; `@bind-RootId` follows `EnterGroup` and `ExitGroup` |
| `BadgeKinds` | `IReadOnlyList<DiagramBadgeKind>?` | `null` | Badge kinds of the overlays |
| `ChildContent` | `RenderFragment?` | `null` | `DiagramTemplate` and `DiagramSelectionTemplate` elements |

A `double` that is not finite counts as its default.

### Events

| Name | Arguments | Description |
|---|---|---|
| `SelectionChanged` | `IReadOnlyList<string>` | The selected element IDs. `Commands` already matches them. Keys that select (Tab, Ctrl+arrows, Ctrl+Shift+arrows) raise it on each press |
| `ToolChanged`, `PlacingTypeChanged`, `PlacingItemChanged` | `DiagramTool`, `string?`, `DiagramPaletteItem?` | The user picked an item of the palette, placed an element or pressed Esc |
| `RecentTypesChanged` | `IReadOnlyList<string>` | The names of the recently used types, after the user placed a type that changes them |
| `ViewportChanged` | `DiagramViewport` | `Zoom`, `Center` and `VisibleBounds`, when panning and zooming stop, and after the view moves to show what a key selected or moved |
| `ElementClicked`, `ElementDoubleClicked` | `DiagramElementPointerEventArgs` | `ElementId`, `Position`, `ShiftKey`, `CtrlKey`, `AltKey`, `MetaKey` |
| `BackgroundClicked`, `BackgroundDoubleClicked` | `DiagramPointerEventArgs` | `Position` and the modifier keys |
| `ContextMenuRequested` | `DiagramContextMenuEventArgs` | `ElementId`, `SelectedIds`, `Position`, `Anchor`, `Input` and `Version`; see Menus and selection buttons |
| `BadgeClicked` | `DiagramBadgeClickedEventArgs` | `ElementId` and `Badge`, for kinds with `Clickable` |
| `ElementButtonClicked` | `DiagramElementButtonClickedEventArgs` | `ElementId` and `Button`, for the `Buttons` of node types |
| `RootIdChanged` | `string?` | The view entered or left a group, or the group is no longer in the diagram, another diagram included |
| `Moving`, `Moved` | `DiagramMovingEventArgs`, `DiagramMovedEventArgs` | `ElementIds`, `Offset`, `ParentChanged`, `NewParentId` (`null` for the top level) and `TargetId` (the new parent of a drop on a node of an arranged tree, otherwise `null`) |
| `Resizing`, `Resized` | `DiagramResizingEventArgs`, `DiagramResizedEventArgs` | `ElementId` and `Bounds` |
| `Connecting`, `Connected` | `DiagramConnectingEventArgs`, `DiagramConnectedEventArgs` | `Source`, `Target`, `LinkType` and `PlacedElement` (from the type picker); `Connected` also has `LinkId` |
| `Reconnecting`, `Reconnected` | `DiagramReconnectingEventArgs`, `DiagramReconnectedEventArgs` | `LinkId`, `End` (`DiagramLinkEndSide`), `NewEnd`, and `Source`, `Target` and `LinkType` after the change |
| `Dropping`, `Dropped` | `DiagramDroppingEventArgs`, `DiagramDroppedEventArgs` | `ElementId` (of the new element), `Type`, `Bounds`, `ParentId`, `Value` and `SplitLinkId` |
| `Deleting`, `Deleted` | `DiagramDeletingEventArgs`, `DiagramDeletedEventArgs` | `ElementIds`, including the elements deleted along with them, and `IsCut` |
| `TextCommitting`, `TextCommitted` | `DiagramTextCommittingEventArgs`, `DiagramTextCommittedEventArgs` | `ElementId`, `Slot`, `OldText` and `NewText` |
| `Pasting`, `Pasted` | `DiagramPastingEventArgs`, `DiagramPastedEventArgs` | `Elements`, `IdMap` (old to new IDs) and `IsDuplicate` |
| `ExternalDataReceived` | `DiagramExternalDataEventArgs` | Files, text or a URL dropped on the view or pasted into it: `IsPaste`, `Files` (`IReadOnlyList<IBrowserFile>`), `HasText`, `Url` (`Uri?`), `Position`, `ElementId`, `GroupId` and `ReadTextAsync(maxAllowedSize)`. The files and the text can be read until the handler completes |
| `CommitRejected` | `DiagramCommitRejectedEventArgs` | `Operation` (`DiagramOperation`) and `Reason` (`DiagramReason`) |

The arguments of the before events (`…ing`) have `Cancel` and `Reason` (`string?`), and arrive after the declared rules and the app rules have passed. The arguments of the after events (`…ed`) have `Snapshot`, the snapshot after the change.  
`DiagramOperation`: `Move`, `Resize`, `Connect`, `Reconnect`, `Drop`, `Delete`, `TextEdit`, `Paste`, `Command`, `LabelMove` or `RouteEdit`.  
Arrow keys show a move at once and commit it as one `Move` 400 ms after the last press, or earlier when another key, a pointer press or a selection change comes or the focus leaves the view. Until then, `Diagram` keeps the positions before the move, as during a drag. A command of the app run by its key, such as a save on Ctrl+S, runs after that commit is answered.  
The app decides what to make of dropped and pasted data, and adds elements with `PlaceAsync`:  

```csharp
private async Task ReceiveAsync(DiagramExternalDataEventArgs e)
{
    foreach (var file in e.Files.Where(static x => x.ContentType.StartsWith("image/", StringComparison.Ordinal)))
    {
        await using var stream = file.OpenReadStream(maxAllowedSize: 10 * 1024 * 1024);
        var url = await UploadAsync(stream);
        await view.PlaceAsync([new DiagramNode { Type = "picture", Bounds = new DiagramRect(0, 0, 160, 120), Label = file.Name, Icon = url }], e.Position);
    }
}
```

### Members

| Name | Description |
|---|---|
| `SelectedIds`, `SelectAsync(ids)`, `ClearSelectionAsync()` | The selection |
| `Viewport`, `Zoom`, `Center`, `SetViewportAsync(zoom, center)` | The visible area (`DiagramViewport`, `null` until the view reports it), the zoom and the center |
| `ZoomToFitAsync()`, `ZoomToSelectionAsync()`, `CenterOnAsync(id)` | Fitting and centering |
| `OpenTypePickerAsync(position)` | Opens the type picker for quick add at a position, or at the pointer when `null` |
| `PlaceAsync(elements, at)` | Adds elements such as a template as a paste with a position does: new IDs, the center at `at` on the grid (the middle of the view when `null`), the innermost tree group there that accepts them all as the parent, the nesting and count rules, `Pasting` and `Pasted`, the placed elements selected, and one undo step. A parent outside the elements is ignored, and elements that break the structure throw `DiagramException`. Returns `false` when nothing was placed: rejected, canceled, a read-only view, or no node or group |
| `CreatePaletteItem(name)` | Makes a `DiagramPaletteItem` from what a copy of the selection holds; `null` when nothing can be copied |
| `PickAsync(condition, cancellationToken)` | Lets the user press an element that meets the condition, and returns its ID; `null` when it is given up with Esc, another call or another diagram |
| `Commands` | The `DiagramCommandRegistry` of the view |
| `ExportSvgAsync(options, cancellationToken)`, `ExportImageAsync(options, cancellationToken)` | Export; see Export |
| `FocusAsync()` | Gives the view the focus |

`ZoomToFitAsync()`, `ZoomToSelectionAsync()`, `CenterOnAsync(id)` and the `EditText` command wait until the changes so far are drawn, so they can follow a change such as `ArrangeAsync` or `Add`.  

### Views of a diagram

`HiddenIds`, `HighlightedIds` and `RootId` belong to the view. They do not change the diagram and are not saved. Pass a new list to change one.

```razor
<MusselDiagramView @ref="view" Diagram="diagram" HiddenIds="hidden" HighlightedIds="highlighted" @bind-RootId="root" ElementButtonClicked="RunAsync" />

@code {
    private MusselDiagramView view = default!;

    private string? root;

    private IReadOnlyCollection<string> hidden = [];

    private IReadOnlyCollection<string> highlighted = [];

    // Only the devices of one site
    private void Filter(string site) =>
        hidden = [.. diagram.Snapshot.Nodes.Where(x => (x.Data as Device)?.Site != site).Select(x => x.Id)];

    // A node and what it depends on
    private void Highlight(string id) =>
        highlighted = [id, .. diagram.Snapshot.GetUpstream(id).Select(x => x.Id)];

    // A field that refers to a node of the diagram
    private async Task ChooseAsync(Settings settings) =>
        settings.DatabaseId = await view.PickAsync(x => x.Type == "database") ?? settings.DatabaseId;

    private Task RunAsync(DiagramElementButtonClickedEventArgs e) => StartAsync(e.ElementId);
}
```

### Templates

```razor
<MusselDiagramView Diagram="diagram">
    <DiagramTemplate Type="task" Context="item">
        <rect width="@item.Width" height="@item.Height" rx="4" />
        <text x="8" y="20">@item.Label</text>
    </DiagramTemplate>
</MusselDiagramView>
```

`DiagramTemplate` has `Type` (the type name) and `ChildContent` (`RenderFragment<DiagramTemplateContext>`). `DiagramTemplateContext`: `Element` (the node), `Width`, `Height`, `Label`, `Texts` and `Data`. The origin is the top left of the element.  
Templates are for node types. The view still draws the ports and the tooltip. A template renders again only when its node changes. An element with `data-slot="<slot name>"` is edited in place, and an element with the class `mussel-diagram-shape` gets the built-in looks (states, issues and render overrides).  

### Menus and selection buttons

```razor
<MusselDiagramView @ref="view" Diagram="diagram" ContextMenuRequested="OpenMenu">
    <DiagramSelectionTemplate Context="selection">
        <button @onclick="DeleteAsync">Delete @selection.SelectedIds.Count</button>
    </DiagramSelectionTemplate>
</MusselDiagramView>
```

`ContextMenuRequested` comes for a right-click, a long press on the background released without moving, and the ContextMenu and Shift+F10 keys. Before it, a right-click on an element that is not selected selects only that element, and a right-click or a long press on the background clears the selection. A view without a handler keeps the menu of the browser and the long press as before.  
`DiagramContextMenuEventArgs`: `ElementId` (the element under the pointer; `null` for the background and the keys), `SelectedIds`, `Position` (in the diagram; the middle of the selection for the keys), `Anchor` (`DiagramAnchor` with `Left`, `Top`, `Width` and `Height` in the viewport: the pointer, or the visible bounds of the selection for the keys), `Input` (`DiagramInput`: `Mouse`, `Pen`, `Touch` or `Keyboard`) and `Version` (`DiagramSnapshot.Version` at that moment). Commands act on the selection and the diagram when they run; compare `SelectedIds` and `Version` to tell an old menu.  
`DiagramSelectionTemplate` has `ChildContent` (`RenderFragment<DiagramSelectionContext>`). `DiagramSelectionContext`: `SelectedIds`, `Elements` and `Bounds` (in the diagram). The view places it 32 px above the middle of the selection, below it when there is no room, at the same size at any zoom, and hides it while dragging, editing text and choosing a type, and while the selection is outside the view. It renders again when the selection, the diagram or the states of the commands change. Pressing it starts no selection or drag, and keys pressed there are not commands.  

## 🧰 MusselDiagramPalette

Other attributes such as `class` and `id` go to the root element.  

| Name | Type | Default | Description |
|---|---|---|---|
| `View` | `MusselDiagramView?` | required | The view to place into; nothing is drawn while it is `null` |
| `Categories` | `IReadOnlyList<string>?` | `null` | Shows only these categories |
| `Items` | `IReadOnlyList<DiagramPaletteItem>?` | `null` | Items to place besides the types |

`DiagramPaletteItem`: `Id` (created when not set), `Name` (required), `Category`, `Description` and `Elements`. The app keeps the list, for example with `DiagramJson.WritePaletteItems`; see JSON.  

## 🗺️ MusselDiagramMinimap

The whole diagram in small, with a frame around the visible area. The app gives it a place and a size with CSS, beside or over the view but not in its child content. Other attributes such as `class` and `style` go to the root element.  

| Name | Type | Default | Description |
|---|---|---|---|
| `View` | `MusselDiagramView?` | required | The view to show and move; nothing is drawn while it is `null` |

Dragging the frame moves the view, pressing outside the frame centers the view there, and the wheel zooms about the center of the view. `PanEnabled`, `ZoomEnabled`, `MinZoom`, `MaxZoom` and `PanBounds` of the view apply, and the view raises `ViewportChanged`.  
Nodes and groups are boxes in the colors of their `Look`, or of their type. Links are not drawn.  

## 🖐️ MusselDiagramDragSource

Wraps HTML of the app so that a drag into a view starts from it. It does not name a view: the view under the pointer takes it. A view that does not register the type, is read-only, has `DropEnabled` off, awaits an answer or waits for `PickAsync` shows the not-allowed cursor instead. Other attributes such as `class` and `id` go to the root element.  

| Name | Type | Default | Description |
|---|---|---|---|
| `Type` | `string` | required | The type of the element to place |
| `Value` | `string?` | `null` | Passed to `Dropping`, `Dropped` and `CreateContent` of the type |
| `ChildContent` | `RenderFragment?` | `null` | The content to drag from |

## ⌨️ Commands

`DiagramCommandRegistry` is a view's registry of commands.  

| Name | Description |
|---|---|
| `this[name]`, `TryGet(name, out command)`, `All` | The commands |
| `Add(command)`, `Remove(name)` | Commands of the app |
| `SetKeys(name, keys)` | Replaces the keys of a command and takes them away from the other commands; an empty list removes them |
| `SetCanExecute(name, canExecute)` | Adds a check to a built-in command; both must allow it |
| `SetExecute(name, execute)` | Replaces what a built-in command does |
| `ExecuteAsync(name, argument)` | Runs a command with the current selection |
| `Changed` | The enabled or checked state of a command changed; also after `Add`, `Remove`, `SetKeys` and `SetExecute`, and when the view gets another `Diagram` whose options differ |

`DiagramCommand` has `Name`, `DisplayName`, `Keys`, `IsEnabled`, `IsChecked`, `CanExecute`, `GetIsChecked` and `Execute`. The functions receive `DiagramCommandContext`: `View`, `Diagram`, `SelectedIds` and `Argument`.  
`DiagramCommands` holds the names of the built-in commands: `Undo`, `Redo`, `Delete`, `DeleteAndReconnect` (deletes and joins each link that entered the deleted elements to the ends reached through them, within the connection rules), `Cut`, `Copy`, `CopyImage` (a PNG of the selection, or of the diagram, to the OS clipboard), `Paste`, `PasteInPlace`, `Duplicate`, `SelectAll`, `ClearSelection`, `InvertSelection`, `SelectNodes` (with the groups), `SelectLinks`, `SelectUpstream`, `SelectDownstream`, `SelectConnected`, `EditText`, `QuickAdd`, `ChangeType` (opens the type picker, and keeps the ID, the center, the texts and the links), `ConnectSelected` (from the first of the two selected elements to the second), `Group`, `Ungroup`, `CreateOverlayGroup`, `AddMembers`, `RemoveMembers`, `BringToFront`, `SendToBack`, `BringForward`, `SendBackward`, `AlignLeft`, `AlignCenter`, `AlignRight`, `AlignTop`, `AlignMiddle`, `AlignBottom`, `DistributeHorizontally`, `DistributeVertically`, `ToggleLock`, `ResetLabels`, `ResetRoutes`, `ZoomIn`, `ZoomOut`, `ResetZoom`, `ZoomToFit`, `ZoomToSelection`, `NextIssue`, `PreviousIssue`, `MoveLeft`, `MoveRight`, `MoveUp`, `MoveDown`, `MoveLeftLarge`, `MoveRightLarge`, `MoveUpLarge`, `MoveDownLarge`, `MoveLeftByPixel`, `MoveRightByPixel`, `MoveUpByPixel`, `MoveDownByPixel`, `SelectNext`, `SelectPrevious`, `SelectLeft`, `SelectRight`, `SelectUp`, `SelectDown`, `SelectParent`, `SelectFirstChild`, `SelectPreviousSibling`, `SelectNextSibling`, `ToggleCollapse`, `ExpandAll`, `CollapseAll`, `MoveBranchUp`, `MoveBranchDown`, `MoveBranchLeft`, `MoveBranchRight`, `EnterGroup` and `ExitGroup`. The arguments are a type name for `Group`, `CreateOverlayGroup` and `ChangeType` (which then changes the type without the picker), and a `DiagramPoint` for `QuickAdd` and `Paste`.  
Keys are strings such as `Ctrl+Shift+Z`, with the modifiers `Ctrl`, `Alt` and `Shift`. `Control`, `Meta` and `Cmd` are read as `Ctrl`, and a key with another modifier never matches. On Mac, `Ctrl` matches ⌘; a key pressed with the Control key of a Mac or with the Windows key matches no command. `DiagramCommand.Keys` returns the keys in the form the registry keeps: `Ctrl` for `Control`, `Meta` and `Cmd`, the modifiers in the order `Ctrl`, `Alt`, `Shift`, and the key in capitals or in the case of its name (`Enter` for `enter`, `F2` for `f2`).  
The key is a letter, a digit, a symbol, `Plus`, `Minus`, `Space` or a name of `KeyboardEvent.key` such as `Enter`, `ArrowUp`, `F2` or `Pause`, in any case. `+` and `-` are read as `Plus` and `Minus`, and `=` and `_` with `Ctrl` as `Plus` and `Minus`. A key is compared in capitals one character at a time; a character whose capital is longer, such as ß, stays as it is, and the ı key is written as I. With Shift, a letter with capital and small forms keeps `Shift` (`Ctrl+Shift+Ä`); any other character, such as a digit, a symbol, kana, Hangul or an Arabic letter, is written as the character it types, without `Shift` (`Ctrl+!` on a US keyboard), and `Plus` and `Minus` are written without `Shift`. With Alt, a letter or a digit is the key pressed, and Shift is written (`Alt+1`, `Alt+Shift+1`).  
A check added to `EditText` with `SetCanExecute` also decides whether typing starts editing.  
To go to the neighbors with the plain arrows, as in a mind map, give the arrows to the select commands; the move commands lose them:  

```csharp
view.Commands.SetKeys(DiagramCommands.SelectLeft, ["ArrowLeft", "Ctrl+ArrowLeft"]);
view.Commands.SetKeys(DiagramCommands.SelectRight, ["ArrowRight", "Ctrl+ArrowRight"]);
view.Commands.SetKeys(DiagramCommands.SelectUp, ["ArrowUp", "Ctrl+ArrowUp"]);
view.Commands.SetKeys(DiagramCommands.SelectDown, ["ArrowDown", "Ctrl+ArrowDown"]);
```

## 🧱 Diagram

The model. It works without a view. Writing is not thread-safe.  

| Name | Description |
|---|---|
| `new Diagram(schema)`, `new Diagram(schema, snapshot)` | An empty diagram, or one that starts from a snapshot, with an empty history |
| `Schema` | The `DiagramSchema`; setting it replaces it and keeps the snapshot and the history |
| `Options` | The `MusselDiagramOptions` the diagram and its views follow, set when the diagram is made. If not set, the registered ones once a view shows the diagram, and the built-in languages until then |
| `Snapshot`, `Find(id)` | The current `DiagramSnapshot`, and an element of it |
| `Add(element)`, `Delete(ids)`, `Replace(element)` | Adds, deletes, and replaces with a record made by `with`. A link with an automatic route keeps the route it has now, whatever the `Route` of the record |
| `Merge(elements)` | Adds the elements with new IDs and replaces those with known ones, in any order, as one change and one undo step. Elements that are not given stay. Sizes of groups, trees and routes are computed once at the end |
| `Move(ids, offset)`, `Resize(id, bounds)` | Moves (descendants, members and what tree links reach follow, parents stay) and resizes |
| `Connect(link)`, `Reconnect(linkId, side, end)` | Adds a link, and moves one end (`DiagramLinkEndSide`: `Source` or `Target`) |
| `SetParent(ids, parentId)`, `SetMembers(groupId, memberIds)` | Changes parents (`null` for the top level), and the members of an overlay group |
| `BringToFront(ids)`, `SendToBack(ids)`, `BringForward(ids)`, `SendBackward(ids)` | Changes the order in the layer |
| `ArrangeAsync(layout, groupId, options, cancellationToken)` | Places the elements by a layout; see Layout |
| `BeginUpdate()` | An `IDisposable` scope; the changes inside become one change when the outermost scope ends |
| `Changed` | `DiagramChangedEventArgs` after each change; not raised when nothing differs in the end. See below |
| `CanUndo`, `CanRedo`, `Undo()`, `Redo()`, `UndoLimit`, `ClearHistory()` | Undo; `UndoLimit` is 100 by default |
| `Validate()` | The issues (`DiagramIssue`) of the current snapshot |
| `Save(stream)`, `SaveAsync(stream)`, `ToJson()` | Writes the current snapshot as JSON |
| `ToJson(snapshot)` | Writes a kept snapshot as JSON, with the schema of this diagram |
| `Load(stream)`, `LoadAsync(stream)`, `LoadJson(json)` | Replaces the contents with JSON, and returns the issues of what was fixed. A stream may also be a PNG or SVG exported with `EmbedDiagram`. Throws `DiagramException` when the text is not a diagram, its version is missing, less than 1 or newer, or an image has no diagram or one over 64 MiB after decompression. The size of JSON and SVG is not limited: limit the stream in the app when it comes from outside |
| `IsModified`, `MarkSaved()` | Whether the contents changed since `MarkSaved`; routes the router gives later and sizes the view measures do not set it |
| `GetPorts(id)` | The ports of an element (`DiagramPort`) with their positions |
| `GetLinkGeometry(id)` | `DiagramLinkGeometry`: `Points`, `SourcePoint`, `TargetPoint`, `SourceAngle` and `TargetAngle` (the direction each end marker points, in degrees: 0 right, 90 down), and `Path` (shortened at ends with markers, rounded at bends by the corner radius, and with the jumps over crossing links) |

Every writing method takes an optional `DiagramWriteOptions`: `Tag` (any object, given back in `Changed`) and `History` (`DiagramHistoryMode`: `Record`, `Skip` or `Merge`). `BeginUpdate` takes it too, and the outermost scope decides.  
Inside a scope too, each call leaves a complete diagram: `Move` out of a manually sized group makes that group grow, even when `SetParent` follows. To carry elements into another group, change `ParentId` and `Bounds` together with `Merge`, with the `Bounds` of their descendants.  
A write that breaks the structure (duplicate IDs, missing ends, parents or members, a member listed twice, a cycle of parents, a group whose kind differs from its type or changes, an overlay group without members, data that is not the registered data type or `JsonElement`, boxes outside ±1e12, sizes that are not positive) throws `DiagramException` and leaves the snapshot as it was.  

`DiagramChangedEventArgs`:  

| Name | Description |
|---|---|
| `Before`, `After` | The snapshots |
| `Origin` | `DiagramChangeOrigin`: `User`, `Api`, `Undo`, `Redo` or `Load`. Routes the router gives later and sizes the view measures, also right after it first shows the elements, come as `Api` |
| `Tag` | The tag of the write, or `null` |
| `Added`, `Deleted`, `Updated` | The element IDs; empty with `IsReset` |
| `GetChanges(id)` | `DiagramChangeParts` flags of an updated element: `Position`, `Size`, `Ends`, `Parent`, `Members`, `Label` (also for `LabelSizes`), `Data`, `Order`, `Route` (also for `RouteState` and `RouteError`), `Look` and `Collapsed`; `None` when only its icon, lock or permissions changed, or only the type of a node, a group or a shared item |
| `IsReset` | Everything changed (loading) |

`DiagramJson.Write(stream, snapshot, schema)`, `DiagramJson.Read(stream, schema)` (a `DiagramLoadResult` with `Snapshot` and `Issues`) and their `…Async` forms do the same without a `Diagram`. Where a `Diagram` computes routes later (in the browser, or where there is a synchronization context), `Read` does not ask the router of the app and computes the built-in routes for up to 20 ms, as loading a `Diagram` does, and the links left come back provisional until a `Diagram` made from the snapshot routes them; elsewhere it waits for every route.  

## 📸 DiagramSnapshot

An immutable state of the diagram, readable from any thread.  

| Name | Description |
|---|---|
| `Version` | Grows by 1 with each change |
| `Nodes`, `Groups`, `Links`, `SharedItems` | The elements, in stacking order |
| `Find(id)`, `Contains(id)` | An element by ID |
| `GetLinks(id, direction, portId)` | The links of an element (`DiagramLinkDirection`: `In`, `Out` or `Both`), optionally of one port |
| `GetPredecessors(id)`, `GetSuccessors(id)` | The elements one link before and after |
| `GetUpstream(id)`, `GetDownstream(id)` | The elements reached against and along the links |
| `Cycles`, `GetUnreachable(startIds)`, `GetUnreachable(schema)` | The elements in cycles, and the nodes and linked groups not reachable from the given ones (or from the elements of `Start` types) |
| `GetParent(id)`, `GetChildren(id)`, `GetAncestors(id)`, `GetDescendants(id)`, `TopLevel` | The tree |
| `GetMembers(groupId)`, `GetOverlayGroups(id)` | Overlay groups |
| `GetReferrers(sharedItemId, schema)`, `GetUnusedSharedItems(schema)` | Shared items and the elements that refer to them |
| `Validate(schema)` | The whole-diagram check |

## 🧩 Elements

All elements are records, and an ID is created when none is given.  

| Type | Members |
|---|---|
| `DiagramElement` | The abstract base of the elements: `Id`, `Type`, `Data` |
| `DiagramBox` | The abstract base of nodes and groups: `Bounds` (`DiagramRect`; the open size while collapsed), `ParentId`, `Label`, `Texts`, `LabelSizes` (`DiagramSize` by slot name: the labels outside the shape, as the view measured them), `Icon`, `Look` (`DiagramBoxLook`), `Locked`, `Permissions`, `Collapsed` (hides what its tree links reach, and the contents of a group of a `Collapsible` type) |
| `DiagramNode` | A `DiagramBox` with `Attachment` (`DiagramAttachment?`: `Side` and `Ratio` from 0 to 1), its place on the frame of its parent tree group |
| `DiagramGroup` | A `DiagramBox` with `Kind` (`DiagramGroupKind`: `Tree` or `Overlay`) and `MemberIds`. Overlay groups have no `Bounds` or `ParentId` of their own; their `Bounds` is computed |
| `DiagramLink` | A `DiagramElement` with `Source`, `Target` (`DiagramLinkEnd` with `ElementId` and `PortId`), `Route` (`DiagramPoint` list), `RouteState` (`DiagramRouteState`: `Provisional`, `Routed`, `Failed` or `Manual`), `RouteError`, `Label`, `Texts`, `LabelPositions` (`DiagramLinkLabelPosition` by slot name: `Along`, a ratio of the length at `Middle` and the distance from the end at `Source` and `Target`, and `Offset`), `Look` (`DiagramLinkLook`), `Locked`, `Permissions` |
| `DiagramBoxLook` | `Fill`, `Stroke`, `StrokeWidth`, `Dash`, `TextColor`. `null` uses the look of the type |
| `DiagramLinkLook` | `Stroke`, `StrokeWidth`, `Dash`, `SourceMarker`, `TargetMarker` (`DiagramMarker`), `MarkerSize`, `Form` (`DiagramLineForm`), `CornerRadius`, `Jump` (`DiagramLineJump`). `null` uses the link type |
| `DiagramSharedItem` | A `DiagramElement` with `Label` |
| `DiagramPort` | Computed: `Id`, `Direction` (`DiagramPortDirection`: `In`, `Out` or `Both`), `Kind`, `Side` (`DiagramSide`), `Position`, `Label`, `Visibility` |

`Texts` is an `ImmutableDictionary<string, string>` by slot name. `Icon` is `prefix:ID` of an imported icon or an image URL; empty means no icon, not even that of the type. `Data` is the registered data type, a `JsonElement`, or `null`.  
Colors of a look are `#` hex, color names, color functions such as `rgb()`, or `var(--name)`; other values throw `DiagramException`. Widths are finite and 0 or more.  
`Permissions` is a `DiagramPermissions?` with the flags `Select`, `Move`, `Resize`, `Delete`, `Connect` and `EditText`; when set, it replaces the permissions of the type. `Locked` stops everything except `Select`.  
A link with `RouteState` `Manual` has a hand-made route. To give one, add or replace the link with the points in `Route` and `RouteState = DiagramRouteState.Manual`; the end points move onto the elements, and a route that cannot be fitted is computed. Replacing a link with `Route = []` computes its route again, a hand-made one included:  

```csharp
diagram.Replace(link with { Route = [new(200, 140), new(260, 140), new(260, 300), new(320, 300)], RouteState = DiagramRouteState.Manual });
diagram.Replace(link with { Route = [] });
```

`DiagramPoint` (`X`, `Y`), `DiagramSize` (`Width`, `Height`), `DiagramRect` (`X`, `Y`, `Width`, `Height`, with `Right`, `Bottom`, `Center`, `Offset` and `Intersects`) and `DiagramThickness` (`Left`, `Top`, `Right`, `Bottom`) are value types.  

## 🧾 DiagramSchema

An immutable record.  

| Name | Description |
|---|---|
| `NodeTypes`, `GroupTypes`, `LinkTypes`, `SharedItemTypes` | The types |
| `Categories` | `DiagramCategory`: `Name`, `DisplayName` and `Collapsed`, in palette order |
| `IconSets` | `DiagramIconSet`; see Icons |
| `Presets` | `DiagramPreset`: a `Name` and a `DiagramLook` that types refer to |
| `Renames` | `ImmutableDictionary<string, string>`: new names by the old names of types and icons (`prefix:id`). Elements with an unregistered old name get the new one on loading, pasting, `PlaceAsync` and replacing the schema |
| `PortKinds` | `DiagramPortKind`: the `Name` of a port kind, its `Stroke`, and the `StrokeWidth` of its links. A link between two kinds has the error color |
| `DefaultLinkType`, `DefaultGroupType` | Type names |
| `GridSize` | Grid spacing (default 10): the grid of the view, snapping, and the bends of orthogonal routes, which also keep off the lines of other links by it. `0` turns the rounding off and hides the grid |
| `Router` | `IDiagramRouter?`; the built-in router when `null` |
| `Layout` | `IDiagramLayout?`; the layout of `ArrangeAsync` without one, `DiagramLayeredLayout` when `null` |
| `Rules` | `DiagramAppRules`; see App rules |

### Types

| Type | Members |
|---|---|
| `DiagramType` | The abstract base of the types: `Name`, `DisplayName`, `Description` (plain text for the tooltips of palette items and under the type picker), `Category`, `SearchWords`, `DataType` (`JsonTypeInfo?`), `DefaultData`, `GetReferences` (the shared item IDs in the data), `Permissions` (all by default) |
| `DiagramBoxType` | The abstract base of node and group types: `Look`, `Size`, `MinSize`, `MaxSize` (`null` for no limit; both limit resizing by hand), `Sizing` (`DiagramSizing`: `Manual` or `Content`; a `Content` node takes the size of the text of its inside slots, and a `Content` group the size of its children), `Slots`, `Ports`, `RowHeaderHeight` and `RowHeight` (20) for port rows, `GetPorts` (ports from the data), `ConnectsAsWhole`, `InPalette`, `CreateContent`, `AllowedParents`, `TopLevel`, `StayInParent`, `MoveAxis` (`DiagramMoveAxis`: `Both` (default), `Horizontal` or `Vertical`; a drag, align and distribute move its elements only along that axis, and a commit off the axis is refused with `Permission`), `MaxCount`, `Required`, `Undeletable`, `Start`, `GetTooltip` |
| `DiagramNodeType` | A `DiagramBoxType` with `Attachable` (its nodes can be on the frame of their parent), `TreeArrangement` (`IDiagramTreeLayout?`: `DiagramTreeLayout` or `DiagramMindMapLayout`; arranges the tree under its nodes in every change, see Layout) and `Buttons` (`DiagramElementButton`) |
| `DiagramGroupType` | A `DiagramBoxType` with `Kind`, `Padding` (20, 40, 20, 20), `Header`, `AllowedChildren`, `AllowedMembers`, `MaxChildren` (`int?`, no limit by default; how many elements its tree groups take directly, those on the frame included), `FillHitTest`, `SelectsFirst` (`false`; a press inside selects the group first, and the next press the element), `Collapsible` (`false`; its tree groups collapse to their header band with a button in it), `Layout` (`IDiagramLayout?`, for its children when arranging) and `Arrangement` (`DiagramStackLayout?`, which places its children in every change); see Layout |
| `DiagramLinkType` | A `DiagramType` with `Look`, `Form` (`DiagramLineForm`: `Orthogonal`, `Straight` or `Curved`), `CornerRadius` (0, rounds the bends of polylines), `Jump` (`DiagramLineJump`: `None`, `Arc` or `Gap`, the form of the jumps over crossing links), `StubLength` (20), `ObstacleMargin` (10), `SourceMarker`, `TargetMarker` (`DiagramMarker`: `None`, `Arrow`, `OpenArrow`, `Circle` or `Diamond`), `MarkerSize` (10, the length of the markers of both ends; `0` draws none), `EndsAtGroup` (`false`; its links end at the frame of the outermost tree group around each end that does not hold the other end), `Slots` (`DiagramLinkLabelSlot`), `Router`, `AllowSelf`, `AllowDuplicate` (`false`), `AllowCrossParent`, `AllowCycles` (`true`), `Tree` (`false`; its links are tree links from the parent (source) to the child (target), and moving an element moves what its tree links reach), `GetTooltip` |
| `DiagramSharedItemType` | A `DiagramType` with `MaxCount`, `Required` and `Undeletable` |

`CreateContent` receives `DiagramCreateContext` (`Snapshot`, `Type` and the `Value` of a drag source) and returns `DiagramContent` (`Label`, `Texts` and `Data`). `GetTooltip` receives the element and returns text or `null`.  

| Type | Members |
|---|---|
| `DiagramLook` | `Shape` (`DiagramShape`: `Rectangle`, `Ellipse`, `Diamond` or `Path`), `CornerRadius` (px, for `Rectangle`), `Path` (in a 0–1 box), `Icon` (empty for no icon), `Fill`, `Stroke`, `StrokeWidth`, `Dash` (`DiagramDash`: `Solid`, `Dashed` or `Dotted`), `Preset`. A value that is `null` comes from the preset, then from the default: `Rectangle`, 0 and `Solid`. Colors are CSS colors or `var(…)` |
| `DiagramLabelSlot` | `Name`, `Placement` (`DiagramLabelPlacement`), `Format`, `Width`, `MaxLines`, `KeepWithNext` (words a line does not break after, such as AWS and Amazon), `Editable`, `DefaultText` |
| `DiagramLinkLabelSlot` | `Name`, `Placement` (`DiagramLinkLabelPlacement`: `Source`, `Middle` (default) or `Target`), `Distance` (from the end along the route, 12; not used at `Middle`), `Side` (`DiagramLinkLabelSide`: `On` (default) or `Beside`), `Format`, `Width` (none wraps only at line breaks), `MaxLines`, `KeepWithNext`, `Editable` (links are edited in place only when their type declares slots), `DefaultText` |
| `DiagramTextFormat` | `FontFamily`, `FontSize`, `FontWeight`, `Color`, `Alignment` (`DiagramTextAlignment`: `Start`, `Center` or `End`) |
| `DiagramPortDefinition` | `Id`, `Direction`, `Kind`, `Side`, `Ratio`, `Row`, `Offset`, `MaxLinks`, `Required`, `Accepts`, `Rejects`, `LinkType`, `SwitchGroup` (a name; when an element moves or changes its size, its links go to the nearest port with the same name), `Label`, `Visibility` (`DiagramPortVisibility`: `Always`, `WhileConnecting` or `Hover`) |
| `DiagramElementButton` | `Name`, `DisplayName` (the tooltip), `Side` (`Right`), `Icon`, `IsVisible` and `IsEnabled` (functions that receive the node) |
| `DiagramGroupHeader` | `Form` (`DiagramHeaderForm`: `TopLeft`, `TopCenter` or `NameOnly`), `IconSize`, `NameLeft`, `NameTop`, `NameAlignment` |

`DiagramLabelPlacement`: inside `TopLeft`, `Top`, `TopRight`, `Left`, `Center`, `Right`, `BottomLeft`, `Bottom`, `BottomRight`; outside `Above`, `Below`, `Before`, `After`; and `Header`. `DiagramSide`: `Top`, `Right`, `Bottom` or `Left`. `Row` places a port on the left or right side by the rows of the type.  

### App rules

`DiagramAppRules` holds synchronous functions. Each returns `DiagramRuleResult.Allow` or `DiagramRuleResult.Reject(text)` (`Allowed` and `Reason`).  

| Name | Receives | Decides |
|---|---|---|
| `CanConnect` | `DiagramConnectionContext`: `Snapshot`, `Source`, `Target`, `LinkType`, `Reconnecting` (the ID of the link when it already exists) | A connection |
| `CanNest` | `DiagramNestingContext`: `Snapshot`, `ElementId` or `Type`, `ParentId` | A parent, `null` for the top level |
| `CanDelete` | `DiagramDeletionContext`: `Snapshot`, `ElementIds` | A deletion |
| `InPalette` | `DiagramPaletteContext`: `Snapshot`, `Type` | Returns `bool` |
| `Check` | `DiagramSnapshot` | Returns issues for the whole-diagram check |

### Routing

`IDiagramRouter.RouteAsync(request, cancellationToken)` returns a `Task<DiagramRouteResult>`. A router that finishes synchronously gives the route at commit; one that does not gives a simple route first. The token is canceled when the result is no longer needed.  
`DiagramRouteRequest`: `Source` and `Target` (`DiagramRouteEnd` with `Position` and `Direction`), `Obstacles` (rectangles), `LinkType`, `Form` (of the link, after its `Look`) and `GridSize` (of the schema). `DiagramRouteResult`: `Points`, or `Error` with a reason. The points start at the position of `Source` and end at that of `Target`; loading and undo or redo compute other routes again. For links between the same two elements, the ends are the ones before the links are shifted, in the direction of the first of these links. Loops of an element to itself and hand-made routes are not asked for. When the router throws or is canceled, or the result is `null`, has fewer than two points or has a point that is not finite or lies beyond ±2e12, the link keeps the simple route as `Failed`.  

## 📐 Layout

`Diagram.ArrangeAsync(layout, groupId, options, cancellationToken)` places the elements and returns `DiagramArrangeResult` (`Outcome` and `Error`). `DiagramArrangeOutcome`: `Arranged`, `Changed` (the diagram changed while the layout ran, and nothing is applied), `Superseded` (a newer call took over) or `Failed` (`Error` from the layout, or a result the diagram does not accept). A canceled `cancellationToken` throws `OperationCanceledException`.  
Without `layout`, it uses the `Arrangement` or `Layout` of the group type when `groupId` is given, then `DiagramSchema.Layout`, then `DiagramLayeredLayout`. With `groupId`, only the children of that tree group move; anything else throws `DiagramException`.  
The result is one change (one undo), and keeps the top-left of what it places. A route in the result is kept when both ends match it; other links are routed again. Groups are placed from the inside out: their children first (by the `Layout` of their type when it has one), then the group takes the size of its children and padding (not under `MinSize`) and is placed as one node. A collapsed group comes as a node of the size of its header band, and its contents move with it. Links across group frames count as links between the groups that contain their ends. Overlay groups follow their members, and nodes on a frame stay on it with their links counting as the group's. Locked elements are placed too.  
The built-in layouts compute in slices so the view keeps responding, and snap node centers and group top-lefts to the grid.  

| Type | Members |
|---|---|
| `DiagramLayeredLayout` | Layers along the links: `Direction` (`DiagramLayoutDirection`: `Down`, `Right`, `Up` or `Left`), `Spacing` (30, in a layer) and `LayerSpacing` (60). Cycles are broken by reversing links, and link labels widen the gap of their layers |
| `DiagramTreeLayout` | A tree: `Direction`, `Spacing` (20) and `LevelSpacing` (60). Roots are the nodes without incoming links, a node with more than one parent goes under the first, and children keep their current order |
| `DiagramMindMapLayout` | A mind map: `Spacing` (20) and `LevelSpacing` (60). The children of a root go to its left and right, deeper nodes to the side of their parent |
| `DiagramForceLayout` | Forces between the nodes: `Iterations` (300) and `Spacing` (80). It starts from the current positions, so the same start gives the same result |
| `DiagramStackLayout` | Rows or columns: `Direction` (`DiagramStackDirection`: `Horizontal` or `Vertical`), `Wrap` (nodes in a line; 0 does not wrap), `Spacing` (20) and `Alignment` (`DiagramStackAlignment`: `Start`, `Center`, `End` or `Stretch`). The order follows the current positions |

`DiagramNodeType.TreeArrangement` takes `DiagramTreeLayout` or `DiagramMindMapLayout` (`IDiagramTreeLayout`, which an app cannot implement). A node of that type without an incoming tree link is a root, and what its tree links reach is arranged again in every change to the tree, in the same undo step; the root keeps its position.  
`DiagramGroupType.Arrangement` places the children of its groups again in every change that adds, deletes, moves, resizes, collapses or expands them. Only moving changes the order: dragging a child past another does, and resizing or collapsing it does not. With `Stretch`, the cross size of a line follows the child resized in the change, or else the largest child, and is not less than its children need: a node sized by its text needs the size of the text, and a group that of its children and its `MinSize`.  
`IDiagramLayout.ArrangeAsync(request, cancellationToken)` returns a `Task<DiagramLayoutResult>`, so an app can add a layout.  
`DiagramLayoutRequest`: `Nodes`, `Links` and `GridSize`. `DiagramLayoutNode`: `Id`, `Type`, `Bounds` (relative to the top-left of the parent, with outside labels), `IsGroup`, `Ports` (`DiagramLayoutPort`: `Id`, `Position` relative to the node and `Side`), `Children`, `Padding`, `MinSize` and `Layout` (of the group type). `DiagramLayoutLink`: `Id`, `Type`, `Source`, `SourcePort`, `Target`, `TargetPort` and `LabelSize`.  
`DiagramLayoutResult`: `Positions` (top-left, relative to the parent) and `Sizes` by ID, `Routes` by link ID, or `Error`. Elements not in `Positions` keep their place in their parent.  

## 🖼️ Icons

| Name | Description |
|---|---|
| `DiagramIconSet` | `Prefix` and `Icons` |
| `DiagramIcon` | `Id`, `Body` (the SVG content), `Load` (a function that reads the SVG file, used in place of `Body` the first time the icon is shown), `DarkBody` and `DarkLoad` (the same for dark backgrounds, shown under `.mussel-dark`), `Width`, `Height`, `Name`, `Category`, `SearchWords` |
| `DiagramIconImport.FromIconify(stream)` | Reads Iconify JSON, following aliases of aliases |
| `DiagramIconImport.FromZip(stream, prefix, map)`, `FromFolder(path, prefix, map)` | Reads SVG files. `map` makes `DiagramIconInfo` (`Id`, `Name`, `Category`, and `Dark` for the form for dark backgrounds of the icon with the same `Id`) from a relative path, or `null` to skip the file |
| `DiagramIconImport.FromFiles(paths, read, prefix, map)` | Lists SVG files without reading them and returns a `DiagramIconSet`. `read(path, cancellationToken)` returns the text of a file the first time its icon is shown |
| `DiagramIconImport.CreateNodeTypes(set, baseType, filter)`, `CreateGroupTypes(set, baseType, filter)` | A type per icon, named `prefix:ID` |
| `DiagramIconImport.Compare(previous, current)` | Returns a `DiagramIconChanges` with `Added` (the references `prefix:ID` in `current` but not in `previous`) and `Removed` (the other way round), each once and in ordinal order |

`FromIconify`, `FromZip` and `FromFolder` return a `DiagramIconImportResult` with `IconSet` and `Issues` (icons that could not be read, and what sanitizing removed). A stream that is not an Iconify icon set or a zip file throws `DiagramException`. An icon read later is not drawn when it cannot be read, and is not reported.  
`Compare` looks only at the prefixes and the IDs, so it does not read the icons of a set from `FromFiles`, and an icon whose content changed is in neither list. The references match the names of the types made from the icons and the `Icon` of elements. An icon renamed in a new version is in both lists.  

## 🔎 Issues and reasons

| Type | Members |
|---|---|
| `DiagramIssue` | `Severity` (`DiagramIssueSeverity`: `Error` or `Warning`), `Kind`, `Message`, `ElementIds`, `PortId`, `Slot`, `Arguments` |
| `DiagramReason` | `Kind` (`DiagramReasonKind`), `Message` |

`DiagramIssueKind`:  

| Group | Values |
|---|---|
| Whole-diagram check | `ConnectionRule`, `NestingRule`, `MaxCount`, `RequiredType`, `RequiredPort`, `MissingPort`, `MissingSharedItem`, `UnregisteredType`, `RejectedUrl`, `App` |
| Loading | `DuplicateId`, `MissingEnd`, `InvalidParent`, `InvalidMember`, `NoMembers`, `KindMismatch`, `InvalidSize`, `UnreadableData`, `InvalidLook`, `InvalidPermissions` |
| Sanitizing | `RemovedSvgContent`, `RejectedUrl`, `UnreadableIcon` |
| Export | `ImageNotEmbedded` |

`DiagramReasonKind`: `NoConnectionPoint`, `Direction`, `PortKind`, `Permission`, `Limit`, `SelfOrDuplicate`, `PeerType`, `CrossParent`, `Cycle`, `Count`, `Nesting`, `Changed`, `Canceled`, `TooLarge` (an image larger than the canvas limits), `Clipboard` (an image that could not be written to the OS clipboard) and `App`.  

## 🏷️ Overlays

| Type | Members |
|---|---|
| `DiagramOverlay` | `States` (names), `Style` (`DiagramRenderOverride`), `Badges` (`DiagramBadge` list) |
| `DiagramRenderOverride` | `Fill`, `Stroke`, `StrokeWidth`, `Dash`, `Opacity`; `null` keeps the look of the element. `Fill` and `Stroke` are CSS colors, as in a look (`#` hex, color names, color functions or `var(--…)`); other values are not used |
| `DiagramBadge` | `Kind`, `Text`, `Icon`, `Tone` (`DiagramBadgeTone`: `Default`, `Info`, `Success`, `Warning` or `Error`), `Tooltip` |
| `DiagramBadgeKind` | `Name`, `Corner` (`DiagramCorner`: `TopLeft`, `TopRight`, `BottomLeft` or `BottomRight`), `Order`, `Clickable` |

On links, badges line up at the middle of the route, after a label on the line there, and the corner is not used.  

## 💾 JSON

```json
{
  "format": "mussel-diagram",
  "version": 1,
  "groups": [{ "id": "vpc", "type": "aws:vpc", "kind": "tree", "x": 0, "y": 0, "width": 600, "height": 400, "label": "VPC" }],
  "nodes": [{ "id": "web", "type": "aws:Arch_Amazon-EC2", "x": 120, "y": 100, "width": 80, "height": 80, "parent": "vpc", "label": "Web" }, { "id": "db", "type": "aws:Arch_Amazon-RDS", "x": 320, "y": 100, "width": 80, "height": 80, "parent": "vpc", "label": "DB" }],
  "links": [{ "id": "l1", "type": "arrow", "source": { "element": "web" }, "target": { "element": "db", "port": "in" }, "route": [[200, 140], [320, 140]] }],
  "sharedItems": []
}
```

| Element | Fields |
|---|---|
| Node | `id`, `type`, `x`, `y`, `width`, `height`, `parent`, `attachment` (`side`: `top`, `right`, `bottom` or `left`, and `ratio`), `label`, `texts`, `labelSizes` (`width` and `height` by slot name), `icon`, `look`, `data`, `locked`, `permissions`, `collapsed` |
| Group | The fields of a node except `attachment`, and `kind` (`tree` or `overlay`) and `members`. An overlay group has no `x`, `y`, `width`, `height` or `parent` |
| Link | `id`, `type`, `source`, `target` (`element` and `port`), `route` (points as `[x, y]`, only when routed or hand-made), `openRoute`, `openBeside` and `openUnseen` (the route from before a collapse, the IDs of the links that lay on it and of the nodes near it that were already hidden, only on an automatic link that has one to get back), `manual` (`true` for a hand-made route), `label`, `texts`, `labelPositions` (`along`, `x` and `y` by slot name), `look`, `data`, `locked`, `permissions` |
| Shared item | `id`, `type`, `label`, `data` |

Fields without a value and default values are not written, except `kind`, `x`, `y`, `width` and `height`. `permissions` is a list of names such as `["select", "move"]`. `look` has the members of the look in camel case, with names for `dash` (`solid`, `dashed`, `dotted`), the markers (`none`, `arrow`, `openArrow`, `circle`, `diamond`), `form` (`orthogonal`, `straight`, `curved`) and `jump` (`none`, `arc`, `gap`).  

A list of palette items is written with `DiagramJson.WritePaletteItems(stream, items, schema)` or `PaletteItemsToJson(items, schema)`, and read with `ReadPaletteItems(stream, schema)` or `ReadPaletteItems(json, schema)` (a `DiagramPaletteLoadResult` with `Items` and `Issues`). The stream methods have `…Async` forms.  

```json
{
  "format": "mussel-diagram-palette",
  "version": 1,
  "items": [{ "id": "p1", "name": "Queue", "category": "Mine", "elements": { "nodes": [{ "id": "n1", "type": "queue", "x": 0, "y": 0, "width": 120, "height": 60 }] } }]
}
```

## 🖼️ Export

`ExportSvgAsync` and `ExportImageAsync` return a `DiagramExportResult`: `Content` (a `Stream` at its start that the app disposes, or `null` when nothing was exported), `Error` (a `DiagramReason` of the kind `TooLarge`) and `Issues` (`ImageNotEmbedded` for images that could not be embedded).  
Until JS is attached to the view, and after the view is disposed, both throw `InvalidOperationException`. Once the view has `data-attached`, they work. An export still running when the view is disposed returns a result without `Content` and `Error`.  
Both wait up to 5 seconds for links whose routes are still being computed; links still waiting after that are drawn with their simple routes.  
Tooltips, classes and styles are not exported; `data-id` and `data-type` are kept. Colors, lines and text formats are written as attributes, so the SVG looks the same without the CSS and in apps such as Word. The language of the page goes in `xml:lang`, so a generic font such as `sans-serif` is the one of the page.  

| `DiagramSvgExportOptions` | Default | Description |
|---|---|---|
| `Margin` | `10` | Space around the bounds of the elements. A margin that is not finite counts as `10` |
| `Background` | `Transparent` | `DiagramExportBackground`: `Transparent` or `Theme` (the background color) |
| `IncludeOverlays` | `false` | States, render overrides, badges and issue badges |
| `EmbedFonts` | `false` | Embeds the fonts the page loaded with `@font-face` and the diagram uses |
| `ElementIds` | Empty | Exports only these elements, with the descendants of tree groups, the members of overlay groups and the links between them. IDs not in the diagram are ignored |
| `Bounds` | `null` | Exports this area in diagram coordinates as it is, without `Margin`, and cuts what sticks out. Bounds that are not finite or have no area count as not given |
| `EmbedDiagram` | `false` | Puts the JSON of what the view shows into the file, so that `Load` opens it again. With `ElementIds`, it holds the exported elements and the shared items they refer to |

With `ElementIds`, the area is the bounds of those elements plus `Margin`, and the background is cut to it; when none is left, `Content` is `null`. An overlay group is exported when all its members are. `Viewport.VisibleBounds` as `Bounds` and `Viewport.Zoom` as `Scale` export what the view shows at its size on the screen.  

`DiagramImageExportOptions` has the same members except `EmbedFonts` (fonts are always embedded), and also `Format` (`DiagramImageFormat`: `Png` or `Jpeg`, `Png` by default), `Scale` (`1`) and `Quality` (`0.92`, JPEG only). A `Scale` that is not a finite number above 0 counts as `1`, and a `Quality` that is not a number from 0 to 1 counts as `0.92`. JPEG always uses the `Theme` background and ignores `EmbedDiagram`.  

## 🌐 Languages

`MusselDiagramOptions.Cultures` maps culture names (case-insensitive) to `DiagramTexts`. The empty name (`DiagramTexts.English`) and `ja` (`JapaneseTexts.Default`) are built in.  
`services.AddMusselDiagram(options => …)` sets what applies to every diagram a view shows and registers the `MusselDiagramOptions`. A diagram with its own `Diagram.Options` follows those instead. It is optional; without it the built-in languages apply. The APIs that take no diagram (`DiagramJson.Read`, `DiagramIconImport`, `DiagramSnapshot.Validate`) use the built-in languages.  
Each item is looked up from the culture to its parents; a missing or empty item falls back, and English is the last resort. So a language can set only some items, and the built-in texts change with `with`.  

```csharp
builder.Services.AddMusselDiagram(options => options.Cultures["ja"] = JapaneseTexts.Default with { NoMatches = "該当なし" });
```

| `DiagramTexts` | Description |
|---|---|
| `Reasons` | The text for each `DiagramReasonKind`, used as it is |
| `Issues` | A format string for each `DiagramIssueKind`; a string that does not fit its arguments falls back to the English one |
| `Commands` | The display name of each built-in command, by name |
| `SearchPlaceholder`, `NoMatches` | The palette and the type picker |
| `RecentTypes` | The header of the recently used types in the palette |

`JapaneseTexts` is in `MusselDiagram.Languages.Japanese` of `MusselDiagram.Core`. A language of your own is written the same way.  

## 🎨 Theme

Link `_content/MusselDiagram/MusselDiagram.css` in the page head. Colors come from CSS variables, which an app changes from any selector and in any file order. `mussel-dark` on a container, or on the view, the palette or the minimap itself, switches to the dark values and to dark scrollbars (`color-scheme: dark`), the same class as the other Mussel libraries. A value an app sets on the element with `mussel-dark`, or on an element inside it, is used in both themes, so include `.mussel-dark` in the selector to change a dark value. A shared color set above that element, such as on `:root`, gives way to the dark values.  

With forced colors (`@media (forced-colors: active)`), the style sheet replaces these colors and the colors of elements with system colors, declared `!important` in `:where`. To change them there, an app uses `!important` in the same media query.  

These are shared with the other Mussel libraries. Their light defaults follow the look of each library, so set them on a container to give several libraries the same colors.  

| Variable | Use |
|---|---|
| `--mussel-primary-text`, `--mussel-secondary-text`, `--mussel-muted-text` | Labels and the headers of the palette; the items of the palette; the placeholder of the text editor and the text of empty lists |
| `--mussel-grid-line` | The grid |
| `--mussel-tooltip-background`, `--mussel-tooltip-border`, `--mussel-tooltip-text` | The type picker, rejection reasons, the text editor and the border of the search box of the palette |
| `--mussel-critical` | Errors, as the default of `--mussel-diagram-error-color`, `--mussel-diagram-not-allowed-color` and `--mussel-diagram-badge-error` |
| `--mussel-font-family` | Font family |

These are for the diagram only. Set them on `.mussel-diagram` or on a `class` given to the view; the view declares them on its own element, so a value on a container does not reach it. Set the palette ones on `.mussel-diagram-palette` or on a `class` given to the palette, and the minimap ones on `.mussel-diagram-minimap` or on a `class` given to the minimap.  

| Variable | Use |
|---|---|
| `--mussel-diagram-background` | The background of the view |
| `--mussel-diagram-font` | The font of the view |
| `--mussel-diagram-grid-color`, `--mussel-diagram-grid-major-color` | The grid, and its major lines |
| `--mussel-diagram-page-color` | The page frames (`PageSize`) |
| `--mussel-diagram-scroll-bar-color`, `--mussel-diagram-scroll-bar-hover-color` | The scroll bars (`ScrollBarsVisible`) |
| `--mussel-diagram-node-fill`, `--mussel-diagram-node-stroke`, `--mussel-diagram-text-color` | Shapes and labels without their own colors. The text color is also the `color` of the view, which icons drawn with `currentColor` follow |
| `--mussel-diagram-group-fill`, `--mussel-diagram-group-stroke` | Groups without their own colors |
| `--mussel-diagram-link-color`, `--mussel-diagram-link-width` | Links without their own look |
| `--mussel-diagram-link-label-background` | Behind link labels on the line (the background of the view when unset) |
| `--mussel-diagram-port-fill`, `--mussel-diagram-port-stroke` | Ports |
| `--mussel-diagram-selection-color`, `--mussel-diagram-handle-fill` | The selection frame, highlighted links and handles. The selection color also draws the keyboard focus of the view, the border of the search boxes of the type picker and the palette while they have the focus, and the selected elements in the minimap; the palette and the minimap declare it too |
| `--mussel-diagram-guide-color`, `--mussel-diagram-candidate-color`, `--mussel-diagram-drop-target-color`, `--mussel-diagram-not-allowed-color` | Guides, connection candidates, drop targets and places where an element cannot go |
| `--mussel-diagram-pending-opacity` | Elements awaiting a commit |
| `--mussel-diagram-dimmed-opacity` | Elements that `HighlightedIds` leaves out |
| `--mussel-diagram-error-color`, `--mussel-diagram-warning-color` | Elements with issues, and links between ports of different kinds (`PortKinds`) |
| `--mussel-diagram-badge-default`, `--mussel-diagram-badge-info`, `--mussel-diagram-badge-success`, `--mussel-diagram-badge-warning`, `--mussel-diagram-badge-error`, `--mussel-diagram-badge-text` | Badge tones and their text |
| `--mussel-diagram-palette-background`, `--mussel-diagram-palette-hover`, `--mussel-diagram-palette-shape-fill`, `--mussel-diagram-palette-shape-stroke` | The palette |
| `--mussel-diagram-minimap-background`, `--mussel-diagram-minimap-node-fill`, `--mussel-diagram-minimap-node-stroke`, `--mussel-diagram-minimap-group-fill`, `--mussel-diagram-minimap-group-stroke` | The minimap, and its nodes and groups without their own colors |
| `--mussel-diagram-minimap-frame-color`, `--mussel-diagram-minimap-cover-color` | The frame around the visible area in the minimap, and the cover outside it |

| Class or attribute | Use |
|---|---|
| `mussel-diagram`, `mussel-diagram-palette`, `mussel-diagram-minimap`, `mussel-diagram-drag-source` | The roots of the view, the palette, the minimap and the drag source |
| `data-attached` | Set on the root of the view when JS is attached and the first view calls are applied, and on the roots of the palette, the minimap and the drag source. The content of the view is hidden until then |
| `mussel-diagram-sink` | The transparent input in the view that has its focus (`document.activeElement`) and becomes the text editor when typing starts. The root of the view has `tabindex="-1"` and takes the focus only on touch and pen |
| `data-focus-ring` | Set on the root of the view while the keyboard focus ring shows |
| `mussel-diagram-node`, `mussel-diagram-group`, `mussel-diagram-link`, `mussel-diagram-port`, and `data-type` | Elements and their type names |
| `mussel-diagram-shape`, `mussel-diagram-link-line`, `mussel-diagram-icon`, `mussel-diagram-palette-icon` | The shape of a node or a group, the line of a link, and the icons in the view and in the palette |
| `mussel-diagram-link-label` with `data-placement` (`source`, `middle` or `target`), `data-side` (`beside`) and `data-offset` (moved), and `mussel-diagram-link-label-background` | The labels of a link at one place, and the background behind them |
| `data-template` | Nodes drawn by a template |
| `data-selected`, `data-not-allowed`, `data-candidate`, `data-drop-target`, `data-pending`, `data-split-target`, `data-reconnecting`, `data-editing` | Built-in states that the view sets while editing, also on a link that a dropped node splits, a link whose end moves and a label being written; hover is `:hover` |
| `mussel-diagram-error`, `mussel-diagram-warning`, `mussel-diagram-locked`, `mussel-diagram-unregistered` | Built-in states from issues, locks of nodes and groups, and unregistered types |
| `mussel-diagram-mismatched`, `data-highlighted` | Links between ports of different kinds, and the elements that are not dimmed |
| `mussel-diagram-fixed`, `mussel-diagram-unconnectable`, `mussel-diagram-fill-hit` | Elements that cannot move or connect (on a link, its labels cannot move), and groups whose fill is hit-tested |
| `data-direction` (`in`, `out` or `both`) and `data-kind` on ports | Ports by direction and kind |
| `data-hidden` and `data-revealed` on ports | Hidden ports, and those shown while a link end looks for a target |
| `mussel-diagram-palette-preview` | The large preview beside the palette |
| `mussel-diagram-palette-item`, `data-armed` and `data-placing` | Items of the palette, the item lifted by a long press on touch, and the item that the place tool places |
| `mussel-diagram-state-<name>` | States of overlays |
| `--mussel-diagram-override-fill`, `--mussel-diagram-override-stroke`, `--mussel-diagram-override-stroke-width`, `--mussel-diagram-override-dash`, `--mussel-diagram-override-opacity` | Render overrides, set on the element |
| `mussel-diagram-badge` and `data-tone` | Badges and their tones |
| `mussel-diagram-collapse` and `data-collapsed` | The button that collapses and expands an element, and the one of a collapsed element |
| `mussel-diagram-button`, `data-button` and `data-disabled` | The buttons of node types, their names, and the ones that cannot be used |
| `data-over` and `data-dragging` on the minimap | Set while the pointer is over the frame, and while it drags; CSS sets the cursor under them |
| `mussel-diagram-nodrag`, `mussel-diagram-nowheel` | Set by the app on elements in templates |
| `mussel-diagram-cursor` | An element that covers the view and shows the cursor while an operation runs |
| `mussel-diagram-space`, `mussel-diagram-panning`, `mussel-diagram-dragging`, `mussel-diagram-connecting`, `mussel-diagram-resizing-<n, s, e, w, ne, nw, se or sw>`, `mussel-diagram-selecting`, `mussel-diagram-not-allowed` | States of the root of the view while Space is held, while panning, moving, connecting, resizing and selecting with a box, and where the operation is not allowed; CSS sets the cursor of `mussel-diagram-cursor` under them |
| `mussel-diagram-dropping` | State of the root of the view while an item is dragged to it from a palette or a drag source |
| `mussel-diagram-receiving` | State of the root of the view while files, text or a URL that it receives are over it |
| `mussel-diagram-placing` | State of the root of the view with the place tool |
| `mussel-diagram-low-detail` | State of `.mussel-diagram-stage` while the zoom is below `DetailZoom` |

## ⚠️ Limits

| Item | Limit |
|---|---|
| Render mode | Needs an interactive render mode (Server, WebAssembly or Auto). Prerendering and static SSR show nothing in the first version |
| Size | The target is a diagram of 500 nodes, 50 groups and 600 links with a frame time under 16 ms (95th percentile) while dragging, panning and zooming |
| Messages | In Interactive Server, one message from the browser is at most 32 KB by default (`HubOptions.MaximumReceiveMessageSize`). A selection change sends every selected ID, so selecting more than about 1,500 elements with the default IDs, or fewer with longer IDs, needs a larger limit. Committing a text written in the view sends the whole text, so a text of more than about 30,000 characters (about 10,000 in Japanese) needs one too. A drop or a paste sends the name, the type, the size and the time of every file, so more than about 200 files at once need one as well |
| Export | Only in a browser, through the view. The image size is limited by the canvas of the browser |
| Icons | None are bundled. AWS icons are read from the package the user downloads |
| Text | Labels are plain text; HTML in labels is shown as text |

## 🚧 Not supported yet

Labels of nodes and groups that move on their own, rotation, and screen readers.
