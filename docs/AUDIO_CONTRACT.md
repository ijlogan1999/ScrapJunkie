# Audio Contract
- Sound effects ONLY. No music of any kind, no synthesized or recorded voices.
- WAV, 44.1 kHz, 16-bit, mono (ambience loops may be stereo). Trim silence (<5 ms lead-in),
  short fade-out, peak-normalize to -1 dBFS for impacts, -6 dBFS for UI, -12 dBFS for ambience.
- Files go in `Assets/Audio/Resources/SFX/<name>.wav` with exactly these names. Where a name ends
  in `_1`, also provide `_2` and `_3` variations.
- Punchy, bright, comic-book/arcade robot feel: metallic clanks, servo whirs, electric zaps.
- Document each file's source and license in `Assets/Audio/SOUND_CREDITS.md` (CC0 or original synthesis only).

Hits: hit_light_1 hit_medium_1 hit_heavy_1 hit_special hit_super
Blocks: block_light block_heavy armor_absorb
Whiffs: whiff_light whiff_medium whiff_heavy
Movement: jump land dash airdash footstep_1 knockdown teleport
Projectiles: projectile_fire laser_fire arc_fire projectile_hit shockwave turret_place turret_fire
 mine_arm mine_explode drone_deploy drone_shot drone_destroy grapple_fire emp_burst steam_vent
System: grab throw_slam throw_tech parry parry_whiff super_flash ko explosion wall_splat echo_hit
 meter_full
UI: ui_navigate ui_select ui_back ui_error card_hover card_reveal upgrade_pick timer_tick
Stingers (non-musical SFX, e.g. metallic slam + riser, max 1.5 s): round_start fight round_win
 match_win match_lose perfect
Ambience loops (seamless, 8–12 s): amb_scrapyard (wind, distant clanks) amb_arena (crowd murmur
 made from synthesized noise/robot beeps, not voices) crowd_cheer (2 s one-shot, robot beeps/claps)
