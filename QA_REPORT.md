# SCRAP CIRCUIT - QA report

Scope of this run: first-open review of the Unity project (never yet opened in Unity), completion of
the sim test suite, headless CPU-vs-CPU sweep. Nothing outside `Tests/` and this file was changed.

## Summary

- Sim: 249 xUnit tests pass (174 existing + 75 new in `Tests/ScrapCircuit.Tests/QaTests.cs`). The new
  tests found no sim bug. Headless quick sweep: 72 matches, 0 crashes, 0 soft-locks, 0 suspect combos,
  0 card time-outs.
- Unity layer: compiles against the real package sources (0 errors, 0 warnings). Reading it against the
  URP 17.3 / Input System / uGUI / UnityCsReference sources found **no Blocker**: I found nothing that
  should stop the project importing, entering play mode, or completing any mode. This is a reading
  review only. Unity has still never run on this project, so shader compilation, asset import, the
  reflection-built mixer and everything visual are unverified until the first open.
- Five Major findings (material leak, P2 device assignment, HDR colour properties, menu input leaking
  into the fight, mixer asset dependency) and a list of minors are below.

## How to run everything

```
dotnet test Tests/ScrapCircuit.Tests                         # 249 tests, about 10 s
dotnet run --project Tests/Headless -c Release -- --quick    # 72 CPU-vs-CPU matches
bash Tests/UnityCompileCheck/check.sh                        # compiles Editor/Sim/Game for win64 + webgl
bash Tests/UnityCompileCheck/lint.sh                         # static checks (Resources paths, shaders)
```

Current results: tests 249/249; headless exit 0; check.sh PASS; lint.sh reports 1 error + 2 warnings,
all expected (UCL300 mixer asset is created by editor setup; UCL304 Shader.Find fallback; UCL410 no
ShadowCaster pass).

## What the compile check proves, and what it does not

Proves: every C# file under `Assets/Scripts` compiles with the Unity 6.3 defines against the real
source of UnityCsReference, URP 17.3, Input System 1.14.2 and uGUI 2.0, for editor, Windows player
and WebGL player. Type names, member names, signatures, obsolete APIs and asmdef reference
boundaries (Sim has no engine references) are therefore correct. lint.sh additionally checks that
`Resources.Load` paths and shader names resolve to files.

Does not prove: that Unity imports the project (hand-written `ProjectSettings.asset`, no `.meta`
files), that the three shaders compile (HLSL was read against the URP includes, not compiled), that
reflection into editor internals works at run time (mixer, renderer asset), FBX import results
(axes, scale, material slot names), anything about serialization, layout on screen, audio, timing,
or behaviour in play mode. Private/internal members reached by reflection were checked by hand
against the source, not by the compiler.

## Findings

### Blocker

None found by reading. Treat the "verify on first open" list at the end as the real gate.

### Major

**M1. Materials leak for every projectile, every stage and every VFX pool**
- Where: `Assets/Scripts/Game/Match.cs:387, 392, 436` (ActorViews creates `Mats.NewSprite` per actor
  view; lines 346 and 358 destroy only `v.Go`), `Match.cs:102-107` (`MatchRunner.Dispose` destroys
  only `World`), `Stages.cs:127, 135, 173, 259`, `Vfx.cs:39`. `RobotView.Destroy()`
  (`RobotView.cs:102-105`) does free its materials but `MatchRunner.Dispose` never calls it.
- Why: `new Material` objects are not destroyed with the GameObject that uses them. One or two
  materials leak per projectile fired and several dozen per match. Long sessions (and WebGL, where
  memory is tight) grow without bound until a scene unload, which never happens in this game.
- Fix: in `ActorViews`, keep the created materials on the view (`GlowMat`, plus a `CoreMat` field) and
  `Object.Destroy` them at lines 346 and 358 next to `v.Go`. Give `StageView` and `VfxSystem` a
  `List<Material>` filled where they call `Mats.NewSprite`, and destroy the list in
  `MatchRunner.Dispose`, which should also call `Robots[0].Destroy(); Robots[1].Destroy();` before
  destroying `World`. Cheaper alternative for projectiles: cache one material per (texture, additive,
  queue) in `Mats` and tint with a `MaterialPropertyBlock`.

**M2. Player 2 cannot join or pick a device where the docs say they can; P2 keyboard defaults need a numpad**
- Where: `Assets/Scripts/Game/Menus.cs:488` (character select only displays `DeviceLabel`),
  `Menus.cs:628-629, 659-670` (device assignment exists only in Settings), `InputManager.cs:41`
  (P2 defaults: arrows + numpad 4/5/6/1 + numpadEnter), `InputManager.cs:224-236` (auto-assign gives
  the first pad to P1), `InputManager.cs:30` (`Mode` is not saved in `GameSettings`).
- Why: `docs/UNITY_NOTES.md` promises "press a button to join" on character select; it is not
  implemented. With one gamepad P1 takes it and P2 is left on arrows + numpad, which most laptops do
  not have, so Local Versus is unplayable for P2 until someone finds Settings and rebinds. The device
  choice is lost on restart.
