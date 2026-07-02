using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;

namespace Reactor.Community.ReactorFlow;

/// <summary>
/// Side of a node a handle/port attaches to. Mirrors React Flow's <c>Position</c>.
/// </summary>
public enum ReactorFlowPosition
{
    /// <summary>The top edge of the node.</summary>
    Top,

    /// <summary>The right edge of the node.</summary>
    Right,

    /// <summary>The bottom edge of the node.</summary>
    Bottom,

    /// <summary>The left edge of the node.</summary>
    Left,
}

/// <summary>A corner a screen-space overlay (mini-map, controls, panel) anchors to.</summary>
public enum ReactorFlowCorner
{
    /// <summary>Top-left corner.</summary>
    TopLeft,

    /// <summary>Top-right corner.</summary>
    TopRight,

    /// <summary>Bottom-left corner.</summary>
    BottomLeft,

    /// <summary>Bottom-right corner.</summary>
    BottomRight,
}

/// <summary>Routing style for an edge, mapped onto a Reactor.Community.LeaderLine path.</summary>
public enum ReactorFlowEdgeKind
{
    /// <summary>The default smooth (fluid) curve.</summary>
    Default,

    /// <summary>A single straight segment.</summary>
    Straight,

    /// <summary>Right-angle (orthogonal) segments.</summary>
    Step,

    /// <summary>Right-angle segments with rounded corners.</summary>
    SmoothStep,

    /// <summary>A simple bezier curve.</summary>
    SimpleBezier,
}

/// <summary>
/// Marker drawn at an edge endpoint — React Flow's <c>MarkerType</c>. <see cref="Arrow"/> is an
/// open V, <see cref="ArrowClosed"/> a filled triangle and <see cref="Dot"/> a filled circle.
/// </summary>
public enum ReactorFlowEdgeMarker
{
    /// <summary>No marker.</summary>
    None,

    /// <summary>An open arrow head drawn as two strokes.</summary>
    Arrow,

    /// <summary>A filled triangular arrow head.</summary>
    ArrowClosed,

    /// <summary>A filled circle.</summary>
    Dot,
}

/// <summary>
/// How a <see cref="ReactorFlow"/> surface picks its light/dark palette — React Flow's
/// <c>colorMode</c>. <see cref="System"/> follows the active Reactor theme; <see cref="Light"/> and
/// <see cref="Dark"/> force a palette regardless of the system theme.
/// </summary>
public enum ReactorFlowColorMode
{
    /// <summary>Follow the active Reactor light/dark theme (the default).</summary>
    System,

    /// <summary>Always use the light palette.</summary>
    Light,

    /// <summary>Always use the dark palette.</summary>
    Dark,
}

/// <summary>
/// The pan/zoom state of the surface, mirroring React Flow's <c>Viewport</c>.
/// <paramref name="X"/>/<paramref name="Y"/> are the pane translation in screen pixels and
/// <paramref name="Zoom"/> is the scale factor. The world transform is
/// <c>translate(X, Y) scale(Zoom)</c>.
/// </summary>
public sealed record ReactorFlowViewport(double X = 0, double Y = 0, double Zoom = 1);

/// <summary>
/// A declared connection from one port to another node's port. Attach these to a
/// <see cref="ReactorFlowPort.Links"/> list to describe graph topology on the ports themselves,
/// then let <see cref="ReactorFlow.DeriveEdges"/> turn them into edges instead of maintaining a
/// separate edge list. <paramref name="Target"/> is the destination node id and
/// <paramref name="TargetPort"/> its port id; <paramref name="Label"/> and
/// <paramref name="Animated"/> flow onto the derived <see cref="ReactorFlowEdge"/>.
/// </summary>
public sealed record ReactorFlowPortLink(
    string Target,
    string TargetPort,
    string? Label = null,
    bool Animated = false);

/// <summary>
/// A connection handle on a node. Declarative only: <paramref name="Position"/> plus
/// <paramref name="Alignment"/> (0..1 along that side) fixes where the handle sits, so no
/// live measurement is needed to route edges or start connections. Optionally declare outgoing
/// <paramref name="Links"/> so <see cref="ReactorFlow.DeriveEdges"/> can build the edge list from
/// node topology. <paramref name="Type"/> selects a custom renderer from
/// <see cref="ReactorFlowProps.PortTypes"/>; when it resolves, that content is drawn centered on the
/// handle's anchor point instead of the default dot (edges still anchor to the same point).
/// </summary>
public sealed record ReactorFlowPort(
    string Id,
    ReactorFlowPosition Position,
    double Alignment = 0.5,
    bool Hidden = false,
    bool Connectable = true,
    object? Data = null,
    IReadOnlyList<ReactorFlowPortLink>? Links = null,
    string Type = "default");

