# API reference

## `ReactorFlowProps`

| Member | Type | Notes |
| --- | --- | --- |
| `Nodes` | `IReadOnlyList<ReactorFlowNode>` | Required. Data-only nodes. |
| `Edges` | `IReadOnlyList<ReactorFlowEdge>` | Required. Data-only edges. |
| `NodeTypes` | `IReadOnlyDictionary<string, Func<ReactorFlowNodeContext, Element>>?` | `type -> renderer` registry. |
| `Viewport` | `ReactorFlowViewport?` | Controlled viewport; `null` = uncontrolled. |
| `OnViewportChange` | `Action<ReactorFlowViewport>?` | |
| `OnNodesChange` | `Action<IReadOnlyList<ReactorFlowNodeChange>>?` | Pair with `ApplyNodeChanges`. |
| `OnEdgesChange` | `Action<IReadOnlyList<ReactorFlowEdgeChange>>?` | Pair with `ApplyEdgeChanges`. |
| `OnNodeClick` / `OnEdgeClick` | `Action<string>?` | Element id. |
| `OnNodeDoubleClick` / `OnNodeContextMenu` | `Action<string>?` | Node id. |
| `OnNodeDragStart` / `OnNodeDragStop` | `Action<string>?` | Node id, at drag start/end. |
| `OnEdgeDoubleClick` | `Action<string>?` | Edge id. |
| `OnPaneClick` / `OnPaneContextMenu` | `Action?` | Empty-pane click / right-click. |
| `OnSelectionChange` | `Action<IReadOnlyList<string>>?` | Current selected-node ids. |
| `OnConnectStart` / `OnConnectEnd` | `Action<string, string?>?` / `Action?` | Around a drag-connect gesture. |
| `OnConnect` | `Action<ReactorFlowConnection>?` | Fires on a completed drag-connect. |
| `IsValidConnection` | `Func<ReactorFlowConnection, bool>?` | Return `false` to veto a connection. |
| `EdgeTypes` | `IReadOnlyDictionary<string, Func<ReactorFlowEdgeContext, Element>>?` | `type -> renderer` registry for custom edges. |
| `PortTypes` | `IReadOnlyDictionary<string, Func<ReactorFlowPortContext, Element>>?` | `type -> renderer` registry for custom port content; keyed by `ReactorFlowPort.Type`. |
| `OnReconnect` | `Action<string, ReactorFlowConnection>?` | Edge id + new connection when an endpoint is dragged. |
| `Background` | `Element?` | Bottom, world-tracking layer. |
| `Overlays` | `IReadOnlyList<Element>?` | Screen-space, corner-anchored layer. |
| `Options` | `ReactorFlowOptions?` | Behavioral options. |

## `ReactorFlowNode`

`Id, X, Y, Width, Height, Type = "default", Data = null, Ports = null, Hidden = false,
Draggable = true, Selectable = true, ParentId = null`

`ParentId` nests the node in a sub-flow — `X`/`Y` become relative to the parent.

## `ReactorFlowEdge`

`Id, Source, Target, SourcePort = null, TargetPort = null, Kind = Default, Label = null,
Animated = false, Hidden = false, Selectable = true, Color = null, StrokeWidth = 2,
CornerRadius = 0, Data = null, MarkerStart = None, MarkerEnd = Arrow, Type = "default"`

`MarkerStart` / `MarkerEnd` are `ReactorFlowEdgeMarker` (`None` / `Arrow` / `ArrowClosed` / `Dot`).
`Type` keys into `ReactorFlowProps.EdgeTypes` for a custom renderer.

## `ReactorFlowEdgeContext`

Passed to a custom edge renderer (`EdgeTypes` value):
`Edge, SourceX, SourceY, SourceSide, TargetX, TargetY, TargetSide, Selected, Theme`, plus
`Id => Edge.Id` and `Center` (midpoint of the two endpoints).

## `ReactorFlowPort`

`Id, Position, Alignment = 0.5, Hidden = false, Connectable = true, Data = null, Links = null,
Type = "default"`

`Type` keys into `ReactorFlowProps.PortTypes` for a custom renderer; when it resolves, that content is
drawn centered on the handle's anchor point instead of the default dot. `Alignment` (0..1) slides the
handle along its side.

## `ReactorFlowPortContext`

Passed to a custom port renderer (`PortTypes` value):
`Node, Port, Side, LocalX, LocalY, Connectable`, plus `Id => Port.Id` and `Data => Port.Data`. The
returned element is drawn centered on the node-local anchor (`LocalX`, `LocalY`) for any side or
alignment, so the custom chip and the edge endpoint always coincide; a pointer press still starts a
drag-to-connect when `Connectable` is true.

## `ReactorFlowOptions`

