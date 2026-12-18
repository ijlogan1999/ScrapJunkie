# SCRAP CIRCUIT: game spec (the owner's brief, kept for agents and future sessions)

A complete, polished 2.5D robot fighting game in Unity. Input reassignments made by the lead are in
docs/SIM_NOTES.md.

> **Changed by the owner on 2026-12-18:** there is now ONE robot that starts blank and grows into an
> archetype through its cards. The first card sets a path; after that one offered card is always from
> that path and the other two are random. Where this file describes six robots, read them as the six
> paths. Details: docs/SIM_NOTES.md, "One robot, six paths".
> **Also 2026-12-18:** every upgrade is a body part (head, arms, chest, legs) that brings its move or
> ability plus path stats, so mixed builds trade stats. Details: docs/SIM_NOTES.md, "Body parts and stats".

## Concept
A 1v1 2.5D fighting game (3D models, side-view 2D gameplay) where robots fight first to
5 round wins. After each round, the LOSER picks 1 of 3 upgrades that permanently change how
their robot plays for the rest of the match. Upgrades change moves and combos; there are no
plain stat boosts. Every match builds a different robot.

## Art direction
Take inspiration from the art direction of Hi-Fi Rush and Roboquest (style only: do not copy
their characters, designs, logos or assets):
- Bold cel shading with thick ink outlines, highly saturated colors, comic-book flourishes:
  halftone shading, speed lines, comic onomatopoeia hit text ("CLANK!", "BZZT!", "KRAK!").
- Chunky, colorful, readable robots with huge personality, bright emissive eyes and lights.
- Snappy, exaggerated animation: strong anticipation, smear frames, squash and stretch,
  overshoot, hold on impact poses.
- Bright, sunlit, vibrant environments with strong color contrast, not gritty or gray.

## Tech requirements
- Unity (newest LTS), URP, C#, new Input System (keyboard + gamepad, 2 local players,
  full rebinding saved to disk).
- Gameplay simulation is PURE C#, with no UnityEngine references, in its own assembly
  (asmdef with noEngineReferences), so it is testable with dotnet test outside Unity
  and ready for rollback netcode later:
  - Fixed 60 Hz deterministic simulation; state driven only by per-frame player inputs.
  - Fixed-point math, custom hitbox/hurtbox collision, no Unity physics or deltaTime in logic.
  - Full game state can be snapshotted and restored.
  Unity is the presentation layer: it reads sim state and renders, animates, plays VFX/SFX.
- All frame data (startup, active, recovery, damage, hitstun, blockstun, pushback) in data
  assets (JSON or ScriptableObjects) so moves can be tuned without code changes.
- Fundamentals: ~5-frame input buffer, hit-stop, hitstun/blockstun, high/low/overhead
  blocking, throws + throw techs, pushback, corner behavior, juggle limits, combo damage
  scaling, super meter that fills from dealing/taking damage.
- Online play is NOT built now, but the architecture must make rollback netcode addable later.

## Controls
Directions for movement, separate from 4 attack buttons: Light (L), Medium (M), Heavy (H), Special (S).
Buttons pressed together (within a 3-frame window) do universal actions:
- L + M = Grab (throw); L + M during the opponent's throw startup = throw tech.
- M + H = Dash (held direction picks forward/back; neutral = forward). Double-tap also dashes.
- L + H = Parry: short window, big frame advantage on success; long punishable recovery on whiff.
- L + M + H = Super (costs a full meter bar).
- Hold back = block; down-back = low block; overheads must be blocked standing.
Specials: S = Special 1, L + S = Special 2, M + S = Special 3, H + S = Special 4.
Normals: standing, crouching and jumping versions of L, M, H; L > M > H chain combos;
specials cancel from normals on hit or block.
Input handling: 3-button presses take priority over 2-button pairs, pairs over single
buttons; never eat or misread inputs. Training mode shows an input display with pairs.

## Specials and unlocks
Each robot starts with ONLY Special 1 (S) and its Super. Specials 2–4 (L+S, M+S, H+S) are
unlocked by upgrade cards. Locked inputs do nothing; the HUD shows locked special slots greyed out.

## Roster (6 original robots)
Each robot has a unique, readable side-view silhouette and color scheme. Specials are listed
in order: S, L+S, M+S, H+S.
1. VOLT (all-rounder): fireball, rising anti-air uppercut, advancing dash strike, air spin kick.
2. CRUSHER (grappler): command grab, running grab, armored charge, ground slam. Huge throw damage, slow.
3. SIGNAL (zoner): straight laser, angled arc shot, proximity mine, teleport backward. Weak up close.
4. HIVE (puppet master): deploy drone minion, drone attack command, recall drone, swap places
   with drone. Drone can be destroyed and rebuilds over time.
