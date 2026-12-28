---
id: fangforge-combat-rewards
title: Fang & Forge — Combat Action to Material Reward Loops & Pack Schema
category: spec
version: 1.0
status: Design Ready (VS 1.22+)
---

# Combat Action → Crafting Material Reward Loops

> *How you hunt directly determines what you forge: every part break, tail sever, clean pierce kill, blunt armor crack, Elder multi-break, and live capture feeds specific crafting materials into your weapon, armor, and trophy hall progression.*

---

## 1. Break-Specific Guaranteed Rewards Matrix

Breaking a creature's hit-zone (`EntityBehaviorMonsterCombat`) immediately unlocks a **guaranteed bonus roll** (independent of standard carve pulls!). For **`tail` severs**, the severed drop spawns **immediately on the ground mid-fight** with a faint beacon sparkle so hunters can claim it even if a dragon flees!

### A. Standalone Vanilla Vintage Story Creatures (`fangforge:*`)

| Family | `head` Break (Horn / Skull / Fang) | `tail` Sever *(Slash Only)* | `carapace` / Back Crack | `limbs` Break (Claw / Hoof) | `core` Critical Break |
|---|---|---|---|---|---|
| **Bears (`bear-*`)** | `1× bear-skullplate` (`100%` Grizzly/Polar; `65%` others) + `1× bear-fang` | *(No severable tail)* | `2× bear-thickhide` + `1× bear-marrow` | `2× bear-ridgeclaw` | `1× bear-tallowgland` (`100%`) |
| **Wolves & Hyenas (`wolf-*`, `hyena-*`)** | `2× canid-alphafang` | `1× canid-pelt` (`+35%` `canid-alphamantle` on Silver+ Crown) | `1× canid-ribplate` | `2× canid-dewclaw` | `1× canid-howlsac` (`100%`) |
| **Elk & Moose (`deer-elk-*`, `deer-moose-*`)** | **`1× ungulate-crownantler`** (`100%` stamped Trophy!) | *(Short tail — bonus `ungulate-primehide`)* | `2× ungulate-marrow` | `2× ungulate-ironhoof` | `1× ungulate-monarchheart` (`+25%` Gold Crown roll) |
| **Bighorn & Boar (`sheep-bighorn-*`, `pig-wild-*`)** | Bighorn: **`1× ungulate-ramhorn`** (`100%`) · Boar: **`2× ungulate-boartusk`** (`100%`) | *(Non-severable)* | Boar: **`1× ungulate-bristleplate`** (`100%`) · Bighorn: `1× ungulate-marrow` | `2× ungulate-ironhoof` | `1× ungulate-marrow` (`+20%` Monarch Heart on Gold Crown) |
| **Temporal Horrors (`drifter`, `shiver`, `bowtorn`, `locust`, `bell`)** | Bell: `1× horror-resonator` · Locust: **`1× horror-sawblade`** (`100%`) · Bowtorn: `2× horror-bonebolt` | *(Non-severable)* | `2× horror-carapace` (`+1` `horror-ichor` on Tainted+) | `2× horror-sinew` / `horror-bonebolt` | **`1× horror-gearheart`** (`100%` on Nightmare / Bell!) |

### B. Aetherkin Expansion Pack Creatures (`aetherkin:*`)

