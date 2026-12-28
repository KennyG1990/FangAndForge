---
id: fangforge-vanilla-drops
title: Vanilla Vintage Story 1.22 Creature Material Drop Rosters
category: spec
version: 1.0
status: Design Ready (VS 1.22+)
---

# Vanilla Vintage Story `1.22` Material Drop Rosters

> *Complete Monster Hunter-style anatomical drop tables shipped directly inside **Fang & Forge (`fangforge`)** so players enjoy deep hunting, Part-Break rolls, and Crown-size trophies across all vanilla wildlife and temporal horrors even with zero other mods installed.*

**Built-in Pack File:** `assets/fangforge/config/fangforge/packs/vanilla.json`
**Item Asset Files:** `assets/fangforge/itemtypes/materials/{bear,canid,ungulate,horror}.json` (**31 distinct named vanilla-creature materials** + **3 Armor Spheres**).
All probabilities below are base **Mature adult wild carve rates** before Crown (`1.0×` → `2.0×` yield / `2.6×` rare), Knife-Tier (`+12%` Iron / `+22%` Steel), and Part-Break (`+1` guaranteed break roll) multipliers. Vanilla meat, fat, bone, and raw hide drops remain intact alongside Fang & Forge carves!

---

## 1. Bears (`game:bear-*`) — **8 Materials**

**Covered Entities:** `game:bear-brown-*`, `game:bear-black-*`, `game:bear-grizzly-*`, `game:bear-polar-*`, `game:bear-sun-*`, `game:bear-panda-*` *(cubs yield `0.5×` Common only; Grizzly & Polar adults get `carvePulls: 2` and `+35%` Apex/Crown weights!)*.
**Genetic Scale Window:** `0.85× – 1.25×` (`Silver Crown ≥ 1.16×`, `Gold Crown ≥ 1.21×`).

| Item Code | Display Name | Rarity | Acquisition / Break Hook | Base Qty / Chance (Adult) | Primary Crafting Uses |
|---|---|---|---|---|---|
| `fangforge:bear-thickhide` | **Ursine Thick Hide** | Common | Carve (all adult bears) | `2–4` (`100%`) | *Ursine Warplate* leather core, *Bearskin Hearth Rugs*, reinforced hunter packs |
| `fangforge:bear-sinew` | **Ursine Back-Sinew** | Common | Carve | `2–3` (`95%`) | Heavy bowstrings, Warhammer haft bindings, *Bone Armor Sphere* cordage |
| `fangforge:bear-ridgeclaw` | **Bear Ridge-Claw** | Uncommon | Carve · **Part Break** | `1–3` (`80%`) | *Ursine Rend-Falx* serrations, *Ursine Greatblade* crossguard, *Part-Breaker Jewel* |
| `fangforge:bear-fang` | **Apex Bear Fang** | Uncommon | Carve · **Part Break** | `1–2` (`75%`) | *Ursine* blade edges, bone hunting knives (`+10%` carve), Trophy collar studs |
| `fangforge:bear-tallowgland` | **Winter Tallow-Gland** | Rare | **Hunt-Exclusive Organ** (`polar` / `grizzly` / `brown`) | `1` (`38%`; `55%` Polar/Grizzly) | *Winter Warmth Jewel* (`jewel-hearthblood`), cold-weather armor wax, lamp fuel |
| `fangforge:bear-marrow` | **Ursine Marrow-Bone** | Rare | Carve (`Mature+`) | `1–2` (`35%`) | *Tempered Marrow Armor Sphere* (`fangforge:armorsphere-marrow`), Rank II–III weapons |
| `fangforge:bear-skullplate` | **Apex Ursine Skull-Plate** | Mantle / Gem | Carve (`Silver+ Crown` / **Part Break**) | `1` (`16%`; `75%` Part Break on Grizzly/Polar) | *Ursine Warplate* Helm visor, Rank III *Ursine Greatblade*, **Grand Bear Trophy Plaque** |
| `fangforge:bear-crownpelt` | **Monarch Bear Mantle-Pelt** | Crown Ancient | **Hunt-Exclusive** (`Gold Crown ≥ 1.21×`) | `1` (`18%` standard; `35%` Polar/Grizzly) | *Ursine Warplate* Chest centerpiece, Rank IV *Monarch Greatblade*, Lv 5 Armor, Royal Hearth Rug |

---

## 2. Wolves & Hyenas (`game:wolf-*`, `game:hyena-*`) — **7 Materials**

**Covered Entities:** `game:wolf-male`, `game:wolf-female`, `game:hyena-male`, `game:hyena-female` *(pups yield `0.5×` Common only)*.
**Genetic Scale Window:** `0.86× – 1.22×` (`Silver Crown ≥ 1.14×`, `Gold Crown ≥ 1.19×`).

