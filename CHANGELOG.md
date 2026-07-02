# Changelog

All notable changes to this project are documented here.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.4.0-preview.2] - 2026-07-03

Content-driven node sizing, Fluent-icon controls, and editor/harness fixes.

### Added

- Content-driven node auto-height: a node's renderer now lays out at its intrinsic height and, when that is taller than the seeded height, the natural height is reported back through `OnNodesChange` so the committed node grows to fit (mirroring React Flow node measurement). The seeded height acts as a minimum — sizing is grow-only, and ports/anchors stay stable.
- Fluent-icon control buttons: the zoom / fit / lock buttons in `ReactorFlow.Controls(...)` now render as crisp Fluent icon buttons instead of raw glyphs.
- Public `ReactorFlow.ControlButton(...)` plus `Controls(extraButtons: ...)` so consumers can append themed custom control actions to the control bar.
- `ShowInteractive` on `Controls(...)`: a built-in React Flow-style interactivity lock (padlock) that freezes/unfreezes all pointer interaction on the surface.

### Fixed

- Viewport clipping so content near the surface edges is no longer cut off, and node auto-height no longer clips tall content.
- Node drag and mini-map viewport/pan: the mini-map now unions the viewport rect into its projection bounds, and dragging no longer re-parents/drops the control in the Canvas child list.

### Changed

- Mini-map background opacity lowered (90% → 75%).
- The ambient flow context surface remains minimal: an in-development `FocusNode` context command was explored and removed before release, so it is not part of the public API.

## [0.4.0-preview.1] - 2026-07-02

Adds an interactive mini-map, custom port content, and mini-map node scaling.

### Added

