# Credits

## Project

**Sky-Pad Courier** — `GC14_MLAgents_MoveToTarget_PPO`

- Runtime and editor scripts, scene builder, validator, training configs, and runbook were authored for this project.
- Built with Unity `6000.7.1f1`, Universal Render Pipeline, and Unity ML-Agents (`com.unity.ml-agents` 4.2.0 + Unity Inference Engine).

## Visuals & Audio

All arena visuals are generated at runtime/build time from Unity primitives and generated materials:

- Ground, border strips, hover drone body/visor/ring, energy beacon and beam: Unity built-in primitives (`Plane`, `Cube`, `Cylinder`, `Sphere`).
- Materials use `Universal Render Pipeline/Lit` with automatic fallback to `Standard`.
- Audio is optional and null-safe; the scene runs silently when no clips are present.

Optional CC0/CC BY asset slots are supported under `Assets/ThirdParty/` and documented in the GDD:

- Kenney *Prototype Textures* and *Space Kit* — CC0.
- ambientCG metal textures — CC0.
- Poly Haven HDRI — CC0.
- Kenney *Interface Sounds* / *Sci-Fi Sounds* — CC0; any additional hover audio should have its license verified before use.

No third-party binary assets are bundled in this repository; the primitive fallback is the active path.
