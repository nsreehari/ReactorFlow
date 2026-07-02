using System;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;
using static Microsoft.UI.Reactor.Factories;

namespace Reactor.Community.ReactorFlow;

internal sealed record ReactorFlowEdgeViewProps(
    double Sx,
    double Sy,
    ReactorFlowPosition SourceSide,
    double Tx,
    double Ty,
    ReactorFlowPosition TargetSide,
    ReactorFlowEdgeKind Kind,
    double CornerRadius,
    Color Color,
    double Width,
    bool Animated,
    string? Label,
    Color Text,
    Color Surface,
    Color SurfaceStroke,
    ReactorFlowEdgeMarker MarkerStart = ReactorFlowEdgeMarker.None,
    ReactorFlowEdgeMarker MarkerEnd = ReactorFlowEdgeMarker.None,
    bool Selected = false,
    Color SelectedColor = default,
    Action? OnPressed = null,
    Action? OnDoubleTapped = null);

/// <summary>
/// Draws a single edge as native vector geometry (React Flow's edge-path model): a bezier, step,
/// smooth-step or straight <see cref="PathGeometry"/> plus an arrow head and optional label. Owns
/// its own marching-ants dash animation when <see cref="ReactorFlowEdgeViewProps.Animated"/> is
/// set, so only the animated edge re-renders on each tick — not the whole surface. There is no
/// dependency on any external connector library; ReactorFlow owns its edges the way React Flow does.
/// </summary>
internal sealed class ReactorFlowEdgeView : Component<ReactorFlowEdgeViewProps>
{
    public override Element Render()
    {
        (double dashPhase, Action<Func<double, double>> advance) = UseReducer(0.0);

        UseEffect(
            () =>
            {
                if (!Props.Animated)
                {
                    return () => { };
                }

                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
                timer.Tick += (_, _) => advance(p => p - 0.7);
                timer.Start();
                return () => timer.Stop();
            },
            Props.Animated);

        var start = new Point(Props.Sx, Props.Sy);
        var end = new Point(Props.Tx, Props.Ty);
        ReactorFlowEdgeGeometry.Built built = ReactorFlowEdgeGeometry.Build(
            Props.Kind, start, Props.SourceSide, end, Props.TargetSide, Props.CornerRadius);

        Color strokeColor = Props.Selected ? Props.SelectedColor : Props.Color;
        double strokeWidth = Props.Selected ? Props.Width + 1 : Props.Width;
        var brush = new SolidColorBrush(strokeColor);

        var children = new List<Element>();

        // A transparent, wider hit path makes the thin edge easy to click (React Flow's
        // interaction path). It needs its own geometry — a geometry attaches to one path only.
        if (Props.OnPressed is not null || Props.OnDoubleTapped is not null)
        {
            ReactorFlowEdgeGeometry.Built hit = ReactorFlowEdgeGeometry.Build(
                Props.Kind, start, Props.SourceSide, end, Props.TargetSide, Props.CornerRadius);
            Element hitPath = (Path2D() with { Data = hit.Geometry })
                .Stroke(new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)))
                .StrokeThickness(Math.Max(12, Props.Width + 12))
                .StrokeLineJoin(PenLineJoin.Round);

            if (Props.OnPressed is not null)
            {
                hitPath = hitPath.OnPointerPressed((_, args) =>
                {
                    Props.OnPressed();
                    args.Handled = true;
                });
            }

            if (Props.OnDoubleTapped is not null)
            {
                hitPath = hitPath.OnDoubleTapped((_, args) =>
                {
                    Props.OnDoubleTapped();
                    args.Handled = true;
                });
            }

