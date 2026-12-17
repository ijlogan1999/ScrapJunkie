# ArtSource - SCRAP CIRCUIT 3D models

Every model is built procedurally with headless Blender Python (the `bpy` module, Blender 5.3.1).
Nothing here is hand-edited: the `.blend` and `.fbx` files are build outputs.

## Rebuild everything

```
python3 ArtSource/scripts/build_all.py
```

This runs every build script, and for each model: builds the meshes, validates against
`docs/ART_CONTRACT.md`, saves `ArtSource/blend/<Name>.blend`, exports
`Assets/Art/Resources/Models/<Name>.fbx`, renders `ArtSource/previews/<Name>_{front,side,34}.png`
(robots also get `_pose.png`, a test pose that shows the joints bending at their pivots; combined
strips are in `previews/sheets/`), re-imports the FBX into an empty scene and writes
`ArtSource/reports/<Name>.json` (+ `reports/summary.json`). The command exits non-zero if any model fails.

Single models: `python3 ArtSource/scripts/build_volt.py`, `build_attachments.py turret`,
`build_scrapyard.py crane`, `build_arena.py crowdbot`, `build_minions.py mine` ...

| Script | Builds |
|---|---|
| `sc_common.py` | shared library: beveled primitives, parts with joint pivots, mirroring, materials, FBX export, previews, validator, FBX re-import check |
| `build_volt.py` `build_crusher.py` `build_signal.py` `build_hive.py` `build_bulwark.py` `build_glitch.py` | the six robots |
| `build_minions.py` | HiveDrone, Fx_Mine |
| `build_attachments.py` | the six Att_* upgrades |
| `build_scrapyard.py` | Prop_JunkRobotA/B, Prop_ScrapPile, Prop_Crane, Prop_CarStack, Prop_Fence |
| `build_arena.py` | Prop_CrowdBot, Prop_ArenaPylon, Prop_Jumbotron, Prop_ArenaStand |

## Models

| Model | Tris | Size W x D x H (m) | Notes |
|---|---|---|---|
| `Volt.fbx` | 5664 | 1.12 x 0.61 x 2.00 | Root/Hips/... contract rig |
| `Crusher.fbx` | 7268 | 2.59 x 1.20 x 2.40 | contract rig |
| `Signal.fbx` | 7332 | 0.85 x 0.65 x 2.10 | contract rig + `Extra_Antenna` (child of Torso). Cannon arm: `Hand_R` is the muzzle, its pivot is lower than `Hand_L` |
| `Hive.fbx` | 6886 | 1.09 x 1.10 x 1.90 | contract rig + `Extra_Hive` (child of Torso) |
| `Bulwark.fbx` | 7018 | 2.32 x 1.23 x 2.40 | contract rig + `Extra_Shield` (child of Forearm_L) |
| `Glitch.fbx` | 4172 | 0.77 x 0.86 x 1.80 | contract rig + `Extra_Cape` (Torso), `Extra_Fin_L`, `Extra_Fin_R` (Head, floating) |
| `HiveDrone.fbx` | 1286 | 0.50 x 0.54 x 0.37 | pivot at body centre; children `Wing_L`, `Wing_R` (rotor discs, spin around up axis) |
| `Att_Boosters.fbx` | 1112 | 0.73 x 0.38 x 0.70 | pivot = mount plate centre, extends toward robot back |
| `Att_GrappleClaw.fbx` | 1108 | 0.27 x 0.28 x 0.83 | child `Claw` (the part that fires); symmetric, fits either arm |
| `Att_Turret.fbx` | 1116 | 0.68 x 0.80 x 0.84 | pivot at ground; child `Turret_Head` swivels around up axis |
| `Att_MagnetArms.fbx` | 556 | 0.14 x 0.35 x 0.52 | symmetric, fits either arm |
| `Att_ArmorPlating.fbx` | 696 | 0.59 x 0.66 x 0.48 | sits over the shoulder, symmetric |
| `Att_EmpEmitter.fbx` | 1268 | 0.31 x 0.30 x 0.41 | stands on top of the head |
| `Fx_Mine.fbx` | 928 | 0.43 x 0.38 x 0.28 | pivot at ground centre (bottom) |
| `Prop_JunkRobotA.fbx` | 1964 | 15.44 x 13.80 x 14.74 | sitting wreck |
| `Prop_JunkRobotB.fbx` | 2494 | 14.87 x 10.88 x 17.85 | buried to the waist, arm raised |
| `Prop_ScrapPile.fbx` | 2166 | 5.76 x 4.26 x 3.01 |  |
| `Prop_Crane.fbx` | 1896 | 13.52 x 3.40 x 13.11 | child `Crane_Arm` (cab + jib + magnet), pivot on top of the mast, swings around up axis; jib points to Unity -X at rest |
| `Prop_CarStack.fbx` | 2612 | 5.99 x 2.99 x 4.18 |  |
| `Prop_Fence.fbx` | 2068 | 4.24 x 0.36 x 3.14 | 4 m wide, tiles along X |
| `Prop_CrowdBot.fbx` | 1518 | 0.95 x 0.69 x 1.50 | children `Arm_L`, `Arm_R`, pivots at shoulders, hang down at rest |
| `Prop_ArenaPylon.fbx` | 1180 | 3.23 x 1.94 x 8.90 |  |
| `Prop_Jumbotron.fbx` | 1596 | 11.40 x 1.33 x 9.88 |  |
| `Prop_ArenaStand.fbx` | 6348 | 10.00 x 6.14 x 6.15 | 10 m wide, tiles along X, tiers rise away from the front |

