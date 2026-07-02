# Sub-flows & grouping

A node becomes a child of another by setting `ReactorFlowNode.ParentId`. Its `X`/`Y` are then
interpreted **relative to the parent**, and moving the parent moves every descendant with it —
React Flow's parent/child model.

```csharp
// The group container is just a node with its own renderer.
new("group", 60, 470, 320, 190, Type: "group", Data: "Sub-flow group"),

// Children reference the parent and are positioned relative to it.
new("child-a", 24, 44, 150, 60, Type: "card", ParentId: "group"),
new("child-b", 146, 110, 150, 60, Type: "card", ParentId: "group"),
```

Nesting is arbitrary — a child can itself be a parent. Positions are flattened by walking the
`ParentId` chain; the pure helper `ReactorFlow.GetAbsolutePosition(nodeId, nodes)` returns a node's
absolute (world) position.

## Rendering order

Parents always render before their children, so a translucent group container sits *behind* the
nodes it holds. A selected node renders above its same-depth peers.

## Rendering a group container

A group is an ordinary node; give it a renderer that fills its bounds:

```csharp
["group"] = ctx => Border(
        TextBlock(ctx.Data?.ToString())
            .Margin(12, 8)
            .VAlign(VerticalAlignment.Top))
    .Background(new SolidColorBrush(Color.FromArgb(36, 92, 107, 192)))
    .WithBorder(new SolidColorBrush(Color.FromArgb(170, 92, 107, 192)), 1)
    .CornerRadius(14),
```

## Notes

- Edges may connect nodes in different groups; anchor points use absolute positions, so routing is
  unaffected.
- Deleting a parent removes the parent and its connected edges; remove its children explicitly if
  you want them gone too.