/// <summary>
/// A graph node as a pure data record. Visual content is produced by a renderer looked up
/// from <see cref="ReactorFlowProps.NodeTypes"/> by <paramref name="Type"/>; the node itself
/// carries only layout and behavior data. Set <paramref name="ParentId"/> to nest the node inside
/// another (a sub-flow / group): its <paramref name="X"/>/<paramref name="Y"/> are then interpreted
/// relative to the parent, and moving the parent moves the child with it.
/// </summary>
public sealed record ReactorFlowNode(
    string Id,
    double X,
    double Y,
    double Width,
    double Height,
    string Type = "default",
    object? Data = null,
    IReadOnlyList<ReactorFlowPort>? Ports = null,
    bool Hidden = false,
    bool Draggable = true,
    bool Selectable = true,
    string? ParentId = null);

/// <summary>
/// Context handed to a node renderer (React Flow's <c>NodeProps</c> analogue). Exposes the
/// node data plus the live interaction state the surface owns.
/// </summary>
public sealed record ReactorFlowNodeContext(ReactorFlowNode Node, bool Selected, bool Dragging)
{
    /// <summary>The node's id.</summary>
    public string Id => Node.Id;

    /// <summary>The node's opaque payload.</summary>
    public object? Data => Node.Data;

    /// <summary>The node's declared width.</summary>
    public double Width => Node.Width;

    /// <summary>The node's declared height.</summary>
    public double Height => Node.Height;
}

/// <summary>
/// Context handed to a custom port renderer registered in <see cref="ReactorFlowProps.PortTypes"/>
/// by <see cref="ReactorFlowPort.Type"/>. Carries the owning <paramref name="Node"/> and
/// <paramref name="Port"/>, the <paramref name="Side"/> the handle sits on, and the handle's
/// node-local anchor (<paramref name="LocalX"/>, <paramref name="LocalY"/>) — the exact point edges
/// connect to. The returned element is drawn centered on that anchor, so custom chip content and the
/// edge endpoint always coincide. <paramref name="Connectable"/> is true when the surface will start
/// a connection from a pointer press on the content (port is connectable and an
/// <see cref="ReactorFlowProps.OnConnect"/> handler is wired).
/// </summary>
public sealed record ReactorFlowPortContext(
    ReactorFlowNode Node,
    ReactorFlowPort Port,
    ReactorFlowPosition Side,
    double LocalX,
    double LocalY,
    bool Connectable)
{
    /// <summary>The port's id.</summary>
    public string Id => Port.Id;

    /// <summary>The port's opaque payload.</summary>
    public object? Data => Port.Data;
}

/// <summary>A directed edge between two nodes (optionally between specific ports).</summary>
public sealed record ReactorFlowEdge(
    string Id,
    string Source,
    string Target,
    string? SourcePort = null,
    string? TargetPort = null,
    ReactorFlowEdgeKind Kind = ReactorFlowEdgeKind.Default,
    string? Label = null,
    bool Animated = false,
    bool Hidden = false,
    bool Selectable = true,
    Color? Color = null,
    double StrokeWidth = 2,
    double CornerRadius = 0,
    object? Data = null,
    ReactorFlowEdgeMarker MarkerStart = ReactorFlowEdgeMarker.None,
    ReactorFlowEdgeMarker MarkerEnd = ReactorFlowEdgeMarker.Arrow,
    string Type = "default");

/// <summary>
/// Context handed to a custom edge renderer registered in <see cref="ReactorFlowProps.EdgeTypes"/>
/// (React Flow's <c>EdgeProps</c> analogue). Carries the edge data plus the already-resolved source
/// and target anchor points in world coordinates, so a renderer can draw a path (typically via
/// <see cref="ReactorFlow.BaseEdge"/>) and place labels without re-deriving geometry.
/// </summary>
public sealed record ReactorFlowEdgeContext(
    ReactorFlowEdge Edge,
    double SourceX,
    double SourceY,
    ReactorFlowPosition SourceSide,
    double TargetX,
    double TargetY,
    ReactorFlowPosition TargetSide,
    bool Selected,
    ReactorFlowTheme Theme)
{
    /// <summary>The edge's id.</summary>
    public string Id => Edge.Id;

    /// <summary>The midpoint between the source and target anchors, in world coordinates.</summary>
    public (double X, double Y) Center => ((SourceX + TargetX) / 2, (SourceY + TargetY) / 2);
}

