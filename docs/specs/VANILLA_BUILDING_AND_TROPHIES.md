---
id: fangforge-vanilla-building-trophies
title: Trophy Halls, Standalone Homestead Blocks & Explosive Hunter Ordnance
category: spec
version: 1.0
status: Design Ready (VS 1.22+)
---

# Trophy Halls, Homestead Architecture & Explosive Hunter Ordnance

> *Turn hard-won Crown hunts into warm, functional Vintage Story lodges — complete with **universal Crown Trophy Plaques**, **antler chandeliers**, **bearskin hearth rugs**, **horror-brass ward lanterns**, and **grounded black-powder hunter ordnance** (zero player magic).*

---

## 1. Universal Crown Trophy Plaques (`fangforge:trophy-plaque-*`)

`BlockEntityTrophyPlaque` is **Fang & Forge**'s signature lodge centerpiece — designed from day one to mount **both vanilla wildlife/horror trophies AND any external mod's trophies** (such as Aetherkin's *Tempest Antler Crown* or *Faceted Brow-Spire*) through the JSON `trophies[]` pack schema in [PLUGIN_API.md](PLUGIN_API.md).

### Plaque Variants & Crafting
- **Block Codes:** `fangforge:trophy-plaque-{oak,pine,walnut,basalt,ashlar}`
- **Recipe:** `4×` matching plank or polished stone slab + `1× game:ingot-brass` + `1× fangforge:ungulate-ironhoof` (hide-glue mount).

### Supported Vanilla Mountable Trophies
| Trophy Item | Rendered 3D Mount | Typical Source |
|---|---|---|
| `fangforge:bear-skullplate` | Sculpted Bear Skull & Jaw | Grizzly / Polar / Brown Bear |
| `fangforge:canid-alphamantle` | Mounted Alpha Wolf Pelt Crest | Alpha Wolf / Hyena |
| `fangforge:ungulate-crownantler` | Sweeping Moose / Elk Antler Rack | Bull Moose / Stag Elk |
| `fangforge:ungulate-ramhorn` | Coiled Spiral Bighorn Horns | Bighorn Ram |
| `fangforge:ungulate-boartusk` | Crossed Curved Boar Tusks | Wild Boar |
| `fangforge:horror-sawblade` | Mounted Locust Saw-Mandible | Corrupt / Sawblade Locust |
| `fangforge:horror-gearheart` | Rotating Brass Clockwork Gear-Heart | Nightmare Horror / Bell |

### Persistent Crown Record Readout (`fangforgeRecord*`)
Mounting any stamped trophy saves its exact hunt metadata (`fangforgeRecordSpecies`, `fangforgeRecordScale`, `fangforgeRecordLength`, `fangforgeRecordCrown`, `fangforgeRecordHunter`, `fangforgeRecordDay`) in the block entity and renders:
- A visual **Mini Gold / Silver / Gold / Ancient Crown Crest** medallion beneath the mounted skull/antler.
- Hover HUD placard:
  > **Polar Bear (`game:bear-polar-adult`)** — `Gold Crown · 1.24×` · *Slain by Moshine on Year 1, Nov 08*
- **Kin & Craft Synergy:** Placing a Silver or Gold Crown Trophy Plaque inside a Kin & Craft settlement hall triggers a village celebration memory and updates `trophyhunter` villager gossip!

---

## 2. Standalone Homestead & Lodge Building Suites

| Suite | Block Codes (`fangforge:build-*`) | Core Recipe (Vanilla Materials + VS Blocks) | Functional Survival Utility |
|---|---|---|---|
| **Bone & Antler Chandeliers & Arches** | `build-antlerchandelier-{candles,oillamp}` · `build-antlerarch-{ns,ew}` · `build-bonebeam-{ns,ew}` | `ungulate-crownantler` / `ungulate-ramhorn` + `canid-ribplate` + `game:beeswax` / `game:oillamp` + `game:plank-*` | High warm hall lighting (`HSV level 14`, chandelier holds `4` candles or eternal oil lamps); sweeping doorway arches for great halls and mead lodges |
| **Bearskin & Pack-Pelt Hearth Rugs** | `build-hearthrug-{bear,polar,wolf}` (`2×2` or tiled carpet) | `bear-thickhide` (or `bear-crownpelt` / `canid-pelt`) + `bear-tallowgland` + `game:flaxtwine` | **Cold-Floor Insulation:** standing or sleeping beside a hearth rug adds `+4 °C` cozy warmth (`+6 °C` for Polar/Monarch rugs) and slightly slows winter hunger drain indoors |
| **Horror-Brass Ward Lanterns & Bell Chimes** | `build-wardlantern-{wall,hanging}` · `build-bellchime` | `horror-resonator` + `horror-carapace` + `game:ingot-brass` + `game:glass-plain` | **Early Temporal Warning & Ward:** glows steady warm gold (`HSV level 12`), shifts to pulsing violet and chimes softly `3` in-game hours before a Temporal Storm hits; reduces indoor stability drain by `30%` within `10` blocks |
| **Hunter's Upgrade Anvil & Taxidermy Bench** | `fangforge:upgradeanvil` | `bear-marrow` + `ungulate-ironhoof` + `game:anvil-iron` (or `ingot-iron` + `ingot-brass` + `plank-*`) | Interactive world-placed station for Rank I → IV weapon upgrades, Lv 1 → 5 Armor Sphere infusion, and non-destructive Jewel socketing/extraction |

---

## 3. Grounded Explosive & Mechanical Hunter Ordnance (Zero Player Magic)

**Fang & Forge** stays strictly faithful to **Monster Hunter World's grounded hunter toolkit** — players never cast spells or wield magic wands/staves. Instead, hunters craft black-powder bombs, acoustic charges, snares, and sedative baits from Vintage Story gunpowder and carved monster glands:

| Item Code | Display Name | Crafting Core | Tactical Effect (`ItemHunterBomb` — Zero Block Griefing) |
|---|---|---|---|
| `fangforge:bomb-barrel` | **Hunter's Blast Barrel** | `game:blastingpowder` + `game:plank-*` + `fangforge:bear-tallowgland` | Detonates in a `4.2`-block blast dealing `14.0` Crushing damage with `+65%` carapace/head part-break force and a `2.0s` stagger to wild monsters (never harms bonded companions or destroys blocks) |
| `fangforge:bomb-concussive` | **Concussive Flash-Charge** | `fangforge:horror-resonator` + `game:blastingpowder` + `fangforge:canid-howlsac` | Acoustic flash blast (`7.0`-block radius) that immediately grounds airborne monsters (`fangforgeGroundedUntil` for `8.5s` — Monster Hunter Flash Pod style!) and staggers nearby wild beasts for `3.2s` |
| `fangforge:snare-rope` | **Hunter's Capture Snare** | `fangforge:canid-packsinew` + `game:rope` + `fangforge:bear-ridgeclaw` | Captures weakened (`≤ 28%` HP) wild creatures & living rust-horrors for pristine capture loot |
| `fangforge:bait-sedative` | **Sedative Hunt Bait** | `game:flower-*` + `game:honeycomb` + `fangforge:bear-tallowgland` | Subdues weakened (`≤ 28%` HP) living beasts cleanly (refused by temporal/mechanical horrors) |