- Fix: on `CharacterSelectScreen` in Local Versus, let any unassigned gamepad that presses a button
  claim the first player slot still on keyboard (call `App.Input.Assign(p, DeviceMode.GamepadOnly, pad)`),
  and let Alt on the keyboard swap sides. Persist `Mode` and the pad's device name per player in
  `GameSettings`. Change the P2 keyboard defaults to non-numpad keys (for example I/O/P/L for
  L/M/H/S, right Shift for Start) or bind both sets.

**M3. Emission and sprite tint properties are not declared `[HDR]` (likely blown-out bloom)**
- Where: `Assets/Resources/Shaders/Toon.shader:10` (`_EmissionColor`), `Sprite.shader:7` and
  `SpriteAdd.shader:7` (`_Color`, labelled "Tint (HDR)" but typed plain `Color`). Values above 1 are
  written at `RobotView.cs:293-295` (base x 2.4..3.3 x boost) and by `Mats.NewToon`/`NewSprite`.
- Why: the project is in linear colour space. A non-HDR colour property is treated as sRGB and
  converted to linear when set; for values above 1 that conversion is a power curve, so 3.3 becomes
  roughly 14. Emissive parts and additive sprites will then be far brighter than authored. I could not
  run it, so treat the size of the effect as unverified, but the declaration is wrong either way.
- Fix: change the three property lines to `[HDR] _EmissionColor (...)` and `[HDR] _Color (...)`, then
  check bloom on the first open and retune the multipliers if it now looks dim.

**M4. The button that closes a menu also acts in the fight; gamepad B is not Back**
- Where: `Assets/Scripts/Game/MatchScreens.cs:119, 130-134, 148` (pause Resume by Confirm, Cancel or
  Start pops the overlay on the press), `InputManager.cs:158` (`menu.Cancel = pressed[5]`, the M
  button = gamepad North), `InputManager.cs:278` (keyboard cancel is Backspace).
- Why: the sim sees the still-held button as a fresh press on the first step after unpausing, so
  resuming with L or M throws a jab or medium. The same applies to the last menu confirm before a
  match if it is held through the intro (the sim test
  `ButtonsHeldThroughTheIntroDoNotFireWhenTheRoundStarts` shows the sim itself is safe at round start,
  so the pause case is the live one). Separately, every player will press B/Circle to go back and
  nothing will happen.
- Fix: in `InputManager`, add a per-player "swallow until released" mask: set it to the currently held
  attack buttons when an overlay pops or a match starts, and AND it out of the `InputFrame` until
  each bit is released. Add `<Gamepad>/buttonEast` (and Escape where it is not Start) as an extra
  menu Cancel source that does not depend on the M binding.

**M5. The audio mixer asset is created by reflection on first open and nothing checks it**
- Where: `Assets/Scripts/Editor/ProjectSetup.cs` (`SetupMixer`, reflection on
  `UnityEditor.Audio.AudioMixerController`), `Assets/Scripts/Game/AudioSystem.cs:38`
  (`Resources.Load("Audio/MainMixer")`).
- Why: I checked every reflected member against UnityCsReference and they exist with those
  signatures, so I expect it to work. If it fails, the exception is caught, `AudioSystem` falls back
  to per-source volume and the spec's mixer channels (SFX, UI, Ambience, Music) silently do not
  exist; a player build made before the asset exists ships without it.
- Fix: after the first open confirm `Assets/Resources/Audio/MainMixer.mixer` exists with groups
  SFX/UI/Ambience/Music and exposed parameters MasterVol, SfxVol, UiVol, AmbVol, MusicVol, then
  commit it (with its .meta) so no other machine depends on the reflection path. Make
  `BuildTools.Build` fail with a clear error if the asset is missing.

### Minor

- `ProjectSettings/ProjectSettings.asset` is minimal hand-written YAML. Unity should fill defaults;
  after first open confirm Colour Space = Linear and Active Input Handling = Input System Package.
- `Packages/manifest.json:3` pins Input System 1.14.0; the compile check ran against 1.14.2. Pin
  1.14.2. `ProjectVersion.txt` says 6000.3.18f1; a different installed patch only triggers a Hub prompt.
- No `.meta` files, `Assets/Settings`, scene or mixer are committed. Commit what the first open
  generates, otherwise GUIDs differ per machine.
- `Assets/Scripts/Editor/BuildTools.cs:14-17`: Build All builds WebGL after Windows and leaves the
  editor switched to WebGL; Windows target support is not checked.
- `ProjectSetup` sets `vSyncCount` only on the current quality level; the renderer asset is created
  with a reflected enum value 0 that works only through the switch default in URP.
- `Match.cs:286-290`: camera shake does not decay while paused (dt = 0), so the view jitters behind
  the pause menu if you pause mid-shake. Decay with unscaled time or zero it on pause.
- `MatchScreens.cs:323`: results header strip probably overlaps the result burst text; check layout.
- `Hud.cs:284`: match-end banner says "PLAYER n" even when the winner is the CPU.
- `MatchScreens.cs:259-260`: training upgrade list (18 rows) runs into the description label.
- Per-frame garbage: `TrainingTools.cs:167, 175-190` rebuilds the input-display string and an
  outlined Text every frame; HUD timer strings are rebuilt every frame; `RobotView.cs:295` compares
  `material.name` (allocates) every frame. Cache and update only on change.