/// <summary>
/// A computed edge path — the result of <see cref="ReactorFlow.GetBezierPath"/> /
/// <see cref="ReactorFlow.GetSmoothStepPath"/> / <see cref="ReactorFlow.GetStepPath"/> /
/// <see cref="ReactorFlow.GetStraightPath"/> (React Flow's <c>getBezierPath</c> family). Attach
/// <paramref name="Geometry"/> to a single <c>Path</c> (a geometry binds to one path only) and place
/// a label at <paramref name="LabelPosition"/>. <paramref name="Tip"/> and
/// <paramref name="EndDirection"/> give the target-end point and its outgoing unit direction for
/// drawing a custom arrow head.
/// </summary>
public sealed record ReactorFlowEdgePath(
    Geometry Geometry,
    Point LabelPosition,
    Point Tip,
    (double X, double Y) EndDirection);

/// <summary>
/// A new connection produced by dragging from one port to another, mirroring React Flow's
/// <c>Connection</c>. Surfaced through <see cref="ReactorFlowProps.OnConnect"/>; the consumer
/// typically turns it into a <see cref="ReactorFlowEdge"/>.
/// </summary>
public sealed record ReactorFlowConnection(string Source, string? SourcePort, string Target, string? TargetPort);

/// <summary>
/// Base type for a node mutation reported through <see cref="ReactorFlowProps.OnNodesChange"/>,
/// mirroring React Flow's <c>NodeChange</c>. Apply a batch with
/// <see cref="ReactorFlow.ApplyNodeChanges"/>.
/// </summary>
public abstract record ReactorFlowNodeChange(string Id);

/// <summary>A node was moved. <paramref name="Dragging"/> is true for intermediate updates.</summary>
public sealed record ReactorFlowNodePositionChange(string Id, double X, double Y, bool Dragging = false)
    : ReactorFlowNodeChange(Id);

/// <summary>A node's measured size changed.</summary>
public sealed record ReactorFlowNodeDimensionsChange(string Id, double Width, double Height)
    : ReactorFlowNodeChange(Id);

/// <summary>A node's selection state changed. Selection is surface state, not node data.</summary>
public sealed record ReactorFlowNodeSelectChange(string Id, bool Selected)
    : ReactorFlowNodeChange(Id);

/// <summary>A node was removed.</summary>
public sealed record ReactorFlowNodeRemoveChange(string Id)
    : ReactorFlowNodeChange(Id);

/// <summary>
/// Base type for an edge mutation reported through <see cref="ReactorFlowProps.OnEdgesChange"/>.
/// Apply a batch with <see cref="ReactorFlow.ApplyEdgeChanges"/>.
/// </summary>
public abstract record ReactorFlowEdgeChange(string Id);

/// <summary>An edge's selection state changed.</summary>
public sealed record ReactorFlowEdgeSelectChange(string Id, bool Selected)
    : ReactorFlowEdgeChange(Id);

/// <summary>An edge was removed.</summary>
public sealed record ReactorFlowEdgeRemoveChange(string Id)
    : ReactorFlowEdgeChange(Id);

/// <summary>
/// The resolved surface palette, honoring the active Reactor light/dark scheme. Published on
/// <see cref="ReactorFlowContext"/> so custom node renderers and overlays share one palette.
/// </summary>
public sealed record ReactorFlowTheme(
    Color Canvas,
    Color Surface,
    Color SurfaceStroke,
    Color Accent,
    Color Subtle,
    Color Text,
    Color MiniViewport)
{
    /// <summary>Resolves the palette for the given theme via Reactor's <c>ThemeRef</c> tokens.</summary>
    public static ReactorFlowTheme Resolve(bool isDark)
    {
        Color canvas = C(
            "SolidBackgroundFillColorBaseBrush",
            isDark,
            isDark ? Color.FromArgb(255, 32, 32, 32) : Color.FromArgb(255, 243, 243, 243));
        Color accent = C("AccentFillColorDefaultBrush", isDark, Color.FromArgb(255, 92, 107, 192));
        Color surface = C(
            "CardBackgroundFillColorDefaultBrush",
            isDark,
            isDark ? Color.FromArgb(255, 43, 43, 43) : Color.FromArgb(255, 251, 251, 251));
        Color surfaceStroke = C(
            "CardStrokeColorDefaultBrush",
            isDark,
            isDark ? Color.FromArgb(255, 70, 70, 70) : Color.FromArgb(255, 214, 214, 214));
        Color text = C(
            "TextFillColorPrimaryBrush",
            isDark,
            isDark ? Color.FromArgb(255, 245, 245, 245) : Color.FromArgb(255, 30, 30, 30));
        Color subtleBase = C("TextFillColorSecondaryBrush", isDark, Color.FromArgb(255, 150, 150, 150));
        Color subtle = Color.FromArgb(60, subtleBase.R, subtleBase.G, subtleBase.B);
        Color miniViewport = Color.FromArgb(56, accent.R, accent.G, accent.B);
        return new ReactorFlowTheme(canvas, surface, surfaceStroke, accent, subtle, text, miniViewport);
    }

    private static Color C(string resourceKey, bool isDark, Color fallback)
        => ThemeRef.Resolve(resourceKey, isDark) is SolidColorBrush brush ? brush.Color : fallback;
}

