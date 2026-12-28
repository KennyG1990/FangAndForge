---
id: fangforge-vanilla-gear
title: Vanilla-Creature Armor Sets, Branching Weapons & Trophy Jewels
category: spec
version: 1.0
status: Design Ready (VS 1.22+)
---

# Vanilla-Creature Armor Sets, Branching Weapons & Trophy Jewels

> *100% standalone Monster Hunter crafting progression built directly on vanilla Vintage Story `1.22` wildlife and temporal horrors — featuring **5 full 3-piece armor sets (15 pieces)** with Lv 1–5 Armor Sphere upgrades, **11 branching weapon lines (Ranks I–IV)** across all 6 combat classes, and **10 slottable Trophy Jewels**.*

---

## 1. Standalone Vanilla Armor Sets (5 Complete 3-Piece Sets)

All 5 sets run on `ItemUpgradableArmor` + `EntityBehaviorArmorSetBonus` (`"fangforge-armorset"`). Base stats below are **Lv 1**; every piece upgrades to **Lv 5** using universal Fang & Forge Armor Spheres (`fangforge:armorsphere-bone`, `armorsphere-marrow`, `armorsphere-crown`).

| Set Code (`armor-{slot}-{set}`) | Display Name | Source Group | Weight / Tier | Rel. Prot. | Flat DR | Piece Durability (H / B / L) | Walk Speed | Hunger Rate | Heal Penalty | 3pc Winter Warmth |
|---|---|---|---|---|---|---|---|---|---|---|
| `packhunter` | **Packhunter Pelt** | Wolves & Hyenas | Light · **Tier 2** | `68%` | `0.55` | `540 / 700 / 580` | **`+7%`** | `-4%` | `-4%` | `+7.5 °C` |
| `bighorn` | **Bighorn Vanguard** | Bighorn & Elk/Moose | Medium · **Tier 3** | `78%` | `0.95` | `860 / 1120 / 920` | `+2%` | `+4%` | `-8%` | `+7.0 °C` |
| `boartusk` | **Boartusk Brigandine** | Wild Boars | Med-Heavy · **Tier 3** | `82%` | `1.15` | `980 / 1280 / 1050` | `-4%` | `+8%` | `-12%` | `+5.5 °C` |
| `ursine` | **Ursine Warplate** | Bears (Grizzly/Polar) | Heavy · **Tier 4** | `91%` | `1.80` | `1450 / 1900 / 1550` | `-7%` | `+12%` | `-14%` | **`+12.0 °C`** *(Arctic)* |
| `rustbane` | **Rust-Bane Horror Mail** | Temporal Horrors | Heavy · **Tier 4** | `89%` | `1.65` | `1300 / 1720 / 1400` | `-4%` | `+10%` | `-12%` | `+5.0 °C` |

### Recipes & 2-Piece / 3-Piece Set Bonuses

#### 1. Packhunter Pelt (`fangforge:armor-{head,body,legs}-packhunter`) — *Swift Frontier Tracker*
- **Head (Wolf Hood):** `2× canid-pelt` + `2× canid-alphafang` + `2× canid-packsinew`
- **Body (Stalker Coat):** `4× canid-pelt` + `1× canid-ribplate` + `1× canid-alphamantle` + `2× game:leather-normal-*`
- **Legs (Runner Breeches):** `2× canid-pelt` + `2× canid-dewclaw` + `2× canid-packsinew`
- **2-Piece Bonus (*Pack Sprint*):** `+7%` walk/sprint speed and `-25%` sprint hunger drain; silent approach reduces wild animal flee distance by `25%`.
- **3-Piece Bonus (*Blood-Scent Stalker*):** `+15%` melee/spear damage against wounded creatures (`< 60%` HP) and `+15%` knife-carving speed.

#### 2. Bighorn Vanguard (`fangforge:armor-{head,body,legs}-bighorn`) — *Highland Archer & Climber*
- **Head (Ram-Horn Helm):** `2× ungulate-primehide` + `1× ungulate-ramhorn` + `2× game:ingot-tinbronze`
- **Body (Vanguard Cuirass):** `4× ungulate-primehide` + `2× ungulate-marrow` + `1× ungulate-crownantler` + `2× game:chain-iron`
- **Legs (Iron-Hoof Greaves):** `3× ungulate-primehide` + `3× ungulate-ironhoof` + `2× game:leather-normal-*`
- **2-Piece Bonus (*Mountain Footing*):** `-50%` fall damage and `-45%` incoming knockback on steep slopes.
- **3-Piece Bonus (*Highland Draw*):** `+18%` bow draw speed, `+12%` ranged damage, and `-20%` arrow scatter while moving.

