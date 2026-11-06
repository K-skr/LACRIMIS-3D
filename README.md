# LACRIMIS-3D — Gameplay Polish

A short summary of my movement, camera, and combat-feedback improvements in Unity 6.

## Changes Made

- Added mouse locking, smooth camera look, and Escape to release the cursor.
- Prevented accidental attacks when clicking to recapture the mouse.
- Added smooth running camera zoom (60° to 70° FOV).
- Added camera shake for attacks, boss hits, and player damage.
- Improved hitstop for different hit strengths, including a configurable 0.4-second critical impact.
- Refined impact shake with directional motion and smoother recovery.
- Added subtle landing feedback that scales with fall intensity.
- Smoothed movement-related animation parameters and transitions.
- Kept existing locomotion, jumping, and boss behavior intact.

## Implementation Notes

- Integrated feedback with the existing Cinemachine setup.
- Kept timing and camera effects configurable in the Unity Inspector.
- Added feedback tests and setup notes in `FEEDBACK_POLISH.md`.

## Testing

- Reviewed the effects in Unity Play Mode.
- Fine-tuning can be done through the component settings in the Inspector.
