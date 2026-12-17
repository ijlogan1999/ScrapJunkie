# Animation, actor visual and event list (for the Unity layer)

Clip names come from `MoveDef.Anim`. Frame numbers are move frames (1 = first frame); "hit" is the first
active frame (startup + 1). Animate anticipation before the hit frame, a held impact pose on it, then recovery.
Unknown names must fall back by move kind/level. Robots face +X in these notes.

## Shared by every robot
State poses: idle, walk forward/back, crouch, pre-jump (4f squat), air (rise/fall), land, dash, back dash, air dash,
hitstun (stand/crouch), air hit (tumbling), blockstun (stand/crouch), knockdown (lying), getup, thrown (held), stunned
(parried: reeling), KO.

| Clip | Used by | Look |
|---|---|---|
| `throw` | every robot's L+M | 5f reach with both hands; on grab hold the victim, wind up, hurl forward at the throw's `hitFrame` (18–24) |
| `parry` | L+H | snap forearms up into a cross guard with a flash on frames 2–9, then a long exposed recovery (38f total) |
| `emp` | EMP Burst | crouch and hug in (6f), burst arms and chest outward for 4f with a ring, slump back |
| `grapple` | Grapple Claw | right arm draws back (14f), fires the claw straight ahead (event `grapple_fire` on 15), reels in |
| `stomp` | Shockwave Stomp | raise the lead leg high (14f), slam it down on 15 (spawns `shockwave`) |
| `deploy` | Turret | kneel and place an object ahead on frame 21 (spawns `turret`) |
| `chain_finisher` | Chain Link 4th hit | lunging two-handed upward smash, hit on 10, launches |

## VOLT (all-rounder)
| Clip | Slot | Look |
|---|---|---|
| `jab` | 5L | quick straight left jab, hit 5 |
| `straight` | 5M | stepping right straight, hit 7 |
| `heavy_punch` | 5H | wound-up haymaker with the big gauntlet, hit 11 |
| `crouch_jab` | 2L | low jab from a crouch, hit 5 |
| `crouch_kick` | 2M | crouching shin kick, hit 8 |
| `crouch_upper` | 2H | rising hook from a crouch, reaches overhead, hit 10 |
| `air_jab` `air_kick` `air_heavy` | jL jM jH | downward jab / angled kick / two-fisted hammer drop |
| `fireball` | sp1 | both gauntlets pulled to the hip, thrust forward on 14 (spawns `fireball`) |
| `uppercut` | sp2 | deep crouch 4f, leaping spinning uppercut with the right fist, airborne from 5, long fall |
| `dash_strike` | sp3 | low lunge forward for 12f with a trailing arm, shoulder/elbow strike on 13 |
| `spin_kick` | sp4 (ground and air) | small hop, three horizontal spins with a leg out (hits around 8, 12, 16) |
| `super` | super | brace wide, chest core flares, both arms forward firing the `megabeam` from 9 for 30f, recoil |

## CRUSHER (grappler)
| Clip | Slot | Look |
|---|---|---|
| `claw_jab` | 5L | short claw poke, hit 6 |
| `claw_hook` | 5M | wide horizontal claw hook, hit 10 |
| `piston_smash` | 5H | both claws raised then pistoned straight down/forward, hit 15 |
| `crouch_claw` | 2L | low pinch at the ankles, hit 7 |
| `crouch_sweep` | 2M | sweeping claw along the floor, hit 10 |
| `crane_lift` | 2H | scooping upward lift with one claw (anti-air), hit 13 |
| `air_claw` `air_knee` `body_splash` | jL jM jH | pinch down / knee drop / spread-eagle belly flop (hits both sides) |
| `compactor` | sp1 | claws snap shut in front on 7–9; on grab lift overhead, squeeze, slam at 36 |
| `running_grab` | sp2 | charges forward arms wide from frame 8, grabs on contact (15–36), spinning toss at 30 |
| `bulldozer` | sp3 | drops a shoulder and charges (armor glow frames 3–24), impact from 17 |
| `quake_slam` | sp4 | leaps both claws overhead, slams the floor on 19 (event `quake`), shock ring on both sides |
| `super` | super | instant grab; hoist, jump off screen, piledrive down at frame 54 |

## SIGNAL (zoner)
| Clip | Slot | Look |
|---|---|---|
| `flick` | 5L | antenna/hand flick, hit 7 |
| `barrel_poke` | 5M | long straight poke with the cannon forearm, hit 9 |
| `dish_swing` | 5H | head-dish swung forward in a big arc, hit 14, shoves far |
| `crouch_flick` `crouch_poke` | 2L 2M | low flick / low cannon poke along the floor |
| `uplink` | 2H | cannon pointed straight up with a burst (anti-air), hit 12 |
| `air_flick` `air_poke` `air_dish` | jL jM jH | downward flick / diagonal cannon poke / dish dive |
| `laser_shot` | sp1 | levels the cannon arm, recoil kick on 12 (spawns `laser`) |
| `arc_shot` | sp2 | cannon angled 60° up, thump on 15 (spawns `arc_shot`) |
| `plant_mine` | sp3 | underhand toss forward on 17 (spawns `mine` 1.3 m ahead) |
| `teleport` | sp4 | folds into a vertical line and vanishes on 9, reappears 3.2 m behind |
| `super` | super | plants feet, dish glows, sweeps a full-screen beam: low on 9 (`sweep_beam`), raised on 26 |

