# SCRAP CIRCUIT - Audio

69 sound effects, all original procedural synthesis (no samples, no music, no voices).
Contract: `docs/AUDIO_CONTRACT.md`. Licence and sources: `SOUND_CREDITS.md`.

## Layout

- `Assets/Audio/Resources/SFX/<name>.wav` - the clips (WAV, 44.1 kHz, 16-bit PCM)
- `Tools/audio/synth.py` - synthesis toolkit (oscillators, FM, filtered noise, modal metal,
  envelopes, sweeps, waveshaping, Schroeder reverb, loop helpers)
- `Tools/audio/generate_sfx.py` - one recipe per sound + mastering
- `Tools/audio/analyze_sfx.py` - contract verification and the table below

## Regenerate / verify

    python3 Tools/audio/generate_sfx.py            # all 69 files, about 20 s
    python3 Tools/audio/generate_sfx.py hit parry  # only names containing these substrings
    python3 Tools/audio/analyze_sfx.py             # contract checks, exit code 1 on failure
    python3 Tools/audio/analyze_sfx.py --md        # the table below

Needs Python 3 with numpy and scipy. Output is deterministic: every random stream is seeded from
the sound's name, so regenerating gives bit-identical files (with the same numpy/scipy versions).

## Loading in Unity

    var clip = Resources.Load<AudioClip>("SFX/hit_light_1");   // no extension

- Variations: `hit_light`, `hit_medium`, `hit_heavy` and `footstep` come as `_1` `_2` `_3`.
  Pick one at random (avoid repeating the last one) and add about +/-4 % random pitch.
- Levels follow the contract, they are not a mix: every gameplay clip and stinger peaks at
  -1 dBFS, UI at -6 dBFS, ambience (and `crowd_cheer`) at -12 dBFS. Set relative loudness with
  `AudioSource.volume`. Suggested starting volumes:

  | Clips | Volume |
  |---|---|
  | hit_heavy, hit_special, hit_super, ko, explosion, mine_explode, throw_slam, wall_splat, stingers | 1.0 |
  | hit_medium, block_heavy, parry, knockdown, shockwave, emp_burst, super_flash | 0.85 |
  | hit_light, block_light, armor_absorb, projectile_hit, turret_fire, laser_fire, arc_fire, grab, throw_tech, echo_hit, meter_full | 0.7 |
  | whiffs, jump, land, dash, airdash, teleport, projectile_fire, grapple_fire, steam_vent, turret_place, mine_arm, drone_*, parry_whiff | 0.5 |
  | footstep | 0.3 |
  | UI clips | 1.0 (already -6 dBFS) |
  | amb_scrapyard, amb_arena, crowd_cheer | 1.0 (already -12 dBFS) |

- Loops: `amb_scrapyard` and `amb_arena` are stereo, exactly 10.000 s, and loop sample-accurately
  (`AudioSource.loop = true`). Keep them 2D (`spatialBlend = 0`). Import as PCM, ADPCM or Vorbis;
  do not use MP3 (encoder padding breaks the seam).
- Import settings: short one-shots -> Load Type "Decompress On Load", ADPCM or PCM. Loops ->
  "Compressed In Memory" or "Streaming", Vorbis. "Force To Mono" can stay off (one-shots are
  already mono). Do not enable "Normalize" on import: it would undo the contract levels.
- Lead-in is under 1.3 ms on every one-shot, so clips can be triggered on the hit frame. Sounds
  with a deliberate wind-up before their accent: `super_flash` (0.50 s riser, then flash),
  `round_start` (0.62 s), `match_win` (0.42 s), `perfect` (0.62 s), `meter_full` (0.30 s),
  `teleport` (0.20 s), `grab` (clamp at 0.07 s), `fight` (second slam at 0.085 s).
- `timer_tick` is a single tick; trigger it once per second from code.
- No `.meta` files are committed here; Unity creates them on first import.

