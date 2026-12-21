# Marigold roadmap

## Published

[PluginHub](https://github.com/StarCpt/PluginHub/blob/main/Plugins/Marigold.xml) lists **0.17.17** for Pulsar Legacy and Interim on Windows and Proton. [PR #413](https://github.com/StarCpt/PluginHub/pull/413) added Monochrome Ship. Native Linux Interim remains unsupported.

## In development

**0.29.9** on `dev-patch` stabilizes the six-page menu, independent cruise and combat layouts, WeaponCore warnings and combat preferences. The interactive block inspector is parked. Revisit it with deck slicing in a future release.

## Release candidate

**0.29.6** supersedes 0.18.0 in [draft PluginHub PR #522](https://github.com/StarCpt/PluginHub/pull/522). Both launcher builds and offline checks passed. In-game testing of the pinned source on Legacy and Interim is pending.

- **Saved ships** — manage up to 64 ships and 64 versions per ship. Deleted ship files follow the rolling profile backup.
- **Layouts** — reorganized menus, first-use guidance, named layouts, HUD editing, duplicate bar previews and group matching across ships.
- **Combat** — temporary layouts, conditional bars, integrity warnings and brief flashes for hits and repairs.
- **Inspection** — block picking and tracking, cross-sections, terminal groups, hull context and a large-grid overview.
- **Rendering** — optional GPU HD Wireframe, per-system wireframes in model views, damage fill fixes and improved model detail.
- **Reliability** — versioned backups, diagnostics, dual-runtime package verification and a [50,000-block offline test](docs/PERFORMANCE-RESULTS.md).

See the [changelog](CHANGELOG.md) for individual milestones and the [release guide](docs/RELEASE.md) for validation and backup instructions.

## Before 1.0

Verify fresh installation, upgrades, first capture, translations and reconnects on both launchers. Exercise GPU recovery, combat layout transitions, duplicate previews, group imports and inspection in game. Measure full comparisons and rendering under sustained damage on large grids.

## In-game rendering checks

- Verify expanded ship scale continues increasing above 34.66% on different aspect ratios.
- Check solar panel flicker and rounded corner blocks that appear as boxes on the Eclipse.
- Set Armor to Wireframe in Textured Ship and Monochrome Ship. Check lines and damage fills on both CPU and GPU, including where no textured hull is behind the armor.

## Ideas for later

- **Native Linux Interim.** Resolve model and texture paths using Linux separators and on-disk casing. Test CPU and GPU Textured Ship in game before widening the listing.
- **Pan the schematic.** Let players pan the ship model within the HUD display.
- **Spanish translation.** Translate remaining diagnostics as gaps are reported.
- **Large-grid rendering.** Use [measured results](docs/PERFORMANCE-RESULTS.md) to guide further work on filled rendering, textured detail, and sustained damage.

## Share feedback

[Open an issue](https://github.com/Taeleus/Marigold/issues) with what you were trying to do and what would make it easier. For a bug, include your Marigold version, launcher, and steps to reproduce.

Completed features are in the [changelog](CHANGELOG.md). [Historical roadmap](docs/history/ROADMAP-HISTORY-through-0.14.14.md)