| Item Code | Display Name | Rarity | Acquisition / Break Hook | Base Qty / Chance (Adult) | Primary Crafting Uses |
|---|---|---|---|---|---|
| `fangforge:canid-pelt` | **Pack-Stalker Pelt** | Common | Carve | `1–2` (`100%`) | *Packhunter Pelt* armor (all 3 pieces), warm winter cloak trim, Wolf-Pelt Rug |
| `fangforge:canid-packsinew` | **Pack-Runner Sinew** | Common | Carve | `1–3` (`90%`) | Agile spear wraps, *Packhunter* boot bindings, *Swift-Stride Jewel* |
| `fangforge:canid-dewclaw` | **Razor Dewclaw** | Uncommon | Carve | `1–2` (`75%`) | *Wolf-Fang Spear* barbs, climbing/sprint boot cleats, skinning knife upgrades |
| `fangforge:canid-alphafang` | **Alpha Pack-Fang** | Uncommon | Carve · **Part Break** | `1–2` (`70%`) | *Pack-Stalker Falx* & *Wolf-Fang Spear* tips, Trophy jaw display |
| `fangforge:canid-howlsac` | **Howling Throat-Sac** | Rare | **Hunt-Exclusive Organ** (Carve) | `1` (`36%`) | *Concussive Flash-Charge* (Explosive Acoustic Ordnance), *Pack-Rally Jewel*, decoy whistles |
| `fangforge:canid-ribplate` | **Pack-Stalker Ribcage** | Rare | Carve (`Large+`) | `1` (`30%`) | *Packhunter* chest bracing, Rank II–III Canid weapons, Bone Chandelier ribs |
| `fangforge:canid-alphamantle` | **Alpha Sovereign Mantle** | Mantle / Gem *(Gold Crown boosted)* | Carve (`Silver+` / `Gold Crown`) | `1` (`14%` Silver / `32%` Gold) | *Packhunter* Chest centerpiece, Rank III–IV *Alpha Fang Spear*, Lv 4–5 Armor, **Alpha Trophy Plaque** |

---

## 3. Great Ungulates (`game:deer-*-adult-*`, `game:sheep-bighorn-adult-*`, `game:pig-*-adult-*`) — **8 Materials**

**Covered Entities:** `game:deer-*-adult-*` (including Elk & Moose), `game:sheep-bighorn-adult-*`, `game:sheep-mouflon-adult-*`, `game:pig-*-adult-*`, `game:pig-*-elder-*` *(juveniles yield none; Cervidae adults get `carvePulls: 2`!)*.
**Genetic Scale Window:** `0.85× – 1.24×` (`Silver Crown ≥ 1.15×`, `Gold Crown ≥ 1.20×`).

| Item Code | Display Name | Rarity | Acquisition / Source Species | Base Qty / Chance (Adult) | Primary Crafting Uses |
|---|---|---|---|---|---|
| `fangforge:ungulate-primehide` | **Prime Ungulate Leather** | Common | Carve (all 4 species) | `2–4` (`100%`) | *Bighorn Vanguard* & *Boartusk Brigandine* linings, quiver & saddle wraps |
| `fangforge:ungulate-ironhoof` | **Iron-Hard Hoof** | Common | Carve (all 4 species) | `2–4` (`90%`) | Hide-glue & bone lacquer (durability repair), heavy greave soles, *Bone Armor Sphere* |
| `fangforge:ungulate-marrow` | **Rich Marrow-Bone** | Uncommon | Carve (all 4 species) | `1–2` (`75%`) | *Tempered Marrow Armor Sphere*, hearty hunter stews, arrow shafts |
| `fangforge:ungulate-boartusk` | **Curved Boar Tusk** | Uncommon | Carve · **Part Break** (`pig-wild-male`) | `1–2` (`80%`) | *Boartusk Warhammer* spikes, *Boartusk* Helm tusks, Trophy plaque tusks |
| `fangforge:ungulate-bristleplate` | **Boar Bristle-Plate** | Rare | Carve (`pig-wild-*` adult) | `1–2` (`42%`) | *Boartusk Brigandine* chest/legs, *Boar-Plate Tower Shield* core |
| `fangforge:ungulate-ramhorn` | **Spiral Bighorn Crown** | Rare | Carve · **Part Break** (`sheep-bighorn-male`) | `1` (`45%`; `90%` Part Break) | *Bighorn Recurve Bow* limbs, *Bighorn Vanguard* Helm, **Bighorn Trophy Plaque** |
| `fangforge:ungulate-crownantler` | **Great Crown Antler** | Mantle / Gem | Carve · **Part Break** (`deer-elk-male`, `deer-moose-male`) | `1` (`22%` Elk / `38%` Moose; `85%` Part Break) | *Crown-Antler Longbow*, **Antler Chandeliers & Arches**, **Moose/Elk Trophy Plaque** |
| `fangforge:ungulate-monarchheart` | **Monarch Beast Heartstone** | Crown Ancient | **Hunt-Exclusive** (`Gold Crown ≥ 1.20×` Moose / Bighorn / Boar) | `1` (`18%`; `30%` Bull Moose) | Rank IV Ungulate Masterwork, *Crown Armor Sphere* (`fangforge:armorsphere-crown`), Lv 5 Armor |

