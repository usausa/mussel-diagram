# MusselDiagram specification

The behaviour of the diagram. Parameters, types, theme variables and limits are in [API.md](API.md).

## 📚 Terms

| Term | Meaning |
|---|---|
| Diagram (`Diagram`) | The model that holds the elements. It works without a UI |
| Element | A node, link, group or shared item. Each has a type and an ID that is unique in the diagram |
| Node (`DiagramNode`) | An element with a position and a size, drawn as an icon or a shape |
| Port (`DiagramPort`) | A connection point on a node or a group. It has a direction (in, out or both) and a kind. Its position comes from the type and the size of the element |
| Link (`DiagramLink`) | A line between two ends. Both ends always attach to a node or a group, or to one of its ports. It has a type |
| Group (`DiagramGroup`) | A frame that gathers elements. Its kind (`Kind`) makes it a tree group or an overlay group |
| Tree group | A group with children. A child has one parent and moves with it (a subnet in a VPC) |
| Overlay group | A group drawn around the bounds of chosen elements. It is outside the parent tree and can enclose elements with different parents (an Auto Scaling group across Availability Zones) |
| Label | Text drawn on an element: the main label (`Label`) and the text of each slot the type declares (`Texts`) |
| Shared item (`DiagramSharedItem`) | An element that the view does not draw. Other elements refer to it by ID in their data (like a configuration node in Node-RED) |
| Type | A kind of element, registered by the app: look, default size, ports, label slots, data type, rules and maximum count |
| Schema (`DiagramSchema`) | The types, the palette categories, the icon sets and the app rules. A diagram has one |
| Icon set | Icons under one prefix. The app imports it and adds it to the schema |
| Rule | Whether a connection, nesting, move or delete is allowed. Rules declared in the types are checked the same way in the browser and in C#. Rules the app adds in C# are checked at commit |
| View (`MusselDiagramView`) | The component that shows and edits a diagram. It can be read-only |
| Palette | The component that lists the types and the items that can be placed. It sits apart from the view |
| Minimap | The component that shows the whole diagram in small, with the area the view shows |
| Type picker | A small list that opens over the view to find and choose a type. It adds an element from a link, an arrow or a port, and searches and places a type |
| Command | A named operation in the command registry, run by keys or by the toolbar and menus of the app |
| Commit | Writing the result of an operation to the model, with events before and after |
| Snapshot | The state of the model at one time. The model never changes in place: each change, undo and redo included, makes a new snapshot |
| World coordinates | One coordinate system for the whole diagram. Elements in nested groups use it too, not coordinates relative to their parent |
| Badge | A mark of state drawn over an element without changing the model |

| Interaction state | Meaning | Entered by |
|---|---|---|
| Idle | No operation | Loading, commit, undo, Esc |
| Pressed | Pressed, but not moved past the threshold. Neither the model nor the display changes | Pressing an element, a port, the background or a palette item |
| Dragging | The browser moves a preview: a move, a resize, a connection, a drop from the palette, a box selection, a pan or a pinch | Moving past the threshold |
| Awaiting commit | The commit is sent and the view waits for C#. Only with `Wait`; with `Optimistic` the view returns to idle at once | Release |
| Text editing | A label is edited in place | Double-click, F2, Enter, typing |

Esc or a lost pointer capture during a drag returns to idle without changing the model.

## 📦 Components and packages

| Package | Contents | References |
|---|---|---|
| `MusselDiagram.Core` | The diagram model, types and rules, validation, routing, undo, JSON reading and writing, icon import. No UI | .NET standard libraries only |
| `MusselDiagram` | The view, palette and minimap components, the command registry, JS and CSS | `MusselDiagram.Core` (the same version), `Microsoft.AspNetCore.Components.Web` |

With `MusselDiagram.Core` alone, a server, a worker or a command-line tool can create, validate and save diagrams.

| Component | Role |
|---|---|
| `MusselDiagramView` | The view. It draws the diagram and handles selection, moving, connecting, panning and zooming |
| `MusselDiagramPalette` | The palette. It lists the types and the items that can be placed, and places them on the view |
| `MusselDiagramMinimap` | The minimap. It shows the whole diagram in small, and pans and zooms the view |
| `DiagramCommandRegistry` | The command registry. Not a visual component. It holds the named operations and whether each is enabled |
| `MusselDiagramDragSource` | Wraps an HTML element of the app so that a drag into the view under the pointer can start from it (Palette) |

Each is used on its own.

- A view works alone. Without a palette, the app adds elements through the API
- A palette places into the one view passed as its parameter. A drag source takes no view and places into the view under the pointer. Both can be anywhere on the page, and drags start outside the view
- A minimap shows the one view passed as its parameter. It goes beside the view or over it (Minimap)
- Each view has a command registry. The keys of the view and the toolbar and menus of the app run the same commands. There are no toolbar, menu or property panel components; the view reports a menu that is asked for and places a template of the app beside the selection (Selection and moving)
- A `ReadOnly` view takes no editing operations (move, resize, connect, delete, drop, text editing). Panning, zooming, selection, hover and tooltips stay. All but hover can be turned off with their `…Enabled`

The view takes its size from its parent element. When the parent is resized, it redraws and keeps the center and the zoom.

| Item | Content |
|---|---|
| Render modes | Works the same in Interactive Server, WebAssembly and Auto. Showing the diagram while prerendering and in static SSR is not supported in the first version |
| Handled in the browser | Pointer and keys, the display while dragging, snapping, connection candidates, the simple route while dragging, label wrapping, the minimap |
| Handled in C# | The model, commits, validation, routing, rendering |
| Drawing nodes | By default the component draws the shape the type declares. A type with a template registered on the view is drawn by that Razor template, which renders SVG elements |
| Static assets | Two: the ES module `MusselDiagram.js`, with no external libraries, and `MusselDiagram.css` |

## 🧱 Model

A diagram (`Diagram`) holds a schema (Types and rules) and the current snapshot. The elements are nodes, groups, links and shared items, all immutable records.

### Elements

| Element | Holds |
|---|---|
| Node (`DiagramNode`) | ID, type, position and size, parent, place on the frame of the parent (`Attachment`), label, icon, look, data |
| Group (`DiagramGroup`) | ID, type, kind (`Kind`), label, icon, look, data. A tree group (`Tree`) has a position, a size and a parent, and can have children. An overlay group (`Overlay`) has a list of members |
| Link (`DiagramLink`) | ID, type, source and target, route, label, look, data |
| Shared item (`DiagramSharedItem`) | ID, type, label, data. The view does not draw it |

- An ID is a non-empty string, unique among the elements of the diagram. When the app gives none, the diagram makes one of 16 random hexadecimal digits. IDs never change and are looked up with `Find`. They are separate from labels
- A type is a name in the schema. Elements of unregistered types are kept intact (Types and rules)
- Positions and sizes are in world coordinates (CSS pixels at 100% zoom, y pointing down). Children are not relative to their parent. There is no origin, and boxes lie inside ±1e12 (Snapshots and changes)
- The position is the top left corner. There is no rotation or flipping
- Nodes and groups draw the icon of their type, or the `Icon` of the element when it has one (the ID of an imported icon, or an image URL; empty for no icon, not even that of the type). Importing is in Palette and AWS architecture diagrams
- Nodes and groups can each have a `Look` (`DiagramBoxLook`) with a fill, a stroke color, a stroke width, a dash and a text color, and links a `Look` (`DiagramLinkLook`) with a color, a width, a dash, source and target markers, a marker size, a line form and a corner radius. Items left null use the values of the type
- Nodes, groups and links also have a lock (`Locked`) and element permissions (`Permissions`) (Types and rules)

### Labels

- An element has the main label (`Label`) and the text of the other slots (`Texts`, by slot name). Line breaks split the lines
- The type declares the slots: name, placement, format, maximum lines, words kept with the next word, whether it is editable in place, and the default text when empty. The first slot shows the main label, the others the `Texts` entry of the same name
- A node type without slots draws the main label at the center of the shape, and a group type in the header
- A link type declares its slots with a place on the route: the source end, the middle or the target end, and for an end the distance from that end along the route (12 by default). A link type without slots draws the main label at the middle
- A link keeps the places of the labels the user dragged (`LabelPositions`, by slot name): the place along the route (a ratio of the length for a slot at the middle, the distance from the end for a slot at an end) and an offset from that point
- An empty slot shows the default text of the type, which is not saved. Without default text it shows nothing
- Text for slots the type does not have is kept and not drawn
- A node or a group keeps the sizes of its labels outside the shape (`LabelSizes`, by slot name), which the view measures (Rendering), so that links stop in front of the labels also where there is no view (Link routes)
- In-place editing works on editable slots only (Commands and keys)
- Placement, format and wrapping are in Rendering, group headers in AWS architecture diagrams. Labels of nodes and groups stay at the places of their slots

### Ports and links

- Ports are not saved. Node and group types declare them (some types derive their number from the data), and their positions are computed from the declaration and the size of the element
- A port ID is unique within its element
- A link end refers to an element ID and a port ID. Without a port ID it attaches to the whole element. An end can be a node or a group
- An end always attaches to an element. When the element of an end is deleted, or a change of data removes the port, the attached links are deleted in the same change
- A link holds its route, a list of points, and whether it was made by hand. How it is made is in Link routes
- A link of a link type with `Tree` is a tree link: the source is the parent and the target the child, and moving the source moves the target (Selection and moving). The shape is not checked; one parent per child and no cycles come from the connection rules (`MaxLinks` of the ports, `AllowCycles`)
- A link of such a type does not count as a tree link when following the tree links and the groups around their elements would lead back to its target: a loop, a group and an element inside it in one tree, or two trees that each surround the root of the other. The first links in the order of the diagram count, and a later one that conflicts is only drawn: arranging, collapsing, moving and the order of the branches leave it out. Connecting it is not rejected

### Collapsing

- A node or a group with tree links going out can be collapsed (`Collapsed`), and so can a tree group of a `Collapsible` type (not by default). It is saved and undone like any other change
- A collapsed element hides what its tree links reach, the descendants of the tree groups among them, and the links with a hidden end. Hidden elements are not drawn, hit or selected (collapsing takes them out of the selection), and keys, export, fitting the view and arranging leave them out. The routes of the links in view do not avoid them either, and the links inside a collapsed group avoid only what is in it
- A collapsed group of a `Collapsible` type also hides its descendants, the elements on its frame included, and takes the form of its header band: the top left and the width stay, and the height is the top padding of the type (at least 24 px, at most the height of the group). The band stands for the group in drawing, hit testing, snapping, fitting, arranging and export, and a parent sized to its contents shrinks to it. `Bounds` keeps the open size
- A link between a descendant of a collapsed group and an element outside it is drawn to the band, the outermost one when collapsed groups are nested. A link with both ends at the same band is hidden. The ends in the model do not change, and expanding routes the link to them again in the same change, along its former route when it still fits (Link routes)
- Moving a collapsed element moves what it hides too. Adding a child to a collapsed element, by a tree link or into a group, or dropping one on an element with tree links, expands it in the same change (only that element, not the collapsed groups around it). Nothing can be dropped into a collapsed group. Changes made in a view that shows only that group do not expand it (Entering a group)
- A collapsed group stays collapsed when it is loaded or pasted with its contents, and when undo brings its contents back

### Groups

| Item | Tree group | Overlay group |
|---|---|---|
| Contents | Children (nodes and tree groups). The child refers to its parent, and it has only one | Members (nodes and tree groups). The group holds the list. Members can have different parents, and an element can be in several overlay groups |
| Size | Set by the type. A manually sized group grows when its children plus the padding of the type no longer fit, and never shrinks. A group sized to its contents is the bounds of its children plus the padding of the type (the size of the type when empty), and cannot be resized by hand | The union of the bounds of the members plus the padding of the type. Cannot be resized by hand |
| Moving the group | The descendants move by the same amount | The members and their descendants move by the same amount. The parents of the members do not change |
| The contents move, grow or shrink | A group sized to its contents is resized in the same change | The frame is computed again in the same change. A member hidden in a collapsed group counts with its band |
| Deleting the group | The descendants are deleted | The members stay |
| No contents left | Stays | Deleted in the same change |
| Where it can be | At the top level or in a tree group. The tree has no cycles | It has no parent and is never a member of an overlay group |

Changing parents:

- Operations decide the parent, and positions never decide it again. A child that sticks out of its frame or overlaps a crossing group keeps its parent
- When elements moved in the view are released (the selected elements whose ancestors are not selected) and all of them have the same parent, the new parent is the innermost tree group under the pointer that accepts all of them (by the nesting rules; a collapsed group accepts none). When no group accepts them, they go to the top level, and when one of them cannot be at the top level, the move is rejected with `Nesting`
- Moving elements with different parents together, or moving an overlay group, does not change parents
- Overlay groups are never parents or drop targets. Their members change through commands (Commands and keys) and the API
- `Move` in the API does not change the parent. `SetParent` changes the parent, and `SetMembers` the members
- Types that stay inside their parent, and limits on where elements can move, are in Types and rules

### Elements on a frame

- A node with `Attachment` (`DiagramAttachment`: a side and a ratio from 0 to 1 along it) sits on the frame of its parent tree group, with its center on that point. The diagram computes its position
- Only node types with `Attachable` can be on a frame, and only on the frame of the parent tree group (Nesting rules). An unknown side or a ratio outside 0 to 1 throws
- Elements on a frame are left out of the size of their group. A manually sized group does not grow for them, and a group sized to its contents does not count them
- Moving the group moves them, and resizing it keeps their side and ratio
- `Move` puts the node on the nearest point of the frame of its parent. `SetParent` to another tree group keeps the side and the ratio, and `SetParent` to the top level takes it off the frame. Group and ungroup take it off the frame where it is (Commands and keys)
- Moving them in the view is in Selection and moving, and pasting in Commands and keys

### Stacking order

- From back to front: tree groups, overlay groups, links, nodes. Badges, the selection frame and previews are in front (Rendering)
- A tree group is drawn behind its children
- Within a layer the order is the list order: among siblings for tree groups, one list per layer for the others. Bring to front and send to back (Selection and moving) change this order

### Data and shared items

- The data of an element (`Data`) is a C# record of the app. The schema takes the `JsonTypeInfo<T>` of the data type (source generated)
- Only the data type registered for the type, or `JsonElement`, can be written, or no data. Anything else throws on writing
- The data of unregistered types, and of types with no registered data type, is kept as `JsonElement` and saved as it is
- Data is treated as immutable, lists inside the records included. Changing it after writing also changes the values kept for undo
- An element placed from the palette gets the default data of its type
- Shared items are not drawn, and are never link ends, parents or members. The app builds their list and settings panel
- Other elements hold the IDs of shared items in their data. The type registers a function that returns the IDs its data refers to
- Deleting a shared item leaves the data that refers to it unchanged. The whole-diagram check reports IDs with no target (Commit and validation)

### Snapshots and changes

- `Diagram.Snapshot` is the current snapshot (`DiagramSnapshot`). It is immutable and can be read from any thread. Each change makes a new snapshot that shares the unchanged elements with the previous one. Its number (`Version`) grows by 1 with each change
- Only the methods of `Diagram` change a diagram: add, delete, move, resize, connect, reconnect, change parents and members, change the order, replace, and merge. `Replace` takes an element made with `with`, and one with the same content changes nothing: no undo step, no `Changed` and no new version. The same holds for a change that leaves every element as it was (moving an element that its group puts back, for example). An automatic link given to `Replace` or `Merge` keeps the route it has now, whatever its `Route`; an empty `Route` in `Replace` computes it again, and a route of the app needs `RouteState` `Manual`. Changing a position does not move the descendants
- Writing to a `Diagram` is not thread-safe. A diagram passed to a view is written from the synchronization context of the view (`InvokeAsync`)
- `Merge` takes a list of elements in any order, a child before its parent and a link before its ends included: it adds those with new IDs and replaces those with known ones, and leaves the elements that are not in the list. It checks the elements together (a listed link whose port is gone throws), and computes the sizes of the groups, the trees and the routes once at the end
  - An ID given twice in the list throws `DiagramException`
  - Added elements are stacked in the order of the list
  - A link that is not routed by hand keeps its present route when its ends, type and form are the same, whatever `Route` is given. `Data` is compared with `Equals`, and `JsonElement` by its contents
- One call is one change. Dependent changes (moving the descendants, group sizes, deleting the attached links, removing empty overlay groups, routes) are in the same change. The changes inside `BeginUpdate` become one change when the outermost scope ends, and reads inside see them
- Writing checks the following, and throws without changing the snapshot when one fails
  - IDs are unique
  - The elements of ends, parents and members exist, and so do the ports (registered types only). A parent is a tree group, an end is a node or a group, and a member is a node or a tree group, listed once
  - The kind of a group matches the kind of its type (registered types only)
  - The parent tree has no cycle
  - No field contradicts the kind of the group (members of a tree group, a parent of an overlay group, an overlay group without members), and the kind of a group does not change
  - The data is the data type registered for the type, or `JsonElement`
  - Boxes lie inside ±1e12 (their left, top, right and bottom edges), and sizes are greater than 0
  - Colors of a look are CSS colors (`#` hex, color names, color functions such as `rgb()`, or `var(--…)`), and widths are finite and 0 or more
  - Positions of labels lie inside ±1e12, and sizes of labels are greater than 0 and at most 1e12
- A frame that a group takes from its contents (a growing group, a group sized to its contents, an overlay group, a new group from grouping) stops at the limits of ±1e12
- In the view, an operation that would put a box outside ±1e12 (a move, a resize, a drop, adding a connected element, a paste, aligning, distributing) is rejected with `Nesting`, as other rejections of a position are, and nothing is written
- Route points lie inside ±2e12. A route with a point outside is not taken: a route read from JSON or given to `Replace` or `Merge` is routed again, and a router result with such a point fails
- The type rules (connection, nesting, counts) are not checked. Rules limit the user, not the app. The whole-diagram check reports whether a diagram follows them (Commit and validation)

| Event | When | Content |
|---|---|---|
| `Diagram.Changed` | Once after each change, whatever its origin | The snapshots before and after, the origin, the tag, the changed elements (added, deleted, changed) and what changed (position, size, ends, parent, members, label or its measured size, data, order, route (its points, state or error), look, collapsed). A change of only the icon, the lock or the permissions, or of only the type of a node, a group or a shared item, has none of these. Loading reports only that everything changed, without listing elements |
| `…ing` of the view | Before a user operation is written | What will be written. `Cancel` stops it (Commit and validation) |
| `…ed` of the view | After a user operation is written | What was written |

| Origin | Change |
|---|---|
| `User` | An operation of the user in the view |
| `Api` | A method call of the app |
| `Undo`, `Redo` | Undo and redo |
| `Load` | Loading JSON |

The app can pass a tag, any value, when writing, and gets it back in `Changed` to recognize its own writes. Which changes go into the undo history is in Undo.

An exception from a `Changed` handler reaches the caller (a write, undo, redo or load), and the route requests of the change are kept.

### Queries

Through the methods of a snapshot.

| Question | Content |
|---|---|
| Connections | The links of an element (in and out, optionally by port), and the elements one link before and after |
| Traversal | Upstream and downstream (the elements reached by following the links in their direction), the elements in cycles, the nodes and linked groups not reachable from given elements |
| Tree | Parent, children, ancestors, descendants, top-level elements |
| Overlay | The members of a group, the overlay groups around an element |
| Shared items | The elements that refer to a shared item (the use count), the shared items nothing refers to |

There is no analysis such as shortest paths or centrality.

### Use without a view

- Without a view, a diagram can be created, changed, queried, checked, routed, and saved to and loaded from JSON
- Selection, hover, the position and zoom of the view, the elements it hides or dims, and the group it has entered are not in the diagram. The view holds them
- One diagram can be passed to several views. There is one undo history per diagram and one selection per view

## 🧾 Types and rules

A schema (`DiagramSchema`) is an immutable record of the node, group, link and shared item types, the palette categories, the icon sets (Palette) and the app rules. The app builds it in code and passes it to the diagram (`Diagram.Schema`).

### Schema

| Item | Content | Types |
|---|---|---|
| Name | What the `Type` of an element refers to. Unique in the schema | All |
| Display name, description, category, search words | The palette list and search. The description shows in the tooltips of palette items and in the type picker | All |
| Palette | Whether the palette shows it (yes by default), and a function that makes the label and data of a placed element (Palette) | Nodes, groups |
| Look | Shape, icon, default and minimum size, format, preset (Rendering). Templates are registered on the view | Nodes, groups, links |
| Label slots | Labels in Model | Nodes, groups, links |
| Ports | Ports below | Nodes, groups |
| Data | The `JsonTypeInfo<T>` of the data type, the default data, and a function that returns the IDs of the shared items the data refers to | All |
| Nesting | Allowed parent types, whether it can be at the top level, whether it stays inside its parent, whether a node can be on the frame of its parent (Nesting rules) | Nodes, groups |
| Counts | Maximum count, required, undeletable (Counts and permissions) | Nodes, groups, shared items |
| Start | Start mark (Counts and permissions) | Nodes, groups |
| Permissions | Select, move, resize, delete, connect, edit text, and for nodes and groups the axis a move goes along (`MoveAxis`, Selection and moving) | Nodes, groups, links |
| Tooltip | A function that returns text from the data (Selection and moving) | Nodes, groups, links |
| Nodes only | The buttons beside them (`Buttons`. Element buttons in Selection and moving) | Nodes |
| Groups only | Kind (tree or overlay), sizing (manual or to the contents), padding, header form (AWS architecture diagrams), allowed child or member types, whether a tree group can be collapsed (`Collapsible`, Model) | Groups |
| Links only | Line form, corner radius, stub length, end markers, a replacement router (Link routes), whether self, duplicate, cross-parent and cyclic links are allowed (Connection rules), and whether its links are tree links (Model) | Links |