Robot heights are exactly the contract heights (Volt 2.0, Crusher 2.4, Signal 2.1, Hive 1.9, Bulwark 2.4,
Glitch 1.8). The height is the full bounding box, so it includes antennas, chimneys and fins: Volt's helmet
top is at about 1.70 m (the bolt antenna reaches 2.0), Bulwark's helm at about 2.2 m (taller chimney 2.4),
Signal's dish rim at about 1.95 m (mast 2.1), Glitch's hood at about 1.7 m (fins 1.8).

## What the validator checks (robots)

Exact contract hierarchy and names (anything else must be `Extra_*`), mesh vs empty types, rotation
(0,0,0) and scale (1,1,1) on every object, identity parent-inverse matrices, Root at the origin, `_L` parts
on Blender +X and `_R` on -X with mirrored pivots, each pivot inside its own mesh and at the top joint of
its limb, joint chains ordered top-down, at most three materials named Body / Accent / Emissive, under
15k triangles, contract height, feet on the ground. Then the FBX file itself is parsed (every node must have
zero Lcl Rotation / PreRotation and unit Lcl Scaling) and re-imported into Blender (names, parents, pivot
positions, mesh centroids, triangle count and left/right must survive).

## Axis, scale and rig facts for Unity

* FBX is Y up, 1 unit = 1 m (UnitScaleFactor 100 with metre-valued data, i.e. Blender "FBX Units Scale").
  Import with scale factor 1; no "Bake Axis Conversion" needed.
* Every node in every FBX has local rotation (0,0,0) and scale (1,1,1); only translations differ.
  The axis conversion is baked into the vertex data, so in Unity local X = robot's lateral axis,
  local Y = up, local Z = forward for every part.
* Robots face Unity +Z with feet at the origin. `_L` parts are the robot's own left (Unity -X when it faces +Z;
  in the FBX file they sit at +X because Unity mirrors X on import).
* Arms hang straight down and legs are straight, so e.g. a rotation about a part's local X axis swings that
  limb forward/back, about local Z swings it sideways, about local Y twists it.
* Each robot FBX has a single top node `Root`; Unity normally merges a single top node into the prefab root,
  so look parts up by name (`Hips`, `Torso`...) rather than by a path that starts with `Root`.
* Sockets are empties with identity rotation. Because both `Socket_Arm_L` and `Socket_Arm_R` are unrotated,
  the arm attachments were made symmetric left/right so the same model works on either arm.
* Props and attachments face Unity +Z (their "front" is the side the screen, face or barrels are on).
* Materials: flat Principled base colour only, named Body / Accent / Emissive; slots that a mesh does not use
  are not assigned to it. Normals: curved surfaces are smooth, edges sharper than 32 degrees are split.

## Deviations from the contract / things to know

1. **FBX exporter workaround.** With `bake_space_transform=True` Blender 5.3.1 writes wrong transforms for
   objects nested two or more levels deep (children alternately get a 90 degree rotation and wrong offsets).
   `sc_common.export_fbx` keeps all the contract export settings but replaces the exporter's object-matrix
   function for the duration of the export with the correct one. Result: the identity rotations the contract
   asks for. Verified by parsing the FBX file and by re-import.
2. Re-importing into Blender shows a 90 degree X rotation on the top node only (Blender's importer converting
   Y-up back to Z-up); all children re-import with identity rotation and unchanged pivots.
3. Signal's `Hand_R` (cannon muzzle) and `Socket_Arm_R` are intentionally not mirror images of the left side.
   Glitch's right forearm carries the blade and its right hand is a fist; its pivots are still mirrored.
4. One script per group (minions, attachments, scrapyard, arena) rather than one script per prop.
5. A few props sink a few centimetres below the ground plane on purpose or by rounding (CarStack tyre 7 cm,
   ScrapPile 5 cm, JunkRobotA 4 cm, Fx_Mine feet 1.6 cm).
6. Emissive is only a flat colour; glow has to come from the Unity shader.
7. Previews are Workbench renders (no GPU here), so colours look darker and flatter than they will in Unity.