---

## 4. Temporal Horrors (`game:drifter-*`, `game:shiver-*`, `game:bowtorn-*`, `game:locust-*`, `game:bell-*`) — **8 Materials**

**Covered Entities:** All tiers of `drifter` (`surface → nightmare`), `shiver`, `bowtorn`, `locust` (`bronze`, `corrupt`, `sawblade`), and `bell`.
**Tier Scaling:** Surface Horrors drop Common/Uncommon parts only; **Deep / Tainted / Corrupt** unlock Rare; **Nightmare / Sawblade / Bell** unlock Mantle/Gem & Crown Ancient rolls (with `bell` receiving `carvePulls: 2`).

| Item Code | Display Name | Rarity | Acquisition / Source Horrors | Base Qty / Chance | Primary Crafting Uses |
|---|---|---|---|---|---|
| `fangforge:horror-carapace` | **Rust-Forged Carapace** | Common | Carve (`drifter`, `shiver`, `locust`) | `1–3` (`95%`) | *Rust-Bane Horror Mail* base plates, *Rust-Bane Buckler*, Ward-Lantern casings |
| `fangforge:horror-sinew` | **Twisted Clockwork Sinew** | Common | Carve (`drifter`, `shiver`, `bowtorn`) | `1–2` (`90%`) | High-tension horror bowstrings, shock-absorbing weapon grips |
| `fangforge:horror-bonebolt` | **Hollow Bowtorn Bone-Bolt** | Uncommon | Carve · **Part Break** (`bowtorn-*`) | `1–3` (`80%`) | High-pierce bone arrows, *Horror-Resonator Blade* fuller spines, *Pierce Jewel* |
| `fangforge:horror-resonator` | **Bell Resonator Shard** | Rare | Carve (`bell-*` `85%`, Deep/Nightmare `20%`) | `1–2` (`85%` Bell) | *Horror-Resonator Blade*, **Horror-Brass Ward Lanterns & Storm Chimes**, *Temporal Ward Jewel* |
| `fangforge:horror-ichor` | **Nightmare Rust-Ichor** | Rare | **Hunt-Exclusive Organ** (`tainted` / `corrupt` / `nightmare`) | `1` (`38%`) | Weapon tempering oil (*Rust-Bane* anti-horror edge), *Stability Drain Resist Jewel* |
| `fangforge:horror-sawblade` | **Locust Saw-Mandible** | Rare | Carve · **Part Break** (`locust-corrupt`, `locust-sawblade`) | `1` (`45%`; `90%` Sawblade) | *Rust-Bane* serrated falx/mace heads, mechanical saw/chisel inlays |
| `fangforge:horror-gearheart` | **Bronze Gear-Heart** | Mantle / Gem | Carve (`nightmare` / `bell` / `sawblade`, Silver+ Crown) | `1` (`18%`; `45%` Bell) | *Rust-Bane Horror Mail* Chest core, *Horror-Brass Ward Lantern*, Rank III–IV Horror weapons |
| `fangforge:horror-coregem` | **Temporal Core-Gem** | Crown Ancient | **Hunt-Exclusive** (Gold Crown `nightmare` / `bell`) | `1` (`16%`; `35%` Gold Crown Bell) | Rank IV *Masterwork Resonator Blade*, *Crown Armor Sphere*, Lv 5 Horror Mail |

---

## Vanilla Material Summary Matrix

| Creature Group | Vanilla VS `1.22` Entities Covered | Distinct Materials | Signature Trophy Plaque Item |
|---|---|---|---|
| **Bears** | `bear-{brown,black,grizzly,polar,sun,panda}-*` | **8** (`bear-*`) | `fangforge:bear-skullplate` |
| **Wolves & Hyenas** | `wolf-*`, `hyena-*` | **7** (`canid-*`) | `fangforge:canid-alphamantle` |
| **Great Ungulates** | `deer-elk-*`, `deer-moose-*`, `sheep-bighorn-*`, `pig-wild-*` | **8** (`ungulate-*`) | `fangforge:ungulate-crownantler` / `ramhorn` / `boartusk` |
| **Temporal Horrors** | `drifter-*`, `shiver-*`, `bowtorn-*`, `locust-*`, `bell-*` | **8** (`horror-*`) | `fangforge:horror-gearheart` / `sawblade` |
| **Total Vanilla Roster** | **All Core VS `1.22` Wildlife & Horrors** | **31 materials** | *(+3 Universal Armor Spheres)* |