- The `Kind` of a group must equal the kind of its type. Otherwise writing throws
- A schema can have a default link type (Ports below) and a default group type (grouping in Commands and keys)
- When the schema is replaced, the view sends it to JS again. The snapshot and the undo history stay, unless old names are replaced (Renamed types and icons below). Elements of removed types become unregistered, and the whole-diagram check reports links to removed ports

### Renamed types and icons

- `Renames` of the schema maps old names to new ones. One table serves the names of the types of all kinds of elements and the references of icons (`prefix:id`)
- A name is replaced only when it is not registered and its new name is. A new name that was renamed again is followed to the last one. A table that goes around in a circle replaces nothing
- Elements get the new names when they enter a diagram by loading, a paste or `PlaceAsync`. Their data is read as the data type of the new name, and data it cannot read stays `JsonElement`
- When the schema of a diagram is replaced, the elements it has, and those that undo and redo bring back, get the new names too. This is neither an undo step nor a change for `IsModified`. When an element got a new name, the version grows by 1 and `Diagram.Changed` reports the elements with the origin `Api`. Routes are not computed again
- The icon of a type, a preset or a badge is found by its new name, and the recently used types are shown and kept by their new names
- Elements the app passes to `Add`, `Connect`, `Replace` and `Merge`, and the names of types in the rules of the schema and the app, are used as they are

### Unregistered types

- An element whose type is not in the schema is drawn as a placeholder: a dashed frame with its label, or the type name without one. It can be selected, moved and deleted, but not connected, nested or text-edited
- Its label, data and links are kept and saved as they are. Ports are not checked on writing
- Its links are drawn towards its outline
- Once the type is registered, it is drawn as a normal element

### Ports

| Item | Content |
|---|---|
| ID | Unique in the element. Link ends refer to it |
| Direction | In (`In`), out (`Out`) or both (`Both`) |
| Kind | A string. Only ports of the same kind connect. A port without a kind connects to any kind |
| Position | Side, ratio, order, row (Connecting and Rendering) |
| Link limit | A port at its limit neither starts nor accepts links |
| Required | An error in the whole-diagram check when nothing is connected |
| Peer types | The types the element at the other end may have (`Accepts`) and may not have (`Rejects`) |
| Link type | The type of the links that start at this port (not used on an in port) |
| Switch group | Links change to the nearest of the ports with the same name (`SwitchGroup`, below) |
| Label | The name shown on hover |
| Visibility | Always, only while a connection is dragged (Connecting), or on hover (below) |

- A type without ports makes the whole element one connection point, in both directions and without a kind. A type with ports declares whether the whole element connects too
- A type that derives its ports from the data (an output per branch) registers a function that returns the ports from the data. The diagram computes them per snapshot
- When the relative position or the size of its two elements changes, a link at a port with a `SwitchGroup` changes, in the same change, to the port of that name nearest to the other end, or to the nearest pair when both ends have one. Equal distances change nothing. A pair that the connection rules or the permissions (a lock of the link too) refuse is passed over for the next nearest. Changes through the methods of the app switch ports too. Hand-made routes, links from an element to itself, links whose ends the same change sets, `Merge`, undo and redo, and loading do not
- `PortKinds` of the schema gives each kind a name, a color (`Stroke`) and a width for its links (`StrokeWidth`). The frames of the ports, the links on them (also while they are drawn) and their end markers take that look. A link takes the kind of its source port, or of its target port when that kind is not registered. A link between two kinds (when the declaration or the data changed later) has the error color and stays connected. Without registered kinds, nothing is colored or marked
- The type of a new link is the declaration of the port at its source, otherwise the `LinkType` of the view (which the app switches from its toolbar), otherwise the default link type of the schema, otherwise the first link type

### Connection rules

The declared rules are checked in this order, and the first one that fails gives the reason. The reason has a kind and a text, and the view shows it (Connecting).

| Order | Check | Reason |
|---|---|---|
| 1 | Both ends have a connection point (unregistered types and shared items have none) | No connection point |
| 2 | From out to in. A port for both can be either | Direction |
| 3 | The kinds are the same, or one has no kind | Kind |
| 4 | Both elements allow connecting (Counts and permissions) | Permission |
| 5 | Neither port is at its link limit | Limit |
| 6 | The link type allows self links (within one element) and duplicates (a second link between the same two connection points). By default it does not | Self, duplicate |
| 7 | The peer types of each port allow the type of the other element | Peer type |
| 8 | When the parents of the ends differ, the link type allows it. By default it does | Cross-parent |
| 9 | When the link makes a cycle, the link type allows it. By default it does. Only links of the same link type count | Cycle |
| 10 | The app rules (at commit only) | The reason of the app |

When reconnecting, the link being moved does not count for limits, duplicates or cycles.

### Nesting rules

| Declaration | On | Content |
|---|---|---|
| Allowed child types | Tree groups | Any type when not declared |
| Allowed member types | Overlay groups | Any node or tree group when not declared |
| Allowed parent types | Nodes, groups | Any tree group when not declared |
| Top level | Nodes, groups | Whether it can be at the top level. Yes by default |
| Stay inside parent | Nodes, groups | The parent does not change, and the element cannot leave a manually sized parent, inside its frame minus the padding of the type (a node in a loop) |
| On the frame | Nodes | Whether it can be on the frame of its parent tree group (`Attachable`, Model). No by default |
| Maximum children | Tree groups | How many elements can be directly inside (`MaxChildren`), those on the frame included. No limit by default |

- An element enters a parent only when the declarations of both the parent and the child allow it. This decides drops and the parent after a move (Model)
- Allowed member types are used by the commands that change the members of an overlay group
- A group at its maximum takes no more elements by moving, placing, pasting, duplicating, grouping or ungrouping (Nesting). JS knows the maximum, so a full group is not highlighted while dragging. Moving elements inside their own group does not count, and the whole-diagram check reports the elements over the maximum
- Releasing where an element cannot be placed rejects the drop and shows the reason (Palette)

### Counts and permissions

| Declaration | Content |
|---|---|
| Maximum count | How many the diagram can have, hidden elements included. At the limit, the type leaves the palette, and pasting is rejected |
| Required | An error in the whole-diagram check when the diagram has none |
| Undeletable | The user cannot delete it |
| Start | Marks start elements. Queries use them to find unreachable elements |

Permissions come from three levels, and any one of them can stop an operation.

| Level | Content |
|---|---|
| View | `ReadOnly` and `…Enabled` (Components and packages) |
| Element | The lock (`Locked`, which stops everything but selection) and the element permissions (`Permissions`, which replace those of the type when set) |
| Type | The permissions of the type |

The permissions are select, move, resize, delete, connect and edit text. Counts, undeletable and permissions limit the user, not the app.

### Palette filtering

- The palette shows the node and tree group types that are set to appear in it and are below their maximum count. App rules can hide more. This is checked again whenever the diagram changes
- The type picker (Palette) shows the same types, limited to those that can be placed at its position. When it opens from a link, an arrow or a port, it also includes the types not shown in the palette, limited to those with a connection point that can connect there

### App rules

- The app adds C# rules (synchronous functions) to the schema. They decide whether a connection, a nesting or a deletion is allowed (with a reason), whether a type is in the palette, and the whole-diagram check
- At commit, they check only the operations that passed the declared rules. They do not run while dragging
- The whole-diagram check uses the same rules, so the result is the same where there is no view (on a server)
- The `…ing` events of the view arrive after the app rules have passed

### Checks in the browser

- The view sends the declarative part of the schema to JS as JSON, at first and when the schema is replaced. Functions, data types and app rules are not sent
- For each element, it sends the computed ports and permissions. Data is not sent
- The declared rules are checked the same way by JS while dragging and by C# at commit. At commit, C# checks again on the current snapshot

## 🖼️ Rendering

The view draws the diagram into one SVG from the type declarations and the templates. While panning and zooming, JS changes only transforms, and C# does not render in the meantime.

The content stays hidden until JS is attached and the view calls made before it (such as fitting) are applied, so a prerendered page shows only the background, not the diagram at the default position without labels. The root then gets `data-attached`.

### Layers

From back to front:

| Layer | Contents |
|---|---|
| Background | The background color and the grid |
| App background | The SVG given in `Background` |
| Page frames | The dashed frames of the pages of `PageSize` |
| Tree groups | Frame, fill, header, ports |
| Overlay groups | Frame, header, ports |
| Links | Line, end markers, a wide transparent line for hit testing |
| Nodes | Shape, icon, labels, ports |
| Badges | State overlays (State overlays) |
| Interaction | Selection frame, handles, guides, preview lines, the box selection frame, connection candidates |

- Only the interaction layer is drawn in a separate SVG laid over the diagram SVG
- End markers, and the icons that are shown (by elements, badges, palette items, type picker items and dragged types), are placed once in `<defs>` and referenced with `<use>`. The grid is one pattern that fills the visible area
- The text editor is HTML over the SVG

### Panning and zooming

| Operation | Behaviour |
|---|---|
| Pan | Space+drag, middle-button drag, wheel (vertical), Shift+wheel (horizontal). On touch, a one-finger drag on the background. A left drag on the background is box selection by default, and pans with `BackgroundDragMode` `Pan`. With `Tool` `Pan`, a left drag and a one-finger drag pan from anywhere (Selection and moving). With `Tool` `Place`, a one-finger drag pans from anywhere |
| Zoom | Ctrl+wheel, Alt+wheel, pinch (keeping the point under the pointer still), and the zoom commands |
| Fit | Sets the zoom and position so that the whole diagram, or the selected elements, fit with a margin. The whole diagram includes the labels and badges drawn outside the elements, and hand-made routes count with their points. An element can also be brought to the center. Right after a change, fitting and centering wait until the change is drawn. In a view without a size (a hidden tab or a closed `<dialog>`), they wait until it gets one |

- `WheelMode` makes the plain wheel zoom instead. A wheel the view does not use goes to the page and the browser: with `PanEnabled` false the page scrolls, and with `ZoomEnabled` false Ctrl+wheel zooms the browser
- With `WheelRequiresFocus` (off by default), the view takes the wheel only while the focus is in it, and leaves every wheel, with or without Ctrl, to the page and the browser otherwise. The minimap follows the setting of its view. While something is dragged in from a palette or a drag source, the wheel pans and zooms as usual
- The zoom goes from `MinZoom` (default 0.05, greater than 0) to `MaxZoom` (default 8). Command zoom moves in steps that pass 100% and sit on a 5% grid. Wheel and pinch use a 1% grid. A zoom below 5%, which a smaller `MinZoom` allows, is not rounded to a grid. The view starts at 100% brought inside the limits. When the limits change, a zoom outside them comes inside around the center of the view
- A number given to the view that is not finite (the zoom limits, the distances and widths in screen pixels) counts as its default
- While zooming with the wheel or a pinch, the drawn diagram is scaled as it is, and it is drawn again at the new zoom when the zoom stops
- Below `DetailZoom` (default 0, never), the view sets `mussel-diagram-low-detail` on `.mussel-diagram-stage` and hides the labels of nodes, groups and links, ports, badges, element buttons and collapse buttons. Shapes, lines, end markers, icons and templates stay, and the CSS of the app can use the same class. Exports draw everything
- The API of the view reads the zoom and the center (`Zoom`, `Center`) and sets them (`SetViewportAsync`), fits the whole diagram or the selected elements, and centers an element. When panning and zooming stop, `ViewportChanged` reports it
- The zoom commands, fitting, centering an element, and bringing what a command selected into view move the view over `ViewportAnimationDuration` (default 200 ms; 0 turns it off). The elements at the place it goes to are drawn before it starts moving. `ViewportChanged` reports the place it goes to at the start, and once more when something stops it on the way. A press, a drag or a wheel stops it where it is, a key acts as if it had arrived, and another command turns it to the new place. It does not move over time during a drag or text editing, in a hidden page, or when the OS asks for reduced motion. `SetViewportAsync`, the minimap and the scroll bars move the view at once
- The position and zoom of the view are not in the diagram. To keep them, the app saves the values of `ViewportChanged`
- The view has no edges. With `PageSize`, dashed page frames are drawn under the elements: pages laid out from the origin (0, 0) that cover the nodes and groups, at least the first page. They are only a display: exports, fitting and snapping ignore them, and they grow when a change is committed, not while dragging. As with the grid, only the frames in view are drawn, and when a page is under 4 px on screen, only the outer frame of the pages is drawn
- `Background` draws SVG of the app, such as a floor plan or a map, in diagram coordinates above the grid and under the page frames and groups. The pointer does not hit it (a press there acts on the background), fitting ignores it, and exports include it
- With `PanBounds`, the visible area stays inside the rectangle: panning, wheel and pinch zoom, fitting, centering and `SetViewportAsync` are moved back to it, also while a wheel or pinch zoom goes on, and `ViewportChanged` reports the moved values. Along an axis where the rectangle is smaller than the view, it is centered. The zoom limits stay `MinZoom` and `MaxZoom`
- With `ScrollBarsVisible` (off by default), thin bars at the bottom and the right edge show which part of the diagram is visible. Their length stands for `PanBounds`, or without it for the bounds of the nodes and groups together with the visible area, so the view still has no edges. A bar shows only along an axis where the visible area is smaller than that range. Dragging a bar pans inside the range, which does not change during the drag; with `PanEnabled` false, the bars only show the place. The space beside a bar belongs to the diagram

### Grid

- `GridVisible` shows the grid, with the spacing `GridSize` of the schema (default 10; 0 shows no grid). It is drawn as dots or lines. Lines are snapped to device pixels (`shape-rendering: crispEdges`)
- Every `GridMajorInterval`-th line (default 4), and every such dot in both directions, is drawn darker as a major line. Major lines are `GridMajorLineWidth` screen pixels wide (default 1), and other lines 1 pixel. 0 draws no major lines
- At zoom levels where the spacing on screen is under 8 px, the spacing is doubled until it is not. Major lines are counted in the lines drawn. The snapping spacing does not change

### Culling

- The visible area is extended by half its size on each side, and elements outside it are not drawn
- When zooming stops, or panning stops with the view reaching outside the area, the area is computed again and the missing elements are drawn. When the page draws again in `ViewportChanged`, that render serves as the view's
- A view that loses its size keeps the elements it has drawn
- Selected elements, and links crossing the area (even with both ends outside), are always drawn. So are elements being moved, resized or edited, with everything that moves with them and their links, and a link whose label is being moved

### Hiding and dimming

These belong to one view. They are not in the diagram, not saved and not undone. To change them, pass a new list.

- The elements in `HiddenIds` are not drawn, and neither are the descendants of groups among them, the links on them and the overlay groups with all members hidden. What tree links reach stays. IDs not in the diagram are ignored, and such an element is hidden once it is added
- Hidden elements are left out of selection, keys, box selection, selecting along links, snapping, drop targets, fitting the view, the minimap and export. Hiding a selected element takes it out of the selection
- Hiding does not change the diagram. Links keep the form that goes around hidden elements, an overlay group keeps its size when some of its members are hidden, and the limits (`MaxCount`, `MaxChildren`, `MaxLinks`) count what is hidden
- `HighlightedIds` dims everything else (the opacity is `--mussel-diagram-dimmed-opacity`, 0.25 by default). A group is only its frame and header; add `GetDescendants` to keep its contents too. For an element inside a collapsed group, the band is not dimmed. An empty list dims nothing
- Dimmed elements are selected and edited as usual. The app decides when to dim, such as on hover or on selection

### Entering a group

With the ID of a tree group in `RootId` (`@bind-RootId`), the view draws only what is in that group. With `null`, an ID that is not in the diagram or not of a tree group, or a group hidden in a collapsed branch, it draws the whole diagram.

- The frame of the group, the elements on that frame, the links between the inside and the outside, and the overlay groups that also have members outside are not drawn. They are treated as those in `HiddenIds`, which also works inside
- Elements that would go to the top level when placed, pasted, duplicated or grouped become children of the group. When the group is locked, placing, pasting and duplicating into it are rejected (`Nesting`); an unlocked group in it still takes elements
- A collapsed group can be entered and stays collapsed. Changes inside do not expand it, and outside, the links around it stay at the band. When the contents make the group wider, its band becomes wider too
- The commands are `EnterGroup` (into the one selected group) and `ExitGroup` (to the group around it, or to the whole diagram). They also work in a read-only view, and raise `RootIdChanged`
- Entering shows all of the contents at a zoom of at most 100%. Leaving returns to the position and zoom before entering, and selects the group that was left
- When the group is no longer in the diagram, the view goes to the nearest group around it that is left, or to the whole diagram, and raises `RootIdChanged`. Another diagram without the group is shown whole, with `RootIdChanged` too, unless `RootId` is set together with it
- Expand all and collapse all work on what is inside. Undo and redo work on the whole diagram
- The app builds the display of the current place, such as breadcrumbs

### Nodes and groups

- The component draws the declared shape (rectangle, ellipse, diamond, path), the icon and the labels. A path is written in a 0–1 box and stretched to the size of the element, without stretching the stroke width. `CornerRadius` (px, 0 by default) rounds the corners of a rectangle, up to half of its shorter side, and stays the same when the element is resized. A collapsed group keeps it
- A type with a template is drawn by the template. Templates are registered on the view by type name. A template receives the element with its size, labels and data, and renders SVG elements with the top left of the element as the origin. HTML can go inside `foreignObject`
- Templates do not render again when states such as selection or hover change. CSS draws the states
- Templates are for node types. A template renders again only when its node changes. The view still draws the ports and the tooltip
- In a template, an element with the class `mussel-diagram-shape` gets the built-in looks of states, issues and render overrides, and an element with `data-slot` set to a slot name is edited in place (Commands and keys)
- Icons are `<symbol>` elements drawn with `<use>`. When the `Icon` of an element is an image URL, it is drawn with `<image>`
- An icon with a form for dark backgrounds is drawn with two `<use>`, and only the one for the theme shows (`.mussel-dark`). The palette and badges do the same, and an export has the one that shows. When the form for dark backgrounds cannot be read, the light form shows in its place
- A group draws its frame, fill and header (icon and name). The fill is not hit-tested; the frame, the header and the ports are (the type can make the fill hit-tested too). With a `Collapsible` type, the whole header band is hit-tested
- A collapsed group (Model) shows its name (the first slot), the labels in the header, at the top and outside, its icon, its ports and its button. A port in a row below the band moves to the bottom of the band
- Group headers and presets for AWS are in AWS architecture diagrams
- A node of a type with `Sizing` set to `Content` takes the size of the labels of its inside slots: JS wraps them at the `Width` of each slot (only at line breaks without one), adds a padding of 6 px and keeps `MinSize`. Committing text in place sends the text and the size as one change, and while typing, the input widens up to the `Width` of the slot without moving anything. After other changes, loading and font loading, JS sends the sizes that differ, also in a read-only view (Undo). In an arrangement with stretch, such a node grows to the size of its line, and takes the size of its text again when it leaves the arrangement (Groups). These nodes have no resize handles
- An element with tree links going out shows a round button outside the side its children come out of: the side of the branch in a mind map, the direction of an arranged tree, otherwise the side toward the middle of the children. A root with branches on both sides has none. Collapsed, it shows the number of hidden nodes; expanded, it shows "−" while hovered or selected. Pressing it collapses or expands without changing the selection, and pulling it past the threshold moves the element instead. It hides below `DetailZoom`, and a read-only view has none
- A group of a `Collapsible` type has its button at the right end inside the header band, also without contents, and the labels there leave 28 px for it. The number counts the hidden nodes and groups

### Labels

| Placement | Content |
|---|---|
| Inside | 9 places in the shape (the corners, the middle of each side, the center) |
| Outside | Above, below, left or right of the shape (a name under an icon) |
| Header | Next to the icon in the header of a group |

