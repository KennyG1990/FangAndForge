<div align="center">

# FANG & FORGE

### Standalone Monster Hunter-style creature carving, Crown-size trophies, upgradeable weapons, armor sets with set bonuses, resonant building materials, and a zero-dependency hunting-craft plug-in engine for Vintage Story `1.22+`.

<img src="docs/media/fangforge-emblem.png" alt="Fang & Forge Emblem" width="260" />

**[Core Spec](docs/specs/INDEX.md)** · **[Combat Mechanics](docs/specs/COMBAT_MECHANICS.md)** · **[Combat Rewards & Materials](docs/specs/COMBAT_REWARDS_AND_MATERIALS.md)** · **[Zero-DLL Plug-In API](docs/specs/PLUGIN_API.md)** · **[Vanilla Drops](docs/specs/VANILLA_DROPS.md)** · **[Weapons & Armor](docs/specs/VANILLA_GEAR_AND_UPGRADES.md)** · **[Building & Trophies](docs/specs/VANILLA_BUILDING_AND_TROPHIES.md)**

</div>

---

**Fang & Forge** (`fangforge`) works **100% standalone** on vanilla Vintage Story wildlife and temporal horrors — and automatically discovers and integrates expansion packs from creature mods like **[Aetherkin](https://github.com/KennyG1990/Aetherkin)** (`assets/*/config/fangforge/packs/*.json`) with **zero compile-time DLL dependencies** in either direction.

## Phase 1 Live Features (`v0.1.0`)

- **Dynamic Crown-Size Carving (`src/FangForgeHarvest.cs`):** Implements Vintage Story `1.22`'s native `IHarvestableDrops` (zero Harmony) to inject Monster Hunter-style multi-part carves directly into native knife-carving inventories (and death drops for Locusts/Bells). Rolls individual genetic size variance (`Mini Gold Crown`, `Prime`, `Silver Crown`, `Gold Crown`, `Ancient Gold Crown`), rewards **Part Breaks** and high-tier Iron/Steel knives, and stamps persistent `fangforgeRecord*` hunt records onto trophy drops.
- **31 Vanilla Creature Materials (`assets/fangforge/itemtypes/materials/`):**
  - **Bears (`bear-*`):** Thick Hide, Heavy Sinew, Ridge-Claw, Great Fang, Winter Tallow-Gland, Hearth Marrow, Apex Skull-Plate, Gold-Crown Pelt.
  - **Wolves & Hyenas (`canid-*`):** Packhunter Pelt, Sinew, Dewclaw, Alpha Fang, Howling Throat-Sac, Rib-Plate, Silver-Crown Mantle.
  - **Great Ungulates (`ungulate-*`):** Prime Hide, Ironclad Hoof, Marrow, Boar War-Tusk, Bristle-Plate, Bighorn Spiral Horn, Monarch Crown Antler, Monarch Heartstone.
  - **Temporal Horrors (`horror-*`):** Rust-Forged Carapace, Twisted Sinew, Bowtorn Bone-Bolt, Bell Resonator Shard, Nightmare Ichor Gland, Locust Bronze Sawblade, Temporal Gear-Heart, Abyssal Temporal Core-Gem.
- **Upgradeable Weapons, Trophy Jewels & Armor Sets (`src/FangForgeGear.cs`):**
  - **Rank I → Rank IV Weapons** (`Ursine Fang-Falx`, `Rust-Bane Horror Falx`, `Packhunter Fang-Spear`) with live grid upgrades, socketable Trophy Jewels (`Beast-Slayer`, `Horror's Bane`, `Frostguard`), durability scaling, and `fangforge.weaponTraits` hooks.
  - **Ursine Warplate Armor Set** (`Head / Body / Legs`) with live **2-Piece (*Grizzly Fortitude*)** & **3-Piece (*Apex Winterblood*)** set bonuses (`EntityBehaviorFangArmorSets`) and **Lv 1 → Lv 5 Armor Sphere** upgrades.
  - **Hunter Trophy & Building Blocks:** *Ursine Hearth Trophy*, *Monarch Antler Pedestal*, and luminous *Horror-Brass Ward Lantern*.
- **Zero-Dependency Plug-In Pack Engine (`src/FangForgePacks.cs`):** Scans `assets/*/config/fangforge/packs/*.json` across all loaded mods — when **[Aetherkin](https://github.com/KennyG1990/Aetherkin)** is co-enabled, all **17 Aetherkin creatures** (including **71 species materials**, 6-pull **Ancient Sovereign Wyrm** carving tied to `aetherScale`, **Sovereign Stormguard** armor, and **Chrono-Edge Falx**) activate seamlessly!

## Build & Pack Extension

```powershell
# Regenerate textures, icons, modicon.png & JSON assets
python tools/build_assets.py

# Compile the mod
dotnet build FangAndForgeMod.csproj -c Release
```

Want to plug your own creature mod into **Fang & Forge** with zero DLL dependency? Follow **[docs/specs/PLUGIN_API.md](docs/specs/PLUGIN_API.md)**.

## Direction & Tracking

- [North Star](docs/NORTH-STAR.md) — Vision, pillars, and milestones (`P01`–`P05`).
- Work tracking lives on the repository's linked GitHub Project board (`.github/agent-board.json`).
