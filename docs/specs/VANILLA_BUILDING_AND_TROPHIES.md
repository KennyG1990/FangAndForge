---
id: fangforge-vanilla-building-trophies
title: Trophy Halls, Standalone Homestead Blocks & Resonant Conduit Hooks
category: spec
version: 1.0
status: Design Ready (VS 1.22+)
---

# Trophy Halls, Homestead Architecture & Resonant Conduit Hooks

> *Turn hard-won Crown hunts into warm, functional Vintage Story lodges — complete with **universal Crown Trophy Plaques**, **antler chandeliers**, **bearskin hearth rugs**, **horror-brass ward lanterns**, and the **charge-based Conduit bus** ready for future magic mods.*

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
  > **Polar Bear (`game:bear-polar-adult`)** — `Gold Crown · 1.24×` · *Slain on Year 1, Nov 08*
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

## 3. Resonant Conduit Hooks (Phase P05 & Future Magic Extensibility)

**Fang & Forge** ships a lightweight, **zero-mana-bar Conduit Engine** built around `fangforgeCharge` / `fangforgeMaxCharge` (`ITreeAttribute`), shared `fangforgeSockets` Jewel compatibility, and the `api.ObjectCache["fangforge.infusionSpells"]` callback bus.

### Recharge Philosophy (Grounded Survival)
Conduits recharge cleanly via survival items rather than regenerating blue RPG mana:
- **Vanilla Conduits:** recharged via `game:clearquartz` (`+25`), `game:gear-temporal` (`+100`), or creature tallow/ichor reagents (`bear-tallowgland`, `horror-ichor`).
- **Modded Conduits (e.g., Aetherkin Resonance Foci & Staves):** plug right into the exact same charge gauge and add Symbiotic Flora oil & bonded-companion proximity recharge via `fangforge.infusionSpells`.

### Three Standalone Vanilla Hunter Totems (`fangforge:totem-*`)

| Item Code | Display Name | Crafting Core | Max Charge | Socket | Survival Effect (via `fangforge.infusionSpells`) |
|---|---|---|---|---|---|
| `fangforge:totem-bearheart` | **Ursine Hearth-Totem** | `bear-tallowgland` + `bear-skullplate` + `game:clearquartz` | `80` | `1` | **Hearth Grit (`20` charge):** Grants `+8 °C` warmth and `-15%` incoming melee damage for `45s` during blizzards or boss hunts |
| `fangforge:totem-wolfhorn` | **Alpha Hunting Horn** | `canid-howlsac` + `ungulate-ramhorn` + `game:ingot-brass` | `80` | `1` | **Pack Rally (`20` charge):** Sounds a deep horn across `24` blocks, granting `+15%` sprint speed and highlighting wounded prey within `32` blocks for `25s` |
| `fangforge:totem-wardbell` | **Inverted Horror-Ward Bell** | `horror-gearheart` + `horror-resonator` + `game:gear-temporal` | `100` | `1` | **Counter-Chime (`35` charge):** Emits a purifying brass pulse staggering nearby Drifters, Shivers & Locusts (`10`-block radius) and restoring `+15%` temporal stability |

### Future Magic Mod Extension Path
Any magic or creature mod (including **Aetherkin Phase E: Five-Affinity Resonance Magic**) simply:
1. Sets `"class": "FangForge.ItemResonanceConduit"` (or attaches `fangforge:conduit` behavior) on its Foci, Staves, or Talismans in JSON with `maxCharge`, `rechargeItems`, and `spellIds`.
2. Registers its spell handlers (`"aetherkin:temporal.pulse"`, `"aetherkin:zephyr.updraft"`, etc.) into `api.ObjectCache["fangforge.infusionSpells"]` at startup — immediately inheriting Fang & Forge's charge HUD, Jewel socket synergy (`jewel-hoofbrace` / `aetherkin:jewel-enduring` charge reduction), and Kin & Craft villager trade hooks with **zero hard DLL coupling**.
