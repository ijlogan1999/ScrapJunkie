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
- SEGMENTED SUPER (owner's request, 2026-12-18): one super chained from three segments, torso = start,
  arms = middle, legs = end; 21 segment moves (base + 6 types). All 343 part combinations chain in
  tests. 273 tests pass. The headless "suspect combo" rule ignores long low-damage multi-hit combos
  (more than 40 hits, or more than 25 hits and 45% damage, or 60% damage).
- Unity layer (Assets/Scripts/Game, Editor): project shell with first-open setup and Build All, input with
  rebinding, toon shader, robot views with procedural animation and chassis swap on path choice, actors,
  VFX, audio, HUD with card picker, two stages, all menus (title, main, mode, robot bay, stage select,
  settings, rebinding, pause, training build editor, results, arcade ladder, move list). Compile check
  passes with 0 errors.
- QA's 5 major findings fixed; HUD winner naming and the long training list (now scrolls) fixed too.

- Playtest pass 1 (2026-12-18, after Ian's first real play session): combo step-in so L > M > H always connects,
  Down+H launches for everyone with a jump cancel into air L > M > H, 28 part moves (forward/back + M/H, one per body
  slot and part type), five CPU difficulties (Easy, Novice, Intermediate, Hard, Expert). 288 tests pass.

- Online versus, first version (2026-12-19): rollback netcode (`RollbackSession`), direct UDP connection with a
  handshake, ONLINE VERSUS menu (host, join by address, rematch). 304 tests pass, including full matches over a
  lossy fake network and real loopback sockets. Never run in Unity. See `docs/ONLINE.md`.

## In progress
- Ian has played it in Unity (2026-12-18). Waiting on his retest of playtest pass 1. Open from his feedback:
  trading attacks feels clunky, hitboxes may not match the models (F1 in training shows them), new moves reuse
  old animation clips, the CPU does not use part moves, parts should change the feel more.

## Next
- Fix whatever the retest reports (errors first).
- Path balance: quick Hard-vs-Hard run has striker and grappler starts winning far less than zoner,
  puppeteer and tank starts (one seed only; run the full headless set before tuning).
- Part names: parts are still named after their move ("Thunder Upper"); proper part names and icons
  per part would read better. Stat numbers in `universal.json` `paths[].stats` are first guesses.
- Super segments are plain strikes with type flavor (reach, armor, hit count, launch). The six older
  bespoke supers (beam, piledriver throw, swarm...) still exist on the kit robots but are no longer
  reachable in play; fold their ideas into segments if wanted. Segment animations use existing clips.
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