| Option | Default | Purpose |
| --- | --- | --- |
| `MinZoom` / `MaxZoom` | `0.3` / `2.0` | Zoom clamp. |
| `PanOnDrag` | `true` | Drag empty pane to pan. |
| `ZoomOnScroll` | `true` | Wheel zoom toward cursor. |
| `ShowPortHandles` | `true` | Draw port dots. |
| `ShowEdgeLabels` | `true` | Draw edge labels. |
| `PortHandleSize` | `10` | Port dot size. |
| `NodeCornerRadius` | `12` | Default node corner radius. |
| `ZoomStep` | `1.15` | Zoom multiplier per step. |
| `ConnectThreshold` | `24` | Snap distance for drag-connect. |
| `NodesDraggable` | `true` | Global node drag toggle. |
| `NodesSelectable` | `true` | Global node selection toggle. |
| `EdgesSelectable` | `true` | Global edge selection toggle. |
| `ElementsDeletable` | `true` | Enable keyboard delete. |
| `FitViewOnInit` | `false` | Frame all nodes on first layout. |
| `SnapToGrid` | `false` | Snap dragged nodes to a grid. |
| `SnapGridSize` | `15` | Grid step for snapping. |
| `ShowAlignmentGuides` | `false` | Draw + snap to alignment guides while dragging. |
| `AlignmentThreshold` | `6` | Guide snap distance (px). |
| `OnlyRenderVisibleElements` | `false` | Cull off-screen nodes/edges. |
| `VirtualizationMargin` | `200` | Extra render margin (px) for culling. |
| `SelectionOnDrag` | `false` | Plain pane drag draws a marquee. |
| `EdgesReconnectable` | `true` | Show endpoint drag handles on a selected edge (with `OnReconnect`). |
| `ColorMode` | `System` | Force the palette (`System` / `Light` / `Dark`), overriding the auto theme. |

## Static helpers on `ReactorFlow`

| Helper | Purpose |
| --- | --- |
| `ApplyNodeChanges(changes, nodes)` | Apply a node-change batch (pure). |
| `ApplyEdgeChanges(changes, edges)` | Apply an edge-change batch (pure). |
| `GetConnectedEdges(nodeId, edges)` | Edges attached to a node. |
| `GetAbsolutePosition(nodeId, nodes)` | Flatten a sub-flow node's world position. |
| `GetVisibleNodes(nodes, viewport, paneSize, margin)` | Cull to the viewport. |
| `Snap(value, grid)` | Snap a coordinate to a grid multiple. |
| `FitView(nodes, paneSize, padding, minZoom, maxZoom)` | Compute a framing viewport. |
| `ScreenToFlowPosition(point, viewport)` | Pane-relative point to world coordinates. |
| `FlowToScreenPosition(point, viewport)` | World point to pane-relative coordinates. |
| `ReconnectEdge(edgeId, connection, edges)` | Replace an edge's endpoints (pure). |
| `DeriveEdges(nodes)` | Build the edge list from each port's `Links` (pure). |
| `GetIntersectingNodes(node, nodes, partially?)` | Nodes overlapping a node (world space; `partially: false` = full containment). |
| `IsNodeIntersecting(node, area, nodes, partially?)` | Whether a node overlaps a world-space rect. |
| `GetEdgePath(kind, source, sourceSide, target, targetSide, corner?)` | Compute an edge path for a routing kind; returns a `ReactorFlowEdgePath`. |
| `GetBezierPath` / `GetSmoothStepPath` / `GetStepPath` / `GetStraightPath` | Routing-specific edge-path helpers (React Flow's `getBezierPath` family). |
| `BaseEdge(ctx, color?, width?, animated?, markerStart?, markerEnd?)` | Draw the standard edge path inside a custom edge renderer. |
| `EdgeLabelRenderer(ctx, content, offsetX?, offsetY?)` | Anchor interactive label content at an edge's routing-aware midpoint. |

## Composable factories on `ReactorFlow`

`Background`, `MiniMap`, `Controls`, `Panel`, `Handle`, `NodeToolbar`, `NodeResizer`.

### `ReactorFlowMiniMapOptions`

Passed to `ReactorFlow.MiniMap(ReactorFlowMiniMapOptions)`. The parameterless `MiniMap(corner, width, margin)` overload keeps the static overview; these flags all default off.

| Member | Type | Purpose |
| --- | --- | --- |
| `Corner` / `Width` / `Margin` | `ReactorFlowCorner` / `double` / `double` | Anchor corner, frame width, and outer margin. |
| `Pannable` | `bool` | Drag the map to recenter the surface on the cursor point (React Flow's `pannable`). |
| `Zoomable` | `bool` | Wheel over the map zooms the surface about its center, clamped to `MinZoom` / `MaxZoom` (`zoomable`). |
| `NodesDraggable` | `bool` | Community extension: drag nodes from the map, emitting the normal `PositionChange` stream. |
| `NodeColor` / `NodeStrokeColor` | `Func<ReactorFlowNode, Color>?` | Per-node fill / stroke tint (React Flow's `nodeColor` / `nodeStrokeColor`). |
| `NodeStrokeWidth` / `NodeBorderRadius` | `double` | Node-rect stroke width and corner radius. |
| `NodeScale` | `Func<ReactorFlowNode, double>?` | Scales each node rect about its center to emphasize nodes in the overview; `null` = true scaled size. |
| `MaskColor` | `Color?` | When set, draws React Flow's dim off-screen mask instead of the accent viewport box. |

## Hooks — `ReactorFlowHooks`

| Hook | Purpose |
| --- | --- |
| `ctx.UsePersistedFlowLayout(persisted, baseNodes, onCommit, seed?)` | Restore/persist node positions + sizes + viewport as a JSON blob; returns controlled `Nodes` / `Viewport` / `OnNodesChange` / `OnViewportChange` to spread onto `ReactorFlowProps`. Nodes missing from the blob are placed via `seed`; commits fire on drag-stop. |

A `ReactorFlowPort` can declare outgoing `Links` (`ReactorFlowPortLink(target, targetPort, label?, animated?)`); pass the node list through `ReactorFlow.DeriveEdges` to turn that topology into edges.

## Context — `ReactorFlowContext.Current`

`ReactorFlowContextValue(IsDark, Viewport, PaneSize, Nodes, Theme, SetViewport, ZoomIn, ZoomOut,
FitView, ReportNodesChange, MinZoom, MaxZoom)` — read with `UseContext(ReactorFlowContext.Current)`.
