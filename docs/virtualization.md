# Virtualization

For large graphs, render only the elements currently on screen:

```csharp
Options: new ReactorFlowOptions(
    OnlyRenderVisibleElements: true,
    VirtualizationMargin: 200)
```

When enabled, ReactorFlow computes the visible world rectangle from the current viewport and pane
size, expands it by `VirtualizationMargin` (screen pixels, so nodes just off-screen still render and
scroll in smoothly), and skips any node or edge whose bounds fall entirely outside it. Culling is
purely a rendering optimization — your `Nodes` / `Edges` data is untouched, and selection, deletion,
and connection logic still see every element.

## Using the culling helper directly

The same logic is exposed as a pure, testable helper:

```csharp
IReadOnlyList<ReactorFlowNode> visible =
    ReactorFlow.GetVisibleNodes(nodes, viewport, paneSize, margin: 200);
```

It treats node positions as absolute; flatten a sub-flow first with
`ReactorFlow.GetAbsolutePosition` if your nodes use `ParentId`.

## When to enable

- Hundreds+ of nodes/edges, or a deeply zoomed-out board where most content is off-screen.
- Leave it **off** for small graphs — for a handful of nodes the culling check is pure overhead.
