using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;
using static Microsoft.UI.Reactor.Factories;

namespace Reactor.Community.ReactorFlow;

/// <summary>Pattern drawn by <see cref="ReactorFlow.Background"/>, mirroring React Flow's BackgroundVariant.</summary>
public enum ReactorFlowBackgroundVariant
{
    /// <summary>A grid of dots.</summary>
    Dots,

    /// <summary>A grid of thin lines.</summary>
    Lines,
}

internal sealed record ReactorFlowBackgroundProps(
    ReactorFlowBackgroundVariant Variant = ReactorFlowBackgroundVariant.Dots,
    double Gap = 24,
    double Size = 1.2,
    Color? Color = null);

/// <summary>
/// Opt-in background pattern that pans and zooms with the viewport. Reads the surface viewport
/// and theme from <see cref="ReactorFlowContext"/>; renders nothing until the surface has a size.
/// </summary>
internal sealed class ReactorFlowBackground : Component<ReactorFlowBackgroundProps>
{
    public override Element Render()
    {
        ReactorFlowContextValue ctx = UseContext(ReactorFlowContext.Current);
        Size pane = ctx.PaneSize;
        ReactorFlowViewport vp = ctx.Viewport;
        Color color = Props.Color ?? ctx.Theme.Subtle;

        if (pane.Width <= 0 || pane.Height <= 0)
        {
            return Canvas().WithKey("rf-background");
        }

        double step = Props.Gap * vp.Zoom;
        var children = new List<Element>();
        if (step >= 6)
        {
            double ox = Mod(vp.X, step);
            double oy = Mod(vp.Y, step);
            var brush = new SolidColorBrush(color);

            if (Props.Variant == ReactorFlowBackgroundVariant.Lines)
            {
                for (double x = ox; x <= pane.Width; x += step)
                {
                    children.Add(Rectangle().Width(1).Height(pane.Height).Fill(brush).Canvas(x, 0));
                }

                for (double y = oy; y <= pane.Height; y += step)
                {
                    children.Add(Rectangle().Width(pane.Width).Height(1).Fill(brush).Canvas(0, y));
                }
            }
            else
            {
                double r = Props.Size;
                for (double y = oy; y <= pane.Height; y += step)
                {
                    for (double x = ox; x <= pane.Width; x += step)
                    {
                        children.Add(Ellipse().Width(r * 2).Height(r * 2).Fill(brush).Canvas(x - r, y - r));
                        if (children.Count >= 6000)
                        {
                            return Canvas(children.ToArray()).Width(pane.Width).Height(pane.Height).WithKey("rf-background");
                        }
                    }
                }
            }
        }

        return Canvas(children.ToArray()).Width(pane.Width).Height(pane.Height).WithKey("rf-background");
    }

    private static double Mod(double value, double m) => ((value % m) + m) % m;
}

/// <summary>
/// Pure projection math for the mini-map: maps between world (surface) coordinates and mini-map
/// pixel coordinates and derives viewport changes for pan / zoom / node-drag interactions. It holds
/// no UI state so it can be unit-tested directly.
/// </summary>
internal static class MiniMapProjection
{
    /// <summary>
    /// A computed mini-map frame: the world-space bounds origin, the world→mini scale, the
    /// centering offsets, and the final frame pixel size.
    /// </summary>
    internal readonly record struct Frame(double MinX, double MinY, double Scale, double OffX, double OffY, double FrameW, double FrameH);

    /// <summary>
    /// Computes the mini-map frame from the live nodes and the current viewport. Mirrors React
    /// Flow's <c>MiniMap</c>, whose viewBox is <c>getBoundsOfRects(nodesBounds, viewBB)</c> — the
    /// node bounding box unioned with the viewport's world rect. Unioning the viewport is what keeps
    /// the viewport indicator inside the frame (as you pan/zoom away from the nodes the map zooms out
    /// to keep both in view). The bounds are still seeded with a (0,0)-(400,300) window so an empty
    /// graph yields a stable frame.
    /// </summary>
    internal static Frame Compute(IReadOnlyList<ReactorFlowNode> nodes, double width, (double X, double Y, double W, double H)? viewport = null)
    {
        double minX = 0, minY = 0, maxX = 400, maxY = 300;
        foreach (ReactorFlowNode n in nodes)
        {
            if (n.Hidden)
            {
                continue;
            }

            minX = Math.Min(minX, n.X);
            minY = Math.Min(minY, n.Y);
            maxX = Math.Max(maxX, n.X + n.Width);
            maxY = Math.Max(maxY, n.Y + n.Height);
        }

        if (viewport is { } v)
        {
            minX = Math.Min(minX, v.X);
            minY = Math.Min(minY, v.Y);
            maxX = Math.Max(maxX, v.X + v.W);
            maxY = Math.Max(maxY, v.Y + v.H);
        }

        double contentW = Math.Max(1, maxX - minX);
        double contentH = Math.Max(1, maxY - minY);
        double frameW = width;
        double frameH = Math.Clamp(frameW * contentH / contentW, 90, 160);
        double scale = Math.Min(frameW / contentW, frameH / contentH);
        double offX = (frameW - (contentW * scale)) / 2;
        double offY = (frameH - (contentH * scale)) / 2;
        return new Frame(minX, minY, scale, offX, offY, frameW, frameH);
    }

