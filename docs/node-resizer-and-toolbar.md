# NodeResizer & NodeToolbar

Both are composable helpers you place **inside a `Canvas`-based custom node renderer**, alongside
the node body. They read live state from `ReactorFlowContext`, so they need no extra wiring beyond
the change callback you already supply.

```csharp
["resizable"] = ctx => Canvas(
        // 1. the node body, sized to the node
        Border(TextBlock(ctx.Data?.ToString()))
            .Background(new SolidColorBrush(Teal))
            .CornerRadius(12)
            .Width(ctx.Width)
            .Height(ctx.Height),

        // 2. a floating toolbar, shown while selected
        ReactorFlow.NodeToolbar(
            ctx,
            Border(TextBlock("Resizable node").Margin(8, 3)).CornerRadius(8)),

        // 3. corner resize handles, shown while selected
        ReactorFlow.NodeResizer(ctx, minWidth: 150, minHeight: 80))
    .Width(ctx.Width)
    .Height(ctx.Height);
```

## NodeToolbar

```csharp
ReactorFlow.NodeToolbar(
    ReactorFlowNodeContext ctx,
    Element content,
    ReactorFlowPosition position = ReactorFlowPosition.Top,
    double offset = 10,
    bool? isVisible = null);
```

Pins `content` above (or below) the node. It floats outside the node bounds and does not affect
layout. Defaults to visible while the node is `Selected`; pass `isVisible` to control it yourself.

## NodeResizer

```csharp
ReactorFlow.NodeResizer(
    ReactorFlowNodeContext ctx,
    double minWidth = 40,
    double minHeight = 30,
    Color? color = null,
    bool visibleWhenSelectedOnly = true);
```

Renders four corner handles. Dragging a handle emits a `ReactorFlowNodeDimensionsChange` (and, for
top/left handles, a `ReactorFlowNodePositionChange`) through `OnNodesChange`. **Wire `OnNodesChange`
with `ApplyNodeChanges` for the resize to take effect** — like everything else, resizing is
controlled:

```csharp
OnNodesChange: c => setNodes(ReactorFlow.ApplyNodeChanges(c, nodes)),
```

Handles honor `minWidth` / `minHeight`, and resizing from a top/left handle keeps the opposite edge
anchored.
