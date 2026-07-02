using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Runtime.CompilerServices;
using Microsoft.UI.Reactor.Core;

[assembly: InternalsVisibleTo("Reactor.Community.ReactorFlow.Tests")]

namespace Reactor.Community.ReactorFlow;

/// <summary>
/// The controlled-flow bundle returned by <see cref="ReactorFlowHooks.UsePersistedFlowLayout"/>.
/// Spread these four values onto <see cref="ReactorFlowProps"/> to drive a <see cref="ReactorFlow"/>
/// whose node positions/sizes and viewport are restored from — and written back to — a persisted
/// blob. <see cref="Nodes"/> is the caller's base graph with persisted geometry merged on;
/// <see cref="Viewport"/> is the restored pan/zoom; <see cref="OnNodesChange"/> and
/// <see cref="OnViewportChange"/> fold interactive edits back into the persisted layout.
/// </summary>
/// <param name="Nodes">Base nodes with persisted (or seeded) position and size applied.</param>
/// <param name="Viewport">The restored viewport; defaults to identity when nothing was persisted.</param>
/// <param name="OnNodesChange">Wire to <see cref="ReactorFlowProps.OnNodesChange"/>.</param>
/// <param name="OnViewportChange">Wire to <see cref="ReactorFlowProps.OnViewportChange"/>.</param>
public sealed record PersistedFlowLayout(
    IReadOnlyList<ReactorFlowNode> Nodes,
    ReactorFlowViewport Viewport,
    Action<IReadOnlyList<ReactorFlowNodeChange>> OnNodesChange,
    Action<ReactorFlowViewport> OnViewportChange);

/// <summary>
/// Custom hooks for <see cref="ReactorFlow"/>.
/// </summary>
public static class ReactorFlowHooks
{
    private const int SchemaVersion = 1;

    /// <summary>
    /// Restores and persists just the runtime-mutable layout of a flow — every node's position and
    /// size plus the viewport — so the exact on-screen arrangement can be replayed later on the same
    /// or another machine. Everything else about a node (type, data, ports, parent) is reconstructed
    /// from <paramref name="baseNodes"/> and is deliberately not persisted.
    /// <para>
    /// The hook merges the persisted geometry onto <paramref name="baseNodes"/> and takes ownership
    /// of the flow's controlled state: spread the returned <see cref="PersistedFlowLayout.Nodes"/>,
    /// <see cref="PersistedFlowLayout.Viewport"/>, <see cref="PersistedFlowLayout.OnNodesChange"/>
    /// and <see cref="PersistedFlowLayout.OnViewportChange"/> onto <see cref="ReactorFlowProps"/>.
    /// Any node present in <paramref name="baseNodes"/> but absent from the persisted blob is placed
    /// via <paramref name="seed"/> (falling back to the node's own <c>X</c>/<c>Y</c>). Node drags
    /// commit only when the drag ends, not on every intermediate frame; <paramref name="onCommit"/>
    /// receives the updated blob to store.
    /// </para>
    /// </summary>
    /// <param name="ctx">The current render context.</param>
    /// <param name="persisted">The previously stored layout blob, or <c>null</c> for a first run.</param>
    /// <param name="baseNodes">The authoritative node list (memoize it in the caller).</param>
    /// <param name="onCommit">Receives the serialized layout blob whenever the layout changes.</param>
    /// <param name="seed">Placement for a node missing from <paramref name="persisted"/>; defaults to the node's own position.</param>
    /// <returns>The controlled-flow bundle to spread onto <see cref="ReactorFlowProps"/>.</returns>
    public static PersistedFlowLayout UsePersistedFlowLayout(
        this RenderContext ctx,
        string? persisted,
        IReadOnlyList<ReactorFlowNode> baseNodes,
        Action<string> onCommit,
        Func<ReactorFlowNode, (double X, double Y)>? seed = null)
    {
        if (ctx is null) throw new ArgumentNullException(nameof(ctx));
        if (baseNodes is null) throw new ArgumentNullException(nameof(baseNodes));
        if (onCommit is null) throw new ArgumentNullException(nameof(onCommit));

        LayoutState initial = ctx.UseMemo(() => ParseLayout(persisted), persisted ?? string.Empty);
        (LayoutState state, Action<Func<LayoutState, LayoutState>> update) = ctx.UseReducer(initial);

        // Fold any node that isn't in the persisted layout into state via the seed placement, so it
        // is persisted from then on. Runs after render; deps on the base-node identity.
        ctx.UseEffect(() =>
        {
            List<ReactorFlowNode> missing = baseNodes.Where(n => !state.Nodes.ContainsKey(n.Id)).ToList();
            if (missing.Count == 0)
            {
                return;
            }

            update(prev =>
            {
                var next = new Dictionary<string, FlowNodeGeom>(prev.Nodes, StringComparer.Ordinal);
                foreach (ReactorFlowNode n in missing)
                {
                    (double sx, double sy) = seed?.Invoke(n) ?? (n.X, n.Y);
                    next[n.Id] = new FlowNodeGeom(sx, sy, n.Width, n.Height);
                }

                return prev with { Nodes = next };
            });
        }, baseNodes);

        IReadOnlyList<ReactorFlowNode> nodes = ctx.UseMemo<IReadOnlyList<ReactorFlowNode>>(
            () => baseNodes.Select(n =>
            {
                if (state.Nodes.TryGetValue(n.Id, out FlowNodeGeom g))
                {
                    return n with { X = g.X, Y = g.Y, Width = g.W, Height = g.H };
                }

                (double sx, double sy) = seed?.Invoke(n) ?? (n.X, n.Y);
                return n with { X = sx, Y = sy };
            }).ToList(),
            baseNodes,
            state);

        Ref<bool> firstRun = ctx.UseRef(true);
        Ref<bool> transient = ctx.UseRef(false);

        // Commit whenever the persisted state changes, skipping the initial load and intermediate
        // drag frames (those set `transient`); the terminal drag-stop batch commits.
        ctx.UseEffect(() =>
        {
            if (firstRun.Current)
            {
                firstRun.Current = false;
                return;
            }

            if (transient.Current)
            {
                return;
            }

            onCommit(SerializeLayout(state));
        }, state);

        void OnNodesChange(IReadOnlyList<ReactorFlowNodeChange> changes)
        {
            transient.Current = changes.Any(c => c is ReactorFlowNodePositionChange { Dragging: true });
            update(prev =>
            {
                var next = new Dictionary<string, FlowNodeGeom>(prev.Nodes, StringComparer.Ordinal);
                foreach (ReactorFlowNodeChange change in changes)
                {
                    switch (change)
                    {
                        case ReactorFlowNodePositionChange p when next.TryGetValue(p.Id, out FlowNodeGeom g):
                            next[p.Id] = g with { X = p.X, Y = p.Y };
                            break;
                        case ReactorFlowNodeDimensionsChange d when next.TryGetValue(d.Id, out FlowNodeGeom g):
                            next[d.Id] = g with { W = d.Width, H = d.Height };
                            break;
                        case ReactorFlowNodeRemoveChange r:
                            next.Remove(r.Id);
                            break;
                    }
                }

                return prev with { Nodes = next };
            });
        }

        void OnViewportChange(ReactorFlowViewport viewport)
        {
            transient.Current = false;
            update(prev => prev with { Viewport = viewport });
        }

        return new PersistedFlowLayout(nodes, state.Viewport, OnNodesChange, OnViewportChange);
    }