    /// <summary>Projects a world-space point into mini-map pixel space.</summary>
    internal static (double X, double Y) WorldToMini(Frame f, double worldX, double worldY)
        => (f.OffX + ((worldX - f.MinX) * f.Scale), f.OffY + ((worldY - f.MinY) * f.Scale));

    /// <summary>Projects a mini-map pixel point back into world space.</summary>
    internal static (double X, double Y) MiniToWorld(Frame f, double miniX, double miniY)
        => (f.MinX + ((miniX - f.OffX) / f.Scale), f.MinY + ((miniY - f.OffY) / f.Scale));

    /// <summary>Pans the viewport so the given world point sits at the surface (pane) center.</summary>
    internal static ReactorFlowViewport CenterOn(ReactorFlowViewport vp, Size pane, double worldX, double worldY)
        => vp with { X = (pane.Width / 2) - (worldX * vp.Zoom), Y = (pane.Height / 2) - (worldY * vp.Zoom) };

    /// <summary>
    /// Zooms the viewport about the pane center by <paramref name="factor"/>, clamped to the
    /// surface's zoom limits (mirrors the surface's own zoom-around-a-point transform).
    /// </summary>
    internal static ReactorFlowViewport Zoom(ReactorFlowViewport vp, Size pane, double factor, double minZoom, double maxZoom)
    {
        double px = pane.Width / 2;
        double py = pane.Height / 2;
        double target = Math.Clamp(vp.Zoom * factor, minZoom, maxZoom);
        double applied = vp.Zoom == 0 ? 1 : target / vp.Zoom;
        return vp with { Zoom = target, X = px - ((px - vp.X) * applied), Y = py - ((py - vp.Y) * applied) };
    }

    /// <summary>Maps a mini-map drag (start → now, in mini pixels) to a new node world position.</summary>
    internal static (double X, double Y) DragTo(double startWorldX, double startWorldY, (double X, double Y) startMini, (double X, double Y) nowMini, double scale)
        => (startWorldX + ((nowMini.X - startMini.X) / scale), startWorldY + ((nowMini.Y - startMini.Y) / scale));
}

