# Fang & Forge — North Star

## Vision

Bring **Monster Hunter World-grade creature carving, targeted combat hit-zones & part breaks, deep species-specific material trees, Crown-size trophy drops, branching physical weapon/armor forging & upgrades, explosive/mechanical hunter ordnance, socketable Trophy Jewels, trophy lodge building materials, and skill-based player directional melee, timed parries, trauma & field medicine** to Vintage Story `1.22.8+` — completely **standalone** on vanilla wildlife and temporal horrors, AND seamlessly **extensible** by any creature mod (built in parallel with **[Aetherkin](https://github.com/KennyG1990/Aetherkin)** and optionally plugged into **Kin & Craft**).

## Core Pillars

1. **100% Standalone Experience:** Players who install **Fang & Forge** alone get the full Monster Hunter loop on vanilla Vintage Story beasts and horrors (*Bears, Wolves, Hyenas, Moose/Deer, Bighorn Sheep, Wild Boars, Drifters, Shivers, Bowtorns, Locusts, Bells*) — no dependency on Aetherkin or any other mod.
2. **Zero-Dependency 3-Layer Compatibility Engine (`config/fangforge/packs/*.json`):** Any creature mod — starting with **Aetherkin** — drops pure JSON pack files under `assets/<modid>/config/fangforge/packs/` (plus user/server `ModConfig/fangforge/packs/` overrides and a Zero-Config Universal Archetype Auto-Matcher) with **zero hard DLL coupling** in either direction.
3. **Significant Per-Creature Material Depth:** Every hunted family drops evocative anatomical materials across 5 rarity tiers (**Common Hide/Scale/Chitin → Uncommon Fang/Claw/Antler → Rare Organ/Sac/Gland → Plate/Mantle → Ultra-Rare Heartstone/Gem & Crown-Size Elder Bonus**), injected cleanly into Vintage Story's native knife-carving UI via `IHarvestableDrops` (zero Harmony).
4. **Grounded Physical & Explosive Arsenal (Zero Player Magic):** Players fight strictly with Monster Hunter World-style **physical weapons** (Rank I → IV Falxes, Spears, Glaives, Mauls, Bows), **explosive/mechanical hunter ordnance** (*Hunter's Blast Barrels*, *Concussive Flash-Charges*, *Capture Snares*, *Sedative Bait*), **Lv 1 → 5 Armor Sets with 2-pc/3-pc Set Bonuses**, and **Socketable Trophy Jewels**. Players never cast spells; creatures themselves may still breathe fire, spit water, or wield natural elemental attacks.
5. **Trophy Halls & Functional Architecture:** Creature materials also craft luminous trophy lodges, insulated kiln-brick hearths, antler chandeliers, bearskin rugs, and Crown-record wall plaques.
6. **Skill-Based Player Melee, Trauma & Field Medicine (Design & Phase 0 Spikes):** Directional melee swing arcs (feeding exact `DamageSource.HitPosition` vectors directly into monster hit-zones), timed parries, armor deflection physics, tactical enemy flanking/windups, and 4-state physical battlefield trauma (`Bleed`, `Fracture`, `Concussion`, `Sepsis`) healed through tactile craft medicine. See [docs/design/five-ws.md](design/five-ws.md) and [docs/design/scope-check.md](design/scope-check.md).

## Non-Goals

- **No player magic or spells** (no wands, staves, mana bars, or player spell-casting buses).
- No hard dependency on Aetherkin, Kin & Craft, or Harmony patches where native Vintage Story `1.22` APIs (`IHarvestableDrops`, `CollectibleBehavior`, `EntityBehavior`, JSON recipes/grid/smithing) suffice.
- No shallow 1-item loot drops or throwaway RNG stat sticks; every material feeds meaningful crafting across gear, upgrades, ordnance, or trophy architecture.

## Milestones

- **P01 Spec & Core Engine:** Modular architecture specs, zero-dependency JSON Pack Loader (`config/fangforge/packs/*.json`), dynamic `IHarvestableDrops` Carving Engine with Crown-Size detection (`aetherScale` / `fangforgeScale` / `animalWeight`), targeted Combat Hit-Zones/Part Breaks, and `ITreeAttribute` Weapon Upgrade & Armor Set Bonus runtime.
- **P02 Vanilla Drops, Ordnance & Gear (Vertical Slice):** Accurate VS `1.22.8` per-family vanilla drops, live knife-carving & corpse reload persistence, client+server Crown/Combat HUD sync, upgradeable physical hunter weapons, explosive Blast Barrels & Concussive Flash-Charges, Ursine Warplate armor set, and trophy blocks — verified live standalone AND co-enabled with Aetherkin + Kin & Craft.
- **P03 Full Vanilla + Aetherkin Upgrade Trees & Trophy Jewels:** Complete 4-rank branching physical weapon trees, expanded armor sets (Lv 1–5), `BlockEntityUpgradeAnvil`, and slottable Trophy Jewels.
- **P04 Trophy Halls & Functional Lodge Architecture:** Scale shingles, hearthbrick, antler chandeliers, bearskin hearth rugs, and persistent Crown-record Trophy Plaques.
- **P05 Advanced Hunter Ordnance & Kin & Craft Guild Economy:** Expanded traps/ammo/heavy ordnance and Kin & Craft villager Trophy Hunter/Blacksmith/Armorer commissions.
- **P06 Player Directional Melee, Timed Parries, Trauma & Field Medicine:** Phase 0 attack/guard & AI-interrupt spikes, multi-sample sweep capsules feeding monster hit-zones, timed parry sparks & armor deflection matrix, 4-state battlefield trauma (`Bleed`, `Fracture`, `Concussion`, `Sepsis`) + field medicine, tactical AI flanking, village militia/clinic hooks, and 500-bout arena verification ([docs/design/](design/five-ws.md), [scope check](design/scope-check.md)).