            children.Add(hitPath);
        }

        var path = (Path2D() with { Data = built.Geometry })
            .Stroke(brush)
            .StrokeThickness(strokeWidth)
            .StrokeLineJoin(PenLineJoin.Round);

        if (Props.Animated)
        {
            path = path.StrokeDashArray(4, 3).StrokeDashOffset(dashPhase);
        }

        children.Add(path);

        Element? endMarker = BuildMarker(built.Tip, built.EndDir, Props.MarkerEnd, strokeColor, Props.Width);
        if (endMarker is not null)
        {
            children.Add(endMarker);
        }

        (double sdx, double sdy) = ReactorFlowEdgeGeometry.Dir(Props.SourceSide);
        Element? startMarker = BuildMarker(start, (-sdx, -sdy), Props.MarkerStart, strokeColor, Props.Width);
        if (startMarker is not null)
        {
            children.Add(startMarker);
        }

        if (!string.IsNullOrEmpty(Props.Label))
        {
            children.Add(Border(
                    TextBlock(Props.Label)
                        .FontSize(10)
                        .Foreground(new SolidColorBrush(Props.Text))
                        .Margin(5, 1))
                .Background(new SolidColorBrush(Props.Surface))
                .WithBorder(new SolidColorBrush(Props.SurfaceStroke), 1)
                .CornerRadius(5)
                .Canvas(built.Mid.X + 6, built.Mid.Y - 9));
        }

        return Canvas(children.ToArray());
    }

    private static Element? BuildMarker(Point at, (double X, double Y) dir, ReactorFlowEdgeMarker marker, Color color, double width) => marker switch
    {
        ReactorFlowEdgeMarker.Arrow => BuildArrow(at, dir, color, width, closed: false),
        ReactorFlowEdgeMarker.ArrowClosed => BuildArrow(at, dir, color, width, closed: true),
        ReactorFlowEdgeMarker.Dot => BuildDot(at, color, width),
        _ => null,
    };

    private static Element BuildDot(Point at, Color color, double width)
    {
        double d = Math.Max(6, width * 3);
        return Ellipse()
            .Width(d)
            .Height(d)
            .Fill(new SolidColorBrush(color))
            .Canvas(at.X - (d / 2), at.Y - (d / 2));
    }

    private static Element BuildArrow(Point tip, (double X, double Y) dir, Color color, double width, bool closed = true)
    {
        double len = Math.Max(9, width * 3.2);
        double half = len * 0.46;
        (double dx, double dy) = ReactorFlowEdgeGeometry.Normalize(dir);
        var back = new Point(tip.X - (dx * len), tip.Y - (dy * len));
        var left = new Point(back.X + (-dy * half), back.Y + (dx * half));
        var right = new Point(back.X - (-dy * half), back.Y - (dx * half));

        if (!closed)
        {
            var open = new PathFigure { StartPoint = left, IsClosed = false, IsFilled = false };
            open.Segments.Add(new LineSegment { Point = tip });
            open.Segments.Add(new LineSegment { Point = right });
            var openGeo = new PathGeometry();
            openGeo.Figures.Add(open);
            return (Path2D() with { Data = openGeo })
                .Stroke(new SolidColorBrush(color))
                .StrokeThickness(Math.Max(1, width))
                .StrokeLineJoin(PenLineJoin.Round);
        }

        var figure = new PathFigure { StartPoint = tip, IsClosed = true, IsFilled = true };
        figure.Segments.Add(new LineSegment { Point = left });
        figure.Segments.Add(new LineSegment { Point = right });
        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);

        return (Path2D() with { Data = geometry }).Fill(new SolidColorBrush(color));
    }
}

/// <summary>
/// Pure edge-path geometry, the WinUI counterpart of React Flow's <c>getBezierPath</c> /
/// <c>getSmoothStepPath</c> / <c>getStraightPath</c> helpers. Produces a fresh
/// <see cref="Geometry"/> per call (a geometry may attach to only one path).
/// </summary>
internal static class ReactorFlowEdgeGeometry
{
    internal readonly record struct Built(Geometry Geometry, Point Mid, Point Tip, (double X, double Y) EndDir);

    internal static Built Build(
        ReactorFlowEdgeKind kind,
        Point s,
        ReactorFlowPosition sourceSide,
        Point t,
        ReactorFlowPosition targetSide,
        double corner)
        => kind switch
        {
            ReactorFlowEdgeKind.Straight => Straight(s, t),
            ReactorFlowEdgeKind.Step => Orthogonal(s, sourceSide, t, targetSide, 0),
            ReactorFlowEdgeKind.SmoothStep => Orthogonal(s, sourceSide, t, targetSide, corner > 0 ? corner : 16),
            _ => Bezier(s, sourceSide, t, targetSide),
        };

    internal static (double X, double Y) Dir(ReactorFlowPosition position) => position switch
    {
        ReactorFlowPosition.Top => (0, -1),
        ReactorFlowPosition.Bottom => (0, 1),
        ReactorFlowPosition.Left => (-1, 0),
        _ => (1, 0),
    };

    internal static (double X, double Y) Normalize((double X, double Y) v)
    {
        double len = Math.Sqrt((v.X * v.X) + (v.Y * v.Y));
        return len < 1e-6 ? (1, 0) : (v.X / len, v.Y / len);
    }

    private static Built Straight(Point s, Point t)
    {
        var figure = new PathFigure { StartPoint = s, IsClosed = false, IsFilled = false };
        figure.Segments.Add(new LineSegment { Point = t });
        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        var mid = new Point((s.X + t.X) / 2, (s.Y + t.Y) / 2);
        return new Built(geometry, mid, t, Normalize((t.X - s.X, t.Y - s.Y)));
    }

