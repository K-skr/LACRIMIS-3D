# Forest optimization and Gluttony transition

Project: G:\Unity Game Project\LACRIMIS-rats
Branch: feat/arena-approach
Unity: 6000.3.25f1; existing URP pipeline preserved.

## Current playable flow

ForestApproach -> LoadingScreen -> BossArena. ForestApproach is now first in the active/global build scene lists, followed by LoadingScreen and BossArena. SampleScene was preserved afterward. The arena scene and all original Assets/scripts gameplay code are byte-identical to the pre-task hashes.

Open Assets/Scenes/ForestApproach.unity and enter Play Mode. Click Game view to capture the cursor, then use the existing WASD/mouse/Space controls to follow the path north. Enter the stone arch at the final clearing (approximately world Z=47). The assigned player body's trigger entry fades to black, opens the loading scene asynchronously, and loads the boss arena asynchronously in Single mode. The player arrives at the arena's existing southern entry, around Z=-29, outside the encounter territory. Continue across its inner threshold to begin the fight.

## Fog and rendering

The existing Linear fog color #17262A is unchanged. Start/end distances changed from 3/35 to 2.5/29 metres. Near vegetation and the path remain readable; distant silhouettes blend into opaque fog sooner. Forest Main Camera and Cinemachine lens far clipping changed from 65 to 48 metres. Boss camera settings were not changed.

The existing tree placements, original meshes, grass distributions, colliders, player controls, dynamic FOV, feedback and forest materials' established palette were preserved. No forest regeneration or new render pipeline was used.

Native LODGroup cross-fading replaces rendering full-detail vegetation everywhere:

- Broadleaf, birch and twisted tree prefabs: original meshes at near range, simplified shared branch/canopy meshes around 20 metres, then renderer culling around 38 metres for a reference-size tree.
- Dead Watcher: its existing low-poly silhouette is retained, with a cull level rather than an unnecessary extra mesh.
- Grass: the existing 177 mesh batches and 7,465-clump distribution are retained. Each spatial sector uses a native fade/cull level around a 33-metre sector-center distance. The roughly 12-metre batches have extent, so their nearest blades can fade closer than that; fog conceals this boundary.
- Ferns and shrubs: native renderer culling around 30 metres.
- Rock/waystone/gateway landmarks remain conventional renderers, subject to frustum/far-plane culling.

These are screen-relative native LODs, not exact hard metre limits. Thresholds were calibrated for the project's existing PC LOD bias of 2 and a 65-degree reference FOV. Individual tree scale, bounding size and the existing 60-70-degree FOV change move the boundaries. Tree transitions are generally around 16-28 metres and culling around 28-50 metres. Their final disappearance is mostly hidden by the 29-metre fog end and 48-metre forest camera far plane. Changing the quality LOD bias substantially needs visual retuning; this implementation does not modify global Quality Settings.

LODGroups only select renderers. They do not disable tree roots, colliders, triggers, cameras or managers. URP already had LOD cross-fade and SRP batching enabled; those pipeline assets were not changed. There are no per-tree/per-grass Update scripts or a parallel custom distance-culling system. The native frustum culler is retained. No occlusion bake was added: this porous woodland is a poor occluder layout and native LOD/frustum/fog culling already provides a measurable reduction.

LOD-Meshes.txt lists the actual triangle counts. Original -> simplified examples: broadleaf branchwork 764 -> 264, broadleaf canopy 648 -> 480; birch branchwork 708 -> 196, canopy 576 -> 286; twisted branchwork 820 -> 376, canopy 720 -> 580.

## Gateway and loading architecture

Gate - The Hunger Threshold.prefab contains a weathered basalt arch with segmented voussoirs, pillars/capitals, solid collision, faded emissive runes, a faint veil and one non-shadowing local glow. The original waystones were preserved and moved slightly wider to frame the new entrance rather than overlap its pillars. The original path remains accessible.

ForestExitDoor is a runtime component on a kinematic trigger volume. It compares the entering collider with the assigned forest player's CharacterController, so NPCs and player weapon colliders cannot activate it. IsTransitioning guards repeated calls before starting the fade. The forest movement/orbit/cursor input components are suspended during departure; loading failure before scene replacement restores their prior enabled states and clears the fade.

A scene-owned overlay provides the 0.35-second forest fade. The dedicated LoadingScreen contains its own camera and passive Canvas UI: charcoal background, LACRIMIS title, subtitle, destination text and a thin progress bar. ForestLoadingScreen paints the UI before requesting BossArena with LoadSceneAsync. It holds activation while the actual async progress and a brief 0.25-second content reveal complete, then presents a fully visible ready frame and activates the arena. The bar uses operation.progress/0.9 while Unity holds activation; there is no fake percentage or arbitrary long minimum loading delay.

Both changes use LoadSceneMode.Single. No player, camera, HUD, manager or overlay is marked DontDestroyOnLoad. Forest objects unload before the loading scene, which then unloads before the arena. The arena creates and owns its existing player/camera/HUD/encounter normally. Missing build-scene configuration produces a clear error rather than repeatedly requesting a load.