- Slots in the same placement are stacked in the declared order
- On a link, a label lies at a point of the route: the middle of its length, or the distance of the slot from its end. A curve is measured on the curve
- A label at the middle is centered on its point. A label at an end lies past its point, away from that end, so it does not cover the element
- A slot puts its label on the line (`On`, the default), where the background color behind the text hides the line, or beside it (`Beside`): above a level stretch, right of an upright one, 4 px away. The area behind the text also takes clicks for the link
- Text on a link is not rotated. Its lines are centered unless the format aligns them, and they wrap only at a width the slot declares. While elements are dragged, the labels follow the route that JS draws
- The format is the font, size, weight, color and alignment. Colors can also be CSS variables
- The type declares the width of a slot; without it, the width of the element is used
- JS wraps the text. C# passes the text, the width of the slot and the maximum lines, and JS measures with the fonts of the browser and splits the lines
- Lines break between words, and inside a word only when the word is wider than the slot. A punctuation mark or a closing bracket never starts a line, and an opening bracket never ends one. A line break in the text always breaks. A line does not break after a word in `KeepWithNext` of the slot (such as AWS and Amazon) or at a no-break space, unless the two words never fit on one line
- Past the maximum lines, the end of the last line becomes "…", the rest is left out, and `<title>` holds the full text. Without a maximum, all lines are drawn
- The text is wrapped again when fonts finish loading, and when the text, the width of the slot or the format changes
- JS measures the labels outside an element and sends C# the sizes that differ from `LabelSizes`: when the element is first drawn, and when the text, the width of the slot, the format or the fonts change, also in a read-only view (Undo). Lines then stop in front of the real text (Ends in Link routes). Until then the former sizes count. With views whose fonts differ, the size sent last stays. Elements drawn by a template are not measured
- The size of a label does not change the size or position of an element, except for nodes sized by their text (Nodes and groups)
- Export writes the wrapped lines (Saving and export)

### Port positions

C# and JS compute the port positions with the same formula from the type and the position and size of the element. The DOM is not measured.

| Declaration | Position |
|---|---|
| Side | Top, right, bottom, left |
| Ratio | The position along the side (0–1, from the top or the left) |
| Order | Without a ratio, the ports on a side are placed at `(i + 1) / (count + 1)` in the declared order |
| Row | On the left or right side, at the header height + (row + 0.5) × the row height (the type declares both heights) |
| Offset | Pixels outwards from the side |

- When an element is resized, its ports follow by ratio
- CSS can draw each kind of port differently
- A port shown on hover (`Hover`) is shown while the pointer is over its element (only on devices that hover), while its element is selected, and while a connection is dragged and it can be the end. On touch it is shown only while selected

### Styles and themes

- The colors, strokes and text of a type are values or CSS variables. Named sets of looks (presets) are registered in the schema, and types use them by name. Each value comes from the type, then from the preset, then from the default (a rectangle, no rounding, a solid line), so a type can write a default to turn a value of its preset back. An empty `Icon` means no icon, not even that of the preset
- The `Look` of an element takes priority over the look of its type, and render overrides (State overlays) take priority over the `Look`. The text color of an element takes priority over the colors of the slot formats. The color of a link comes from the first of these: selection, render override, issues and kinds that differ, `Look`, the kind of its port, its type
- The text color of the diagram (`--mussel-diagram-text-color`) is the `color` of the view, so icons drawn with `currentColor` follow it, in the dark theme too. `letter-spacing` and `text-transform` of the page do not reach the text of the diagram
- The SVG elements of an element have a class for its kind (`mussel-diagram-node` and so on) and an attribute with its type name, so CSS of the app can style each type
- CSS draws each state: selected, hover, not allowed, connection candidate, drop target, awaiting commit, error, warning
- Colors are `--mussel-diagram-…` CSS variables, which default to the shared `--mussel-…` variables. Dark mode is `.mussel-dark` on a container, or on the view, the palette or the minimap itself. All of these variables are declared in `:where`, so an app overrides them from any selector and in any file order
- With forced colors, these variables and the colors of elements are replaced with system colors, declared `!important` in `:where` (Accessibility). To change them there, an app uses `!important` inside `@media (forced-colors: active)`
- The selection frame, the handles, the guides, the preview lines and the marks of connection candidates keep the same size and width on screen at any zoom

### Updating

- Each element is a component (`@key` is the ID), and only the elements that changed in the snapshot render again. An unchanged element is the same record as in the previous snapshot, so comparing references is enough
- A `BeginUpdate` scope renders once, when it ends
- C# does not render while panning, zooming or dragging

### Cursors

| Place or state | Cursor |
|---|---|
| Background | Default |
| Panning (while Space is held, middle button) | `grab`, and `grabbing` while moving |
| The background with `BackgroundDragMode` `Pan` | `grab`, and `grabbing` while moving |
| Everywhere with `Tool` `Pan` | `grab`, and `grabbing` while moving |
| An element that can connect with `Tool` `Connect` | `crosshair` |
| Everywhere with the place tool (Placing by pressing), except where the element cannot be placed | `crosshair` |
| Everywhere while waiting for the second press of a link (Connecting), except on an element that cannot be connected | `crosshair` |
| A movable element | `move` |
| Dragging with Ctrl (Cmd on Mac) to duplicate | `copy` |
| An input or a `mussel-diagram-nodrag` element in a template | Its own cursor, not `move` |
| A resize handle | The `…-resize` for its direction |
| A handle on a route | `ns-resize` or `ew-resize` on a segment, `move` on a bend |
| A port that can start a link | `crosshair` |
| A place where the dragged item cannot be placed or connected | `not-allowed` |
| The text editor | `text` |

CSS can change the cursors. While panning, moving, resizing, connecting and selecting with a box (and while Space is held, and where the operation is not allowed), the cursor is on `.mussel-diagram-cursor`, an element that covers the view, under a state class of the view such as `.mussel-diagram-dragging`, `.mussel-diagram-selecting` or `.mussel-diagram-not-allowed`.

## 🖱️ Selection and moving

The browser handles the pointer and the keys, and sends only commits to C# (the interaction states in Terms).

### Selection

- The selection is a set of element IDs per view. JS changes and draws it at once and reports it to C# (`SelectionChanged`). The command states are updated before that event, so its handler can read `IsEnabled`. The app reads it with `SelectedIds` and changes it with `SelectAsync` and `ClearSelectionAsync`. With `SelectionEnabled` false, the built-in operations (placing, pasting, duplicating and so on) select nothing either
- Nodes, groups and links can be selected. Shared items cannot
- For a group of a type with `SelectsFirst` (off by default), a press on an element inside selects the group first, and the next press goes one level down, to the element or to the next such group inside. A drag from an element that is not selected moves the group. While something in the group is selected, its elements are selected directly. A right click, and Shift or Ctrl, take the group in the same way but do not go down into a selected one. A double-click edits the text of the element under it as usual. Box selection, keys and the API select the elements directly
- A click selects the frontmost element under the pointer. A group is selected by its frame, header or ports (Rendering)
- A click on a port that can start a link does not change the selection and opens the type picker (Palette). With `Tool` `Connect`, it starts a link instead
- Shift+click and Ctrl+click (Cmd on Mac) add to or remove from the selection
- Box selection, a left drag on the background, selects the elements entirely inside the rectangle. A link that is not drawn (outside the drawn area) is selected when the boxes at both its ends are inside. With Shift, it adds to the current selection. Selecting the elements that only touch the rectangle is added later, when needed
- `BackgroundDragMode` decides what a left drag on the background does with a mouse or a pen: `BoxSelect` (the default), `Pan` or `None`. A click on the background clears the selection in every mode. Touch keeps its gestures (a one-finger drag pans, and a drag after a long press selects)
- With `Tool` `Pan` (the default is `Select`), a left drag with a mouse or a pen and a one-finger drag pan from anywhere, nodes, links and ports included, and `BackgroundDragMode` is not used. Clicks, double-clicks and long presses neither change the selection or the text nor open the type picker, but the click events are still raised. The selection stays without handles, and the keys and dropping from the palette work as usual
- With `Tool` `Connect`, a drag on a node or a group draws a link from it instead of moving it, and a click starts a link that the next press ends (Connecting) instead of selecting it. A type that connects as a whole starts from the whole element, and a type with ports only from the nearest port that is not `In` and is below its `MaxLinks`. On an element that cannot start a link, neither the drag nor the click does anything. The background, double-clicks, links and their labels work as with `Select`, and so do clicks on elements while `ConnectEnabled` is off or the view is read-only. The tool stays until the app or the user changes the tool
- With `Tool` `Place`, a press places an element of `PlacingType`, and a drag places it with the dragged size (Placing by pressing in Palette)
- The view keeps the tool. `Tool` and `ToolChanged` (`@bind-Tool`) and `PlacingType` and `PlacingTypeChanged` bind it. Without binding, the tool still changes when the user picks an item of the palette, and `Tool` and `PlacingType` change it when the app gives another value. Only `Place`, and `Select` after it, are set by the view
- A click on the background, Esc outside an operation, and passing another diagram to the view clear the selection. Elements that no longer exist leave the selection
- Selected nodes and groups show a frame, selected links a highlight and a handle at each end (reconnecting is in Connecting), and resizable elements show resize handles. All of them keep the same width and size on screen
- Commands and commits that JS sends to C# carry the selection of that moment, unless it is the selection JS sent last; then C# uses the selection it received last. Even when the selection known to C# is behind, they act on the selection the user saw. When a call that carries the selection fails or gets no answer, the next one carries the whole selection again
- When C# selects (`SelectAsync` and commands that select), it gives JS the selection it has after `SelectionChanged` and the update of the command states, so a selection the user made in the meantime stays. JS numbers what it sends with its selection (clicks, commits and commands), and C# also gives the number of the last one it received. JS does not apply the selection when it has sent a newer number, so the later selection stays on both sides, and a call that never arrives does not keep them apart after the next one. After a command, JS sends its selection again when the user selected while the command was on its way, or when its selection changed between the press and the send, as when C# selected for an earlier command

### Moving

- Dragging a selected element moves the whole selection. Dragging an unselected element selects only it and moves it
- With Ctrl (Cmd on Mac) held at the press, a drag duplicates instead of moving: the elements stay, the frame of the bounds of what it copies follows the pointer, and on release the copies are added there as a duplicate (`Pasting` and `Pasted` with `IsDuplicate`). The parent is decided as for a move, and nothing is spliced. Released without moving, it is a Ctrl+click
- The descendants of tree groups and the members of overlay groups move with the group (Model). Links follow their end elements; dragging a link alone does not move it
- Moving an element also moves the elements its tree links reach (Model), and on from each of them, each element once even in a cycle, with the descendants of the tree groups among them. Nodes on a frame neither follow nor carry along tree links. The followers move whatever their locks, permissions, `MoveAxis` and staying inside their parents say, keep their parents, and are checked at commit with the moved elements (Commit and validation). `Move` of the API, align and distribute do the same; duplicates (Ctrl), copies, deletion and layouts do not follow tree links. `Moving`, `Moved` and the selection after undo hold only the moved elements, and while followers move, hidden ones included, a node does not snap onto a frame
- In a tree arranged by its root (Layout), a dragged node does not keep its position: the release decides the side of the root (horizontally) and the order among its siblings (vertically), and the node goes into its arranged place
- When all the dragged outermost nodes have an incoming tree link, releasing over a node of an arranged tree reconnects the source of those links to that node and makes them its last children (on the lighter side of a root), as one change. It does not happen over the dragged nodes, their descendants or their current parent. While dragging, that node shows the drop target look and preview lines go from it to the dragged nodes. JS checks the connection rules while dragging and C# at commit. `Moving` and `Moved` have the new parent in `TargetId` (otherwise `null`), and `Reconnecting` and `Reconnected` are not raised
- Dragging a label of a link moves it along and away from the line and selects the link; the labels at the same place move together. The link keeps the place, and the label follows the route when it changes. When the route changes during the drag, the place is taken on the route at the release. Esc cancels. Released over a node, which would hide it, the label goes back (`Nesting`). It needs the move permission of the link (a lock stops it) and `MoveEnabled`, and `ResetLabels` puts the labels of the selected links back
- Elements that cannot move (lock, permissions) stay even when selected. An element that stays inside its parent moves only inside a manually sized parent, within its frame minus the padding of the type (Types and rules)
- With Shift held, a move goes only along the axis of the larger movement from the press, which can switch while dragging. With an element of a type with `MoveAxis` (`Horizontal` or `Vertical`) in the selection, the whole selection moves only along that axis, by the same offset. Duplicates (Ctrl), pastes, elements moving with their parent group or along tree links, and `Move` and `ArrangeAsync` of the API are not limited. The fixed axis neither snaps nor shows guides, and the group and the link to splice into are looked for where the elements go, not under the pointer (a node with `Attachable` does not snap onto a frame meanwhile). The commit refuses a move off the axis of a type (`Permission`). Align and distribute move such an element only along its axis
- Snapping and guides work while moving (Snapping and guides). On release, the parent is decided again (Model) and the move is committed as one change (Commit and validation)
- When the release will give a new parent, that group shows the drop target look while moving
- While one node of a type with `Attachable` is dragged and the pointer is within 16 px on screen of the frame of a tree group that accepts it, the node snaps onto that frame and slides along it, and the group shows the drop target look. Released there, the node goes on the frame; released elsewhere, it moves as usual and comes off its frame. When several elements move, an element on a frame moves only with its parent and does not snap
- Releasing a single node without links on a link splices it into the link (Palette)
- While dragging, JS moves the elements and their links at once. With more moving elements than `LivePreviewLimit` (default 32), only the frame of their bounds moves, and they are drawn after the release
- When the pointer comes within 40 px of an edge of the view while dragging, the view pans, faster nearer the edge, up to 16 px per frame. It pans once the pointer has been farther from that edge, or has moved 4 px (8 px on touch) toward it since it came near it (since the press for a drag that starts near it). The top and bottom edges count apart from the left and right ones, so a drag that starts near an edge and moves away does not pan

### Resizing

- A resizable element shows handles at its corners and the middle of its sides when selected (on each selected element). Only the element of the handle changes
- An element never gets smaller than the minimum size of its type, or 10 when the type has none. It never gets larger than `MaxSize`, when the type has one, unless the minimum size or the children need more. An axis that is already outside these limits stays free to keep its size. Only resizing by hand is limited: elements sized to their contents, groups that grow with their children, and `Resize` of the API are not. A tree group never gets smaller than the bounds of its children, hidden ones included, without the elements on its frame plus its padding. The children neither move nor change size, except that the elements on its frame follow it (Model)
- Groups sized to their contents, groups collapsed to their band, overlay groups and elements on a frame show no handles
- A handle in the middle of a side leaves the ports of the element, shown or not, and the badges that can be clicked free: it moves to the nearest free place on its side, and is not shown without one. A corner handle under a badge that can be clicked is not shown
- Ports follow by ratio. While resizing, the edges snap to the grid and the guides
- With Shift held, a resize keeps the aspect ratio of the element at the press. A corner handle keeps the opposite corner and follows the pointer on the axis that grows more. A side handle sets the size along its axis, and the other axis grows from the top or the left edge, as in draw.io. Only the edges of that axis snap, and the minimum size and the children of a tree group are kept with the ratio

### Editing a route

When a link is the only selected element, handles on its route change it by hand. What becomes of a hand-made route is in Link routes.

- An orthogonal link has a bar on each segment, which moves the segment in parallel. A straight link has a square at each bend, which moves the bend, and a smaller one on each segment, which adds a bend. A curved link has none
- A handle is in the middle of its segment, or in the nearest place clear of the labels and badges of the link. A segment shorter than 30 px on screen has none
- They need the move permission of the link (a lock stops it) and `MoveEnabled`. A link with an end drawn to the band of a collapsed group, or with more than 200 points, has none
- At an end attached to a whole element, the segment slides along the side. Beyond the side, and at a port, the end stays, and a step leads from it to the segment
- A segment within 5 px on screen of the next parallel one joins it. A bend as near to the straight line between its neighbours is removed, and so is a bend that is double-clicked. A straight link without bends is automatic again
- Otherwise segments snap to the centers and ports of the two elements, and bends to the points next to them (`SnapToElements` and `SnapTolerance`), and then to the grid. With Alt held, nothing snaps. With Shift held, a bend of a straight link stays on the lines at every 45° from the points next to it: at a crossing of two of them when one is near, and otherwise on the grid along its line
- JS draws the route while dragging, and the release commits it as one change. Esc cancels it, and so does a change from elsewhere to the link or its end elements
- A press without a drag acts on the link: a click, a double-click (except on a bend), a right-click and a long press
- `ResetRoutes` makes the routes of the selected links automatic again

### Align, distribute, order and lock

These are commands (Commands and keys), each one change.

| Command | Behaviour |
|---|---|
| Align | Aligns each element to the left, horizontal center, right, top, vertical center or bottom of the bounds of the selected elements |
| Distribute | In horizontal or vertical order, keeps the outer elements and spaces the centers of the others evenly |
| Bring to front, send to back | Moves to the end of the order in the layer. Bring forward and send backward exist too. Tree groups move among their siblings |
| Lock, unlock | Switches `Locked` of the selected elements |

Align and distribute do not move elements that cannot move. The descendants of groups move with them, and parents do not change. What the tree links of an element reach moves with it, and a selected element that another selected element carries along tree links is left out (of two that carry each other, the one earlier in the selection stays). An element that two of them reach moves once, with the one that comes first (in the selection for align, along the axis for distribute).

### Pointer and touch

Pointer Events take the mouse, the pen and touch together. The view has `touch-action: none`.

| Input | Background | Element |
|---|---|---|
| Left mouse button, pen | Drag for box selection | Click to select, drag to move |
| Middle mouse button, Space+left | Drag to pan | Drag to pan |
| One finger | Drag to pan. After a long press (400 ms), drag for box selection, or release without moving for a menu (Menus and selection buttons) | Tap to select, drag to move, long press to add to or remove from the selection |
| Two fingers | Pinch to zoom, move to pan | The same as on the background |

- Nothing is a drag until the pointer moves 4 px on screen (8 px for touch). A release before that is a click (a tap)
- When a second finger touches during a touch operation, the edit stops and is undone, and zooming and panning take over. One-finger movement after that does not edit again
- Esc, `pointercancel` and a lost capture stop the operation and undo it

### Click, double-click and tooltips

| Operation | Behaviour |
|---|---|
| Click | Changes the selection, and `ElementClicked` (`BackgroundClicked` for the background) reports the position and the modifier keys |
| Double-click | On an editable slot, starts editing its text (Commands and keys). On a node, or a link whose type declares slots, whose first editable slot is empty, edits that slot. Elsewhere, `ElementDoubleClicked` (`BackgroundDoubleClicked` for the background) reports it |
| Hover | Shows the tooltip of the element with `<title>`: the text that a function of the schema makes from the data, otherwise the full text of a shortened label |

### Menus and selection buttons

The view reports with `ContextMenuRequested` that a menu is asked for, and the app opens its own menu. A view without a handler keeps the menu of the browser on right-click and the behaviour of long presses.

| Input | Selection | Place reported |
|---|---|---|
| Right-click on an element | Selects only that element when it is not selected, otherwise keeps the selection | The pointer |
| Right-click on the background | Clears the selection | The pointer |
| Long press on the background, released without moving | Clears the selection | The point pressed |
| ContextMenu, Shift+F10 | Keeps the selection | The bounds of the selection in the view, otherwise the pointer or the middle of the view |

- `DiagramContextMenuEventArgs` has `ElementId` (null for the background and the keys), `SelectedIds`, `Position` (in the diagram; the middle of the selection for the keys), `Anchor` (`DiagramAnchor`, the rectangle in the viewport for a popup), `Input` (`Mouse`, `Pen`, `Touch`, `Keyboard`) and `Version` (of the snapshot at that moment). Commands act on the selection and the diagram of the moment they run, and the app compares `SelectedIds` and `Version` to tell an old menu
- Over the view the menu of the browser does not open, except over inputs (the text editor, the type picker and inputs in templates) and the selection template. A long press on an element still adds to or removes from the selection, and with `Tool` `Pan` a long press opens no menu. No menu opens with the place tool (Placing by pressing in Palette), except by the keys
- `DiagramSelectionTemplate` renders the buttons of the app for the selection (`DiagramSelectionContext`: `SelectedIds`, `Elements`, `Bounds`). JS places one 32 px above the middle of the bounds of the selection, outside the handles and the connect arrows, below when there is no room above, and inside the view from the sides. Its size does not change with the zoom, and it follows panning and zooming
- It is hidden while dragging, waiting for the second press of a link (Connecting), editing text and choosing a type, and while the selection is outside the view. It renders again when the selection, the diagram or the states of the commands change, and shows only once it has rendered for the current selection
- Pressing the selection template starts no selection, drag or pan, and keys pressed there are not commands

### Keys

- The view takes keys only when it has the focus. The focus of the view is in a transparent input inside it (the resident input), and the root has `tabindex="-1"`. The input is the only stop of the view in the Tab order of the page, at the place of the root. Pressing the view gives the input the focus. On touch and pen, the root takes the focus instead, so that selecting does not open the on-screen keyboard
- The resident input lies at the first editable slot of the selected element, and becomes the text editor when typing starts (Commands and keys)
- While the diagram has the focus outside the text editor and the inputs of templates, the keys it does not use that would scroll the page (arrows toward where nothing can move or with nothing selected, PageUp, PageDown, Home, End, Ctrl+Home, Ctrl+End and Space, and on Mac also Option+Up, Option+Down, ⌘+Up and ⌘+Down) have their default action prevented, so the page does not scroll. They are not stopped and reach the app with `defaultPrevented` set. Keys during IME composition are left as they are
- With a selection, the back and forward keys of the browser (Alt+Left and Alt+Right on Windows, ⌘+Left and ⌘+Right on Mac) are stopped, even when their commands are disabled, wherever the focus is in the view. In the text editor and the other text inputs in the view, only Alt+Left and Alt+Right on Windows are stopped (⌘+Left and ⌘+Right on Mac go to the start and the end of the line). The text inputs are `textarea`, `contenteditable` and `input` of the types text, search, url, tel, email, password and number; other inputs such as check boxes, ranges, dates and times are not
- During text editing, and when an input in a template has the focus, the keys used for typing go to the input and are not commands (Commands and keys)
- Which key runs which command is in Commands and keys