/// <summary>
/// Opt-in mini-map overview anchored to a corner. Reads the live node positions, viewport and
/// theme from <see cref="ReactorFlowContext"/>. With the default (options-less) configuration it is
/// a static overview; <see cref="ReactorFlowMiniMapOptions.Pannable"/> /
/// <see cref="ReactorFlowMiniMapOptions.Zoomable"/> add React-Flow-style navigation and
/// <see cref="ReactorFlowMiniMapOptions.NodesDraggable"/> lets nodes be dragged from the map.
/// </summary>
internal sealed class ReactorFlowMiniMap : Component<ReactorFlowMiniMapOptions>
{
    public override Element Render()
    {
        ReactorFlowContextValue ctx = UseContext(ReactorFlowContext.Current);
        var miniRef = this.UseElementRef<Microsoft.UI.Xaml.Controls.Canvas>();
        var panRef = UseRef<bool>(false);
        var dragRef = UseRef<(string Id, double StartWorldX, double StartWorldY, double StartMiniX, double StartMiniY, double Scale)?>(null);

        ReactorFlowTheme theme = ctx.Theme;
        Size pane = ctx.PaneSize;
        ReactorFlowViewport vp = ctx.Viewport;
        (double X, double Y, double W, double H)? viewRect =
            pane.Width > 0 && pane.Height > 0 && vp.Zoom > 0
                ? (-vp.X / vp.Zoom, -vp.Y / vp.Zoom, pane.Width / vp.Zoom, pane.Height / vp.Zoom)
                : null;
        MiniMapProjection.Frame frame = MiniMapProjection.Compute(ctx.Nodes, Props.Width, viewRect);
        double frameW = frame.FrameW;
        double frameH = frame.FrameH;
        double scale = frame.Scale;

        var surface = Rectangle()
            .Width(frameW)
            .Height(frameH)
            .Fill(new SolidColorBrush(Color.FromArgb(191, theme.Surface.R, theme.Surface.G, theme.Surface.B)))
            .WithBorder(new SolidColorBrush(theme.SurfaceStroke), 1)
            .CornerRadius(10);

        var children = new List<Element>
        {
            // A WinUI Canvas/panel does not hit-test its empty regions, so when the map is pannable
            // the base surface must stay hit-testable to act as the pan-grab target: presses on empty
            // minimap area (and presses that fall through the non-interactive viewport indicator)
            // bubble up to the Canvas pan handlers. When not pannable, keep it click-through so the
            // overview never steals pointer input from the graph beneath it.
            Props.Pannable ? surface : NonInteractive(surface),
        };

        foreach (ReactorFlowNode n in ctx.Nodes)
        {
            if (n.Hidden)
            {
                continue;
            }

            (double nx, double ny) = MiniMapProjection.WorldToMini(frame, n.X, n.Y);
            Color fill = Props.NodeColor?.Invoke(n) ?? theme.Subtle;
            double nodeScale = Props.NodeScale?.Invoke(n) ?? 1.0;
            double baseW = Math.Max(4, n.Width * scale);
            double baseH = Math.Max(4, n.Height * scale);
            double rectW = baseW * nodeScale;
            double rectH = baseH * nodeScale;
            Element rect = Rectangle()
                .Width(rectW)
                .Height(rectH)
                .Fill(new SolidColorBrush(fill))
                .CornerRadius(Props.NodeBorderRadius)
                .Canvas(nx - ((rectW - baseW) / 2), ny - ((rectH - baseH) / 2));

            if (Props.NodeStrokeColor is not null)
            {
                rect = rect.WithBorder(new SolidColorBrush(Props.NodeStrokeColor(n)), Props.NodeStrokeWidth);
            }

            if (Props.NodesDraggable && n.Draggable)
            {
                string id = n.Id;
                double origX = n.X;
                double origY = n.Y;
                double frameScale = scale;
                rect = rect
                    .OnPointerPressed((sender, args) =>
                    {
                        if (miniRef.Current is null)
                        {
                            return;
                        }

                        Point p = args.GetCurrentPoint(miniRef.Current).Position;
                        dragRef.Current = (id, origX, origY, p.X, p.Y, frameScale);
                        (sender as UIElement)?.CapturePointer(args.Pointer);
                        args.Handled = true;
                    })
                    .OnPointerMoved((sender, args) =>
                    {
                        if (dragRef.Current is not { } d || d.Id != id || miniRef.Current is null)
                        {
                            return;
                        }

                        Point p = args.GetCurrentPoint(miniRef.Current).Position;
                        (double wx, double wy) = MiniMapProjection.DragTo(d.StartWorldX, d.StartWorldY, (d.StartMiniX, d.StartMiniY), (p.X, p.Y), d.Scale);
                        ctx.ReportNodesChange(new List<ReactorFlowNodeChange> { new ReactorFlowNodePositionChange(id, wx, wy, Dragging: true) });
                        args.Handled = true;
                    })
                    .OnPointerReleased((sender, args) =>
                    {
                        if (dragRef.Current is { } d && d.Id == id && miniRef.Current is not null)
                        {
                            Point p = args.GetCurrentPoint(miniRef.Current).Position;
                            (double wx, double wy) = MiniMapProjection.DragTo(d.StartWorldX, d.StartWorldY, (d.StartMiniX, d.StartMiniY), (p.X, p.Y), d.Scale);
                            ctx.ReportNodesChange(new List<ReactorFlowNodeChange> { new ReactorFlowNodePositionChange(id, wx, wy, Dragging: false) });
                        }

                        dragRef.Current = null;
                        (sender as UIElement)?.ReleasePointerCapture(args.Pointer);
                        args.Handled = true;
                    });
            }

            children.Add(rect);
        }

        if (viewRect is { } view)
        {
            double viewWorldX = view.X;
            double viewWorldY = view.Y;
            (double vx, double vy) = MiniMapProjection.WorldToMini(frame, viewWorldX, viewWorldY);
            double vw = view.W * scale;
            double vh = view.H * scale;

            if (Props.MaskColor is Color mask)
            {
                var maskBrush = new SolidColorBrush(mask);
                double x0 = Math.Clamp(vx, 0, frameW);
                double y0 = Math.Clamp(vy, 0, frameH);
                double x1 = Math.Clamp(vx + vw, 0, frameW);
                double y1 = Math.Clamp(vy + vh, 0, frameH);

                void AddMask(double x, double y, double w, double h)
                {
                    if (w <= 0 || h <= 0)
                    {
                        return;
                    }

                    children.Add(NonInteractive(Rectangle().Width(w).Height(h).Fill(maskBrush).Canvas(x, y)));
                }

                AddMask(0, 0, frameW, y0);
                AddMask(0, y1, frameW, frameH - y1);
                AddMask(0, y0, x0, y1 - y0);
                AddMask(x1, y0, frameW - x1, y1 - y0);
                children.Add(NonInteractive(Rectangle()
                    .Width(Math.Max(6, x1 - x0))
                    .Height(Math.Max(6, y1 - y0))
                    .Fill(new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)))
                    .WithBorder(new SolidColorBrush(theme.Accent), 1)
                    .CornerRadius(4)
                    .Canvas(x0, y0)));
            }
            else
            {
                children.Add(NonInteractive(Rectangle()
                    .Width(Math.Max(6, vw))
                    .Height(Math.Max(6, vh))
                    .Fill(new SolidColorBrush(theme.MiniViewport))
                    .WithBorder(new SolidColorBrush(theme.Accent), 1)
                    .CornerRadius(4)
                    .Canvas(vx, vy)));
            }
        }

        (HorizontalAlignment h, VerticalAlignment v) = CornerAlign(Props.Corner);
        Element canvas = Canvas(children.ToArray())
            .Width(frameW)
            .Height(frameH)
            .Ref(miniRef);

        if (Props.Pannable)
        {
            canvas = canvas
                .OnPointerPressed((sender, args) =>
                {
                    panRef.Current = true;
                    (sender as UIElement)?.CapturePointer(args.Pointer);
                    PanTo(ctx, miniRef.Current, frame, args);
                })
                .OnPointerMoved((sender, args) =>
                {
                    if (panRef.Current)
                    {
                        PanTo(ctx, miniRef.Current, frame, args);
                    }
                })
                .OnPointerReleased((sender, args) =>
                {
                    panRef.Current = false;
                    (sender as UIElement)?.ReleasePointerCapture(args.Pointer);
                });
        }

        if (Props.Zoomable)
        {
            canvas = canvas.OnPointerWheelChanged((sender, args) =>
            {
                Size p = ctx.PaneSize;
                if (p.Width <= 0 || p.Height <= 0)
                {
                    return;
                }

                int delta = args.GetCurrentPoint(sender as UIElement).Properties.MouseWheelDelta;
                double factor = delta > 0 ? 1.15 : 1 / 1.15;
                ctx.SetViewport(MiniMapProjection.Zoom(ctx.Viewport, p, factor, ctx.MinZoom, ctx.MaxZoom));
                args.Handled = true;
            });
        }

        return canvas
            .HAlign(h)
            .VAlign(v)
            .Margin(Props.Margin)
            .WithKey("rf-minimap");
    }

    // Reactor (0.1.0-preview.11) exposes no declarative pointer-transparency modifier
    // (no UIElement.IsHitTestVisible on the common element surface — see reactor.api.txt).
    // The mini-map draws the viewport indicator / dim mask visually ON TOP of the node rects,
    // so those overlay rects must be pointer-transparent to let presses fall through to the
    // draggable node rects and the pannable Canvas beneath. This single .Set escape hatch is
    // the honest, minimal workaround for that missing modifier; all overlay call sites route
    // through here so the seam is one clearly-marked place. Safe against reconciliation because
    // no Reactor modifier manages IsHitTestVisible. Remove once Reactor ships a declarative modifier.
    private static Element NonInteractive(RectangleElement e) => e.Set(c => c.IsHitTestVisible = false);

    private static void PanTo(ReactorFlowContextValue ctx, Microsoft.UI.Xaml.Controls.Canvas? canvas, MiniMapProjection.Frame frame, PointerRoutedEventArgs args)
    {
        Size pane = ctx.PaneSize;
        if (canvas is null || pane.Width <= 0 || pane.Height <= 0)
        {
            return;
        }

        Point p = args.GetCurrentPoint(canvas).Position;
        (double wx, double wy) = MiniMapProjection.MiniToWorld(frame, p.X, p.Y);
        ReactorFlowViewport next = MiniMapProjection.CenterOn(ctx.Viewport, pane, wx, wy);
        ReactorFlowViewport cur = ctx.Viewport;
        if (Math.Abs(next.X - cur.X) < 0.5 && Math.Abs(next.Y - cur.Y) < 0.5)
        {
            return;
        }

        ctx.SetViewport(next);
        args.Handled = true;
    }

    internal static (HorizontalAlignment H, VerticalAlignment V) CornerAlign(ReactorFlowCorner corner) => corner switch
    {
        ReactorFlowCorner.TopLeft => (HorizontalAlignment.Left, VerticalAlignment.Top),
        ReactorFlowCorner.TopRight => (HorizontalAlignment.Right, VerticalAlignment.Top),
        ReactorFlowCorner.BottomLeft => (HorizontalAlignment.Left, VerticalAlignment.Bottom),
        _ => (HorizontalAlignment.Right, VerticalAlignment.Bottom),
    };
}

