using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace FangAndForge
{
    /// <summary>
    /// Fang &amp; Forge ModSystem — standalone Monster Hunter carving, Crown-size drops, upgradable gear,
    /// armor set bonuses, and zero-dependency JSON pack registry for Vintage Story 1.22+.
    /// Runs before extension mods (ExecuteOrder = 0.2) so external bridges can register hooks cleanly.
    /// </summary>
    public sealed class FangForgeSystem : ModSystem
    {
        public const string RegistryCacheKey = "fangforge.registry";
        public const string WeaponTraitsCacheKey = "fangforge.weaponTraits";
        public const string ArmorBonusesCacheKey = "fangforge.armorBonuses";
        public const string InfusionSpellsCacheKey = "fangforge.infusionSpells";

        readonly FangForgeRegistry registry = new();
        readonly HashSet<string> loggedAutoMatched = new(StringComparer.OrdinalIgnoreCase);
        ICoreServerAPI sapi;

        public override double ExecuteOrder() => 0.2;

        public static FangForgeRegistry GetRegistry(ICoreAPI api) =>
            api?.ObjectCache != null && api.ObjectCache.TryGetValue(RegistryCacheKey, out var obj)
                ? obj as FangForgeRegistry
                : null;

        public override void Start(ICoreAPI api)
        {
            base.Start(api);
            api.ObjectCache[RegistryCacheKey] = registry;
            api.ObjectCache[WeaponTraitsCacheKey] = new Dictionary<string, Action<ITreeAttribute>>(StringComparer.OrdinalIgnoreCase);
            api.ObjectCache[ArmorBonusesCacheKey] = new Dictionary<string, Action<ITreeAttribute>>(StringComparer.OrdinalIgnoreCase);
            api.ObjectCache[InfusionSpellsCacheKey] = new Dictionary<string, Action<ITreeAttribute>>(StringComparer.OrdinalIgnoreCase);

            api.RegisterCollectibleBehaviorClass("fangforgeweapon", typeof(CollectibleBehaviorFangWeapon));
            api.RegisterCollectibleBehaviorClass("fangforgearmor", typeof(CollectibleBehaviorFangArmor));
            api.RegisterCollectibleBehaviorClass("fangforgetrophy", typeof(CollectibleBehaviorFangTrophy));
            api.RegisterEntityBehaviorClass("fangforgearmorsets", typeof(EntityBehaviorFangArmorSets));
            api.RegisterEntityBehaviorClass("fangforgemonstercombat", typeof(EntityBehaviorMonsterCombat));

            RegisterBuiltInHooks(api);
            api.Logger.Notification("[fangforge] Core engine initialized on {0} (zero-DLL pack & hook buses ready).", api.Side);
        }

        public override void AssetsFinalize(ICoreAPI api)
        {
            base.AssetsFinalize(api);
            registry.LoadAll(api);
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            base.StartServerSide(api);
            sapi = api;
            api.Event.OnEntitySpawn += OnEntityActive;
            api.Event.OnEntityLoaded += OnEntityActive;
            api.Event.OnEntityDeath += OnEntityDeath;
            api.Event.PlayerNowPlaying += OnPlayerPlaying;
        }

        void OnPlayerPlaying(IServerPlayer player)
        {
            var pe = player?.Entity;
            if (pe == null) return;
            if (pe.GetBehavior<EntityBehaviorFangArmorSets>() == null)
            {
                pe.AddBehavior(new EntityBehaviorFangArmorSets(pe));
            }
        }

        void OnEntityActive(Entity entity)
        {
            if (entity == null || !entity.Alive || entity.Code == null) return;
            if (entity.GetBehavior<EntityBehaviorCrownHarvest>() != null) return;

            string code = entity.Code.ToString();
            var prof = registry.FindDropProfile(code);
            if (prof == null)
            {
                // Layer 3 Zero-Config Universal Archetype Auto-Matcher for unknown 3rd-party creature mods!
                prof = FangForgeAutoMatcher.TryClassifyUnknownEntity(entity, registry);
                if (prof != null && loggedAutoMatched.Add(code))
                {
                    sapi?.Logger.Notification("[fangforge] Auto-matched 3rd-party creature {0} -> {1} (override anytime via ModConfig/fangforge/packs/)", code, prof.Family);
                }
            }
            if (prof == null) return;

            entity.AddBehavior(new EntityBehaviorCrownHarvest(entity, prof));
            if (entity.GetBehavior<EntityBehaviorMonsterCombat>() == null)
            {
                entity.AddBehavior(new EntityBehaviorMonsterCombat(entity, prof));
            }
        }

        void OnEntityDeath(Entity entity, DamageSource damageSource)
        {
            if (entity == null || damageSource == null) return;
            var attacker = damageSource.GetCauseEntity() as EntityAgent;
            var weaponStack = attacker?.RightHandItemSlot?.Itemstack;
            if (weaponStack?.Collectible?.Code == null || !weaponStack.Collectible.HasBehavior<CollectibleBehaviorFangWeapon>()) return;

            string wcode = weaponStack.Collectible.Code.ToString();
            if (!registry.WeaponLines.TryGetValue(wcode, out var line) || line.InnateTraits == null) return;
            if (!sapi.ObjectCache.TryGetValue(WeaponTraitsCacheKey, out var obj) ||
                obj is not Dictionary<string, Action<ITreeAttribute>> traits) return;

            int rank = CollectibleBehaviorFangWeapon.GetRank(weaponStack);
            foreach (var tr in line.InnateTraits)
            {
                if (tr.Type != "customHook" || string.IsNullOrEmpty(tr.HookId)) continue;
                if (!traits.TryGetValue(tr.HookId, out var handler)) continue;

                var ctx = new TreeAttribute();
                ctx.SetLong("attackerId", attacker.EntityId);
                ctx.SetLong("targetId", entity.EntityId);
                ctx.SetString("weaponCode", wcode);
                ctx.SetInt("rank", rank);
                ctx.SetDouble("value", tr.Value);
                ctx.SetString("trigger", "kill");
                try { handler(ctx); } catch { /* isolate external hook */ }
            }
        }

        static void RegisterBuiltInHooks(ICoreAPI api)
        {
            if (api.ObjectCache[WeaponTraitsCacheKey] is Dictionary<string, Action<ITreeAttribute>> traits)
            {
                traits["fangforge:rustbane_stability"] = ctx =>
                {
                    if (ctx.GetString("trigger") != "kill") return;
                    var ent = api.World?.GetEntityById(ctx.GetLong("attackerId"));
                    if (ent == null) return;
                    double stab = ent.WatchedAttributes.GetDouble("temporalStability", 1.0);
                    ent.WatchedAttributes.SetDouble("temporalStability", Math.Min(1.0, stab + ctx.GetDouble("value", 0.02)));
                };
            }

            if (api.ObjectCache[ArmorBonusesCacheKey] is Dictionary<string, Action<ITreeAttribute>> armorHooks)
            {
                armorHooks["fangforge:ursine_warmth_3pc"] = ctx =>
                {
                    var pl = api.World?.PlayerByUid(ctx.GetString("playerUid"))?.Entity;
                    if (pl == null) return;
                    // Gentle winter resilience: keeps Ursine Warplate wearers sturdy in freezing blizzards
                    double temp = pl.WatchedAttributes.GetDouble("bodyTemp", 37.0);
                    if (temp < 36.2) pl.WatchedAttributes.SetDouble("bodyTemp", Math.Min(36.8, temp + 0.12));
                };
            }
        }
    }
}