/// <summary>
/// Value the surface publishes to every descendant it renders (nodes and overlays) through
/// <see cref="ReactorFlowContext.Current"/>. This is the declarative analogue of React Flow's
/// store/<c>useReactFlow</c>: composable children read live state and issue viewport commands via
/// <c>UseContext(ReactorFlowContext.Current)</c> without prop drilling.
/// </summary>
public sealed record ReactorFlowContextValue(
    bool IsDark,
    ReactorFlowViewport Viewport,
    Size PaneSize,
    IReadOnlyList<ReactorFlowNode> Nodes,
    ReactorFlowTheme Theme,
    Action<ReactorFlowViewport> SetViewport,
    Action<string> FocusNode,
    Action ZoomIn,
    Action ZoomOut,
    Action FitView,
    Action<IReadOnlyList<ReactorFlowNodeChange>> ReportNodesChange,
    bool Interactive = true,
    Action<bool>? SetInteractive = null,
    double MinZoom = 0.3,
    double MaxZoom = 2.0);

/// <summary>Ambient context flowed from <see cref="ReactorFlow"/> to the elements it renders.</summary>
public static class ReactorFlowContext
{
    /// <summary>The current surface state and viewport commands, readable by any descendant.</summary>
    public static readonly Context<ReactorFlowContextValue> Current = new(new ReactorFlowContextValue(
        IsDark: false,
        Viewport: new ReactorFlowViewport(),
        PaneSize: new Size(0, 0),
        Nodes: Array.Empty<ReactorFlowNode>(),
        Theme: ReactorFlowTheme.Resolve(false),
        SetViewport: _ => { },
        FocusNode: _ => { },
        ZoomIn: () => { },
        ZoomOut: () => { },
        FitView: () => { },
        ReportNodesChange: _ => { }));
}

/// <summary>
/// Behavioral options for a <see cref="ReactorFlow"/> surface. Visual chrome (background,
/// mini-map, controls, panels) is composed as children via
/// <see cref="ReactorFlowProps.Background"/> / <see cref="ReactorFlowProps.Overlays"/>, not
/// toggled here.
/// </summary>
public sealed record ReactorFlowOptions(
    double MinZoom = 0.3,
    double MaxZoom = 2.0,
    bool PanOnDrag = true,
    bool ZoomOnScroll = true,
    bool ShowPortHandles = true,
    bool ShowEdgeLabels = true,
    double PortHandleSize = 10,
    double NodeCornerRadius = 12,
    double ZoomStep = 1.15,
    double ConnectThreshold = 24,
    bool NodesDraggable = true,
    bool NodesSelectable = true,
    bool EdgesSelectable = true,
    bool ElementsDeletable = true,
    bool FitViewOnInit = false,
    bool SnapToGrid = false,
    double SnapGridSize = 15,
    bool ShowAlignmentGuides = false,
    double AlignmentThreshold = 6,
    bool OnlyRenderVisibleElements = false,
    double VirtualizationMargin = 200,
    bool SelectionOnDrag = false,
    bool EdgesReconnectable = true,
    ReactorFlowColorMode ColorMode = ReactorFlowColorMode.System);

