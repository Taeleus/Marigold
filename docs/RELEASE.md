# Build and release Marigold

Check the [PluginHub listing](https://github.com/CometWorks/se1-pulsar-hub/blob/main/Plugins/Marigold.xml) for the published source commit. See the [changelog](../CHANGELOG.md) for changes by version.

## Development screenshots

Keep `/mg ui shots` out of distributed builds. The capture code is retained behind both `LOCAL_BUILD` and `MARIGOLD_UI_SHOTS`. For local menu work only, build with `-p:MarigoldUiShots=true`. Never enable this property for tester or release packages. Confirm the command is absent from each release DLL and from Pulsar source builds.

## Build and check

Build from the repository root on Windows with the .NET 10 SDK, .NET Framework 4.8 reference assemblies, and Space Engineers installed. Pass `-Bin64 '<path to Space Engineers Bin64>'` if the game is installed outside the default path in the scripts.

```powershell
./build.ps1 -Runtime Legacy
./build.ps1 -Runtime Interim
./verify-source.ps1 -Runtime Both
```

| Package | Framework | Output |
| --- | --- | --- |
| Legacy | .NET Framework 4.8 | `artifacts/Marigold` |
| Interim | .NET 10 | `artifacts/Marigold-Interim` |

Each package contains `plugin.dll`, `plugin.pdb`, and `plugin.xml` for its launcher. The build runs the regression suite and refreshes the package in `artifacts`. Install it separately using the [local package instructions](../README.md#install-a-local-package). The source check compiles the files selected by the manifest without launching Space Engineers.

For a single command that covers both launchers, run `./verify-candidate.ps1 -Stress` from PowerShell to build both packages, verify DLL versions and runtime tags, run the observer checks and compile the manifest sources for both targets. Pass `-Bin64` for a different game installation. Omit `-Stress` to skip the synthetic 50,000-block workload. This command leaves both packages in `artifacts`. Installation and in-game checks are separate.

## Development build 0.31.2

`./verify-candidate.ps1 -Stress` passed for both Release packages and all 78 manifest-selected sources on both targets. The .NET 10 observer harness covered [trails, legacy settings and combat overrides](../tests/Marigold.ObserverChecks/BarEffectsChecks.cs), [Quick start defaults, reruns and rollback](../tests/Marigold.ObserverChecks/QuickStartSettingsChecks.cs) and a 50,000-block offline workload. In-game verification is pending for both launchers.

## Verification status for 0.31.1

Both packages, manifest source builds and the offline workload passed. In-game screenshots showed that Pips were hard to distinguish on small percentage cells and uneven on a system bar. Version 0.31.2 removes that fill option.

## Verification status for 0.31.0

`./verify-candidate.ps1 -Stress` passed for both Release packages and all 78 manifest-selected sources on both targets. The .NET 10 observer harness covered shortcut round trips, [bar styles and damage trails](../tests/Marigold.ObserverChecks/BarEffectsChecks.cs), persistence, profile backups and a 50,000-block synthetic workload. The stress workload runs once during the Legacy build and does not measure the in-game renderer.

The in-game test passed for shortcuts, style selection, damage and repairs, switching layouts and reconnecting. The tester flagged uneven pip spacing and requested trails on pips. Launcher-specific results were not recorded separately.

## Verification status for 0.30.5

`./verify-candidate.ps1 -Stress` passed for both Release packages and all 77 manifest-selected sources on both targets. The observer harness covers Quick start eligibility, skipping, preset mapping, persistence and rollback. Quick start was seen in game in English. Separate results for both launchers and Spanish layout remain unconfirmed.

## Verification status for 0.30.4

[PluginHub PR #551](https://github.com/CometWorks/se1-pulsar-hub/pull/551) proposes [`0784fb3`](https://github.com/Taeleus/Marigold/commit/0784fb3042412eb45d4061f26245c45dc1c7025a). The following results apply to that source.

| Check | Result |
| --- | --- |
| Offline verification | `./verify-candidate.ps1 -Stress` passed both Release packages, runtime and version checks, observer regressions, [50,000-block stress test](PERFORMANCE-RESULTS.md#0304-offline-retest) and compilation of all 74 manifest-selected files for both frameworks. |
| Pulsar 2.5.0 integration | Offline checks confirmed discovery and invocation of the configuration callback. |
| Legacy on Windows | In-game checks passed with the local 0.30.4 DLL, including the configuration menu. The earlier Local Hub attempt loaded 0.29.9. |
| Interim on Windows | In-game testing of 0.30.4 remains unverified. |
| Pinned source | Neither launcher has a confirmed in-game run from the proposed Local Hub pin. |

## Profile compatibility

Custom bar trail overrides use format 9. The combined Pips and trail setting from 0.31.1 still uses format 10 when present. Both legacy Pips values draw a continuous bar and retain the saved trail choice. Inherited bars need no style field. Changing only the global trail writes `bar-style.txt` and leaves profile databases untouched. The [custom bar checks](../tests/Marigold.ObserverChecks/CustomHealthBarChecks.cs) verify overrides across reloads and preservation of earlier format 7, 8 and 9 backups.

Wrapped bars and combat overrides can also use layout fields older versions cannot read. Close the game and [back up the full data folder](../README.md#your-saved-data), including saved versions. Both launchers can share the same data. The first save after upgrading an older profile database preserves a versioned copy alongside the rolling backup.

The [observer regression test](../tests/Marigold.ObserverChecks/StabilizationChecks.cs) reads a format 6 profile from 0.23.1, checks the custom bar settings, saves in format 7 and verifies the original backup stays byte-identical after two saves. The first live name rule upgrades the database to format 8. The live bar checks verify that the original format 7 file is preserved. Older builds need compatible data. Restore the full pre-test copy with the game closed or test in a separate game data folder.

## Test the pinned source

1. Push the candidate commit so Pulsar can fetch it. From a checkout without pending production changes, run `./prepare-release.ps1 -Commit <full-source-sha>`. The script writes `artifacts/PluginHub/Marigold.xml` with the requested commit, the `CLR;CoreCLR` runtime list, and the platform filter from the pinned source.
2. Close Space Engineers. Move any installed Marigold package with the production plugin ID outside Pulsar's scanned `Local` folders, or use an isolated Pulsar installation. Remove any same-ID development folder source and older test Local Hub entries. Pulsar can discover a competing local copy even if it is disabled.
3. Copy the candidate XML into a dedicated folder. Launch Pulsar with `-sources`, open **Plugins → Sources → Add Local Hub**, and select that folder. Apply the changes, enable the candidate, and restart. Verify the commit in the descriptor and the Local Hub origin in Pulsar.
4. Check the launcher's `info.log` for the Marigold source commit when Pulsar fetches it. A cached source may skip the fetch. Confirm the selected source in Pulsar and check the version in the Space Engineers log entry `[Marigold] Ship observer initialized`. A checked Local Hub entry alone does not establish which copy loaded.
5. Load a world and sit in a cockpit. Open **Ctrl+Alt+/ → Marigold**, close the panel, then reopen with `/mg ui`. Confirm the expected version, HUD and saved settings. Repeat on each launcher and record the platform, source, commit and results.

For a quick source smoke test alongside an installed DLL, use a temporary plugin ID and distinct name. Enable only the candidate. Use the production ID for the final check after clearing competing sources. Back up Marigold's [game data](../README.md#your-saved-data) before a fresh-install or existing-profile test.

## Submit the update

1. Merge the tested source to `master`. Generate the descriptor for the exact commit you intend to publish. If the merge creates a different commit, confirm the source and descriptor against that final pin.
2. Review the candidate with the [PluginHub update guide](PLUGINHUB-PLAN.md). Submit the manifest change with a short player-facing summary and the checks actually run.
3. After it lands, remove the candidate Local Hub from **Plugins → Sources** and keep same-ID local packages out of the scan path. Enable Marigold from the public listing, verify its version in `/mg ui`, then restore your usual development sources as needed.

[Documentation index](INDEX.md) · [Release history](history/RELEASE-HISTORY.md)
