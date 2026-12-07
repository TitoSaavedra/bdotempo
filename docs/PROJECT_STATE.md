# BDOTempo (repo `bdotempo`, formerly bdo-combo-setup) — project state and handoff (end of 2026-11-01)

## Resume here first

1. Run `git status`: the tree has **uncommitted work from two background subagents** (2026-11-01):
   - **combos 1-10 storage (finished by the agent, not compiled, not committed)**: `Core/Combo/Profile/*`
     (schema 2 with `ComboProfileSlot`, slots 1..10 per class+spec, legacy `Load/Save/Delete` aliased to slot 1).
   - **catalog + slot picker (agent was still running when the session ended)**: `Core/Combo/ClassSkillSource.cs`,
     `Core/Combo/ISlotSkillEditor.cs`, `Core/Combo/ComboPreviewSlotSource.cs`, `Core/ViewModels/Apply/ComboStepViewModel.cs`,
     `Core/ViewModels/Apply/ComboEditorViewModel.cs` and probably `Services/AppServices.cs` / `Views/PreviewPage*`.
     Inspect these files before trusting them; a half-written file may be there.
2. `cd app && mise run build` once (no app open first), fix what does not compile, THEN commit each agent's work
   separately (`feat(core): ten custom combo slots per class and spec`, `feat(app): skill catalog and slot picker`).
3. Continue with the "Next work batch" section below.

The user asked to be told progress item by item, and to be warned before the final test session (they test by hand).
Do not open the app in loops; one launch + one screenshot per change is fine when they ask. The game is theirs: never
touch it. Session ended with the app closed.

Resume from here. Verify paths before relying on them. The user said the app is "very bad" and will send a bug report: WAIT FOR THAT REPORT before changing anything big.

