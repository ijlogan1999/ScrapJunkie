# Unity layer design (lead's decisions)

Unity cannot run in the cloud, so the Unity side is written to be robust without ever having been
opened: almost everything is built in code at runtime, and very little depends on serialized assets.

## Project
- Unity 6.3 LTS (`ProjectSettings/ProjectVersion.txt` = 6000.3.x). `Packages/manifest.json`: URP 17.3,
  Input System 1.14, uGUI 2.0, plus the built-in modules that are needed (audio, particles, UI, IMGUI,
  animation, physics off). No TextMeshPro essentials: UI text uses `UnityEngine.UI.Text` with a TTF in
  `Assets/Resources/Fonts` (a comic display font under OFL, license file next to it).
- No `.meta` files are committed. Nothing references assets by GUID: runtime code loads by
  `Resources.Load` path, and the editor setup script creates the scene and settings assets.
- Assemblies: `ScrapCircuit.Sim` (pure C#, Assets/Scripts/Sim), `ScrapCircuit.Game` (runtime,
  Assets/Scripts/Game, references Sim, Unity.InputSystem, URP runtime + Core runtime, UnityEngine.UI),
  `ScrapCircuit.Editor` (Assets/Scripts/Editor, editor only).
- Editor: `[InitializeOnLoad]` first-open setup creates `Assets/Scenes/Main.unity` (camera, light,
  `GameBootstrap` object), URP asset + renderer (`Assets/Settings`), assigns it in Graphics and
  Quality settings, sets linear color space, adds the scene to Build Settings. Menu
  `Scrap Circuit > Setup Project`, `Scrap Circuit > Build All` (Windows x64 to `Builds/Windows`, and
  WebGL if the module is installed), `Scrap Circuit > Rebuild Prefabs` (robot prefabs from FBX into
  `Assets/Resources/Prefabs`, optional; runtime falls back to the FBX directly).
  `AssetPostprocessor` sets model import (scale 1, no animation, no materials import surprises) and
  audio import (ambience loops streaming, no normalize).
- Runtime must also work if the scene only has an empty GameObject: `GameBootstrap` creates
  everything else (camera rig, lights, post-processing Volume with Bloom/ColorAdjustments/Vignette
  made in code, UI canvas, audio sources).

## Flow
`GameBootstrap` -> `GameApp` (singleton, state machine of screens): Title/Main menu -> Mode select
-> Robot bay (`RobotBayScreen`: SCRAPPER plus a preview of the six paths; nothing is chosen here)
-> Stage select -> Match (`MatchRunner`) -> Results -> back. Pause overlay,
Settings, Training menu, Arcade ladder, Upgrade card picker.

`MatchRunner` owns a `GameSim`, steps it at fixed 60 Hz from an accumulator (max 4 steps/frame,
never uses deltaTime inside the sim), feeds it one `InputFrame` per player per step from
`IInputSource` (human device, CPU AI, or none), then hands `sim.S` + `sim.Events` to the views:
`RobotView` (model + procedural animation), `ActorViews`, `CameraRig`, `VfxSystem`, `AudioSystem`,
`Hud`. Views interpolate nothing across sim frames except camera smoothing. Hit-stop, super freeze
and KO slow-motion all come from the sim state; the presentation only adds shake and effects.

## Input
Built in code with the Input System (no .inputactions asset): one action map per player with
Up/Down/Left/Right/L/M/H/S/Start/Select... Player 1 default keyboard WASD + U I O J (L M H S),
Player 2 arrows + numpad 4 5 6 1; any gamepad: d-pad/left stick, X/Y/RB/A = L/M/H/S (West, North,
RightShoulder, South), Start = pause. Devices are assigned per player (keyboard halves or a specific
gamepad) on the robot bay screen by pressing H. Rebinding uses
`PerformInteractiveRebinding`, saved with `SaveBindingOverridesAsJson` to
`Application.persistentDataPath/bindings_p{n}.json`. Settings saved as JSON in the same folder.
Menus are navigated by the same actions through our own focus system (no EventSystem dependency).

## Rendering
- Shaders in `Assets/Resources/Shaders`: `ScrapCircuit/Toon` (URP forward, 2-3 band cel ramp,
  halftone in shadow, rim, emissive HDR for bloom, flash color for hit feedback) with an inverted-hull
  outline pass (`LightMode = SRPDefaultUnlit`), `ScrapCircuit/Unlit` helpers for VFX, UI sprites
  generated procedurally (halftone dots, speed lines, bursts, skewed panels).
- Robots: load `Models/<Name>` FBX; materials replaced by toon materials using the imported base
  colors (material names contain Body / Accent / Emissive); P2 mirror matches get an alternate
  palette. If a model is missing, `PlaceholderRig` builds primitives with the same hierarchy names.
- After import each part's local X is lateral, Y up, Z forward: rotate about X to swing a limb
  forward/back. Find parts by name anywhere under the model (the FBX `Root` may be merged).
- Sim to world: x mm -> X metres (x/1000), y -> Y. Robots face along X in the world, so the model
  (which faces +Z) is rotated +90° about Y for facing +1 and -90° for facing -1, turned a little
  toward the camera. Camera looks down -Z... i.e. sits at negative Z looking toward +Z.
- Animation is procedural: `AnimLibrary` holds named clips made of key poses (joint Euler angles +
  root offset + squash/stretch) with easing, driven by the sim's state/move frame so it is exactly
  in sync and rewinds for free. Moves refer to clips by `MoveDef.Anim`; unknown names fall back by
  move kind/level so new data never breaks.

## Body part visuals
`RobotView.SetBuild` assembles the robot from parts: the chest's model is the skeleton and heads, arms and legs
from other kit models are grafted on joint by joint (mesh, materials, decorations, sockets). This relies on every
robot model sharing the hierarchy in `docs/ART_CONTRACT.md`. Stock parts use the Volt model in bare metal (grey
for player 1, rust for player 2). `RobotLook.PartLooks` maps a fighter's parts to models. NEVER RUN IN UNITY YET:
check for floating or sunken joints where parts of different sizes meet. The section below describes the
earlier whole-chassis swap and is superseded by this.

## Path visuals (one-robot design)
`RobotLook.LookFor(sim, p)` is the look a fighter shows: `scrap` (the Volt model recolored as bare metal)
until it has a path, then the path's kit model. `RobotView.Sync` calls `SetLook` when that changes, so the
robot swaps chassis the moment the first card is picked. All looks are scaled toward one height because they
share SCRAPPER's hurtboxes. Player 2 uses the alternate palette whenever both fighters show the same look.
Arcade is a ladder of six SCRAPPERs, one per path, with pre-installed cards (`GameFlow.ArcadeBuild`).