internal sealed record ReactorFlowControlsProps(
    ReactorFlowCorner Corner = ReactorFlowCorner.BottomLeft,
    bool ShowZoom = true,
    bool ShowFitView = true,
    bool ShowInteractive = true,
    double Margin = 16,
    IReadOnlyList<Element>? ExtraButtons = null);

/// <summary>
/// Opt-in zoom / fit-view controls anchored to a corner. Issues viewport commands published on
/// <see cref="ReactorFlowContext"/>. Simply omit this child to have no controls. Append custom
/// actions with <see cref="ReactorFlowControlsProps.ExtraButtons"/> — build them via
/// <see cref="ReactorFlow.ControlButton"/> so they match the built-in styling.
/// </summary>
internal sealed class ReactorFlowControls : Component<ReactorFlowControlsProps>
{
    // Shared themed chrome so built-in and custom control buttons look identical. Padding is zeroed
    // via .Set because the default Button padding is asymmetric and off-centers a small icon button;
    // the content is an icon Element so glyphs render as crisp Fluent icons rather than raw text.
    // Opacity is state-driven (0.5 idle, 0.75 hovered) — hover is tracked declaratively by the
    // owning ReactorFlowControlButton component, not by mutating the control.
    internal static Element ControlButtonVisual(
        ReactorFlowTheme theme,
        Element content,
        string name,
        Action onClick,
        bool hovered,
        Action<bool> onHoverChange)
        => Button(content, onClick)
            .AutomationName(name)
            .Width(34)
            .Height(34)
            .Opacity(hovered ? 0.75 : 0.5)
            .Background(new SolidColorBrush(theme.Surface))
            .Foreground(new SolidColorBrush(theme.Text))
            .WithBorder(new SolidColorBrush(theme.SurfaceStroke), 1)
            .OnPointerEntered((_, _) => onHoverChange(true))
            .OnPointerExited((_, _) => onHoverChange(false))
            .Set(b =>
            {
                b.Padding = new Microsoft.UI.Xaml.Thickness(0);
                b.CornerRadius = new Microsoft.UI.Xaml.CornerRadius(0);
            });

