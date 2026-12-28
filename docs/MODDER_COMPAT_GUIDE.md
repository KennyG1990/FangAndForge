# Hooking Up Any Creature Mod to Fang & Forge (Modder & Server Admin Guide)

> *Connect **any** Vintage Story creature mod to **Fang & Forge** — with zero C# code, zero DLL dependencies, and zero edits to the other mod.*

---

## How the 3-Layer Integration System Works

| Layer | Where It Lives | Priority | Best For |
|---|---|---|---|
| **Layer 3 — Zero-Config Auto-Matcher** | Built into `Fang & Forge` (`FangForgeAutoMatcher`) | `-100` | Works **automatically** on ANY unknown 3rd-party creature mod (`MaxHealth ≥ 12`), assigning Universal Hunt Archetypes (*Apex Predator*, *Great Beast*, *Sky Stalker*, *Armored Titan*, *Temporal Horror*) with live hit-zones, Part Breaks, Crown sizes, Capture loops, and Fang & Forge materials! |
| **Layer 2 — External Compat Pack** | `ModConfig/fangforge/packs/*.json` *(or any compat mod's `assets/<id>/config/fangforge/packs/*.json`)* | `50`–`150` | Hooking up an **existing 3rd-party creature mod** (e.g., *Fauna of the Stone Age*, *Feverstone Wilds*, *Primitive Survival*, *Better Drifters*) with custom drop tables, hit-zones, and Crown thresholds **without touching their mod**. |
| **Layer 1 — Native Mod Pack** | `assets/<theirmod>/config/fangforge/packs/*.json` | `100`+ | Creature mod authors (like **[Aetherkin](https://github.com/KennyG1990/Aetherkin)**) shipping bespoke species materials, armor sets, weapons, and optional `ObjectCache` hooks. |

---

## 5-Minute Example: Hooking Up an External Creature Mod in 1 JSON File

Drop this file into `VintagestoryData/ModConfig/fangforge/packs/my_creatures_compat.json` (or inside a tiny JSON-only compat mod at `assets/mycompat/config/fangforge/packs/compat.json`):

```json
{
  "packId": "compat:sabertooth-example",
  "priority": 150,
  "requiredMods": ["othermodid"],
  "dropProfiles": [
    {
      "entityPatterns": ["othermodid:sabertooth-*"],
      "family": "compat:sabertooth",
      "carvePulls": 2,
      "scaleConfig": {
        "minSpawnScale": 0.88,
        "maxSpawnScale": 1.24,
        "baseLengthBlocks": 2.0,
        "silverThreshold": 1.15,
        "goldThreshold": 1.21,
        "miniThreshold": 0.90
      },
      "drops": [
        { "code": "fangforge:canid-pelt", "rarity": "common", "qtyMin": 2, "qtyMax": 3, "chance": 1.0 },
        { "code": "fangforge:canid-alphafang", "rarity": "uncommon", "qtyMin": 1, "qtyMax": 2, "chance": 0.85 },
        { "code": "fangforge:canid-howlsac", "rarity": "rare", "qtyMin": 1, "qtyMax": 1, "chance": 0.40 },
        { "code": "fangforge:canid-alphamantle", "rarity": "mantle", "qtyMin": 1, "qtyMax": 1, "chance": 0.25, "minCrown": "silver", "stampTrophyRecord": true }
      ],
      "partBreakDrops": [
        { "code": "fangforge:canid-alphafang", "qtyMin": 2, "qtyMax": 2, "chance": 1.0 }
      ],
      "combatProfile": {
        "breakableZones": ["head", "tail", "limbs", "core"],
        "weaknesses": ["slash", "pierce"],
        "zoneBreakDrops": {
          "head": [{ "code": "fangforge:canid-alphafang", "qtyMin": 2, "qtyMax": 2, "chance": 1.0 }],
          "tail": [{ "code": "fangforge:canid-pelt", "qtyMin": 1, "qtyMax": 2, "chance": 1.0 }]
        }
      }
    }
  ]
}
```

### Tips
- **`code` can point to ANY item:** use `fangforge:*` universal materials, vanilla `game:*` items, OR the 3rd-party mod's own items (`othermodid:*`)!
- **Non-harvestable creatures supported automatically:** if the 3rd-party entity doesn't have Vintage Story's `harvestable` knife-carving behavior, Fang & Forge automatically drops the rolled loot on death (`dropOnDeathIfNotHarvestable: true`).
- **Verify on boot:** Check `server-main.log` for `[fangforge] Loaded ModConfig compat pack: ...` and `[fangforge] Auto-matched 3rd-party creature ...`.

For full armor sets, branching weapons, Trophy Jewels, and zero-DLL C# `ObjectCache` hooks, see [`docs/specs/PLUGIN_API.md`](specs/PLUGIN_API.md).