- Training input display and frame data cover P1 only; F8 frame-step works only while paused.
- Rebinding (`InputManager.cs:105-127`): no duplicate-binding handling; left stick is not
  rebindable; Escape cancels a rebind so Start cannot be bound to Escape; a gamepad-only player has
  no way to cancel a rebind.
- Static caches (`MenuStage`, `Mats`, `ghostMat` at `RobotView.cs:372`, `MeshUtil` bake cache) go
  stale if "Enter Play Mode without domain reload" is turned on. Reset them in a
  `RuntimeInitializeOnLoadMethod(SubsystemRegistration)`.
- No ShadowCaster pass and no blob shadow: robots have no ground contact shadow and may look floaty.
- Arena stage instantiates about 210 crowd robots (roughly 630 renderers); expect a load hitch and
  check WebGL frame rate.
- `RenderKit.cs:24`: `Shader.Find("Universal Render Pipeline/Unlit")` fallback is not guaranteed to
  be in a player build; harmless while the Resources shaders load.
- Vertex colours are not gamma-corrected in linear space, so sky gradients will be lighter than authored.
- Upgrade "icons" on the HUD are letter-code badges, not pictures.

### Sim observations (not bugs)

- Chord window merges presses with gaps of 0 to 2 frames; a gap of 3 is two separate presses.
  `docs/SIM_NOTES.md` says "within 3 frames", which reads as including 3. Fix the wording.
- `BufferFrames = 6` gives a 5-frame early window.
- Strikes resolve before throws, so a strike beats a throw that becomes active on the same frame.
- Air L+M and L+H do nothing (no fallback to a normal).
- Training mode cannot KO even with infinite health off (health floor of 1).
- Headless usage: the CPU almost never uses jump L, EMP, air dash, the 4-hit chain finisher or stomp.

## Spec coverage (Unity layer)

Present: all four modes (Versus CPU with three difficulties, Local Versus, Arcade with six fights,
intro cards, ending and continue, Training with the listed tools); main menu, mode select, character
select with 3D previews and two cursors, stage select, pause, settings (volumes, resolution,
fullscreen, rebinding, input display), results, card picker with timer, downside in red and the
unlock pair; full HUD; the stage, VFX and audio lists.

Missing or partial:
- Device join/assignment on character select (documented, not implemented) and device persistence. See M2.
- Stage select has no stage preview art.
- Upgrade icons are letter badges.
- Robot ground shadows.
- Music mixer channel exists only if the reflection-built mixer was created. See M5.

## Verify on the first open (in this order)

1. Console is free of errors after import; `Assets/Settings` URP assets exist and are assigned in
   Graphics and Quality; colour space Linear; Input System active.
2. `Assets/Resources/Audio/MainMixer.mixer` exists (M5).
3. Press Play: title screen renders with the font, robots are not magenta (shader compile), robots
   face each other and toward the camera.
4. Emissive brightness and bloom (M3).
5. One Local Versus match with a keyboard and one pad (M2), pause and resume with an attack button (M4).
6. Fire many projectiles in Training and watch the Materials count in the Profiler memory module (M1).

## Test inventory

`Tests/ScrapCircuit.Tests` - 249 tests.
- Existing (174): CoreTests, MatchTests, RobotTests, AiTests and friends: frame data, hit detection,
  blocking, throws/techs, parry, meter, scaling, juggle limits, upgrades, specials, AI.
- New, `QaTests.cs` (75 cases):
  - QaInputTests: pair chords at gaps 0/1/2 in both orders; presses 3 and 4 frames apart stay
    separate and neither is eaten; three-button chord rolled in any order; held buttons never
    retrigger; long-held button does not join a later press; buttons held through the intro; buffer
    across hit-stop and super freeze; buffer window length; chord fallback; down-pair gating; late pair.
  - QaCombatTests: corner pushback on hit and block, both corners; projectile in the corner;
    cross-up block direction; strike vs throw on the same frame and one frame apart; simultaneous
    throws and identical actions stay symmetric; parry vs projectile and vs multi-hit beam; meter cap
    and MeterFull firing once; super cost.
  - QaMatchTests: exact round length; time-up by health percent; time-up mid-action; KO on the last
    clock frame; double KO mid-match and at match point; offer composition for 6 robots x 60 seeds;
    four-upgrade cap; winner cannot steer the loser's cards; held confirm does not instant-pick.
  - QaDeterminismTests: CPU matches with every upgrade for 3,600 frames; random inputs with every
    upgrade; snapshot/restore at card pick, super freeze, KO, round end, intro, hit-stop, with live
    actors and at random frames; restore into a fresh sim.
  - QaFuzzTests: 36 pairings of random mashing with invariant checks; release-to-idle soft-lock
    detector (216 runs); mashed matches always finish.
`Tests/Headless` - CPU-vs-CPU sweep over all robot pairs and difficulties.
`Tests/UnityCompileCheck` - check.sh (compile) and lint.sh (static checks).
