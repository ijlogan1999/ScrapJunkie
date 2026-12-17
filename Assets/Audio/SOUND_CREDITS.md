# Sound credits

Every file in `Assets/Audio/Resources/SFX/` is **original procedural synthesis** made for
SCRAP CIRCUIT by `Tools/audio/generate_sfx.py` (using `Tools/audio/synth.py`, Python + numpy/scipy).

- No third-party recordings, samples, sound libraries or impulse responses are used.
- No music and no voices: no speech synthesis, no recorded or formant-modelled voices. The crowd
  in `amb_arena` and `crowd_cheer` is band-limited noise, synthetic claps (noise bursts) and
  robot beeps at random, non-scale pitches.
- Licence: original work, released under **CC0 1.0** (public domain dedication), same for the
  generator scripts' audio output. No attribution required.

| File(s) | Source | Method | Licence |
|---|---|---|---|
| `hit_light_1..3`, `hit_medium_1..3`, `hit_heavy_1..3` | Original synthesis | Click transient + distorted noise crunch + inharmonic modal ring + pitch-drop thump; heavier = lower, longer, more low end and room | CC0 |
| `hit_special`, `hit_super` | Original synthesis | Metal hit + electric zap (jittered saw/FM, sparks) + ring; super adds blast and sub drop | CC0 |
| `block_light`, `block_heavy`, `armor_absorb` | Original synthesis | Damped bar/plate modal "ting"/"dong"; absorb = low-passed thud + falling tremolo buzz | CC0 |
| `whiff_light`, `whiff_medium`, `whiff_heavy` | Original synthesis | Resonant band-pass noise sweeps (two layers) with bell envelope | CC0 |
| `jump`, `land`, `dash`, `airdash`, `footstep_1..3`, `knockdown`, `teleport` | Original synthesis | Servo whir (saw/pulse/gear whine), steam puffs, thumps, metal ticks, noise whooshes, FM + granular shimmer | CC0 |
| `projectile_fire`, `laser_fire`, `arc_fire`, `projectile_hit`, `drone_shot`, `turret_fire` | Original synthesis | Pitch-swept pulse/FM, comb-filtered beam, arc zap, noise pops | CC0 |
| `shockwave`, `mine_explode`, `emp_burst`, `explosion`, `drone_destroy` | Original synthesis | Swept low-pass noise boom, sub sweep, debris crackle, bit-crushed FM, reverb | CC0 |
| `turret_place`, `mine_arm`, `drone_deploy`, `grapple_fire`, `steam_vent` | Original synthesis | Metal clunks, ratchet clicks, servo, rotor (AM saw + chopped noise), filtered-noise steam | CC0 |
| `grab`, `throw_slam`, `throw_tech`, `parry`, `parry_whiff`, `super_flash`, `ko`, `wall_splat`, `echo_hit`, `meter_full` | Original synthesis | Combinations of the layers above (clamps, slams, bright bar rings, risers, power-down sweeps, delayed repeats) | CC0 |
| `ui_navigate`, `ui_select`, `ui_back`, `ui_error`, `card_hover`, `card_reveal`, `upgrade_pick`, `timer_tick` | Original synthesis | Short filtered pulse chirps, clicks, small modal pings, buzz, whoosh + grain shimmer | CC0 |
| `round_start`, `fight`, `round_win`, `match_win`, `match_lose`, `perfect` | Original synthesis | Non-musical stingers: noise/servo risers, metal slams, steam, spark pops, power-down | CC0 |
| `amb_scrapyard` | Original synthesis | Modulated band-pass noise wind, rumble, distant reverberant clanks, groans, rattles; seamless 10 s loop | CC0 |
| `amb_arena` | Original synthesis | Band-noise crowd bed, scattered synthetic claps, sparse robot beeps, hall hum; seamless 10 s loop | CC0 |
| `crowd_cheer` | Original synthesis | Noise roar swell + dense synthetic claps + robot beeps/chirps | CC0 |
