using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace FangAndForge
{
    /// <summary>
    /// Layer 3 Zero-Config Universal Archetype Auto-Matcher:
    /// When a player installs ANY third-party Vintage Story creature mod that has no bespoke
    /// `config/fangforge/packs/*.json` or `ModConfig/fangforge/packs/*.json` profile yet,
    /// Fang &amp; Forge automatically classifies sturdy wild creatures by Habitat, Tags, MaxHealth,
    /// and EntityCode into one of 5 cached Universal Hunt Archetypes — requiring positive
    /// creature/harvestable signals so friendly 3rd-party NPCs are never turned into loot targets!
    /// </summary>
    public static class FangForgeAutoMatcher
    {
        static readonly string[] ExcludedKeywords =
        {
            "player", "trader", "villager", "resident", "npc", "human", "seraph", "guard", "merchant",
            "boat", "raft", "projectile", "arrow", "spear", "thrown", "item", "mannequin", "dummy",
            "elevator", "butterfly", "grub", "worm", "bee", "chicken", "hare", "baby", "cub", "pup",
            "calf", "lamb", "piglet", "hacked", "tamewolf"
        };

        static readonly Dictionary<string, DropProfile> CachedArchetypes = new(StringComparer.OrdinalIgnoreCase)
        {
            ["archetype:temporal-horror"] = BuildUniversalArchetypeProfile("archetype:temporal-horror", 2, false, 2.0f),
            ["archetype:sky-stalker"] = BuildUniversalArchetypeProfile("archetype:sky-stalker", 2, true, 3.2f),
            ["archetype:armored-titan"] = BuildUniversalArchetypeProfile("archetype:armored-titan", 2, false, 3.0f),
            ["archetype:apex-predator"] = BuildUniversalArchetypeProfile("archetype:apex-predator", 1, false, 1.8f),
            ["archetype:great-beast"] = BuildUniversalArchetypeProfile("archetype:great-beast", 1, false, 2.0f),
        };

        public static DropProfile TryClassifyUnknownEntity(Entity entity, FangForgeRegistry registry)
        {
            if (entity?.Code == null || entity.Properties == null) return null;
            string fullCode = entity.Code.ToString().ToLowerInvariant();
            if (entity.Code.Domain is "game" or "kinandcraft" or "villagersample") return null;

            for (int i = 0; i < ExcludedKeywords.Length; i++)
            {
                if (fullCode.Contains(ExcludedKeywords[i], StringComparison.Ordinal)) return null;
            }

            var hp = entity.GetBehavior<EntityBehaviorHealth>();
            float maxHp = hp?.MaxHealth ?? 0f;
            if (maxHp < 12f) return null;

            bool HasAnyTag(params string[] names)
            {
                if (entity.Api?.EntityTagRegistry == null) return false;
                for (int i = 0; i < names.Length; i++)
                {
                    if (entity.Api.EntityTagRegistry.TryCreateTagSet(out var mask, new[] { names[i] }.AsSpan()) == TagRegistryError.None &&
                        entity.Properties.Tags.Overlaps(mask))
                    {
                        return true;
                    }
                }
                return false;
            }

            // Positive creature guard: require animal/huntable/horror tag OR native harvestable behavior
            // so friendly 3rd-party humanoid NPCs or decorative entities are NEVER misclassified!
            bool isConfirmedCreature = HasAnyTag("animal", "huntable", "ferocious", "predator", "rust-creature", "mechanical")
                                       || entity.GetBehavior<EntityBehaviorHarvestable>() != null;
            if (!isConfirmedCreature) return null;

            bool isHorror = HasAnyTag("rust-creature", "mechanical")
                            || fullCode.Contains("drifter") || fullCode.Contains("horror") || fullCode.Contains("golem") || fullCode.Contains("clockwork");
            bool isAir = entity.Properties.Habitat == EnumHabitat.Air
                         || HasAnyTag("habitat-air")
                         || fullCode.Contains("dragon") || fullCode.Contains("wyvern") || fullCode.Contains("griffin");
            bool isHeavy = maxHp >= 45f || entity.Properties.Weight >= 220f;
            bool isPredator = HasAnyTag("ferocious", "predator")
                              || fullCode.Contains("wolf") || fullCode.Contains("cat") || fullCode.Contains("tiger")
                              || fullCode.Contains("lion") || fullCode.Contains("bear") || fullCode.Contains("raptor") || fullCode.Contains("shark");

            string archetypeKey = isHorror
                ? "archetype:temporal-horror"
                : isAir
                    ? "archetype:sky-stalker"
                    : isHeavy
                        ? "archetype:armored-titan"
                        : isPredator
                            ? "archetype:apex-predator"
                            : "archetype:great-beast";

            return CachedArchetypes[archetypeKey];
        }

        static DropProfile BuildUniversalArchetypeProfile(string archetypeKey, int pulls, bool isAir, float baseLength)
        {
            var zones = isAir
                ? new[] { "head", "wings", "tail", "carapace", "core" }
                : new[] { "head", "tail", "carapace", "limbs", "core" };

            var drops = archetypeKey switch
            {
                "archetype:temporal-horror" => new List<DropEntry>
                {
                    new() { Code = "fangforge:horror-carapace", Rarity = "common", QtyMin = 1, QtyMax = 3, Chance = 1.0f },
                    new() { Code = "fangforge:horror-sinew", Rarity = "common", QtyMin = 1, QtyMax = 2, Chance = 0.85f },
                    new() { Code = "fangforge:horror-resonator", Rarity = "uncommon", QtyMin = 1, QtyMax = 1, Chance = 0.55f },
                    new() { Code = "fangforge:horror-ichor", Rarity = "rare", QtyMin = 1, QtyMax = 1, Chance = 0.35f },
                    new() { Code = "fangforge:horror-gearheart", Rarity = "mantle", QtyMin = 1, QtyMax = 1, Chance = 0.20f, MinCrown = "silver", StampTrophyRecord = true },
                    new() { Code = "fangforge:horror-coregem", Rarity = "ancient", QtyMin = 1, QtyMax = 1, Chance = 0.24f, MinCrown = "gold" },
                },
                "archetype:armored-titan" or "archetype:sky-stalker" => new List<DropEntry>
                {
                    new() { Code = "fangforge:bear-thickhide", Rarity = "common", QtyMin = 2, QtyMax = 3, Chance = 1.0f },
                    new() { Code = "fangforge:bear-ridgeclaw", Rarity = "uncommon", QtyMin = 1, QtyMax = 2, Chance = 0.78f },
                    new() { Code = "fangforge:bear-fang", Rarity = "uncommon", QtyMin = 1, QtyMax = 2, Chance = 0.70f },
                    new() { Code = "fangforge:bear-marrow", Rarity = "rare", QtyMin = 1, QtyMax = 1, Chance = 0.42f },
                    new() { Code = "fangforge:bear-skullplate", Rarity = "mantle", QtyMin = 1, QtyMax = 1, Chance = 0.22f, MinCrown = "silver", StampTrophyRecord = true },
                    new() { Code = "fangforge:ungulate-monarchheart", Rarity = "ancient", QtyMin = 1, QtyMax = 1, Chance = 0.25f, MinCrown = "gold" },
                },
                "archetype:apex-predator" => new List<DropEntry>
                {
                    new() { Code = "fangforge:canid-pelt", Rarity = "common", QtyMin = 1, QtyMax = 3, Chance = 1.0f },
                    new() { Code = "fangforge:canid-packsinew", Rarity = "common", QtyMin = 1, QtyMax = 2, Chance = 0.90f },
                    new() { Code = "fangforge:canid-alphafang", Rarity = "uncommon", QtyMin = 1, QtyMax = 2, Chance = 0.68f },
                    new() { Code = "fangforge:canid-howlsac", Rarity = "rare", QtyMin = 1, QtyMax = 1, Chance = 0.36f },
                    new() { Code = "fangforge:canid-alphamantle", Rarity = "mantle", QtyMin = 1, QtyMax = 1, Chance = 0.22f, MinCrown = "silver", StampTrophyRecord = true },
                },
                _ => new List<DropEntry>
                {
                    new() { Code = "fangforge:ungulate-primehide", Rarity = "common", QtyMin = 1, QtyMax = 3, Chance = 1.0f },
                    new() { Code = "fangforge:ungulate-marrow", Rarity = "uncommon", QtyMin = 1, QtyMax = 2, Chance = 0.68f },
                    new() { Code = "fangforge:ungulate-ramhorn", Rarity = "rare", QtyMin = 1, QtyMax = 1, Chance = 0.38f, StampTrophyRecord = true },
                    new() { Code = "fangforge:ungulate-crownantler", Rarity = "mantle", QtyMin = 1, QtyMax = 1, Chance = 0.24f, MinCrown = "silver", StampTrophyRecord = true },
                }
            };

            return new DropProfile
            {
                Family = archetypeKey,
                CarvePulls = pulls,
                SuppressCrownOnBonded = true,
                DropOnDeathIfNotHarvestable = true,
                ScaleConfig = new ScaleConfig
                {
                    ScaleAttr = "fangforgeScale",
                    MinSpawnScale = 0.88f,
                    MaxSpawnScale = 1.24f,
                    MaxScale = 1.32f,
                    BaseLengthBlocks = baseLength,
                    SilverThreshold = 1.15f,
                    GoldThreshold = 1.21f,
                    MiniThreshold = 0.90f
                },
                Drops = drops,
                PartBreakDrops = new List<DropEntry>
                {
                    new() { Code = "fangforge:armorsphere-bone", Rarity = "uncommon", QtyMin = 1, QtyMax = 1, Chance = 1.0f }
                },
                CombatProfile = new CombatProfile
                {
                    BreakableZones = zones,
                    Weaknesses = archetypeKey switch
                    {
                        "archetype:temporal-horror" => new[] { "blunt" },
                        "archetype:sky-stalker" => new[] { "pierce" },
                        "archetype:armored-titan" => new[] { "blunt", "pierce" },
                        "archetype:apex-predator" => new[] { "slash" },
                        _ => new[] { "pierce", "slash" }
                    },
                    ZoneBreakDrops = new Dictionary<string, List<DropEntry>>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["head"] = new() { new DropEntry { Code = drops[Math.Min(2, drops.Count - 1)].Code, QtyMin = 1, QtyMax = 2, Chance = 1.0f } },
                        ["tail"] = new() { new DropEntry { Code = drops[0].Code, QtyMin = 1, QtyMax = 2, Chance = 1.0f } }
                    }
                }
            };
        }
    }
}