## HIVE (puppet master)
| Clip | Slot | Look |
|---|---|---|
| `sting_jab` | 5L | quick stinger-hand jab, hit 6 |
| `swipe` | 5M | horizontal smoker swipe, hit 7 |
| `hammer` | 5H | overhead two-hand hammer with the honey tank, hit 12 |
| `crouch_sting` `crouch_swipe` | 2L 2M | low sting / low sweep |
| `plume` | 2H | upward puff from the backpack hive (anti-air), hit 11 |
| `air_sting` `air_swipe` `air_hammer` | jL jM jH | downward variants |
| `deploy_drone` | sp1 | backpack opens, arm points forward on 9 (drone appears or moves 1.3 m ahead) |
| `drone_command` | sp2 | sharp forward point/whistle on 7 (drone dives) |
| `drone_recall` | sp3 | beckoning pull-back gesture on 7 (drone flies home) |
| `drone_swap` | sp4 | finger snap, flash on 9 (Hive and drone trade places) |
| `super` | super | arms raised, hive backpack erupts; drones rain from above frames 9–39 |

## BULWARK (tank)
| Clip | Slot | Look |
|---|---|---|
| `rivet_punch` | 5L | stubby right jab, hit 7 |
| `shield_shove` | 5M | shield pushed straight forward, hit 10 |
| `boiler_hammer` | 5H | huge overhead right-arm hammer blow (armor glow 4–21), hit 17 |
| `crouch_punch` `crouch_kick` | 2L 2M | low jab / heavy boot along the floor |
| `chimney_blast` | 2H | bends forward, chimney stacks fire upward (armor 4–20), hit 15 |
| `air_punch` `air_shield` `anvil_drop` | jL jM jH | jab / shield edge drop / full-body drop (armored) |
| `shield_bash` | sp1 | steps in behind the tower shield for 11f and rams it forward, hit 12 |
| `iron_charge` | sp2 | long wind-up, head-down steam charge (armor glow 1–28), hit from 19 |
| `counter_stance` | sp3 | braces behind the shield, glowing, frames 4–27 |
| `counter_hit` | (auto) | shield swats aside and a massive right hook launches, hit 6 |
| `steam_vent` | sp4 | arms out, vents blast steam all around on 9 (event `steam`) |
| `super` | super | draws the right fist far back, rockets forward and delivers a mega punch on 13 (armored) |

## GLITCH (mix-up)
| Clip | Slot | Look |
|---|---|---|
| `bit_flip` | 5L | flickering finger jab, hit 5 |
| `blade_slash` | 5M | horizontal blade-arm slash, hit 7 |
| `overflow` | 5H | spinning double slash, hit 10 |
| `crouch_poke` `crouch_slash` | 2L 2M | low poke / low blade sweep |
| `rising_blade` | 2H | upward blade flick (anti-air), hit 9 |
| `air_poke` `air_slash` `crash_dive` | jL jM jH | downward variants; crash dive is blade-first |
| `blink` | sp1 | body shears into scanlines and vanishes on 8, reappears 2.1 m away (through the opponent) |
| `overhead` | sp2 | small hop with the blade raised high, chops down on 18 |
| `slide` | sp3 | drops low and slides feet-first from frame 4, hits 8–19 |
| `feint` | sp4 | freeze-frame stutter and snap back to neutral (event `feint`), 9f total |
| `super` | super | vanish on 7 behind the opponent, slashes at 8 and 13, vanish 18, slashes 20 and 25, vanish 29, big launcher on 31 |

## Actor visuals (`ActorDef.Visual`)
| Visual | What |
|---|---|
| `fireball` | Volt's crackling electric ball, 0.4 m |
| `megabeam` | Volt's super beam, 6.5 m long, 0.7 m thick, starts at the hands |
| `laser` | Signal's thin fast pink bolt, 0.7 m long |
| `arc_shot` | Signal's lobbed glowing shell |
| `small_explosion` / `mine_explosion` | burst 0.9 m / 1.5 m wide |
| `mine` | Signal's mine (`Fx_Mine` model); Mode 0 arming (dim), 1 armed (blinking), 2 fuse (fast blink) |
| `sweep_beam` | Signal's full-screen super beam, horizontal, thick |
| `drone` | Hive's drone (`HiveDrone` model); Mode 0 hover, 1 dive attack, 2 recall, 3 rising, 4 repositioning |
| `sting` | small amber dart fired by the drone |
| `swarm_bee` | mini drones diving from above during Hive's super |
| `echo` | afterimage silhouette strike (Echo Strike upgrade) |
| `big_explosion` | Self-Destruct blast, 3.6 m wide |
| `shockwave` | ground wave from Shockwave Stomp |
| `turret` | deployable turret (`Att_Turret` model), faces the opponent |
| `turret_shot` | small turret bullet |

## Custom events (`EventType.Custom`, `GameData.EventNames[e.A]`)
`grapple_fire` (claw launches), `quake` (Crusher's slam lands: big dust ring + shake), `steam` (Bulwark's vent: steam
burst all around), `feint` (Glitch's fake-out: glitch flicker).
