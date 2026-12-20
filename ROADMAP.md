# Marigold roadmap

## Published

[PluginHub](https://github.com/StarCpt/PluginHub/blob/main/Plugins/Marigold.xml) lists **0.17.17** for Pulsar Legacy and Interim on Windows and Proton. [PR #413](https://github.com/StarCpt/PluginHub/pull/413) added Monochrome Ship. Native Linux Interim remains unsupported.

## In development

**0.17.18** expands saved ships and versions to 64 each and addresses group search, custom bar navigation and layout names containing periods.

**0.18.0** includes those fixes and adds integrity bars, member names and ordering, and adjustable stacks in Arrange HUD. Both local packages build and the automated checks pass. In-game behavior on both launchers, loading from the exact source pin and installation from the listing still need separate verification.

See the [changelog](CHANGELOG.md), [backup instructions](README.md#install-a-local-package) and [release guide](docs/RELEASE.md).

## Feature freeze and next releases

**0.18.0** is frozen on dev at d3d96ba for [PluginHub #522](https://github.com/StarCpt/PluginHub/pull/522). Keep stabilization separate from the feature-complete branch. The sequence below is a plan, not a list of shipped features.

### 0.19 — Find and manage layouts

Organize the panel around Overview, Display, Health bars, Ships and Settings. Keep everyday actions visible and put specialist controls in context. Add first-use capture, blueprint import, dismissal and contextual help. Manage named layouts separately from active, default and per-ship settings. Support confirmed deletion (#7), duplication, rename, preview, file exchange, starter presets and opt-in group matching. Protect older profile files before format upgrades.

### 0.20 — Arrange HUD

Use one draft and one undo history for numeric edits, dragging and resizing. Add redo, element locking, optional grid snapping, alignment guides, multi-select, matching sizes and spacing, appearance copying, duplication and right-click properties. Keep Cancel reversible and Apply separate from saving.

### 0.21 — Rendering and feedback

Investigate the display issues below. Improve edge quality, prioritize recognizable models, offer GPU refresh controls and evaluate GPU wireframe. Use damage transitions for new hits, fading losses and repairs. Keep permanent state colors legible. Measure costs on large grids before changing budgets.

### 0.22 — Combat controls

Use the same damage transitions for optional per-bar visibility, integrity thresholds, disabled systems, seated-only display and healthy delays. Add opt-in cruise and combat layouts with a quiet period, plus rate-limited critical system alerts. Keep transient overrides out of saved layouts.

### 0.23 — Interactive inspection

Rotate, pan and pick blocks from the current permitted snapshot. Show integrity, condition, function, system and group. Offer isolate, highlight and create tracked bar. Cross-sections belong **only inside inspection**. Share the picking and clipping model for X/Y/Z depth, deck isolation and an optional hull silhouette. Discard inspection state on exit or grid change.

### 1.0 — Reliability and onboarding

Add sanitized diagnostics, automated upgrade fixtures and dual-runtime release checks. Profile allocations, full-grid comparisons and GPU recovery during sustained damage and on grids near 50,000 blocks. Split large files at tested boundaries. Verify translations, installation, reconnect and first capture on both launchers before release.

Build both runtimes at every version checkpoint and publish each checkpoint to feature-complete. Track partial work in the changelog. In-game validation stays distinct from compiler and offline checks.

## Branch progress

The [feature-complete branch](https://github.com/Taeleus/Marigold/tree/feature-complete) has experimental builds through 0.23.1. These milestones are partial. See the [changelog](CHANGELOG.md) for implemented controls. In-game testing is outstanding.

- **Layouts and editor** — finish automatic group matching, live panel onboarding outside the menu, and custom bar duplication. Named layouts can already be exchanged as files.
- **Rendering** — verify expanded sizing and GPU limits on both launchers. Investigate the remaining reports below, GPU wireframe, edge quality, model budgets and repair highlights.
- **Combat** — expansion and conditional bars are available. Independent automatic layout switching and per-equipment alert rules are still planned.
- **Inspection** — snapshot picking, rotation, layers and tracking are available. Add a hull silhouette, terminal group details and larger-grid performance work.
- **Reliability** — finish runtime validation, profiling and automated release checks before considering 1.0.

## Reported display issues

- Verify expanded ship scale continues increasing above 34.66% on different aspect ratios.
- Check solar panel flicker and rounded corner blocks that appear as boxes on the Eclipse.
- Check the Armor wireframe override in Textured Ship when armor appears hidden.

## Ideas for later

- **Native Linux Interim.** Resolve model and texture paths using Linux separators and on-disk casing. Test CPU and GPU Textured Ship in game before widening the listing.
- **Pan the schematic.** Let players pan the ship model within the HUD display.
- **Spanish translation.** Translate remaining diagnostics as gaps are reported.
- **Large-grid rendering.** Use [measured results](docs/PERFORMANCE-RESULTS.md) to guide further work on filled rendering, textured detail, and sustained damage.

## Share feedback

[Open an issue](https://github.com/Taeleus/Marigold/issues) with what you were trying to do and what would make it easier. For a bug, include your Marigold version, launcher, and steps to reproduce.

Completed features are in the [changelog](CHANGELOG.md). [Historical roadmap](docs/history/ROADMAP-HISTORY-through-0.14.14.md)
