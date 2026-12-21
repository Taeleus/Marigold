# Marigold roadmap

## Published

[PluginHub](https://github.com/StarCpt/PluginHub/blob/main/Plugins/Marigold.xml) lists **0.17.17** for Pulsar Legacy and Interim on Windows and Proton. [PR #413](https://github.com/StarCpt/PluginHub/pull/413) added Monochrome Ship. Native Linux Interim remains unsupported.

## Release candidate

**0.29.9** is the candidate for [draft PluginHub PR #522](https://github.com/StarCpt/PluginHub/pull/522). The Legacy beta passed the in-game checklist, including WeaponCore. Interim gameplay and loading the final source pin on both launchers still need verification.

- **Saved ships** — manage up to 64 ships and 64 versions per ship. Deleted ship files follow the rolling profile backup.
- **Layouts** — reorganized menus, first-use guidance, named layouts, HUD editing, duplicate bar previews and group matching across ships.
- **Combat** — independent cruise and combat layouts, conditional bars, optional WeaponCore triggers, sounds and point defense warnings.
- **Rendering** — optional GPU HD Wireframe, per-system wireframes in model views, damage fill fixes and improved model detail.
- **Reliability** — versioned backups, diagnostics, dual-runtime package verification and a [50,000-block offline test](docs/PERFORMANCE-RESULTS.md).

See the [changelog](CHANGELOG.md) for individual milestones and the [release guide](docs/RELEASE.md) for validation and backup instructions.

## Before 1.0

Verify fresh installation, upgrades, first capture, translations and reconnects on both launchers. Exercise GPU recovery, combat layout transitions, duplicate previews and group imports in game. Measure full comparisons and rendering under sustained damage on large grids.

## In-game rendering checks

- Verify expanded ship scale continues increasing above 34.66% on different aspect ratios.
- Check solar panel flicker and rounded corner blocks that appear as boxes on the Eclipse.
- Set Armor to Wireframe in Textured Ship and Monochrome Ship. Check lines and damage fills on both CPU and GPU, including where no textured hull is behind the armor.

## Ideas for later

- **Block inspection.** Revisit the parked inspector together with deck slicing.
- **Native Linux Interim.** Resolve model and texture paths using Linux separators and on-disk casing. Test CPU and GPU Textured Ship in game before widening the listing.
- **Pan the schematic.** Let players pan the ship model within the HUD display.
- **Spanish translation.** Translate remaining diagnostics as gaps are reported.
- **Large-grid rendering.** Use [measured results](docs/PERFORMANCE-RESULTS.md) to guide further work on filled rendering, textured detail, and sustained damage.

## Share feedback

[Open an issue](https://github.com/Taeleus/Marigold/issues) with what you were trying to do and what would make it easier. For a bug, include your Marigold version, launcher, and steps to reproduce.

Completed features are in the [changelog](CHANGELOG.md). [Historical roadmap](docs/history/ROADMAP-HISTORY-through-0.14.14.md)