#### 3. Boartusk Brigandine (`fangforge:armor-{head,body,legs}-boartusk`) — *Brush-Breaker Brawler*
- **Head (Tusked Cap):** `2× ungulate-primehide` + `2× ungulate-boartusk` + `1× ungulate-bristleplate`
- **Body (Bristle Brigandine):** `3× ungulate-bristleplate` + `3× ungulate-primehide` + `2× game:plate-iron`
- **Legs (Thick-Hide Greaves):** `2× ungulate-bristleplate` + `2× ungulate-ironhoof` + `2× ungulate-primehide`
- **2-Piece Bonus (*Thick-Skinned Charge*):** Immunity to thorny bush slow/damage; `+15%` blunt weapon & shield-bash Part-Break rate.
- **3-Piece Bonus (*Tusker's Momentum*):** Sprinting into a melee strike deals `+25%` first-hit bonus damage (`6s` cooldown) and shrugs off minor stagger.

#### 4. Ursine Warplate (`fangforge:armor-{head,body,legs}-ursine`) — *Arctic Apex Juggernaut*
- **Head (Skull-Plate Greathelm):** `3× bear-thickhide` + `1× bear-skullplate` + `2× bear-fang` + `2× game:plate-iron`
- **Body (Monarch Fur-Plate):** `5× bear-thickhide` + `2× bear-tallowgland` + `1× bear-crownpelt` + `3× game:plate-iron`
- **Legs (Claw-Studded Greaves):** `3× bear-thickhide` + `2× bear-ridgeclaw` + `2× bear-marrow` + `2× game:plate-iron`
- **2-Piece Bonus (*Polar Endurance*):** `+12.0 °C` arctic warmth (impervious to winter frostbite), `-55%` knockback, and `+15%` food satiety from cooked meat.
- **3-Piece Bonus (*Unbroken Grizzly*):** Taking a heavy hit grants `4s` of *Bear Grit* (`-20%` subsequent damage & `+15%` melee counter-strike power); `15%` chance armor takes `0` durability damage.

#### 5. Rust-Bane Horror Mail (`fangforge:armor-{head,body,legs}-rustbane`) — *Deep-Cavern Temporal Slayer*
- **Head (Resonator Visor):** `3× horror-carapace` + `1× horror-resonator` + `2× horror-sinew` + `2× game:chain-steel`
- **Body (Gear-Heart Mail):** `5× horror-carapace` + `2× horror-ichor` + `1× horror-gearheart` + `3× game:chain-steel`
- **Legs (Clockwork Chausses):** `3× horror-carapace` + `2× horror-bonebolt` + `1× horror-sawblade` + `2× game:chain-steel`
- **2-Piece Bonus (*Rust-Tempered Ward*):** `-35%` incoming damage from Drifters, Shivers, Bowtorns, Locusts, and Bells; `-50%` ambient temporal stability drain in deep caves.
- **3-Piece Bonus (*Bell-Breaker's Calm*):** Immune to Bowtorn bleeding/pin stagger; killing any Temporal Horror restores `+3%` temporal stability and emits a `10s` faint brass-gold ward pulse (`HSV level 8`).

### Standalone Armor Spheres (`assets/fangforge/itemtypes/armorsphere.json`)

| Item Code | Display Name | Recipe | Upgrades |
|---|---|---|---|
| `fangforge:armorsphere-bone` | **Bone-Bound Armor Sphere** | `2× game:bone` + `2× fangforge:ungulate-ironhoof` + `1× game:fat` | **Lv 1 → Lv 2** & **Lv 2 → Lv 3** |
| `fangforge:armorsphere-marrow` | **Tempered Marrow Sphere** | `1× armorsphere-bone` + `2× bear-marrow` OR `ungulate-marrow` + `1× game:ingot-iron` | **Lv 3 → Lv 4** |
| `fangforge:armorsphere-crown` | **Crown-Heart Armor Sphere** | `1× armorsphere-marrow` + `1× bear-crownpelt` OR `ungulate-monarchheart` OR `horror-coregem` | **Lv 4 → Lv 5** *(Masterwork)* |

> **Lv 1 → Lv 5 Stat Progression** matches the unified Fang & Forge curve: Lv 2 (`+3%` Rel. Prot, `+0.20` Flat DR, `1.20×` Dur), Lv 3 (`+1` Tier cap 5, `+6%`, `+0.45`, `1.45×`, unlocks `1` Armor Jewel Socket), Lv 4 (`+9%`, `+0.75`, `1.75×`, `+1.5 °C`), Lv 5 (`+2` Tiers cap 5, `+12%` cap `96%`, `+1.15`, `2.15×`, `+25%` 3pc bonus amplification).

---

## 2. Branching Vanilla Weapon Lines (11 Lines · Ranks I–IV)

Every weapon branches from a vanilla Vintage Story Bronze/Iron/Steel blank and climbs **Rank I (`Novice`, Tier 3, 1 Socket)** → **Rank II (`Tempered`, Tier 4, 2 Sockets)** → **Rank III (`Elder`, Tier 5, 2 Sockets [1 Major])** → **Rank IV (`Masterwork`, Tier 6, 3 Sockets [2 Major])**.

| Item Code | Display Name | Class | Rank I → IV Damage / Block | Rank I → IV Durability | Upgrade Path (R1 / R2 / R3 / R4) | Innate Monster Hunter Trait |
|---|---|---|---|---|---|---|
| `fangforge:falx-ursine` | **Ursine Rend-Falx** | Falx | `4.8 → 7.6` | `460 → 1750` | `bear-ridgeclaw` / `bear-marrow` / `bear-skullplate` / `bear-crownpelt` | Heavy rending arc; `+20%` damage vs. large beasts (`≥ 40 HP`) |
| `fangforge:greatblade-ursine` | **Ursine Monarch Greatblade** | Greatblade | `6.8 → 11.0` | `580 → 2300` | `bear-fang` + `bear-ridgeclaw` / `bear-marrow` / `bear-skullplate` / `bear-crownpelt` | Two-handed cleave; `+35%` Part-Break rate; `+1` effective Tier vs. plated targets |
| `fangforge:glaive-wolffang` | **Wolf-Fang Hunting Spear** | Spear / Glaive | `4.4 → 7.1` | `400 → 1550` | `canid-alphafang` / `canid-ribplate` / `canid-alphamantle` / `ungulate-monarchheart` | Fast thrust + balanced throw; `+15%` crit bleed vs. fleeing prey |
| `fangforge:falx-packstalker` | **Pack-Stalker Falx** | Falx | `4.5 → 7.0` | `420 → 1600` | `canid-dewclaw` / `canid-howlsac` / `canid-alphamantle` / `bear-crownpelt` | Fastest slash cadence (`+12%` swing speed); `+10%` knife-style bonus drops on kill |
| `fangforge:bow-bighorn` | **Bighorn Recurve Bow** | Bow | `+2.3 → +5.1` | `380 → 1550` | `ungulate-ramhorn` / `ungulate-marrow` / `ungulate-crownantler` / `ungulate-monarchheart` | Compact high-tension limbs; `20%` faster draw speed + flat ballistic arc |
| `fangforge:bow-crownantler` | **Crown-Antler Longbow** | Bow | `+2.7 → +5.7` | `420 → 1750` | `ungulate-marrow` / `ungulate-ramhorn` / `ungulate-crownantler` / `ungulate-monarchheart` | Highest standalone vanilla ranged punch; `+25%` ranged Part-Break chance |
| `fangforge:maul-boartusk` | **Boartusk Crag-Warhammer** | Warhammer | `5.8 → 9.4` | `620 → 2250` | `ungulate-boartusk` / `ungulate-bristleplate` / `bear-skullplate` / `ungulate-monarchheart` | Massive blunt knockback + `+45%` Part-Break trigger on horns, shells & skulls |
| `fangforge:shield-boarplate` | **Boar-Plate Tower Shield** | Tower Shield | `8.5/5.0 → 14.2/8.8` | `720 → 2600` | `ungulate-bristleplate` / `bear-thickhide` / `bear-skullplate` / `bear-crownpelt` | Huge passive block; active guard-bash deals blunt Part-Break damage |
| `fangforge:maul-rustbane` | **Rust-Bane Gear-Mace** | Warhammer / Mace | `5.2 → 8.4` | `540 → 2050` | `horror-carapace` / `horror-sawblade` / `horror-gearheart` / `horror-coregem` | `+35%` damage vs. Drifters, Shivers, Locusts & Bells; shatters Locust shields |
| `fangforge:shield-rustbane` | **Rust-Bane Resonator Buckler** | Buckler | `5.8/3.2 → 10.8/6.2` | `480 → 1800` | `horror-carapace` / `horror-resonator` / `horror-gearheart` / `horror-coregem` | Zero walk-speed penalty; active parry releases a sonic bell-ring staggering Horrors |
| `fangforge:falx-resonator` | **Horror-Resonator Blade** | Falx / Blade | `5.1 → 8.0` | `460 → 1900` | `horror-bonebolt` / `horror-ichor` + `horror-resonator` / `horror-gearheart` / `horror-coregem` | Resonates with temporal storms (`+25%` damage vs. Horrors; restores `+2%` stability on kill) |

---

## 3. Standalone Trophy Jewels (`fangforge:jewel-*` — 10 Jewels)

All 10 Trophy Jewels use the exact same `ItemSocketCharm` standard as Aetherkin's Resonance Jewels — players running both mods can freely mix-and-match **Fang & Forge Trophy Jewels** and **Aetherkin Resonance Jewels** in ANY weapon or Lv 3+ armor socket!

| Item Code | Display Name | Slot Size | Crafting Core | VS-Native Combat / Survival Trait |
|---|---|---|---|---|
| `fangforge:jewel-partbreaker` | **Crag-Breaker Jewel** | Standard | `bear-ridgeclaw` + `ungulate-boartusk` | `+25%` Part-Break trigger chance on melee/ranged strikes |
| `fangforge:jewel-carver` | **Butcher's Edge Jewel** | Standard | `canid-dewclaw` + `bear-fang` | `+1` bonus carve pull & `+12%` rare roll when socketed on weapons/knives |
| `fangforge:jewel-hearthblood` | **Hearth-Blood Jewel** | Standard | `bear-tallowgland` + `game:fat` | `+3.5 °C` warmth while held/equipped; `+10%` cold-climate stamina |
| `fangforge:jewel-packstride` | **Pack-Stride Jewel** | Standard | `canid-packsinew` + `canid-dewclaw` | `+8%` movement speed for `5s` after landing a hit or sprinting |
| `fangforge:jewel-hoofbrace` | **Iron-Hoof Brace Jewel** | Standard | `ungulate-ironhoof` + `ungulate-bristleplate` | `20%` durability save on strikes/blocks + `-25%` knockback taken |
| `fangforge:jewel-piercebolt` | **Bone-Bolt Pierce Jewel** | Standard | `horror-bonebolt` + `ungulate-ramhorn` | `+1` effective Attack Tier vs. heavily armored foes & Locusts |
| `fangforge:jewel-horrorbane` | **Rust-Bane Core Jewel** | Major | `horror-ichor` + `horror-resonator` | `+25%` bonus damage vs. all Temporal Horrors (`drifter`, `shiver`, `bowtorn`, `locust`, `bell`) |
| `fangforge:jewel-gearcalm` | **Gear-Heart Calm Jewel** | Major | `horror-gearheart` + `game:gear-temporal` | `-30%` temporal stability drain while equipped & `+1.5%` stability on Horror kill |
| `fangforge:jewel-howlrally` | **Alpha Howl Jewel** | Standard | `canid-howlsac` + `canid-alphafang` | First strike on an undamaged target deals `+20%` ambush damage |
| `fangforge:jewel-monarch` | **Monarch Crown Jewel** | Major | `bear-crownpelt` OR `ungulate-monarchheart` + `horror-coregem` | `+14%` all damage, `+10%` Crown Trophy roll bonus on hunts, `15%` durability save |
