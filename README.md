<div align="center">

# FANG & FORGE

### Standalone Monster Hunter World-style creature carving, targeted combat part breaks, Crown-size trophies, upgradeable physical weapons, explosive hunter ordnance, armor sets with set bonuses, and a zero-dependency hunting-craft plug-in engine for Vintage Story `1.22.8+`.

<img src="docs/media/fangforge-emblem.png" alt="Fang & Forge Emblem" width="260" />

**[Core Spec](docs/specs/INDEX.md)** · **[Hook Up Any Mod (5-Min Guide)](docs/MODDER_COMPAT_GUIDE.md)** · **[Combat Mechanics](docs/specs/COMBAT_MECHANICS.md)** · **[Melee & Field Medicine Design](docs/design/five-ws.md)** · **[Combat Rewards & Materials](docs/specs/COMBAT_REWARDS_AND_MATERIALS.md)** · **[Plug-In API](docs/specs/PLUGIN_API.md)** · **[Vanilla Drops](docs/specs/VANILLA_DROPS.md)**

</div>

---

**Fang & Forge** (`fangforge`) works **100% standalone** on vanilla Vintage Story wildlife and temporal horrors — and automatically discovers and integrates expansion packs from creature mods like **[Aetherkin](https://github.com/KennyG1990/Aetherkin)** (`assets/*/config/fangforge/packs/*.json`) with **zero compile-time DLL dependencies** in either direction.

> **Grounded Hunter Philosophy (Zero Player Magic):** Players never cast spells or wield wands/staves — combat is strictly Monster Hunter World-style **physical weapons** (blades, falxes, spears, glaives) and **explosive/mechanical hunter ordnance** (*Blast Barrels*, *Concussive Flash-Charges*, *Capture Snares*, *Sedative Bait*), while monsters themselves retain natural elemental attacks.

## Live Features (`v0.2.0`)

- **Monster Hunter Combat, Hit-Zones & Capture Engine (`src/FangForgeCombat.cs`):** Live 6-zone targeted hit-zones (`head`, `wings`, `tail`, `carapace`, `limbs`, `core`) normalized against real `SelectionBox` bounds (working cleanly even on capped-hitbox colossal Elder Dragons!), Slash/Blunt/Pierce matchups, **Slash-only Tail Severs** & **Head Breaks** dropping materials mid-fight, **Wing Shred** aerial grounding (`Calendar.TotalHours` safe across reloads!), **Limb Topples**, **4 Monster Tempo States** (`Calm → Enraged → Exhausted → Limping`), **Kill-Quality modifiers**, and **Capture vs. Slay** using craftable *Hunter's Capture Snares* & *Sedative Hunt Bait* (with grounded refusal on mechanical constructs).
- **Monster Hunter Explosive & Mechanical Ordnance (`src/FangForgeOrdnance.cs`):**
  - **Hunter's Blast Barrel (`fangforge:bomb-barrel`):** Black-powder hunter bomb dealing heavy Crushing blast damage and bonus carapace-cracking part-break force without grieving blocks or harming bonded companions.
  - **Concussive Flash-Charge (`fangforge:bomb-concussive`):** Acoustic shock-charge that forces flying monsters to the ground for `8.5s` and staggers wild beasts across a `7`-block radius.
  - **Mechanical Spring-Jaw Snare Trap (`fangforge:snaretrap`) & Weighted Iron Bola (`fangforge:bola-iron`):** Persistent placeable steel spring-jaw traps (`6.0s` topple + grounding, re-armable, strictly ignoring players & bonded companions) and thrown weighted bolas (`14m` range, `5.5s` topple / `7.5s` aerial grounding).
- **3-Layer Universal Creature Mod Compatibility (`src/FangForgePacks.cs` + `src/FangForgeAutoMatcher.cs`):**
  1. **Native Mod Packs** (`assets/<modid>/config/fangforge/packs/*.json`) — e.g., **[Aetherkin](https://github.com/KennyG1990/Aetherkin)**.
  2. **Server / Modpack Compat Packs** (`ModConfig/fangforge/packs/*.json`) — hook up ANY existing 3rd-party creature mod in 1 JSON file without touching their mod, automatically synced to joining multiplayer clients!
  3. **Zero-Config Universal Archetype Auto-Matcher** — automatically classifies unknown modded creatures (`MaxHealth ≥ 12` with positive creature/harvestable signals) into *Apex Predator*, *Great Beast*, *Sky Stalker*, *Armored Titan*, or *Temporal Horror*.
- **Dynamic Crown-Size Carving (`src/FangForgeHarvest.cs`):** Implements Vintage Story `1.22`'s native `IHarvestableDrops` (zero Harmony) across both server and client sides, surviving corpse chunk/world save-reload with merged multi-pull stacks!
- **31 Vanilla Creature Materials Across 9 Split VS `1.22.8` Adult Profiles:**
  - **Bears (`game:bear-*-adult-*`):** Thick Hide, Heavy Sinew, Ridge-Claw, Great Fang, Winter Tallow-Gland, Hearth Marrow, Apex Skull-Plate, Gold-Crown Pelt.
  - **Wolves & Hyenas (`wolf/hyena-*-adult-*`):** Packhunter Pelt, Sinew, Dewclaw, Alpha Fang, Howling Throat-Sac, Rib-Plate, Silver-Crown Mantle.
  - **Moose & Deer / Bighorn Sheep / Wild Boars:** Split per-family profiles (Cervids drop Antlers, Bighorns drop Spiral Horns, Boars drop War-Tusks & Bristle-Plates; zero baby matches).
  - **Temporal Horrors (Split Drifters/Shivers, Bowtorns, Hostile Locusts, Bells):** Accurate per-horror drops (only Bowtorns drop Bone-Bolts, only Locusts drop Sawblades, only Bells drop Resonators; friendly `locust-*-hacked` excluded!).
- **Upgradeable Weapons, Trophy Jewels & Armor Sets (`src/FangForgeGear.cs` + `src/FangForgeHarpoon.cs`):**
  - **Rank I → Rank IV Weapons** across 5 physical weapon classes: **Slash Falxes** (*Ursine Fang-Falx*, *Rust-Bane Horror Falx*), **Pierce Spears** (*Packhunter Fang-Spear*), **Blunt Great-Mauls** (*Ursine Bone-Crusher Maul*, *Monarch Antler Great-Hammer*, *Gearheart Impact Maul*), **Physical Hunter Bows** (*Monarch Antler-Longbow*, *Tusker Boar-Recurve*, *Clockwork Compound Bow* with live Rank arrow scaling!), and **Heavy Harpoon Guns** (*Iron* & *Steel* with **5 Barbed Bolt tiers** — Iron, Steel, Explosive Blast-Cap, Armor-Piercing Steel, Elder Chain — & Atlas Core two-way tug-of-war + aerial boarding strikes!) — all with durability-ratio preservation on craft, max-rank/full-socket protection, and **6 socketable Trophy Jewels**.
  - **5 Complete Armor Sets** (*Ursine Warplate*, *Canid Stalker Harness*, *Rust-Warden Clockwork Plate*, *Boar-Tusker Brigandine*, *Monarch Antler-Scout* — `Head / Body / Legs`) with live **2-Piece** & **3-Piece** set bonuses and **Lv 1 → Lv 5 Armor Sphere** upgrades.
  - **Hunter's Forge Upgrade Anvil, 3D Mounted Wall Plaques & Bearskin Hearth Rugs (`src/FangForgeTrophyLodge.cs`):** Forge Rank/Lv upgrades and Trophy Jewel sockets interactively on the **Hunter's Forge Upgrade Anvil** (`upgradeanvil`), mount any Crown-stamped trophy on a wall-mounted **Hunter's Wall Trophy Plaque** (`trophyplaque-*`, now rendering a wall-aligned **3D Crown Trophy Crest mesh** directly on the plaque while persisting exact Hunt Records across save/reload!), plus **Ursine Brown & Polar Bearskin Hearth Rugs**, **Armored Scale-Shingles**, glowing **Tallow-Kiln Lodge Hearthbricks**, and **Horned Trophy Chandeliers**.
  - **Kin & Craft Guild Economy (`config/villagertrades/`):** Zero-DLL villager professions (*Guild Hunter*, *Monster Blacksmith*, *Trophy Armorer*) automatically stock traps, bolas, bolts, ordnance, armor spheres, and trophy plaques whenever **Kin & Craft** is installed!

## Build & Pack Extension

```powershell
# Regenerate textures, icons & JSON assets
python tools/build_assets.py

# Compile the mod
dotnet build FangAndForgeMod.csproj -c Release
```

Want to plug your own creature mod into **Fang & Forge** with zero DLL dependency? Follow **[docs/specs/PLUGIN_API.md](docs/specs/PLUGIN_API.md)**.

## Direction & Tracking

- [North Star](docs/NORTH-STAR.md) — Vision, pillars, and milestones (`P01`–`P06`).
- [Player Directional Melee, Trauma & Field Medicine Design](docs/design/five-ws.md) — Five W's, [Gameplay UX](docs/design/gameplay.md), [Outcomes](docs/design/outcomes.md), [Technical Intricacies](docs/design/technical.md), [Game Impact](docs/design/impact.md), and [Scope Check](docs/design/scope-check.md).
- Work tracking lives on the repository's linked GitHub Project board (`.github/agent-board.json`).
