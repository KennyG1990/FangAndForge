using System;
using System.Collections.Generic;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace FangAndForge
{
    [ProtoContract]
    public sealed class ModConfigPacksPacket
    {
        [ProtoMember(1)]
        public string[] RawPackJsons { get; set; } = Array.Empty<string>();
    }

    /// <summary>
    /// Fang &amp; Forge ModSystem — standalone Monster Hunter World-style combat hit-zones, carving,
    /// Crown-size drops, upgradable physical &amp; explosive hunter gear, armor set bonuses,
    /// and zero-dependency JSON pack registry for Vintage Story 1.22+.
    /// Runs before extension mods (ExecuteOrder = 0.2) so external bridges can register hooks cleanly.
    /// </summary>
    public sealed class FangForgeSystem : ModSystem
    {
        public const string RegistryCacheKey = "fangforge.registry";
        public const string WeaponTraitsCacheKey = "fangforge.weaponTraits";
        public const string ArmorBonusesCacheKey = "fangforge.armorBonuses";
        public const string PacksChannelName = "fangforge:packs";

        readonly FangForgeRegistry registry = new();
        readonly HashSet<string> loggedAutoMatched = new(StringComparer.OrdinalIgnoreCase);
        ICoreServerAPI sapi;
        ICoreClientAPI capi;
        IServerNetworkChannel serverChannel;

        public override double ExecuteOrder() => 0.2;

        public static FangForgeRegistry GetRegistry(ICoreAPI api) =>
            api?.ObjectCache != null && api.ObjectCache.TryGetValue(RegistryCacheKey, out var obj)
                ? obj as FangForgeRegistry
                : null;

        public static bool IsVillagerLinkDisabled(ICoreAPI api)
        {
            if (api?.ObjectCache == null) return false;
            if (!api.ObjectCache.TryGetValue("villagers.off", out var obj) || obj == null) return false;
            if (obj is bool b) return b;
            if (obj is IEnumerable<string> set)
            {
                foreach (var entry in set)
                {
                    if (string.Equals(entry, "fangforge", StringComparison.OrdinalIgnoreCase)) return true;
                }
                return false;
            }
            if (obj is string s) return s.Contains("fangforge", StringComparison.OrdinalIgnoreCase);
            return false;
        }

        public static ItemStack ResolveAttackWeaponStack(DamageSource damageSource)
        {
            if (damageSource == null) return null;
            if (damageSource.SourceEntity is EntityProjectile proj)
            {
                if (proj.WeaponStack?.Collectible?.HasBehavior<CollectibleBehaviorFangWeapon>() == true)
                    return proj.WeaponStack;
                if (proj.ProjectileStack?.Collectible?.HasBehavior<CollectibleBehaviorFangWeapon>() == true)
                    return proj.ProjectileStack;
            }
            var attacker = damageSource.GetCauseEntity() as EntityAgent;
            var hand = attacker?.RightHandItemSlot?.Itemstack;
            return hand?.Collectible?.HasBehavior<CollectibleBehaviorFangWeapon>() == true ? hand : null;
        }

        public override void Start(ICoreAPI api)
        {
            base.Start(api);
            api.ObjectCache[RegistryCacheKey] = registry;
            api.ObjectCache[WeaponTraitsCacheKey] = new Dictionary<string, Action<ITreeAttribute>>(StringComparer.OrdinalIgnoreCase);
            api.ObjectCache[ArmorBonusesCacheKey] = new Dictionary<string, Action<ITreeAttribute>>(StringComparer.OrdinalIgnoreCase);

            api.RegisterBlockClass("BlockTrophyPlaque", typeof(BlockTrophyPlaque));
            api.RegisterBlockEntityClass("FangForgeTrophyPlaque", typeof(BlockEntityTrophyPlaque));
            api.RegisterBlockClass("BlockUpgradeAnvil", typeof(BlockUpgradeAnvil));
            api.RegisterBlockEntityClass("FangForgeUpgradeAnvil", typeof(BlockEntityUpgradeAnvil));
            api.RegisterBlockClass("BlockSnareTrap", typeof(BlockSnareTrap));
            api.RegisterBlockEntityClass("FangForgeSnareTrap", typeof(BlockEntitySnareTrap));
            api.RegisterItemClass("ItemHunterBomb", typeof(ItemHunterBomb));
            api.RegisterItemClass("ItemHunterBola", typeof(ItemHunterBola));
            api.RegisterItemClass("ItemHarpoonGun", typeof(ItemHarpoonGun));
            api.RegisterItemClass("ItemHarpoonBolt", typeof(ItemHarpoonBolt));
            api.RegisterCollectibleBehaviorClass("fangforgeweapon", typeof(CollectibleBehaviorFangWeapon));
            api.RegisterCollectibleBehaviorClass("fangforgearmor", typeof(CollectibleBehaviorFangArmor));
            api.RegisterCollectibleBehaviorClass("fangforgetrophy", typeof(CollectibleBehaviorFangTrophy));
            api.RegisterEntityBehaviorClass("fangforgearmorsets", typeof(EntityBehaviorFangArmorSets));
            api.RegisterEntityBehaviorClass("fangforgecrownharvest", typeof(EntityBehaviorCrownHarvest));
            api.RegisterEntityBehaviorClass("fangforgemonstercombat", typeof(EntityBehaviorMonsterCombat));

            RegisterBuiltInHooks(api);
            api.Logger.Notification("[fangforge] Core engine initialized on {0} (zero-DLL pack & ordnance engine ready).", api.Side);
        }

        public override void AssetsFinalize(ICoreAPI api)
        {
            base.AssetsFinalize(api);
            registry.LoadAll(api);
            if (api?.World?.Collectibles != null)
            {
                foreach (var coll in api.World.Collectibles)
                {
                    if (coll?.CollectibleBehaviors == null) continue;
                    foreach (var bh in coll.CollectibleBehaviors)
                    {
                        if (bh is CollectibleBehaviorFangWeapon wb) wb.EnsureApi(api);
                        else if (bh is CollectibleBehaviorFangArmor ab) ab.EnsureApi(api);
                    }
                }
            }
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            base.StartServerSide(api);
            sapi = api;
            serverChannel = api.Network.RegisterChannel(PacksChannelName)
                .RegisterMessageType<ModConfigPacksPacket>();

            if (IsVillagerLinkDisabled(api))
            {
                api.Logger.Notification("[fangforge] Resting — switched off via Kin & Craft Linked Mods (villagers.off).");
                return;
            }

            api.Event.OnEntitySpawn += e => OnEntityActive(e, isLoaded: false, isServer: true);
            api.Event.OnEntityLoaded += e => OnEntityActive(e, isLoaded: true, isServer: true);
            api.Event.OnEntityDeath += OnEntityDeath;
            api.Event.PlayerNowPlaying += OnPlayerPlaying;
            api.Event.PlayerRespawn += OnPlayerEnsureArmorBehavior;
            FangForgeHarpoonManager.Start(api);

            if (api.ModLoader.IsModEnabled("kinandcraft"))
            {
                api.Logger.Notification("[fangforge] Kin & Craft (kinandcraft) detected — Guild Hunter, Monster Blacksmith & Trophy Armorer trades and Crown record hooks active.");
            }
            if (FangForgeAtlasBridge.IsInstalled(api))
            {
                api.Logger.Notification("[fangforge] Atlas Core detected (atlasphysics.api) — zero-DLL two-way harpoon rope & vessel tug-of-war active.");
            }
        }

        public override void Dispose()
        {
            FangForgeHarpoonManager.Clear();
            FangForgeAtlasBridge.ClearCache();
            base.Dispose();
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            base.StartClientSide(api);
            capi = api;
            api.Network.RegisterChannel(PacksChannelName)
                .RegisterMessageType<ModConfigPacksPacket>()
                .SetMessageHandler<ModConfigPacksPacket>(OnReceiveSyncedPacks);

            if (IsVillagerLinkDisabled(api))
            {
                api.Logger.Notification("[fangforge] Client hooks resting — switched off via Kin & Craft Linked Mods (villagers.off).");
                return;
            }

            api.Event.OnEntitySpawn += e => OnEntityActive(e, isLoaded: false, isServer: false);
            api.Event.OnEntityLoaded += e => OnEntityActive(e, isLoaded: true, isServer: false);
        }

        void OnReceiveSyncedPacks(ModConfigPacksPacket pkt)
        {
            if (capi == null || pkt == null) return;
            registry.ApplySyncedModConfigPacks(capi, pkt.RawPackJsons);
        }

        static void OnPlayerEnsureArmorBehavior(IServerPlayer player)
        {
            var pe = player?.Entity;
            if (pe != null && pe.SidedProperties?.Behaviors != null && pe.GetBehavior<EntityBehaviorFangArmorSets>() == null)
            {
                pe.AddBehavior(new EntityBehaviorFangArmorSets(pe));
                pe.CacheServerBehaviors();
            }
        }

        void OnPlayerPlaying(IServerPlayer player)
        {
            OnPlayerEnsureArmorBehavior(player);
            if (serverChannel != null)
            {
                var arr = new string[registry.ServerModConfigRawJson.Count];
                for (int i = 0; i < arr.Length; i++) arr[i] = registry.ServerModConfigRawJson[i];
                serverChannel.SendPacket(new ModConfigPacksPacket { RawPackJsons = arr }, player);
            }
        }

        void OnEntityActive(Entity entity, bool isLoaded, bool isServer)
        {
            if (entity == null || entity.Code == null || entity.SidedProperties?.Behaviors == null) return;

            // Attach armor set evaluator to every server-side player entity immediately on spawn/load
            // (so set bonuses work before PlayerNowPlaying finishes and survive respawns cleanly).
            if (isServer && entity is EntityPlayer ep)
            {
                if (ep.GetBehavior<EntityBehaviorFangArmorSets>() == null)
                {
                    ep.AddBehavior(new EntityBehaviorFangArmorSets(ep));
                    ep.CacheServerBehaviors();
                }
                return;
            }

            string code = entity.Code.ToString();
            var prof = registry.FindDropProfile(code);
            if (prof == null)
            {
                // Layer 3 Zero-Config Universal Archetype Auto-Matcher for unknown 3rd-party creature mods!
                prof = FangForgeAutoMatcher.TryClassifyUnknownEntity(entity, registry);
                if (isServer && prof != null && loggedAutoMatched.Add(code))
                {
                    sapi?.Logger.Notification("[fangforge] Auto-matched 3rd-party creature {0} -> {1} (override anytime via ModConfig/fangforge/packs/)", code, prof.Family);
                }
            }
            if (prof == null) return;

            bool addedAny = false;
            // Attach CrownHarvest even on dead corpses loaded from disk so players never lose carve loot on reload!
            // Roll genetic Crown scale on any LIVE entity lacking fangforgeScale (including chunk-worldgen OnEntityLoaded!).
            if (entity.GetBehavior<EntityBehaviorCrownHarvest>() == null)
            {
                bool allowRollNewScale = isServer && entity.Alive;
                entity.AddBehavior(new EntityBehaviorCrownHarvest(entity, prof, allowRollNewScale));
                addedAny = true;
            }

            // Attach combat mechanics only to living creatures (both server and client for live HUD tooltips!)
            if (entity.Alive && entity.GetBehavior<EntityBehaviorMonsterCombat>() == null)
            {
                entity.AddBehavior(new EntityBehaviorMonsterCombat(entity, prof));
                addedAny = true;
            }

            if (isServer && addedAny)
            {
                entity.CacheServerBehaviors();
            }
        }

        void OnEntityDeath(Entity entity, DamageSource damageSource)
        {
            if (entity == null || damageSource == null) return;
            var attacker = damageSource.GetCauseEntity() as EntityAgent;
            var weaponStack = ResolveAttackWeaponStack(damageSource);
            if (attacker == null || weaponStack?.Collectible?.Code == null) return;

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
                    if (pl == null || !pl.Alive || pl.SidedProperties?.Behaviors == null) return;
                    // Use native EntityBehaviorBodyTemperature safely (never corrupting the WatchedAttributes["bodyTemp"] tree!)
                    var bt = pl.GetBehavior<EntityBehaviorBodyTemperature>();
                    if (bt != null && bt.CurBodyTemperature < 36.4f)
                    {
                        bt.CurBodyTemperature = Math.Min(36.9f, bt.CurBodyTemperature + 0.14f);
                    }
                };

                armorHooks["fangforge:stalker_sprint_3pc"] = ctx =>
                {
                    var pl = api.World?.PlayerByUid(ctx.GetString("playerUid"))?.Entity;
                    if (pl == null || !pl.Alive || pl.SidedProperties?.Behaviors == null) return;
                    // Pack-Stalker endurance: offset sprinting fatigue gently via native EntityBehaviorHunger
                    var hunger = pl.GetBehavior<EntityBehaviorHunger>();
                    if (hunger != null && pl.Controls.Sprint && hunger.Saturation < hunger.MaxSaturation * 0.92f)
                    {
                        hunger.Saturation = Math.Min(hunger.MaxSaturation, hunger.Saturation + 0.65f);
                    }
                };

                armorHooks["fangforge:clockwork_stability_3pc"] = ctx =>
                {
                    var pl = api.World?.PlayerByUid(ctx.GetString("playerUid"))?.Entity;
                    if (pl == null || !pl.Alive) return;
                    // Gearheart Anchor: passively damp temporal stability drain during rifts & storms
                    double stab = pl.WatchedAttributes.GetDouble("temporalStability", 1.0);
                    if (stab < 0.995)
                    {
                        pl.WatchedAttributes.SetDouble("temporalStability", Math.Min(1.0, stab + 0.008));
                    }
                };

                armorHooks["fangforge:tusker_grit_3pc"] = ctx =>
                {
                    var pl = api.World?.PlayerByUid(ctx.GetString("playerUid"))?.Entity;
                    if (pl == null || !pl.Alive || pl.SidedProperties?.Behaviors == null) return;
                    // Unstoppable Boar: sturdy battle-grit stamina recovery when wearing heavy brigandine
                    var hunger = pl.GetBehavior<EntityBehaviorHunger>();
                    if (hunger != null && hunger.Saturation < hunger.MaxSaturation * 0.85f)
                    {
                        hunger.Saturation = Math.Min(hunger.MaxSaturation, hunger.Saturation + 0.45f);
                    }
                };

                armorHooks["fangforge:monarch_stride_3pc"] = ctx =>
                {
                    var pl = api.World?.PlayerByUid(ctx.GetString("playerUid"))?.Entity;
                    if (pl == null || !pl.Alive || pl.SidedProperties?.Behaviors == null) return;
                    // Winter Sovereign: high-pass cold resilience via native EntityBehaviorBodyTemperature
                    var bt = pl.GetBehavior<EntityBehaviorBodyTemperature>();
                    if (bt != null && bt.CurBodyTemperature < 36.5f)
                    {
                        bt.CurBodyTemperature = Math.Min(36.9f, bt.CurBodyTemperature + 0.12f);
                    }
                };
            }
        }
    }
}