    public override Element Render()
    {
        ReactorFlowContextValue ctx = UseContext(ReactorFlowContext.Current);

        Element Btn(string glyph, string name, Action onClick)
            => Component<ReactorFlowControlButton, ReactorFlowControlButtonProps>(
                    new ReactorFlowControlButtonProps(Icon(FontIcon(glyph, fontSize: 15)), name, onClick))
                .WithKey($"rf-ctl-{name}");

        var buttons = new List<Element>();
        if (Props.ShowZoom)
        {
            buttons.Add(Btn("\uE710", "Zoom in", ctx.ZoomIn));   // Fluent: Add
            buttons.Add(Btn("\uE738", "Zoom out", ctx.ZoomOut)); // Fluent: Remove
        }

        if (Props.ShowFitView)
        {
            buttons.Add(Btn("\uE740", "Fit view", ctx.FitView)); // Fluent: FullScreen
        }

        if (Props.ShowInteractive && ctx.SetInteractive is { } setInteractive)
        {
            // React Flow's Controls interactivity lock: freezes / unfreezes all pointer interaction.
            // Open padlock (Fluent: Unlock) while interactive — click to lock; closed padlock
            // (Fluent: Lock) while locked — click to unlock.
            buttons.Add(Btn(
                ctx.Interactive ? "\uE785" : "\uE72E",
                ctx.Interactive ? "Lock interactivity" : "Unlock interactivity",
                () => setInteractive(!ctx.Interactive)));
        }

        if (Props.ExtraButtons is { Count: > 0 })
        {
            buttons.AddRange(Props.ExtraButtons);
        }

        (HorizontalAlignment h, VerticalAlignment v) = ReactorFlowMiniMap.CornerAlign(Props.Corner);
        return VStack(0, buttons.ToArray())
            .HAlign(h)
            .VAlign(v)
            .Margin(Props.Margin)
            .WithKey("rf-controls");
    }
}

