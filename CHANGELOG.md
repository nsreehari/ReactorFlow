# Changelog

All notable changes to this project are documented here.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.3.0-preview.1] - 2026-07-02

Closes the gap to React Flow's editor surface.

### Added

- Group multi-drag: dragging any node in a multi-selection moves the whole selection together (a selected parent moves its children once, without double-applying), emitting a `PositionChange` per moved node.
- Full event surface mirroring React Flow: `OnNodeDoubleClick`, `OnNodeContextMenu`, `OnNodeDragStart`, `OnNodeDragStop`, `OnEdgeDoubleClick`, `OnPaneClick`, `OnPaneContextMenu`, `OnSelectionChange`, `OnConnectStart`, and `OnConnectEnd`.
- Coordinate helpers `ScreenToFlowPosition` / `FlowToScreenPosition` (React Flow's `screenToFlowPosition` / `flowToScreenPosition`) convert between pane-relative and world coordinates for a viewport.
- Reconnectable edges: when `OnReconnect` is supplied and `ReactorFlowOptions.EdgesReconnectable` is on, a selected edge shows drag handles at each endpoint; dragging one onto another port fires `OnReconnect(edgeId, connection)`. Apply it with the new `ReconnectEdge(edgeId, connection, edges)` pure helper.
- Custom edge renderers via `EdgeTypes` (keyed by `ReactorFlowEdge.Type`), plus the `BaseEdge(ctx, …)` helper (React Flow's `<BaseEdge>`) so a custom edge can draw the standard path and add its own label/button at `ReactorFlowEdgeContext.Center`.
- Edge markers: `ReactorFlowEdgeMarker` (`None` / `Arrow` / `ArrowClosed` / `Dot`) on `ReactorFlowEdge.MarkerStart` / `MarkerEnd`, replacing the old boolean arrowhead.

### Changed

- Edge arrowheads are now expressed through `MarkerStart` / `MarkerEnd` instead of a single arrow flag; the default edge has `MarkerEnd = Arrow`.
- Internal path geometry now binds declaratively through Reactor's `PathElement.Data` init property and captures the pane via the `.Ref(...)` / `UseElementRef` API, removing the remaining imperative `.Set(...)` escape hatches.

## [0.2.0-preview.1] - 2026-07-02

Makes the graph fully editable.

### Added

- Edge selection and interaction: edges are now clickable via a transparent hit path, show a selection highlight, and report clicks through the new `OnEdgeClick` prop.
- Keyboard deletion: pressing <kbd>Delete</kbd>/<kbd>Backspace</kbd> removes the selected node or edge. Deleting a node cascades to its connected edges through `OnNodesChange`/`OnEdgesChange` (so `OnEdgesChange` is now driven from the UI).
- Connection validation: new `IsValidConnection` prop rejects invalid drag-to-connect gestures before `OnConnect` fires.
- `GetConnectedEdges(nodeId, edges)` pure helper (React Flow's `getConnectedEdges`).
- Interaction toggles on `ReactorFlowOptions`: `NodesDraggable`, `NodesSelectable`, `EdgesSelectable`, `ElementsDeletable`, and `FitViewOnInit`.
- Sample now wires `OnEdgesChange`, an `IsValidConnection` guard against self-connections, and demonstrates click-then-Delete.
- Marquee multi-select: <kbd>Shift</kbd>+drag on the pane rubber-bands a selection; <kbd>Shift</kbd>+click toggles a node in the selection. `SelectionOnDrag` option makes a plain pane drag select. Delete now removes the whole multi-selection (with edge cascade).
- Sub-flows / grouping: `ReactorFlowNode.ParentId` nests a node inside another; child positions are relative and the child moves with its parent. `GetAbsolutePosition(nodeId, nodes)` flattens the parent chain.
- `NodeResizer` and `NodeToolbar` composable helpers for `Canvas`-based custom nodes — corner resize handles and a floating per-node toolbar, shown while selected. `ReportNodesChange` added to `ReactorFlowContextValue`.
- Virtualization: `OnlyRenderVisibleElements` + `VirtualizationMargin` cull off-screen nodes/edges. `GetVisibleNodes(nodes, viewport, paneSize, margin)` exposes the culling as a pure helper.
- Alignment guides: `ShowAlignmentGuides` + `AlignmentThreshold` snap a dragged node to its neighbors' edges/centers and draw guide lines.
- Snap-to-grid: `SnapToGrid` + `SnapGridSize`, plus the pure `Snap(value, grid)` helper.
- Dedicated `docs/` folder (getting started, concepts, interaction, sub-flows, NodeResizer/NodeToolbar, virtualization, API reference).

## [0.1.0-preview.1] - 2026-07-01

Initial preview release.

### Added

- Declarative, data-only graph model: `ReactorFlowNode`, `ReactorFlowEdge`, `ReactorFlowPort`, `ReactorFlowViewport`.
- `ReactorFlow` component with a pan/zoom viewport, node dragging, selection, and drag-to-connect.
- Custom node rendering via `NodeTypes` (a renderer is an `Element` factory, so a node can be a full Reactor component with local state).
- Self-drawn edges — bezier (`Default`), `SmoothStep`, `Step`, and `Straight` — rendered as native `PathGeometry` with labels, arrowheads and animated marching-ants. No external connector dependency.
- Interactive connections: `OnConnect` / `ReactorFlowConnection`, with nearest-port snapping via `ReactorFlowOptions.ConnectThreshold`.
- Controlled change flow: `OnNodesChange` / `OnEdgesChange` with `ApplyNodeChanges` / `ApplyEdgeChanges` helpers, plus `FitView`.
- Opt-in composable chrome: `Background` (dots / lines), `MiniMap`, `Controls`, `Panel`, and in-content `Handle`.
- Theme-aware palette via `ReactorFlowTheme.Resolve`.
- Sample app demonstrating node types, an interactive counter node, four-side ports, mixed edge kinds, and all chrome.
