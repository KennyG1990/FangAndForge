---
id: fangforge-plugin-api
title: Fang & Forge — Zero-Dependency Mod Plug-In API & Pack Schema
category: spec
version: 1.0
status: Design Ready (VS 1.22+)
---

# Fang & Forge Plug-In API (`config/fangforge/packs/*.json`)

> *Any creature or crafting mod — starting with **[Aetherkin](https://github.com/KennyG1990/Aetherkin)** — can register full Monster Hunter carving tables, Crown-size tiers, armor sets, weapon branches, Trophy Plaque shapes, and infusion spells into **Fang & Forge** with **zero compile-time DLL references** in either direction.*

---

## 1. Automatic JSON Pack Discovery

During `AssetsFinalize` (server & client), `FangForgePackLoader` scans every enabled mod domain for:

```text
assets/<modid>/config/fangforge/packs/*.json
```

- **Order & Overrides:** `fangforge`'s built-in vanilla packs load first (`priority: 0`); expansion mods default to `priority: 100` and can extend or override individual species entries cleanly.
- **Conditional Safety:** Each pack file supports `"requiredMods": ["aetherkin"]` so cross-mod compatibility packs skip cleanly without warnings if a target mod is absent.
- **Introspection:** After loading, Fang & Forge publishes a read-only summary dictionary at `api.ObjectCache["fangforge.packs"]` (`Dictionary<string, ITreeAttribute>`) listing every registered pack ID, drop profile count, armor set count, and weapon branch count.

---

## 2. Pack JSON Schemas

A single pack JSON file may declare any combination of `dropProfiles`, `armorSets`, `weaponLines`, `jewels`, `trophies`, and `conduits`.

### A. Creature Drop & Crown Profile (`dropProfiles`)

```json
{
  "packId": "aetherkin:sky-drops",
  "priority": 100,
  "requiredMods": ["aetherkin"],
  "dropProfiles": [
    {
      "entityPatterns": ["aetherkin:sovereignwyrm"],
      "family": "aetherkin:zephyr-lungidae",
      "carvePulls": 6,
      "suppressCrownOnBonded": true,
      "scaleConfig": {
        "scaleAttr": "aetherScale",
        "minSpawnScale": 2.2,
        "maxSpawnScale": 4.0,
        "maxScale": 6.5,
        "baseLengthBlocks": 7.5,
        "indeterminate": true,
        "silverThreshold": 3.6,
        "goldThreshold": 4.2,
        "miniThreshold": 2.28
      },
      "drops": [
        { "code": "aetherkin:lung-jadescale", "rarity": "common", "qtyMin": 4, "qtyMax": 8, "chance": 1.0 },
        { "code": "aetherkin:wyrm-jadeplate", "rarity": "rare", "qtyMin": 2, "qtyMax": 4, "chance": 1.0 },
        { "code": "aetherkin:wyrm-antlercrown", "rarity": "mantle", "qtyMin": 1, "qtyMax": 1, "chance": 0.40, "stampTrophyRecord": true },
        { "code": "aetherkin:wyrm-skygem", "rarity": "mantle", "qtyMin": 1, "qtyMax": 1, "chance": 0.18, "minCrown": "silver" },
        { "code": "aetherkin:wyrm-coiler-mantle", "rarity": "ancient", "qtyMin": 1, "qtyMax": 1, "chance": 0.28, "minScale": 2.8 },
        { "code": "aetherkin:wyrm-stormheart", "rarity": "ancient", "qtyMin": 1, "qtyMax": 1, "chance": 0.35, "minCrown": "gold", "stampTrophyRecord": true }
      ],
      "partBreakDrops": [
        { "code": "aetherkin:wyrm-antlercrown", "qtyMin": 1, "qtyMax": 1, "chance": 1.0, "minScale": 2.8, "stampTrophyRecord": true }
      ]
    }
  ]
}
```

#### Field Reference (`dropProfiles`)
- `entityPatterns`: Supports exact codes (`"game:bear-polar-adult"`) or wildcard globs (`"game:bear-*-adult"`, `"game:drifter-*"`).
- `carvePulls`: Number of sequential drop evaluations on carve (`1` standard; `2` large apex beasts like Grizzly/Polar Bear/Moose; `6` Elder Dragons like Sovereign Wyrm).
- `scaleConfig.scaleAttr`: WatchedAttribute to read first (`"aetherScale"` for Aetherkin; omit or set `"fangforgeScale"` to let Fang & Forge manage genetic size variance on vanilla entities).
- `minCrown`: Optional gate (`"none" | "prime" | "silver" | "gold" | "ancient"`).
- `stampTrophyRecord`: When `true`, stamps `fangforgeRecord*` Crown metadata onto the dropped `ItemStack` and fires `fangforge:crown-record`.
- `combatProfile` *(optional)*: Declares targeted `hitZones` (`head`/`wings`/`tail`/`carapace`/`limbs`/`core`), Slash/Blunt/Pierce multipliers, monster states (`Calm`/`Enraged`/`Exhausted`/`Limping`), elemental `weaknesses`, `elderBreakBonuses`, and `captureDrops` — see [COMBAT_REWARDS_AND_MATERIALS.md](COMBAT_REWARDS_AND_MATERIALS.md) for the complete JSON schema. Packs omitting `combatProfile` gracefully fall back to simple `fangforgePartBreak` + `partBreakDrops`.

### B. Armor Set Bonus Profile (`armorSets`)

```json
{
  "armorSets": [
    {
      "setId": "aetherkin:sovereign",
      "displayName": "Sovereign Stormguard",
      "pieces": {
        "head": "aetherkin:armor-head-sovereign",
        "body": "aetherkin:armor-body-sovereign",
        "legs": "aetherkin:armor-legs-sovereign"
      },
      "upgradeParts": {
        "lv2": "aetherkin:lung-jadescale",
        "lv3": "aetherkin:wyrm-jadeplate",
        "lv4": "aetherkin:wyrm-skygem",
        "lv5": "aetherkin:wyrm-coiler-mantle"
      },
      "bonus2pc": {
        "name": "Mountain-Coiler's Poise",
        "stats": { "walkspeed": 0.04 },
        "flags": { "fallDamageMult": 0.0, "windPushbackImmune": true, "glideLiftBonus": 0.30 },
        "customHook": "aetherkin:sovereign_2pc"
      },
      "bonus3pc": {
        "name": "Sovereign of the Storm",
        "stats": { "meleeWeaponsDamage": 0.12, "rangedWeaponsDamage": 0.12 },
        "flags": { "temporalStormDrainMult": 0.30, "ambientLightHsv": [18, 4, 10] },
        "customHook": "aetherkin:sovereign_3pc"
      }
    }
  ]
}
```

### C. Weapon Line & Jewel Definitions (`weaponLines` & `jewels`)

```json
{
  "weaponLines": [
    {
      "code": "aetherkin:falx-chrono",
      "weaponClass": "falx",
      "ranks": [
        { "rank": 1, "damage": 4.8, "tier": 3, "durability": 420, "sockets": 1, "majorSockets": 0 },
        { "rank": 2, "damage": 5.6, "tier": 4, "durability": 780, "sockets": 2, "majorSockets": 0 },
        { "rank": 3, "damage": 6.5, "tier": 5, "durability": 1200, "sockets": 2, "majorSockets": 1 },
        { "rank": 4, "damage": 7.4, "tier": 6, "durability": 1650, "sockets": 3, "majorSockets": 2 }
      ],
      "innateTraits": [
        { "type": "bonusDamageVsTags", "tags": ["drifter", "shiver", "bowtorn"], "multiplier": 1.30 },
        { "type": "customHook", "hookId": "aetherkin:temporal_stability_on_kill", "value": 0.015 }
      ]
    }
  ],
  "jewels": [
    {
      "code": "aetherkin:jewel-riftbane",
      "slotSize": "major",
      "displayLabel": "Rift-Bane",
      "traits": [
        { "type": "bonusDamageVsTags", "tags": ["drifter", "shiver", "bowtorn", "locust"], "multiplier": 1.25 }
      ]
    }
  ]
}
```

### D. Trophy Plaque Shapes (`trophies`)

```json
{
  "trophies": [
    {
      "itemCode": "aetherkin:wyrm-antlercrown",
      "mountShape": "aetherkin:block/trophy/wyrm-antlercrown",
      "mountScale": 0.85,
      "offsetY": 0.12
    }
  ]
}
```

---

## 3. Standardized `WatchedAttributes` & `ItemStack.Attributes`

All mods share one flat, version-safe attribute namespace so items, tooltips, anvils, and plaques work identically for vanilla and modded content:

| Scope | Attribute Key | Type | Semantics |
|---|---|---|---|
| **Entity (`WatchedAttributes`)** | `aetherScale` / `fangforgeScale` | `float` | Live individual entity scale (`aetherScale` wins if both exist) |
| **Entity (`WatchedAttributes`)** | `fangforgePartBreak` | `bool` | Set `true` when combat Part-Break threshold is met |
| **Entity (`WatchedAttributes`)** | `fangforgePartBreakType` | `string` | `"blunt" | "pierce" | "slash"` |
| **Weapon (`ItemStack`)** | `fangforgeRank` | `int` | `1` (Novice) → `4` (Sovereign Masterwork) |
| **Weapon (`ItemStack`)** | `fangforgeSockets` | `string[]` | Ordered list of socketed Jewel item codes |
| **Weapon (`ItemStack`)** | `fangforgeForgedBy` | `string` | Crafter display name |
| **Armor (`ItemStack`)** | `fangforgeArmorLevel` | `int` | `1` (Base) → `5` (Crown Masterwork) |
| **Armor (`ItemStack`)** | `fangforgeArmorSet` | `string` | Set ID matching `armorSets[].setId` |
| **Armor (`ItemStack`)** | `fangforgeArmorSocket` | `string` | Optional Lv 3+ socketed Jewel code |
| **Trophy (`ItemStack`)** | `fangforgeRecordSpecies` | `string` | Entity code (e.g., `"game:bear-polar-adult"`, `"aetherkin:sovereignwyrm"`) |
| **Trophy (`ItemStack`)** | `fangforgeRecordScale` | `float` | Exact scale (`e.g. 4.86`) |
| **Trophy (`ItemStack`)** | `fangforgeRecordLength` | `float` | Estimated block length (`e.g. 36.5`) |
| **Trophy (`ItemStack`)** | `fangforgeRecordCrown` | `string` | `"mini" | "silver" | "gold" | "ancient"` |
| **Trophy (`ItemStack`)** | `fangforgeRecordHunter` | `string` | Player name who carved the trophy |
| **Trophy (`ItemStack`)** | `fangforgeRecordDay` | `double` | `Calendar.TotalDays` of the hunt |
| **Conduit (`ItemStack`)** | `fangforgeCharge` / `fangforgeMaxCharge` | `int` | Current & max Resonant Charge (zero mana bar!) |

---

## 4. `ObjectCache` Callback Buses & EventBus Contract

All custom C# integration uses native `Vintagestory.API.Datastructures.ITreeAttribute` payloads inside `api.ObjectCache` — **zero shared interfaces or DLL references needed**.

### A. `api.ObjectCache` Delegate Registries

Fang & Forge initializes these dictionaries during `Start(ICoreAPI api)` (`ExecuteOrder = 0.2`, BEFORE typical mod `0.5` bridges):

| `ObjectCache` Key | CLR Type | Invoked When | Input / Output `ITreeAttribute` Keys |
|---|---|---|---|
| `fangforge.weaponTraits` | `Dictionary<string, Action<ITreeAttribute>>` | Weapon strike, kill, or sneak-use triggers a `customHook` | In: `attackerId`, `targetId`, `weaponCode`, `rank`, `value`, `trigger` (`"hit"|"kill"|"use"`). Out: `bonusDamage`, `handled`. |
| `fangforge.armorBonuses` | `Dictionary<string, Action<ITreeAttribute>>` | `1.0s` active set tick or `OnDamaged` for sets with `customHook` | In: `playerUid`, `setId`, `pieces` (`2|3`), `avgLevel`, `event` (`"tick"|"damaged"`), `incomingDamage`. Out: `damageMult`, `reflectDamage`. |
| `fangforge.infusionSpells` | `Dictionary<string, Action<ITreeAttribute>>` | Player activates a Conduit/Totem/Focus/Staff spell | In: `playerUid`, `spellId`, `conduitCode`, `charge`, `sockets`, `aimX/Y/Z`. Out: `chargeCost`, `cooldownSec`, `succeeded`. |
| `fangforge.packs` | `Dictionary<string, ITreeAttribute>` | Populated after `AssetsFinalize` | Read-only pack manifest summary for Kin & Craft / external UIs. |

### B. `api.Event` Bus (`PushEvent` / `RegisterEventBusListener`)

| Event Name | Direction | Payload (`ITreeAttribute`) | Consumers |
|---|---|---|---|
| `fangforge:crown-carve` | Outbound (Server) | `entityId`, `species`, `scale`, `crownTier`, `partBreak`, `breaks`, `killQuality`, `huntGrade`, `knifeTier`, `playerUid`, `isBonded`, `droppedCodes` (`string[]`) | Aetherkin ecology telemetry, Guild Bounties, stats trackers |
| `fangforge:crown-capture` | Outbound (Server) | `entityId`, `species`, `scale`, `crownTier`, `breaks`, `captureTool`, `huntGrade`, `playerUid`, `droppedCodes` (`string[]`) | Kin & Craft Hunter Guild Capture Bounties, Aetherkin stewardship telemetry |
| `fangforge:crown-record` | Outbound (Server) | `species`, `scale`, `lengthBlocks`, `crownTier`, `hunterName`, `playerUid`, `day`, `x`, `y`, `z`, `trophyCode` | Kin & Craft village gossip/bounties, server hunt chronicles |

### C. Worked Example: Zero-DLL Bridge in Aetherkin (`AetherFangForgeBridge.cs`)

```csharp
// Inside Aetherkin (ExecuteOrder = 0.5) — zero reference to FangAndForge.dll!
if (api.ModLoader.IsModEnabled("fangforge") &&
    api.ObjectCache.TryGetValue("fangforge.weaponTraits", out var obj) &&
    obj is Dictionary<string, Action<ITreeAttribute>> traits)
{
    traits["aetherkin:temporal_stability_on_kill"] = ctx =>
    {
        if (ctx.GetString("trigger") != "kill") return;
        var attacker = api.World.GetEntityById(ctx.GetLong("attackerId"));
        if (attacker == null) return;
        double stab = attacker.WatchedAttributes.GetDouble("temporalStability", 1.0);
        attacker.WatchedAttributes.SetDouble("temporalStability", Math.Min(1.0, stab + ctx.GetDouble("value", 0.015)));
    };
}
```
