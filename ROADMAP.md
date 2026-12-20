# Marigold roadmap

## Published

[PluginHub](https://github.com/StarCpt/PluginHub/blob/main/Plugins/Marigold.xml) lists **0.17.17** for Pulsar Legacy and Interim on Windows and Proton. [PR #413](https://github.com/StarCpt/PluginHub/pull/413) added Monochrome Ship. Native Linux Interim remains unsupported.

## In development

**0.17.18** expands saved ships and versions to 64 each and addresses group search, custom bar navigation and layout names containing periods.

**0.18.0** includes those fixes and adds integrity bars, member names and ordering, and adjustable stacks in Arrange HUD. Both local packages build and the automated checks pass. In-game behavior on both launchers, loading from the exact source pin and installation from the listing still need separate verification.

See the [changelog](CHANGELOG.md), [backup instructions](README.md#install-a-local-package) and [release guide](docs/RELEASE.md).

## Feature freeze and experimental work

**0.18.0** is frozen on dev at d3d96ba for [PluginHub #522](https://github.com/StarCpt/PluginHub/pull/522). The [feature-complete branch](https://github.com/Taeleus/Marigold/tree/feature-complete) introduced the reorganized panel, layout manager, HUD editor tools, combat controls and interactive inspection through 0.23.1.

[pt2](https://github.com/Taeleus/Marigold/tree/pt2) continues that work through **0.29.2**. These features are available in experimental builds.

- **Layouts** — first-use guidance, custom bar duplication and confirmed matching by terminal group name.
- **Combat** — temporary combat layout, custom integrity warnings and brief flashes for hits and repairs.
- **Inspection** — terminal group details, optional hull context and a dense-grid overview. Cross-sections stay inside inspection.
- **Rendering** — optional GPU HD Wireframe, per-system wireframe inside model views, improved texture filtering and mesh selection.
- **Reliability** — versioned backups, sanitized diagnostics, dual-runtime package verification and a [synthetic damage probe](docs/PERFORMANCE-RESULTS.md).

## Before 1.0

Verify installation, upgrade, first capture, translations and reconnect on both launchers. Exercise GPU recovery, layout transitions and inspection on real large grids under sustained damage. Measure full comparison and rendering costs separately. Keep splitting large components where tests protect their behavior.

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
