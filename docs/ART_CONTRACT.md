# Art Contract (blender-artist and lead both follow this)

## Units and orientation
- 1 unit = 1 m. In Unity: Y up, robots face **+Z**, pivot at the feet, centered on X.
- In Blender: Z up, model the robot facing **-Y** (so Front view shows its face). Export FBX with
  `axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=True,
  object_types={'EMPTY','MESH'}, bake_anim=False, mesh_smooth_type='FACE', use_mesh_modifiers=True`.
- Heights: Volt 2.0 m, Crusher 2.4 m, Signal 2.1 m, Hive 1.9 m, Bulwark 2.4 m, Glitch 1.8 m.
- Under 15k triangles per robot. Chunky shapes with bevels; silhouettes must read from the SIDE
  (the game camera sees robots from the side; in Blender that is the view along X).

## Rig: rigid parts, no skinning, no armature
Every part is a separate mesh object parented in this exact hierarchy, exact names:

```
Root (empty, at origin = feet, centered)
└ Hips
  ├ Torso
  │ ├ Head            └ Socket_Head (empty)
  │ ├ Shoulder_L > UpperArm_L > Forearm_L > Hand_L
  │ ├ Shoulder_R > UpperArm_R > Forearm_R > Hand_R
  │ ├ Socket_Back (empty)
  │ └ Extra_* (optional; antennas, tanks, shields...)
  ├ Thigh_L > Shin_L > Foot_L
  └ Thigh_R > Shin_R > Foot_R
Socket_Shoulder_L/R are empties parented to Shoulder_L/R.
Socket_Arm_L/R are empties parented to Forearm_L/R.
```
- _L is the robot's left (+X in Blender when facing -Y... check: robot's left hand is at Blender +X).
- **Each part's origin is at its joint pivot** (shoulder ball, elbow, hip, knee, ankle, neck, waist).
- **Rest pose: all parts have rotation (0,0,0) and scale (1,1,1)**; arms hang straight down at the
  sides, legs straight, standing upright. The lead animates parts by setting local rotations, so
  identity rest rotations are essential. Apply all transforms (rotation+scale) before parenting.
- Extra_* parts may be parented under any part.
- Sockets are empties with identity rotation: Socket_Back on the upper back surface, Socket_Head on
  top of the head, Socket_Shoulder_* on top of each shoulder, Socket_Arm_* on the outside of each forearm.

## Materials
- Max 3 slots per model, named exactly `Body`, `Accent`, `Emissive`. Flat base colors only (no
  textures, no nodes beyond Principled base color). Unity applies the toon shader and reads the base color.
- Stage props may use the same three names with their own colors per file.

## Deliverables (FBX in `Assets/Art/Resources/Models/`, sources in `/ArtSource`)
Robots: `Volt.fbx Crusher.fbx Signal.fbx Hive.fbx Bulwark.fbx Glitch.fbx`
Minion: `HiveDrone.fbx` (about 0.5 m, pivot at center, faces +Z in Unity)
Upgrade attachments (pivot at the mount point, sized to fit a 2 m robot, Y up when mounted):
`Att_Boosters.fbx` (Socket_Back), `Att_GrappleClaw.fbx` (Socket_Arm), `Att_Turret.fbx` (deployable,
pivot at ground; also used as a ground object), `Att_MagnetArms.fbx` (Socket_Arm),
`Att_ArmorPlating.fbx` (Socket_Shoulder), `Att_EmpEmitter.fbx` (Socket_Head)
Stage props (pivot at ground center):
Scrapyard: `Prop_JunkRobotA.fbx` and `Prop_JunkRobotB.fbx` (giant 12–18 m background robots, rusty
but colorful), `Prop_ScrapPile.fbx`, `Prop_Crane.fbx` (with separate child `Crane_Arm` so it can swing),
`Prop_CarStack.fbx`, `Prop_Fence.fbx`
Arena: `Prop_CrowdBot.fbx` (1.5 m simple cheering spectator robot with child `Arm_L`, `Arm_R`),
`Prop_ArenaPylon.fbx` (neon light tower), `Prop_Jumbotron.fbx`, `Prop_ArenaStand.fbx` (a 10 m wide
tiered bleacher segment)
Projectiles/extras: `Fx_Mine.fbx` (Signal's proximity mine, 0.4 m)

## Robot design briefs (original designs; style inspiration only)
- VOLT (all-rounder, 2.0 m): athletic hero bot. Yellow body, electric-blue accent, cyan emissive.
  Lightning-bolt antenna, big gauntlet forearms, visor eye.
- CRUSHER (grappler, 2.4 m): huge top-heavy wrestler. Red body, dark steel accent, orange emissive.
  Enormous hydraulic claw hands, tiny head sunk into shoulders, piston elbows.
- SIGNAL (zoner, 2.1 m): tall thin radio-tower bot. White body, magenta accent, hot-pink emissive.
  Satellite-dish head, long cannon right forearm, antenna spine.
- HIVE (puppet master, 1.9 m): rounded beekeeper bot. Orange body, black accent, amber emissive.
  Hexagon-cell backpack hive (Extra_Hive), dome head with single lens, slim limbs.
- BULWARK (tank, 2.4 m): walking fortress. Teal body, cream accent, lime emissive. Massive tower
  shield on the left forearm (Extra_Shield), boiler chimney stacks on the back, wide feet.
- GLITCH (mix-up, 1.8 m): lean hooded trickster. Purple body, black accent, acid-green emissive.
  Asymmetric: one long blade forearm, floating jagged head fins, digitigrade-looking shins.
