# Marigold commands

All Marigold commands are handled locally. Use `/mg` or `/marigold`. Space Engineers uses `/m` for whispers. Check your installed version in `/mg ui`.

## Start and save a baseline

Sit in the cockpit you want as the alignment anchor. Run `/mg capture` to create a profile and record the blocks currently present as a full-health baseline. If you already have a profile, capture preserves its anchor and archives its previous baseline in **Saved versions** before replacing it. Use **Ships → Recovery tools → Set main cockpit**, or `/mg anchor`, to change the anchor without recapturing. See [Data location](#data-location) for profile files and backups.

Automatic matching is enabled by default. After reconnecting or transferring worlds, control the ship and allow a few seconds. If you are sitting in a cockpit, Marigold checks that one. Otherwise it considers up to 16 cockpits. Automatic selection needs at least eight blocks, 75% structural overlap, stable observations, and a lead of at least eight percentage points over the next candidate. Marigold announces the selected profile. If it cannot choose, sit in the corresponding cockpit, run `/mg profiles` or `/mg profile suggest`, then `/mg profile load NUMBER`. Identical builds can tie or match the same saved layout across sessions. Matching uses the ship's blocks and cockpit layout and is independent of the ship's name and Nexus identity.

`/mg clear` removes the selected baseline but keeps its profile/anchor. `/mg profile detach` unbinds the live ship and suppresses automatic selection for it until session unload or `/mg auto retry`. `/mg profile delete ID` deletes that saved profile and frees its recovery slot. Its layout and saved versions move to `deleted-ships/<profile ID>` for backup recovery. The next successful main profile save replaces the rolling backup and clears expired archives. See [archive cleanup and recovery](../README.md#your-saved-data).

After a load error, `/mg recover` or **Restore backup** restores one pending backup at a time. Marigold checks saved ships first, then the selected ship’s saved versions, then recovery alignments. Restoring saved ships clears live bindings so you can reselect. To restore a specific ship’s version history without selecting it, use `/mg recover versions NUMBER` with its number from `/mg profiles`. Damaged originals are kept separately.

## Import a blueprint baseline

1. Sit in the intended live anchor cockpit. A prior profile or capture is optional.

2. `/mg blueprint load "C:\full path\bp.sbc"`. Wait for the load to finish.

3. `/mg blueprint grids`, then `/mg blueprint grid N` for the intended grid. Wait while Marigold prepares its block definitions.

4. `/mg blueprint anchors`, then `/mg blueprint preview N` for the matching cockpit.

5. Inspect top, bottom and reset views and `/mg report`. The preview has a purple reference outline and an explicit unsaved caption.

6. `/mg blueprint accept` saves the intended layout. Use `/mg blueprint cancel`, **Escape**, or **Close** to discard the draft and keep the previous baseline. The prepared grid remains available for another preview.

Import uses installed block definitions for multi-cell bounds and cockpit orientation. The blueprint cockpit must match the profile's anchor type, or your occupied cockpit type for a new profile. Grid sizes must match. Unavailable mod definitions are skipped with an explicit count. Marigold imports the selected grid as a full-health reference, without spawning blocks or applying scripts, inventories, or ownership. See [Blueprint formats](BLUEPRINT-FORMATS.md) for supported files and search sources.

## Display and diagnostics

| Command | Result |
| --- | --- |
| `/mg quickstart` | Reopen [Quick start](../README.md#quick-start) to choose and review HUD presets. Only Apply saves changes. |
| `/mg show`, `hide` | Show or hide all Marigold HUD elements, including health bars. Automatic matching continues. |
| `/mg spin`, `reset` | Toggle between rotation and a fixed isometric view, or restore the default rotating view and zoom |
| `/mg left`, `right`, `top`, `bottom` | Snap relative to the controller you are using. The saved anchor still aligns the baseline. |
| `/mg zoom 0.25..3`, `in`, `out` | Set or change view zoom |
| `/mg mode compare` | Comparison is always enabled; old live/reference commands also resolve to compare |
| `/mg isolate CATEGORY` | Select a system, retaining whole-ship scale |
| `/mg filter STATE` | Limit visible markers while report totals still cover the entire grid |
| `/mg page next`, `prev`, `N` | Browse up to 128 detailed markers per page, highest severity first. Whole-ship fault indicators remain visible. |
| `/mg layout compact`, `expanded` | Small side panel or larger centered panel |
| `/mg detail low`, `medium`, `high` | Outline geometry budget |
| `/mg report` | Baseline status, all change counts and visible marker page |
| `/mg diagnostics` | Copy version, renderer preference and HUD timings to your clipboard. |
| `/mg stats` | Geometry and HUD CPU timings, plus renderer, preview size and update rate for Textured Ship |
| `/mg settings save`, `load`, `reset` | Explicitly save/reload preferences, or reset in-memory defaults |
| `/mg help display`, `profiles`, `blueprint` | Topic-specific help |

Categories: `all armor conveyors thrusters weapons power tanks production cargo control tools other`. Category labels use consistent title case in the UI; `weapons` is displayed as Offensive and `other` as Utility. Gas tanks and generators appear under Tanks. Mechanical blocks are grouped under Utility, not as a separate filter. Unusual/modded definitions may also fall back to Utility.

States: `all faults missing damaged broken added replaced unknown`. `broken` means structurally non-functional; `faults` includes missing, damaged, broken and unknown. Power loss and a disabled switch do not count as structural damage.

Yellow is faint damage, orange is non-functional, pulsing red is absent from the observed grid, green is added, purple is replaced, and gray is unreadable integrity data. Reference/preview data never changes the game world.

Turn off **Display → Show ship schematic** to keep only the bars. Under **Display → Rendering mode**, choose HD Wireframe, SD Wireframe, Outlines only, Textured Ship or Monochrome Ship.

- **HD Wireframe** is the default. To try GPU rendering, enable **Options → Performance → Use GPU for HD Wireframe (experimental)**. CPU wireframe remains available while waiting for GPU output.
- **Textured Ship** shows available models, paint and textures. **Monochrome Ship** shades the models in the healthy block color. Both use **Options → Ship renderer**. GPU is the default for these views. Choose CPU to change both for all ships.
- **GPU preview limit** sets the preview target to 15, 24 or 30 FPS. Use `/mg stats` to check the active renderer.

Display preferences live in `display.txt` under the [Marigold data folder](#data-location). Saving retains the previous file as `.bak`. Marigold logs unreadable preferences and uses defaults at startup. View angle, spin, and marker page reset each launch.

## Station mode and automatic association

`/mg station on|off|status` controls docked context for the current profile. Station mode is off by default and can be enabled from an eligible static grid.

For each grid, Marigold counts blocks that support ownership, including unowned blocks. The grid qualifies if you own more than half of those blocks or if more than half are owned by members of your faction and set to **Share with my faction**. Each option needs its own majority. Armor without an ownership setting is outside the count. Private blocks owned by other players and blocks set to **Share with all** do not count as faction shared.

Marigold follows locked connectors only through eligible grids. If a grid loses access, it disappears along with any grids reachable only through it. Rotor, hinge and piston links are excluded. Docked grids can be mobile. The display covers up to eight additional grids and 100,000 docked blocks.

Docked ships can use their own matched baselines for damage outlines and separate report counts. Ordinary undocking preserves a ship's match for eligible redocking in the same session. An unmatched ship appears as context. Capture covers only the controlled grid.

`/mg auto on|off|status|retry` controls automatic profile reassociation. ON is the default. Matching is retried while an unbound controlled grid loads, including after world reload/login. It never captures, overwrites or deletes a baseline, never overrides an existing selection, and refuses to reuse a profile still bound to another live grid. Low-confidence, ambiguous, missing-cockpit and heavily altered ships remain manual. `retry` clears this ship's manual-detach suppression; it does not turn a disabled matcher on or replace a current binding.

Station changes save to the selected ship profile, or remain session-local until capture creates one. Auto and language changes save display preferences. Station is never restored from global display settings. `/mg auto off` persists and retains an existing binding.

## Graphical interface

In a world, open `/mg ui` or press **Ctrl+Alt+/** and select **Marigold** in Pulsar for **Ship**, **Display**, **Bars**, **Combat**, **Ships** and **Options**. The sidebar also has **Arrange HUD** and **Save & share**. **Preview HUD** shows the layout without discarding editor fields or a custom-bar draft. **Return to editor** resumes editing. Each saved ship has a profile number. The chat commands also accept the profile's GUID, and `profile select` is an alias for `profile load`.

To browse blueprints, open **Ship → Import blueprint → Find blueprint**. Select any combination of Local, Workshop, and Cloud, enter part of a name, and select a search result to load it. Prepare the target grid, choose the corresponding cockpit, and preview before choosing **Use baseline**. Workshop searches check up to 10,000 folders and local searches check up to 2,000. Each checks up to 500 blueprint files and 16 folder levels. **Partial results** stays visible if the scan was cut short. To locate a specific file, enter its full path under **Import blueprint** instead.

Capture/clear/delete/recover and blueprint acceptance require a second identical panel click. Chat commands execute directly. Ship changes close the panel.

**Options → Keyboard shortcuts** lets you assign shortcuts for cycling systems or block states, toggling the expanded layout, showing or hiding the HUD, opening the panel, and switching between your cruise and combat views by hand. The manual switch needs **Enable combat HUD**; automatic combat detection resumes on the next transition. Manual cruise also ends on a fresh enabled trigger or when the return timer expires. Record a combination or type a binding such as `Ctrl+Shift+F6`. Escape cancels recording. **Remove shortcut** or a blank binding clears it. Punctuation uses US key legends, so OemPlus appears as `=` and OemPipe as `\`. The extra ISO backslash key has its own label. Bindings start empty and save immediately in `hotkeys.txt`. The game still receives these keys, so choose unused combinations. Marigold ignores shortcuts while chat or an interactive menu is open.

`/mg language en|es` changes UI label language. Controls, headings and menu descriptions are translated; dynamic diagnostic messages may remain English.

## Combat layouts and alerts

Open the **Combat** page. **Enable combat HUD** is the master switch. Leave it off for a fixed HUD. **Expand schematic during combat** works on its own. To switch layouts without changing your compact or expanded view, enable only **Use combat layout**.

1. Save your normal layout, then choose **Arrange combat HUD** on the Combat page. Arrange HUD opens on the Combat HUD view, which you can switch with the button at the top left.
2. Arrange the HUD you want in combat and apply it, then enable **Enable combat HUD** with **Use combat layout** checked. Custom bars you change in this view look different only in combat. Select a segmented bar to change **Segments per row** and **Show each segment's percentage**. A custom bar can keep its combat position while following cruise wrapping. Select **Single row** in combat to override a wrapped cruise bar.
3. Return to flight. Your cruise layout stays in place until combat starts. Combat temporarily changes ship placement and system bars. Custom bars, filters and rendering mode stay with the active ship. Opening the panel shows the normal layout.

**Use combat layout** starts on, but it only applies once **Enable combat HUD** is on. With the master switch on, the combat bars follow the combat layout's own settings, so use **Edit combat bars...** on the Bars page to change them. With either option or an **In combat** bar enabled, choose **Return to normal after** (15, 30, 60 or 120 seconds). The timer restarts with each trigger. All six triggers start selected. Turn off any you do not want.

- **WeaponCore target lock** appears when supported. A crewmate’s shared lock also counts. The countdown starts when the lock ends.
- **Weapons firing** watches fixed guns and directly controlled turrets on the grid you are piloting. Scripted fixed guns can also count.
- **Automatic turret fire** includes turrets the game reports as unattended.
- **Sounds** (Combat page, off by default, needs WeaponCore) can play one of the game's own cues when an enemy is detected or a torpedo is inbound after a quiet spell. The default cues are **Notification 2** for enemies and **Lock acquired** for torpedoes. They follow your game volume.
- **Taking damage** reacts to a new hit.

**WeaponCore enemy detected** looks for hostile grids. Turn on **Include neutral grids** to include owned neutral grids reported by WeaponCore. It starts off. The enemy sound uses the same filter. Friendly and unowned grids are excluded. **Torpedoes inbound** uses WeaponCore’s count of locked projectiles, which can include other ammunition. While either threat signal is recent, the optional PDC warning checks for switched-off weapons that list projectiles first, regardless of the Projectiles toggle. Sounds, PDC warnings, critical system alerts and combat-only bars require **Enable combat HUD**. Layout switching is optional. `/mg hide` pauses both.

In **Options → Keyboard shortcuts**, bind **Switch cruise / combat view** to switch manually. A fresh combat trigger can override manual cruise even while the previous return timer is running. Changing ships clears the manual selection. The master switch must be on.

Enable **Warn when a system falls below 25%** for system alerts. Under **Edit bar**, choose Off, 25%, 50% or 75%. **Warn below per segment** checks each member of a segmented bar even with percentages hidden. If a live rule exceeds 512 members, only the total is available. Other display types use **Warn below total integrity** for the whole group, including Individual. Alerts share a five-second cooldown.

## Recovery, versions and customization

`/mg profile force NUMBER` searches surviving blocks for an alignment when the original cockpit is gone. Wait for a preview, then use `/mg recovery next`, `/mg recovery accept`, or `/mg recovery cancel`. In **Recovery tools → Preview recovery**, drag the model or scroll to inspect it. The X/Y/Z buttons move the baseline by one cell or rotate it by 90 degrees around the baseline origin. If the search finds no alignment, the preview gives you an unverified starting point. Acceptance requires three exact matches and saves the alignment without recapturing. Closing an unaccepted preview discards its changes. Automatic matching can reuse the latest accepted alignment for that baseline when the remnant is still recognizable.

`/mg isolate thrusters,power,tanks` combines categories; legacy `gas` settings/commands migrate to `tanks`, and `mechanical` migrates to `other`. `none` hides all. In **Ship → Systems and filters**, choose **Advanced** to style a system or all systems. **Normal** follows the selected rendering mode. **Wireframe** draws lines in place of a system’s model while keeping damage fills visible. Other choices are **Hidden**, **Faint outline** and **Highlighted**. Damage markers retain their state colors.

Use **Other systems opacity** to dim systems outside the selection or set it to zero to hide them.

### Arrange and save the HUD

In **Arrange HUD**, drag elements, resize bars by their corners or enter exact percentages. Turn on **Scale background with ship** to link the background dimensions to **Ship scale**. **Apply layout** saves custom bar changes with the ship profile.

For the schematic and system bars, open **Save & share** and choose **Save as my default** or **Save for this ship**. You can also save named layouts or share a layout through the clipboard. Loading one preserves language, automatic matching and station settings.

Named layouts accept up to 40 letters, digits, spaces, periods, hyphens or underscores. Windows device names and names made entirely of spaces and periods are reserved. Ship and version names exclude periods.

### Colors and damage effects

Under **Display → Damage pulses**, **Pulse missing blocks** controls the recurring pulse. **Flash new hits and repairs** briefly marks hits in their state color and repairs in green.

Under **Display → State colors**, **Choose color visually...** opens a hue strip and a saturation and brightness square. Compare the draft and original swatches or use **Set RGB** to enter a six-digit hex value. **Use color** applies the selection. Back or Cancel discards it. Save your display to keep the color. The same picker under **Bars → More options → Bar colors** lets you choose an independent bar color.

### Saved ships and baseline versions

**Ships → Saved versions** holds independent named copies and shows their source and date. Capture, import, or loading a baseline archives the previous reference when needed. Restoring a version with a different anchor opens a recovery preview before changing the active baseline. Each ship can have up to 64 saved versions.

**Ships → All saved ships** holds up to 64 profiles. Search by name or sort by last use. Select one ship to load or rename it. To remove several, select them across pages, choose **Delete selected**, review the names and choose **Confirm delete**. Searching clears the selection. Deleting a profile detaches it from live ships.

The main profile database and each ship’s version database each hold up to 250,000 saved blocks and 64 MiB.

## Health bars

**Health bars** offers independent bars for Overall, Armor, Power, Thrusters, Utility, Cargo, Offensive, and Tools. They are off by default. Turn them on one at a time, choose which labels to show, and use **Arrange HUD** to position or resize them. Default, per-ship, and named layouts include system bar layouts. Older layouts keep their existing bars and leave newer bars off.

**Block states** counts baseline blocks by condition. Default colors are blue for healthy, yellow for damaged, orange for non-functional, red for missing or replaced and gray for unreadable. New blocks are excluded; replacements retain the original system category. Tools includes welders, grinders, drills and ToolCore blocks; Utility covers categories without a dedicated bar. Filters/pagination and docked-grid context do not affect these controlled-grid totals. Preview baselines are labeled. No baseline or an empty system is shown as unavailable, never 100% healthy. Global Show/hide and normal HUD suppression also hide the bars.

Under **Bars**, select a system and choose **Display type → Segmented**. Overall has seven equal slots in menu order. Empty systems leave a blank slot. Other systems show one slot per baseline block up to 100. Larger systems keep your selection and show combined integrity. Turn on percentages and widen the bar to fit them. **Warn below per segment** checks each slot independently, even when the numbers do not fit. Power source sections apply to the other display types.

Choose **Combined integrity** for a system or group to show the percentage of maximum integrity remaining. Missing and replaced blocks count as zero. A partial reading that would round to zero or full shows `<1%` or `>99%`. Unknown readings show `?`. State colors still distinguish a functional damaged block from a non-functional one.

**Bars → More options → Bar colors** changes the healthy segment color or links it to the healthy schematic outline. Other segments use the state colors. Select **Power** to give reactors, batteries, or solar panels their own sections. Unchecked sources stay in **Other**, so every expected power block still counts. Save the display to keep these settings.

### Bar styles

**Bars → Default style** and **Default damage trail** save immediately in `bar-style.txt` for every ship. Each bar starts on **Use default**. Choosing a fill keeps the current trail setting. Toggling **Damage trail** on an inherited bar keeps its current fill and makes both settings specific to that bar. Choose **Use default** again to restore both defaults.

**Arrange HUD** lets you set a separate combat style. Copying a bar with **Ctrl+C** and **Ctrl+V** in Arrange HUD includes its fill and trail.

- **Solid** is the original fill and the initial default.
- **Pips** divides a bar into ten equal steps where space allows. Power sources share one grid. Narrow bars and dense stacks use fewer steps. In **Display type → Segmented**, each segment with a visible percentage gets one uninterrupted cell.
- **Damage trail** works with either fill. It holds the lost portion briefly, then drains back to the current value over a second. It tracks healthy block count in **Block states** and remaining integrity in other display types. Repairs clear it. Unreadable values and hidden bars start fresh on their next valid reading.

Styles preserve the configured colors, percentages, thresholds and alerts. The default stays local when you share a layout. System bar overrides travel with the layout.

### Custom bars

In **Bars → Add custom bar**, create up to 16 bars per ship. Single blocks and terminal groups use a fixed list of matching baseline blocks.

**Name match** checks terminal names on the controlled grid about every two seconds while the HUD is active. Enter up to 128 characters under **Find by name**. Matching ignores case. Spaces between search terms work like wildcards, so `pdc improv` matches `[CAP] PDC - Improv`. Open **Block or group** to inspect each match by name and position. The rule tracks all matches. Use `Drives` for names containing that word, `PDC*Improv` for those terms in order or `Drives;PDC*Improv` for either. Prefix one advanced expression with `regex:`, for example `regex:^Drive [0-9]+$`. Invalid or slow expressions are rejected. A rule can start with zero matches. New blocks join automatically, renamed blocks leave when they stop matching, and destroyed blocks remain missing while tracked in this session. Live bars use grid position order. Individual mode falls back to combined above 100 matches.

**Save & share → Save as my default** adds or updates all group and name rules from the current ship by bar name. Single blocks stay with their ship. **Add to default layout** in the bar editor copies the current settings and position for a terminal group or name rule. Confirm to replace a default with the same name. Up to 16 rules are stored locally in `default-bars.txt`. Ships using the default with a matched baseline resolve their own groups or names. Empty matches are hidden. Ship-specific bars with the same name take precedence. Use **Manage custom bars → Remove from default layout** to stop inheritance while preserving ship bars.

Damage and repairs update automatically. Destroyed and replaced members stay red until restored, even if the terminal group disappears. Use **Update tracked blocks** only to change membership. Confirming replaces the tracked list with the group’s current matching blocks. Members absent from that list stop counting.

**Duplicate** previews a copy using the original bar’s readings. **Save bar** creates an independent bar. Leaving without saving discards the copy.

Under **Copy group bars from**, select a saved ship and confirm **Match groups**. Only exact group names on the current grid qualify. The new bars use the destination ship’s matching baseline members. Existing groups, unmatched groups and groups too large for their display type are skipped. Marigold fills the remaining slots in order and reports the results.

New single blocks use **Integrity**. Groups of up to 512 members default to **Segmented integrity**. Use **Combined integrity** for larger groups. New segmented custom bars show percentages by default when they fit. Choose **Segments per row** to wrap automatically. Each row uses the configured height and the array shares one label. A group can have up to 512 segments. Below four pixels per member the display switches to a combined total until the bar is widened. Select **Individual integrity** for up to 100 members. In **Edit bar**, use **Move earlier** or **Move later** to order members and **HUD name** to label individual bars. **Arrange HUD** moves the whole stack. Width and height apply to each bar. Spacing is a percentage of screen height in both orientations.

For horizontal stacks, the width range adjusts to the screen, member count and spacing. A wide row can use bars narrower than 5% so you can still move it. Reduce spacing to make more room for each bar.

Use **Save bar** to keep edits to a custom bar. Saving a display layout is a separate action. Leaving the editor discards unsaved edits. Members, names and layouts belong to the ship and its saved baseline versions, not shared display presets/clipboard layouts. Recovery and changing the main cockpit preserve the coordinate alignment. A new capture/import starts new custom-bar selections, while the previous ones remain in the archived baseline.

## Version controls and remembered matching

Under **Ships → Saved versions**, **Save new version** creates a named copy of the active baseline. **Rename version** uses the name input to rename the selected copy without changing its blocks. **Replace version** copies the active baseline into the selected slot and preserves the overwritten copy in another slot. Use/rename/replace/delete require a second click. A full library refuses replacement before overwriting anything; remove an unwanted version first.

Remembered recovery can accept partial repairs when its remnant and expected-layout checks meet the 75% automatic threshold, with eight exact matches in each comparison. A changed cockpit type can match on surrounding structure. Ambiguity, auto-off, manual-detach and stable-observation safeguards remain. The original baseline and missing-block denominator never shrink to fit the remnant.

Coarse wireframe detail may merge small gaps. Outer extents still follow the actual hull. Docked grid outlines have a 768-line hull budget per grid, and their damage markers retain the state colors.

## Data location

Profiles, display preferences, shortcuts, presets, revisions, recovery data and backups all use `<game user data>/Storage/Marigold`. The Windows default is `%APPDATA%/SpaceEngineers/Storage/Marigold`. A custom `-appdata` location changes the game data root. Local blueprint search uses the active game's `Blueprints/local` folder. Profiles are stored in `profiles.bin` with a rolling backup. [Make a separate copy before upgrading](../README.md#install-a-local-package).

There is no migration or fallback to another data location. Marigold starts fresh when its active folder is absent. Existing files elsewhere are ignored.

Quick start opens automatically after a few seconds in a cockpit if the active Marigold folder is empty or absent. Opening it on a fresh install creates an empty `quick-start.seen` marker so it only appears once. Skip, Cancel and closing the panel leave settings untouched.

`/mg stats` posts timings in chat and writes them to the game log. Failures are also logged. See [the performance test](PERFORMANCE-TEST.md) for how to read the numbers.