## Verification performed

Setup-Validation.txt records saved-scene wiring, active scene order, 411 native LODGroups, 302 active colliders and 183 clear route capsule probes. All generated scripts, scenes, prefabs and materials were imported successfully; final references/metadata were audited separately. The existing optional Cinemachine HDRP sample asmref warning remains unrelated to this implementation.

End-To-End-Validation.txt records an actual Unity Play Mode test that:

1. Rejects a non-player collider.
2. Observes near LOD0, distant LOD1 and a culled tree while its collider stays enabled.
3. Observes near grass rendering and far grass culling with a temporary 100-metre test camera far plane, proving culling works independently of the normal far clip.
4. Moves the real CharacterController along the authored route and crosses the actual trigger.
5. Confirms one activation despite a duplicate callback.
6. Observes and captures the dedicated loading scene.
7. Confirms one arena player, HUD, timing manager, camera Brain and Cinemachine camera, and complete unloading of the prior scenes.
8. Confirms the existing safe entry spawn and dormant boss.
9. Activates the original encounter territory and entrance seal.
10. Exercises actual boss-to-player damage, the original player sword swing/hit detection, boss defeat and victory reopening.
11. Records zero runtime errors/exceptions.

This is automated Play Mode verification. It drives controller movement and invokes the existing attack method; it does not claim human keyboard/mouse gameplay or full-fight playtesting. The observer lives in an Editor-only static class, so it can inspect scene changes without adding persistent runtime objects.

Forest-Fog-Optimized.png, Ancient-Gateway.png and Loading-Screen.png are actual Unity renders/captures that were inspected. After the gameplay check, the gate's framing stones and emission were refined; the trigger and transition code were unchanged, and route/setup checks passed again.

## Measured rendering observations

Rendering-baseline.txt and Rendering-optimized.txt contain Game-view UnityStats samples at the same three poses. Each pose measured 90 frames after warmup; optimized native fades additionally settled for 0.65 seconds. Fixed Game view was Full HD; counters include engine passes and are not just unique scene mesh triangles.

| Route Z | Mean triangle counter before -> after | Mean batches before -> after | Mean draw calls before -> after | Mean Editor interval before -> after |
|---|---|---|---|---|
| -35 | 1,359,269 -> 478,657 | 936.5 -> 741.3 | 3,294.1 -> 1,862.3 | 3.80 -> 2.78 ms |
| 0 | 1,331,574 -> 645,776 | 806.8 -> 749.4 | 3,166.6 -> 2,401.5 | 2.78 -> 2.88 ms |
| 35 | 468,056 -> 370,008 | 428.2 -> 485.7 | 1,103.8 -> 1,138.3 | 2.36 -> 2.51 ms |

The submitted triangle counter fell 64.8%, 51.5% and 20.9%. The gateway adds geometry/material passes at the final view, where batches/draw calls increased. Timing did not improve uniformly; these short Editor samples are not evidence of a consistent FPS gain, GPU profiling result or standalone performance guarantee. The verified result is substantially less submitted distant geometry and correct native LOD/culling behavior.

## Retest and remaining manual work

- Open the saved forest and use LACRIMIS > Forest > Run Forest To Boss Integration Check. It exits Play Mode automatically and returns to the forest. Cinemachine Save During Play must be disabled so temporary test changes cannot persist.
- Benchmark Current Forest Rendering measures the current saved scene. The pre-optimization report is retained here; rerunning now records the optimized scene.
- Verify Forest Transition Setup checks wiring and the active Build Profile scene order. Reload Saved Forest And Verify also accepts the updated fog range.
- Do not rerun the original forest builder or integration setup on the already-authored scene; both refuse an existing environment/integration.

Human mouse/gamepad feel, rapid turns at every LOD boundary, all off-path collision/camera cases, different quality LOD bias/FOV/display configurations, a complete human-played fight, slow-storage loading behavior and a standalone build remain manual work. The gate/loading behavior is one-way; no return-to-forest flow or campaign persistence was added.

## Files and safety

Files.txt is the complete per-file inventory for this request, including metadata and modified pre-existing files. Protected-Files.json confirms the arena scene, its metadata, original gameplay scripts and pre-existing package files match their initial hashes. Original forest mesh assets are unchanged. Unity reserialized seven existing forest materials when saving; their established BaseColor palette remains intact, and these files are explicitly included in the inventory.

Only LACRIMIS-rats was modified. Existing uncommitted changes were preserved. All work remains on feat/arena-approach, local and uncommitted. No branch creation, commit, push, PR, merge, rebase or remote change was performed. LACRIMIS-fresh was not modified.
Final audit: all 238 external GUIDs in ForestApproach and all six in LoadingScreen resolve; no generated Forest metadata is missing. Both runtime and Editor assemblies compiled after their final source changes. Sixty-five protected files, including the boss scene and original gameplay scripts, retain their initial hashes. The complete inventory contains 16 modified and 51 created files, including metadata and reports.