### Moving with keys

- The arrow keys move the selected elements in their direction, Shift+arrows by a large step, and Alt+arrows by 1 px whatever the grid
- With `SnapToGrid` on and `GridSize` above 0, an arrow moves to the next grid line in its direction (one cell from a line, or onto the line from off it), and Shift+arrow to the fifth line. The point put on the grid is that of a drag: the center of a node, or the top left of a group, of the first moving element in the order of selection. Without a grid, the steps are 1 px and 10 px. The same offset moves the whole selection, nothing snaps to other elements, and guides show only for an exact match (never with Alt)
- Each press moves the elements at once, and 400 ms after the last press the sum is committed as one move (one `Moving` and `Moved`, one undo step). Another key, a pointer press, a selection change or the focus leaving the view commits it first. A rejection moves everything back. With `Wait`, the arrows are stopped until the answer
- With more moving elements than `LivePreviewLimit`, only the frame of their bounds moves, as in a drag
- A direction in which nothing can move disables its commands, and the keys reach the app without scrolling the page (Keys). Elements that cannot move (lock, permissions) stay, and when no selected element can move, the commands are disabled. With an element of a type with `MoveAxis` in the selection, the arrows off its axis are disabled. An element that stays inside its parent stops at the inner edge, without a rejection. The children of a group with `Arrangement`, the nodes of an arranged tree other than its root, a selection of links only, a read-only view, `MoveEnabled` off and an empty selection disable them
- Alt+Shift+Up and Down move a node of an arranged tree one place among its siblings and stop at the ends. Alt+Shift+Left and Right move a child of a mind map root to the other side
- The parent never changes: there is no nesting into groups, no splicing into links and no drop target look, and `ParentChanged` is always false. Elements that follow along tree links move as in a drag
- A node on a frame that is the only selected element that can move slides along its side (only the arrows along that side) and stops at the corners. Selected with others that can move, it moves only with its parent
- When a move pushes the bounds of the selection out of a 40 px margin inside the edges of the view, the view follows by the amount pushed out. What was already outside the margin, and moves inward, do not move the view

### Element buttons

- `Buttons` of a node type puts buttons outside its nodes. A button has a name, a display name (its tooltip), a side (right by default), an icon, and conditions for showing it (`IsVisible`) and for using it (`IsEnabled`). The conditions are functions that receive the node, and are checked again when the node changes
- They are 20×20, 8 away from the side, and lined up around its middle with spaces of 4. They keep clear of the labels outside and the collapse button, and the connect arrows are outside them. They grow and shrink with the diagram
- A press raises `ElementButtonClicked` (`ElementId` and `Button`) without changing the selection. A drag past the threshold moves the element. A button that cannot be used is dimmed, and pressing it is pressing the element
- They also work in a read-only view and on locked elements. Use `IsEnabled` to stop them. Exports and the previews of the palette do not have them

### Asking the user for an element

- `PickAsync(condition)` lets the user press one element that meets the condition, and returns its ID. The elements that do not meet it are dimmed. The selection does not change
- Pressing an element that does not meet the condition chooses the innermost group around it that does. Without one, the view keeps waiting
- While it waits, a drag and a one-finger drag pan from anywhere, and the wheel, pinching and the keys of the zoom commands work as usual. Other operations and keys are stopped, drags from the palette and from outside too, and `ElementClicked` is not raised. A palette item pressed meanwhile can be placed after the wait. A text being edited is committed at the start
- Esc, another `PickAsync`, passing another diagram and disposing the view end it with `null`. Canceling the `CancellationToken` ends it with `OperationCanceledException`
- It also works in a read-only view and with `SelectionEnabled` false

### Selecting with keys

