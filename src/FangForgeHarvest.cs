using System;
using System.Collections.Generic;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace FangAndForge
{
    public enum CrownTier
    {
        Mini = 0,
        None = 1,
        Prime = 2,
        Silver = 3,
        Gold = 4,
        Ancient = 5
    }

    /// <summary>
    /// Zero-Harmony Monster Hunter carving &amp; dynamic Crown-size loot behavior implementing VS 1.22's
    /// native IHarvestableDrops interface. Works seamlessly on BOTH vanilla VS beasts/horrors (using
    /// fangforgeScale / animalWeight) AND modded creatures like Aetherkin (reading live aetherScale).
    /// </summary>
    public sealed class EntityBehaviorCrownHarvest : EntityBehavior, IHarvestableDrops
    {
        public const string AttrScale = "fangforgeScale";
        public const string AttrPartBreak = "fangforgePartBreak";
        public const string AttrPartBreakType = "fangforgePartBreakType";
        public const string AttrDroppedOnDeath = "fangforgeDropped";

        readonly DropProfile profile;
        float lastAppliedScale = -1f;

        public DropProfile Profile => profile;

        public EntityBehaviorCrownHarvest(Entity entity, DropProfile profile) : base(entity)
        {
            this.profile = profile;
            InitializeScaleIfNeeded();
        }

        public override string PropertyName() => "fangforgecrownharvest";

        void InitializeScaleIfNeeded()
        {
            if (profile?.ScaleConfig == null || entity?.Api == null) return;
            var sc = profile.ScaleConfig;

            // Never overwrite an external growth mod's scale (e.g., Aetherkin's aetherScale)
            if (entity.WatchedAttributes.HasAttribute("aetherScale")) return;
            if (!string.IsNullOrEmpty(sc.ScaleAttr) && sc.ScaleAttr != AttrScale && entity.WatchedAttributes.HasAttribute(sc.ScaleAttr)) return;

            if (entity.Api.Side == EnumAppSide.Server && !entity.WatchedAttributes.HasAttribute(AttrScale))
            {
                double u = entity.World.Rand.NextDouble();
                // Slight bell-curve bias with exciting rare Mini & Gold Crown outliers
                double shaped = (u + entity.World.Rand.NextDouble()) * 0.5;
                if (u < 0.08) shaped = u * 0.4;       // ~8% Mini Crown chance
                else if (u > 0.90) shaped = 0.85 + (u - 0.90) * 1.5; // ~10% Gold Crown chance

                float rolled = GameMath.Clamp(
                    (float)(sc.MinSpawnScale + shaped * (sc.MaxSpawnScale - sc.MinSpawnScale)),
                    0.75f,
                    Math.Max(sc.MaxSpawnScale, sc.MaxScale)
                );
                entity.WatchedAttributes.SetFloat(AttrScale, rolled);
                entity.WatchedAttributes.MarkPathDirty(AttrScale);
            }

            ApplyVanillaVisualScale();
        }

        void ApplyVanillaVisualScale()
        {
            if (entity.WatchedAttributes.HasAttribute("aetherScale")) return; // Owned by Aetherkin
            float s = entity.WatchedAttributes.GetFloat(AttrScale, 1.0f);
            if (Math.Abs(s - lastAppliedScale) < 0.005f || entity.Properties?.Client == null) return;
            lastAppliedScale = s;
            entity.Properties.Client.Size = s;
        }

        public float ResolveScale()
        {
            if (entity.WatchedAttributes.HasAttribute("aetherScale"))
                return entity.WatchedAttributes.GetFloat("aetherScale", 1.0f);

            string pref = profile?.ScaleConfig?.ScaleAttr;
            if (!string.IsNullOrEmpty(pref) && entity.WatchedAttributes.HasAttribute(pref))
                return entity.WatchedAttributes.GetFloat(pref, 1.0f);

            if (entity.WatchedAttributes.HasAttribute(AttrScale))
                return entity.WatchedAttributes.GetFloat(AttrScale, 1.0f);

            if (entity.WatchedAttributes.HasAttribute("animalWeight"))
                return 0.85f + entity.WatchedAttributes.GetFloat("animalWeight", 1.0f) * 0.25f;

            return 1.0f;
        }

        public CrownTier EvaluateCrown(float scale)
        {
            var sc = profile?.ScaleConfig ?? new ScaleConfig();
            if (sc.Indeterminate && scale >= sc.GoldThreshold && sc.GoldThreshold >= 3.5f) return CrownTier.Ancient;
            if (scale >= sc.GoldThreshold) return CrownTier.Gold;
            if (scale >= sc.SilverThreshold) return CrownTier.Silver;
            if (scale <= sc.MiniThreshold) return CrownTier.Mini;
            float mid = (sc.MinSpawnScale + sc.MaxSpawnScale) * 0.52f;
            return scale >= mid ? CrownTier.Prime : CrownTier.None;
        }

        public bool IsBondedAnimal()
        {
            string owner = entity.WatchedAttributes.GetString("aetherOwnerUid", "");
            return !string.IsNullOrEmpty(owner);
        }

        public override void OnEntityReceiveDamage(DamageSource damageSource, ref float damage)
        {
            base.OnEntityReceiveDamage(damageSource, ref damage);
            if (entity.Api.Side != EnumAppSide.Server || damage <= 0f) return;

            var hp = entity.GetBehavior<EntityBehaviorHealth>();
            float maxHp = hp?.MaxHealth ?? 20f;
            bool heavyStrike = damage >= Math.Max(4.5f, maxHp * 0.24f);
            bool bluntOrPierce = damageSource?.Type is EnumDamageType.BluntAttack or EnumDamageType.PiercingAttack;

            if ((heavyStrike || (bluntOrPierce && damage >= maxHp * 0.16f)) &&
                !entity.WatchedAttributes.GetBool(AttrPartBreak, false))
            {
                entity.WatchedAttributes.SetBool(AttrPartBreak, true);
                string kind = damageSource?.Type switch
                {
                    EnumDamageType.BluntAttack => "blunt",
                    EnumDamageType.PiercingAttack => "pierce",
                    _ => "slash"
                };
                entity.WatchedAttributes.SetString(AttrPartBreakType, kind);
                entity.WatchedAttributes.MarkPathDirty(AttrPartBreak);

                if (damageSource?.GetCauseEntity() is EntityPlayer ep && ep.Player is IServerPlayer sp)
                {
                    sp.SendMessage(0, $"[Fang & Forge] Part Break! ({entity.GetName()} — bonus carve unlocked)", EnumChatType.Notification);
                }
            }
        }

        public override void OnEntityDeath(DamageSource damageSourceForDeath)
        {
            base.OnEntityDeath(damageSourceForDeath);
            if (entity.Api.Side != EnumAppSide.Server || profile == null) return;
            if (!profile.DropOnDeathIfNotHarvestable) return;

            // Entities without native EntityBehaviorHarvestable (e.g., Locusts & Bells) drop directly on death!
            if (entity.GetBehavior<EntityBehaviorHarvestable>() != null) return;
            if (entity.WatchedAttributes.GetBool(AttrDroppedOnDeath, false)) return;
            entity.WatchedAttributes.SetBool(AttrDroppedOnDeath, true);

            IPlayer killer = (damageSourceForDeath?.GetCauseEntity() as EntityPlayer)?.Player;
            var stacks = RollLoot(killer, knifeTier: 2);
            foreach (var st in stacks)
            {
                entity.World.SpawnItemEntity(st, entity.Pos.XYZ.Add(0, 0.45, 0));
            }
        }

        public ItemStack[] GetHarvestableDrops(IWorldAccessor world, BlockPos pos, IPlayer byPlayer)
        {
            if (profile == null || entity.Api.Side != EnumAppSide.Server) return Array.Empty<ItemStack>();
            int knifeTier = byPlayer?.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Collectible?.ToolTier ?? 1;
            return RollLoot(byPlayer, knifeTier);
        }

        /// <summary>Capture / Subdue reward pool: boosts pristine hides/pelts, intact glands/organs, and gems!</summary>
        public ItemStack[] RollCaptureLoot(IPlayer byPlayer)
        {
            if (profile == null || entity.Api.Side != EnumAppSide.Server) return Array.Empty<ItemStack>();
            var rand = entity.World.Rand;
            float scale = ResolveScale();
            CrownTier crown = EvaluateCrown(scale);
            var results = new List<ItemStack>();
            var codes = new List<string>();

            var source = (profile.CombatProfile?.CaptureDrops != null && profile.CombatProfile.CaptureDrops.Count > 0)
                ? profile.CombatProfile.CaptureDrops
                : profile.Drops;

            foreach (var entry in source)
            {
                if (!PassesGate(entry, crown, scale, bonded: false)) continue;
                bool isDelicate = entry.Code.Contains("pelt") || entry.Code.Contains("hide") || entry.Code.Contains("silk") ||
                                  entry.Code.Contains("gland") || entry.Code.Contains("sac") || entry.Code.Contains("lens") ||
                                  entry.Code.Contains("bladder") || entry.Code.Contains("gem") || entry.Code.Contains("pearl");
                float mult = isDelicate ? 1.55f : 0.85f;
                if (rand.NextDouble() > Math.Min(1.0f, entry.Chance * mult)) continue;

                int qty = entry.QtyMin == entry.QtyMax ? entry.QtyMin : rand.Next(entry.QtyMin, entry.QtyMax + 1);
                if (isDelicate && entry.Rarity is "common" or "uncommon") qty = Math.Max(1, (int)Math.Ceiling(qty * 1.35f));
                AddDrop(results, codes, entry, qty, scale, crown, byPlayer);
            }

            // Reward hunters who broke parts before capturing with a bonus Bone/Marrow Armor Sphere!
            int brokenCount = entity.GetBehavior<EntityBehaviorMonsterCombat>()?.BrokenParts.Count ?? 0;
            if (brokenCount >= 1)
            {
                string sphereCode = brokenCount >= 2 ? "fangforge:armorsphere-marrow" : "fangforge:armorsphere-bone";
                AddDrop(results, codes, new DropEntry { Code = sphereCode, Rarity = "uncommon", QtyMin = 1, QtyMax = 1, Chance = 1f }, 1, scale, crown, byPlayer);
            }
            return results.ToArray();
        }

        public void StampTrophy(ItemStack stack, IPlayer byPlayer)
        {
            if (stack == null || profile == null) return;
            float scale = ResolveScale();
            CrownTier crown = EvaluateCrown(scale);
            float len = (profile.ScaleConfig?.BaseLengthBlocks ?? 1.6f) * scale;
            stack.Attributes.SetString("fangforgeRecordSpecies", entity.Code?.ToString() ?? "");
            stack.Attributes.SetFloat("fangforgeRecordScale", scale);
            stack.Attributes.SetFloat("fangforgeRecordLength", len);
            stack.Attributes.SetString("fangforgeRecordCrown", CrownLabel(crown));
            stack.Attributes.SetString("fangforgeRecordHunter", byPlayer?.PlayerName ?? "Hunter");
            stack.Attributes.SetDouble("fangforgeRecordDay", entity.World.Calendar?.TotalDays ?? 0.0);
        }

        ItemStack[] RollLoot(IPlayer byPlayer, int knifeTier)
        {
            var rand = entity.World.Rand;
            float scale = ResolveScale();
            CrownTier crown = EvaluateCrown(scale);
            bool bonded = profile.SuppressCrownOnBonded && IsBondedAnimal();
            bool partBreak = entity.WatchedAttributes.GetBool(AttrPartBreak, false);

            float yieldMult = crown switch
            {
                CrownTier.Ancient => 2.00f,
                CrownTier.Gold => 1.75f,
                CrownTier.Silver => 1.45f,
                CrownTier.Prime => 1.20f,
                CrownTier.Mini => 0.90f,
                _ => 1.00f
            };
            float rareMult = crown switch
            {
                CrownTier.Ancient => 2.60f,
                CrownTier.Gold => 2.10f,
                CrownTier.Silver => 1.65f,
                CrownTier.Prime => 1.25f,
                CrownTier.Mini => 1.15f,
                _ => 1.00f
            };

            // Knife tier bonus (Iron/Meteoric = +12%, Steel+ = +22%)
            if (knifeTier >= 5) rareMult *= 1.22f;
            else if (knifeTier >= 4) rareMult *= 1.12f;

            // Kill-Quality bonus from EntityBehaviorMonsterCombat (clean / fracture / temporal_purge / scorched)
            string quality = entity.WatchedAttributes.GetString(EntityBehaviorMonsterCombat.AttrKillQuality, "clean");
            int elderTier = entity.WatchedAttributes.GetInt("aetherElderTier", 0);
            var combat = entity.GetBehavior<EntityBehaviorMonsterCombat>();
            int brokenCount = combat?.BrokenParts.Count ?? (partBreak ? 1 : 0);

            var results = new List<ItemStack>();
            var droppedCodes = new List<string>();
            int pulls = Math.Max(1, profile.CarvePulls);

            for (int p = 0; p < pulls; p++)
            {
                foreach (var entry in profile.Drops)
                {
                    if (!PassesGate(entry, crown, scale, bonded)) continue;
                    bool isRare = entry.Rarity is "rare" or "mantle" or "ancient";
                    float qMod = 1.0f;
                    bool isDelicate = entry.Code.Contains("pelt") || entry.Code.Contains("silk") || entry.Code.Contains("gland") || entry.Code.Contains("sac") || entry.Code.Contains("lens");
                    bool isHard = entry.Code.Contains("horn") || entry.Code.Contains("antler") || entry.Code.Contains("marrow") || entry.Code.Contains("plate") || entry.Code.Contains("skull");
                    if (quality == "clean" && isDelicate) qMod = 1.30f;
                    else if (quality == "fracture" && isHard) qMod = 1.35f;
                    else if (quality == "scorched" && isDelicate) qMod = 0.65f;
                    else if (quality == "temporal_purge" && (entry.Code.Contains("resonator") || entry.Code.Contains("coregem") || entry.Code.Contains("gearheart"))) qMod = 1.30f;

                    float effChance = Math.Min(1.0f, entry.Chance * (isRare ? rareMult : 1.0f) * qMod);
                    if (rand.NextDouble() > effChance) continue;

                    int baseQty = entry.QtyMin == entry.QtyMax
                        ? entry.QtyMin
                        : rand.Next(entry.QtyMin, entry.QtyMax + 1);
                    int qty = isRare ? baseQty : Math.Max(1, (int)Math.Round(baseQty * (p == 0 ? yieldMult : 0.75f)));
                    AddDrop(results, droppedCodes, entry, qty, scale, crown, byPlayer);
                }
            }

            if (partBreak && !bonded && profile.PartBreakDrops != null)
            {
                foreach (var pb in profile.PartBreakDrops)
                {
                    if (!PassesGate(pb, crown, scale, bonded)) continue;
                    if (rand.NextDouble() > pb.Chance) continue;
                    int qty = pb.QtyMin == pb.QtyMax ? pb.QtyMin : rand.Next(pb.QtyMin, pb.QtyMax + 1);
                    AddDrop(results, droppedCodes, pb, Math.Max(1, qty), scale, crown, byPlayer);
                }
            }

            // Elder Multi-Break Bonus Cache (breaking 2+ parts on a Prime/Elder/Ancient rewards Armor Spheres!)
            if (!bonded && brokenCount >= 2)
            {
                string sphere = (elderTier >= 2 || crown >= CrownTier.Gold)
                    ? "fangforge:armorsphere-crown"
                    : "fangforge:armorsphere-marrow";
                int qty = brokenCount >= 3 ? 2 : 1;
                AddDrop(results, droppedCodes, new DropEntry { Code = sphere, Rarity = "rare", QtyMin = qty, QtyMax = qty, Chance = 1f }, qty, scale, crown, byPlayer);
            }

            // Publish fangforge:crown-carve event
            if (entity.Api is ICoreServerAPI sapi)
            {
                var ev = new TreeAttribute();
                ev.SetLong("entityId", entity.EntityId);
                ev.SetString("species", entity.Code?.ToString() ?? "");
                ev.SetFloat("scale", scale);
                ev.SetString("crownTier", CrownLabel(crown));
                ev.SetBool("partBreak", partBreak);
                ev.SetInt("knifeTier", knifeTier);
                ev.SetString("playerUid", byPlayer?.PlayerUID ?? "");
                ev.SetBool("isBonded", bonded);
                ev.SetStringArray("droppedCodes", droppedCodes.ToArray());
                sapi.Event.PushEvent("fangforge:crown-carve", ev);

                if (byPlayer is IServerPlayer sp && results.Count > 0)
                {
                    string crownTag = crown is CrownTier.Ancient or CrownTier.Gold or CrownTier.Silver or CrownTier.Mini
                        ? $" [{FormatCrownName(crown)} · {scale:0.00}×]"
                        : "";
                    string pbTag = partBreak ? " + Part Break" : "";
                    sp.SendMessage(0, $"[Fang & Forge] Carved {results.Count} hunt material stack(s) from {entity.GetName()}{crownTag}{pbTag}.", EnumChatType.Notification);
                }
            }

            return results.ToArray();
        }

        void AddDrop(List<ItemStack> results, List<string> codes, DropEntry entry, int qty, float scale, CrownTier crown, IPlayer byPlayer)
        {
            var loc = new AssetLocation(entry.Code);
            CollectibleObject obj = (CollectibleObject)entity.World.GetItem(loc) ?? entity.World.GetBlock(loc);
            if (obj == null) return;

            var stack = new ItemStack(obj, qty);
            if (entry.StampTrophyRecord)
            {
                float len = (profile.ScaleConfig?.BaseLengthBlocks ?? 1.6f) * scale;
                stack.Attributes.SetString("fangforgeRecordSpecies", entity.Code?.ToString() ?? "");
                stack.Attributes.SetFloat("fangforgeRecordScale", scale);
                stack.Attributes.SetFloat("fangforgeRecordLength", len);
                stack.Attributes.SetString("fangforgeRecordCrown", CrownLabel(crown));
                stack.Attributes.SetString("fangforgeRecordHunter", byPlayer?.PlayerName ?? "Hunter");
                stack.Attributes.SetDouble("fangforgeRecordDay", entity.World.Calendar?.TotalDays ?? 0.0);

                if (entity.Api is ICoreServerAPI sapi)
                {
                    var rec = new TreeAttribute();
                    rec.SetString("species", entity.Code?.ToString() ?? "");
                    rec.SetFloat("scale", scale);
                    rec.SetFloat("lengthBlocks", len);
                    rec.SetString("crownTier", CrownLabel(crown));
                    rec.SetString("hunterName", byPlayer?.PlayerName ?? "Hunter");
                    rec.SetString("playerUid", byPlayer?.PlayerUID ?? "");
                    rec.SetDouble("day", entity.World.Calendar?.TotalDays ?? 0.0);
                    rec.SetDouble("x", entity.Pos.X);
                    rec.SetDouble("y", entity.Pos.Y);
                    rec.SetDouble("z", entity.Pos.Z);
                    rec.SetString("trophyCode", entry.Code);
                    sapi.Event.PushEvent("fangforge:crown-record", rec);
                }
            }

            results.Add(stack);
            codes.Add(entry.Code);
        }

        static bool PassesGate(DropEntry entry, CrownTier crown, float scale, bool bonded)
        {
            if (bonded && entry.Rarity is "mantle" or "ancient") return false;
            if (entry.MinScale > 0f && scale < entry.MinScale) return false;
            return (entry.MinCrown?.ToLowerInvariant()) switch
            {
                "ancient" => crown >= CrownTier.Ancient,
                "gold" => crown >= CrownTier.Gold,
                "silver" => crown >= CrownTier.Silver,
                "prime" => crown >= CrownTier.Prime,
                _ => true
            };
        }

        public static string CrownLabel(CrownTier c) => c switch
        {
            CrownTier.Ancient => "ancient",
            CrownTier.Gold => "gold",
            CrownTier.Silver => "silver",
            CrownTier.Mini => "mini",
            CrownTier.Prime => "prime",
            _ => "none"
        };

        public static string FormatCrownName(CrownTier c) => c switch
        {
            CrownTier.Ancient => "Ancient Gold Crown",
            CrownTier.Gold => "Gold Crown",
            CrownTier.Silver => "Silver Crown",
            CrownTier.Mini => "Mini Gold Crown",
            CrownTier.Prime => "Prime",
            _ => "Standard"
        };

        public override void GetInfoText(StringBuilder infotext)
        {
            base.GetInfoText(infotext);
            if (profile == null) return;
            float s = ResolveScale();
            CrownTier c = EvaluateCrown(s);
            if (c is CrownTier.Ancient or CrownTier.Gold or CrownTier.Silver or CrownTier.Mini)
            {
                infotext.AppendLine($"Hunt Crown: {FormatCrownName(c)} ({s:0.00}×)");
            }
            if (entity.WatchedAttributes.GetBool(AttrPartBreak, false))
            {
                infotext.AppendLine("Part Break: Ready for Bonus Carve");
            }
        }
    }
}