## Goal
WinUI 3 desktop app (framework-dependent, needs .NET 10 Desktop Runtime installed; Windows App SDK bundled) with TWO modules + Settings:
1. **Apply combo**: pick class (searchable class grid with icons) -> pick guide (first one preselected: Succession / Awakening / Ascension / Purgatum / Shai's three) -> see bdoclasshub combo (buffs + combos, mobility/cancels only as a MANUAL pool) with real icons -> customize (names, memos, order, slots, quick slots) -> save "my combo" -> apply to a character (20 cooldown slots + memos + quick slots), always with verified backup.
2. **Preview**: draws ONLY the 20 cooldown slots and the 20 quick slots over the LIVE game window (Windows.Graphics.Capture of BlackDesert64.exe; black if the game is closed/minimized/capture fails), at the REAL saved positions, layouts General / Preset 1-3, hidden-slots toggle (default OFF), real BDO slot art.
3. **Settings** (bottom of the nav): account selector (auto-detected, user is account 330), game folder, language es/en, "Personajes" section (edit name/class of each live character), update check, "show confirmation before writing" switch.
Name decided by the user: **BDOTempo** (accepted the Pearl Abyss trademark risk of "BDO" in the name).

## User rules (must keep)
- ALWAYS back up before writing any BDO file (`C:\Users\TitoS\OneDrive\Documentos\Black Desert\_backups\<UTC stamp>Z\<account>\<pcid>\` + manifest.json, SHA-256 verified; abort if backup fails).
- Do NOT apply to real character files without explicit go-ahead (it was given once, see "Applied to the real game").
- TESTS: the user is angry about tests. Write/run ONLY tests for (1) writing game files and (2) settings. Nothing else. Existing ~400 C# + ~300 Python tests stay untouched until the user asks to prune (target ~60-80). NEVER write synthetic Preview tests (user verifies Preview by eye).
- NEVER launch the app/windows in loops, no screenshot loops, no `mise run screenshots` without being asked; stop agents with TaskStop and kill their process trees if they misbehave (it happened 4 times). The game (BlackDesert64.exe) may be running: never touch it. One dotnet process at a time, never `mise run check` (runs build+test in parallel).
- Searchable dropdowns (type-to-filter, es+en matching of class names) for every list > ~6 items; never show pcids in the UI (names + class icon only).
- English in code/docs/commits; UI via .resw es (neutral "tú", no voseo) + en-US; JSON logs with trace_id/span_id. Commit trailer: `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>` (some agents wrote Haiku 5.5).
- mise for everything (never `[env]` with exec templates). Python only for downloader/importer/asset packer.
- Screenshots (`app/docs/screenshots`) are NOT versioned (gitignored, they contain game art).

## Repo / git state
- Main repo `X:\Github\Personal\bdo-combo-setup`, branch `main`, many commits ahead of `origin/main`, NOT pushed. GitHub repo renamed to `TitoSaavedra/bdotempo` (PRIVATE) and local `origin` points to it. Remote history contains 6 old UI screenshots; the user said NOT to touch the remote (no force-push). Plan: before publishing, rewrite only the unpushed local commits so none adds game-art PNGs (verify with a history search); repo goes public only when the user says so (free CI with jdx/mise-action, and the in-app updater needs a public repo).
- All feature branches are merged into main (tooltips, port, apply, preview, settings-accounts, asset-pack, slot-visuals, app-icon, installer-updater). Worktrees under `X:\Github\Personal\worktrees\` (bdo-apply, bdo-preview, bdo-tooltips, bdo-settings, bdo-assetpack, bdo-slotvisuals, bdo-icon, bdo-installer) can be removed (`git worktree remove`).
- Last commits on main (newest first, approx.): `8b0e94f` choose-guide-after-class + first guide preselected (committed), `c815073` Inno registry lookup, `04bf3e1` class->guide flow, `dcc9063` fix ComboBox write-back loop (the 0xc00000fd stack overflow), `a49eb8f` rename to BDOTempo, merges `a0ce60d` `fce6d30` `e3a23b8`, `bd4183c` asset-pack merge.

## Uncommitted work at handoff (2026-10-31 20:28, not committed, not verified in game)

The Preview went black because every captured frame failed with
`System.InvalidCastException: Invalid cast from 'WinRT.IInspectable' to '...IDirect3DDxgiInterfaceAccess'`
(see `%LOCALAPPDATA%\BDOTempo\logs\app-20261031.log`, ~23:21 UTC, `capture.frame_failed` retried every second).
Working-tree changes touch only two files:

- `app/src/BdoComboSetup/Capture/WindowsGraphicsCapture.cs`: the surface's DXGI access is now obtained with the
  CsWinRT COM query (`frame.Surface.As<IDirect3DDxgiInterfaceAccess>()`, `GetInterface(ref iid, out nint)`, interface
  declared as IUnknown) instead of a managed cast; the first successfully read frame is logged with its size and mean
  luminance (`capture.first_frame`, useful to tell "black frame captured" from "capture broken").
- `app/src/BdoComboSetup.Core/Game/GameScreenSource.cs`: after a frame failure the capture is black and retried after
  5 s, at most 3 times in a row; the old `StateChanged` event moved up with the fields, failure memory is cleared on
  minimize/restore, window change and `Stop()`.

`mise run build` (Debug, x64) succeeds with 0 warnings. NOT committed and NOT run against the game. Decide with the
user whether to commit it before other work.

## OpenCode setup (2026-11-01)

`AGENTS.md` (repo root) holds the working rules for any agent; `opencode.json` denies edits of the game folders and
`git push`, asks before killing processes, and adds the `/estado` and `/build` commands. OpenCode sessions started in
this repository read both automatically. The Claude memories in `C:\Users\TitoS\.claude\projects\C--Users-TitoS\memory\`
are already summarized here; nothing else from that session is needed.

## Architecture
- Python (`src\bdo_combo`): guide importer + bundle (`mise run import-guides`, `build-assets`), chain kinds (buff/combo/mobility/cancels/other) and manual pool, full skill tooltips (`tooltip.cooldownSec`, cost, damage, PvP...) in skills.json, `skill_classes.json` (skillNo -> classType for class inference), asset packer (`mise run pack-assets`, `verify-assets`), the reference apply/backup CLI (`python -m bdo_combo apply --combo combos/tamer.awakening.json --pcid <pcid> [--write]`, needs `PYTHONPATH=src`, `--skills-json D:/extracted_bdo/class_skills.json`).
- Assets: ALL game icons (9,181 skill + 32 class + slot art + JSON) packed in our proprietary format **BDOA** (AES-256-GCM per entry, deterministic) as 17 stable PARTS `app\assets\parts\assets.partNN.bdoa` (35.6 MB total, committed to git by decision). The installer ships the parts and post-install runs `BDOTempo.exe --assemble-assets <partsDir> <installDir>\assets.bdoa` (headless CLI), then deletes the parts. The app reads ONLY `<exe folder>\assets.bdoa`; missing/invalid -> AssetPackErrorPage. Format doc: `app\docs\asset-pack-format.md`. Pack is obfuscation, not DRM.
- C# app `app\` (Core + WinUI app + tests): ComboApplier/BackupService/QuickSlotData writer ported from Python (layout and manifest keys identical to Python; rollback takes a pre-rollback backup first; doc `app\docs\quickslotdata-format.md`), character roster (live characters = pcids in `CharacterOrderList` of `UserCache\<account>\gamevariable.xml` with a 17-digit folder under `UserCache\<account>\11\`; name = user-assigned (`%LOCALAPPDATA%\BDOTempo\characters.json`) -> in-game label from `CharacterMemo` in `gameVariable_lobby.xml` -> "<Class> N"; class = user override -> vote of SkillNo in cooldown/memo/quick slots against skill_classes.json -> unknown), write-confirmation dialog ("be on the character selection screen", with "don't show again"), updater (GitHub Releases `TitoSaavedra/bdotempo`, SHA-256 verified, installer silent run; portable only opens the release page), BDO slot visuals (quick slot 50x65 bg 44x44 at (3,21), icon 42x42; cooldown 50x50 icon at (4,7), radial sweep from the 100-frame mask `cooltimer_mask`, time Ns/Nm/Nh), live capture (`IGameScreenSource`), app icon (`app\assets\icon`, SVG + ICO, original design).
- Packaging: `cd app && mise run package` -> `dist\BDOTempo-Setup-0.1.0.exe` (Inno Setup, 76 MB, NOT run/verified), `dist\BDOTempo-Portable-0.1.0.zip` (95 MB), `dist\SHA256SUMS.txt`; `dist\BDOTempo-run\` = unpacked runnable folder with `BDOTempo.exe` + assembled `assets.bdoa` (run it for manual tests). Inno Setup 6.7.3 currently lives in a TEMP scratchpad folder (path lost when the session temp is cleaned): reinstall permanently (`winget install JRSoftware.InnoSetup`; winget claimed it was already installed — locate ISCC; `package.ps1` `Find-Iscc` also searches registry/PATH/`INNO_SETUP_COMPILER`).

## Applied to the real game (with explicit user approval)
- 2026-10-31 ~19:58 local: Tamer Awakening (`combos/tamer.awakening.json`, 14 cooldown slots + 6 memos, duplicates Baile de la Bestia IV in slots 9/15 and Onda de Tumbo III in 3/10 accepted by the user) written to AhrinSong (pcid 10000000006346933) through the Python tool. Backup: `Black Desert\_backups\20261031T225836Z` (also older `20261029T160822Z`). The user must enter the character from the character selection screen to see it. Result in game NOT reported yet.

## Known problems / unverified (the user will send a report)
- User verdict: the app is "super mala" — expect many UI/behavior bugs; the user tests everything by hand.
- The app was launched with real files only by the user; nobody verified: roster correctness for account 330, class inference (about 19/35 inferable from bars; 16 have empty bars -> unknown class, edit in Settings > Personajes), Preview positions vs real game, live capture (never tested against the real game), Preset 1/2/3 mapping (ASSUMED Preset N = `UISettingPreset` block N-1), update flow, installer (never executed).
- Fixed crash: native stack overflow 0xc00000fd when selecting a class (re-entrancy loop in the cooldown/quick-slot ComboBox write-back, `ComboEditorViewModel`). Re-test.
- Existing tests are out of date in places (e.g. `ApplyComboViewModelTests` expected auto-selection of a guide); they will be pruned, don't fix them unless asked.
- `QuickSlotMap` (Apply) has a fixed 9-position map = the user's own bar; Preview draws 20. TODO: read each character's bindings (`ShortcutKey QuickSlotN`) and cover all 20 quick slots.
- Quick slot `SkillLevel="1"` and `KeyboardKey="0"` written by the tool are decisions, not confirmed in game.
- W3C gap: C# logs have trace_id/span_id (ActivitySource) but no `traceparent` header on outgoing HTTP (updater) and no OpenTelemetry SDK.
- Default game folder is the user's OneDrive Documentos path; detect per machine.
- Skill names in guides come from the Spanish LATAM client; guide texts are English.

## Ideas (deferred, noted by the user)

### Rotation overlay ("Hekili Priority Helper")

**Decision (user, 2026-11-01): only if it can work from real key presses.** If the presses cannot be detected, the
feature is dropped; do not build a timer-guessing version.

Goal: an overlay that shows which skill to press next, in the style of WeakAuras/Hekili, and that must look polished.
The rotation comes from the user's own skill configuration (the skills they placed in their combo / cooldown bar), not
from the raw guide: they configure the order, the overlay follows it.

- Suggested design: a priority list per class/spec (the user's configured combo order, editable), filtered by which
  skills are usable (cooldown finished, resource affordable).
- Input: it must stay **display-only**. Never send input, never inject into the game. Garmoth App already ships an
  overlay, so the user considers display-only overlays acceptable (see the Garmoth study in
  `X:\Github\Personal\garmoth-app-study-2026-10`).
- Key presses: **deferred, do not implement yet (user, 2026-11-01).** Ways to read them without touching the game, all
  passive, best first: Raw Input (`RegisterRawInputDevices` with `RIDEV_INPUTSINK`, receives `WM_INPUT` without focus, no
  hooking, no injection); a low-level keyboard hook (`WH_KEYBOARD_LL`, also passive but the kind of hook an anti-cheat
  watches); polling (`GetAsyncKeyState`, cheap but drops fast presses). Decision: implement with Raw Input, test on a
  throwaway character with an on/off switch; if the anti-cheat complains, drop it. It never synthesizes input.
- Cooldown data: `skills.json` tooltips already carry `tooltip.cooldownSec`; coverage per skill still has to be counted.
  Cooldown *state* would come from the key presses plus that duration (no OCR needed).
- Needs a first-run "review configuration" mode like Garmoth's: checklist, and a preview of what the overlay shows.
- Depends on: the full per-class skill catalog (max rank) in the asset pack, and the custom combos.

## Next work batch (user, 2026-11-01: "haz todo menos el overlay de rotación")

Order agreed with the user. Do not launch the app; the user tests at the end and reports errors.

1. **Skill catalog, wire-up (in progress).** `class-skills.json` is generated (`7d0c107`), packed and verified
   (`4b77894`, 9.279 entries) and read by `Core/GameData/SkillCatalog.cs` (`632c2e0`). Missing: load it in
   `Services/AppServices.cs` next to `SkillClassesResource` (same loader pattern) and expose it to the page view models.
2. **Slot editor: pick a skill for a slot.** Click a slot in "Editor de slots" -> searchable list with icon + name
   (only the top rank; the catalog already contains exactly that) -> the chosen skill replaces the slot's skill in the
   combo being edited. Never touches the guide.
3. **Custom combos 1..10, per class + spec** (`ComboProfileStore` today keeps one profile per class+spec). Add ten
   named slots, a selector in "Aplicar combo", and save/load/delete. The bdoclasshub guide always stays intact; a custom
   combo is always a copy.
4. **Class add-ons in "Aplicar combo".** `guide.addons` is already loaded (`ComboEditorViewModel` line ~716), where it
   only feeds the skill pool. Show a read-only section "Adicionales de la clase": skill icon + name + description and
   the effects in two columns.
5. **Character names by OCR** (idea, user asked): at the character selection screen, the rows are `class icon + Nv. NN + name`
   (real screen checked 2026-11-01). The list order is exactly `CharacterOrderList` sorted by `Order` (0-based); verified
   with four known pairs: order 0 = Clodetthe (…891118), 1 = Zeodoum (…000169), 2 = AhrinSong (…346933),
   3 = Zeoclot (…3309831). So the pcid comes from the order and the OCR only supplies name and level.
   The list has ~35 characters and only ~15 rows fit on screen, so it must be read in pages: the user scrolls the list
   himself (never send input to the game), the app captures the visible rows and accumulates them, detecting the overlap
   of the last row, until the user says done; then the accumulated list is matched to the pcid order and shown in a
   review table (name, level, class) where OCR mistakes are fixed before saving to
   `%LOCALAPPDATA%\BDOTempo\characters.json`. Class comes from the row icon against the 32 class icons in the pack.
   **Names vs memos (user, 2026-11-01):** the `CharacterMemo` text of `gameVariable_lobby.xml` (FARM, KUTUM, GOLDEN PIG…)
   is the player's own memo, NOT the character name. In every list show the real name (OCR or user-assigned) as the
   title and the memo underneath as a smaller subtitle; never use the memo as the name (the app does that today only
   because it had nothing better).
   If the number of read rows does not match the pcids, the table must say so instead of guessing.
   **Live feedback (user, 2026-11-01):** as each row is read, draw a green box over it **on top of the game** (a separate
   overlay window: borderless, topmost, click-through and never focused — `WS_EX_TRANSPARENT | WS_EX_NOACTIVATE`, placed on
   the game window rectangle from `GetWindowRect`, one rounded green rectangle per detected row in game pixels), so the user
   sees what was captured while scrolling. The overlay must also show the running count ("12 de 35") and must never send
   input to the game. Same overlay host can later draw the rotation helper, but that feature stays out for now.
6. **Not now:** the rotation overlay (see the decision above: only with real key-press detection).

## Deferred TODO list (user: "note it, do it later")
README in English, marketing style, no build instructions (documenter agent); rewrite unpushed commits (no game art) then decide public repo; prune tests; seed names Clodetthe (10000000001891118), Zeodoum (10000000000000169), Zeoclot (10000000003309831), AhrinSong (10000000006346933) once the roster is confirmed; unify QuickSlotMap/QuickSlotKeys; `traceparent` on outgoing requests; WoW-style display-only rotation overlay ("which skill to press next", idea using `cooldownSec`; Garmoth App already ships an overlay, study in `X:\Github\Personal\garmoth-app-study-2026-10\decompiled\overlay`; must never send input); real-time Preview polish (sweep/number fonts/colors unknown: candidates `pearl.ttf`); clean-machine test of the installer; Spanish translation of guide texts; remaining sections (changelog, videos).

## Key paths
Game data (read-mostly): `C:\Users\TitoS\OneDrive\Documentos\Black Desert` (GameOption.txt 3440x1440 windowed, uiScale 1.0; `UserCache\330\11\<pcid>\gameVariable.xml`; account file `UserCache\330\gamevariable.xml`). Game client (read-only!): `G:\SteamLibrary\steamapps\common\Black Desert Online`. Client export: `D:\extracted_bdo\client` (icons, ui_probe, class_skills.json at `D:\extracted_bdo`). Slot UI spec: scratchpad `slotui\slot-ui-spec.md` (temporary; summary above). App logs: `%LOCALAPPDATA%\BDOTempo\logs`. Memory dir: `C:\Users\TitoS\.claude\projects\C--Users-TitoS\memory\`.

## Handoff 2026-11-05 (branch `feature/editor-tabs`, based on `main`)

State: the app compiles (0 errors), everything below is committed on `feature/editor-tabs` except the temporary drag trace.
The old test suites (C# and Python) were deleted on purpose; the new plan to rewrite them is `docs/TESTING_PLAN.md` (the user marks keep/drop/merge).

### Open bug (first thing to do next)
- **Combos page: dragging a skill from the chain list to a cooldown or quick board cell is still refused.** Two attempts failed
  (cells changed from Button to transparent Grid with AllowDrop; RequestedOperation Move|Copy on both drag sources).
  A temporary trace is in `Views\ApplyComboPage.xaml.cs` (`DragLog`, event `drag.trace`: steps.drag_items_starting,
  cell.drag_over, cell.drop). Next step: start the app, drag once, read `%LOCALAPPDATA%\BDOTempo\logs\app-*.log` for `drag.trace`
  to see whether DragItemsStarting fires, whether the cells receive DragOver at all, and what `_drag` is. Suspects: the ListView
  (CanReorderItems/AllowDrop) swallowing the drag, the Chains ScrollViewer `AllowDrop`, hit-testing of the cells (Border over the
  Grid), `e.Handled`. Remove the trace when fixed.

### Done in this round (all on the branch)
- Shell without sidebar; Settings is a title-bar gear (thin Fluent glyph, flush with the caption buttons) and a Back button in Settings; no app name in the title bar.
- Editor: right column in tabs (Slots with pending list, Settings), status strip under the capture, Apply and Back at the top.
- Combos: fits the window height, saved combo slots in the center header (selector, Save, menu: Load, Delete, Use guide, Import), import from game (read-only), drag and drop to the 20 cooldown and 20 quick cells, duplicated skills allowed (each repeated guide step gets its own slot), quick positions 1..20 (QuickSlotKeys is the single source of truth; QuickSlotMap was removed).
- Skill hover card (one shared popup, 300 ms, max 10 rows), switchable in Settings.
- Settings: two tabs (General, Characters), grouped options, characters as a card grid with a ready counter.
- Characters without `gameVariable.xml` (the game creates it per character) are shown dimmed as "no game data"; Combos shows a notice listing who must enter the game once. Friend's data: 33 character folders, only 3 with a file (hypothesis: the game writes it only when something of that character is saved; to be confirmed by moving a quick slot with one of them).
- OCR scan: reports why it read nothing (black frame, no OCR language, not on the selection screen) and counts against the whole account.
- No default game folder anywhere: if none is saved the setup asks; the Preview reads follow the configured folder.
- Nova Succession "pvp" combo saved in `%LOCALAPPDATA%\BDOTempo\profiles\9.succession.json` (slot 1): main combo in cooldown slots 1-9, quick slots 1-5; everything else left pending.
- Guides: Self Buffs overlay chain (Ancestral Contract / Axian) and Spanish guide texts (`src/bdo_combo/guides/guide_texts_es.json`).
- Portable build: `mise run package-portable` (self-contained, `dist\BDOTempo-Portable-0.1.0.zip`). Single-file exe was not attempted.

### Pending / ideas
- Homologate visuals after functionality (settings columns use only part of the width; spacing and sizes across pages).
- Remove the extra 'Fit' button next to the three fit pills in the Editor (redundant with 'Slots'); the user has not confirmed yet.
- The guide importer still uses the "Sucesion:" skills (needs Ancestral Contract) in the PvE guide; the user says Succession uses Suprema or "S:" skills.
- Ctrl-copy when dropping a cell needs a runtime check; the OCR black-frame threshold (97%) is untested on real captures.
- `docs/PROJECT_STATE.md` older sections still mention `QuickSlotMap` and the old test counts.

## Handoff 2026-11-05 (night)

State: `main` is pushed up to `22b40da` (release 0.1.1). The repository is PUBLIC (`TitoSaavedra/bdotempo`). Releases v0.1.0 and
v0.1.1 are published with the installer, the portable zip and `SHA256SUMS.txt`; both were scanned with VirusTotal AFTER publishing
(all clean) and carry the scan table in their notes plus `VirusTotal-report-<version>.md`. The local branch
`backup/pre-publish-2026-11-05` keeps the history from before the unpushed commits were cleaned of screenshots (never push it).

### Uncommitted work in the tree (not built as a whole yet)
- **Update flow fixes (done, compiled):** the startup check no longer has the six-hour throttle (the app always checks when it opens
  and shows the banner); the silent update now reopens the app (`BDOTempo.iss` has a `[Run]` entry with `skipifnotsilent`,
  `/RESTARTAPPLICATIONS` removed, `RestartApplications=no`).
- **Update card (in progress by an agent when the PC was turned off):** the InfoBar in `MainWindow.xaml` is being replaced by a card in
  the bottom-right corner built on a reusable control `Views/Controls/MessageCard.xaml(.cs)`, plus a `--demo-update` startup flag.
  Check that it compiles and looks right (use `--demo-update`) before committing; finish it if it is half written.

### Decisions (user, 2026-11-05)
- ONE message design for the whole app: the card chosen for the update notice (rounded, severity icon in a tint, title, optional
  text, accent primary button). Informational messages (results, errors, warnings, update) go to the bottom-right corner, stacked,
  success ones close by themselves, errors keep a close button. Messages that need a decision (choose a character when a class has
  several, confirm before writing, restart now) stay centered like today's modals but use the same card design. No InfoBars inside
  pages. Mockup: board "Mensajes de la app" in the design artifact `https://claude.ai/artifact/JAGNgAyQcBJ6xjoAdo5gK6`.
- Next steps for it: (1) a shared notification host in `MainWindow` (service in Core + stack bottom-right) and move every InfoBar
  (ApplyComboPage status bar, SettingsPage restart bar, scan messages and status bar) to it; (2) a centered dialog with the same card
  look replacing the 15 native `ContentDialog` usages (a helper that builds it, with the character list as custom content).
- Release order from now on: package, publish, THEN scan with VirusTotal and add the table and the report to the release
  (`C:\Users\TitoS\.claude\skills\virustotal-scan`, repo `X:\Github\Personal\virustotal-scan`, key in the user environment variable
  `VT_API_KEY`). Reports carry no local paths. Delete temporary files afterwards.
- Release 0.1.2 is planned with the update fixes and the new message system: install 0.1.1, publish 0.1.2, and check that the
  installed app shows the card on open and reopens itself after updating (not tested yet).
- Inno Setup 6 lives in a temp folder of an old Claude session (`...\Temp\claude\C--Users-TitoS\...\scratchpad\inno\ISCC.exe`); after
  a reboot it may be gone. Reinstall it for good from https://jrsoftware.org/isdl.php and point `INNO_SETUP_COMPILER` to it.

### Open questions for the user
- Duplicated characters: SOLVED by the user. One of their characters had its class changed by hand in Settings (class override), so the app was right. Not a bug.
- Which skills cannot be put in quick slots (needed to look for a pattern in the client data).
- The app log folder holds OCR debug images (class-compare.png, row-icon-crop.png, rows-icons.png, scrollbar-crop.png): delete them and
  stop saving them there?
- The right panel of Combos is too long (parked on purpose).
- The tour: only steps 1 and 2 were checked live. Steps Editor, Editor settings, Apply and Settings need a hand check (`--tour`).

### Other projects started today
- `X:\Github\Personal\virustotal-scan` (Python, mise, 116 tests, local repo): `mise run scan -- <paths>` or `--release owner/repo@tag`.
- `X:\Github\Personal\swiss-knife` (idea only, working name): personal Swiss Army knife (format-survival backup inventory, projects,
  folders, Docker/WSL disk shrinking, Claude progress panel), plain native WinUI 3 look. Scan findings in its local `notes/` folder.

### Update 2026-11-05 (late)
- Committed: the update flow fixes (`0f1b532`) and the update card on the reusable `MessageCard` control (`8206777`), with opaque card
  brushes (`MessageCardBackgroundBrush` in App.xaml: the glass theme made the `SolidBackground*` brushes transparent). Checked on
  screen with `--demo-update` and `--demo-messages` (shows the four informational kinds bottom-right and a centered decision).
- Still to do for the message system: the notification host and moving every InfoBar to it; the centered card-style dialog replacing the
  native ContentDialogs (including the release notes popup of the "Notas" button, which is still a native ContentDialog and must use the
  card design too); the character picker should list the characters as rows. Then release 0.1.2 and test the update on the installed 0.1.1.
- The user said the buttons' text looked shifted inside the card: re-check alignment of the action row with the title after the dialog work.

## How to show a dialog

The centered dialog (the same card as the notifications, over a dimmed window) is `IDialogService` in the Core. Requests are
answered one at a time (a queue). The DialogHost of `MainWindow` draws it; no ContentDialog is needed. Demo: `--demo-dialog`.

```csharp
var l = App.Services.Localizer;
var rows = new StackPanel { Spacing = 8 };   // optional body (UI content), scrolls when long
var answer = await App.Services.Dialogs.ShowAsync(new DialogRequest(NotificationKind.Warning, l.Get("Some.Title"), Message: l.Get("Some.Message"),
    Content: rows, PrimaryText: l.Get("Some.Primary"), CancelText: l.Get("Some.Cancel")));
if (answer == DialogResult.Primary) { /* act; Escape and failures give Cancel */ }
```

Rules: texts come from the `.resw` (es and en-US); `DefaultButton` (default Primary) is focused and takes Enter; Esc cancels; Tab stays in the card; the page under the scrim does not react.
