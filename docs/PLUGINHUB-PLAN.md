# PluginHub updates

The [PluginHub listing](https://github.com/CometWorks/se1-pulsar-hub/blob/main/Plugins/Marigold.xml) uses `CLR;CoreCLR` for **Legacy and Interim** and `Windows;Proton` for platform eligibility. This includes Bazzite through Proton. Native Linux Interim remains unsupported pending model and texture path fixes and in-game testing of both Textured Ship renderers. [Dual-runtime release](https://github.com/CometWorks/se1-pulsar-hub/pull/362) · [Pulsar runtime and platform checks](https://github.com/SpaceGT/Pulsar/blob/v2.5.0/Shared/Tools.cs) · [Platform review](https://github.com/CometWorks/se1-pulsar-hub/pull/362#pullrequestreview-5928295452)

## Manifest

- Submit the change to `Plugins/Marigold.xml` by itself. Use ID `7db0d53e-7572-4cbc-911e-25fa26ef182c`, `RepoId` of `Taeleus/Marigold`, and the full tested source commit. Preserve `Marigold` as the display name.
- Verify the pinned source and PluginHub descriptors both specify `Windows;Proton` and `CLR;CoreCLR`.
- Select `src/Marigold.Plugin` as the source directory. The loader supplies Harmony. The project's Harmony reference is for local compilation.
- Use the player-facing description from the source manifest. It explains `/mg capture` and the equivalent **Ship → Capture this ship** path. Keep the description within 1,000 characters.
- Run PluginHub's `python test.py Plugins/` with the candidate descriptor applied. Review the exact diff from the published source pin to the proposed pin. [PluginHub rules](https://github.com/CometWorks/se1-pulsar-hub/wiki/Plugins#rules)

## Review and submission

Use the commit in the live listing as the comparison base. Pin the tested commit from `Taeleus/Marigold` on `master` and include a link to the full comparison in the PR.

Keep the PR in draft until in-game testing on Legacy and Interim is complete. [Back up the full data folder](../README.md#your-saved-data) before testing. Marigold 0.29.9 cannot read format 8 profiles saved with live name rules. Profile format 9 adds custom bar overrides and requires 0.31.0 or later. Format 10 profiles containing a combined Pips and Damage trail setting from 0.31.1 require 0.31.1 or later.

Use the [release guide](RELEASE.md#test-the-pinned-source) to verify source loading. Keep local binary runs, source compilation and in-game source loading distinct in the review. Link the [changelog](../CHANGELOG.md) and summarize the changes that matter to players.

[Interim contribution](https://github.com/Taeleus/Marigold/pull/3) · [Initial submission](https://github.com/CometWorks/se1-pulsar-hub/pull/285)
