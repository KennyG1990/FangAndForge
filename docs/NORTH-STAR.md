# Fang & Forge — North Star

## Vision

Bring **Monster Hunter-grade creature carving, deep species-specific material trees, Crown-size trophy drops, branching weapon/armor forging & upgrades, socketable enhancements, resonant building materials, and future magic catalysts** to Vintage Story `1.22+` — completely **standalone** on vanilla wildlife and temporal horrors, AND seamlessly **extensible** by any creature mod (built in parallel with **[Aetherkin](https://github.com/KennyG1990/Aetherkin)** and optionally plugged into **Kin & Craft**).

## Core Pillars

1. **100% Standalone Experience:** Players who install **Fang & Forge** alone get the full Monster Hunter loop on vanilla Vintage Story beasts and horrors (*Bears, Wolves, Moose/Elk, Bighorn Rams, Boars, Hyenas, Drifters, Shivers, Bowtorns, Locusts, Bells*) — no dependency on Aetherkin or any other mod.
2. **Zero-Dependency Mod Plug-In Registry (`config/fangforge/packs/*.json`):** Any creature mod — starting with **Aetherkin** — drops pure JSON pack files under `assets/<modid>/config/fangforge/` (plus optional runtime scale/trait hooks via `ObjectCache` / `WatchedAttributes`) to register full species drop tables, Crown-size tiers, armor sets, weapon upgrade branches, building blocks, and magic catalysts with **zero hard DLL coupling** in either direction.
3. **Significant Per-Creature Material Depth:** Every hunted family drops 6–9 evocative anatomical materials across 5 rarity tiers (**Common Hide/Scale/Chitin → Uncommon Fang/Claw/Antler → Rare Organ/Sac/Gland → Plate/Mantle → Ultra-Rare Heartstone/Gem & Crown-Size Elder Bonus**), injected cleanly into Vintage Story's native knife-carving UI via `IHarvestableDrops` (zero Harmony).
4. **Forge, Enhance & Upgrade Progression:** Early-game favorite creature gear stays viable into endgame through **Rank I → Rank IV Weapon Upgrade Trees**, **Lv 1 → Lv 5 Armor Upgrades with 2-pc & 3-pc Set Bonuses**, and **Socketable Resonance/Trophy Jewels** that grant Vintage Story-native survival traits (winter warmth, temporal stability calm, fire/frost resistance, swim speed, harvest yield, anti-horror damage).
5. **Architecture & Future Magic Ready:** Creature materials don't stop at combat — they build luminous trophy halls, insulated kiln-brick hearths, prism greenhouse glass, antler arches, mounted Crown skulls, and fuel Phase 4 **Resonance Magic & Infusion** systems.

## Non-Goals

- No hard dependency on Aetherkin, Kin & Craft, or Harmony patches where native Vintage Story `1.22` APIs (`IHarvestableDrops`, `CollectibleBehavior`, `EntityBehavior`, JSON recipes/grid/smithing) suffice.
- No shallow 1-item loot drops or throwaway RNG stat sticks; every material must feed multiple recipes across gear, upgrades, architecture, or future infusions.

## Milestones

- **P01 Spec & Core Engine:** Modular architecture specs, zero-dependency JSON Pack Loader (`config/fangforge/packs/*.json`), dynamic `IHarvestableDrops` Carving Engine with Crown-Size detection (`aetherScale` / `animalWeight` / entity size), and `ITreeAttribute` Weapon Upgrade & Armor Set Bonus runtime.
- **P02 Vanilla Drops & Gear (Phase 1 Live Vertical Slice):** Deep material drops for core vanilla Vintage Story beasts & horrors, live knife-carving integration, first craftable & upgradeable hunter weapons, first creature armor set with live 2-pc/3-pc bonuses, and first trophy/building block — verified live standalone AND co-enabled with Aetherkin in VS `1.22.7`.
- **P03 Full Vanilla + Aetherkin Upgrade Trees & Socket Jewels:** Complete 4-rank branching weapon trees, all vanilla & Aetherkin armor sets (Lv 1–5), and slottable Trophy/Resonance Jewels.
- **P04 Resonant Building Materials & Trophy Halls:** Architectural scale shingles, prism glass, hearthbrick, tapestries, and Crown-record trophy plaques.
- **P05 Resonance Magic & Kin & Craft Ecosystem:** Elemental foci/staves, infusion rituals, and Kin & Craft villager Hunter/Armorer/Prism Wright commissions.
