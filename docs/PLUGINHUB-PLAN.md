# PluginHub updates

[PR #413](https://github.com/StarCpt/PluginHub/pull/413) published **0.17.17**. The public entry pins `Taeleus/Marigold` at `99597f28dc1a13b4b3e968b884e129d543397c29` and uses `CLR;CoreCLR` for **Legacy and Interim** and `Windows;Proton` for platform eligibility. This includes Bazzite through Proton. Native Linux Interim remains unsupported pending model and texture path fixes and in-game testing of both Textured Ship renderers. [Dual-runtime release](https://github.com/StarCpt/PluginHub/pull/362) · [Public entry](https://github.com/StarCpt/PluginHub/blob/main/Plugins/Marigold.xml) · [Pulsar runtime and platform checks](https://github.com/SpaceGT/Pulsar/blob/v2.4.3/Shared/Tools.cs) · [Platform review](https://github.com/StarCpt/PluginHub/pull/362#pullrequestreview-5928295452)

## Manifest

- Submit the change to `Plugins/Marigold.xml` by itself. Use ID `7db0d53e-7572-4cbc-911e-25fa26ef182c`, `RepoId` of `Taeleus/Marigold`, and the full tested source commit. Preserve `Marigold` as the display name.
- Verify the pinned source and PluginHub descriptors both specify `Windows;Proton` and `CLR;CoreCLR`.
- Select `src/Marigold.Plugin` as the source directory. The loader supplies Harmony. The project's Harmony reference is for local compilation.
- Use the player-facing description from the source manifest. It explains `/mg capture` and the equivalent **Ships → Capture this ship** path on `feature-complete`. Keep the description within 1,000 characters.
- Run PluginHub's `python test.py Plugins/` with the candidate descriptor applied. Review the exact diff from the published source pin to the proposed pin. [PluginHub rules](https://github.com/StarCpt/PluginHub/wiki/Plugins#rules)

## Review and submission

[Draft PR #522](https://github.com/StarCpt/PluginHub/pull/522) covers **0.18.0** on `dev`, including the 0.17.18 fixes. Its scope includes saved ships, custom group search, named layouts and integrity bars.

**0.29.2** on `feature-complete` is a separate development build. For a future submission, read the public descriptor again and compare the entire range from its current pin to the proposed commit. Include the [profile backup instructions](../README.md#install-a-local-package) and describe format 7 compatibility, inspection, combat layouts and rendering changes. Use the menu names from the build being submitted.

Use the [release guide](RELEASE.md#test-the-pinned-source) to verify source loading. Keep local binary runs, source compilation and in-game source loading distinct in the review. Link the [changelog](../CHANGELOG.md) and summarize the changes that matter to players.

[Interim contribution](https://github.com/Taeleus/Marigold/pull/3) · [Initial submission](https://github.com/StarCpt/PluginHub/pull/285)
