# Marigold roadmap

## Published

[PluginHub](https://github.com/StarCpt/PluginHub/blob/main/Plugins/Marigold.xml) lists **0.17.17** for Pulsar Legacy and Interim on Windows and Proton. [PR #413](https://github.com/StarCpt/PluginHub/pull/413) added Monochrome Ship. Native Linux Interim remains unsupported.

## In development

**0.17.18** expands saved ships and versions to 64 each and addresses group search, custom bar navigation and layout names containing periods.

**0.18.0** includes those fixes and adds integrity bars, member names and ordering, and adjustable stacks in Arrange HUD. Both local packages build and the automated checks pass. In-game behavior on both launchers, loading from the exact source pin and installation from the listing still need separate verification.

See the [changelog](CHANGELOG.md), [backup instructions](README.md#install-a-local-package) and [release guide](docs/RELEASE.md).

## Reported display issues

- Investigate why expanded ship scale appears to stop increasing around 34.66%.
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