internal sealed record ReactorFlowControlButtonProps(Element Icon, string Name, Action OnClick);

/// <summary>
/// A single themed control button matching the built-in zoom / fit-view buttons, for custom actions
/// appended to <see cref="ReactorFlow.Controls"/>. Reads the flow theme from context so its surface,
/// text and border track the active <see cref="ReactorFlowColorMode"/>.
/// </summary>
internal sealed class ReactorFlowControlButton : Component<ReactorFlowControlButtonProps>
{
    public override Element Render()
    {
        ReactorFlowContextValue ctx = UseContext(ReactorFlowContext.Current);
        (bool hovered, Action<bool> setHovered) = UseState(false);
        return ReactorFlowControls.ControlButtonVisual(
            ctx.Theme, Props.Icon, Props.Name, Props.OnClick, hovered, setHovered);
    }
}

internal sealed record ReactorFlowPanelProps(
    ReactorFlowCorner Corner,
    Element Content,
    double Margin = 16);

/// <summary>
/// Opt-in free-form overlay pinned to a corner (React Flow's <c>&lt;Panel&gt;</c>). The content
/// stays in screen space and does not pan or zoom.
/// </summary>
internal sealed class ReactorFlowPanel : Component<ReactorFlowPanelProps>
{
    public override Element Render()
    {
        (HorizontalAlignment h, VerticalAlignment v) = ReactorFlowMiniMap.CornerAlign(Props.Corner);
        return Props.Content
            .HAlign(h)
            .VAlign(v)
            .Margin(Props.Margin)
            .WithKey("rf-panel");
    }
}

internal sealed record ReactorFlowHandleProps(
    ReactorFlowPosition Position,
    double Size = 10,
    Color? Color = null);

/// <summary>
/// A themed connection-handle dot for authoring custom node content (React Flow's
/// <c>&lt;Handle&gt;</c>). Anchors itself to the given side of its parent. It is a visual marker;
/// edge routing and interactive connect are driven by the node's declared
/// <see cref="ReactorFlowPort"/> list.
/// </summary>
internal sealed class ReactorFlowHandle : Component<ReactorFlowHandleProps>
{
    public override Element Render()
    {
        ReactorFlowContextValue ctx = UseContext(ReactorFlowContext.Current);
        Color color = Props.Color ?? ctx.Theme.Accent;
        (HorizontalAlignment h, VerticalAlignment v) = Anchor(Props.Position);
        return Ellipse()
            .Width(Props.Size)
            .Height(Props.Size)
            .Fill(new SolidColorBrush(color))
            .WithBorder(new SolidColorBrush(ctx.Theme.Surface), 2)
            .HAlign(h)
            .VAlign(v);
    }

    private static (HorizontalAlignment H, VerticalAlignment V) Anchor(ReactorFlowPosition position) => position switch
    {
        ReactorFlowPosition.Top => (HorizontalAlignment.Center, VerticalAlignment.Top),
        ReactorFlowPosition.Bottom => (HorizontalAlignment.Center, VerticalAlignment.Bottom),
        ReactorFlowPosition.Left => (HorizontalAlignment.Left, VerticalAlignment.Center),
        _ => (HorizontalAlignment.Right, VerticalAlignment.Center),
    };
}

internal sealed record ReactorFlowNodeResizerProps(
    string NodeId,
    double Width,
    double Height,
    double X,
    double Y,
    bool Selected,
    double MinWidth,
    double MinHeight,
    Color? Color,
    bool VisibleWhenSelectedOnly);

