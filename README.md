# SCRAP CIRCUIT

A 1v1 2.5D robot fighting game (3D models, side-view gameplay) built in Unity 6.3 LTS with URP.
Robots fight first to 5 round wins. After every round the **loser picks 1 of 3 upgrade cards** that
permanently change how their robot plays for the rest of the match: new moves, new combo routes,
wild modifiers with downsides. Every match builds a different robot.

Six original robots: **VOLT** (all-rounder), **CRUSHER** (grappler), **SIGNAL** (zoner),
**HIVE** (puppet master), **BULWARK** (tank), **GLITCH** (mix-up).
Modes: Versus CPU (3 difficulties), Local Versus, Arcade, Training.

## Opening and playing

See [SETUP_NEEDED.md](SETUP_NEEDED.md) for step-by-step instructions. In short:

1. Install Unity **6000.3.x (Unity 6.3 LTS)** with Windows Build Support.
2. Add this folder as a project in Unity Hub and open it. On first open the project sets itself up
   (scene, URP assets, audio mixer). If asked to enable the new Input System backend, say Yes.
3. Open `Assets/Scenes/Main.unity` and press Play.
4. **Scrap Circuit > Build All** in the top menu makes a Windows build in `Builds/Windows/`.

Other menu items: **Scrap Circuit > Setup Project** (re-run setup), **Build Windows Only**,
**Rebuild Prefabs**.

## Controls

| | Move | Light (L) | Medium (M) | Heavy (H) | Special (S) | Pause |
|---|---|---|---|---|---|---|
| Player 1 keyboard | W A S D | U | I | O | J | Esc |
| Player 2 keyboard | Arrow keys | Numpad 4 | Numpad 5 | Numpad 6 | Numpad 1 | Numpad Enter |
| Gamepad | D-pad or left stick | X / Square | Y / Triangle | RB / R1 | A / Cross | Start |

Menus: directions to move, **L** (or Enter) to confirm, **M** (or Backspace) to go back.
Everything can be rebound per player in **Settings > Player N Controls**; bindings and settings are
saved in Unity's `Application.persistentDataPath`.

### Universal actions (press together, within 3 frames)

| Input | Action |
|---|---|
| Hold back / down-back | Block / low block (overheads must be blocked standing) |
| L, M, H | Normals: standing, crouching (hold down), jumping. Chain L > M > H |
| S | Special 1 |
| L+S, M+S, H+S | Specials 2, 3, 4 (each must be unlocked by its card) |
| L+M | Grab. L+M also techs (escapes) a grab |
| M+H | Dash (hold back for a back dash). Double-tapping a direction also dashes |
| L+H | Parry |
| L+M+H | Super (needs a full meter) |

### Upgrade move inputs

| Upgrade | Input |
|---|---|
| Rocket Boosters | M+H in the air (air dash) |
| Grapple Claw | M+H+S |
| EMP Burst | L+M+S (costs half a meter) |
| Shockwave Stomp | Down + M+H |
| Deployable Turret | Down + L+H |
| Chain Link | H again after L > M > H |

The other nine upgrades are passive (Launcher Mod, Wall Splat, Cancel Circuit, Echo Strike,
Overclock, Ricochet Core, Magnet Arms, Berserker Plating, Self-Destruct Protocol).

### Training mode

Pause for the full options menu (dummy behavior, hitboxes, input display, frame data, infinite
health/meter, position reset, any upgrade or special for either side). Hotkeys while playing:
F1 hitboxes, F2 input display, F3 frame data, F4 dummy mode, F5 reset positions, F6 infinite meter,
F7 infinite health, F8 frame step (while paused).

## Project layout

| Path | What |
|---|---|
| `Assets/Scripts/Sim` | The whole game simulation in pure C# (no UnityEngine): deterministic 60 Hz, integer fixed-point, snapshot/restore, CPU AI. Rollback-netcode ready. |
| `Assets/Scripts/Game` | Unity presentation: input, rendering, animation, VFX, audio, HUD, menus. |
| `Assets/Scripts/Editor` | First-open setup, build menu, import settings. |
| `Assets/Resources/Data` | All frame data and tuning as JSON (`universal.json` + one file per robot). |
| `Assets/Resources/Shaders` | Toon shader with outlines, sprite shaders. |
| `Assets/Art/Resources/Models`, `ArtSource` | FBX models and the Blender Python scripts that build them. |
| `Assets/Audio/Resources/SFX`, `Tools/audio` | Sound effects and the scripts that synthesize them. |
| `Tests` | `dotnet` tests for the sim, headless CPU-vs-CPU match runner, Unity compile check. |
| `docs` | Design notes: `SIM_NOTES.md` (rules, JSON schema), `UNITY_NOTES.md`, `ANIM_LIST.md`, contracts. |

