# PROGRESS

Resume any session with: "continue from PROGRESS.md".

## Done
- Step 0: tools installed (SETUP_STATUS.md). Unity is not available in the cloud (SETUP_NEEDED.md).
- Agents: blender-artist delivered all 24 models; audio-designer delivered all 69 SFX; qa-tester built
  Tests/UnityCompileCheck (compiles Unity C# against real Unity 6.3 package sources) and QA_REPORT.md.
- Sim (pure C#, Assets/Scripts/Sim): full engine, all 6 robots, all 15 upgrades, special unlocks, match
  flow with card picks, CPU AI (3 difficulties), headless runner. 249 tests pass.
- Unity layer (Assets/Scripts/Game, Editor): project shell with first-open setup and Build All, input with
  rebinding, toon shader, robot views with procedural animation, actors, VFX, audio, HUD with card picker,
  two stages, all menus (title, main, mode, character select, stage select, settings, rebinding, pause,
  training options, results, arcade intro/ending, move list). Compile check passes with 0 errors.
- QA's 5 major findings fixed (material leaks, device switching on character select, HDR properties,
  pause-button bleed-through, gamepad B as Back).

## In progress
- WAITING ON THE OWNER (checkpoint 1): first open in Unity. Nothing Unity-side has ever been run.

## Next
- Fix whatever the first Unity open reports (errors first).
- Milestone 7 polish: bespoke animation clips per robot from docs/ANIM_LIST.md (currently keyword
  fallbacks to a generic clip set), super cinematics per robot, stage select previews, upgrade icons,
  blob shadows, commit Unity-generated .meta files / scene / mixer once the owner pushes them.
- QA minors in QA_REPORT.md (HUD "PLAYER n" for CPU winner, camera shake while paused, training list
  overlap, per-frame string allocations, rebinding duplicates).
- Milestone 9: final QA pass, balance outliers (Volt vs Signal 20%, Hive vs Crusher 76% on Hard).

## Blockers
- Unity Editor cannot be installed/licensed in the cloud; the owner opens the project locally at checkpoints.
