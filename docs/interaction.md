# Interaction

All interaction is opt-in and toggled through `ReactorFlowOptions` (passed via
`ReactorFlowProps.Options`).

## Selection

Click a node or an edge to select it; the selection is highlighted. Node clicks fire `OnNodeClick`,
edge clicks fire `OnEdgeClick`. Edges are hit-tested through a transparent wide path, so even thin
edges are easy to click.

- `NodesSelectable` (default `true`) — allow node selection.
- `EdgesSelectable` (default `true`) — allow edge selection.
- Per-element `Selectable` on `ReactorFlowNode` / `ReactorFlowEdge` opts an individual element out.

## Marquee multi-select

Hold <kbd>Shift</kbd> and drag on the pane to rubber-band a selection rectangle; every node whose
bounds intersect the rectangle is selected. <kbd>Shift</kbd>+click a node toggles it in/out of the
current selection. Set `SelectionOnDrag: true` to make a plain drag on the pane draw the marquee
(instead of panning).

## Delete

With `ElementsDeletable` (default `true`), press <kbd>Delete</kbd> or <kbd>Backspace</kbd> to remove
the current selection. Deleting a node **cascades** to its connected edges — the removals arrive
through `OnNodesChange` / `OnEdgesChange`, so wire both for the delete to take effect. The cascade
uses `ReactorFlow.GetConnectedEdges` under the hood.

## Connecting & validation

When `OnConnect` is supplied, dragging from a port draws a live connection and snaps to the nearest
target port within `ConnectThreshold`. Reject invalid connections *before* they commit with
`IsValidConnection`:

```csharp
IsValidConnection: conn => conn.Source != conn.Target,   // no self-loops
OnConnect:        conn => setEdges(AppendEdge(edges, conn)),
```

## Snap-to-grid

```csharp
Options: new ReactorFlowOptions(SnapToGrid: true, SnapGridSize: 15)
```

Dragged nodes snap their position to the nearest `SnapGridSize` multiple. The pure helper
`ReactorFlow.Snap(value, grid)` is exposed for your own math.

## Alignment guides

```csharp
Options: new ReactorFlowOptions(ShowAlignmentGuides: true, AlignmentThreshold: 6)
```

While dragging a node, ReactorFlow compares its left / center / right and top / middle / bottom
against the other nodes. When an edge or center lands within `AlignmentThreshold` pixels, the node
snaps into alignment and a guide line is drawn for the frame.

## Toggling drag & pan

- `NodesDraggable` (default `true`) — allow nodes to be dragged.
- `PanOnDrag` (default `true`) — drag on empty pane pans the viewport.
- `ZoomOnScroll` (default `true`) — mouse wheel zooms toward the cursor.
- `FitViewOnInit` (default `false`) — frame all nodes once the pane first has a size.