## Tests (no Unity needed)

```
dotnet test Tests/ScrapCircuit.Tests                        # sim unit tests
dotnet run --project Tests/Headless -c Release -- --quick   # CPU-vs-CPU matches: crashes, soft-locks, infinites
bash Tests/UnityCompileCheck/check.sh                       # compiles the Unity C# against real Unity 6.3 package sources
bash Tests/UnityCompileCheck/lint.sh                        # static checks (sim purity, resource paths, shaders, data)
```

## Tuning moves

All frame data lives in `Assets/Resources/Data/*.json`: startup, active, recovery, damage, hitstun,
blockstun, pushback, hitboxes, cancels and more. Edit a number, press Play. The schema is documented
in `docs/SIM_NOTES.md` ("Data files"). Units are millimetres, frames and permille; a move with
`startup` N first hits on frame N+1.

## How to add a robot

1. **Data**: copy a robot file in `Assets/Resources/Data/` to `<id>.json`, change `id`, `name`,
   stats and moves. Slots: `5L 5M 5H 2L 2M 2H jL jM jH throw sp1 sp2 sp3 sp4 super`. Specials 2 to 4
   automatically become that robot's three unlock cards (their `name` and `desc` are the card text).
2. **Roster order**: add the id to `GameDataLoader.RosterOrder` (`Assets/Scripts/Game/GameApp.cs`)
   and to `RobotLook.Ids`, `RobotLook.Models` and the two palettes (`Assets/Scripts/Game/UiKit.cs`).
3. **Model**: follow `docs/ART_CONTRACT.md` (named rigid parts, pivots at joints, sockets) and
   export `Assets/Art/Resources/Models/<Name>.fbx`. Without a model the game shows a placeholder
   rig built from primitives, so you can test gameplay first.
4. **Animation**: each move's `anim` names a clip in `AnimLibrary` (`Assets/Scripts/Game/Anim.cs`).
   Unknown names fall back by keyword and move type, so new moves animate immediately; add a
   bespoke clip with `Move("name", K(...), ...)` when you want one.
5. **Tests**: add the file to the roster in `Tests/ScrapCircuit.Tests/RobotTests.cs` and run the
   headless runner to check balance and catch infinites.

## How to add an upgrade

1. Add a value to the `Upgrade` enum in `Assets/Scripts/Sim/Data.cs` (before `Count`) and an entry
   in the `upgrades` list of `universal.json` (id = enum name, name, category, input, desc, downside).
2. If it adds a move, define the move in `universal.json` and give it a slot (see `Slot` in
   `Data.cs`) and an input in the chord table in `GameSim.Fighter.cs`.
3. If it changes rules, check `fighter.Has(Upgrade.YourUpgrade)` where the rule lives
   (`GameSim.Combat.cs` for hits, `GameSim.Actors.cs` for projectiles, `GameSim.Fighter.cs` for movement).
4. Give it a two-letter badge in `UiKit.UpgradeCodes` and, optionally, an attachment model in
   `RobotView.RebuildAttachments`.
5. Add a test in `Tests/ScrapCircuit.Tests/UpgradeTests.cs`. Training mode can toggle it on at once.

## Audio

Sound effects only. The mixer (`Assets/Resources/Audio/MainMixer.mixer`, created by the setup
script) has SFX, UI, Ambience and an empty **Music** group; `AudioSystem.MusicSource` is already
routed to it, so adding music later is: assign a clip and call `Play()`.

## Credits

Models, sounds and code were generated for this project (see `ArtSource/README.md` and
`Assets/Audio/SOUND_CREDITS.md`). Font: Bangers (SIL Open Font License, `Assets/Resources/Fonts`).
