# BossArena camera ground-clipping fix

Project: G:\Unity Game Project\LACRIMIS-fresh
Branch: feat/boss-arena
Verified in the already-running Unity 6000.3.25f1 Editor.

## Cause

The scene's Camerapivotscript placed its tracking target 0.34 m below the player origin. The player origin is close to the feet (saved Y approximately 0.213), putting the tracking target at approximately -0.127, below the arena collision floor at -0.05. CinemachineThirdPersonFollow first resolves collisions from that target to its hand, then from the corrected hand to the camera. Starting that first sweep inside the floor produces an invalid rig correction and ground clipping at low orbit angles.

Collision handling was already enabled with Ground (layer 6) included. The foundation and entry floor have enabled non-trigger BoxColliders; walls and solid perimeter obstacles also use Ground. Decorative paving intentionally shares the continuous foundation collision surface. The physics layer matrix permits collisions. No floor, layer or physics setting changes were needed.

The Cinemachine camera's authoritative Lens.NearClipPlane was still 0.3 m, even though the output Main Camera had a scene override of 0.1 m. Cinemachine replaces the output lens. The larger near plane, especially at the existing 70-degree moving FOV, could intersect geometry while the camera's center remained outside it. Positional impact feedback runs after body collision and also needs clearance.

## Scene changes

Only five serialized settings in Assets/Scenes/BossArena.unity were changed:

- CameraTarget Transform local Y: -0.33999968 -> 0.66.
- Camerapivotscript.targetHeightOffset: -0.33999968 -> 0.66.
- CinemachineThirdPersonFollow.VerticalArmLength: 1.5 -> 0.5.
- AvoidObstacles.CameraRadius: 0.3 -> 0.4.
- CinemachineCamera.Lens.NearClipPlane: 0.3 -> 0.1.

Raising the collision root gets the cast out of the floor. Shortening the arm by the same metre preserves the level-orbit camera height; the vertical arc changes slightly at other pitches. The 0.4 m collision radius leaves room for the near plane and the existing maximum 0.12 m positional feedback. CameraDistance remains 3.3 m. Collision entry damping remains 0; recovery damping remains 0.5 s. Mouse sensitivity, pitch limits, look smoothing, existing FOV code, combat feedback, movement and boss mechanics were not changed. No extra runtime camera solver was added.

## Validation

Added Assets/Editor/BossArenaCameraChecks.cs and its Unity-generated .meta. Run explicitly with LACRIMIS > Boss Arena > Run Camera Collision Check, with the saved BossArena open and the Game view visible. The checker enters Play Mode, drives temporary test poses and paths, tests the existing FOV update method, runs a short encounter and then exits Play Mode. It never saves runtime changes. It refuses to run if Cinemachine Save During Play is enabled. Its report is Library/BossArenaCameraChecks.txt.

Baseline: 3,456 camera poses produced 144 camera-center overlaps and 2,704 near-plane intersections (two aspect ratios checked per pose). The minimum camera Y was -0.300. These measurements reproduced the reported defect before the scene was changed.

The initial free-teleport continuous-path test was corrected to use CharacterController.Move, because teleporting through rubble is not a valid reachable gameplay path. The final path uses actual controller collision, including approaching and leaving the east-wall obstacles, backward travel, vertical jump-like paths and continuous orbit changes.

Final saved-scene results follow. The report's original "Collision root clearance at floor" line reports root world Y with test feet at Y=0, not distance from the actual floor; the checker label has since been clarified.

```text
Unity 6000.3.25f1; project G:/Unity Game Project/LACRIMIS-fresh/Assets
Loaded scene settings: pivot=0.660, arm=0.500, radius=0.400, near=0.100
Saved scene: 3456 poses, camera overlaps=0, near-plane overlaps=0, feedback-clearance overlaps=0, minimum camera Y=0.350
Collision root clearance at floor: 0.833 m; radius=0.400
Continuous wall/backward/jump path: 720 frames, camera overlaps=0, near-plane overlaps=0, feedback-clearance overlaps=0
Collision damping unchanged: into=0, out=0.5
PASS: smooth collision recovery, correction 1.259 -> 0.0000 m
PASS: existing FOV code, moving=69.86, idle=60.15, near=0.10
PASS: live boss fight, rendered frames=2463, intersections=0, received damage=True, dealt damage=True, impact offsets observed=True
Runtime error/exception messages: 0
PASS: camera regression checks
Automated checks drive camera poses, CharacterController paths, speed values and attack methods; keyboard/mouse feel needs manual verification.
```

Static checks cover eight sites (entry passage, center, east/west sides, altar, entrance threshold, passage wall and boss spawn), three heights, six pitches from -30 to 65 degrees, and 24 yaw angles. Near-plane checks use 70-degree FOV at 16:9 and 21:9. A conservative sphere bound also covers maximum positional impact feedback around the raw camera output. Smooth recovery is tested over 180 pipeline steps. The FOV test drives the existing movement-speed property and zoom Update method; it does not simulate running input.

The live fight uses the real boss Animator/AI, damage, player sword swing/hit detection, camera Brain output and impact-feedback components. The test programmatically repositions the player, invokes attacks and heals the player to keep the short sample alive. It is not a complete human-played encounter.

Manual verification remains: subjective mouse/gamepad feel, keyboard-driven backward movement and jumps, rapid mouse reversals, full-fight balance and every attack combination, extended corner/obstacle sweeps, different display ratios beyond the tested 16:9/21:9 and standalone builds. The automated vertical path is not an input-driven player jump.

## Scope

Changed/added source and documentation files for this fix:

- Assets/Scenes/BossArena.unity
- Assets/Editor/BossArenaCameraChecks.cs
- Assets/Editor/BossArenaCameraChecks.cs.meta
- Documentation/BossArena-CameraFix.md

Unity additionally updates its ignored Library/Logs/Temp caches during import and Play Mode. The pre-existing modified EditorBuildSettings.asset and all other pre-existing arena files were preserved. No scene regeneration, branch change, commit, push, merge or rebase was performed. BossArena remains open in Edit Mode.