    private static Built Bezier(Point s, ReactorFlowPosition ss, Point t, ReactorFlowPosition ts)
    {
        double dist = Math.Sqrt(Math.Pow(t.X - s.X, 2) + Math.Pow(t.Y - s.Y, 2));
        double off = Math.Max(40, dist * 0.4);
        (double sdx, double sdy) = Dir(ss);
        (double tdx, double tdy) = Dir(ts);
        var c1 = new Point(s.X + (sdx * off), s.Y + (sdy * off));
        var c2 = new Point(t.X + (tdx * off), t.Y + (tdy * off));

        var figure = new PathFigure { StartPoint = s, IsClosed = false, IsFilled = false };
        figure.Segments.Add(new BezierSegment { Point1 = c1, Point2 = c2, Point3 = t });
        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);

        Point mid = CubicPoint(s, c1, c2, t, 0.5);
        (double X, double Y) endDir = Normalize((t.X - c2.X, t.Y - c2.Y));
        return new Built(geometry, mid, t, endDir);
    }

    private static Built Orthogonal(Point s, ReactorFlowPosition ss, Point t, ReactorFlowPosition ts, double radius)
    {
        (double sdx, double sdy) = Dir(ss);
        (double tdx, double tdy) = Dir(ts);
        double lead = Math.Max(18, radius + 8);
        var sOut = new Point(s.X + (sdx * lead), s.Y + (sdy * lead));
        var tIn = new Point(t.X + (tdx * lead), t.Y + (tdy * lead));

        bool sHorizontal = ss is ReactorFlowPosition.Left or ReactorFlowPosition.Right;
        bool tHorizontal = ts is ReactorFlowPosition.Left or ReactorFlowPosition.Right;

        var points = new List<Point> { s, sOut };
        if (sHorizontal && tHorizontal)
        {
            double mx = (sOut.X + tIn.X) / 2;
            points.Add(new Point(mx, sOut.Y));
            points.Add(new Point(mx, tIn.Y));
        }
        else if (!sHorizontal && !tHorizontal)
        {
            double my = (sOut.Y + tIn.Y) / 2;
            points.Add(new Point(sOut.X, my));
            points.Add(new Point(tIn.X, my));
        }
        else if (sHorizontal)
        {
            points.Add(new Point(tIn.X, sOut.Y));
        }
        else
        {
            points.Add(new Point(sOut.X, tIn.Y));
        }

        points.Add(tIn);
        points.Add(t);

        var deduped = new List<Point> { points[0] };
        foreach (Point p in points.Skip(1))
        {
            Point last = deduped[^1];
            if (Math.Abs(p.X - last.X) > 0.01 || Math.Abs(p.Y - last.Y) > 0.01)
            {
                deduped.Add(p);
            }
        }

        PathGeometry geometry = radius > 0 ? RoundedFigure(deduped, radius) : PolylineFigure(deduped);
        Point mid = deduped[deduped.Count / 2];
        return new Built(geometry, mid, t, (-tdx, -tdy));
    }

    private static PathGeometry PolylineFigure(List<Point> points)
    {
        var figure = new PathFigure { StartPoint = points[0], IsClosed = false, IsFilled = false };
        for (int i = 1; i < points.Count; i++)
        {
            figure.Segments.Add(new LineSegment { Point = points[i] });
        }

        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        return geometry;
    }

    private static PathGeometry RoundedFigure(List<Point> points, double radius)
    {
        var figure = new PathFigure { StartPoint = points[0], IsClosed = false, IsFilled = false };
        for (int i = 1; i < points.Count - 1; i++)
        {
            Point prev = points[i - 1];
            Point cur = points[i];
            Point next = points[i + 1];
            (double inX, double inY) = Normalize((cur.X - prev.X, cur.Y - prev.Y));
            (double outX, double outY) = Normalize((next.X - cur.X, next.Y - cur.Y));
            double r = Math.Min(radius, Math.Min(Distance(prev, cur), Distance(cur, next)) / 2);
            var p1 = new Point(cur.X - (inX * r), cur.Y - (inY * r));
            var p2 = new Point(cur.X + (outX * r), cur.Y + (outY * r));
            figure.Segments.Add(new LineSegment { Point = p1 });
            figure.Segments.Add(new QuadraticBezierSegment { Point1 = cur, Point2 = p2 });
        }

        figure.Segments.Add(new LineSegment { Point = points[^1] });
        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        return geometry;
    }

    private static double Distance(Point a, Point b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));

    private static Point CubicPoint(Point p0, Point p1, Point p2, Point p3, double u)
    {
        double v = 1 - u;
        double b0 = v * v * v;
        double b1 = 3 * v * v * u;
        double b2 = 3 * v * u * u;
        double b3 = u * u * u;
        return new Point(
            (b0 * p0.X) + (b1 * p1.X) + (b2 * p2.X) + (b3 * p3.X),
            (b0 * p0.Y) + (b1 * p1.Y) + (b2 * p2.Y) + (b3 * p3.Y));
    }
}