- Interactive mini-map via the new `ReactorFlow.MiniMap(ReactorFlowMiniMapOptions)` overload. Every knob is off by default, so the parameterless `MiniMap(corner, width, margin)` still renders the same static overview:
  - `Pannable` — dragging the mini-map pans the surface so the point under the cursor becomes the viewport center (React Flow's `pannable`).
  - `Zoomable` — the scroll wheel over the mini-map zooms the surface about its center, clamped to the surface's `MinZoom` / `MaxZoom` (React Flow's `zoomable`).
  - `NodesDraggable` — a community extension (not a React Flow feature) that lets nodes be dragged from the mini-map; it emits the same `PositionChange` stream as the main surface, so `ApplyNodeChanges` and `UsePersistedFlowLayout` handle it unchanged.
  - `NodeColor` / `NodeStrokeColor` / `NodeStrokeWidth` / `NodeBorderRadius` restyle the node rects (React Flow's `nodeColor` / `nodeStrokeColor`), and `MaskColor` swaps the accent viewport indicator for React Flow's dim off-screen mask.
  - `NodeScale` — a `Func<ReactorFlowNode, double>` that scales each node rect about its center, so important or selected nodes can be emphasized in the overview (React Flow's `nodeStrokeWidth`-style emphasis hook). Leaving it null keeps every rect at its true scaled size.
- Custom port content via a `PortTypes` registry (`IReadOnlyDictionary<string, Func<ReactorFlowPortContext, Element>>`) mirroring `NodeTypes` / `EdgeTypes`. Set `ReactorFlowPort.Type` to select a renderer; ReactorFlow draws the returned content **centered on the port's anchor point** (any side, any alignment), so the custom chip and the edge endpoint always coincide, and a pointer press still starts a drag-to-connect when `OnConnect` is wired. Ports without a matching renderer keep the default themed dot, so this is fully backward-compatible. The new `ReactorFlowPortContext` carries the owning node/port, the side, the node-local anchor, and whether a connection can start.
- Sample's editor mini-map is now pannable, zoomable, node-draggable, tints each node by type, and enlarges non-group nodes; two ports use a labeled-chip custom port type.

### Changed

- `ReactorFlowContextValue` now also carries `MinZoom` / `MaxZoom` so composable chrome (e.g. the mini-map) can honor the surface's zoom limits.
- `ReactorFlowPort` gains a `Type` parameter (default `"default"`) selecting a `PortTypes` renderer; `ReactorFlowProps` gains `PortTypes` and `ReactorFlowMiniMapOptions` gains `NodeScale`. All are optional trailing parameters, so existing call sites are unaffected.

## [0.3.0-preview.1] - 2026-07-02

Closes the gap to React Flow's editor surface.

### Added

- Group multi-drag: dragging any node in a multi-selection moves the whole selection together (a selected parent moves its children once, without double-applying), emitting a `PositionChange` per moved node.
- Full event surface mirroring React Flow: `OnNodeDoubleClick`, `OnNodeContextMenu`, `OnNodeDragStart`, `OnNodeDragStop`, `OnEdgeDoubleClick`, `OnPaneClick`, `OnPaneContextMenu`, `OnSelectionChange`, `OnConnectStart`, and `OnConnectEnd`.
- Coordinate helpers `ScreenToFlowPosition` / `FlowToScreenPosition` (React Flow's `screenToFlowPosition` / `flowToScreenPosition`) convert between pane-relative and world coordinates for a viewport.
- Reconnectable edges: when `OnReconnect` is supplied and `ReactorFlowOptions.EdgesReconnectable` is on, a selected edge shows drag handles at each endpoint; dragging one onto another port fires `OnReconnect(edgeId, connection)`. Apply it with the new `ReconnectEdge(edgeId, connection, edges)` pure helper.
- Custom edge renderers via `EdgeTypes` (keyed by `ReactorFlowEdge.Type`), plus the `BaseEdge(ctx, …)` helper (React Flow's `<BaseEdge>`) so a custom edge can draw the standard path and add its own label/button at `ReactorFlowEdgeContext.Center`.
- Edge markers: `ReactorFlowEdgeMarker` (`None` / `Arrow` / `ArrowClosed` / `Dot`) on `ReactorFlowEdge.MarkerStart` / `MarkerEnd`, replacing the old boolean arrowhead.
- `DeriveEdges(nodes)` builds the edge list from node topology: declare outgoing connections on a port via the new `ReactorFlowPort.Links` (`ReactorFlowPortLink(target, targetPort, label?, animated?)`) and let ReactorFlow route them, instead of maintaining a separate edge list. Edge ids are deterministic (`"{node}:{port}->{target}:{targetPort}"`).
- `UsePersistedFlowLayout(persisted, baseNodes, onCommit, seed?)` custom hook restores and persists just the runtime-mutable layout — each node's position and size plus the viewport — so an arrangement can be replayed on the same or another machine. It returns the controlled `Nodes` / `Viewport` / `OnNodesChange` / `OnViewportChange` to spread onto `ReactorFlowProps`; nodes absent from the blob are placed via `seed`, and commits fire on drag-stop (not per frame).
- Sample now has a two-mode switch: the original **Editor** board plus a **Persistence + DeriveEdges** board that derives its edges from port `Links` (no edge list) and drives its layout through `UsePersistedFlowLayout`, so the arrangement survives switching boards.
- Public edge-path geometry helpers `GetBezierPath` / `GetSmoothStepPath` / `GetStepPath` / `GetStraightPath` (and the `GetEdgePath(kind, …)` dispatcher), mirroring React Flow's `getBezierPath` family. Each returns a `ReactorFlowEdgePath` (a fresh `Geometry`, the label position, and the target tip + outgoing direction) so a custom edge can draw any routing style without re-deriving it.
- `EdgeLabelRenderer(ctx, content, offsetX?, offsetY?)` — the WinUI counterpart of React Flow's `<EdgeLabelRenderer>` — anchors interactive label content at an edge's routing-aware midpoint from inside a custom `EdgeTypes` renderer. Unlike an SVG label the content is a live element, so buttons/inputs inside it stay interactive.
- Node-intersection helpers `GetIntersectingNodes(node, nodes, partially?)` and `IsNodeIntersecting(node, area, nodes, partially?)` (React Flow's `getIntersectingNodes` / `isNodeIntersecting`). Positions are flattened through the parent chain so sub-flow children compare in world space; `partially: false` requires full containment.
- `ReactorFlowOptions.ColorMode` (`System` / `Light` / `Dark`) forces the surface palette, overriding the auto light/dark theme — React Flow's `colorMode`.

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
