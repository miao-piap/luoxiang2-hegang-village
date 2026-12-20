# Architecture fixes round 3 — 2026-12-20

Continuation of `ARCHITECTURE-FIXES-ROUND2-20261220.md`, following
the planning book / architecture plan: fix the audit gate first,
then tester-verify. No behaviour change intended; no scene, art
or material files touched (material worker active in parallel).

## Audit failure found

`python3 Tools/architecture_audit.py --strict` was **STRICT FAIL**:

- `HotUpdateChecker.cs` had grown to 435 lines (runtime cap 400)
  after the menu UPDATE / announcement work.
- `AddComponent` count 202, above the round-2 ratchet of 200,
  from the two new menu buttons assembling themselves inline.

The ratchet was not raised. Both causes were fixed in code.

## Fixed

- **Hot-update prompt split by responsibility:**
  `HotUpdateChecker` is now `partial`; the IMGUI prompt
  (`OnGUI`, download / APK / done / failed states) moved verbatim
  to `HotUpdateChecker.Prompt.cs` (74 lines). Checker core is
  367 lines. Same class, same API, same strings; new file has a
  `.meta` with a fresh GUID.
- **One menu-button assembly point:** `GameFlow2D.ButtonOn(Image,
  Action)` in `GameFlow2D.UiWidgets.cs` is now the only place a
  menu plate becomes a `Button` (target graphic + click wiring).
  Language chip, plate buttons, combo buttons, the menu UPDATE
  button and the announcement-panel buttons all go through it;
  callers only add art/labels and sprite-swap state. Five inline
  assemblies became one helper, so `AddComponent` dropped
  202 -> 198 by deduplication, not by hiding the call.
- **Ratchet tightened to the new floor** in
  `Tools/architecture_audit.py`: `?.` 297 -> 290,
  `AddComponent` 200 -> 198 (null-return stays 82). These counts
  may only go down from here.

## Verification

- `architecture_audit.py --strict`: **STRICT OK**
  (120 C# files, runtime >400 lines: 0, bare `sortingOrder`: 0,
  `PlayerPrefs` only in `SaveService.cs`, missing `.meta`: none,
  all five layer asmdefs present).
- Tester build: synced only the four changed runtime scripts to
  the `~/luo2build` copy (material/scene work in the main tree
  left untouched) and built the development Linux player
  (`SliceSceneBuilder.BuildLinuxPlayerDev`, DEVELOPMENT_BUILD so
  AutoTest is compiled in; release builds still exclude it).
  Unity 6000.3.31f1 batchmode: **player build Succeeded**,
  size 337,408,248, no `error CS`.
- Tester playthrough: see the dated section appended below once
  the scripted full run (`-luo2-slice-test`, 2400x1080 landscape)
  finishes. Screenshots land in
  `~/workspace/your_files/luoxiang2-unity3d/shots/`
  (`slice_60_update_panel` covers the new announcement panel).

## Still open (unchanged, deliberate)

- `?.` 290 / null-return 82 / `AddComponent` 198 /
  `new GameObject` 132: prefab-ization remains the large change;
  ratcheted, reduce per module when touched.
- Interfaces: still 1 (`IEnemyMechanicHandler`).
- Legacy `Animation/` + `Data/` in predefined Assembly-CSharp;
  Tools/Docs archive pass still pending.
- Real-device (Redmi Note 12 Pro) touch/feel still unverified;
  scripted playthrough is not a substitute.

## Tester playthrough result (2026-12-20 16:04-16:12 CST)

Scripted full run on the development Linux player above
(2400x1080 landscape, `-luo2-slice-test`, log
`/tmp/luo2-arch-round3-autotest.log`): **116 PASS / 12 FAIL,
AUTOTEST DONE, exit 0**. Menu -> street -> boss -> village ->
final waves -> result -> pause/fail -> language all completed.
Key passes include menu, announcement panel opens, start
unarmed, shared locked weapon pool, strict chapter placement,
final chapter all 32 kinds, touch joystick/attack, hero swap,
chain attack, village + final clear -> result, pause/resume,
result stars, fail/retry, language toggle.
`InvalidOperationException` 0, `NullReferenceException` 0
(FMOD no-sound-card errors in the dev console are environment
only, not in the APK).

The 12 FAILs are the known rotating timing-sensitive set, not
new breakage from this round: platform art, touch layer
composite, checkpoint save/respawn, tutorial unlock pop, bell
full, telegraph yellow/red/hides, cleaner sweep, q03 xia,
luo air slam, hoe telegraph. They still need the composite
assertions split with sub-item logging before anyone calls
them flaky; do not claim the game is finished from this run.

Screenshots personally inspected:
- `slice_60_update_panel.png`: UPDATE button and NEWS panel
  render cleanly in landscape, no overlap; status line reads
  "v1.0 · checking for updates…" because the Linux player
  version is still 1.0 while built-in notes say v1.0.1
  (bundleVersion is only forced in the Android builder).
- `slice_01_start_unarmed.png`: single hero on the modeled
  street, feet on the sidewalk, hammer pickup by the tree;
  tutorial card sits bottom-centre.
- `slice_59_final_waves_down.png`: final-area ground is now
  present (no peach blank), but downed enemies still stack
  tilted through each other and the backdrop is very dark/flat.