5. BULWARK (tank): shield bash, armored heavy charge, counter stance, steam vent push. Highest
   health, slowest; heavy normals have super armor.
6. GLITCH (mix-up): short teleport, fast overhead, sliding low, fake-out cancel. Lowest health.
Each robot has 1 super with a short cinematic camera moment and comic-panel flourish.

## Upgrade system
After each round, the LOSER picks 1 of 3 cards (15-second timer, controller navigable).
Upgrades last the whole match and stack.
- Card pool: 15 universal upgrades + 3 special-unlock cards per robot (a robot only sees its own).
- Every offer includes exactly 1 special-unlock card while the robot has locked specials,
  plus 2 random universal upgrades the player doesn't have yet.
- A player gets at most 4 upgrades per match, so unlocking all specials costs universal
  upgrades. This trade-off is intended.
- Cards show name, icon, 1-line description, downside in red, and button pair for unlocks.
- Upgrades visibly change the robot (attached parts on sockets, glow, color accents).
Universal upgrades:
New moves
1. Rocket Boosters: gain an air dash (M + H in the air).
2. Grapple Claw: new move that pulls the opponent toward you.
3. EMP Burst: L + M + S; short-range blast that pushes the opponent away; costs half meter.
4. Shockwave Stomp: down + M + H; ground wave that hits low.
5. Deployable Turret: down + L + H; place a turret that fires slowly; one at a time.
Combo extensions
6. Chain Link: extend L > M > H with a 4th finishing hit.
7. Launcher Mod: crouching H launches, enabling juggles.
8. Wall Splat: heavy hits near the wall bounce the opponent back for a follow-up.
9. Cancel Circuit: specials can cancel into other specials once per combo.
10. Echo Strike: every 3rd hit in a combo repeats as a delayed afterimage hit.
Wild modifiers (with downsides)
11. Overclock: robot runs 25% faster; you take 20% more damage.
12. Ricochet Core: projectiles bounce off walls once; they can hit you too.
13. Magnet Arms: your hits pull the opponent toward you; their hits pull you too.
14. Berserker Plating: all your attacks have armor; you can't block.
15. Self-Destruct Protocol: when KO'd, explode for heavy damage (the KO still counts).
Every upgrade move has a unique, documented input.

## Modes
- Versus CPU: 3 difficulties; AI blocks, anti-airs, punishes, uses specials, picks upgrades
  sensibly, and never reads inputs.
- Local Versus: 2 players on any mix of keyboard/gamepad.
- Arcade: fight all 6 robots in a row with intro cards and an ending screen.
- Training: dummy settings (stand, crouch, jump, block all, block after first hit, CPU),
  hitbox/hurtbox display, frame data, input display, combo damage counter, infinite
  health/meter toggles, position reset, and toggles for any upgrade or special unlock.

## Menus and UI
Main menu, mode select, character select (animated 3D previews, P1/P2 cursors), stage select,
pause, settings (audio volumes, resolution/fullscreen, rebindable controls per player,
input display toggle), results screen, upgrade card picker. HUD: health bars with delayed
damage drain, meter, 5 round-win pips, timer, combo counter, upgrade icons, locked/unlocked
special slots. Comic-book UI style matching the art direction; smooth transitions;
everything controller-navigable.

## Stages and visuals
- 2 stages: a sun-baked scrapyard with giant junk robots in the background, and a colorful
  neon robot arena with a cheering robot crowd. Layered backgrounds, moving elements.
- URP: custom toon shader with outlines, bloom on emissives, color grading, subtle vignette.
- VFX: hit sparks sized by strength, block sparks, debris, dust, projectile trails, super
  flash, comic onomatopoeia popups, speed lines. Hit-stop and screen shake scaled to hit
  strength. Slow-motion final KO.

## Audio
Sound effects only, NO music: hits by strength, blocks, whiffs, jumps/landings, dashes,
projectiles, grabs, parries, upgrade picks, UI navigate/select/back, round stingers
(as SFX + on-screen text, no synthesized voice). Include an empty, wired-up Music mixer
channel for music added later by the human.

## Testing
- dotnet test on the pure-C# sim: frame data, hit detection, input priority, determinism
  (same inputs = identical state after 3,600 frames), snapshot/restore, every upgrade.
- Headless simulated matches between CPU AIs to catch crashes, infinite combos and soft-locks.

## Definition of done
All milestones complete, every mode playable start to finish, all tests passing, the project
opens in Unity with no errors, "Scrap Circuit > Build All" produces a Windows build, and a
README covers controls, building, and how to add robots and upgrades.