| Lineage | `head` Break | `tail` Sever *(Slash Only)* | `wings` / Fins Shred | `carapace` Crack | `limbs` / Claws Shatter | `core` Critical Break |
|---|---|---|---|---|---|---|
| **Sovereign Wyrm (`sovereignwyrm`)** | **`1× wyrm-antlercrown`** (`100%` stamped Trophy!) | **`1× wyrm-jadeplate`** + `2× lung-jadescale` *(drops mid-fight!)* | `2× lung-stormfin` + `1× lung-skyplate` | `2× wyrm-jadeplate` (`+25%` `wyrm-coiler-mantle`) | `2× lung-whisker` + `1× lung-ceruleanmane` | **`1× wyrm-skygem`** (`+30%` `wyrm-stormheart` on Ancient!) |
| **Aurelung (`aurelung`)** | `2× lung-whisker` + `1× lung-ceruleanmane` | `1× lung-stormfin` + `2× lung-jadescale` | `2× lung-stormfin` | `1× lung-skyplate` | `2× lung-jadescale` | `1× lung-airbladder` (`+25%` `lung-galegem` on Elder) |
| **Prism Wyvern (`prismwyvern`)** | **`1× prism-cresthorn`** (`100%` Trophy!) | `2× prism-shardscale` + `1× prism-marrow` | **`2× prism-wingblade`** (`100%`) | `2× prism-carapace` (`+20%` `prism-mantle`) | `2× prism-talonglass` | **`1× prism-lens`** (`100%`) |
| **Galewing Manta (`galewingmanta`)** | `2× manta-finspur` | **`1× manta-ribbon`** (`100%` Trophy!) | `2× manta-membrane` (`+20%` `manta-velum`) | `2× manta-cartilage` | *(Fin-tips count as `wings`)* | **`1× manta-ozonesac`** (`100%`) |
| **Lumenmoth (`lumenmoth`)** | **`1× moth-antennae`** (`100%` Trophy!) | *(Non-severable)* | `3× moth-wingscale` + `2× moth-pollen` | `2× moth-chitin` | `2× moth-silk` | **`1× moth-nectargland`** (`100%`) |
| **Chronofox (`chronofox`)** | `2× fox-fang` | **`1× fox-tailplume`** (`100%`!) | *(Non-winged)* | `1× fox-pelt` | `2× fox-dewclaw` | **`1× fox-chronogland`** (`100%`) |
| **Kiln Drake (`kilndrake`)** | `2× kiln-obsidianfang` (`100%` Trophy!) | `1× kiln-basaltplate` + `1× kiln-embercoal` | *(Non-winged)* | `2× kiln-basaltplate` + `1× kiln-marrow` | `2× kiln-slagclaw` | **`1× kiln-throatsac`** (`+25%` `kiln-hearthruby` on Elder) |
| **Tidehound (`tidehound`)** | `2× tide-fang` + `1× tide-coralfrill` | `1× tide-crestfin` (`60%`; `100%` Silver+ Crown) | *(Dorsal fin = `carapace`)* | `1× tide-pelt` + `1× tide-coralfrill` | `2× tide-dewclaw` | `1× tide-filtergill` + `1× tide-oilgland` |
| **Mossback (`mossback`)** | `2× moss-sporecap` | *(Non-severable)* | *(Non-winged)* | **`2× moss-carapace`** + `1× moss-rootplate` | `2× moss-bogclaw` + `1× moss-ambersap` | **`1× moss-heartwood`** (`+35%` on Elder!) |

### C. Elder & Indeterminate Multi-Break Bonuses (Colossal Draconids & Multi-Legged Elders)

When hunting **Indeterminate Elders** (`aurelung ≥ 1.8×`, `prismwyvern ≥ 1.8×`, `kilndrake ≥ 1.8×`, `mossback ≥ 1.8×`, and `sovereignwyrm` `Great Elder Wyrm ≥ 2.8×` / `Ancient Mountain-Coiler ≥ 4.2×`), breaking **multiple distinct parts** in a single hunt triggers tiered **Elder Break Caches** on top of base carves:

| Elder Growth Tier | `2` Distinct Parts Broken | `3+` Distinct Parts Broken (Full Master Break!) |
|---|---|---|
| **Elder Indeterminate (`1.80× – 2.79×`)** *(Aurelung, Prism Wyvern, Kiln Drake, Mossback)* | `+1` guaranteed family **Rare Organ / Marrow** (`prism-marrow`, `kiln-marrow`, `moss-rootplate`, `lung-skyplate`) | `+1` guaranteed family **Mantle / Gem** roll (`+45%` boost) + `1× armorsphere-marrow` |
| **Great Elder Wyrm (`2.80× – 4.19×`)** *(`sovereignwyrm` / colossal `aurelung`)* | Guaranteed `1× wyrm-antlercrown` + `2× wyrm-jadeplate` | Guaranteed `1× wyrm-skygem` + `+30%` bonus `wyrm-coiler-mantle` + `1× armorsphere-crown` |
| **Ancient Mountain-Coiler (`≥ 4.20×`)** *(`sovereignwyrm` apex colossus)* | Guaranteed `1× wyrm-antlercrown` + `1× wyrm-skygem` | Guaranteed `1× wyrm-coiler-mantle` + **`+40%` bonus `wyrm-stormheart`** + **Ancient Crown Guild Crate** |

---

## 2. Kill-Quality & Clean-Carve Modifiers

`EntityBehaviorMonsterCombat` tracks normalized damage proportions dealt to a creature (`fangforgeDmgSlash`, `fangforgeDmgBlunt`, `fangforgeDmgPierce`, `fangforgeDmgFire`, `fangforgeOverkillPct`) so your choice of weapon shapes your loot yield meaningfully:

| Kill Quality Tag | Trigger Condition | Material Yield Modifiers | Strategic Hunter Use Case |
|---|---|---|---|
| **Clean Carve** | `≥ 60%` Pierce or Slash damage, `< 15%` Fire/Explosive, overkill `< 30%` MaxHP | **`+30%` Pelts, Silk, Membranes, Glands & Organs** (`fox-pelt`, `moth-silk`, `bear-tallowgland`, `moth-nectargland`, `tide-oilgland`) | Use Bows, Spears, or Falx when farming delicate armor hides & alchemy organs! |
| **Heavy Fracture** | `≥ 55%` Blunt (`Warhammer`/`Mace`) damage & `≥ 1` Part Break | **`+35%` Horns, Antlers, Skull-Plates, Marrow & Carapace** (`bear-skullplate`, `ungulate-ramhorn`, `kiln-marrow`, `prism-marrow`, `moss-carapace`) | Bring a Warhammer/Maul when forging heavy plate armor or collecting Armor Sphere marrow! |
| **Temporal Purge** | Final blow dealt by Temporal / Rust-Bane weapon or Ward Bell on Horrors | **`+30%` Resonators, Gear-Hearts & Core-Gems** (`horror-resonator`, `horror-gearheart`, `horror-coregem`) | Rewards crafting *Rust-Bane* / *Chrono-Edge* weapons specifically for deep-cave expeditions |
| **Scorched / Crushed Penalty** | `> 50%` Fire/Explosive damage OR `> 100%` MaxHP overkill blast | `-40%` Pelts, Silk & delicate Membranes (`+15%` brittle `kiln-embercoal` / `horror-carapace`) | Prevents bomb-cheesing rare silk/pelt drops; preserves authentic hunting craft |

---

## 3. Capture vs. Slay Reward Split

Neither hunting style strictly obsoletes the other — hunters choose **Capture** or **Slay** based on the exact material they need next:

| Material Category | **Slay + Full Knife Carve** | **Subdue / Capture** (`≤ 20%` HP) |
|---|---|---|
| **Common Hides, Pelts, Silk & Membranes** | `1.00×` *(affected by Scorched penalty)* | **`1.45×`** *(guaranteed pristine, zero Scorch penalty!)* |
| **Rare Organs, Glands, Sacs & Eye-Lenses** | `1.00×` | **`1.65×`** *(intact biological harvest — best path for `fox-chronogland`, `moth-nectargland`, `prism-lens`, `bear-tallowgland`, `canid-howlsac`!)* |
| **Mantles, Pearls & Gems** | `1.00×` *(+Knife tier bonus)* | **`1.25×`** *(higher chance on living intact gems)* |
| **Bones, Marrow, Heavy Plates & Carapace Slabs** | **`1.40×`** *(carve-exclusive high yield)* | `0.40×` *(minimal skeletal yield from live capture)* |
| **Severable Tails (`tail` break)** | `100%` if severed during combat + carve bonus | `100%` if severed *before* capturing! |
| **Wall Trophy Skulls & Crown Antlers** | **`100%` eligible** *(stamps Gold/Silver Trophy Plaque!)* | `0%` on Skulls (`bear-skullplate` requires Slay); Antlers/Plumes `50%` shed |

---

## 4. Hunt Grade, Bonus Crates & Kin & Craft Guild Bounties

Every completed adult hunt computes a transparent **Hunt Grade** (`C` → `S+ Crown`), published in `fangforge:crown-carve` / `fangforge:crown-capture`:

| Scoring Factor | Points | Notes |
|---|---|---|
| Base Adult Hunt Completed | `+30` | Scales cleanly for solo or co-op hunters |
| Each Distinct Part Broken | `+20` *(up to `+80`)* | Rewards tactical targeting (`head`, `tail`, `wings`, `carapace`, `limbs`, `core`) |
| Clean Carve / Heavy Fracture / Capture Match | `+15` | Rewards clean technique without explosive overkill |
| Zero Hunter Deaths During Fight | `+15` | Clean execution bonus |
| Crown Tier Bonus | `+15` (Mini) · `+20` (Silver) · `+35` (Gold) · `+50` (Ancient) | Celebrates hunting rare frontier giants |

### Grade Thresholds & Kin & Craft Hunter Guild Payoffs
- **`B` (`50–74`):** Standard carve/capture yields.
- **`A` (`75–99`):** `+1` bonus Common/Uncommon material + `1× fangforge:armorsphere-bone` (on mature+ hunts).
- **`S` (`100–129`):** `+1` bonus Rare/Marrow roll + `1× fangforge:armorsphere-marrow` (or `aetherkin:armorsphere-quartz`) + **Hunter Guild Bounty Credit**.
- **`S+ Crown` (`≥ 130`):** Guaranteed Crown Trophy stamp + **Guild Reward Crate** (`fangforge:crate-bounty-crown`) turn-in at any Kin & Craft `trophyhunter` villager (yielding Armor Spheres, `1` random Tier 1–2 Trophy/Resonance Jewel, botanical oils, or a Temporal Gear + permanent village gossip entry!).

---

## 5. Pack JSON Schema Extensions (`config/fangforge/packs/*.json`)

