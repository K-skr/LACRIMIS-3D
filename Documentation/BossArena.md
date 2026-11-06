# BossArena — The Hungering Court

Implemented locally on `feat/boss-arena`, branched from the initially clean `feat/boss-attack-updates`. No commits, pushes, merges, rebases or pull requests were made.

## Open and play

1. Use Unity **6000.3.25f1**, with the project's existing packages and URP configuration.
2. Let Unity refresh/import, then open `Assets/Scenes/BossArena.unity`.
3. Enter Play Mode and click the Game view to capture the cursor. Move forward through the entry passage and cross the inner threshold at approximately world Z = -18.
4. Existing controls: WASD movement, mouse look, Space jump, left mouse attack, E to eat nearby food, Escape to release the cursor. The first click after releasing the cursor captures it without attacking.
5. The entrance seals when the boss sees you. Defeat GLUTTONY to reopen it. If the player dies, the original death UI offers **R** to reload the arena.

The scene is appended to the build scene list; SampleScene remains first. No connection from SampleScene was added because the project has no established level-transition system. Open BossArena directly for this encounter.

## Layout and presentation

The combat court is approximately 44 x 48 metres inside 14-metre boundary walls. A continuous collision floor supports decorative paving, avoiding seam collisions. The main interior is open for pursuit, sweeping attacks, leaps, jumping and camera rotation. Collidable columns and fallen masonry stay around the perimeter.

A protected southern entry passage faces a northern altar and the boss's orange spawn sigil. Layered ring inlays, weathered stone, bronze ribs, ruined arcades, burgundy standards, alternating cold/warm braziers, moonlight, fog and a separate URP volume establish the court's visual direction. One directional light casts shadows; the decorative point lights do not. Repeated primitive meshes/materials are shared, and architecture is static. No packages were added.

## Reused boss, player and camera

The source boss was a scene-authored hierarchy rather than an existing prefab. The builder extracts that hierarchy as `Assets/BossArena/Gluttony.prefab`, preserving the Animator controller, Famine model, sword pivot and blade markers, renderers, CharacterController, BossAI, BossHealth and serialized attack tuning. The arena contains one connected instance.

The arena overrides only the boss's player/territory references and sight range (44 metres to cover the larger court). Combat scripts, state behaviours, damage, cooldowns and animation controllers are unchanged. The original player rig, combat, food pickup, health/death UI, boss health bar, feedback, input and Cinemachine components are retained from a Unity-created copy of SampleScene.

The existing third-person follow component now avoids Ground-layer architecture, using a 0.3-metre camera radius. Player and boss systems were not replaced. One pre-existing empty missing-script slot (GUID `9d50c9983053f7548a099933aa867f98`) was removed from Main Camera **only in the copied arena**. The original scene and camera prefab were preserved.

## Encounter lifecycle

`BossArenaEncounter` coordinates four states without implementing combat:

- Waiting: entrance open, food spawner inactive. BossAI's Idle behaviour performs the existing territory and sight checks.
- Fighting: when BossAI wakes, seal the entrance, enable the existing FoodSpawner, and let the original boss HUD display the fight.
- Completed: after BossAI performs its defeat transition, reopen the entrance, stop spawning food, show victory text, change the altar light, and invoke the optional serialized completion event.
- Failed: stop food spawning and let the existing PlayerHUD handle death and reload.

The completion event is intentionally unassigned: there is no new campaign progression or cutscene. Existing food already on the ground may remain after victory.

## Navigation and editing

`Assets/BossArena/CourtNavMesh.asset` is baked using the project's existing Humanoid agent settings (radius 1.35 m, height 3 m) and Ground-layer physics colliders. BossAI uses its existing NavMeshPath steering; the player continues to use CharacterController movement.

The mesh was baked with `Entrance Seal | closed during combat` active, keeping boss/food navigation separated from the entry passage. The saved seal is inactive; the encounter controls it at runtime. When rebaking manually, activate the seal, bake the Navigation surface, then deactivate the seal and save. Keep the boss/player off the Ground layer so their colliders are not baked as scenery.

`LACRIMIS > Boss Arena > Verify Open Arena` validates references and navigation. `Run Play Mode Smoke Check` starts a destructive-in-Play-Mode-only automated integration check and exits Play Mode automatically. Save the scene first. Reports are written under ignored `Library`. `Create Arena` is a one-time builder and refuses to overwrite an existing BossArena scene.

## Verification and limitations

Unity compiled, generated, rendered and tested the final scene in an isolated local copy using the same Unity version, project assets, package lock and settings. Only the generated arena assets, new scripts and scene-list change were transferred back. The original open Editor could not be reliably activated, so its interactive Game view was not used for testing.

Structural verification checks zero missing scripts, one boss and one player, boss/player/HUD/Animator/blade references, a complete navigation path and 56 interior floor samples. Automated Play Mode checks exercise safe entry, actual boss sight activation, sealing, existing food spawning, boss movement, actual boss-to-player damage, the existing player sword swing/hit detection, defeat and completion. The test invokes the existing attack method programmatically and teleports the test player; it does not simulate input or save runtime changes. See `BossArena-Validation.txt` for results.

Manual camera orbit/collision sweeps, keyboard/mouse feel, jump/dodge timing, every individual attack/enrage/food-race combination, full-fight balance, player-death/retry input and a standalone player build remain untested. Hardware performance has not been profiled. The boss's existing placeholder death presentation remains unchanged. This is a modular primitive-based environment rather than a new authored art pack; no audio or campaign transition was added.

## Files

The complete created/modified file inventory, including every Unity `.meta`, is in `BossArena-Files.txt`. Existing gameplay scripts, SampleScene, source prefabs, animation controllers, package manifests and render-pipeline assets were not edited. The sole modified tracked file is `ProjectSettings/EditorBuildSettings.asset`.
