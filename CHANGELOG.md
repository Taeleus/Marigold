# Changelog

Changes to Marigold, newest first. This log includes local development builds and PluginHub releases. Early entries were reconstructed from development and test records.

See the [roadmap](ROADMAP.md) for planned work.

## 0.31.2

- Removed Pips and the bar style menus. Bars use continuous fills. **Damage trail** stays available globally, per bar and in **Arrange HUD**. Older Pips settings retain their trail choice. Segmented bars keep their rows and percentages.
- **Quick start** recommends Cruise bars for new setups and keeps saved default bars on reruns. **Default damage trail** starts checked each time. Only **Apply** changes your settings. Updating alone leaves trails as you had them.
- Rerunning setup preserves custom alert sounds, individually enabled cues and expansion-only combat HUDs. The review shows the actual active cues.
- Fixed a combat bar override that could disappear after editing both views in one Arrange HUD session.

## 0.31.1

- **Damage trail** is now a checkbox. Combine it with **Solid** or **Pips** in **Bars** and **Arrange HUD**. Saved choices from 0.31.0 keep their fill and trail settings.
- Pips share a single grid across colors, power sources and trails. Each numbered segment gets one uninterrupted cell.
- Saving a custom bar with both Pips and Damage trail requires profile format 10. Changing the global default alone leaves profiles untouched. [Back up your data](README.md#your-saved-data) before testing.

## 0.31.0

- Choose **Solid**, **Damage trail** or **Pips** in **Bars**. Set one default for all ships or override individual bars, including in **Arrange HUD**. Existing setups keep their appearance.
- Damage trails follow each visible reading. Pips use the same spacing as segmented integrity and adapt to the available width. Both retain the existing state colors, values and alerts.
- Saving a custom bar with a style override uses profile format 9. [Back up your data](README.md#your-saved-data) before testing.

## 0.30.6

- Quick start and Keyboard shortcuts now show punctuation and number keys as you would type them, including `Ctrl+\` and `=`. Existing bindings keep working.

## 0.30.5

- Added **Quick start** for new pilots. Choose a renderer, starter bars, a combat layout and optional WeaponCore sounds. Review the changes before applying or skip to keep your settings.
- Reopen setup from **Options** or `/mg quickstart`. Existing installations keep their settings and skip the automatic prompt.

## 0.30.4

- Open Marigold from Pulsar's **Configure a plugin** menu with **Ctrl+Alt+/** in a world. The existing chat command opens the same panel.

## 0.30.3 — Development build

- Segmented custom bars warn per member even when percentage labels are off. Alerts also follow the correct block after baseline realignment. Other modes keep group thresholds.
- Skip per-block system samples for disabled bars and inactive layouts. Arrange HUD previews and active segment alerts still receive the data they need.
- Clarified combat defaults and PDC warnings. The master switch starts off with all six triggers preselected. PDC warnings require the master switch, a recent threat and a switched-off PDC. They ignore the Projectiles targeting toggle.

## 0.30.2 — Development build

- Set segments per row and percentages directly in Arrange HUD for cruise and combat.
- Existing single-row combat overrides inherit cruise wrapping until you set a different combat row width.

## 0.30.1 — Development build

- Inspect matching block names and positions. Spaces work like wildcards between search terms.
- Wrap segments into rows. New segmented custom bars default to percentages. Individual stacks and segmented systems now support 100 blocks each.
- **Save as my default** includes terminal groups and name rules from the current ship. Save again on the original ship to carry existing rules over.
- Manual cruise yields to new combat triggers even during an active return timer.

## 0.30.0 — Development build

- Opt into neutral grid detection for WeaponCore combat triggers and the enemy sound.
- Choose **Name match** for custom bars that follow terminal names as blocks are added or renamed. Saving a live rule requires profile format 8. Back up before testing.
- Choose **Segmented** for Overall or systems with up to 32 blocks. Percentages and warnings work per segment.
- Copy a group or name rule to your default layout and reuse its position on other ships. Ship-specific layouts and same-name bars take priority.

- **Enable combat HUD** starts off and now pauses combat-only bars, combat sounds, PDC warnings and critical system alerts as well as layout changes.
- New setups preselect **Use combat layout** and all six triggers. Expansion stays off. Enemy and torpedo sounds start muted with **Notification 2** and **Lock acquired** selected. Saved preferences are preserved.

## 0.29.9 — Combat HUD, integrity bars and saved ships

Since 0.17.17, Marigold has gained a six-page menu, individual and grouped integrity bars, separate cruise and combat layouts, optional WeaponCore alerts and a larger saved ship library. [Back up your data](README.md#your-saved-data) before upgrading. Saving an older profile database converts it to format 7, which 0.17.x cannot read.

### Fixes since 0.29.8

- Moving to another grid clears manual combat view. Hiding Marigold pauses PDC warnings and combat sounds.
- Custom bars keep following cruise when you edit both layouts together, unless you change that bar in combat.
- Upgrading from 0.29.7 keeps your combat actions, triggers, timer and system alerts. The combat HUD switch starts on only if you previously enabled automatic expansion or layout switching.
- Restored access to systems and filters and the damage report. Updated navigation focus and saving hints.

## 0.29.8 — Menu rebuild, combat layouts and PDC warning (development)

- The menu now has six pages. Ship handles capture and import. Display controls rendering and pulses. Bars brings system and custom bars together. Combat has the timer, triggers, PDC warning and sounds. Ships manages saved ships and matching. Options covers language, performance and shortcuts. The interactive block inspector is parked for now.
- In Arrange HUD, switch between Cruise HUD and Combat HUD to edit each directly. Combat can give individual custom bars their own appearance and warning thresholds.
- Compact and expanded schematics remember separate positions, scales, background dimensions and opacities. Expanded scale now reaches 100%.
- **Enable combat HUD** and automatic expansion start off. **Use combat layout** starts checked once a layout exists and requires the master switch. The optional cruise/combat shortcut works until automatic combat status changes.
- WeaponCore can trigger combat when it detects hostile grids or reports incoming locked projectiles. Optional sounds and a flashing warning for switched-off point defense weapons work independently of layout switching. PDC detection uses WeaponCore’s projectiles-first targeting order and ignores the current Projectiles toggle.
- Segmented bars can show percentages and warn per member. Visibility thresholds use the weakest member while individual numbers fit and the group average otherwise. Selecting a visibility rule enables the bar.

## 0.29.7 — Combat HUD (development)

- Choose whether combat expands the schematic, switches to a saved layout, does both or leaves your HUD alone. Both changes are off by default.
- Combat can start on a shared WeaponCore lock, weapons fire or damage. Automatic turret fire is optional. Combat-only bars use the same triggers and return timer. Existing automatic HUD setups keep their damage-only trigger.

## 0.29.6 — Earlier release candidate

This candidate includes the changes since 0.17.17, including integrity bars, saved ship management, interactive inspection and combat layouts. [Back up your saved data](README.md#your-saved-data) before testing. Saving upgrades older profile databases to format 7.

- If a backup or reconnect preference file is temporarily locked during recovery, Marigold retries on the next load before activating the restored layout or version history.

## 0.29.5 — Deleted ship cleanup (development)

- Deleting a restored ship again now archives its latest layout and saved versions, including the correct reconnect setting.
- Deleted ship files follow the rolling profile backup. The next successful save of the main profile database clears expired archives. Back up the full Marigold data folder before upgrading if you need older archives.

## 0.29.4 — Stabilization (development)

- Queued integrity warnings disappear when a custom bar stops being tracked. Active bars still warn during sustained damage.
- Workshop search checks up to 10,000 folders. Partial results stay marked even when the search returns no matches.
- Deleting a ship archives its saved versions and layout. Restoring the profile brings them back without replacing newer files.
- Renaming or duplicating a missing layout now shows a short message without exposing the file path.

## 0.29.3 — Stabilization (development)

- Warnings that arrive during the five-second cooldown wait their turn. Repairs cancel pending warnings. Threshold bars stay visible when integrity is uncertain.
- Blueprint searches check top-level folders first and flag incomplete results.
- Restore backups for saved versions and recovery alignments with `/mg recover`. Deleted ships now free their recovery slots, and a full version history explains how to make room.
- Shortcut save errors leave your previous binding intact. Named layouts support capitalization changes. One damaged preference file no longer prevents other settings from loading.
- Added missing Spanish labels in inspection and custom bars.

## 0.29.2 — HUD and group import fixes (development)

- Keep damage fills visible on systems set to Wireframe in Textured Ship and Monochrome Ship. Other systems still follow the hull surface.
- Match groups now adds compatible bars up to the available limit and reports skipped groups.
- Preview a duplicate alongside its original before saving. The duplicate uses live readings and keeps its own layout.

## 0.29.1 — Candidate verification (development)

- Reduce memory use when checking health and opening inspection on large grids.
- Add a repeatable dual-launcher package check and an optional 50,000-block damage and inspection probe.

## 0.29.0 — Damage transitions (development)

- Functional hits now activate combat too. Brief state-colored flashes mark new hits and green flashes mark repairs. Disable them in Settings. Persistent damage colors stay unchanged.

## 0.28.0 — Model detail and surface stability (development)

- Prefer a finer model for rounded parts and reserve detail for panel surfaces within the triangle limit. Solar mesh reduction preserves the thin axis.
- CPU previews blend adjacent texture samples. GPU previews use stronger filtering at shallow angles.

## 0.27.0 — GPU wireframe and system overrides (development)

- Enable GPU for HD Wireframe in Settings to draw the schematic through the GPU overlay passes. The CPU view remains available while waiting for output.
- The original default system style is now called Normal. Select Wireframe to show a system as lines within a textured or monochrome ship.

## 0.26.0 — Inspection on large grids (development)

- Dense views switch to a bounded overview. Zoom or isolate a deck for individual footprints. Toggle hull context to see a dim silhouette behind the layer.
- Selecting a block lists its current terminal groups on the controlled grid.

## 0.25.0 — Combat layout and alerts (development)

- Save a separate combat HUD and enable it on damage. It temporarily overrides ship placement, appearance and system bars while preserving the active renderer, filters and custom bars. Opening the panel shows your normal layout.
- Set a 25%, 50% or 75% integrity warning per custom bar. Warnings share a five-second cooldown. Profile format 7 retains these rules.

## 0.24.0 — Reusable custom bars (development)

- Duplicate a bar into an editable draft. Cancelling leaves the original alone. Editing a member or switching display type keeps unsaved changes.
- Match group bars from a saved ship by exact terminal group name. Confirm before adding new bars. Existing bars keep their membership.
- First-time pilots get a one-time chat hint about capture and blueprint import.

## 0.23.1 — Starter bars and inspection controls (development)

- Try Cruise or Combat system bars in Save & share. Click the same preset twice to replace system bars. Save the result to keep it.
- Scroll through layers in Slice mode. Hold Shift to move ten layers at once.

## 0.23.0 — Ship inspection (development)

- Open Overview → Inspect blocks for an orthographic snapshot of your controlled ship against its baseline. Pick, isolate, highlight or track a block. Rotate, pan, zoom and step through X/Y/Z layers here only.
- Views above 6,000 visible blocks prompt for a slice or zoom before drawing. Reopen to refresh damage.

## 0.22.0 — Conditional health bars (development)

- Set visibility per bar, including each member in an individual stack. Choose damage, disabled or missing blocks, integrity thresholds, a five-second repair grace period or a combat timer. Arrange HUD keeps enabled bars visible.
- Opt into automatic expansion after new hits and critical system warnings in Settings. The combat timer defaults to 30 seconds when expansion is off.
- Profile format 6 saves custom visibility rules. The first upgrade keeps the old database beside profiles.bin as a versioned backup. Back up the whole Marigold folder before switching builds.

## 0.21.0 — Expanded display and diagnostics (development)

- Expanded ship scale grows through 70%. Set a GPU preview limit of 15, 24 or 30 FPS under Settings.
- Use /mg diagnostics to copy version, renderer settings and HUD timings without names, paths or log contents.

## 0.20.0 — Arrange HUD tools (development)

- Undo and redo up to 50 edits. Right-click an element to select it without dragging.
- Ctrl+click additional elements to move them together. Press H or V to space three or more elements evenly, M to match bar sizes, G for snapping, L for a session drag lock and Ctrl+C/V to copy bar styling.

## 0.19.0 — Layout library (development)

- Find capture and import on Overview. Use the five main pages or open Save & share directly.
- Preview placement, rename, duplicate or confirm deletion of a named layout without changing your current display.

## 0.18.0 — Integrity bars (development)

- New custom groups start with one integrity segment per block. Single blocks start with a percentage. Existing bars keep their display type.
- Choose combined integrity on system or custom bars. The fill tracks remaining hit points and colors follow your existing block states.
- Show up to 32 individual bars in a group. Edit member names and order, then arrange the stack vertically or horizontally in Arrange HUD.
- Horizontal stacks adapt to the available space. Partial integrity readings near zero or full show `<1%` or `>99%`.
- Spanish saved-ship controls distinguish clearing a selection from deleting ships and show how many profiles will be removed.
- Older profiles load in this build. Back up your profiles before testing if you plan to return to 0.17.x. Older builds cannot read the new profile format.

## 0.17.18 — Profile and editor fixes (development)

- Manage up to 64 saved ships and 64 versions per ship. Search or sort in Saved ships, rename one ship or delete several after confirmation.
- Fixed a crash when typing in group search. Saving or canceling a custom bar returns to the list.
- Named layouts can contain periods. Flight.1 and Flight1 remain separate.

## 0.17.17 — Monochrome Ship

[Published through PluginHub on November 29, 2026 (UTC)](https://github.com/StarCpt/PluginHub/pull/413)

- Added **Monochrome Ship** to the rendering choices. It shows ship models in your configurable healthy block/wireframe color, with depth shading.
- Supports CPU and GPU rendering, existing opacity controls, and separate damage colors.
- The selected mode and color are saved with display layouts.

## 0.17.16 — November 18, 2026

- Earlier local Windows packages for Legacy and Interim passed in-game testing. Installation from the published PluginHub listing remains unverified. [Merged release](https://github.com/StarCpt/PluginHub/pull/362)
- Station mode is available on static grids. It shows owned or faction-shared docked ships and updates when access changes or grids merge. It keeps a matched baseline through ordinary undocking so redocking a damaged ship can still show its missing blocks.
- Station mode pauses ownership scans while the HUD is hidden and refreshes access before showing docked ships again or reporting on them. When the HUD returns, it rebuilds docked ship positions and damage markers, including ships that moved to another berth while hidden.
- HD Wireframe limits pulse-only redraws to 30 Hz. Ship rotation, damage changes and layout edits still update as they happen.
- GPU Textured Ship reuses shaders and render states when you switch ships or display modes, avoiding recompilation on those transitions.

## 0.17.15 — November 11, 2026

- The ship wireframe and damage markers stay visible while GPU Textured Ship is loading or cannot draw. The textured view takes over as soon as a frame is ready.

## 0.17.14 — GPU test build

- Textured Ship uses GPU by default when no renderer preference has been saved. A saved CPU choice still takes precedence.

## 0.17.13 — GPU test build

- GPU mode keeps its HUD textures available to queued draws after leaving a seat or resizing the preview.

## 0.17.12 — GPU test build

- Preferences lets you select CPU or **GPU (experimental)** for Textured Ship. The choice applies across ships and CPU is the default.
- The GPU preview uses shared meshes, hardware texture filtering, and the hull depth to shade obscured damage. Expanded previews can reach 1,536 px.
- `/mg stats` identifies the renderer and shows the preview resolution and update rate.

## 0.17.11 — November 11, 2026

- Expanded Textured Ship can render at up to 1,024 px. It reduces resolution for dense views and keeps the previous image visible while the new size renders.
- Textured Ship uses prefiltered texture levels for small or angled details to reduce speckling during rotation.

## 0.17.10 — November 11, 2026

- Textured Ship gives larger models more room in the triangle budget so parts such as Canterbury drives keep their rounded shape on crowded grids.

## 0.17.9 — November 11, 2026

- Textured Ship gives complete block models priority over armor tiles and clears unused model cache entries so large, heavily modded ships can keep more of their functional parts visible.
- Overlapping faces at the same depth draw in a consistent order to reduce flicker during rotation.

## 0.17.8 — November 10, 2026

- Linked background sizing keeps its proportions after reaching a size limit, including after saving and reopening the layout.
- The custom-bar editor explains how to return to **Arrange HUD** and keep your edits.

## 0.17.7 — November 10, 2026

- Closing Marigold with **Escape** or **Close** ends an unsaved blueprint preview and returns the HUD to its previous baseline.

## 0.17.6 — November 7, 2026

- In **Arrange HUD**, **Scale background with ship** lets the background follow **Ship scale** while keeping the proportions you set with **Background width** and **Background height**. New layouts start linked. Existing layouts keep their independent sizing.

## 0.17.5 — November 6, 2026

- **HD Wireframe** reuses the last image while the view and damage indicators are still. Rotating, changing the layout or animating damage still refreshes the image.
- **Textured Ship** transforms only the vertices used by the preview. It also checks model data before allocating preview meshes and falls back to painted shapes when a model cannot be read safely.
- **Arrange HUD** updates its preview even when the regular HUD is hidden. Long ship labels shift left as needed to fit along the right edge.

## 0.17.4 — November 6, 2026

- Arrange HUD uses the ship background to set the selection box and how far the display can move. A shorter background can sit lower at the same ship scale.
- The ship label follows the background's lower edge, including when the background is shorter than the model viewport.
- **Simple label** shortens the Power bar's heading and keeps the enabled section captions.
- **Standard** offers quick system selection and Hide or Dim controls. **Advanced** lets you combine systems, set exact background opacity and style individual systems. Exact RGB entry is in the color picker.

## 0.17.3 — November 6, 2026

- The HUD menu groups related controls. **Standard** shows everyday actions, and **Advanced** reveals fine rotation, rendering detail, system styles and diagnostics.
- **Arrange HUD** accepts typed percentages alongside sliders. Adjust the schematic background width and height independently of ship scale.
- Health bars can show full status text, just the title, or no label. **Apply layout** saves custom bar changes directly with the ship profile so they can carry across reseating and server transfers.
- **Ship display** lists **Textured Ship** above **HD Wireframe**, which is still the default. The two fault-only rendering modes are removed from the menu. Saved fault modes load as HD Wireframe or Outlines only.

## 0.17.2 — November 5, 2026

- **Save & share** separates **Save as my default** from **Save for this ship**. Ship layouts keep custom bar positions and sizes.
- **Use on reconnect** lets you choose which layout the ship loads. It applies the choice immediately and remembers it for that ship. **Reload saved layout** restores the selected layout, and **Load my default now** lets you try the default temporarily.
- **Named layouts** lists your saved presets in a dropdown. **Copy or paste layout** has its own clipboard page.
- Changing language or automatic matching preserves your saved default layout.
- **Textured Ship** now follows system and damage-state filters. **Other systems opacity** dims or hides unselected systems. Missing blocks still show red markers.

## 0.17.1 — November 5, 2026

- **Textured Ship** shares its triangle budget across the grid and uses simpler textured meshes for dense parts.
- Rotating previews render faster by sharing vertices across faces. The preview reuses its mesh when the ship's render data is unchanged.
- `/mg stats` reports preview FPS separately from mesh build and raster times.

The Legacy station retest reached **768 px at 16.5 preview FPS** with zero reported painted box replacements. [Performance results](docs/PERFORMANCE-RESULTS.md)

## 0.17.0 — November 5, 2026

- Use **Arrange HUD** to drag the ship display, system bars, and custom bars into place. Select an element to adjust its size, opacity, or visibility in the live preview. Drag a bar's corner to resize it directly.
- Choose **Apply layout** to use your edits or **Cancel** to discard them. Use **Save display** to keep the layout and **Save for this ship** to keep custom bar edits.
- **HD Wireframe** is the new default, with sharper outlines and fill edges during rotation. **SD Wireframe** offers the original display.
- **Textured Ship** uses the ship's models, paint, and available textures, including modded Expanse drives. Damage behind the hull stays visible at lower intensity. The opacity slider fades the ship and damage fills together while keeping the outlines visible.
- Turn off **Show ship label** to hide the text below the schematic. With the label hidden, the display can sit flush with the bottom edge in both compact and expanded views.
- The Pulsar plugin list shows **Marigold**. The version appears inside the control panel.

## 0.16.1 — October 28, 2026

- Fixed connector undocking briefly marking an unrelated live block as missing. Genuine removals still update immediately, and stale notifications cannot erase a replacement block.
- Fixed the Spanish control panel failing to open for short bracketed names such as `[ ]`.

## 0.16.0 — October 28, 2026

- Rebuilt the control panel around six persistent sections: Ship, Baselines, Ship display, Health bars, Preferences and Save & share.
- Replaced dense setting/value menus with labeled forms, grouped actions and scrolling pages. Longer help text wraps, and empty lists explain the next step.
- Added a full HUD preview with **Return to editor**, preserving the editor's fields and custom-bar draft. Ordinary editing pages keep the ship preview away from form controls.
- Made save behavior clearer for display settings, custom bars, baselines and shortcuts. System selection now uses checkboxes, and baseline/version actions have clearer instructions.
- Expanded Spanish labels and help text. Existing profiles, commands, damage tracking and saved data formats are retained.

## 0.15.1

- Added a visual color picker for schematic states and healthy health bars. Choose a color with the hue strip and color square, compare it with the original, or enter an exact RGB value.
- Fixed the custom-bar search box overlapping the **Find** button.
- Renamed the group action to **Update tracked blocks**. Damage and repairs update automatically; this action only changes which group members the bar tracks.

## 0.15.0

- Keep other systems visible as faint outlines when focusing on a system. Their opacity is adjustable, including fully hidden; fault-only modes remain available.
- Make fresh orange/red alerts easier to distinguish using synchronized brightness changes within their own colors. Yellow stays steady, and the ongoing missing pulse remains gentler.
- Choose the healthy health-bar color or match it to the schematic's healthy outline.
- Add custom health bars for one named block or an existing terminal group. Saved membership keeps destroyed blocks counted until repair or an explicit group refresh.
- Save custom-bar names, visibility, layout and membership with ship profiles and baseline revisions, preserving alignment through recovery.
- Label ambiguous controls and give Power sections their own page, removing overlap with the status area.
- Reformat the source, tests and build files for readability without changing existing behavior.

## 0.14.16

- Uses only the game's selected user-data folder for all Marigold data. Removed automatic migration and old-location detection; leftover files elsewhere are ignored.
- Simplified the review-fix test checklist to ordinary launch, saving/restart, Local blueprint search and logging checks.

## 0.14.15

- Moved profiles, preferences, shortcuts, presets, versions and recovery data under the game's selected user-data folder, honoring custom `-appdata` locations.
- Local blueprint search now follows the game's own local blueprint folder.
- Initially included automatic import for existing testers; that development behavior was removed in 0.14.16.
- Removed routine snapshot/worker rebuild messages from the game log. Requested `/mg stats` output and error logging remain available.
- Removed the redundant Harmony dependency from the Pulsar descriptor; local builds retain their compile-time dependency.
- Added the MIT license.

## 0.14.14

- Combined overlapping translucent fills of the same damage state to reduce repeated drawing, while retaining separate yellow, orange and red coverage.
- Kept pulsing and steady regions distinct. Fills may look lighter and tiny gaps may merge; outlines are unchanged.
- Added before/after fill counts to `/mg stats`. User testing found no noticeable FPS improvement, so further fine-tuning is deferred.

## 0.14.13

- New ship profiles now reuse the lowest available number. Deleting all profiles makes the next one number 1.
- Existing profiles keep their numbers and identities; reusing a number does not reuse the deleted ship's saved data.

## 0.14.12

- Automatic matching now prefers the cockpit you occupy and no longer waits for block health to stop changing. Structural changes still require stable observations.
- Corrected outline modes to use merged fault contours without translucent marker fills.
- Moved Performance options into **Customize > Preferences**, alongside missing-block and fresh-damage pulse toggles.
- Added submitted fill counts to `/mg stats`.

## 0.14.11

- Lowered the automatic matching minimum to 75% layout overlap, retaining checks for ambiguous matches and stable observations.
- Added Full display, Outlines only, Faults with fills and Fault outlines only rendering modes, saved with display settings.

## 0.14.10

- Made High detail the default for new/reset displays, while preserving saved preferences.
- Removed redundant damage outlines and duplicate shared edges, and reduced repeated rotation/pulse calculations.
- Added separate geometry and rendered-line counts to `/mg stats`.

## 0.14.9

- Added experimental Interim builds alongside Legacy builds from the same source. Interim support is not included in the initial PluginHub release.
- Corrected launcher runtime labels so Legacy lists the plugin correctly.
- Improved recovery-button sizing and spacing, fixing overlapping controls and difficult clicks.
- Added installation guidance for Windows-blocked downloaded DLLs and a repeatable performance-test procedure.

## 0.14.8

- Stopped yellow damage from pulsing and made its outlines and fill fainter, keeping orange and red easier to notice.

## 0.14.7

- Added an optional four-second alert pulse for newly damaged blocks, with a shared rhythm across the display.
- Made fresh alerts more vivid than the normal missing-block pulse. Continuous hits finish a pulse window before another hit can retrigger it.
- Kept loading an already damaged ship from producing false fresh alerts. Yellow pulsing was removed in 0.14.8.

## 0.14.6

- Added optional Reactors, Batteries and Solar sections within the Power health bar.
- Unselected power types stay in Other; all baseline power blocks still count. Choices save with layouts, presets and clipboard configurations.

## 0.14.5

- Kept yellow, orange and red fills visible across every marker page during heavy damage.
- Dense same-state regions merge instead of dropping later blocks from the highlights.

## 0.14.4

- Fixed growing missing-block counts hiding damaged and non-functional outlines during sustained combat.
- Made whole-ship fault outlines independent of marker pages. Fill coverage was extended in 0.14.5.

## 0.14.3

- Closing, backing out of or escaping recovery now ends an unaccepted preview and removes its purple ghost boxes.
- Added mouse-wheel zoom over the recovery image, affecting only the inspection camera.

## 0.14.2

- Added click-and-drag rotation to the recovery preview, allowing inspection without changing baseline alignment.

## 0.14.1

- Enlarged and centered the recovery preview above compact controls.
- Kept recovery inspection separate from the normal HUD's camera, size and saved layout.

## 0.14.0

- Improved remembered recovery matching after partial repairs and cockpit-type changes.
- Added manual 90-degree baseline rotations around X/Y/Z and an unverified manual starting point when no alignment is found.
- Added direct version renaming and clearer Save new version / Replace version actions, preserving previous contents when replacing.
- Applied system brightness/styles consistently to connector-docked context and corrected oversized coarse schematic bounds.
- Improved Spanish labels and clarified unsupported blueprint formats and their XML alternative.

## 0.13.0

- Saved accepted recovery alignments for later reconnect matching.
- Added baseline revision history, automatic preservation before key baseline changes, and source/date information.
- Added previews for restoring versions with a different cockpit anchor.
- Introduced profile format 3. Rolling back to 0.12.6 requires restoring both the older plugin and a complete pre-upgrade data backup.

## 0.12.6

- Improved recognition of modded tools, including ToolCore registrations and tools using conveyor-sorter definitions.
- Fixed classification precedence and cleanup when changing worlds.

## 0.12.5

- Recognized modded welders and grinders using generic CubeBlock definitions, including SDX2 Deep Welder variants.

## 0.12.4

- Added a separate Tools health bar for drills, welders, grinders and supported ToolCore blocks.
- Kept existing health-bar layouts when adding the new hidden-by-default bar.

## 0.12.3

- Standardized visible system names, including Offensive and Tanks.
- Grouped mechanical blocks under Utility/Other and migrated older filters/styles.

## 0.12.2

- Reworked blueprint browsing around readable blueprint titles and searchable Local, Workshop-cache and Cloud sources.
- Fixed result pagination, incorrect selection behavior and empty-search handling.
- Refreshed the saved-ship list immediately after deletion.

## 0.12.1

- Added independent schematic show/hide and sizing, allowing health bars to remain visible.
- Added clipboard configuration export/import for layouts, bars, colors and filters.
- Corrected remaining visible Weapons labels to Offensive.

## 0.12.0

- Reorganized `/mg ui` into Ship, Baseline and Customize sections with clearer navigation and page titles.
- Separated ship names from version names and clarified explicit display saving.
- Streamlined blueprint, recovery, customization and shortcut controls.

## 0.11.2

- Added WeaponCore-based detection of supported modded Offensive blocks, including PDCs, railguns and launchers.
- Kept schematic filters and health-bar classification consistent across reconnects and world changes.

## 0.11.1

- Added the Offensive health bar, separate from Utility.
- Displayed selected system/state filters beside the ship name and improved blueprint labels and control spacing.

## 0.11.0

- Added optional Overall, Armor, Power, Thrusters, Utility and Cargo health bars, hidden by default.
- Added individual positioning, sizing, opacity and labels.
- Counted baseline blocks by state, retaining missing blocks in the total and allowing repairs to return them to healthy.

## 0.10.0

- Added wreck recovery from surviving structure, with alignment previews and manual translation.
- Added HUD appearance controls, fine rotation, combined system filters and outline styles.
- Added per-ship layouts, named display presets and named baseline versions.
- Improved shortcuts, blueprint omission reporting and damage diagnostics.

## 0.9.0

- Made capture create the cockpit anchor and baseline together, treating captured blocks as fully repaired for comparison.
- Added short profile numbers and improved clear/load behavior. Numbers originally increased without reuse; 0.14.13 changes that.
- Kept missing-section outlines visible beyond the individual marker page and followed the controlled cockpit after grid splits.
- Improved saved station settings and matched docked-grid comparisons.

## 0.8.0

- Added the native `/mg ui` control panel and local blueprint picker.
- Spread block observation over updates and prioritized changed blocks to reduce repeated full scans.
- Improved user documentation and optional shortcut controls.

## 0.7.0

- Added optional connector-docked station context, off by default.
- Added conservative automatic saved-profile matching across reconnects and world/server transfers.

## 0.6.0

- Added XML-blueprint baseline import with grid/cockpit selection and accept/cancel previews.
- Added system/state filters, marker pages, expanded display and saved preferences.
- Added profile suggestions and diagnostic display modes used by early builds.

## 0.5.0

- Added persistent ship profiles and saved cockpit anchors.
- Kept baselines across sessions and added profile selection, deletion and backup recovery.

## 0.4.10

- Fixed the remaining left/right mirroring in the default/reset rotating view without changing the working plan views.

## 0.4.9

- Adjusted the default/reset starting angle to address horizontal alignment. The complete rotating-view correction followed in 0.4.10.

## 0.4.8

- Corrected left/right orientation in top and bottom views while keeping the ship's nose up.

## 0.4.7

- Corrected inverted top/bottom view presets and their aliases.

## 0.4.6

- Made any block absent from the baseline comparison red and missing, including detached sections and multiplayer observations.
- Reserved gray for unavailable or unreadable health data.

## 0.4.5

- Muted yellow outlines and increased fill transparency to make orange and red stand out.
- Clarified missing/unknown reporting; missing-state rules were refined in 0.4.6.

## 0.4.4

- Established yellow for damage, orange for structurally non-functional blocks, and gently pulsing red for missing blocks.
- Distinguished structural failure from a block simply being switched off or unpowered.

## 0.4.3

- Standardized commands on `/mg` and `/marigold` after the short `/m` alias conflicted with built-in chat behavior.
- Rewrote the plugin description to be easier to understand.

## 0.4.2

- Added translucent shading inside damaged block envelopes, behind the outlines.

## 0.4.0–0.4.1

- Introduced baseline capture and live damage comparison, with capture/clear/report commands.
- Early baselines lasted only for the session; persistence arrived in 0.5.0.
- Surviving records do not identify a separate user-facing change for 0.4.1.

## 0.3.1

- Removed the old status notification and simplified the schematic caption to the ship/grid name.

## 0.3.0

- Replaced the initial wireframe with a hull-envelope outline that merges coplanar seams and connected edges.
- Added adaptive outline detail for larger ships.

## 0.2.2

- Added cockpit-relative snap views for left, right, top and bottom. Reset restored the rotating view.

## 0.2.1

- Replaced conflicting prototype keybinds with chat controls for visibility, spin, views and zoom.

## 0.2.0

- Added the first rotating ship schematic and seamless switching between controlled grids.

## 0.1.0

- Added the initial controlled-grid HUD showing the ship name and block count.
- Updated the name immediately when the grid was renamed.

---

Detailed development and testing records are preserved in [history](docs/history/README.md). See the [user guide](README.md) for current behavior and [roadmap](ROADMAP.md) for remaining release steps.