All combat hit-zones, part breaks, monster states, elemental weaknesses, and capture tables plug directly into existing `dropProfiles[]` in [PLUGIN_API.md](PLUGIN_API.md) with **100% backward compatibility** (if a pack omits `combatProfile`, Fang & Forge falls back to simple single-flag `fangforgePartBreak`):

```json
{
  "entityPatterns": ["aetherkin:kilndrake"],
  "family": "aetherkin:pyroclastic-draconidae",
  "combatProfile": {
    "baseLengthBlocks": 2.5,
    "hasWings": false,
    "hasTail": true,
    "capturable": true,
    "captureTools": ["fangforge:trap-pitnet", "aetherkin:resonanceprism-brass"],
    "enrageThresholdPct": 0.30,
    "enrageDurationSec": 35,
    "exhaustDurationSec": 25,
    "limpHpPct": 0.20,
    "weaknesses": {
      "pyroclastic": 0.40,
      "tidal": 1.60,
      "temporal": 1.10,
      "zephyr": 1.15,
      "blunt": 1.35
    },
    "hitZones": {
      "head": { "breakPct": 0.28, "slash": 0.95, "blunt": 1.45, "pierce": 1.15, "breakDrops": [{ "code": "aetherkin:kiln-obsidianfang", "qtyMin": 2, "qtyMax": 2, "chance": 1.0, "stampTrophyRecord": true }] },
      "tail": { "breakPct": 0.26, "severable": true, "slash": 1.60, "blunt": 0.55, "pierce": 0.85, "breakDrops": [{ "code": "aetherkin:kiln-basaltplate", "qtyMin": 1, "qtyMax": 1, "chance": 1.0 }, { "code": "aetherkin:kiln-embercoal", "qtyMin": 1, "qtyMax": 1, "chance": 1.0 }] },
      "carapace": { "breakPct": 0.30, "slash": 0.70, "crackedSlash": 1.20, "blunt": 1.55, "pierce": 0.90, "breakDrops": [{ "code": "aetherkin:kiln-basaltplate", "qtyMin": 2, "qtyMax": 2, "chance": 1.0 }, { "code": "aetherkin:kiln-marrow", "qtyMin": 1, "qtyMax": 1, "chance": 1.0 }] },
      "limbs": { "breakPct": 0.22, "toppleOnBreak": true, "slash": 1.05, "blunt": 1.30, "pierce": 1.00, "breakDrops": [{ "code": "aetherkin:kiln-slagclaw", "qtyMin": 2, "qtyMax": 2, "chance": 1.0 }] },
      "core": { "breakPct": 0.20, "exposedWhen": ["enraged", "toppled", "carapaceBroken"], "slash": 1.25, "blunt": 1.20, "pierce": 1.50, "breakDrops": [{ "code": "aetherkin:kiln-throatsac", "qtyMin": 1, "qtyMax": 1, "chance": 1.0 }] }
    },
    "elderBreakBonuses": [
      { "minScale": 1.80, "minBreaks": 2, "drops": [{ "code": "aetherkin:kiln-marrow", "qtyMin": 1, "qtyMax": 1, "chance": 1.0 }] },
      { "minScale": 1.80, "minBreaks": 3, "drops": [{ "code": "aetherkin:kiln-hearthruby", "qtyMin": 1, "qtyMax": 1, "chance": 0.65 }, { "code": "fangforge:armorsphere-marrow", "qtyMin": 1, "qtyMax": 1, "chance": 1.0 }] }
    ],
    "captureDrops": [
      { "code": "aetherkin:kiln-cinderscale", "qtyMin": 3, "qtyMax": 5, "chance": 1.0 },
      { "code": "aetherkin:kiln-throatsac", "qtyMin": 1, "qtyMax": 1, "chance": 0.70 },
      { "code": "aetherkin:kiln-hearthruby", "qtyMin": 1, "qtyMax": 1, "chance": 0.25, "minCrown": "silver" }
    ]
  }
}
```

### Additional EventBus & `WatchedAttributes` Keys
- **`WatchedAttributes` on Living Creatures:** `fangforgeState` (`"calm"|"enraged"|"exhausted"|"limping"`), `fangforgeBreaks` (`string[]`, e.g. `["head","tail","limbs"]`), `fangforgeToppledUntil` (`double`), `fangforgeGroundedUntil` (`double`), `fangforgeCaptureReady` (`bool`).
- **New Event:** `fangforge:crown-capture` (payload mirrors `fangforge:crown-carve` plus `huntGrade`, `breaksCount`, `captureTool`, `droppedCodes`) — consumed by Kin & Craft Hunter Guild bounties and Aetherkin stewardship telemetry with zero hard DLL coupling.
