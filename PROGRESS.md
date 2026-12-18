# PROGRESS

Resume any session with: "continue from PROGRESS.md".

## Done
- Step 0: tools installed (SETUP_STATUS.md). Unity is not available in the cloud (SETUP_NEEDED.md).
- Agents: blender-artist delivered all 24 models; audio-designer delivered all 69 SFX; qa-tester built
  Tests/UnityCompileCheck (compiles Unity C# against real Unity 6.3 package sources) and QA_REPORT.md.
- Sim (pure C#, Assets/Scripts/Sim): full engine, all 15 upgrades, match flow with card picks, CPU AI
  (3 difficulties), headless runner.
- ONE-ROBOT REWORK (owner's request, 2026-12-18): one playable robot (SCRAPPER) and six paths built
  from the former six robots. See docs/SIM_NOTES.md "One robot, six paths". 260 tests pass, headless
  quick run clean (72 matches). The six-robot version is on branch `six-robots-v1`.
- BODY PARTS REWORK (owner's request, 2026-12-18): every card is a part for one of four body slots and
  adds path stats (speed, power, armor, weight, charge). The robot view is assembled from the owned
  parts. See docs/SIM_NOTES.md "Body parts and stats". 267 tests pass, headless quick run clean.
- FIRST PICK IS A CORE (owner's clarification, 2026-12-18): the first offer is three chest parts; only
  the torso changes. 268 tests pass, headless quick run clean.
- SUPERS FOLLOW PARTS (owner's request, 2026-12-18): torso = heavy super, arms = light (L+H+S), legs =
  medium (L+M+H+S). 271 tests pass. The headless "suspect combo" rule now ignores long low-damage
  multi-hit supers (was: more than 25 hits; now: more than 40 hits, or more than 25 hits and 45% damage).
- Unity layer (Assets/Scripts/Game, Editor): project shell with first-open setup and Build All, input with
  rebinding, toon shader, robot views with procedural animation and chassis swap on path choice, actors,
  VFX, audio, HUD with card picker, two stages, all menus (title, main, mode, robot bay, stage select,
  settings, rebinding, pause, training build editor, results, arcade ladder, move list). Compile check
  passes with 0 errors.
- QA's 5 major findings fixed; HUD winner naming and the long training list (now scrolls) fixed too.

## In progress
- WAITING ON THE OWNER (checkpoint 1): first open in Unity. Nothing Unity-side has ever been run.

## Next
- Fix whatever the first Unity open reports (errors first).
- Path balance: quick Hard-vs-Hard run has striker and grappler starts winning far less than zoner,
  puppeteer and tank starts (one seed only; run the full headless set before tuning).
- Part names: parts are still named after their move ("Thunder Upper"); proper part names and icons
  per part would read better. Stat numbers in `universal.json` `paths[].stats` are first guesses.
- Light and medium supers are the type's one super at reduced cost and damage. Distinct light/medium
  super moves per type (18 in total) would be new content. Inputs L+H+S and L+M+H+S are a first choice.
- A dedicated SCRAPPER base model (it currently reuses the Volt model in bare-metal colors), and a
  nicer chassis-swap effect than the white flash.
- Milestone 7 polish: bespoke animation clips from docs/ANIM_LIST.md (currently keyword fallbacks to a
  generic clip set), super cinematics, stage select previews, upgrade icons, blob shadows, commit
  Unity-generated .meta files / scene / mixer once the owner pushes them.
- QA minors in QA_REPORT.md (camera shake while paused, per-frame string allocations, rebinding
  duplicates). QA_REPORT.md predates the one-robot rework.
- Milestone 9: final QA pass.

## Blockers
- Unity Editor cannot be installed/licensed in the cloud; the owner opens the project locally at checkpoints.
