# Marigold

Marigold adds a ship schematic and damage HUD to **Space Engineers 1**. Compare your ship with a saved baseline, spot damaged or missing blocks, and track individual systems.

**Install from [PluginHub](https://github.com/CometWorks/se1-pulsar-hub/blob/main/Plugins/Marigold.xml).** In Pulsar’s plugin list, enable **Marigold** and restart if prompted. Pulsar Legacy and Interim support Windows and Proton, including Bazzite through Proton. Native Linux Interim is unsupported.

This guide covers **Marigold 0.31.2** on `dev`. Open `/mg ui` in a world to check your installed version. If Pulsar shows an earlier build, some features in this guide may be unavailable. [Changelog](CHANGELOG.md#0312)

## Get started

1. Sit in the cockpit you want to use as the ship's orientation reference. On a fresh install, **Quick start** opens once after a few seconds. Choose **Review changes → Apply** to use the recommendations or **Skip** to leave your settings alone.
2. Type **`/mg capture`** in chat to save a **baseline** for missing-block detection. From **`/mg ui`**, you can also use **Ship → Capture this ship** and click again to confirm.
3. Use **`/mg ui`** to configure the schematic and health bars.

A baseline is the layout your ship should have. Capture records the blocks currently present, including damaged ones. If sections are already missing, use a saved baseline or import a blueprint of the complete ship.

The baseline stays fixed while you take damage and make repairs. Capture again when you want a changed ship layout to become the new reference.

### Quick start

Reopen setup with **`/mg quickstart`** or **Options → Quick start**. If you already have Marigold data, setup opens only when you ask. You can edit your choices or cancel on the review screen.

- New setups start with **Cruise bars**. Overall integrity stays visible and other systems appear after a fault. If you've saved a default display, setup selects **Keep default bars**. Choose **Ship only** to hide the system bars.
- **Default damage trail** is checked each time you open Quick start. Uncheck it before applying to turn off the global trail. Individual bar settings take priority. An update alone never enables trails.
- **Standard (GPU)** and **Weak GPU (CPU)** both select Textured Ship for the default display. The renderer applies to Textured Ship and Monochrome Ship across all ships.
- **Enable combat HUD** and **Play combat sounds** start off. If you enable combat layout switching, Marigold uses your saved layout or creates one. With Cruise bars selected, a new combat layout uses Combat bars. Otherwise it copies the default display. Rerunning setup keeps your combat actions and individual WeaponCore sound choices.

**Apply** saves these settings directly. Your baselines, custom bars and ship-specific layouts stay intact. Move or resize items in **Arrange HUD** and change individual settings at any time.

## Read your ship's condition

| Default color | Meaning |
| --- | --- |
| Faint yellow | Damaged |
| Orange | Too damaged or unfinished to function |
| Pulsing red | Present in the baseline but missing from the ship |
| Green | Added since the baseline |
| Purple | Replaced by a different block or orientation |
| Gray | Health information is unavailable |

Detached blocks count as missing, even when they are floating nearby. Switching equipment off or losing power does not make it orange.

New hits flash in their state color and repairs briefly flash green. In **Display**, use **Flash new hits and repairs** and **Pulse missing blocks** to control the effects separately.

## Make it yours

In a world, press **Ctrl+Alt+/** and select **Marigold** in Pulsar, or type **`/mg ui`** in chat. Both open the same control panel.

- **Ship** lets you show or hide the HUD, capture a baseline or import a blueprint, choose views, pause rotation, focus on systems, and read a damage report.
- **Display** controls the rendering mode, compact or expanded view, state colors and damage flashes.
- **Bars** lets you enable system bars or create bars for particular blocks and groups.
- **Combat** has the combat HUD master switch, every trigger, the timer, the PDC warning and optional combat sounds.
- **Ships** covers saved ships and versions, automatic matching, connector-docked ships and recovering alignment after cockpit loss.
- **Options** covers Quick start, language, rendering performance and keyboard shortcuts.
- **Save & share** lets you save a default or a layout for this ship, reuse a named layout, or share a layout through the clipboard.

Views follow the cockpit you're using. Marigold uses the saved cockpit to align the baseline. Under **Ship → Systems and filters**, choose a system or a quick preset and hide or dim the rest of the ship. Open **Advanced** to combine systems, set an exact opacity for other systems, or style them individually.

Under **Display → State colors**, choose a state and open **Choose color visually...**. The color square and hue strip let you pick by eye, with original and selected swatches to compare. Exact RGB entry is available too. **Use color** applies your choice. **Cancel** or **Back** discards the selection.

Use **More options** under Display and Bars, or **Advanced** in Systems and filters. Use **Arrange HUD** to drag elements, resize bars, or type exact percentages. Set the schematic's background width and height, then enable **Scale background with ship** if you want both dimensions to follow **Ship scale**. Choose **Preview HUD** to inspect the layout at its actual size and **Return to editor** to keep editing.

In **Arrange HUD**, **Apply layout** saves custom bar changes with their ship. To keep the schematic and system bar layout, open **Save & share** and select a save destination. **Save as my default** sets your layout for other ships. **Save for this ship** keeps a separate layout for the ship you're in.

When a ship has a saved layout, **Use on reconnect** lets you choose **My default** or **This ship's layout**. The choice applies immediately and is remembered for that ship. **Reload saved layout** reapplies the selected layout after unsaved edits. Use **Load my default now** when you want to try the default temporarily.

Under **Named layouts**, enter a **Layout name** to save a reusable copy. Select an existing name from the dropdown to load it. **Copy or paste layout** shares display settings such as schematic and standard health-bar layouts, colors and filters. Custom bars and default bar rules are excluded from clipboard sharing. After pasting, save the result as your default or for this ship if you want it to load automatically.

Shortcuts are optional and start unbound. English and Spanish are available, with English fallback for some messages.

### Arrange and reuse your HUD

Compact and expanded views each keep their own position, ship size, background size and opacity, so arranging one does not change the other. **Reset HUD layout** resets only the view you are using.

Right-click an element in **Arrange HUD** to select its properties without moving it. Hold Ctrl and click other elements to move them together. Hover over the element list for shortcuts.

| Shortcut | Action |
|---|---|
| Ctrl+Z / Ctrl+Y | Undo or redo up to 50 edits |
| G / L | Toggle snapping or lock dragging for the selected element during this session |
| M | Match selected bars to the primary bar’s size |
| H / V | Space three or more elements horizontally or vertically |
| Ctrl+C / Ctrl+V | Copy and paste a bar’s dimensions, labels, opacity and damage trail |

Use **Save & share** to try starter bars. Cruise keeps Overall visible. Combat also keeps Power, Thrusters and Offensive visible. Other system bars appear during faults and briefly after repair. Both presets replace only system bars after confirmation.

Under **Named layouts**, preview placement or select a saved layout and enter an unused name to rename or duplicate it. Deleting a named layout leaves your current, default and ship layouts alone. To share a file, copy its text file from the `presets` folder inside [your saved data](#your-saved-data). The recipient can place it there under an unused name and reopen Named layouts.

## Watch your systems

**Show when** lets you hide healthy bars, show only non-functional or missing blocks, set an integrity threshold, wait five seconds after repair or show bars only in combat. Individual bars keep their slots when hidden. Arrange HUD shows all enabled bars.

### Combat layouts and alerts

On the **Combat** page, **Enable combat HUD** is the master switch. Leave it off to keep your usual HUD. When it is on, enable **Expand schematic during combat**, **Use combat layout**, or both. Switching layouts alone keeps your current compact or expanded view. In **Arrange HUD**, the button at the top left switches between **Cruise HUD** and **Combat HUD**, so you can arrange each one directly. Custom bars you change in the Combat HUD view look different only in combat; the rest keep following their normal look. **Arrange combat HUD** on the Combat page opens Arrange HUD on that view.

Fresh setups have **Enable combat HUD** off. **Use combat layout** and all six triggers are preselected. Arrange and apply a combat layout before using it. Expansion stays off unless selected. Combat-only bars, critical system alerts, sounds and PDC warnings require the master switch. [Set up a combat layout](docs/COMMANDS.md#combat-layouts-and-alerts).

**Include neutral grids** lets owned neutral contacts reported by WeaponCore trigger enemy detection and its optional sound. It starts off. Friendly and unowned grids are excluded.

The optional PDC warning flashes when WeaponCore detects an enemy or incoming locked projectile and a point defense weapon on your grid is switched off. It does not check ammunition or the Projectiles toggle. To use alerts without changing your view, enable the combat HUD and turn off both layout switching and expansion. Use `/mg hide` to silence both until you show Marigold again.

Optional system warnings trigger when integrity drops below 25%. For segmented custom bars, **Warn below per segment** checks each member even with percentages hidden. Other custom bars use **Warn below total integrity**. Choose 25%, 50% or 75%. Warnings that arrive during the five-second cooldown appear together when it ends. Repairs cancel pending warnings. If a block’s integrity is unreadable, threshold bars stay visible and warnings wait until the group is definitely below the threshold.

### Damage trails

Turn on **Bars → Default damage trail** to see a pale strip where health was just lost. The strip drains away over a second and clears on repair. The default saves immediately for all ships.

To override the default, select a bar and change **Damage trail**. Toggle it back to match the default to follow future changes again. **Display type → Segmented** still gives you one reading per block or system, with optional percentages.

Use **Arrange HUD** to set different trails for cruise and combat. A custom bar in combat follows its cruise setting until you change it. Save cruise system bar changes through **Save & share**.

### System bars

Enable health bars under **Bars** for **Overall, Armor, Power, Thrusters, Utility, Cargo, Offensive and Tools**. They start hidden, and each can be moved, resized or faded independently. You can hide the ship schematic and keep only the bars.

In **Arrange HUD**, **Show label** controls whether a bar shows text. With it on, enable **Simple label** to show just the title. The Power bar still shows captions for its enabled sections.

Use **Bar colors** to choose a healthy color or match the schematic outline. Split **Power** into Reactors, Batteries and Solar to see each source separately. Unselected sources stay in Other.

| Display type | What you see | Available for |
| --- | --- | --- |
| **Block states** | How many blocks are healthy, damaged, non-functional, missing or unreadable | All bars |
| **Integrity** | One block’s remaining health | Single block |
| **Combined integrity** | Total remaining integrity divided by total maximum integrity | Systems and groups |
| **Segmented integrity** | One slot per system on Overall or per block on other bars | Overall, systems up to 100 blocks, groups up to 512 blocks |
| **Individual integrity** | A separate bar for each block | Groups up to 100 blocks |

In integrity modes, fill shows remaining health and color shows the block’s state. A missing drive contributes zero. A question mark means a reading is unavailable. Higher-capacity blocks contribute more to the combined percentage.

### Custom health bars

Under **Bars → Add custom bar**, choose **Single block** or **Terminal group** for a fixed baseline list. Choose **Name match** for a live list. Open **Block or group** to inspect the matching names and grid coordinates. Enter `Drives;PDC Improv` to match either name on the controlled grid, including blocks added later. [Pattern examples and limits](docs/COMMANDS.md#custom-bars).

To reuse a group or name match, position it in **Arrange HUD**, apply, then choose **Save & share → Save as my default** for all reusable bars or **Edit bar → Add to default layout** for one. Ships using your default inherit the rule once they have a baseline and matching blocks. A ship bar with the same name takes priority. Remove inherited rules under **Manage custom bars**.

Single blocks default to **Integrity**. Groups of up to 512 blocks default to **Segmented integrity**. New segmented custom bars show percentages when space permits. Set **Segments per row** to 6 for two rows of six PDCs or 4 for three rows of four. Use **Combined integrity** for larger groups. If each segment has fewer than four pixels, the bar temporarily shows the combined value. Widen it in **Arrange HUD** to see the segments again. Existing bars keep **Block states** until you change them.

For three drives, use **Edit bar** to put them in port, center and starboard order. Set a HUD name for each individual bar without renaming blocks in the terminal. In **Arrange HUD**, drag the stack as one unit, adjust bar size and spacing, or switch to horizontal.

Damage and repairs update automatically. Destroyed members stay counted as missing until repaired. After adding or removing members in a terminal group, use **Update tracked blocks** if you want the bar to follow the changed list.

**Duplicate** previews a copy using the original bar’s live readings. Edit the copy without changing the original.

To reuse group bars, choose a saved ship under **Copy group bars from** and confirm **Match groups**. Marigold looks for exact terminal group names on your current ship and adds compatible bars in order, up to 16 bars per ship. The summary shows how many were added or skipped and why. Existing bars keep their members.

Use **Save bar** to keep edits or finish duplicating a bar. **Match groups** saves the imported bars when you confirm. Capturing or importing a new baseline starts a new set of custom bars. The previous set stays with the archived baseline version.

## Return to your ship

Open **Ships → All saved ships** to search up to 64 profiles by name or sort by last use. Select one ship to rename or load it. Select several to review and confirm a batch deletion. Each ship can keep up to 64 saved baseline versions. The ship library and each ship’s version library have separate limits of 250,000 blocks and 64 MiB. A library can fill before it reaches 64 entries.

Saved ships survive restarts and reconnects. Automatic matching tries to match your ship to its saved baseline, including after server transfers. Identical ships or major refits may need manual selection under **Ships → All saved ships**.

Use **Ships → Saved versions** to keep named baselines such as Original or Before refit. You can save, rename, restore or replace versions. Capture and blueprint import preserve the previous baseline automatically. If you reach 64 versions, delete an unwanted version before saving another.

If the original cockpit is gone, open **Recovery tools**. Drag the preview to look around and scroll to zoom; these affect only your inspection view. The X/Y/Z controls adjust the baseline alignment. Inspect it before accepting. Back, Close or Escape ends an unaccepted preview.

## Import a blueprint

Open **Ship → Import blueprint → Find blueprint**. Search any combination of **Local, Workshop and Cloud**, load a result, choose its grid and cockpit, then preview the alignment before accepting it. Press **Escape** or choose **Close** to discard the draft and return to your previous baseline.

Workshop search checks cached item folders first. A **Partial results** heading means some files or folders were skipped. Workshop search checks up to 10,000 folders and 500 blueprint files. If a blueprint is missing, try its full file path. Plain or gzip-compressed XML `bp.sbc` files are supported; protobuf-only and archived formats are not. You can also provide an XML file path. See [blueprint formats](docs/BLUEPRINT-FORMATS.md) for details.

## Performance and connected ships

In Options, **Use GPU for HD Wireframe (experimental)** is optional. For a textured or monochrome ship, leave each system on **Normal** to show its model or choose **Wireframe** to trace that system with lines.

Set **GPU preview limit** in Options to 15, 24 or 30 FPS. Use `/mg diagnostics` to copy renderer settings, version and HUD timings to your clipboard. It excludes names, paths and raw log messages.

Filled displays can cost more FPS on large, heavily damaged ships. Choose **Outlines only** under **Display → Rendering mode** for lighter rendering. This leaves bar readings unchanged. Damage pulse settings are under **Display**.

**Monochrome Ship** uses the same models in your healthy block/wireframe color, with depth shading and separate damage colors. Choose it in the rendering menu and adjust the healthy block color in the color settings.

**Textured Ship** uses **GPU (experimental)** when you have no saved renderer preference. Choose **CPU** under **Options → Performance → Textured Ship renderer** to save a different preference. Use `/mg stats` to check the active renderer, preview resolution and update rate.

**Show connector-docked ships** on the Ships page is off by default. Docked ships can show damage against their own saved baselines. The station's baseline and health bars cover the station itself. The controlled grid must be static and each grid in the connector chain must pass a [personal or faction ownership check](docs/COMMANDS.md#station-mode-and-automatic-association).

Wireframe modes draw from block bounds. **Textured Ship** uses available models, paint and textures, with simpler shapes where needed.

## Install a local package

**Back up before upgrading.** Close the game and copy the entire [saved data folder](#your-saved-data) somewhere outside Marigold. Custom bar trail overrides use profile format 9 or later. Existing format 10 profiles from 0.31.1 remain readable. Changing only the global trail leaves profiles untouched. To switch back, close the game and restore your backup from before the upgrade. Keep newer data separately.

Use the package for your launcher. [Build instructions](docs/RELEASE.md#build-and-check)

1. Close Space Engineers.
2. Copy `plugin.dll`, `plugin.pdb` and `plugin.xml` from the package into the matching folder:
   - Legacy: `%APPDATA%/Pulsar/Legacy/Local/Marigold`
   - Interim: If `%APPDATA%/Pulsar/Interim` exists, use its `Local/Marigold` subfolder. Otherwise use `%APPDATA%/Pulsar/Legacy/Local/Marigold`. Creating a separate `Interim` directory switches the launcher to that data directory.

   An existing `MarigoldDev` folder also works. Keep one Marigold package in the scanned folder. For a portable Pulsar install, use the equivalent folder under the launcher directory.
3. Start Pulsar, enable Marigold and restart if prompted. Sit in a cockpit and open **`/mg ui`**. Check the version before testing. Move the local package outside Pulsar’s `Local` folder before switching back to PluginHub.

On Bazzite, a player using Pulsar Legacy from the game's Steam folder confirmed this local plugin path. Put the three files in `~/.local/share/Steam/steamapps/common/SpaceEngineers/Pulsar/Legacy/Local/Marigold/`. On Bazzite, `~` can resolve to `/var/home/<username>`. If Steam or Pulsar is installed elsewhere, use the `Legacy/Local` folder under that Pulsar install.

Both editions use the same Marigold profiles and settings when Space Engineers uses the same game data folder.

If Windows blocks a trusted downloaded package with error **0x80131515**, unblock the ZIP in Properties before extracting it, or unblock the installed DLL.

### Your saved data

Profiles and settings live in **`<game user data>/Storage/Marigold`**. Normally this is **`%APPDATA%/SpaceEngineers/Storage/Marigold`**. A custom `-appdata` location has its own data. Back up this folder before upgrading or moving computers.

Deleting a ship moves its saved versions and display settings into `deleted-ships/<profile ID>`. Restoring its profile database brings those files back without replacing newer copies. Deleting the same ship again archives its latest settings.

**Recovery lasts until the next successful save of the main profile database**, even if you save a different ship. That save replaces `profiles.bin.bak` and clears expired ship archives. Restarting the game or saving display settings alone does not expire them. For long-term recovery, back up the entire Marigold folder before deleting ships or upgrading. An old copy of `profiles.bin` alone cannot restore expired files.

## Help and feedback

Start with **`/mg ui`**, or see the [command reference](docs/COMMANDS.md). `/marigold` is an alias; `/m` belongs to the game's whisper command.

[Report a problem](https://github.com/Taeleus/Marigold/issues) with your version, what happened and a screenshot if useful.

[Changelog](CHANGELOG.md) · [Documentation](docs/INDEX.md) · [Roadmap](ROADMAP.md) · [Performance testing](docs/PERFORMANCE-TEST.md) · [Building from source](docs/RELEASE.md)

Marigold is available under the [MIT License](LICENSE).