## Files

| File | Group | Dur (s) | Ch | Peak dBFS | RMS dBFS | Centroid Hz |
|---|---|---:|---:|---:|---:|---:|
| `hit_light_1.wav` | Hits | 0.172 | 1 | -1.0 | -17.5 | 1061 |
| `hit_light_2.wav` | Hits | 0.171 | 1 | -1.0 | -18.6 | 1258 |
| `hit_light_3.wav` | Hits | 0.172 | 1 | -1.0 | -18.2 | 726 |
| `hit_medium_1.wav` | Hits | 0.312 | 1 | -1.0 | -15.9 | 598 |
| `hit_medium_2.wav` | Hits | 0.344 | 1 | -1.0 | -15.6 | 459 |
| `hit_medium_3.wav` | Hits | 0.312 | 1 | -1.0 | -16.7 | 570 |
| `hit_heavy_1.wav` | Hits | 0.559 | 1 | -1.0 | -15.1 | 255 |
| `hit_heavy_2.wav` | Hits | 0.532 | 1 | -1.0 | -14.5 | 311 |
| `hit_heavy_3.wav` | Hits | 0.586 | 1 | -1.0 | -12.4 | 246 |
| `hit_special.wav` | Hits | 0.582 | 1 | -1.0 | -15.5 | 1139 |
| `hit_super.wav` | Hits | 1.065 | 1 | -1.0 | -15.7 | 290 |
| `block_light.wav` | Blocks | 0.172 | 1 | -1.0 | -19.4 | 1215 |
| `block_heavy.wav` | Blocks | 0.357 | 1 | -1.0 | -17.3 | 656 |
| `armor_absorb.wav` | Blocks | 0.404 | 1 | -1.0 | -14.7 | 204 |
| `whiff_light.wav` | Whiffs | 0.143 | 1 | -1.0 | -18.8 | 6303 |
| `whiff_medium.wav` | Whiffs | 0.205 | 1 | -1.0 | -19.5 | 4126 |
| `whiff_heavy.wav` | Whiffs | 0.310 | 1 | -1.0 | -17.3 | 2096 |
| `jump.wav` | Movement | 0.229 | 1 | -1.0 | -17.3 | 1471 |
| `land.wav` | Movement | 0.276 | 1 | -1.0 | -16.6 | 357 |
| `dash.wav` | Movement | 0.312 | 1 | -1.0 | -14.9 | 1382 |
| `airdash.wav` | Movement | 0.292 | 1 | -1.0 | -16.0 | 3699 |
| `footstep_1.wav` | Movement | 0.122 | 1 | -1.0 | -17.0 | 348 |
| `footstep_2.wav` | Movement | 0.122 | 1 | -1.0 | -18.6 | 474 |
| `footstep_3.wav` | Movement | 0.122 | 1 | -1.0 | -19.3 | 429 |
| `knockdown.wav` | Movement | 0.644 | 1 | -1.0 | -13.4 | 680 |
| `teleport.wav` | Movement | 0.604 | 1 | -1.0 | -20.5 | 5795 |
| `projectile_fire.wav` | Projectiles | 0.306 | 1 | -1.0 | -16.3 | 797 |
| `laser_fire.wav` | Projectiles | 0.461 | 1 | -1.0 | -15.5 | 3571 |
| `arc_fire.wav` | Projectiles | 0.597 | 1 | -1.0 | -15.1 | 3462 |
| `projectile_hit.wav` | Projectiles | 0.211 | 1 | -1.0 | -16.8 | 2121 |
| `shockwave.wav` | Projectiles | 0.936 | 1 | -1.0 | -16.3 | 193 |
| `turret_place.wav` | Projectiles | 0.491 | 1 | -1.0 | -15.8 | 2109 |
| `turret_fire.wav` | Projectiles | 0.174 | 1 | -1.0 | -14.9 | 749 |
| `mine_arm.wav` | Projectiles | 0.366 | 1 | -1.0 | -16.0 | 2269 |
| `mine_explode.wav` | Projectiles | 0.976 | 1 | -1.0 | -15.5 | 635 |
| `drone_deploy.wav` | Projectiles | 0.623 | 1 | -1.0 | -20.1 | 634 |
| `drone_shot.wav` | Projectiles | 0.102 | 1 | -1.0 | -16.3 | 2357 |
| `drone_destroy.wav` | Projectiles | 0.674 | 1 | -1.0 | -17.2 | 876 |
| `grapple_fire.wav` | Projectiles | 0.427 | 1 | -1.0 | -17.8 | 3939 |
| `emp_burst.wav` | Projectiles | 1.004 | 1 | -1.0 | -15.8 | 261 |
| `steam_vent.wav` | Projectiles | 0.770 | 1 | -1.0 | -20.9 | 8357 |
| `grab.wav` | System | 0.262 | 1 | -1.0 | -18.6 | 1979 |
| `throw_slam.wav` | System | 0.904 | 1 | -1.0 | -12.9 | 85 |
| `throw_tech.wav` | System | 0.262 | 1 | -1.0 | -16.5 | 3867 |
| `parry.wav` | System | 0.702 | 1 | -1.0 | -17.1 | 3515 |
| `parry_whiff.wav` | System | 0.267 | 1 | -1.0 | -13.6 | 344 |
| `super_flash.wav` | System | 1.148 | 1 | -1.0 | -17.0 | 3037 |
| `ko.wav` | System | 1.553 | 1 | -1.0 | -15.1 | 163 |
| `explosion.wav` | System | 1.129 | 1 | -1.0 | -15.6 | 427 |
| `wall_splat.wav` | System | 0.533 | 1 | -1.0 | -15.2 | 249 |
| `echo_hit.wav` | System | 0.554 | 1 | -1.0 | -19.1 | 843 |
| `meter_full.wav` | System | 0.790 | 1 | -1.0 | -18.7 | 4010 |
| `ui_navigate.wav` | UI | 0.056 | 1 | -6.0 | -12.9 | 1517 |
| `ui_select.wav` | UI | 0.192 | 1 | -6.0 | -21.7 | 3360 |
| `ui_back.wav` | UI | 0.130 | 1 | -6.0 | -19.1 | 1041 |
| `ui_error.wav` | UI | 0.231 | 1 | -6.0 | -12.5 | 261 |
| `card_hover.wav` | UI | 0.064 | 1 | -6.0 | -19.0 | 2431 |
| `card_reveal.wav` | UI | 0.565 | 1 | -6.0 | -25.6 | 3600 |
| `upgrade_pick.wav` | UI | 0.602 | 1 | -6.0 | -22.9 | 2840 |
| `timer_tick.wav` | UI | 0.071 | 1 | -6.0 | -25.9 | 1764 |
| `round_start.wav` | Stingers | 1.219 | 1 | -1.0 | -18.4 | 3054 |
| `fight.wav` | Stingers | 0.905 | 1 | -1.0 | -14.0 | 383 |
| `round_win.wav` | Stingers | 1.238 | 1 | -1.0 | -15.9 | 3119 |
| `match_win.wav` | Stingers | 1.420 | 1 | -1.0 | -15.9 | 2131 |
| `match_lose.wav` | Stingers | 1.460 | 1 | -1.0 | -11.7 | 336 |
| `perfect.wav` | Stingers | 1.500 | 1 | -1.0 | -16.6 | 4050 |
| `amb_scrapyard.wav` | Ambience | 10.000 | 2 | -12.0 | -27.7 | 554 |
| `amb_arena.wav` | Ambience | 10.000 | 2 | -12.0 | -25.1 | 696 |
| `crowd_cheer.wav` | Ambience | 2.000 | 1 | -12.0 | -21.9 | 2056 |
