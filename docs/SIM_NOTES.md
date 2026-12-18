# Sim design notes (lead's decisions; keep in sync with code)

Assembly `ScrapCircuit.Sim` (Assets/Scripts/Sim, asmdef noEngineReferences, C# 9, netstandard2.1).
No UnityEngine, no floats/doubles in simulation, no System.Random, no Dictionary iteration in logic.

## Units (fixed-point = integers)
- Position: millimetres (int). Velocity: mm per frame. 60 frames per second.
- Ratios: permille (1000 = 100%). Meter: 0..1000 (1000 = one full bar, the max).
- Stage: walls at x = ±7000, floor y = 0. Fighters start at x = ±1500. +x is screen right.
- Facing: +1 or -1. Move data is authored facing +1 and mirrored.

## Step
`GameSim.Step(InputFrame p1, InputFrame p2)` advances exactly one frame. `GameState` holds
everything (fighters, actors, match, RNG). `GameState.Clone()/CopyFrom()` snapshot and restore;
`Checksum()` hashes all fields. Events for presentation (`SimEvent` list) are output only, cleared
each step, never read by logic.

## Input
InputFrame = bitmask: Up, Down, Left, Right, L, M, H, S. Per player 32-frame history in state.
Chord rule: a press starts the best action immediately (zero latency). Presses within 3 frames of
each other form a chord; if a bigger chord completes within 3 frames of the first press the started
action is replaced ("kara upgrade") as long as it has not reached an active frame. Priority:
3-button > pair > single. Locked special inputs do nothing (they do not fall back to a normal).
5-frame buffer: an action requested while not actionable fires on the first actionable frame.

| Input | Action |
|---|---|
| L / M / H | normals (standing, crouching with Down, jumping in air) |
| S | Special 1 |
| S / L+S / M+S / H+S | Special slots 1 to 4 (filled by special cards in pick order) |
| L+M | Grab; L+M within 13 real frames after being grabbed (6f grab freeze + 7f window), or up to 8 frames before the grab connects (i.e. during its startup) = tech |
| M+H | Dash (back if holding back, else forward); double-tap direction also dashes |
| L+H | Parry |
| L+M+H | Super (1000 meter) |
| M+H in air | Air dash (Rocket Boosters) |
| M+H+S | Grapple Claw (upgrade) — reassigned from the spec's back+M+H, which is back dash |
| L+M+S | EMP Burst (upgrade, 500 meter) |
| Down + M+H | Shockwave Stomp (upgrade) |
| Down + L+H | Deployable Turret (upgrade) |
| H after L>M>H chain | Chain Link finisher (upgrade) |

## Frame data convention
`startup` = frames before the first active frame; the move hits on frame startup+1.
total = startup + active + recovery. Advantage on hit = hitstun - (active-1) - recovery.
All moves live in `Assets/Resources/Data/*.json` (universal.json + one file per robot).

## Combat rules
- Hit-stop by level: light 6, medium 9, heavy 12, special 12, super 16 (both fighters; projectiles freeze only the victim).
- Blocking: hold back while actionable and grounded. Guard types: mid, low (must crouch-block), high/overhead (must stand-block). No air block. Chip: specials/supers do 12% on block.
- Throw: 5f startup, cannot hit airborne, hitstun/blockstun or just-recovered (6f protection) opponents. Tech window 7f. Command grabs cannot be teched.
- Parry: active frames 2–9, total 38. On success the defender is free after 4f, gains 150 meter, and the attacker is locked for an extra 18f (strikes). Throws beat parry.
- Scaling per combo hit: 100,100,80,70,60,50,40,30,20,10 %. Min 1 damage. Supers minimum 40%.
- Juggle: each air hit adds the move's juggle cost (default 2); at 8 or more the victim becomes invulnerable until landing. Hitstun decays 1f per combo hit beyond 5.
- Knockdown 30f then 12f getup (invulnerable), then 6f throw protection.
- Meter: attacker +damage*0.9 on hit, +damage*0.3 on block; victim +damage*0.6.
- Round: 99 s timer; KO or time-out (higher health wins; tie = both get a pip). First to 5.
- After a round the loser picks 1 of 3 cards (900 frames; Left/Right move, L confirms after a 20-frame grace, auto-pick of the highlighted card on timeout). Max 4 upgrades. A draw gives both a pip and no card; a draw at match point plays a decider.
- Self-Destruct Protocol: explosion damage to the winner carries into their next round's starting health (rounds reset health otherwise).
- Overclock: the fighter's own action timeline gets a 5th tick every 4 frames (25% faster) while moving or attacking.

## Implementation details (as built)

Files in `Assets/Scripts/Sim`: `Json.cs` (parser), `Input.cs` (Btn, InputFrame, Fx, Rect), `Data.cs` (defs, Tuning,
GameData.Load), `State.cs` (FighterState/ActorState/MatchState structs, GameState), `Events.cs`,
`GameSim.cs` (Step, phases, cards, training API, queries), `GameSim.Fighter.cs` (commands, state machine, bodies),
`GameSim.Combat.cs` (hit detection and application, throws), `GameSim.Actors.cs` (projectiles, drone, mine, turret...).

- Frame order inside `Step`: record inputs, read commands (both), super-freeze check, per fighter
  (timers, tech check, hit-stop or tick), bodies, actors, hits (strikes found for both first so they trade,
  then throws, strikes vs actors, actors vs actors, actors vs fighters), bodies, round timer / KO.
- A fighter tick is: expire finished state, try to execute the buffered command, state update, integrate.
  A press on frame t processes move frame 1 on frame t, so a move with `startup` N hits on frame t+N.
- Kara upgrade is allowed only during startup with no contact (or during a dash), within 3 frames, and only
  if the bigger chord resolves to a higher tier. A 3-button chord that cannot be used (no meter, upgrade not
  owned) falls back to its pair (L+M > M+H > L+H). A locked special pair cancels the normal that started it.
- Cancels need contact and must happen within 12 ticks of it: normals chain upward (L<M<H) into normals, into
  specials and supers; specials into supers; special into a different special only with Cancel Circuit (once
  per combo). Move flags `cancelChain/cancelSpecial/cancelSuper` can switch these off per move.
- Blocking needs state Idle or BlockStun, grounded, holding away from the hit source. No chip KO (floor 1).
- Dashes are committed for their whole duration; back dash is strike-invulnerable for 6 frames. Air dash
  allows air attacks from its 6th frame.
- Pre-jump is 4 frames and throw-invulnerable. No air control. Landing recovery 3f (moves: `landRecovery`).
- Every air hit puts the victim in AirHit until they land (knockdown). Throws set juggle to the limit.
- KO phase lasts 150 frames; for the first 60 the world advances every third frame (slow motion is part of the
  sim, so the presentation just renders). The winner keeps control during it and can block a Self-Destruct.
- Overclock never skips an active frame (the extra tick is suppressed while a hitbox is out).
- Wall Splat triggers within 1.5 m of the wall behind the victim, on level >= 2 hits, once per combo.
- Echo Strike: the afterimage does half of the triggering hit's base damage 14 frames later and does not
  count toward the every-third-hit counter.
- Stage: max separation between fighters is 9.5 m. Body push-apart is skipped while one fighter is knocked down.
- `GameState.Checksum()` is reflection based (covers all fields automatically); use it for tests and desync
  checks, not every frame in a build.

## Data files

`GameData.Load(universalJsonText, robotJsonTexts)`; robots are indexed in the order given. Comments (`//`) are
allowed, numbers must be integers. A robot file overrides a universal move/actor by defining the same name.

### Robot file
```
{ "id": "volt", "name": "VOLT", "role": "All-rounder",
  "health": 1000, "walkF": 55, "walkB": 42, "jumpVy": 190, "jumpVx": 62, "gravity": 8,
  "dashFFrames": 16, "dashFSpeed": 140, "dashBFrames": 18, "dashBSpeed": 120, "airDashFrames": 12, "airDashSpeed": 150,
  "bodyHalf": 380, "standW": 760, "standH": 1900, "crouchW": 800, "crouchH": 1200, "airW": 760, "airH": 1500,
  "drone": "drone",            // optional: actor name used by the drone "deploy" command
  "actors": { name: ActorDef, ... },
  "moves":  { slot: MoveDef, ... } }
```
Move slots: `5L 5M 5H 2L 2M 2H jL jM jH throw sp1 sp2 sp3 sp4 super` (robot) and `parry emp grapple stomp turret chain4`
(universal, overridable). `<slot>_air` is the air version (otherwise `"airOk": true` reuses the ground move in the
air). Any other key is an extra move reachable only by name (e.g. a counter's follow-up). Specials 2-4 that are
defined become that robot's three unlock cards; `name` and `desc` of the move are the card text.

### MoveDef (all optional except the frame counts)
| Key | Meaning |
|---|---|
| `name`, `desc`, `anim` | display name, card text, animation clip name for Unity |
| `kind` | `normal special super throw util` (inferred from the slot) |
| `level` | 0 light, 1 medium, 2 heavy, 3 special, 4 super (inferred); drives hit-stop, VFX size, armor rules |
| `startup`, `active`, `recovery` | frames; hits first on frame startup+1 |
| `damage hitstun blockstun pushback pushbackBlock` | hit data (pushback is mm/frame, decays 15% per frame, about 6.7x total distance) |
| `guard` | `mid` (default), `low`, `high` (overhead; default for air normals), `unblockable` |
| `launch: [vx, vy]` | launches (victim falls and is knocked down); `knockdown: true` is a small default launch |
| `juggle` | juggle cost (default 2; limit 8) |
| `wallBounce`, `nullify`, `pullTo`, `chip` | always wall-bounce once per combo; destroy projectiles; drag victim to this distance; chip permille |
| `hitbox: [x, y, w, h]` | single box for the whole active window. x = forward offset from the fighter's center, y from the feet |
| `hitboxes: [{frames:[from,to], box:[x,y,w,h], group:n, ...hit overrides}]` | several boxes. Boxes with the same `group` hit once together; different groups make a multi-hit move. Each entry can override any hit key |
| `motion: [{frames:[from,to], vx}]` | forward speed while in those frames (advancing strikes, runs, slides) |
| `effects: [...]` | timed effects, each with `frame` and one of: `"vel":[vx,vy]` (hop/rise), `"spawn":"actor","x":..,"y":..`, `"teleport":"rel|dir|behind","dist":..`, `"drone":"deploy|attack|recall|swap","x":..`, `"event":"name"` (custom presentation cue) |
| `invuln: [from,to]`, `projInvuln: [from,to]` | full / projectile-only invulnerability frames |
| `armor: [from,to,hits]` | super armor window (not against throws or supers) |
| `parry: [from,to]` | parry window |
| `counter: {frames:[from,to], move:"name"}` | counter stance; a strike in the window starts the named move |
| `throw: {range, techable, hitFrame, recovery}` | the move is a throw; `active` frames are the grab window; damage/launch come from the move |
| `feint: true` | may be started during the startup of the fighter's own move (fake-out cancel) |
| `airOk`, `groundOk`, `crouch`, `landRecovery` | usability and stance flags |
| `meterCost`, `meterGain`, `superFreeze` | defaults: super costs 1000 and freezes 40 frames |
| `cancelChain`, `cancelSpecial`, `cancelSuper` | cancel permissions out of this move |

Annotated example (Volt's uppercut):
```
"sp2": { "name": "Thunder Upper", "desc": "Invincible rising anti-air uppercut.", "anim": "uppercut",
  "startup": 4, "active": 10, "recovery": 30,          // 44 frames unless it lands first
  "invuln": [1, 7], "landRecovery": 14, "cancelSuper": false,
  "damage": 110, "hitstun": 24, "blockstun": 16, "pushback": 60, "launch": [40, 150],
  "hitboxes": [
    { "frames": [5, 7],  "box": [100, 800, 800, 1300], "group": 0 },                 // strong early hit
    { "frames": [8, 14], "box": [100, 1000, 700, 1300], "group": 0, "damage": 70 }   // same group: only one connects
  ],
  "effects": [ { "frame": 5, "vel": [30, 150] } ] }    // leaves the ground on frame 5
```

### ActorDef
`kind`: `projectile` (straight), `arc` (uses `gravity`, explodes into `explodeActor` on the ground), `wave` (ground
shockwave), `beam` (stationary multi-hit, not stopped by projectiles), `mine`, `drone`, `turret`, `echo`, `explosion`.
Keys: `visual`, `vx vy gravity life`, `hitbox:[dx,dy,w,h]` (relative to the actor, use dx = -w/2 to center), all hit
keys of a move, `hits`, `hitInterval`, `startup`/`active` (echo, explosion), `max` + `replace` (limit per owner:
replace the oldest or fizzle), `hp` + `hurtbox` (destructible), `aim: true` + `speed` (fired at the opponent),
mine: `armTime triggerRange fuse explodeActor`; turret/drone: `fireInterval fireActor hoverY`; drone: `speed
attackFrames rebuild` (its hit keys apply while attacking or being recalled).
Drone commands: deploy (or reposition if already out), attack (dive at the opponent), recall (flies back, hitting
on the way; 45-frame rebuild), swap (trade places). A destroyed drone rebuilds after `rebuild` frames.

### universal.json
`tuning` (any field of `Tuning` in Data.cs), `actors`, `moves`, `upgrades` (15 entries: id = Upgrade enum name,
name, category move/combo/wild, input, desc, downside).

## One robot, six paths (owner's change, 2026-12-18)
The owner replaced the six-robot roster with one robot that evolves. The six-robot version is kept on the
branch `six-robots-v1`.
- `scrap.json` is the only playable robot (SCRAPPER): normals, throw, a basic super, no specials.
- `universal.json` `paths`: striker (kit volt), grappler (crusher), zoner (signal), puppeteer (hive), tank
  (bulwark), trickster (glitch). A kit's sp1..sp4 and super are the path's specials and super. Every upgrade has a
  `path`.
- Card ids: 0..14 = `Upgrade` enum, `100 + path * 4 + (n - 1)` = special n of a path (`GameData.SpecialCardId`).
  `GameData.Cards` lists all 39 as `CardDef`.
- `FighterState.Sp1..Sp4` hold the installed special per slot (move index + 1), `PathP1` the path, `SuperP1` the
  path's super. A special card fills the first free slot; four specials at most.
- Offers (`GameSim.BuildOffer`): with no path yet, three signature specials (sp1) from three different paths.
  The first pathed card sets the path and swaps the super. Afterwards slot 0 is always a card from the fighter's
  own path (while one is available) and the other two are drawn from every available card.
- A special with `"requires": "sp1"` (the drone commands) is only offered once that special is installed.
- `MatchConfig.Build0/Build1`: cards a fighter starts with (arcade opponents, tests); they do not use up picks.
- Training/debug: `SetCard`, `HasCard`, `SetPath`, `CardAvailable`. CPU style hints come from the path's kit.

## Body parts and stats (owner's change, 2026-12-18)
Every card is a body part. `CardDef.Body` is its body slot (`BodySlot`: head, arms, chest, legs) and
`CardDef.Stats` its stat offsets (`Stat`: speed, power, armor, weight, charge; permille).
- Data: kit specials carry `"part"`; each path's four specials cover the four slots. Every upgrade in
  `universal.json` carries `"part"`. A path's `"stats"` is what each of its parts adds; an upgrade may override.
- `FighterState.PartHead/PartArms/PartChest/PartLegs` hold the installed card (id + 1). `StSpeed..StCharge` are
  the summed, clamped (+/-400) totals, recomputed by `RecomputeStats` whenever a part changes.
- One part per body slot. `CardAvailable` is false for a part whose slot is taken, so offers only hold parts for
  slots that still have the stock part, and a build is complete at four parts. `SetCard` (training, builds)
  replaces the part in an occupied slot.
- First pick (owner's clarification, same day): the first offer is three CORES, the chest parts of three
  different paths (`GameData.CoreCard`). Only the torso changes. The core's path is the one guaranteed in later
  offers and supplies the super. Because the chest is always taken first, no upgrade may use the chest slot.
- CPU style hints come from the path's kit only once the build owns that kit's first special.
- Super (owner's request, same day; replaces an earlier light/medium/heavy split): ONE super on L+M+H built
  from three segments. The torso part supplies the start, the arms part the middle, the legs part the end; a stock
  slot uses the robot's own segment (`super`, `super_mid`, `super_end` in `scrap.json`). A kit's segments are its
  `seg_start`, `seg_mid`, `seg_end` moves (`PathDef.Super/SuperMid/SuperEnd`). Heads supply none.
  `GameSim.SuperSegment(p, seg)` resolves them; `FighterState.SuperSeg` is the segment being performed.
  Chaining (`TryChainSuper`): `Tuning.SuperLinkFrames` after a segment's last active frame, if the opponent is in
  hit-stun or block-stun, the next segment starts. After a clean hit the attacker is placed `SuperTrackDist` in
  front of the opponent and a grounded opponent's hit-stun is topped up, so any mix of segments links. A whiffed
  segment ends the chain. Only the start costs meter and freezes the screen. Each segment's `name` is one word;
  the UI joins the three ("JUNKYARD THUNDER RUSH").
- Where stats apply: Speed scales walk, dash, air dash and jump drift (`Spd`). Power scales damage dealt
  (`ApplyHit`, throws). Armor scales damage taken (`ScaleDamage`). Weight scales pushback and launch distance
  taken, not launch height. Charge scales meter gain (`AddMeter`).
- `SetUpgrade`/`SetUnlock` are raw debug switches kept for engine tests; they bypass body slots and stats.

## Roster data (milestone 3)
Load order in the game: `scrap, volt, crusher, signal, hive, bulwark, glitch` (`GameDataLoader.RosterOrder`).
Files: `Assets/Resources/Data/<id>.json`. Animation clip names, actor visuals and custom events are listed in
`docs/ANIM_LIST.md`. Robot files may also set CPU style hints: `aiRange` (preferred distance, mm), `aiAggro` and
`aiZone` (permille); they are read by the CPU only and never by the simulation.
- A move with `"startup": 0` is active on the frame it is pressed (Crusher's super grab connects before the super
  freeze, so it cannot be jumped after the flash).
- Hive: the drone fires `sting` on its own every 60 frames while hovering; S with a drone out repositions it.
- Self-Destruct/Overclock etc. are unchanged from the notes above.

## CPU AI (milestone 5) — `Assets/Scripts/Sim/AI`
- `CpuPlayer(GameData data, int player, Difficulty level, uint seed)`; `Difficulty { Easy, Normal, Hard }`.
- Every frame, before `GameSim.Step`: `InputFrame input = cpu.Think(sim);`. Call it in every phase: it also moves the
  card cursor and confirms during `Phase.CardPick` (it never lets the 15 s timer run out), and returns nothing in
  intros and round ends. `cpu.PickCard(sim)` exposes the card choice (offer index) for UI hints.
- Snapshots: `cpu.Clone()` (all AI state is inside the object; keep the clone next to the `GameState` snapshot).
- Fairness: it reads only `sim.S` (public state) and `GameData`, never `GameSim.In` or the input history, and sees the
  opponent's state/move through a reaction-delay buffer (Easy 24f, Normal 14f, Hard 8f). Per-difficulty chances
  control blocking, correct high/low guard, anti-airs, punishes, combos, throw techs, parries and hesitation.
- `AiTables`/`MoveInfo` derive what each move is good for from its frame data (reach, startup, guard type, projectile,
  throw, armor, invulnerability, teleport, drone command...), so new robots and retuned moves need no AI changes.
- `AutoMatch.Run(data, robot0, robot1, d0, d1, seed, roundsToWin, frameCap)` plays a whole CPU-vs-CPU match and returns
  `MatchStats` (winner, rounds, time-outs, longest combo, soft-lock reason, card picks, move usage).
- Headless runner: `dotnet run --project Tests/Headless -c Release -- [--quick] [--seeds N] [--mix hh,nn,ee,he,eh,hn]`
  prints win-rate tables for all 36 pairings and exits non-zero on a crash, soft-lock, a combo over 25 hits or a
  combo over 60% of the victim's health (the victim's own Overclock penalty is not counted).

## Combo feel (playtest pass, 2026-12-18)

- **Combo step-in.** A normal started while the opponent is in hitstun or being juggled slides its user forward during
  startup (up to `ComboPullSpeed` mm per frame) until the first hitbox reaches with `ComboPullMargin` to spare. So if a
  light connects, light > medium > heavy connects at any range. It does not apply on block or on whiff.
- **Down + Heavy always launches** (`LauncherVx`/`LauncherVy`), for every robot. Launcher Mod now makes the standing
  Heavy launch too.
- **Jump cancel.** When a grounded normal launches on hit, holding Up within the cancel window cancels the recovery
  into a jump that goes toward the opponent even with no direction held. Route: L, M, Down+H, hold Up, air L, M, H.
- Pinned by `Tests/ScrapCircuit.Tests/ComboFeelTests.cs`.

## Part moves (command normals, 2026-12-18)

- Four extra ground normals, one per body slot: **arms = forward + H, legs = forward + M, head = back + H,
  torso = back + M**. Keys `part_arms`, `part_legs`, `part_head`, `part_chest` in `scrap.json` (stock versions) and in
  each kit file (that type's versions). `GameSim.PartMove(p, body)` picks by the type of the part fitted in that slot,
  special part or upgrade part alike. 28 moves in total.
- They are `MoveKind.Normal` with `IsCommand`. Chains: any plain normal of the same or lower level cancels into one
  (L > M > H > forward + H), and they obey the usual level rule going out.
- Directions are buffered with the button press (`FighterState.BufDir`), so forward + H pressed during hit-stop still
  comes out as forward + H.
- The CPU does not use part moves yet.

## CPU difficulty

Five steps: Easy, Novice, Intermediate, Hard, Expert (`Difficulty`). Hard is the old Normal and Expert the old Hard.
Novice and Intermediate are one third and two thirds of the way from Easy to Hard on every parameter. Measured
bot-vs-bot (24 matches per pair): each step beats the one below 70 to 83% of the time.
