using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml;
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

internal sealed record ReactorFlowMiniMapProps(
    ReactorFlowCorner Corner = ReactorFlowCorner.BottomRight,
    double Width = 200,
    double Margin = 16);

/// <summary>
/// Opt-in mini-map overview anchored to a corner. Reads the live node positions, viewport and
/// theme from <see cref="ReactorFlowContext"/>.
/// </summary>
internal sealed class ReactorFlowMiniMap : Component<ReactorFlowMiniMapProps>
{
    public override Element Render()
    {
        ReactorFlowContextValue ctx = UseContext(ReactorFlowContext.Current);
        ReactorFlowTheme theme = ctx.Theme;

        double minX = 0, minY = 0, maxX = 400, maxY = 300;
        foreach (ReactorFlowNode n in ctx.Nodes)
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

        double contentW = Math.Max(1, maxX - minX);
        double contentH = Math.Max(1, maxY - minY);
        double frameW = Props.Width;
        double frameH = Math.Clamp(frameW * contentH / contentW, 90, 160);
        double scale = Math.Min(frameW / contentW, frameH / contentH);
        double offX = (frameW - (contentW * scale)) / 2;
        double offY = (frameH - (contentH * scale)) / 2;

        var children = new List<Element>
        {
            Rectangle()
                .Width(frameW)
                .Height(frameH)
                .Fill(new SolidColorBrush(Color.FromArgb(230, theme.Surface.R, theme.Surface.G, theme.Surface.B)))
                .WithBorder(new SolidColorBrush(theme.SurfaceStroke), 1)
                .CornerRadius(10),
        };

        foreach (ReactorFlowNode n in ctx.Nodes)
        {
            if (n.Hidden)
            {
                continue;
            }

            children.Add(Rectangle()
                .Width(Math.Max(4, n.Width * scale))
                .Height(Math.Max(4, n.Height * scale))
                .Fill(new SolidColorBrush(theme.Subtle))
                .CornerRadius(2)
                .Canvas(offX + ((n.X - minX) * scale), offY + ((n.Y - minY) * scale)));
        }

        Size pane = ctx.PaneSize;
        ReactorFlowViewport vp = ctx.Viewport;
        if (pane.Width > 0 && pane.Height > 0 && vp.Zoom > 0)
        {
            double viewW = pane.Width / vp.Zoom;
            double viewH = pane.Height / vp.Zoom;
            double viewX = -vp.X / vp.Zoom;
            double viewY = -vp.Y / vp.Zoom;
            children.Add(Rectangle()
                .Width(Math.Max(6, viewW * scale))
                .Height(Math.Max(6, viewH * scale))
                .Fill(new SolidColorBrush(theme.MiniViewport))
                .WithBorder(new SolidColorBrush(theme.Accent), 1)
                .CornerRadius(4)
                .Canvas(offX + ((viewX - minX) * scale), offY + ((viewY - minY) * scale)));
        }

        (HorizontalAlignment h, VerticalAlignment v) = CornerAlign(Props.Corner);
        return Canvas(children.ToArray())
            .Width(frameW)
            .Height(frameH)
            .HAlign(h)
            .VAlign(v)
            .Margin(Props.Margin)
            .WithKey("rf-minimap");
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
    double Margin = 16);

/// <summary>
/// Opt-in zoom / fit-view controls anchored to a corner. Issues viewport commands published on
/// <see cref="ReactorFlowContext"/>. Simply omit this child to have no controls.
/// </summary>
internal sealed class ReactorFlowControls : Component<ReactorFlowControlsProps>
{
    public override Element Render()
    {
        ReactorFlowContextValue ctx = UseContext(ReactorFlowContext.Current);
        ReactorFlowTheme theme = ctx.Theme;

        Element Btn(string glyph, string name, Action onClick)
            => Button(glyph, onClick)
                .AutomationName(name)
                .Width(36)
                .Height(36)
                .Background(new SolidColorBrush(theme.Surface))
                .Foreground(new SolidColorBrush(theme.Text))
                .WithBorder(new SolidColorBrush(theme.SurfaceStroke), 1)
                .CornerRadius(8);

        var buttons = new List<Element>();
        if (Props.ShowZoom)
        {
            buttons.Add(Btn("+", "Zoom in", ctx.ZoomIn));
            buttons.Add(Btn("\u2212", "Zoom out", ctx.ZoomOut));
        }

        if (Props.ShowFitView)
        {
            buttons.Add(Btn("\u2922", "Fit view", ctx.FitView));
        }

        (HorizontalAlignment h, VerticalAlignment v) = ReactorFlowMiniMap.CornerAlign(Props.Corner);
        return VStack(6, buttons.ToArray())
            .HAlign(h)
            .VAlign(v)
            .Margin(Props.Margin)
            .WithKey("rf-controls");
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