- The selection is the focus. A key that selects changes the selection and raises `SelectionChanged`, and the selection frame shows where the focus is. The selected element can then be moved, edited and deleted at once
- Elements that cannot be selected (without the `Select` permission) are skipped, and locked elements are not. With `SelectionEnabled` off, all of these are disabled
- Tab and Shift+Tab select the next and the previous element, only while something is selected. With nothing selected they are disabled and the key goes to the browser, so tabbing through the view selects nothing. Tab on the last element (Shift+Tab on the first) clears the selection and moves the focus out of the view
- The Tab order is the reading order among siblings (rows by vertical position, left to right in a row, by ID at the same position; an element whose center is less than 100 px below the center of the last element of a row joins that row; along a row, the element after the next comes before the next when it is nearer (the squared distance below 0.9 times) and within 20° of horizontal), and goes into groups: a group, its children, then its next sibling. A link is placed by its middle (the midpoint of the centers of its end elements), inside the nearest group common to both ends. The inside of a group that cannot be selected is still visited
- Ctrl+arrows select the neighbor in that direction. First the elements linked directly (any link type and direction; a link drawn to a collapsed group leads to that group) within 45° (the side offset, with sizes taken into account, at most the forward distance) are looked at, otherwise all nodes and groups. Either way, only elements whose center is beyond the edge of the current element count, and the smallest forward distance + (1.5 × side offset)² ÷ forward distance wins. It is measured between centers; when the sizes differ, the larger element is measured as if it had the size of the smaller one, at its side toward the other. Within 10% (at least 1), linked elements prefer the targets of outgoing links, then the sources of incoming links, then the one nearer the center line (within 1 px counts the same), then the reading order; all elements prefer the one nearer the center line, then the reading order. Ancestors and descendants of the current element are never chosen
- With nothing selected, Ctrl+arrows look among all nodes and groups from the middle of the view, as a point of size 0. With several elements selected, they start from the first selected node or group. With only links selected, they start from the middle of the first selected link, and its two ends count as the linked elements. With no candidate in that direction, the command is disabled
- Ctrl+Shift+Up selects the parent, Ctrl+Shift+Down the first child, and Ctrl+Shift+Left and Right the previous and the next sibling. The parent is the source of the incoming tree link (the first in the order of links when there are several) unless it is hidden, otherwise the containing group. The child comes from the targets of tree links when one of them can be selected, otherwise from the children of the group, nodes on its frame included. Siblings are the children of the same parent, and elements without a parent are siblings at the top level. Children and siblings follow the reading order of Tab. At the ends the commands are disabled; they do not wrap. With several elements selected, they start from the first selected node or group. With only links selected, they are disabled. Hidden elements are skipped, so Ctrl+Shift+Down is disabled on a collapsed element
- When a key selects an element (also when the command runs from C#) that is not inside a 40 px margin from the edges of the view, the view moves just enough to bring it in, and centers it along an axis where it does not fit with the margin. A node or a group is measured by its frame, and a link by the bounds of its end elements, without labels. Then `ViewportChanged` is raised
- During text editing, Tab and Shift+Tab commit the text and, once the commit is answered, select the next or the previous element without editing it. On the last element (the first for Shift+Tab), the focus leaves the view and the text is committed

### Inputs in templates

- Pressing an input element in a template (`input`, `textarea`, `select`, `button`, `contenteditable`) starts no selection, drag or pan
- Neither does pressing an element with the `mussel-diagram-nodrag` class. Over an element with `mussel-diagram-nowheel`, the wheel neither pans nor zooms

### Turning behaviour off and adding it

- Each built-in operation can be turned off with its `…Enabled`: pan, zoom, selection, box selection, move, resize, connect, drop, text editing, tooltip. `ReadOnly` turns off all editing operations (Components and packages)
- The app adds its own behaviour through the click and double-click events and through commands

## 🧲 Snapping and guides

JS computes snapping and guides while dragging. They work for moving, resizing, dragging from the palette and dragging with the place tool. What the handles of a route snap to is in Selection and moving.

| Setting | Default | Content |
|---|---|---|
| `SnapToGrid` | On | Snaps to the grid (the spacing is `GridSize` of the schema) |
| `SnapToElements` | On | Snaps to the edges and centers of other elements, and shows guides |
| `SnapTolerance` | 8 | The snapping distance (screen pixels, divided by the zoom for the distance in the diagram) |

### Grid

- When moving, the center of the pressed node, or the top left of the pressed group, is rounded to the grid, and the same offset moves the whole selection. When the pressed element does not move (it is locked, for example), the first moving element in the order of selection is used instead. The distances between the selected elements do not change
- When resizing, the moving edges are rounded to the grid
- An element placed from the palette or by quick add has its center (a node) or its top left (a group) rounded to the grid
- So the center lines of nodes lie on grid lines whatever their size, and so do the ports in the middle of a side and the ends of links attached to a whole node
- Rounding the offset instead is added later, when needed

### Snapping to other elements and guides

- The left, horizontal center and right, and the top, vertical center and bottom of the bounds of the moving elements snap to the same three lines of other elements. On each axis, the nearest line within the tolerance wins
- Every line that matches exactly at the snapped position shows as a guide. A guide spans both the moving rectangle and the other one, and keeps its width on screen. Guides are never saved or exported
- When resizing, only the moving edges snap
- Only the nodes and tree groups in the visible area count. The moving elements, their descendants and ancestors, and links do not
- The candidates are collected when the drag passes the threshold, and again when a move or a resize is rebuilt after a rejection. They are looked up through indexes sorted per axis
- Snapping to equal spacing and to equal sizes is added later, when needed

### Priority and turning snapping off

- On each axis, snapping to elements comes first. On an axis that snapped to an element, the grid is not used
- Snapping uses the position before snapping. A snapped position is never the base of the next check
- While Alt is held, neither the grid nor other elements snap, and no guides show. Pressing or releasing Alt or Shift takes effect at once, without moving the pointer. For Alt, this includes dragging from the palette and the place tool

## 🔗 Connecting

Creating links and reconnecting their ends. The connection rules in Types and rules decide: JS checks them while dragging, and C# at commit. Port positions and their order are in Rendering.

### Starting

- Dragging an out or both port draws a link from it. Dragging an in port draws the link backwards: the port is the target, and the link starts where the drag is released. A click on a port is in Palette (adding a connected element)
- For a type that connects as a whole, resting the pointer on the element for 140 ms (on touch, selecting only that element) shows "connect arrows" above, below, left and right of it. While a group shows them, resting the pointer for 500 ms on an element inside it or on its frame moves them to that element. Dragging an arrow draws a link from the whole element. A click on an arrow is in Palette (adding a connected element)
- Ports are always shown. A type can declare ports that show only while a connection is dragged, or on hover (Rendering)
- The type of the new link is in Types and rules: the declaration of the port at its source, then the `LinkType` of the view, then the default of the schema, then the first link type

### Targets

While dragging, the target is searched in this order. Targets the rules reject are not candidates.

| Order | Target | How |
|---|---|---|
| 1 | Port | The ports within `ConnectionRadius` (default 20 screen pixels) of the pointer. The one right under the pointer first, otherwise the nearest |
| 2 | Whole element | The innermost element under the pointer that connects as a whole |

- Once a target is found, the end of the preview line snaps to it
- Links do not connect to links (added later, when needed)

### While drawing

- A preview line joins the start and the current target (or the pointer), with the look of the new link type. From an in port, the type follows the port it reaches. Its route is the simple route used while dragging (Link routes)
- The elements and ports that can be targets are highlighted. Ports shown only while connecting or on hover appear on the elements that can be targets, and never show the "not allowed" look
- A target under the pointer that cannot be connected shows the "not allowed" look and the reason (the texts are in Languages)
- Auto-scrolling at the edges and Esc work as for moving (Selection and moving). When the view pans or zooms, the targets and their highlights follow it

### Releasing

| Released on | Behaviour |
|---|---|
| A target that can be connected | Creates the link and commits it (Commit and validation) |
| A target that cannot | Creates nothing and shows the reason |
| Empty space | Opens the type picker (Palette) at the release point, with the types that can connect to the start. Choosing a type places the element with its center at the release point (snapped to the grid) and connects it at its first declared connection point that can connect. From an in port, the element becomes the source. Adding the element and connecting are one change. Closing the list creates nothing |
| The element it started from | When the link type allows self links, creates a link from the element to itself. Within 16 screen pixels of the press, and on the port it started from, creates nothing |

When the rules of C# reject the commit, the preview line goes away and the reason shows (Commit and validation).

### Connecting with two presses

With `Tool` `Connect`, a link can also be drawn without dragging, by pressing its start and then its end (two taps on touch).

- Pressing a node, a group or a port and releasing it without moving starts a link where a drag would start it (Selection and moving), and the view waits for the next press. The start is highlighted. Nothing is selected, and the selection stays
- While waiting, the mouse and the pen draw the preview line, with the targets, the highlights and the reasons of a drag. The line is hidden while the pointer is outside the view. Touch draws no line, and the point tapped decides: on an element with ports only, its nearest port that can be connected
- The next press does what a release there does, and a target or the type picker ends the waiting. On a target that cannot be connected, the reason shows for 3 seconds and the waiting goes on. Links are drawn one at a time
- A press anywhere on the start element, its ports and its labels outside the shape included, cancels
- The wheel, a pinch, Space+drag, the middle button and a drag on the background pan and zoom while waiting. The drag on the background does so with `BackgroundDragMode` `BoxSelect` too, and does nothing with `None`
- Esc, changing `Tool`, any other drag, editing text and opening the type picker end the waiting, and so do the removal of the start element and passing another diagram to the view. That Esc keeps the selection

### Reconnecting

- A selected link has a handle at each end. Dragging an end handle reconnects that end to another target. Targets, checks and snapping work as when drawing, and the moving link does not count for limits, duplicates or cycles
- Releasing on empty space puts the end back
- Links and end elements whose permissions or lock stop connecting show no handles, and neither does an end drawn to the band of a collapsed group in place of an element inside it

### Events

| Event | When |
|---|---|
| `Connecting`, `Connected` | Before and after a link is created. Before, `Cancel` stops it and a reason can be returned |
| `Reconnecting`, `Reconnected` | Before and after an end is reconnected. Before, `Cancel` stops it and a reason can be returned |

- Each carries the elements and ports of both ends, the link type, and an element placed by releasing on empty space
- Links are deleted with the delete command (Commands and keys). `Changed` of the diagram reports every change

## 〰️ Link routes

C# computes the route of a link (a list of points) after the commit and stores it in the link. While dragging, JS draws a simple route.

### Line forms

The link type declares the form, and the `Look` of a link can change it for that link.

| Form | Content |
|---|---|
| Orthogonal (default) | Horizontal and vertical segments. It avoids nodes |
| Straight | One segment between the ends |
| Curved | A cubic Bézier. The control points stick out from each end in the direction of the end. It goes around with rounded bends when the other end is behind (below) |

- The direction of an end is outwards from the side of its port, or, for a whole element, outwards from the side facing the other end
- An end attached to a whole element lies on the outline where it faces the other end
  - Orthogonal: where the facing sides of the two elements overlap, both ends lie on one line through the middle of the overlap, and the link is straight. A port counts as its point, and the 5 px next to a corner are not used. When the overlap is only a part of both sides, the line is on the grid line nearest its middle, if there is one. Without an overlap, the end leaves from the middle of the side facing the other end
  - Straight and curved: where the line from the center to the other center (or port) crosses the outline
- In a tree arranged by its root (Layout), an end of a parent link without a port leaves from the middle of the side along the flow instead: the right of the parent and the left of the child in a tree to the right (likewise in the other directions), and in a mind map the right of the parent and the left of the child when the child is on the right, the reverse on the left. Links whose tree changed are routed again at the end of the change, and the lines JS draws while dragging follow the same rule
- When the ends of a curved link face away from each other and the other end is behind, the link goes around by the computation of orthogonal routes, which avoids the nodes: between the two boxes when there is room, otherwise below both (to the right of both when the ends are vertical). The bends are rounded by the corner radius of the type and the `Look`, or by 10 when it is 0
- A link of a type with `EndsAtGroup` is drawn from the frame of the outermost tree group around each end that does not contain the other end, without ports. The ends in the model do not change: selecting and keys treat the link as attached to its elements, and its ends can be reconnected. An element on the frame of that group keeps the end
- Links between the same two elements, and links from an element to itself, are in Parallel links and self links
- A corner radius (`CornerRadius`, 0 by default) rounds the bends of a polyline with quadratic Bézier curves. The rounding shrinks to half of the shorter segment beside the bend. On a curved link it applies only where the link goes around. The `Look` of a link can change it for that link. Labels and badges are placed along the polyline before rounding

### Orthogonal routes

- A route leaves each end straight out before it turns, for the stub length of the link type (default 20) from the bounds of the element, or from outside the label that the end stops in front of (Ends), and on to the next grid line. Where the other end or another element leaves no room for that extension, it turns at the stub length. Where another element leaves no room for that turn, the route turns closer to the element, just outside the margin
- It avoids the nodes as rectangles with a margin (default 10). The two end elements are avoided too, beyond the stubs, with half the stub length as the margin when that is smaller, and a link outside a set of parallel links does not run along their edges. Groups, collapsed ones included, and the labels of other elements are not avoided, and routes may cross group frames
- It takes the route with the lowest length plus a penalty per bend. The same layout always gives the same route
- Bends lie on the grid of the schema (`GridSize`). The bend between the stubs is on the grid line nearest the middle, in the middle when no grid line is between the stubs, or halfway between the elements when they are so close that the grid line would touch one of them. Between ends on the same side, the bend is at the end of the outer stub. Turns around nodes are on the grid lines just outside the margin. Where the ends lie is in Line forms. `GridSize` 0 turns this off
- Points on one straight line are removed
- When no route avoids the nodes (for example, the end of a stub is inside another node), the simple orthogonal route that does not avoid them is used

### Overlapping links

When an orthogonal link, or a curved one that goes around, is routed, its segments that lie on other links move to the next free grid line. The links that are already drawn stay.

- A segment between the first and the last one moves when it runs less than 5 px beside a parallel segment of another link. A set of parallel links moves as a whole
- It moves to the nearest grid line where nothing overlaps, up to 160 px to either side (in steps of 10 px when the grid is 0). When both sides are free, it takes the one that crosses fewer links, and then the nearer one. It keeps the margins of the elements, for every link of a set, and puts no other segment onto a link. Without such a line, the overlap stays
- Links that leave the same source, or enter the same target, may share a line (branches and joins). Hidden links, provisional routes and curves do not count. Straight links and hand-made routes count but never move
- Routes given by the router of the app or a layout, loops and hand-made routes do not move. The form of a link can therefore depend on the order in which the links were routed
- The lines JS draws while dragging do not look for overlaps. C# moves them after the commit

### Parallel links and self links

Links between the same two elements run side by side, and a link from an element to itself is a loop.

- All links between the same two elements form one set, whatever their directions and types. A link drawn to the band of a collapsed group counts by the end it is drawn to. Hidden links and hand-made routes do not count
- The links of a set follow one route in parallel, evenly on both sides of its middle and in their order in the diagram. Where they use ports, the order of the ports comes first, so that they do not cross
- The spacing is 10. It is wider where labels at the middle would overlap (their size is estimated from the text, and labels the user moved do not count), and narrower where the side is too short
- Where a set of orthogonal links does not fit between the nodes, or a link of it would run through an element at its ends, the whole set goes around. When there is no other way, the links come closer, and their labels can then overlap
- An end attached to a whole element moves along its side, or along the outline when the link is straight or curved, and keeps away from the ports there that other links of the set use. An end at a port stays
- Links between the same two ports part beyond the stub when orthogonal, bend in the middle when straight, and bulge when curved. Other curved links with an end at a port stay as they are
- When a set of orthogonal links turns, half of its width is added to the stubs after they reach the grid line. Where an end has no room to turn, the links part with a step at right angles
- A link from an element to itself loops around a corner: the first link at the top right, the next ones at the bottom right, the bottom left and the top left, and the fifth at the top right again, one lap further out. A free corner comes before one where the loop would hit a node
- A loop leaves its side a quarter of the shorter side of the element away from the middle, runs around the corner at the stub length from the element and its outside labels, and comes back to the next side. It has right angles when the link is orthogonal or straight, and is round when curved. With one end at a port, it takes one of the two corners beside the port. With both ends at ports, the link is routed like any other

### Hand-made routes

A route is hand-made when the user edited it (Selection and moving) or the app gave it. It keeps its bends: the router is not asked for it, and elements that move do not compute it again.

- When the element at an end moves or changes size, only the segment at that end changes. An orthogonal link stays orthogonal, and the end keeps its place along the side (its ratio when the size changes) or stays at its port. When both ends move by the same offset, the whole route moves
- Bends that an end element covers, or comes nearer to than 10 px, are removed, and the link enters the element from the side where the rest comes from. At a port, the next bend moves away instead
- Reconnecting an end changes only the segment at that end, and loading does the same to an end that is off its element
- Splicing a node into the link divides its route at the node. Copies keep the route
- It becomes automatic again when a straight link has no bends left, when it cannot be fitted to its ends, when the line form of the link changes, when `ArrangeAsync` moves or resizes an end element, and with `ResetRoutes`. The links that delete and reconnect makes are automatic
- While an end is drawn to the band of a collapsed group, the route is fitted to the band, and expanding brings the former one back
- It does not avoid nodes, and the link is not one of the parallel links. Curved links have none

### Jumps over crossing lines

A link can jump over the other links it crosses. `Jump` of the link type, or of the `Look` of the link, chooses the form: `None` (default), `Arc` (a half circle that bulges up) or `Gap` (the line is cut).

- Where a segment of a link with jumps crosses a segment of another link, it jumps if it is the more horizontal of the two. If both are equally steep, the link in front jumps. The setting of the other link does not matter, and a link without jumps keeps its shape
- A jump is 10 px wide. Crossings closer than that share one jump, and an arc then becomes a flat bridge
- A crossing is jumped only where both links run straight for 5 px on each side of it, outside the end markers and the rounding of the bends. Curved links neither jump nor are jumped. A link does not jump over itself, over a link that runs on the same line, or over a link hidden by a collapsed group
- Jumps are only drawn. The points of the route, hit testing, labels and badges follow the line without them. `GetLinkGeometry` has them in `Path`, and an export draws them
- After a change, only the links whose jumps changed are drawn again. The lines JS draws while dragging have no jumps, and the jumps of the other links follow on release

### When routes are computed again

- When an element is added, deleted, moved or resized, the links attached to it, and the links whose routes pass within the margin of its rectangle before or after, are computed again. The routes of the other links do not change
- When the ports of an element or the sizes of the labels outside it change, the links attached to it are computed again. When an element collapses or expands, the links whose drawn ends change are, and those passing the nodes that were hidden or show again. On expanding, an automatic link that was hidden, drawn to a band or near a hidden node gets back the route from before the collapse, in whatever order the elements expand, if its ends, the nodes around it and its set of parallel links are the same and no link lies on it that did not before the collapse. It waits while a node that showed near that route at the collapse is still hidden. That route is saved (Saving routes), but not copied. A link that comes out of a closed branch without such a route is computed again if it lies on another link, and so is a shown link that it lies on and that the change has not computed, one that came out with its route included. Neither counts links that lay on each other before the collapse
- When a link joins or leaves a set of parallel links, or their labels at the middle or their ports change, the whole set is computed again
- The new routes are in the same change as the operation, for up to 20 ms of computing per change. Beyond that, a link whose simple route avoids the nodes gets it at once, and the others get a provisional simple route and are computed afterwards, 4 ms at a time with the browser drawing in between. Loading works the same way
- The later results join the change without a new undo step. They are written together when all are done, or when the oldest has waited a second. A result that crosses a node added or moved in the meantime is computed again, and so are such links after undoing a step that moved nodes
- Computing afterwards needs the browser (WebAssembly) or a `SynchronizationContext` (Blazor Server). Elsewhere, such as in a console or on a server without a view, every route is computed in the change, and the change waits for asynchronous routers
- While dragging, JS draws a simple route that does not avoid nodes (the same form, with 1 or 2 bends, and parallel links side by side), and the route of C# replaces it after the commit. Links at ports with a `SwitchGroup` are drawn at the nearest ports, without asking the connection rule of the app. Hand-made routes are drawn as C# will fit them. A link being drawn or reconnected runs alone until then, and a loop being drawn takes its corner without looking at the nodes
- Computed routes are saved, and loading computes again only the links without a route, with a point beyond ±2e12, or whose ends no longer match, and parallel links that lie on each other (Saving and export)

### Replacing the router and reading routes

- The app can replace the router by registering one in the schema, also per link type. It receives the positions and directions of both ends, the rectangles of the nodes to avoid, the link type, the line form and the grid size, and returns a list of points from the position of the source end to that of the target end, or the reason it could not route. An end that stops in front of a label is given outside the label (Ends). Loading and undo or redo compute again the routes that do not start and end there
- For parallel links, the router gets the ends before the links are shifted, from the source to the target of the first link of the set, and the library shifts the route it returns. It is not asked for loops
- With an asynchronous router, where routes can be computed afterwards, the commit stores a simple route, and only the route is replaced when the router finishes. The replacement joins the undo step of the operation. When the diagram has changed in the meantime, the result is thrown away and the route is computed again (Commit and validation)
- The cancellation token of a request is canceled when its result is no longer needed: the route is asked for again, the link is deleted (by undo too), or the diagram is loaded. Links that are provisional without a request after undo and redo, and in a diagram made from a snapshot, are asked for again
- A link knows whether its route is provisional, a result of the router or hand-made, or why it could not be made
- The app can read the points of a route and the drawn geometry (end positions, marker positions and directions, the path), and give a link a hand-made route

### Ends

- The end markers are none, arrow, open arrow, circle and diamond, chosen separately for the source and the target (link type, and the `Look` of a link). Both have the same size (`MarkerSize`, 10 px by default), and the stub length does not grow with it
- An end attached to a whole element stops at its outline: the shape with its rounded corners, or the bounds for icons (an AWS resource icon stops at its 48 px frame)
  - A path shape counts as closed, and only inside its bounds. An orthogonal line looks for the outline up to the second diagonal of the bounds, a straight or curved line takes the farthest one from the center, and an end that finds none stops at the bounds
- An end attached to a port stops at the port
- At an end with a marker, the line is shortened by the marker so that it does not stick out of it
- A line that would cross a label outside its own end element stops in front of the label: 4 px above or below the text, or 6 px before or after it. At a port, the line goes on to the port, and only the stub starts outside the label. When less than 10 px would be left between the ends, the labels do not count

### Line styles and hit testing

- The link type declares the color, the width and the dash (solid, dashed, dotted) as values or CSS variables, and the `Look` of a link can change them for that link (Rendering). Markers use the color of the line; in browsers without `context-stroke`, they keep the color of the look or the type when the selection or a state changes the color of the line
- Selection and hover use a transparent line over the visible one, `LinkHitWidth` wide on screen (default 10 px)
- A selected link is highlighted (Selection and moving)

### Geometry

- The core computes bounds, intersections and distances of rectangles and segments for the routing and checks of C#. In the first version, only the geometry of links is public (`GetLinkGeometry`)
- JS has the same formulas for the simple route while dragging and for cutting the ends

## 📐 Layout

The diagram places its elements by a built-in layout or one the app adds (`ArrangeAsync`).

### Arranging

- It places the whole diagram, or the children of one tree group. Without a layout given, it uses the arrangement or layout of the group type (for a group), the layout of the schema, then the layered layout
- The result is one undo step and keeps the top-left of what it places. Locked elements are placed too. The built-in layouts snap node centers and group top-lefts to the grid
- A route from the layout is kept when both of its ends match; the other links are routed again
- The built-in layouts compute in slices so that the view keeps responding. A newer call takes over from the older one. When the diagram changes while the layout runs (collapsing included), nothing is applied and the call says so
- Nothing is animated. The app fits the view afterwards when it wants to

### Built-in layouts

- Layered (the default): layers along the links with few crossings. Links are reversed to break cycles, and link labels widen the gap of their layers by their size, estimated from the text. Spacing 30 in a layer and 60 between layers
- Tree: the roots are the nodes without incoming links, a node with more than one parent goes under the first, and children keep their order. Spacing 20 between siblings and 60 between levels
- Force: 300 rounds from the current positions, so the same start gives the same result. Spacing 80
- Stack: a row or a column that wraps after a count, with spacing 20 and the alignment start, center, end or stretch. The order follows the positions (Groups)
- Layered and tree layouts go down, right, up or left. Labels outside the nodes take their room

### Groups

- Groups are placed from the inside out: the children first (by the layout of the group type when it has one), then the group takes the size of its children and padding (not under its minimum size) and is placed as one node
- A link across group frames counts as a link between the groups that contain its ends. Overlay groups follow their members, and elements on a frame stay on it with their links counting as the group's
- A collapsed group is placed as a node of the size of its band, and what it hides moves with it. Arranging the collapsed group itself places its hidden children
- A group type can have an arrangement (a stack) that places the children again in every change that adds, deletes, moves, resizes, collapses or expands them. With stretch, a line follows the child resized in the change, or else the largest child, and is not less than its children need (a group sized to its contents counts with the size of its contents, a node sized by its text with the size of its text, and the height of a collapsed group neither counts nor changes)
- In an arrangement, the children are ordered by their positions, and only moving changes the order: dragging a child past another does, and resizing (by any handle), collapsing, expanding and growing with the contents do not. Arranging the diagram or the group keeps the order too

### Tree arrangement

- A node type can arrange the tree under its nodes (`TreeArrangement`: `DiagramTreeLayout` or `DiagramMindMapLayout`). For a node of such a type without an incoming tree link, what its tree links reach is placed again in every change that adds or deletes nodes or tree links in the tree, reconnects them, resizes or moves nodes, or collapses or expands; it stays one undo step. The root keeps its position
- The mind map layout puts the children of the root on its left and right, and deeper nodes on the side of their parent. A column of children is the level spacing (60) away from the side of the parent, sibling branches are stacked by their bounds with the spacing (20), and a parent is centered on its children on each side. A child of the root goes to the side its center is on; within half its width of the center of the root, it goes to the side with the smaller total of branch heights and spacing (the right on a tie)
- Siblings are ordered by their positions. As in an arrangement (Groups), only moving changes the order and the side of the root
- A node inside a collapsed group keeps its place in the tree
- An element of a tree inside a group with an arrangement keeps the place the group gives it. So does an element inside a group that a tree places, when its own parent in the tree is outside that group. The branches of such an element are arranged from its place, and on a mind map they stay on its side of the root
- When an arrangement moves the root of a tree or an element whose branches start from it, the branches follow in the same change. Trees and the groups around them are arranged again until nothing moves, at most 10 times
- Arranging the whole diagram places an arranged tree with its root as one block, arranged inside by its own layout

### Outside layouts

- The app adds a layout with one asynchronous call. It receives the nodes (sizes with outside labels, ports, children, padding and positions relative to the parent) and the links (ports and label sizes), and returns positions relative to the parent, group sizes and, if it has them, routes, or an error

## 🧰 Palette

The palette (`MusselDiagramPalette`) lists the types of the schema that can be placed, together with the items of the app, and places them by dragging onto the view or by pressing. The view also has a type picker to search for and choose a type. JS handles the drag with pointer events.

### List and categories

- The items come from the schema of the diagram of the view passed as a parameter (`View`), and are built again when the schema changes. Nothing is drawn while `View` is null
- There is one item per type, for node and tree group types. Which types appear is in Palette filtering (Types and rules). Link types are chosen with the `LinkType` of the view, and shared item types never appear
- An item shows the icon of the type (otherwise a small version of its shape, with the proportions and the corners of the default size of the type in an 18 × 12 box, at least 2 px thick) and the display name. A display name that does not fit is shortened, with the full text in `title`
- When the type has a description (`Description`, plain text), `title` has it on the line after the display name. An empty description, or one of only spaces, counts as none
- Items are grouped under category headers, and a click on a header opens or closes it. The order, the display names and whether a category starts closed are in the category list of the schema. Categories not in the list come after it, and types without a category come first, without a header. Within a category, the order is the order in the schema
- `Categories` limits the categories shown (for tabs per category in the app, for example)
- The items of closed categories, and items outside the visible part, are not drawn. Item icons reference the same `<symbol>` as the view, and an icon is placed in the view when its item is drawn
- CSS changes the look. Colors use the same CSS variables as the view (Rendering)
- Items are disabled when the view is `ReadOnly` or `DropEnabled` is false
- The types placed recently show newest first under the header "Recently used" (the texts are in Languages), before the categories and after the types without a category. They also stay in their own categories. They do not show while searching, in a palette without categories, or when the palette does not show the type (with `Categories`, only the types of those categories show). The header opens and closes as the others do, and starts open
- The view keeps the recently used types. A type counts when the user adds an element of it from the palette, a drag source or the type picker. Pasting, duplicating, `PlaceAsync`, writes of the app, undo and redo, and rejected or canceled drops do not count. `RecentTypeCount` (default 5, 0 turns it off) is how many are kept. `RecentTypes` and `RecentTypesChanged` bind the type names (`@bind-RecentTypes`), so that the app can keep them, in local storage for example

### Items of the app

An item (`DiagramPaletteItem`) is a set of elements with a name, for parts that a user or a team places again and again. The app passes the items to `Items` of the palette, and keeps them where it likes.

- An item has an ID, a name, a category, a description and the elements. `CreatePaletteItem(name)` of the view makes one from the selection, with what a copy holds (Copy, cut and paste) and without the parents outside it, and returns `null` when nothing in the selection can be copied. Adding, renaming and deleting items are up to the app
- Items come after the types under the header of their category, or before the headers without one, in the order given. The search finds them by name and category, as it does the types. `Categories` applies to them too
- The icon of an item with one element at the top level is the look of that element. Otherwise it is the outlines of the elements at the top level
- An item with elements of unregistered types is disabled, with the types in `title`. An item whose elements break the structure is disabled too. Renamed types and icons get their new names (Types and rules)
- An item is placed by dragging and by pressing, as a type is (Placing). The preview is the outline of the whole set. The snapping, the target highlight and the reasons are those of a type; it never splices into a link and never goes on a frame
- The elements are added as `PlaceAsync` adds them: new IDs, `Pasting` and `Pasted`, the rules of a paste, one undo step and the placed elements selected. An item does not count as a recently used type
- When the app replaces an item in `Items` with another of the same ID, the new one is shown and placed from then on, also while the place tool holds the item
- `PlacingItem` is the item the place tool places, and goes before `PlacingType`. `@bind-PlacingItem` follows what the user picks. A type name that the app sets in `PlacingType` clears it

### Large previews

- Resting the mouse or the pen on a type or an item for 400 ms shows it beside the palette as the view draws it, with the templates, the icons and the links. While one is shown, moving to another shows it after 100 ms. There is one preview at a time
- It is at most 280 × 200 px, never enlarged, on the right of the palette, or on the left when there is no room there, then below the item, then above it
- A type is shown with its default size and the label and data it would be placed with, so the function that makes them also runs for a preview. A type sized by its content shows its default size
- Moving off the item, pressing it and scrolling take the preview away. Touch and disabled items have none. The preview does not take the pointer
- The preview has the `class` of the view, so the CSS of the app applies to it

### Search

- Typing in the search box above the list filters by display name, search words, category display name and type name. The description is not searched
- Matching is partial and case-insensitive. With words separated by spaces, only the items that contain all of them appear
- While searching, only the categories with matches show, open. Within a category, exact matches of the display name come first, then prefix matches, then the rest, each in the order of the schema. Without matches, a message says so (the texts are in Languages)
- The app can pass a function that normalizes text before comparing (full-width and half-width, hiragana and katakana and so on)
- The type picker uses the same search. Without `SearchNormalizer` it runs in JS with the same capitals and spaces as C#, so only a few letters, such as ı and Greek letters with a subscript iota, can match differently

### Placing

| Step | Behaviour |
|---|---|
| Press | With the mouse and the pen, pressing an item and moving 4 px starts a drag. On touch, moving after a long press (400 ms) starts it, and moving before that scrolls the palette |
| Outside the view | The icon of the item follows the pointer |
| Over the view | A semi-transparent preview of the element (the shape and icon of the type) is drawn at its real size for the zoom. The center of the preview follows the pointer, with snapping and guides (Snapping and guides). For a type drawn by a template, the preview is a frame of the default size with the icon. A type that can be on a frame snaps onto a frame as when moving (Selection and moving) |
| Target highlight | The group that will be the parent, and a link to splice into, show the drop target look. Where the element cannot be placed, the "not allowed" look and the reason show |
| Release | Where the element can be placed, it is added. Outside the view, over the palette, and where it cannot be placed, nothing is added, and the icon moves back to the center of the item in 200 ms. Where it cannot be placed, the reason shows at the release (Commit and validation) |

- The new element is placed at the position of the preview, with the default size of the type. Its label and data are the defaults of the type. When the type registers a function, the function makes them from the diagram and the value of an external drag source (External drag sources), for example a numbered name
- The view gets the focus at the release, and the new element is selected when it arrives, unless the user or the app selected before then
- Adding is one change, which includes splicing into a link. `Dropping` and `Dropped` report the type, the position, the parent, the value and the link spliced into, before and after. Before, `Cancel` stops it and a reason can be returned (Commit and validation)
- A placed group does not take the elements under it as children
- Auto-scrolling at the edges, Esc and a second finger work as for moving (Selection and moving), and after Esc and a second finger the icon moves back as well. The conditions of auto-scrolling are counted again each time the pointer comes into the view, so passing an edge on the way in does not scroll
- With reduced motion (Accessibility), when the item is no longer shown and when the palette or the drag source goes away, the icon goes away at once without moving back
- When the diagram is replaced during a drag, the view lets the drag go, the icon keeps following the pointer, and the view takes the drag again at the next move. When the view goes away, it lets the drag go in the same way

### Placing by pressing

Pressing an item of the palette without dragging it picks the place tool, and the next press on the view places the element there. An app picks it with `Tool` `Place` and the type name in `PlacingType` or an item in `PlacingItem` (for a toolbar, for example).

- The item of the picked type is marked in the palette (`data-placing`), and the view gets the focus. Pressing the same item again, Esc in the view or anywhere else on the page, and another `Tool` end it. Pressing another item changes the type
- With the mouse and the pen, the preview follows the pointer over the view, with the snapping, the guides, the target highlights, the links to splice into and the reasons of a drag (Placing). Touch shows no preview, and the point tapped decides
- The element is placed where the press is released, whatever is under it, with the checks, the events, the selection and the recently used types of a drop. A press released outside the view places nothing
- Dragging with the mouse or the pen places the element with the dragged size, from the point pressed to the point released
  - Both corners snap as in resizing (Snapping and guides), the first one when the drag begins, and the size does not get smaller than the minimum size of the type, or 10 when the type has none
  - The innermost group at the point pressed becomes the parent, and the element is not spliced into a link. A drag may end outside the view, and the view pans near its edges
  - Esc ends only the drag, and the tool stays
  - Items of several elements, types without the `Resize` permission or sized to their contents, a press that snaps onto the frame of a group, and views with `ResizeEnabled` off place the usual size at the point released
- After placing, the tool returns to `Select`. It stays with `ToolLocked` (off by default), when Ctrl (Cmd on Mac) is held at the press, and where the element cannot be placed; there the reason shows for 3 seconds. `PlacingType` keeps the last type. When C# rejects the element afterwards, the tool has already returned
- Panning (Space+drag, middle button, a one-finger drag), pinching, the wheel, the keys and dragging from a palette work as usual while the tool is picked, and the preview is hidden during a drag from a palette. Pressing selects, moves, connects and edits nothing, double-clicks included, and the buttons of the selection, the connect arrows and the menu are hidden
- Picking the tool commits the text being edited, closes the type picker and ends a link that waits for its second press. The type picker and the text editor that the keys open afterwards take the presses on them, and the tool stays
- When the type is not registered, or is a frame that draws over elements, or when the view does not take drops (`ReadOnly`, `DropEnabled`), `Place` works as `Select`
- An element wrapped in `MusselDiagramDragSource` does not pick the tool when it is pressed

### Dropping files, text and URLs

Files, text and URLs dragged from the OS or from another page are given to the app with their place (`ExternalDataReceived`), and the app decides what to make of them. It adds elements with `PlaceAsync`.

- The event has the files (`IBrowserFile`, as with `InputFile`), whether there is text, the URL, the position in the diagram, the element under the pointer and the innermost tree group at the position that is neither locked nor collapsed. Folders are left out. A text that is only a web address is given as the URL too
- Names, sizes and types are sent at once. The content of a file and the text are sent only when the app reads them, and can be read until the handler completes. Reading more than the maximum the app gives is an error
- A view receives them when the app handles the event, unless it is read-only, `DropEnabled` is off or it waits for `PickAsync`. While they are over the view, a frame shows that it receives them (`mussel-diagram-receiving`). There is no preview, because the content is not known before the drop
- A view that does not receive them keeps the browser from opening a file or a URL dropped on it, and shows the "not allowed" cursor of the browser
- Text and URLs dropped on a text field in the view, and files dropped on a file input, are left to it. A drag that the app handles itself (`preventDefault`) is left alone

### Parent and where an element can be placed

- The parent is the innermost tree group under the pointer at the release that accepts the type (as for moving, Model). Locked groups and collapsed groups are never parents. Without such a group, the element goes to the top level. An element that snapped onto a frame goes on it, and that group is the parent
- The following checks run in order, and the first one that fails gives the reason. JS checks while dragging, and C# at commit

| Order | Check | Reason |
|---|---|---|
| 1 | The type is below its maximum count | Count |
| 2 | A group accepts it, or it can be at the top level | Nesting |
| 3 | The app rules (at commit only) | The reason of the app |
| 4 | The box lies inside ±1e12 (at commit only) | Nesting |

- The reason has a kind and a text. While dragging, it shows next to the pointer. A rejection at commit is in Commit and validation (the texts are in Languages)
- Placing from the type picker runs the same checks. The parent when placing from an arrow or a port is in Adding a connected element

### Dropping on a link

- Releasing one node on a link splices the node into the link. This works when placing from the palette, and when moving a single node that has no links
- When the link to splice changed after the drag started, or the moved node got a link meanwhile, the whole operation is rejected as changed and goes back
- On a link means that the pointer is in the hit area of the link (`LinkHitWidth`). With several links, the frontmost counts
- Splicing works only when both new links, from the old source to the node and from the node to the old target, pass the connection rules with the link type of the old link. The connection points of the node, on the incoming and on the outgoing side, are the first declared ones that can connect
- When splicing works, the link is highlighted. On release, the target of the old link moves to the node, and a link of the same type goes from the node to the old target (with the default data of the type). The old link keeps its ID and data
- With `InsertShiftEnabled` (off by default), splicing makes room when there is less than `QuickAddSpacing` (default 80) between the elements, in the same change. Along the axis from the old source to the old target (the one with the wider gap), the node moves away from the source, and the old target moves away from the node, each only by what is missing, rounded up to the grid with `SnapToGrid`. Everything that links reach from the old target moves by the same amount, when it has the parent of the node and lies ahead of the old source; an element deeper in another group counts as that group. With enough room, nothing moves. Elements that cannot move there (lock, permissions, `MoveAxis`, staying inside the parent, on a frame) stay, and when the old target is one of them, nothing moves. Nothing moves in an arranged frame or tree, which places its elements itself, or with `MoveEnabled` false. `Bounds` of `Dropped` and `Offset` of `Moved` are those of the release, and `Snapshot` has the final places
- When splicing does not work, as for a link drawn to the band of a collapsed group in place of an element inside it, the link is not highlighted, and the release places the node normally
- While Alt is held, or while the node snaps onto a frame, nothing is spliced. Groups are never spliced

### Type picker

A small list that opens over the view to find and choose a type. It has a search box, and items that look like those of the palette.

| Opened by | Types | Placed at |
|---|---|---|
| Releasing a link, or making its second press, on empty space (Connecting) | Types that can connect to the starting connection point | That point, as the center |
| A click on a connect arrow, or, except with `Tool` `Connect`, on a port that can start a link | Types that can connect to that connection point | Away from the arrow or the port, in its direction (Adding a connected element) |
| The command "Quick add" | Types shown in the palette | The pointer position as the center (the center of the visible area when the pointer is outside the view) |

- Every list shows only the types that can be placed at that position (Palette filtering in Types and rules). Without such types, it does not open
- The order is the order of the palette, and typing filters as in the palette. While the search is empty, the recently used types (List and categories) come first, newest first, with a line below them
- Below the list, the description of the chosen type shows, up to 3 lines. Without a description, nothing shows there. Items have the same `title` as in the palette
- ↑ and ↓ choose, and Enter or a click places. An Enter pressed while the search with `SearchNormalizer` waits for C# places the first type of its answer. Without an answer within 60 seconds, the search stops waiting and drops that Enter (another Enter chooses from the list as it is), and an answer that arrives later does nothing. Esc or a click outside closes the list and creates nothing. During IME composition, Enter and Esc belong to the composition
- While the list is open, a preview frame with the size of the chosen type is drawn at the position. When it was opened from a link, an arrow or a port, a preview line from the connection point is drawn too. The list opens where it fits in the view
- The placed element is snapped to the grid, passes the checks of Parent and where an element can be placed, and is selected as a dropped one (Placing). When the list was opened from a link, an arrow or a port, the element is connected at its first declared connection point that can connect, and adding and connecting are one change (`Connecting`, `Connected`). When it was opened by the command, `Dropping` and `Dropped` report it
- The app can open it too, at a position it gives (on a double-click on the background, for example). It does not open during a drag, including a drag from a palette or a drag source
- It places one element at a time. To add several in a row, use the place tool with `ToolLocked`

### Adding a connected element

- A click on a connect arrow (Connecting), or, except with `Tool` `Connect`, on a port that can start a link, opens the type picker from that connection point. From an in port, the new element becomes the source of the link. A click on a port does not change the selection
- The element of the chosen type is placed in the direction of the arrow or the port, `QuickAddSpacing` (default 80) away from the bounds of the original element. On the other axis, its center lines up with the center of the original element for an arrow, and with the port for a port
- The parent is that of the original element. When the nesting rules do not allow it, the position decides (Parent and where an element can be placed)
- The element stays where it is placed, even over other elements. Looking for free space is added later, when needed

### External drag sources

- Wrapping an HTML element of the app in `MusselDiagramDragSource` lets a drag start from it, as from a palette item. Its parameters are the type and a value (a string); it takes no view
- The view under the pointer takes the drag, again each time the pointer enters it, so one drag source places into any view. A view that does not register the type, is read-only, has `DropEnabled` off, awaits an answer or waits for `PickAsync` does not take it: over it, the not-allowed cursor shows, the icon stays, and a release adds nothing and sends the icon back. A view that awaited an answer takes the drag at a move after the answer
- When a view takes the drag, it commits its text editing and closes its type picker
- The value goes to `Dropping`, `Dropped` and the function that makes the label and data of the placed element (Placing), for example to make an element from a row of a table of the app
- Palette items work the same way, and only the view of the palette takes them. When that view does not take the drag, it does not start

### Importing icon sets

- An icon set is a prefix and its icons (ID, SVG content or a function that reads the SVG file, the same for dark backgrounds, width and height, name, category, search words). It is added to the schema, and the icon of a type and the `Icon` of an element refer to an icon as `prefix:ID`
- The core reads Iconify JSON (the prefix, the content and size of the icons, the categories, and aliases, also of aliases, whose rotations and flips add up and whose width, height, left and top come from the nearest alias that has them) and sets of SVG files (a zip or a folder, where a file longer than 4 Mi characters is reported as `UnreadableIcon`). A function can make the ID, the name and the category from the relative path of a file (by default, the file name is the ID and the name, and the folder name is the category). In a folder, the folders inside that cannot be opened are skipped
- A set of SVG files can also be taken as a list without reading them (`FromFiles`): the app passes the relative paths and a function that reads a file. An icon is read and sanitized the first time something shows it. An icon that cannot be read (or is longer than 4 Mi characters) is not drawn and not reported
- The function can mark a file as the form for dark backgrounds of the icon with the same ID (`Dark`). It is read along with that icon and drawn with it (Rendering)
- It reads only the streams and files the app passes, never the network. No icon sets are bundled
- Imported SVG is sanitized (Saving and export). The IDs inside an icon get a prefix per icon
- When the app passes a base type (shape, default size, label slots, ports, rules), a type is made for each chosen icon. The type name is `prefix:ID` of the icon by default, and the display name, the category and the search words come from the icon. The app adds the types to the schema and replaces it
- An icon is placed in the document once, the first time something shows it (Rendering). The view, the palette and the type picker reference the same one
- Two versions of a set can be compared (`Compare`): the core gives the references (`prefix:ID`) added and removed, each once and in ordinal order. Only the prefixes and the IDs are compared, not the content, so sets taken as a list are not read. An icon whose name changed is both removed and added. The types and the `Icon` of elements get their new names from `Renames`, a map of the app
- How to read the official AWS package and make its IDs is in AWS architecture diagrams

## 🗺️ Minimap

The minimap (`MusselDiagramMinimap`) shows the whole diagram in small, and a frame around the visible area of the view. JS draws it on a canvas from the element table (Commit and validation), without rendering in C#.

- It shows the view passed as a parameter (`View`), and nothing while `View` is null
- The app sets its place and its size with CSS, beside the view or over it, but not in the child content of the view. Operating it does not take the focus from the view

### What it shows

- Nodes are filled boxes, and groups frames with a light fill (a collapsed group is its band), whatever their shapes. Links, labels, hidden elements, states and render overrides are not shown
- The colors are the fill and the stroke of the `Look` of the element, then those of its type. The theme (`--mussel-diagram-minimap-…`) gives the color of a fill that draws nothing and of a stroke that is not declared. The colors of a node type with an icon do not count, and with forced colors only those of the theme do. Selected elements show in the selection color
- The area the view shows has a frame, and a cover lies over the rest
- The range is the whole diagram and the area the view shows together, fitted with its proportions and a margin of 4 px
- A change of the elements, the selection, the schema, the theme or the size of the minimap draws it again, at most once a frame. Panning and zooming draw only the frame and the cover while the range stays the same. Dragged elements show at their new place after the commit

### Operations

| Operation | Behaviour |
|---|---|
| Drag the frame | Pans the view. The range stays the same until the release |
| Press outside the frame | Centers the view there. Dragging pans on from there |
| Wheel | Zooms the view around its center, whatever `WheelMode` is |

- The left mouse button, a pen and one finger drag
- `PanEnabled`, `ZoomEnabled`, `MinZoom`, `MaxZoom` and `PanBounds` of the view apply. With `ZoomEnabled` false, the wheel goes to the page
- `ViewportChanged` of the view reports the result when the movement stops and at the release

## 🚦 Commit and validation

A user operation is shown by the browser first, then checked by C# and written to the model. Changes through the methods of the app pass neither rules nor events (Model).

### Commit flow

On release (for a command, when it runs), JS sends the operation and the selection of that moment to C#, once. Except for connections (with the elements they add) and commands, it also sends the version of the element table the operation started from. A move sends how far the elements moved, and a resize how far each edge moved, and C# adds them to the bounds of that time. The element table is the copy of the elements that C# gives JS, and its version grows by 1 each time C# sends the copy or a change. C# takes them one at a time, in the order they arrive for each diagram, and checks and writes in this order. An operation whose view is disposed while it waits for its turn, or that comes after, is dropped: a commit is canceled, and a command, undo and redo do nothing.

| Order | Step | Reason for rejecting |
|---|---|---|
| 1 | For an operation that sends a version, nothing has changed what it writes (the positions and sizes of the moved elements, of the contents of moved overlays and of what tree links carry, parents, ends, hand-made routes, text) since that version, except earlier commits of the same view; commands and undo of the same view do count | The diagram changed |
| 2 | The declared rules (Types and rules) are checked again on the current snapshot | The reason of the rule |
| 3 | The app rules | The reason of the app |
| 4 | The before event (`…ing`). `Cancel` stops the operation, and a reason can be returned | The reason of the app, otherwise "Canceled" |
| 5 | The model is written. Dependent changes (descendants, group sizes, deleting attached links, routes) are in the same change | — |
| 6 | The after event (`…ed`) and `Diagram.Changed` | — |

- When a commit is rejected, the commits sent before JS received that answer are rejected too, without a reason. The first commit after one that failed or got no answer is the exception: it is made on the display that went back, so JS sends it as knowing every rejection, and its answer gives JS the count again. When it carries the version it started from (a move, a resize, a reconnection, a route, a drop or text), C# rejects it as changed if an operation of a user, in this view too, changed the diagram after that version. Changes of the app and routes that arrive later are checked by step 1, as for any commit
- When the diagram changes while step 4 is awaited, steps 1 to 3 run again before writing
- When the view gets another `Diagram` while an operation waits, or after JS sent it, nothing is written to either diagram, and `CommitRejected` reports it as changed. A cut then deletes nothing
- A built-in command that a handler of the before or after event, or of `CommitRejected`, starts runs at once, inside the operation, whether the handler awaits it or not. A command that is not awaited is inside the operation only until the handler returns
- App rules are synchronous functions. Checks that wait (asking a server, for example) belong in step 4

### Events

| Operation | Before | After |
|---|---|---|
| Move | `Moving` | `Moved` |
| Resize | `Resizing` | `Resized` |
| Connect (including elements placed by releasing a link, and connected elements added from an arrow or a port) | `Connecting` | `Connected` |
| Reconnect | `Reconnecting` | `Reconnected` |
| Place (palette, external drag sources, quick add, splicing into a link included) | `Dropping` | `Dropped` |
| Delete, cut | `Deleting` | `Deleted` |
| Text editing | `TextCommitting` | `TextCommitted` |
| Paste | `Pasting` | `Pasted` |

- The before events carry what will be written, and the after events what was written and the snapshot. Elements deleted along with it are included
- Align, distribute, order, lock, group and ungroup, and changing members raise no before or after events, but still pass the rules. To stop them, disable the command (Commands and keys)
- Moving the label of a link and editing a route raise none either. To stop them, turn `MoveEnabled` off or take the move permission from the link
- Undo and redo pass neither the rules nor the before and after events (Undo)
- An exception from a handler of an event raised from the script, or from app code the script runs (`Execute` and `CanExecute` of a command, `SearchNormalizer`, `CreateContent` of a type), reaches `ErrorBoundary`, as with an ordinary Blazor event, and the script gets a failure. Without an `ErrorBoundary`, it can end the circuit of Interactive Server

### Waiting

| `CommitMode` | Behaviour |
|---|---|
| `Optimistic` (default) | JS shows the result at the release, and takes the next operation without waiting for the answer. When the commit is rejected, the result is undone and the reason shows |
| `Wait` | JS shows the result with the awaiting commit look, and starts no new editing operation until the answer arrives (panning, zooming and hover still work). When the commit is rejected, the result is undone and the reason shows |

- JS shows the results first for pointer operations (move, resize, connect, reconnect, place) and for text editing. For commands, the rendering of C# shows the result in both modes
- When a text edit is rejected with `Wait`, the editor stays open with the reason (Esc gives up). With `Optimistic`, the old text comes back
- When the commit call fails (the connection is lost, for example), the result is undone as for a rejection. A commit without an answer within 60 seconds counts as failed, and an answer that arrives later does nothing

### On rejection

- JS removes the provisional display and returns to the current snapshot
- A move or a resize under way takes its start again from what went back: the position, the snapping, the drop target and the limits of staying inside the parent. It is canceled when the links of its elements changed, or for a move when the elements it carries changed, and nothing happens until the release
- The same happens when a change from C# removes an element or a link that a move or a resize carries, or the element that a connection or a reconnection starts from: the operation is canceled, and nothing happens until the release
- The reason shows next to where the operation happened, until the next operation starts or for 3 seconds. CSS can change its look (the texts are in Languages)
- `CommitRejected` reports the operation and the reason (for notifications of the app, for example)

### Provisional display and late results

- Until the rendering of the snapshot after the commit arrives from C#, JS keeps the provisional display (the moved elements, links with simple routes, the preview of a placed element, the written text). Each rendering carries its snapshot number, which tells JS which one has arrived. When another diagram is passed to the view, the provisional display of the commits that wait is dropped as on a rejection, and the elements are drawn anew from the new diagram. An operation under way (a drag in the view, a drag from a palette or a drag source, text editing, the type picker) is canceled as with Esc and sends nothing
- A rendering that arrives before the commit is sent does not undo its provisional display. When a rendering or a change arrives during a drag, JS makes the provisional display (the elements that move, their links, the label, and the line and the candidates of a connection) again on top of what arrived, even while the pointer is still. Once the commit is sent, JS shows the renderings as they arrive, because the next one may be the commit's own; a rendering by another writer that arrives within that round trip can show the earlier state for a moment
- An element or a link that the commit leaves as it was (a link whose route stays the same, for example) goes back to how it was drawn before the operation
- When the answer tells the snapshot number of the commit before its rendering arrives, JS writes the provisional display back over the renderings until that one arrives. On Server the answer can come first, since renderings wait while too many are not acknowledged
- An element that two commits, or a commit and the current drag, wrote follows the later writer: while the later commit waits for its answer, the renderings show as they arrive, even when the earlier one has its answer
- Two overlaps within the round trip of a commit are left as they are, since the final state is right: in Wait, text committed just after another writer changed the same slot is rejected, and committing it again is rejected once more until that change reaches JS; and while a later commit of the same elements waits, the table changes of the earlier one put the selection back for a moment, so grabbing the element again in that moment starts its preview from there
- The provisional display computes port positions and cut ends with the same formulas as C#. When the rendering arrives and replaces it, elements do not move; only the links change from the simple route to the route of C#
- The result of an asynchronous router is applied when both ends and the nodes to avoid have not changed since the snapshot the computation started from. Otherwise it is thrown away and computed again (Link routes)

### Whole-diagram check

- `Validate` returns the list of issues (`DiagramIssue`) for a snapshot and a schema. It throws nothing itself (an exception from a function of the app in the schema reaches the caller), and works the same without a view (on a server, for example)
- An issue has a severity (error or warning), a kind, a text, and element IDs (with a port or a slot)

| Checked | Severity |
|---|---|
| Links that break the connection rules (permissions excluded, app rules included) | Error |
| Parents that break the nesting rules (app rules included), and top-level elements of types that cannot be at the top level | Error |
| Types over their maximum count, and required types the diagram does not have | Error |
| Required ports without links, and links to ports that no longer exist | Error |
| Shared item IDs with no target | Error |
| Elements of unregistered types | Warning |
| Element icon URLs that were not used (Saving and export) | Warning |
| The whole-diagram check of the app | Decided by the app |

- The app decides when to check (on every change, before saving and so on)
- Structural errors fixed while loading (duplicate IDs, links without ends, parent cycles) come back in the same form (Saving and export)

### Showing the results

- Passing a list of issues to `Issues` of the view gives the elements with issues the error or warning look, shows a badge (State overlays) and adds the texts to the tooltip
- Issues without elements (a missing required type, for example) are not drawn in the view
- The commands "Next issue" and "Previous issue" select the elements with issues from top to bottom and left to right, and bring them into view
- There is no list component. The app builds the list, and uses the API of the view to select an element and bring it into view

## ⏪ Undo

The diagram (`Diagram`) holds one undo history, which every view of the diagram goes through. A step is the values that a change wrote, before and after it.

### What is recorded

| Origin | Recording |
|---|---|
| `User` | One step per commit |
| `Api` | By default, one step per call (one step for a `BeginUpdate` scope). The history mode can be chosen when writing |
| `Undo`, `Redo` | Not recorded. They move through the history |
| `Load` | Not recorded. It clears the history |

| History mode | Behaviour |
|---|---|
| `Record` (default) | Recorded as one step |
| `Skip` | Not recorded (updates from a server, automatic corrections and so on; Changes that are not recorded below) |
| `Merge` | Merged into the previous step (when writing in an after event right after an operation, for example). Without a previous step, or when there are steps to redo, the same as `Record` |

- The history mode is passed to the methods and to `BeginUpdate`. The changes inside a scope follow the mode of the outermost scope
- A step includes the dependent changes (descendants, group sizes, deleting attached links, routes, splicing into a link, connecting a placed element). The result of an asynchronous router joins the step of its operation (Link routes)
- Changes with nothing different before and after are not recorded. The selection, and the position and zoom of the view, are not in the diagram, so they are not recorded
- Recording a step clears the steps to redo. `Skip` changes do not clear them
- The history keeps up to `UndoLimit` steps (default 100, a negative number counts as 0), dropping the oldest
- Code that builds a diagram writes with `Skip`, or clears the history with `ClearHistory` when it is done
- The sizes JS measures (of nodes sized by their text and of labels outside elements) join the last step when it was the last change and added the element or changed its type, size or text. Otherwise they leave the history as it is (the steps to redo stay). They do not turn `IsModified` on

### Changes that are not recorded

A `Skip` change is not undone, and does not touch the steps. Undoing or redoing a step from before it puts back only the values that are still as the step left them.

- The values count one by one: the position, the size, the parent, the type, each text, the look, each end and so on (the data as a whole). What a `Skip` change has written since stays, and the rest goes back
- An element the step deleted comes back, unless a `Skip` change has added one with its ID. An element the step added goes away with its links, and what a `Skip` change has put into it moves out to its parent
- A parent, an end or a member that no longer exists is left out, and the rest goes back. A link without an end, and an overlay group without members, do not come back
- The change then goes on as any write does: arrangements, group sizes and routes follow. A link takes its former route when it still has the same line form, meets its ends and goes around the nodes, and is routed again otherwise. A hand-made route is fitted to the ends instead
- A step that would no longer change anything is dropped

### Undo and redo

- Undo puts back the values from before the step, and redo those from after it, with the places of the elements in the stacking order. Without a `Skip` change in between, the diagram is exactly what it was. Both make a new snapshot, and `Diagram.Changed` reports them with the origin `Undo` or `Redo`, listing the changed elements
- They pass neither the rules nor the before and after events (Commit and validation)
- When a command of a view runs them, that view selects the elements the step worked on that still exist (not those that changed along with them, such as descendants, routes, group sizes and measured sizes)
- The app can call `Undo` and `Redo` too. `CanUndo` and `CanRedo` tell whether they can run (for enabling commands)
- They are not taken during a drag, or while a commit is awaited with `Wait`. With `Optimistic`, they run after the commits that wait for an answer
- The keys are in Commands and keys. During text editing, they undo and redo inside the editor
- Names for steps and saving the history are added later, when needed

### What a step holds

- A step holds the changed elements as they were before and after, and their places in the stacking order. It holds no snapshot, so the history takes memory for what changed, not for the size of the diagram

## ⌨️ Commands and keys

A command is a named operation in the command registry of a view (`DiagramCommandRegistry`). The keys of the view and the toolbar and menus of the app run the same commands.

### Command registry

- `Commands` of the view gives the registry. It starts with the built-in commands (the table below)
- A command has a name, a display name, keys, whether it is enabled, a checked state, and what it does. The commands of the app are added in the same form
- For built-in commands, keys can be changed and removed, an enabled check can be added, and what they do can be replaced
- The enabled and checked states are checked again whenever the selection, the diagram or the state of the view changes, and `Changed` reports it (to enable and disable toolbars and menus). `Changed` also comes after `Add`, `Remove`, `SetKeys` and `SetExecute`, and when the view gets another `Diagram` whose options differ
- `ExecuteAsync` (a name and an argument) runs a command. Only `Group` and `CreateOverlayGroup` (a type), and `QuickAdd` and `Paste` (a position) take an argument
- Display names follow the texts of the language (Languages)
- There are no toolbar, menu, context menu or command palette components. The app builds them from the registry, and the view reports where a context menu is asked for (Selection and moving)

### Keys

- The view takes keys only when it has the focus (Selection and moving)
- A key is written as modifiers (Ctrl, Alt, Shift) and a key joined with `+` (`Ctrl+Shift+Z`). On Mac, Ctrl means ⌘ and Alt means Option. A key pressed with the Control key of a Mac or with the Windows key matches no command
- A key belongs to one command only. The last assignment wins
- JS matches the keys, and stops (`preventDefault`) and runs only the keys of enabled commands. The keys of disabled commands go to the browser, except that the keys that would scroll the page do not scroll it (Keys)
- While a command, a commit or a click on a badge is still on its way to C#, the keys of registered commands are held. They run in order once C# has answered, or after 60 seconds without an answer, if the command is enabled then. A selection change on its way (for up to 60 seconds, as for commits) does not hold them: the keys go to C# at once, and C# runs the command if it is enabled for that selection. During a drag, the keys of all commands are stopped and do not run, and so are the keys of the commands other than the view and selection commands while a `Wait` commit awaits its answer. While pressing, and while a `Wait` commit awaits its answer, the keys of the move commands are stopped too
- Commands that only change the view or the selection (zoom, fit, select all, clear selection and the commands that select with keys), and the commands that move with keys, run in JS at once when a key starts them, unless the app changed what they do or when they are enabled. For the others, JS sends the name and the selection of that moment to C#
- During text editing, and when an input in a template has the focus, the keys used for typing (no modifier, Shift only, the arrow keys with any modifiers, Ctrl+Z, Ctrl+Y, Ctrl+Shift+Z, Ctrl+A, Ctrl+C, Ctrl+X, Ctrl+V) go to the input, and the text editor keeps Enter with any modifier. F1 to F12, with or without modifiers, are not treated as typing keys (when they are command keys, they run the command). During IME composition, no key is a command, and Space does not pan
- In the text editor, Tab and Shift+Tab that are keys of a command are command keys when the command is enabled, or when the key is held or sent to C# (as above): the text is committed first, the focus stays in the view, and the command runs once the commit is answered. It does not run when the commit is rejected. Otherwise Tab and Shift+Tab move the focus and commit, as without a command (Editing text in place)
- Esc cancels the operation and clears the selection, and cannot be changed (Selection and moving). An Esc that something else already handled (`defaultPrevented`) keeps the selection
- Moving and selecting with keys are in Selection and moving. An app that goes to the neighbors with the plain arrows, such as a mind map, gives the arrows to the commands that select the neighbors with `SetKeys`, and the keys leave the move commands

### Built-in commands

| Command | Name | Keys |
|---|---|---|
| Undo, redo | `Undo`, `Redo` | Ctrl+Z; Ctrl+Y and Ctrl+Shift+Z |
| Delete, delete and reconnect | `Delete`, `DeleteAndReconnect` | Delete, Backspace; Ctrl+Delete |
| Cut, copy, paste | `Cut`, `Copy`, `Paste` | Ctrl+X, Ctrl+C, Ctrl+V |
| Copy as image | `CopyImage` | — |
| Paste in place, duplicate | `PasteInPlace`, `Duplicate` | Ctrl+Shift+V, Ctrl+D |
| Select all, clear selection | `SelectAll`, `ClearSelection` | Ctrl+A, Ctrl+Shift+A |
| Invert the selection, select the nodes and groups, select the links | `InvertSelection`, `SelectNodes`, `SelectLinks` | — |
| Select upstream, downstream, connected | `SelectUpstream`, `SelectDownstream`, `SelectConnected` | — |
| Connect the two selected elements, change the type | `ConnectSelected`, `ChangeType` | — |
| Edit text | `EditText` | F2, Enter |
| Quick add (Palette) | `QuickAdd` | Ctrl+Enter (with nothing selected) |
| Group, ungroup | `Group`, `Ungroup` | Ctrl+G, Ctrl+Shift+U |
| Create overlay group, add members, remove members | `CreateOverlayGroup`, `AddMembers`, `RemoveMembers` | — |
| Bring to front, send to back | `BringToFront`, `SendToBack` | Ctrl+Shift+F, Ctrl+Shift+B |
| Bring forward, send backward | `BringForward`, `SendBackward` | Ctrl+Alt+Shift+F, Ctrl+Alt+Shift+B |
| Align (Selection and moving) | `AlignLeft`, `AlignCenter`, `AlignRight`, `AlignTop`, `AlignMiddle`, `AlignBottom` | — |
| Distribute | `DistributeHorizontally`, `DistributeVertically` | — |
| Toggle lock | `ToggleLock` | Ctrl+L |
| Reset label positions | `ResetLabels` | — |
| Reset routes (Selection and moving) | `ResetRoutes` | — |
| Zoom in, zoom out, 100% | `ZoomIn`, `ZoomOut`, `ResetZoom` | Ctrl+Plus, Ctrl+Minus, Ctrl+0 |
| Fit all, fit selection | `ZoomToFit`, `ZoomToSelection` | Ctrl+Shift+H; — |
| Next issue, previous issue (Commit and validation) | `NextIssue`, `PreviousIssue` | F8, Shift+F8 |
| Move (Selection and moving) | `MoveLeft`, `MoveRight`, `MoveUp`, `MoveDown` | `ArrowLeft`, `ArrowRight`, `ArrowUp`, `ArrowDown` |
| Move by a large step | `MoveLeftLarge`, `MoveRightLarge`, `MoveUpLarge`, `MoveDownLarge` | Shift+arrows |
| Move by 1 px | `MoveLeftByPixel`, `MoveRightByPixel`, `MoveUpByPixel`, `MoveDownByPixel` | Alt+arrows |
| Select next, select previous (Selection and moving) | `SelectNext`, `SelectPrevious` | Tab, Shift+Tab |
| Select the neighbor | `SelectLeft`, `SelectRight`, `SelectUp`, `SelectDown` | Ctrl+arrows |
| Select the parent, the first child, the previous sibling, the next sibling | `SelectParent`, `SelectFirstChild`, `SelectPreviousSibling`, `SelectNextSibling` | Ctrl+Shift+Up, Down, Left, Right |
| Collapse or expand (Model) | `ToggleCollapse` | Ctrl+/ |
| Expand all, collapse all | `ExpandAll`, `CollapseAll` | — |
| Enter group, exit group (Rendering) | `EnterGroup`, `ExitGroup` | Ctrl+Shift+End, Ctrl+Shift+Home |
| Move a branch (Selection and moving) | `MoveBranchUp`, `MoveBranchDown`, `MoveBranchLeft`, `MoveBranchRight` | Alt+Shift+arrows |

- Toggle lock locks all the selected elements when any of them is unlocked, and otherwise unlocks them all
- Collapse or expand collapses the selected elements that can be collapsed (Model) when any of them is expanded, and otherwise expands them. Expand all expands the selected elements and everything under them, along tree links and into groups (the whole diagram without a selection). Collapse all collapses what can be collapsed under the selected elements (without a selection, under the roots of the trees, and every group of a `Collapsible` type). In a read-only view they are disabled
- Inverting, selecting the nodes and groups, and selecting the links replace the selection with elements of the whole diagram, without those that have no select permission. Selecting upstream, downstream or connected adds to the selection everything that links reach from it, to the end, with the links between: against their direction, along it, or both ways. It passes through elements that cannot be selected, and a collapsed group counts as one element
- Connect is enabled when exactly two nodes or groups are selected and the connection rules allow a link from the one selected first to the other. A side that connects as a whole is preferred, and then the nearest pair of ports. The link takes the type of a link drawn from there. It raises `Connecting` and `Connected`, and the selection stays
- Change the type opens the type picker at the selected node or tree group, with the types the palette shows that the element can become: of the same kind, within the counts and the nesting rules of its parent, its children and its overlay groups, and able to take every link it has. The element keeps its ID, center, texts, look, permissions, parent and links; a link moves to the port with the same ID, or else to the nearest port that takes it. A node takes the size of the new type, and a group keeps its frame, at least the `MinSize` of the new type. The data stays when both types have the same data type; otherwise the element takes the data of a placed one. Its own icon goes away. It is one change and has no event of its own: an app that must stop it uses `SetCanExecute`. It needs the delete permission of the element, because its old type goes away, and `DropEnabled`; locked and undeletable elements cannot change. With a type name as the argument, the command changes the type without the picker, also to a type that is not in the palette
- Zooming by keys and commands keeps the center of the view still. 100% sets the zoom to 1 and keeps the center

### Delete

- Deletes the selected elements. A tree group is deleted with its descendants and an element with the descendants its tree links reach, and the attached links are deleted in the same change. For an overlay group, only the group is deleted, and the members stay (Model)
- Elements that cannot be deleted (lock, permissions, undeletable types) stay. A tree group or an element with tree links going out is not deleted when one of its descendants cannot be deleted. With nothing deletable, the command is disabled
- Delete and reconnect deletes only the selected elements and the descendants of tree groups, without following tree links, and joins the neighbours (in a tree, the children go to the parent), as Node-RED does: for each link that enters the deleted elements from outside, a link goes from its start (with the port) to every end reached by following links through the deleted elements. A new link takes the type, label, texts, data and look of the entering link, while links the selection deletes are not followed. A link the connection rules refuse (port kinds, directions, counts, duplicates, cycles, `CanConnect`), checked after the deletion and the links made before it, is not made. It is one change and raises `Deleting` and `Deleted`, and it is disabled without `ConnectEnabled`

### Copy, cut and paste

- Copy keeps a copy of the selected elements in the clipboard of the view. Views given the same `DiagramClipboard` in `Clipboard` share it: a copy or a cut in one can be pasted in any of them and enables their paste. Without it, each view has its own. The OS clipboard is used as well (OS clipboard)
- The copy holds the selected nodes and groups, the descendants of tree groups, what the tree links of the selected elements reach, the links with both ends in the copy, and the shared items the data of the copied elements refers to. An overlay group keeps only the members in the copy, and is left out when it has none
- Cut is a copy and a delete in one change (`Deleting`, `Deleted`). When the view becomes read-only or gets another diagram before the OS has taken the copy, nothing is deleted
- Paste adds the copied elements with new IDs and selects them
  - The parent is the parent in the copy. Otherwise it is the original parent (when it still exists, is an unlocked tree group, and the nesting rules allow it), otherwise the top level
  - An element on a frame stays on the frame of its copied parent. Copied without its parent, it is pasted as an ordinary element
  - Without a position, each paste moves the position right and down by 2 grid spacings more from the copied position. Each view counts its own pastes, from the start again for a new copy
  - Paste in place (`PasteInPlace`) adds them at the copied position, and does not move the next paste further
  - A shared item with the same ID in the diagram is referred to. Otherwise it is added with the same ID
  - When an element cannot be placed because of a maximum count or the nesting rules, the paste is rejected with the reason
- A copy keeps the schema of its diagram. Pasted into a diagram with another schema instance, it is written as the Save JSON and read with that schema, with the fixes of loading: data is read as the data type of the type with the same name, data that cannot be read stays `JsonElement`, and elements of unregistered types are kept. No issues are returned; the app can look at `Elements` in `Pasting` and cancel. The rules are those of any paste, so a group whose kind differs from the type with the same name, or a link to a port that type does not have, rejects the paste. With the same schema instance, the elements are pasted as they were copied, with new names for renamed types and icons (Types and rules)
- `Pasting` and `Pasted` hold the mapping from the old to the new IDs. The app fixes references to other elements inside data by writing with `Merge` in `Pasted` (Undo)
- Duplicate (`Duplicate`) copies the selected elements by the rules of copy and pastes them 2 grid spacings right and down, without changing the copy. `Pasting` and `Pasted` tell a duplicate by `IsDuplicate`. A drag with Ctrl also duplicates (Moving)
- A paste with a position (the argument of `Paste`, or Ctrl+V while the pointer is over the view) puts the center of the copied elements at that position, on the grid. Their parent is the innermost tree group at that position that accepts all of them (as for moving), otherwise the top level. The next paste does not move further for it
- `PlaceAsync` adds elements the app gives, such as a template, as a paste with a position does: new IDs, the center at the given position on the grid (the middle of the view without one), and the same parent, rules, `Pasting` and `Pasted` (not `IsDuplicate`), selection and one undo step. A parent outside the given elements is ignored, and the elements are checked as `Add` checks them

### OS clipboard

- Copy and cut also write to the OS clipboard: HTML with the elements as the Save JSON in an attribute and their labels as its text, and plain text with one label on each line. Another view, tab or window with a MusselDiagram pastes the elements, and other applications paste the labels
- Paste takes what the OS clipboard holds
  - A copy of this view, or of a view that shares its `DiagramClipboard`, is pasted from the clipboard of the view, with the data as it was copied
  - A copy of another tab is read with the schema of the diagram and the fixes of loading, including the renamed types and icons, as for a paste into another schema. It then becomes the content of the clipboard of the view, so the next pastes move further and `PasteInPlace` works
  - Files, images, text and URLs go to the app as a drop does (`ExternalDataReceived` with `IsPaste`), at the pointer when it is over the view, otherwise at the center of the view. `DropEnabled` does not matter for them. When the app does not handle the event, nothing is pasted
- Ctrl+V takes the data of the paste event of the browser, which needs no permission. Paste from a button or a menu reads the OS clipboard, and the browser may ask the user
- The clipboard of the view is used when the read is refused, when its copy could not be written to the OS clipboard (on a page that is neither `https` nor `localhost`, for example), and when Ctrl+V is pressed before a copy is written
- With the OS clipboard, `Paste` is enabled in any view that can be edited, because what the OS clipboard holds is not known before it is read
- `PasteInPlace` uses only the clipboard of the view, because the browser gives only the text for its keys
- When the app replaces what `Paste` does or takes Ctrl+V for another command, the paste event is not used. In the same way a replaced `Copy` or `Cut` writes nothing to the OS clipboard
- `CopyImage` writes a PNG of the selected elements, or of the whole diagram without a selection, on the background color of the theme. It works in a read-only view and has no keys by default. When the image cannot be written, the reason `Clipboard` is given (`CommitRejected`)
- With `OsClipboardEnabled` `false`, only the clipboard of the view is used, `Paste` is enabled only when it has content, and `CopyImage` is disabled

### Group and ungroup

- Group makes the selected nodes and tree groups the children of a new tree group. The type is the argument, otherwise the default group type of the schema. Without either, the command is disabled
- It works only when all the selected elements have the same parent. Links and overlay groups are left out
- The group gets the bounds of the children plus the padding of its type, and becomes a child of the previous parent of the children. Selected nodes on a frame come off it where they are and count in the bounds. When the nesting rules do not allow it, it is rejected with the reason
- Ungroup deletes the selected tree groups and moves their children to the parent of the group (the positions do not change, and nodes on the frame of the group come off it). The links attached to the group are deleted. For an overlay group, only the group is deleted
- The new group, or the children after ungrouping, are selected

### Members of overlay groups

| Command | Selection | Behaviour |
|---|---|---|
| Create overlay group | Nodes and tree groups | Creates an overlay group of the type in the argument (disabled without one), with the selected elements as members |
| Add members | One overlay group and other elements | Adds the other elements to the members of that group |
| Remove members | One overlay group and some of its members | Removes the selected members. When no members are left, the group is deleted too |

- When an element does not match the allowed member types (Types and rules), the command is rejected with the reason

### Editing text in place

- Starting: a double-click on an editable slot edits that slot. F2, Enter and typing (below) edit the first editable slot of the only selected element. Right after a change, such as adding the element, `EditText` waits until the change is drawn
- When editing starts (a double-click, F2, Enter, `EditText` from C#, typing and the first key of an IME composition), the element together with the text being edited (the shown label, otherwise the input) is brought into view as when a key selects an element (a 40 px margin, centered along an axis where it does not fit), so that a label outside the element and a moved label of a link stay in sight too. Along an axis where the two together do not fit with the margin, only the text being edited is brought in, so that what is typed stays in sight. An element and a text already inside the margin do not move the view. When the view moves, `ViewportChanged` is raised. Selecting without editing moves the view only by the keys that select (Selecting with keys)
- Links are edited in place only when their type declares slots. For a slot without a label yet, the input lies at the place of the slot on the route. A link type without slots keeps its double-click for `ElementDoubleClicked`
- A slot is editable unless it is declared not editable (`Editable` is true by default, also for the label of a type without slots), and while the text editing permission (view, element, type) does not stop it
- An HTML input lies over the SVG at the position and width of the slot, with a text size that follows the zoom. It grows with the lines. An empty slot shows the default text faintly, without filling it in
- In a node drawn by a template, the elements with `data-slot` set to a slot name are its slots, and the input lies over the element. Without them, the text of the template is not edited in place
- Typing: while `EditText` is enabled, typing a character or starting an IME composition in the resident input starts editing the slot of F2, and the typed text replaces the text of the slot (as typing after F2 does). The resident input becomes the editor, so the composition and the candidate window of the IME show at the slot
- Typing does not start editing with nothing selected, several elements selected, no editable slot, text editing not allowed (a read-only view and so on), or while an answer is awaited. Then the resident input is read-only and the IME does not start. Nor do characters typed with Ctrl or ⌘, or with Alt on Windows (characters from AltGr and from Option on Mac do start it), the keys of enabled commands and Space start it. Input that is not a character, such as a line break or a paste, is dropped
- Characters typed while an answer is awaited (the answer to a `Wait` commit, or the answer to a check that the app added to `EditText` with `SetCanExecute`) are kept and typed after the answer. In an editor kept open by a rejection, they go to the caret; when another element is selected by the answer, they are dropped. Still, an IME composition whose first key commits a key move, and so starts the wait, goes on in the resident input: when it ends before the answer, its text is kept in the same way, and when the answer comes first, editing starts with the composition going on. Until the answer, the text being composed does not show (the candidate window of the IME does)
- When the app replaces what `EditText` does with `SetExecute`, typing still starts editing in the view (only whether it is enabled counts). There is no event for the start

| Key | Behaviour |
|---|---|
| Enter, Ctrl+Enter | Commits |
| Shift+Enter, Alt+Enter | Adds a line (not in a slot with a maximum of 1 line) |
| Esc | Gives up |

- During IME composition, Enter and Esc belong to the composition, and neither commit nor give up. An Enter within 30 ms after the composition ends is dropped as part of it (Safari sends the Enter that ends a composition after the composition ends)
- Pressing inside the view, or losing the focus (pressing outside the view, Tab and so on), commits. Tab and Shift+Tab that are keys of a command can commit and run the command instead (Keys)
- When the editor closes while its input has the focus (Enter, Esc, an accepted `Wait` commit, a Tab that runs a command), the view takes the focus. When the focus has moved elsewhere (another input, Tab), it stays there
- The commit is `TextCommitting` and `TextCommitted` (Commit and validation). Unchanged text writes nothing. An emptied slot shows the default text
- Panning and zooming work while editing, and the input follows the element. When the element is deleted, editing stops

## 💾 Saving and export

The core saves and loads diagrams as JSON. The view exports SVG, PNG and JPEG. SVG and PNG can carry the diagram, and loading opens them again.

### Saving and loading JSON

- `Save` writes the current snapshot as JSON, and `Load` reads JSON and replaces the contents of the diagram (with the origin `Load`; the undo history is cleared). Both take streams; `ToJson` and `LoadJson` use strings, and `ToJson` can also write a snapshot the app kept
- The schema is not in the JSON (the code of the app holds it)
- Reading and writing are source generated, and work with trimming and Native AOT

| Field | Content |
|---|---|
| `format` | `"mussel-diagram"` |
| `version` | The version of the save format (now 1) |
| `nodes`, `groups`, `links`, `sharedItems` | Arrays of elements, in stacking order (Model) |

- The fields of an element have short lower-case names (`id`, `type`, `x`, `y`, `width`, `height`, `parent`, `attachment`, `label`, `texts`, `icon`, `look`, `data` and so on). Fields without a value, and default values, are not written. The details are in [API.md](API.md)
- Data is written with the `JsonTypeInfo<T>` of the data type registered for the type. `JsonElement` data is written as it is
- Unknown fields are skipped when reading

### Palette items as JSON

- `DiagramJson` writes and reads a list of palette items (`WritePaletteItems`, `ReadPaletteItems`, `PaletteItemsToJson`). The `format` is `"mussel-diagram-palette"` with its own `version` (now 1), and `items` holds `id`, `name`, `category`, `description` and `elements`, which has the arrays of a diagram
- The elements of each item are read and fixed as a diagram is (What loading fixes), and the fixes come back as issues. A later item with the ID of an earlier one is dropped with the issue of duplicate IDs. Elements of unregistered types are kept
- When the text is not JSON, or the `format` or the version does not fit, reading throws

### What loading fixes

When the text is not JSON, the `format` differs, or the version is missing, less than 1 or newer than the current one, loading throws and the diagram does not change. Otherwise, the parts that break the rules of the model (Model) are fixed as follows, and the fixes come back as issues (Commit and validation).

| Problem | Fix |
|---|---|
| Duplicate IDs | The first one stays, and the later ones are dropped |
| An end referring to an element that does not exist | The link is dropped |
| A parent that does not exist or is not a tree group, and parent cycles | The element goes to the top level, off any frame |
| Members referring to elements that do not exist, or that are not nodes or tree groups | Those members are removed. An overlay group with no members left is dropped. A member listed twice keeps its first place, without an issue |
| A group whose kind does not match its type | Treated like an unregistered type |
| An unknown group kind | Read as a tree group (a warning) |
| A type or an icon that was renamed | Gets its new name, without an issue (Types and rules) |
| A box outside ±1e12, or a size of 0 or less | A size of 0 or less or larger than 2e12 becomes the default size of the type, and the box moves inside the limits |
| Data the data type cannot read | Kept as `JsonElement` (a warning) |
| Values of a look that cannot be used (color syntax, widths, names of markers and so on) | Those values are removed (a warning) |
| Unknown names of permissions | Those names are left out (a warning) |
| A place on a frame with an unknown side or a ratio outside 0 to 1 | The place is removed (a warning) |
| A `null` in a list of elements | Skipped, without an issue |

- Links to ports that no longer exist stay. They are drawn towards the outline of the element, and the whole-diagram check reports them as errors (Types and rules)
- Elements of unregistered types are kept as they are (Types and rules)

### Versions of the save format

- `version` is the version of the save format. Older versions are migrated step by step to the current one when read. Saving always writes the current version
- The app versions and migrates the contents of data in its data types

### Saving routes

- Computed routes are saved, only when they are results of the router. Provisional routes, and the fact that a route could not be made, are not written
- Loading computes again only the links without a route, the links with a point beyond ±2e12, the links whose route end points no longer match the end positions computed from the elements, and parallel links that lie on each other
- Hand-made routes are saved with `manual`, and loading keeps them (Link routes). One with fewer than 2 points, with a point beyond ±2e12 or on a curved link is computed instead
- An automatic link with a route from before a collapse to get back (When routes are computed again) has it in `openRoute`, an empty list when it is the same as `route`, the IDs of the links that lay on it then in `openBeside`, and the IDs of the nodes near it that were already hidden then in `openUnseen`. A route that no longer fits the nodes around it or its set of parallel links is not written, only `openBeside`
- Loading works out the nodes around that route and its parallel links again. An `openRoute` with fewer than 2 points, with a point beyond ±2e12 or that cannot be read is dropped, as are IDs of links and nodes that do not exist, and all three fields of a hand-made route or in a diagram with nothing collapsed. None of these is an issue
- With an asynchronous router, where routes can be computed afterwards, the diagram loads with simple routes, and the results replace them when they arrive. The replacements are not recorded for undo

### Modified flag

- `IsModified` tells whether the contents of the diagram have changed since `MarkSaved` was last called. `Load` and `MarkSaved` clear it, and neither provisional routes, nor the routes that the router gives for them afterwards, nor measured sizes (What is recorded in Undo), nor new names of types and icons (Types and rules) set it
- Undoing back to the contents at the time of saving clears it. `Skip` changes set it too
- It can be read again on each `Diagram.Changed` (to enable a save button, for example)

### Sanitizing

- Loaded JSON and the SVG of icons are treated as untrusted
- Labels, slot texts and tooltips are always drawn as text, never parsed as HTML
- The SVG of an icon keeps only allowed elements and attributes. Scripts, event attributes, `foreignObject`, references to external URLs and elements nested deeper than 256 levels are removed (the prefixes of the IDs inside are in Palette). So are values with CSS escapes, and values with functions that take URLs without `url()`, such as `image-set()`. The `<use>` elements and the references inside an icon (`url(#…)` in attributes and styles: masks, clip paths, filters, paints and markers) are counted as drawing what they point at, each reference once. When they add more than 10,000 elements to the icon without them, each `<use>` and reference that points at an element with a `<use>` or a reference (itself or inside) is removed too, and when the rest still add more than 10,000, every `<use>` and reference is removed (a reference goes with its attribute or style declaration). The count follows what is written: a reference goes to the first written element with the ID, and an element with both `href` and `xlink:href` keeps only `href`
- The `Icon` URL of an element is used only when it is an http, https or relative URL, or a data URL of an image. Other URLs are not drawn
- What was removed from icons, and the URLs they do not use, come back as issues (warnings) of the import. Element URLs that were not used come back from the whole-diagram check

### SVG export

- `ExportSvgAsync` of the view returns the whole diagram, the chosen elements or an area as one SVG. Export without a view is added later, when needed
- It has the groups, links and nodes, and the wrapped labels. Culled elements are drawn before writing. The selection frame, handles, guides, preview lines and the grid are left out. The button of a collapsed element stays, with its number
- Only what the view shows is written, without the elements in `HiddenIds` and what is outside the group it has entered. Element buttons are not included
- State overlays (states, render overrides, badges), issue badges, the dimming by `HighlightedIds` and the red of links between ports of different kinds are included when chosen (not by default)
- The area is the bounds of all the elements plus a margin (default 10). A margin that is not finite counts as 10
- When elements are chosen, only those are written, with the descendants of tree groups, the members of overlay groups, the links between them and the links given. An overlay group is written when all its members are, chosen or not, because its frame goes around all of them. The area is the bounds of what is written plus the margin, and the background is cut to it. IDs not in the diagram are ignored, and when nothing is left nothing is exported
- When an area is chosen, it is written as it is, without the margin, and what sticks out is cut with a clip path, so other tools cut it too. Elements more than 32 away from it are left out. An area that is not finite or has no width or height is ignored. The visible bounds of the view and its zoom as the scale export what the view shows at its size on the screen
- The background is transparent by default, and can be filled with the background color. Colors follow the current light or dark mode
- The colors, strokes and text formats that CSS variables and classes decide are written to the attributes of the elements as computed values, so the SVG looks the same without CSS and in apps such as Word. Colors are written in hex with their alpha as the opacity, text is placed on the alphabetic baseline, and the paths of `DiagramShape.Path` are written in pixels
- Export waits for the icons in use that are still being read, and up to 5 seconds for the routes still being computed (links still waiting after that keep their simple routes). Each `<use>` of an icon is replaced with a copy of its content, with the IDs inside made unique per copy. An icon from an image URL is embedded as a data URL when it can be fetched, and otherwise left out and reported as an issue (because of CORS or an HTML page in its place, for example). End markers are written in the color of the link's look or type, not as `context-stroke`, so a state color that an overlay gives the line does not reach them
- Fonts are written by name only by default. When chosen, the fonts used among those the page loaded with `@font-face` are embedded as data URLs. The language of the page (the nearest `lang` around the view) is written as `xml:lang` of the root, because the browser picks generic fonts such as `sans-serif` by the language
- Tooltips, classes, styles and the hit areas of links are left out. `data-id` and `data-type` are kept
- There is no PDF export; use SVG

### PNG and JPEG export

- `ExportImageAsync` of the view takes the format (PNG or JPEG), the scale (default 1) and the background, draws the exported SVG on a canvas of the browser, and returns the image. A scale that is not a finite number above 0 counts as 1, and a quality that is not from 0 to 1 counts as 0.92
- The SVG it draws always embeds the fonts used among those the page loaded with `@font-face`
- JPEG cannot be transparent, so the background is filled with the background color. The quality can be chosen
- When the image would be larger than the canvas limits of the browser, nothing is exported and the reason (`TooLarge`) is returned

### Images with the diagram

- When chosen (not by default), SVG and PNG export put the JSON of the diagram into the file, the same as `Save` writes, so that `Load` opens the file again. JPEG does not get it
- What is put is what is written. With chosen elements, it is those elements and the shared items they refer to; links whose ends are not both written are left out, and an element whose parent is not written comes out of it (without the parent and the attachment). Otherwise it is everything the view shows, also when an area is chosen
- PNG gets it as a compressed `iTXt` chunk with the keyword `mussel-diagram` right after `IHDR`, and SVG as `<metadata id="mussel-diagram">`, the first child of the root
- `Load` and `DiagramJson.Read` tell PNG, SVG and JSON apart by the first bytes. An image without the diagram, and a diagram larger than 64 MiB after decompression, throw as text that is not a diagram does. The limit is against small files that grow when they are decompressed. JSON and SVG are read at the size they arrive in, so the app that receives the stream decides how large it may be

### Sending large data

- The results of export go from JS to C# as streams (`IJSStreamReference`), and to the app as streams
- From C# to JS, the schema is sent only when it changes, an icon the first time something shows it, and elements only as changes

## 🏷️ State overlays

The app can draw states over elements without changing the model (run states, change marks, the results of the whole-diagram check and so on). Overlays are passed to each view, and are in none of saving, undo and `Diagram.Changed`.

### Passing overlays

- `Overlays` of the view takes a dictionary from element IDs to overlays (`DiagramOverlay`). To change them, pass a new dictionary
- The view compares it with the previous dictionary, and draws again only the overlays of the elements that changed. Only the elements whose overlays changed render again, and the contents of templates do not
- Nodes, groups and links can have overlays. IDs of elements that do not exist are ignored

| Overlay | Content |
|---|---|
| States | A list of state names. The element gets the class `mussel-diagram-state-<name>`, and CSS of the app draws it |
| Render override | Fill, stroke color, stroke width, dash and opacity. It takes priority over the `Look` of the element and the look of the type. The fill and the stroke color are CSS colors as in a look, and other values are not used |
| Badges | Small marks on the corners of the element (Badges below) |

- State names are ASCII letters, digits and hyphens
- The classes are separate from the built-in states (selected, hover, awaiting commit, error, warning and so on; Rendering), and both can apply at once
- They work the same on elements drawn by templates
- The app builds run state displays and highlighting the links a run took with these. `HighlightedIds` dims other elements (Rendering)

### Badges

- A badge has a kind, text, an icon, a tone and a tooltip
- Kinds are registered in `BadgeKinds` of the view, with a name, a corner (top left, top right, bottom left, bottom right), an order and whether they can be clicked. Unregistered kinds go last in the top right
- Badges are packed from their corner along the top or bottom side, in order, 4 px apart. The first one is centered on the corner. They are 16 high and scale with the diagram
- On links, badges line up side by side in order at the middle of the length of the route (on a curve, measured on the curve), and the corner of the kind is not used. When a label lies on the line there, they follow it on its right
- The tones are default, info, success, warning and error. Their colors are CSS variables (Rendering)
- A badge without text is a circle. The tooltip uses `<title>`
- A click on a badge of a clickable kind does not change the selection, and `BadgeClicked` reports it. Pulling it past the threshold moves the element instead. Clicks on other badges go through to the element

### Issue badges

- The issues in `Issues` of the view (Commit and validation) show as badges of a built-in kind, first in the top right
- There is one per element, with the tone of the most severe issue, and the count when there are 2 or more. The tooltip has all the texts

### Export and screen readers

- Whether export includes them is in Saving and export (not by default)
- Badges are not read by screen readers (screen reader support is not planned for now)

## ☁️ AWS architecture diagrams

AWS architecture diagrams are drawn with the general features of the library. The types for AWS (the looks of groups, the types of icon nodes and arrows, how to read the official package) are not in the library. The Example shows them in code and documentation, and apps copy them. No icons are bundled.

### Elements of the diagram and how to draw them

| Element of the diagram | How |
|---|---|
| Service and resource icons | Node types. The icons are 80 px for services and 48 px for resources, and permissions turn resizing off. The name is under the icon (outside, below), up to 2 lines |
| Groups such as AWS Cloud, Region, VPC and subnets | Tree group types. Manually sized, with the header and line look from presets (Group headers and Types in the Example below). VPC and subnets can be collapsed |
| Availability Zone | A tree group when it is placed inside a VPC, an overlay group when it crosses a VPC |
| Auto Scaling group | An overlay group (across Availability Zones and subnets) |
| Arrows | Link types: open arrows (at one end, both ends, none), orthogonal routes, ends attached to whole elements (Link routes) |
| Extra text such as CIDR blocks | A label slot of the group type |
| Light and dark backgrounds | The theme (`.mussel-dark`). CSS variables switch the line and name of AWS Cloud and the colors of the arrows and the numbered callouts, and icons with a form for dark backgrounds switch to it (Rendering) |
| Names of up to 2 lines, with AWS and Amazon on the line of the next word | `MaxLines` and `KeepWithNext` of the name slot |
| An icon on the frame of a group (an Internet gateway on the top edge of a VPC, for example), with the frame hidden behind it | A node type with `Attachable` (Model). The fill of its `Look` is `var(--mussel-diagram-background)` |
| Numbered callouts | Node types: a circle with a bold number, without resizing or links. `CreateContent` gives the next number, and a command of the app numbers them again |

### Group headers

A group type declares the form of its header.

| Form | Icon | Name |
|---|---|---|
| Top left | On the top left corner of the frame | Right of the icon |
| Top center | On the middle of the top edge | Centered under the icon |
| Name only | None | Top center or top left |

- The type declares the size of the icon, the position of the name (left and top margins) and its format
- The name in the header is the main label, drawn in the slot with the Header placement (Rendering)
- A group is hit by its frame and header (Rendering)

### Reading the official package

- The app reads the Icon package, which the user downloaded from the official page, with the icon import (Palette). The Example has a function that makes the ID, the name and the category from the relative path of a file
- The user extracts the SVG files of the package into `AwsIcons/` at the root of the repository, which Git ignores. The build of the Example copies the files it reads (the table below) to `AwsIcons/` in the output folder
- The AWS page lists the copied files when it opens, and reads each icon the first time it is shown. Interactive Server reads the files, and WebAssembly gets the list and then each file over HTTP. A zip chosen with the file button is read in full at once, and for a zip it cannot read or one over 256 MB, the panel shows why. A zip without usable icons leaves the types as they are and shows why, and the panel shows how many problems the import had
- When the page reads icons for the first time, the panel shows how many elements use icons the package lacks, if any. When a zip replaces the icons, it shows how many icons were added and removed and, when some were removed, how many elements use them. These are a notice, or a warning when elements use missing or removed icons or the import had problems
- The ID is the file name without the release date and the size, with the prefix `aws`. It stays the same when a new release (three a year) replaces the package

| File | ID | Size read |
|---|---|---|
| Service `Arch_<name>_<size>.svg` | `aws:Arch_<name>` (for example `aws:Arch_Amazon-EC2`) | Size `64` (80 px) |
| Resource `Res_<service>_<resource>_48.svg` | `aws:Res_<service>_<resource>` (for example `aws:Res_Amazon-EC2_Instance`) | 48 px |
| Group `<name>_32.svg` | `aws:<name>` | 40 px |

- The category comes from the name of the category folder of services and resources (not from the folders of the light and dark forms)
- Only SVG is read, and category icons are not read. Icons for dark backgrounds (`_Dark`, and the files in `Res_48_Dark`) are read as the form for dark backgrounds of the icon with the same ID (Palette)
- The types of icons removed in a release become unregistered types (Types and rules). A renamed icon is counted as removed and added

### Types in the Example

- Groups: the 20 groups and the 7 colors of custom groups in the official guide (Release 24-2026.07.31), as presets. Lines are 1.25 pt (about 1.67 px) without fill, and names are 12 pt (16 px) Arial, black (white on dark backgrounds). Availability Zone has two types, a tree group and an overlay group
- Icon nodes: a type for each icon, made from base types for services and resources (Palette). Resources can be put on the frame of a group, with the background color behind them
- Arrows: three link types, with open arrows at one end, at both ends and at none. Lines are 1.25 pt and black (#8FA7C4 on dark backgrounds)
- Numbered callouts: large (0.36 in, 14 pt bold) and small (0.30 in, 11 pt bold), a black circle with a white number (white with black on dark backgrounds). A new callout gets the largest number plus one, and a button in the panel numbers them 1, 2, … in the order of their numbers, as one change
- Examples of nesting rules (a subnet only inside a VPC or an Availability Zone, and so on)
- A general resource with the name of its type in it, for a resource without an icon (below)

### A diagram from a list of resources

The AWS page makes a diagram from a list of resources in JSON, typed in its panel (a sample is there at first) or read from a file, and replaces the diagram with it as one change.

| Field | Content |
|---|---|
| `id`, `type` | Required. The type is the name in CloudFormation and AWS Config (`AWS::EC2::Instance`) |
| `name`, `region` | The label, and the Region the resource is in |
| `parent` | The ID of the VPC or the subnet it belongs to |
| `zone` | The Availability Zone (subnets only) |
| `links` | The IDs of the resources it connects to |

- VPCs and subnets become groups. A subnet with "public" in its name is a public subnet, otherwise a private one. The groups of Availability Zones, Regions and AWS Cloud are made from the fields of the resources
- The icon is looked for among the icons read, by the words of the type: that of the resource first, then that of the service
- The result is arranged with the layered layout to the right
- An entry without an `id` or a `type`, an `id` used before, a `parent` that is not a VPC or a subnet in the list, and a link to an `id` that is not in the list are mistakes. The diagram is made without that entry, parent or link, and the panel shows how many there were

### Documentation and images

- The documentation explains how to download the official package and read it in the Example
- No official icons are in the repository, the Example or the images of the documentation. Only the published demo includes them: the Demo workflow downloads the official package each time and places the files the Example reads

## 🌐 Languages

The code of the core, the components and JS knows no language. Texts are in language data (`DiagramTexts`), registered in `MusselDiagramOptions.Cultures` of the core. English and Japanese are built in and need no registration.

- Texts follow `CurrentUICulture`, looked up from the culture to its parents (`ja-JP`, `ja`, the empty name). Items not set and empty items do not count, and items found nowhere are English. Each text is looked up on its own, so a culture can hold only the texts it changes
- The built-in languages are English under the empty name and Japanese under `ja`. Japanese uses only the public API and is a model for other languages. The app adds languages in the same form, and can replace the built-in texts
- A diagram follows its own `Diagram.Options`, set when it is made, then the options registered with `AddMusselDiagram` once a view shows it, then the built-in languages. The APIs that take no diagram (reading JSON, importing icons, `DiagramSnapshot.Validate`) use the built-in languages
- Issues have a kind and arguments. Their texts are format strings filled with the arguments (display names of types, counts and so on), and a text that does not fit its arguments falls back to the English text. Rejection reasons have a kind, and their texts are used as they are. Reasons returned by app rules use the text of the app
- English texts put names (IDs, names of types and so on) in single quotation marks (`' '`), never in double ones. Exception messages do the same. Japanese texts use 「」
- The view sends the texts of the current language to JS as data (for rejection reasons while dragging)
- The display names of types and categories, and the default texts of label slots, are passed by the app in the schema. The app makes the values for each language

| Language data | Content |
|---|---|
| Rejection reasons | Connection rules (Types and rules), where an element can be placed (Palette), commits (Commit and validation), images too large to export (Saving and export) |
| Issues | The whole-diagram check (Commit and validation), what loading fixed and what sanitizing removed (Saving and export) |
| Commands | The display names of the built-in commands (Commands and keys) |
| Palette and type picker | The placeholder of the search box, the text when nothing matches, the header of the recently used types |

## ♿ Accessibility

There is no screen reader support.

- Available: the command keys (Commands and keys), moving and selecting elements with keys (Selection and moving), starting to edit by typing (Commands and keys), the type picker to search and place by keys (Palette), the tooltips of elements, ports and badges (`<title>`), and labels as SVG text
- A visible focus: from when the view gets the focus from the keyboard, or a key is pressed while it has the focus, a 2 px ring in the selection color (`--mussel-diagram-selection-color`) is drawn inside its edge (`data-focus-ring` on the root). Pressing the view does not show it, and pressing does not hide it once shown (as `:focus-visible` of a focused `div`). When the view takes the focus back (closing the text editor or the type picker, placing from the palette and so on), the ring is shown after a key and not after a press. The search boxes of the palette and the type picker show their border in the selection color while they have the focus
- High contrast: with forced colors (`forced-colors: active`), the view, the palette and the minimap use system colors: Canvas for the background and fills, CanvasText for strokes, text, link ends and badges, GrayText for the grid, and Highlight for the selection, handles, connection candidates, guides and drop targets. The colors of types, elements and render overrides are replaced too, and fills and strokes that are `none` or `transparent` stay undrawn (unless a render override gives a color). Icons and the inside of templates keep their colors. Instead of colors, errors have a solid stroke of width 3, warnings a dashed stroke of width 3, and places that are not allowed a dashed stroke. The chosen item of the type picker and the hovered item of the palette are drawn in Highlight with HighlightText. Exports use the colors on screen
- Reduced motion: zooming by commands, fitting and centering move at once whatever `ViewportAnimationDuration` is (Panning and zooming), and the icon of an item that was not placed goes away without moving back (Palette). Auto-panning at the edges while dragging stays, as part of the drag
- Not planned for now: ARIA and screen readers
- Later, when needed: connecting and creating elements with keys, and other keyboard and reading features
