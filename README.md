# Reactor.Community.ReactorFlow

A declarative, node-based **graph / canvas** library for [Microsoft.UI.Reactor](https://microsoft.github.io/microsoft-ui-reactor/), inspired by [React Flow](https://reactflow.dev/). If you build node editors, flow diagrams, pipelines, mind maps or whiteboards on the web with React Flow, `ReactorFlow` gives you the same mental model — nodes, edges, handles, a pan/zoom viewport, and opt-in chrome — natively in WinUI.

It is **standalone**: it draws its own edge paths (bezier / step / smooth-step / straight) and depends only on `Microsoft.UI.Reactor` and `Microsoft.WindowsAppSDK`. Nothing is tied to any particular application.

```
dotnet add package Reactor.Community.ReactorFlow
```

## Hello, flow

```csharp
using Reactor.Community.ReactorFlow;
using static Microsoft.UI.Reactor.Factories;

public sealed class MyBoard : Component
{
    public override Element Render()
    {
        var (nodes, setNodes) = UseState<IReadOnlyList<ReactorFlowNode>>(new[]
        {
            new ReactorFlowNode("a", 80, 120, 160, 64, Data: "Source",
                Ports: new[] { new ReactorFlowPort("out", ReactorFlowPosition.Right) }),
            new ReactorFlowNode("b", 360, 120, 160, 64, Data: "Sink",
                Ports: new[] { new ReactorFlowPort("in", ReactorFlowPosition.Left) }),
        });

        var edges = new[] { new ReactorFlowEdge("a-b", "a", "b", "out", "in", Label: "flow") };

        return Component<ReactorFlow, ReactorFlowProps>(new ReactorFlowProps(
            Nodes: nodes,
            Edges: edges,
            OnNodesChange: changes => setNodes(ReactorFlow.ApplyNodeChanges(changes, nodes)),
            Background: ReactorFlow.Background(),
            Overlays: new[]
            {
                ReactorFlow.MiniMap(),
                ReactorFlow.Controls(),
            }));
    }
}
```

## Concepts

`ReactorFlow` keeps React Flow's vocabulary so the migration is mostly mechanical:

| React Flow | ReactorFlow |
| --- | --- |
| `<ReactFlow nodes edges />` | `Component<ReactorFlow, ReactorFlowProps>(...)` |
| `Node` | `ReactorFlowNode` (data-only record: id, position, size, type, data, ports) |
| `Edge` | `ReactorFlowEdge` (source/target + optional ports, kind, label, animated) |
| `Handle` (`Position.Left`…) | `ReactorFlowPort` on a node, or `ReactorFlow.Handle(...)` in custom content |
| `nodeTypes` | `IReadOnlyDictionary<string, Func<ReactorFlowNodeContext, Element>>` |
| `onConnect(connection)` | `OnConnect(ReactorFlowConnection)` |
| `isValidConnection(connection)` | `IsValidConnection(ReactorFlowConnection) => bool` |
| `onNodeClick` / `onEdgeClick` | `OnNodeClick` / `OnEdgeClick` |
| `onNodesChange` / `applyNodeChanges` | `OnNodesChange` / `ReactorFlow.ApplyNodeChanges` |
| `onEdgesChange` / `applyEdgeChanges` | `OnEdgesChange` / `ReactorFlow.ApplyEdgeChanges` |
| `getConnectedEdges(node, edges)` | `ReactorFlow.GetConnectedEdges(nodeId, edges)` |
| `snapToGrid` / `snapGrid` | `ReactorFlowOptions.SnapToGrid` / `SnapGridSize` |
| `onlyRenderVisibleElements` | `ReactorFlowOptions.OnlyRenderVisibleElements` |
| `parentId` (sub-flows) | `ReactorFlowNode.ParentId` |
| `<NodeResizer />` / `<NodeToolbar />` | `ReactorFlow.NodeResizer` / `ReactorFlow.NodeToolbar` |
| `<Background />` | `ReactorFlow.Background(variant, gap, size, color)` |
| `<MiniMap />` | `ReactorFlow.MiniMap(corner, width, margin)` |
| `<Controls />` | `ReactorFlow.Controls(corner, showZoom, showFitView, margin)` |
| `<Panel position>` | `ReactorFlow.Panel(corner, content, margin)` |
| `fitView()` | `ReactorFlow.FitView(...)`, or the Fit button in `Controls` |

### Nodes are data; renderers are components

A node is a plain record. How it looks is decided by a **node type renderer** — an `Element` factory keyed by `ReactorFlowNode.Type`. Because a renderer returns any `Element`, a node can be a full Reactor component with its own hooks and local state:

```csharp
var nodeTypes = new Dictionary<string, Func<ReactorFlowNodeContext, Element>>
{
    ["counter"] = ctx => Component<CounterNode, CounterNodeProps>(new(ctx)),
};
```

### Everything is opt-in

There is no default chrome. A bare `ReactorFlow` is just nodes, edges and a pan/zoom pane. Add `Background`, `MiniMap`, `Controls` or arbitrary `Panel` content only when you want them — pass them via `Background:` (bottom layer) and `Overlays:` (corner-anchored top layer).

### Handles / ports

Attach ports to a node via `ReactorFlowNode.Ports` (one per side, or several with `Alignment`), or place `ReactorFlow.Handle(position)` inside custom node content. When `OnConnect` is supplied, dragging from a port draws a live connection and snaps to the nearest target port within `ReactorFlowOptions.ConnectThreshold`.

## Edges

Edges are drawn as native `PathGeometry` — no external connector library:

- `ReactorFlowEdgeKind.Default` — cubic bezier
- `ReactorFlowEdgeKind.SmoothStep` — orthogonal with rounded corners
- `ReactorFlowEdgeKind.Step` — orthogonal, square corners
- `ReactorFlowEdgeKind.Straight` — direct line

Each edge supports a `Label`, a `Color`, `StrokeWidth`, and `Animated` marching-ants. Only animated edges re-render on the animation tick.

## Selection & editing

Nodes and edges are selectable and deletable out of the box:

- Click a node or edge to select it; the selection is highlighted. Edge clicks report through `OnEdgeClick` and are hit-tested via a transparent hit path, so thin edges are still easy to click.
- <kbd>Shift</kbd>+drag on the pane rubber-bands a **marquee** multi-select; <kbd>Shift</kbd>+click toggles a node in the selection (`SelectionOnDrag` makes a plain drag select).
- Press <kbd>Delete</kbd> or <kbd>Backspace</kbd> to remove the selection. Deleting a node cascades to its connected edges — the removals are emitted through `OnNodesChange` / `OnEdgesChange`, so wire both (with `ApplyNodeChanges` / `ApplyEdgeChanges`) to keep your state in sync.
- Reject invalid connections before they commit with `IsValidConnection` — return `false` to veto a drag-to-connect gesture before `OnConnect` fires.
- Toggle behavior globally through `ReactorFlowOptions`: `NodesDraggable`, `NodesSelectable`, `EdgesSelectable`, `ElementsDeletable`, and `FitViewOnInit`.

## Sub-flows, resizing & big graphs

- **Grouping** — set `ReactorFlowNode.ParentId` to nest a node inside another; its position becomes relative and it moves with the parent. `ReactorFlow.GetAbsolutePosition` flattens the chain.
- **NodeResizer / NodeToolbar** — compose `ReactorFlow.NodeResizer(ctx, …)` and `ReactorFlow.NodeToolbar(ctx, …)` inside a `Canvas`-based custom node for corner resize handles and a floating toolbar shown while selected.
- **Snap & guides** — `SnapToGrid` / `SnapGridSize` snap dragged nodes to a grid; `ShowAlignmentGuides` snaps to neighbors' edges/centers and draws guide lines.
- **Virtualization** — `OnlyRenderVisibleElements` culls off-screen nodes/edges for large graphs (`ReactorFlow.GetVisibleNodes` exposes it as a pure helper).

See the [docs](docs/README.md) for full guides and the API reference.

## Options

`ReactorFlowOptions` controls zoom limits, pan/zoom gestures, handle sizes, corner radius, the connect snap threshold, snap-to-grid, alignment guides, virtualization, and the interaction toggles above. Pass it via `ReactorFlowProps.Options`.

## Sample

The [sample app](samples/Reactor.Community.ReactorFlow.Sample) is a self-contained board with several node types (including an interactive stateful counter, a sub-flow group with child nodes, and a resizable node with a `NodeToolbar` + `NodeResizer`), ports on all four sides, labeled / smooth-step / animated edges, drag-to-connect, marquee multi-select, alignment guides, pan/zoom, and the `Background` / `MiniMap` / `Controls` / `Panel` chrome.

```
dotnet run --project samples/Reactor.Community.ReactorFlow.Sample
```

## License

MIT © 2026 Reactor Community
