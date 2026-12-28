# Harpoon Tethers & Cross-Mod Physics Interop Contract

This document defines the zero-DLL interop contract shared across **Fang & Forge**, **Aetherkin**, **Atlas Core** ([vs-atlas-core#81](https://github.com/KennyG1990/vs-atlas-core/issues/81)), and **RopeWerks** ([vs-ropewerks#14](https://github.com/KennyG1990/vs-ropewerks/issues/14)).

## Ownership Boundaries
- **Atlas Core (`atlasphysics`):** Layer-0 physics primitives only (`RopeTie.Body`, `DriveRope`, `RaycastSubGrids`, and requested `RopeTie.Entity` + fast zipline traverse in `vs-atlas-core#81`). Zero weapons or recipes.
- **RopeWerks (`ropewerks`):** Universal rigging utilities (`vs-ropewerks#14`: Zipline Pulley/Trolley, optional utility boarding grapnel, `RopeTouch` HUD/cutting/zipline interaction). Complete without ships or Fang & Forge.
- **Fang & Forge (`fangforge`):** Monster Hunter World-style mechanical harpoon guns (`fangforge:harpoongun-iron`, `fangforge:harpoongun-steel`), barbed harpoon bolts (`fangforge:harpoonbolt-iron`, `steel`, `elder`), Newton's 3rd-Law mass-ratio tug-of-war solver, and Aerial / Rope-Swinging Boarding Strike bonuses (`+35%` airborne/on-rope, `+45%` vs. tethered targets). Zero player magic; 100% standalone when Atlas Core is absent.
- **Aetherkin (`aetherkin`):** Publishes canonical live creature biological mass (`atlasMassKg` & `aetherMassKg`), integrates external tether force vectors into both `AerodynamicWing` and `BarometricSerpentine` flight solvers, animates tether struggle on `AetherProceduralRig`, and fires retaliatory angry vocalizations.

## Shared Zero-DLL Attributes & Metadata

| Key / Channel | Producer | Consumer(s) | Meaning |
|---|---|---|---|
| `WatchedAttributes["atlasMassKg"]` (`double`) | Aetherkin (and any external creature mod) | Atlas Core `#81`, Fang & Forge | Live dynamic biological mass in kilograms (e.g. `72 kg` Lumenmoth → `8,739–26,614 kg` Elder Sovereign Wyrm). |
| `WatchedAttributes["aetherMassKg"]` (`float`) | Aetherkin | Atlas Core `#81` fallback, Fang & Forge fallback | Legacy/alias biological mass in kilograms. |
| `WatchedAttributes["atlasTetherActive"]` (`bool`, optional) | Atlas Core `#81` (future native `RopeTie.Entity`) | Aetherkin flight solver | Optional active flag; Aetherkin also treats any finite non-zero `atlasTetherForceX/Y/Z` as active even if the flag is absent. |
| `WatchedAttributes["atlasTetherForceX/Y/Z"]` (`double`) | Atlas Core `#81` (future native `RopeTie.Entity`) | Aetherkin flight solver | Native Atlas Core tether force vector (Newtons) acting on a tethered creature. |
| `WatchedAttributes["fangforgeTetherForceX/Y/Z"]` (`double`) | Fang & Forge (`FangForgeHarpoonManager`) | Aetherkin flight solver | Equal-and-opposite tether force vector (Newtons) used on Atlas Core `v0.3.0-rc.9` and standalone Fang & Forge. |
| `WatchedAttributes["fangforgeTetherStrain"]` (`float`, `0..1`) | Fang & Forge | Aetherkin `AetherProceduralRig`, HUD | Normalized line/harpoon tension ratio (`tension / min(pullOutN, lineBreakN)`). |
| `WatchedAttributes["fangforgeTetherUntil"]` (`double`, `Calendar.TotalHours`) | Fang & Forge | Fang & Forge Combat, Aetherkin | Live tether heartbeat (sanitized on world reload). |
| `IRope.Note` = `"fangforge:harpoon:<uid>:<tier>:<pullOutN>"` | Fang & Forge (`AttachToShip` / `#81`) | RopeWerks `RopeTouch`, Atlas Core | Identifies Fang & Forge harpoon cables so RopeWerks allows ziplining/climbing/cutting while guarding foreign `CoilUp`. |
| `IAtlasPhysicsApi.IsOnRope(long entityId)` | Atlas Core | Fang & Forge (`FangForgeCombat`), Aetherkin | Grants Aerial / Rope Boarding Strike bonus (`+35%` / `+45%` dmg, `+50%` / `+65%` part-break) whenever a hunter attacks from a rope or zipline. |
