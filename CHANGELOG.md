# Changelog

All notable changes to this project are documented here.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.1.0-preview.1] - 2026-07-01

Initial preview release.

### Added

- Declarative, data-only graph model: `ReactorFlowNode`, `ReactorFlowEdge`, `ReactorFlowPort`, `ReactorFlowViewport`.
- `ReactorFlow` component with a pan/zoom viewport, node dragging, selection, and drag-to-connect.
- Custom node rendering via `NodeTypes` (a renderer is an `Element` factory, so a node can be a full Reactor component with local state).
- Self-drawn edges — bezier (`Default`), `SmoothStep`, `Step`, and `Straight` — rendered as native `PathGeometry` with labels, arrowheads and animated marching-ants. No external connector dependency.
- Interactive connections: `OnConnect` / `ReactorFlowConnection`, with nearest-port snapping via `ReactorFlowOptions.ConnectThreshold`.
- Controlled change flow: `OnNodesChange` / `OnEdgesChange` with `ApplyNodeChanges` / `ApplyEdgeChanges` helpers, plus `FitView`.
- Opt-in composable chrome: `Background` (dots / lines), `MiniMap`, `Controls`, `Panel`, and in-content `Handle`.
- Theme-aware palette via `ReactorFlowTheme.Resolve`.
- Sample app demonstrating node types, an interactive counter node, four-side ports, mixed edge kinds, and all chrome.