/// <summary>
/// Presentation and interaction options for <see cref="ReactorFlow.MiniMap(ReactorFlowMiniMapOptions)"/>. Every interactive
/// knob is <b>off by default</b>, so an options-less mini-map keeps React Flow's static-overview
/// behavior. <paramref name="Pannable"/> lets a drag on the mini-map pan the surface viewport and
/// <paramref name="Zoomable"/> lets the scroll wheel zoom it (both mirror React Flow's
/// <c>&lt;MiniMap pannable zoomable /&gt;</c>). <paramref name="NodesDraggable"/> is a community
/// extension — not a React Flow feature — that lets nodes be dragged from the mini-map; it reports
/// the same position changes as the main surface, so the standard node-change handling and the
/// layout hook process it unchanged. <paramref name="NodeColor"/> /
/// <paramref name="NodeStrokeColor"/> tint each node rect (React Flow's <c>nodeColor</c> /
/// <c>nodeStrokeColor</c>); leaving <paramref name="MaskColor"/> null keeps the accent viewport
/// indicator, while setting it draws React Flow's dim mask over the off-screen area instead.
/// <paramref name="NodeScale"/> multiplies each node rect's size about its center (React Flow's
/// <c>nodeStrokeWidth</c>-style hook for emphasis) — e.g. enlarge selected or important nodes so
/// they stand out in the overview; leaving it null keeps every rect at its true scaled size.
/// </summary>
public sealed record ReactorFlowMiniMapOptions(
    ReactorFlowCorner Corner = ReactorFlowCorner.BottomRight,
    double Width = 200,
    double Margin = 16,
    bool Pannable = false,
    bool Zoomable = false,
    bool NodesDraggable = false,
    Func<ReactorFlowNode, Color>? NodeColor = null,
    Func<ReactorFlowNode, Color>? NodeStrokeColor = null,
    double NodeStrokeWidth = 1,
    double NodeBorderRadius = 2,
    Color? MaskColor = null,
    Func<ReactorFlowNode, double>? NodeScale = null);

/// <summary>
/// Props for <see cref="ReactorFlow"/>. Follows React Flow's public vocabulary: data-only
/// nodes/edges, a type -> renderer registry (<see cref="NodeTypes"/>), a controlled
/// <see cref="Viewport"/>, change callbacks paired with
/// <see cref="ReactorFlow.ApplyNodeChanges"/>/<see cref="ReactorFlow.ApplyEdgeChanges"/>,
/// interactive connect via <see cref="OnConnect"/>, and composable chrome supplied through
/// <see cref="Background"/> / <see cref="Overlays"/> (e.g. <see cref="ReactorFlow.Background"/>,
/// <see cref="ReactorFlow.MiniMap(ReactorFlowMiniMapOptions)"/>, <see cref="ReactorFlow.Controls"/>,
/// <see cref="ReactorFlow.Panel"/>). Leave <see cref="Viewport"/> null for an uncontrolled
/// surface that owns its own pan/zoom.
/// </summary>
public sealed record ReactorFlowProps(
    IReadOnlyList<ReactorFlowNode> Nodes,
    IReadOnlyList<ReactorFlowEdge> Edges,
    IReadOnlyDictionary<string, Func<ReactorFlowNodeContext, Element>>? NodeTypes = null,
    ReactorFlowViewport? Viewport = null,
    Action<ReactorFlowViewport>? OnViewportChange = null,
    Action<IReadOnlyList<ReactorFlowNodeChange>>? OnNodesChange = null,
    Action<IReadOnlyList<ReactorFlowEdgeChange>>? OnEdgesChange = null,
    Action<string>? OnNodeClick = null,
    Action<string>? OnEdgeClick = null,
    Action<ReactorFlowConnection>? OnConnect = null,
    Func<ReactorFlowConnection, bool>? IsValidConnection = null,
    Element? Background = null,
    IReadOnlyList<Element>? Overlays = null,
    ReactorFlowOptions? Options = null,
    IReadOnlyDictionary<string, Func<ReactorFlowEdgeContext, Element>>? EdgeTypes = null,
    Action<string, ReactorFlowConnection>? OnReconnect = null,
    Action<string>? OnNodeDoubleClick = null,
    Action<string>? OnNodeContextMenu = null,
    Action<string>? OnNodeDragStart = null,
    Action<string>? OnNodeDragStop = null,
    Action<string>? OnEdgeDoubleClick = null,
    Action? OnPaneClick = null,
    Action? OnPaneContextMenu = null,
    Action<IReadOnlyList<string>>? OnSelectionChange = null,
    Action<string, string?>? OnConnectStart = null,
    Action? OnConnectEnd = null,
    IReadOnlyDictionary<string, Func<ReactorFlowPortContext, Element>>? PortTypes = null);