/// <summary>
/// Corner resize handles for a node (React Flow's <c>&lt;NodeResizer&gt;</c>). Reads the live zoom
/// and node-change dispatch from <see cref="ReactorFlowContext"/>; dragging a handle reports
/// dimension (and top/left position) changes through <see cref="ReactorFlowContextValue.ReportNodesChange"/>.
/// </summary>
internal sealed class ReactorFlowNodeResizer : Component<ReactorFlowNodeResizerProps>
{
    private enum Corner
    {
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight,
    }

    public override Element Render()
    {
        ReactorFlowContextValue ctx = UseContext(ReactorFlowContext.Current);
        var dragRef = UseRef<(Corner Corner, Point Start, double X, double Y, double W, double H)?>(null);

        if (Props.VisibleWhenSelectedOnly && !Props.Selected)
        {
            return Canvas().WithKey("rf-resizer");
        }

        Color color = Props.Color ?? ctx.Theme.Accent;
        const double s = 10;

        Element Handle(Corner corner, double hx, double hy) => Rectangle()
            .Width(s)
            .Height(s)
            .Fill(new SolidColorBrush(color))
            .WithBorder(new SolidColorBrush(ctx.Theme.Surface), 2)
            .CornerRadius(2)
            .Canvas(hx - (s / 2), hy - (s / 2))
            .OnPointerPressed((sender, args) =>
            {
                dragRef.Current = (corner, args.GetCurrentPoint(null).Position, Props.X, Props.Y, Props.Width, Props.Height);
                (sender as UIElement)?.CapturePointer(args.Pointer);
                args.Handled = true;
            })
            .OnPointerMoved((sender, args) =>
            {
                if (dragRef.Current is not { } d)
                {
                    return;
                }

                double zoom = ctx.Viewport.Zoom <= 0 ? 1 : ctx.Viewport.Zoom;
                Point now = args.GetCurrentPoint(null).Position;
                double dx = (now.X - d.Start.X) / zoom;
                double dy = (now.Y - d.Start.Y) / zoom;
                double nx = d.X, ny = d.Y, nw = d.W, nh = d.H;

                switch (d.Corner)
                {
                    case Corner.TopLeft:
                        nx = d.X + dx;
                        ny = d.Y + dy;
                        nw = d.W - dx;
                        nh = d.H - dy;
                        break;
                    case Corner.TopRight:
                        ny = d.Y + dy;
                        nw = d.W + dx;
                        nh = d.H - dy;
                        break;
                    case Corner.BottomLeft:
                        nx = d.X + dx;
                        nw = d.W - dx;
                        nh = d.H + dy;
                        break;
                    default:
                        nw = d.W + dx;
                        nh = d.H + dy;
                        break;
                }

                if (nw < Props.MinWidth)
                {
                    if (d.Corner is Corner.TopLeft or Corner.BottomLeft)
                    {
                        nx = d.X + (d.W - Props.MinWidth);
                    }

                    nw = Props.MinWidth;
                }

                if (nh < Props.MinHeight)
                {
                    if (d.Corner is Corner.TopLeft or Corner.TopRight)
                    {
                        ny = d.Y + (d.H - Props.MinHeight);
                    }

                    nh = Props.MinHeight;
                }

                var changes = new List<ReactorFlowNodeChange>
                {
                    new ReactorFlowNodeDimensionsChange(Props.NodeId, nw, nh),
                };
                if (nx != d.X || ny != d.Y)
                {
                    changes.Add(new ReactorFlowNodePositionChange(Props.NodeId, nx, ny, Dragging: true));
                }

                ctx.ReportNodesChange(changes);
                args.Handled = true;
            })
            .OnPointerReleased((sender, args) =>
            {
                if (dragRef.Current is null)
                {
                    return;
                }

                dragRef.Current = null;
                (sender as UIElement)?.ReleasePointerCapture(args.Pointer);
                args.Handled = true;
            });

        return Canvas(
                Handle(Corner.TopLeft, 0, 0),
                Handle(Corner.TopRight, Props.Width, 0),
                Handle(Corner.BottomLeft, 0, Props.Height),
                Handle(Corner.BottomRight, Props.Width, Props.Height))
            .Width(Props.Width)
            .Height(Props.Height)
            .WithKey("rf-resizer");
    }
}
