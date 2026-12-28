---
id: fangforge-index
title: Fang & Forge — Standalone Monster Hunter Core Architecture
category: spec
version: 1.0
status: Design Ready (VS 1.22+)
---

# Fang & Forge (`fangforge`) — Standalone Core Specification

> *A 100% standalone Monster Hunter-inspired carving, Crown-size trophy, branching weapon/armor forging, jewel socketing, and trophy-hall engine for Vintage Story `1.22+` — built to shine on vanilla wildlife and temporal horrors out of the box, and to serve as a zero-dependency plug-in platform for **[Aetherkin](https://github.com/KennyG1990/Aetherkin)** and third-party creature mods.*

---

## Specification Index

| Document | Scope | Key Counts |
|---|---|---|
| [INDEX.md](INDEX.md) *(this file)* | Core architecture, Pack Loader, Crown-Size & Part-Break engines, Upgrade/Set-Bonus runtimes, Kin & Craft hooks, milestones | 6 core systems · 6 milestones (`P01`–`P06`) |
| [PLUGIN_API.md](PLUGIN_API.md) | Exact JSON Pack schema (`assets/*/config/fangforge/packs/*.json`), `WatchedAttributes`, `ObjectCache` delegate registries & EventBus contract | 5 pack sections · 3 `ObjectCache` buses · 3 events |
| [COMBAT_MECHANICS.md](COMBAT_MECHANICS.md) | Targeted hit-zones (`head`/`wings`/`tail`/`carapace`/`limbs`/`core`), Slash/Blunt/Pierce matchups, Stagger/Topple/Aerial Grounding, Calm/Enraged/Exhausted/Limping states, weaknesses & Capture vs. Slay (unified with Fang & Forge's player melee & trauma design) | 6 hit-zones · 4 monster states · 5 affinities |
| [COMBAT_REWARDS_AND_MATERIALS.md](COMBAT_REWARDS_AND_MATERIALS.md) | Combat Action → Material Rewards: break-specific guaranteed drops, mid-fight Tail Severs, Elder multi-break caches, Clean-Carve vs. Heavy Fracture, Capture vs. Slay split, Hunt Grades & Guild Crates | Vanilla + Aetherkin break tables · `C`–`S+` Grades |
| [VANILLA_DROPS.md](VANILLA_DROPS.md) | Complete vanilla VS `1.22` creature drop rosters (Bears, Wolves & Hyenas, Great Ungulates, Temporal Horrors) | 4 creature groups · **31** distinct materials |
| [VANILLA_GEAR_AND_UPGRADES.md](VANILLA_GEAR_AND_UPGRADES.md) | Standalone vanilla-creature armor sets (Lv 1–5), branching Rank I–IV weapon lines, and slottable Trophy Jewels | 5 armor sets (15 pcs) · 11 weapons · 10 jewels |
| [VANILLA_BUILDING_AND_TROPHIES.md](VANILLA_BUILDING_AND_TROPHIES.md) | Universal Crown Trophy Plaques, Antler Chandeliers/Arches, Bearskin Hearth Rugs, Horror-Brass Ward Lanterns & Explosive Hunter Ordnance | 4 building suites · universal plaques · 2 ordnance charges |
| [../design/five-ws.md](../design/five-ws.md) | Player directional melee, timed parries, weapon reach/armor matrix, 4-state physical trauma & field medicine ([Gameplay](../design/gameplay.md), [Outcomes](../design/outcomes.md), [Technical](../design/technical.md), [Impact](../design/impact.md), [Scope Check](../design/scope-check.md)) | 4 directional arcs · 4 trauma states · `P06` roadmap |

---

## 1. Core Architectural Pillars

```mermaid
flowchart TD
    Packs["JSON Pack Loader\nassets/*/config/fangforge/packs/*.json\n(Vanilla Built-In + Aetherkin + 3rd-Party Mods)"]
    Packs --> Drops["Crown Harvest Engine\nEntityBehaviorCrownHarvest\n(IHarvestableDrops · Zero Harmony)"]
    Packs --> Weapons["Weapon & Socket Engine\nCollectibleBehaviorUpgradableWeapon\n+ BlockEntityUpgradeAnvil"]
    Packs --> Armor["Armor & Set-Bonus Engine\nItemUpgradableArmor (Lv 1-5)\n+ EntityBehaviorArmorSetBonus"]
    Packs --> Trophies["Trophy Hall & Ordnance Engine\nBlockEntityTrophyPlaque\n+ ItemHunterBomb (Blast/Flash)"]

    Drops -->|"fangforge:crown-carve\nfangforge:crown-record"| Bus["Zero-DLL Runtime Bus\napi.ObjectCache + api.Event"]
    Weapons <-->|"fangforge.weaponTraits"| Bus
    Armor <-->|"fangforge.armorBonuses"| Bus
    Bus -.->|"Optional Zero-DLL Link"| Society["Kin & Craft Villagers\n(trophyhunter / blacksmith / armorer)"]
```

### Zero-Harmony & Zero-Hard-Dependency Guarantees
1. **100% Standalone on Vanilla VS `1.22`:** `modinfo.json` depends ONLY on `"game": "1.22.0"`. Every mechanic works out of the box on vanilla Bears, Wolves, Hyenas, Moose, Elk, Bighorn Sheep, Wild Boars, Drifters, Shivers, Bowtorns, Locusts, and Bells.
2. **Native `IHarvestableDrops` Injection:** `EntityBehaviorCrownHarvest` implements Vintage Story's native `IHarvestableDrops` interface (or augments `EntityBehaviorHarvestable` via server-side drop hooks), injecting rich anatomical creature materials directly into the vanilla knife-carving workflow — zero Harmony patches required.
3. **Zero-DLL Mod Interoperability:** External creature mods (such as **Aetherkin**) never reference `FangAndForge.dll`, and **Fang & Forge** never references `Aetherkin.dll`. All content packs load declaratively from `assets/<modid>/config/fangforge/packs/*.json`, with optional custom C# callbacks registered into `api.ObjectCache`.

---

## 2. Dynamic Crown-Size Engine (Vanilla + Modded Unified)

To bring Monster Hunter's signature **Miniature Gold Crown**, **Silver Crown**, and **Gold Crown** thrill to *every* creature in Vintage Story, `EntityBehaviorCrownHarvest` resolves live entity scale through a strict 4-step priority cascade:

1. **Modded Dynamic Growth (`aetherScale`):** If the entity carries `WatchedAttributes["aetherScale"]` (e.g., Aetherkin's `EntityBehaviorAetherGrowth`, including Indeterminate Mountain-Coilers up to `6.5×`), Fang & Forge reads `aetherScale`, `aetherBaseScale`, and the pack's `indeterminate` flag directly — never overwriting the creature mod's visual size!
2. **Vanilla Genetic Scale (`fangforgeScale`):** For vanilla VS creatures matching any loaded drop pack (Bears, Wolves, Moose, Shivers, etc.), Fang & Forge rolls a natural, persisted genetic size variance on first server spawn (`0.84× – 1.24×`, power-law weighted so rare `≥ 1.18×` Gold Crown monarchs and `≤ 0.87×` Miniature Crowns feel genuinely thrilling!) and applies `Properties.Client.Size` + proportional MaxHealth scaling (`0.85 + 0.30 × scale`).
3. **Vanilla Weight Fallback (`animalWeight`):** If an entity has vanilla `animalWeight` (`0.0–1.0`) without `fangforgeScale`, weight contributes `+0%` to `+25%` harvest yield cleanly.
4. **Static Size Fallback:** Defaults to `1.0×` (`Mature`).

### Unified Crown Tiers & Multipliers

| Crown Tier | Determinate Scale Ratio (`norm = (s - min) / (max - min)`) | Indeterminate Scale (`indeterminate: true`) | Yield Mult | Rare / Gem Roll Mult | Trophy Plaque Stamp |
|---|---|---|---|---|---|
| **Miniature Gold Crown** | `norm ≤ 0.06` (`≤ min + 3%`) | `s ≤ minSpawnScale + 0.04` | `0.85×` | `1.10×` | `mini` (Gold Mini Crown) |
| **Small / Young** | `0.06 < norm ≤ 0.30` | `s < 1.25` | `1.00×` | `1.00×` | *(Standard)* |
| **Mature / Prime** | `0.30 < norm ≤ 0.78` | `1.25 ≤ s < 1.80` | `1.25×` | `1.35×` | *(Standard)* |
| **Silver Crown (Elder)** | `0.78 < norm < 0.94` | `1.80 ≤ s < 2.80` *(or `3.60–4.19` Colossus)* | `1.55×` | `1.85×` | `silver` (Silver Crown) |
| **Gold Crown / Ancient** | `norm ≥ 0.94` | `s ≥ 2.80` *(or `≥ 4.20` Colossus)* | `2.00×` | `2.60×` | `gold` / `ancient` (Gold Crown) |

---

## 3. Part-Break, Knife-Tier & Ethical Stewardship Rules

- **Targeted Hit-Zones & Combat Part-Break (`EntityBehaviorMonsterCombat`):** Rather than a single boolean hit flag, Fang & Forge resolves exact struck zones (`head`, `wings`, `tail`, `carapace`, `limbs`, `core`) using zero-Harmony local-space `HitPosition` geometry — triggering Slash Tail Severs (dropping carvable severed tails mid-fight!), Blunt Armor Cracks, Limb Topples, Aerial Wing-Grounding, and Elder Multi-Break Bonus Caches (while setting `fangforgePartBreak = true` + `fangforgeBreaks[]` cleanly for simple pack compatibility). See [COMBAT_MECHANICS.md](COMBAT_MECHANICS.md) and [COMBAT_REWARDS_AND_MATERIALS.md](COMBAT_REWARDS_AND_MATERIALS.md) for full details.
- **Carving Knife Tier:** Copper/Bronze knives carve standard tables; **Iron / Meteoric Iron** knives grant `+12%` rare roll chance; **Steel** knives grant `+22%` rare roll chance (and `+15%` bonus on hard-shelled Horrors and Crown Plates).
- **Domesticated / Bonded Safeguard:** Entities marked with `WatchedAttributes["aetherOwnerUid"]` (non-empty) OR vanilla high-generation livestock (`generation >= 3` when configured with `suppressCrownOnDomesticated: true`) yield Common/Uncommon parts only and **never** drop Crown-Ancient trophies or Gold Crown records — keeping Crown hunting out in the wild frontier.

---

## 4. Upgrade, Socket & Armor Set Engines

1. **4-Rank Branching Weapon Engine (`CollectibleBehaviorUpgradableWeapon`):**
   - Tracks `fangforgeRank` (`1–4`), `fangforgeSockets` (`1–3` slots by Rank, with Major sockets at Rank III–IV), and `fangforgeForgedBy` on `ItemStack.Attributes`.
   - Supports both **3×3 Grid Upgrades** (preserving existing sockets & restoring durability) and the world-placed **`BlockEntityUpgradeAnvil`** (visual weapon placement + non-destructive jewel slotting/extraction with a chisel).
2. **Lv 1–5 Armor Upgrade & Set-Bonus Engine (`ItemUpgradableArmor` + `EntityBehaviorArmorSetBonus`):**
   - Armor Spheres (`fangforge:armorsphere-bone`, `fangforge:armorsphere-marrow`, `fangforge:armorsphere-crown`, plus modded spheres like Aetherkin's Quartz/Marrow/Heartstone spheres) upgrade ANY registered Fang & Forge armor piece from **Lv 1 → Lv 5**, keeping early-game favorites endgame-viable.
   - `EntityBehaviorArmorSetBonus` listens to player armor slot changes (`SlotModified`, zero per-frame polling) and applies 2-piece & 3-piece stat modifiers (`walkspeed`, `hungerrate`, `healingeffectivness`, warmth, fall/fire/cold/horror protection) plus optional custom callbacks from `api.ObjectCache["fangforge.armorBonuses"]`.

---

## 5. Kin & Craft + Society Sim Integration (Optional Zero-DLL)

When **Kin & Craft (`villagersample`)** is installed alongside **Fang & Forge**, `assets/fangforge/config/villagerlink.json` and `assets/fangforge/config/villagertrades/` activate cleanly with zero compile-time coupling (and respect `api.ObjectCache["villagers.off"]` if an admin disables `fangforge`):

| Villager Role | Integration Behavior |
|---|---|
| **Trophy Hunter (`trophyhunter`, new optional profession)** | Crafts Hunting Knives, Trophy Plaques, and Bone Armor Spheres; tracks `fangforge:crown-record` events to post **Crown Hunt Bounties** and gossip about local Gold Crown bears, moose, or Aetherkin dragons. |
| **Blacksmith (`blacksmith`)** | Learns Fang & Forge Rank I–II metal-bonded beast weapons via `TradeShelf` and buys excess `bear-ridgeclaw`, `ungulate-ironhoof`, and `horror-carapace`. |
| **Armorer / Tailor (`armorer` / `tailor`)** | Buys cured `bear-thickhide`, `canid-pelt`, and `ungulate-primehide` to stock *Packhunter Pelt* and *Boartusk Brigandine* armor pieces for village defense. |

---

## 6. Milestone Delivery Plan (Aligned to `NORTH-STAR.md`)

| Milestone | Scope | Verification Gate |
|---|---|---|
| **P01 — Spec & Core Engine** | 5-file core spec, JSON Pack Loader (`config/fangforge/packs/*.json`), `EntityBehaviorCrownHarvest` (`IHarvestableDrops`), Crown-Size & Part-Break engine, `ObjectCache` / EventBus contracts | Unit & runtime load verification: built-in vanilla pack + dummy external pack load with zero errors or Harmony patches. |
| **P02 — Vanilla Vertical Slice** | Live vanilla Bear/Wolf/Ungulate/Horror drops, live knife carving, first branching weapons (*Ursine Rend-Falx*, *Wolf-Fang Spear*), first armor set (*Ursine Warplate* Lv 1–5 + 2pc/3pc), first *Trophy Plaque* | Verified live standalone AND co-enabled with Aetherkin in VS `1.22.7`. |
| **P03 — Full Gear & Socket Jewels** | All 5 vanilla armor sets, all 11 vanilla weapon lines (Ranks I–IV), all 10 Trophy Jewels, `BlockEntityUpgradeAnvil`, plus full Aetherkin Pack hookup | Upgrading Rank I → IV & Lv 1 → 5 preserves sockets/durability across both vanilla and Aetherkin gear. |
| **P04 — Trophy Halls & Architecture** | Antler Chandeliers/Arches, Bearskin Hearth Rugs, Horror-Brass Ward Lanterns, full multi-species Crown Plaque rendering | Plaques persist & render live Crown records across save/reload for both vanilla and Aetherkin trophies. |
| **P05 — Hunter Ordnance & Kin & Craft** | Expanded Monster Hunter-style physical traps/explosive ordnance (zero player magic) and Kin & Craft `trophyhunter` village economy | Blast barrels, flash-charges & traps work reliably across vanilla and modded creatures; villagers log and gossip about Gold Crown trophies. |
| **P06 — Player Melee, Parries, Trauma & Field Medicine** | Phase 0 hooks/AI-interrupt spikes, multi-sample directional swing capsules feeding `ResolveHitZone`, timed parries, armor deflection matrix, 4-state trauma (`Bleed`/`Fracture`/`Concussion`/`Sepsis`) & field medicine | 500-bout arena soak, trauma save/reopen & clean uninstall stat reset pass with zero animation locks or errors. |