    internal static LayoutState ParseLayout(string? persisted)
    {
        var nodes = new Dictionary<string, FlowNodeGeom>(StringComparer.Ordinal);
        var viewport = new ReactorFlowViewport();
        if (string.IsNullOrWhiteSpace(persisted))
        {
            return new LayoutState(nodes, viewport);
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(persisted);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new LayoutState(nodes, viewport);
            }

            if (root.TryGetProperty("viewport", out JsonElement vp) && vp.ValueKind == JsonValueKind.Object)
            {
                viewport = new ReactorFlowViewport(
                    ReadDouble(vp, "x", 0),
                    ReadDouble(vp, "y", 0),
                    ReadDouble(vp, "zoom", 1));
            }

            if (root.TryGetProperty("nodes", out JsonElement ns) && ns.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty prop in ns.EnumerateObject())
                {
                    if (prop.Value.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    nodes[prop.Name] = new FlowNodeGeom(
                        ReadDouble(prop.Value, "x", 0),
                        ReadDouble(prop.Value, "y", 0),
                        ReadDouble(prop.Value, "w", 0),
                        ReadDouble(prop.Value, "h", 0));
                }
            }
        }
        catch (JsonException)
        {
            return new LayoutState(new Dictionary<string, FlowNodeGeom>(StringComparer.Ordinal), new ReactorFlowViewport());
        }

        return new LayoutState(nodes, viewport);
    }

    private static double ReadDouble(JsonElement obj, string name, double fallback)
        => obj.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : fallback;

    internal static string SerializeLayout(LayoutState state)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("v", SchemaVersion);

            writer.WriteStartObject("viewport");
            writer.WriteNumber("x", state.Viewport.X);
            writer.WriteNumber("y", state.Viewport.Y);
            writer.WriteNumber("zoom", state.Viewport.Zoom);
            writer.WriteEndObject();

            writer.WriteStartObject("nodes");
            foreach (KeyValuePair<string, FlowNodeGeom> kv in state.Nodes.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                writer.WriteStartObject(kv.Key);
                writer.WriteNumber("x", kv.Value.X);
                writer.WriteNumber("y", kv.Value.Y);
                writer.WriteNumber("w", kv.Value.W);
                writer.WriteNumber("h", kv.Value.H);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    internal readonly record struct FlowNodeGeom(double X, double Y, double W, double H);

    internal sealed record LayoutState(IReadOnlyDictionary<string, FlowNodeGeom> Nodes, ReactorFlowViewport Viewport);
}
