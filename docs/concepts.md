# Concepts

## Nodes are data; renderers are components

A `ReactorFlowNode` is a plain record — id, position, size, a `Type` string, and an opaque `Data`
payload. How a node *looks* is decided by a **node type renderer**: an `Element` factory keyed by
`Type` and supplied via `ReactorFlowProps.NodeTypes`.

```csharp
var nodeTypes = new Dictionary<string, Func<ReactorFlowNodeContext, Element>>
{
    ["card"]    = ctx => Border(TextBlock(ctx.Data?.ToString())).CornerRadius(12),
    ["counter"] = ctx => Component<CounterNode, CounterNodeProps>(new(ctx)),
};
```

Because a renderer returns any `Element`, a node can be a full Reactor component with its own hooks
and local state. The renderer receives a `ReactorFlowNodeContext` exposing the node data plus the
live `Selected` / `Dragging` interaction state the surface owns.

## Edges

Edges are data too (`ReactorFlowEdge`), drawn as native `PathGeometry`:

- `ReactorFlowEdgeKind.Default` — cubic bezier
- `ReactorFlowEdgeKind.SmoothStep` — orthogonal, rounded corners
- `ReactorFlowEdgeKind.Step` — orthogonal, square corners
- `ReactorFlowEdgeKind.Straight` — direct line
- `ReactorFlowEdgeKind.SimpleBezier` — simple bezier

Each edge supports a `Label`, `Color`, `StrokeWidth`, and `Animated` marching-ants. Only animated
edges re-render on the animation tick.

## Controlled state (React Flow parity)

ReactorFlow is controlled: it never mutates your data. Instead it reports intent through change
callbacks, and you apply them with pure helpers:

```csharp
OnNodesChange: c => setNodes(ReactorFlow.ApplyNodeChanges(c, nodes)),
OnEdgesChange: c => setEdges(ReactorFlow.ApplyEdgeChanges(c, edges)),
```

Change kinds: `ReactorFlowNodePositionChange`, `ReactorFlowNodeDimensionsChange`,
`ReactorFlowNodeSelectChange`, `ReactorFlowNodeRemoveChange`, `ReactorFlowEdgeSelectChange`,
`ReactorFlowEdgeRemoveChange`.

## Context

The surface publishes a `ReactorFlowContextValue` to every descendant (nodes and overlays) via
`ReactorFlowContext.Current` — the declarative analogue of React Flow's store/`useReactFlow`.
Read it from any composable child with `UseContext(ReactorFlowContext.Current)` to access the live
viewport, theme, node list, and viewport commands (`ZoomIn`, `ZoomOut`, `FitView`, `SetViewport`)
without prop drilling.

## Everything is opt-in

There is no default chrome. A bare `ReactorFlow` is just nodes, edges and a pan/zoom pane. Add
`Background` (bottom layer) and `MiniMap` / `Controls` / `Panel` (corner-anchored `Overlays`) only
when you want them.
