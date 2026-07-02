# Reactor.Community.ReactorFlow — Documentation

A declarative WinUI graph surface — the WinUI counterpart of the web's
[React Flow](https://reactflow.com). Nodes are plain data records; you supply a `type -> renderer`
registry, wire change callbacks, and compose opt-in chrome. ReactorFlow draws its own edges as
native vector geometry — there is no external connector dependency.

## Install

```
dotnet add package Reactor.Community.ReactorFlow
```

```csharp
using Reactor.Community.ReactorFlow;
using static Microsoft.UI.Reactor.Factories;
```

## Quick start

```csharp
internal sealed class Board : Component
{
    public override Element Render()
    {
        var (nodes, setNodes) = UseState(SeedNodes());
        var (edges, setEdges) = UseState(SeedEdges());

        return Component<ReactorFlow, ReactorFlowProps>(new ReactorFlowProps(
            Nodes: nodes,
            Edges: edges,
            OnNodesChange: c => setNodes(ReactorFlow.ApplyNodeChanges(c, nodes)),
            OnEdgesChange: c => setEdges(ReactorFlow.ApplyEdgeChanges(c, edges)),
            OnConnect: conn => setEdges(/* append a ReactorFlowEdge */ edges),
            Background: ReactorFlow.Background(),
            Overlays: new[]
            {
                ReactorFlow.MiniMap(),
                ReactorFlow.Controls(),
            }));
    }
}
```

## Documentation map

| Page | Covers |
| --- | --- |
| [Concepts](concepts.md) | Data-only nodes/edges, node renderers, controlled state, context |
| [Interaction](interaction.md) | Selection, marquee multi-select, delete, connect + validation, snap-to-grid, alignment guides |
| [Sub-flows & grouping](subflows.md) | Parent/child nodes, moving a group |
| [NodeResizer & NodeToolbar](node-resizer-and-toolbar.md) | Resizing and floating per-node toolbars |
| [Virtualization](virtualization.md) | Rendering only on-screen elements |
| [API reference](api-reference.md) | Types, props, options, helpers |

## React Flow vocabulary map

ReactorFlow deliberately mirrors React Flow's public names so the mental model transfers:

| React Flow | ReactorFlow |
| --- | --- |
| `<ReactFlow nodes edges />` | `Component<ReactorFlow, ReactorFlowProps>(...)` |
| `nodeTypes` | `ReactorFlowProps.NodeTypes` |
| `onConnect` / `isValidConnection` | `OnConnect` / `IsValidConnection` |
| `onNodesChange` / `applyNodeChanges` | `OnNodesChange` / `ReactorFlow.ApplyNodeChanges` |
| `onEdgesChange` / `applyEdgeChanges` | `OnEdgesChange` / `ReactorFlow.ApplyEdgeChanges` |
| `getConnectedEdges` | `ReactorFlow.GetConnectedEdges` |
| `snapToGrid` / `snapGrid` | `ReactorFlowOptions.SnapToGrid` / `SnapGridSize` |
| `onlyRenderVisibleElements` | `ReactorFlowOptions.OnlyRenderVisibleElements` |
| `parentId` (sub-flows) | `ReactorFlowNode.ParentId` |
| `<Background/> <MiniMap/> <Controls/> <Panel/>` | `ReactorFlow.Background/MiniMap/Controls/Panel` |
| `<Handle/> <NodeResizer/> <NodeToolbar/>` | `ReactorFlow.Handle/NodeResizer/NodeToolbar` |
