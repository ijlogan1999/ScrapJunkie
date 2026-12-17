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
| L+S / M+S / H+S | Special 2 / 3 / 4 (need unlock cards) |
| L+M | Grab; L+M when grabbed (7-frame window, or during grab startup) = tech |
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
- After a round the loser picks 1 of 3 cards (900 frames; Left/Right move, L confirms, auto-pick on timeout). Max 4 upgrades.
- Self-Destruct Protocol: explosion damage to the winner carries into their next round's starting health (rounds reset health otherwise).
- Overclock: the fighter's own action timeline gets a 5th tick every 4 frames (25% faster) while moving or attacking.
