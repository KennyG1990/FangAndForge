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
    /// fangforgeScale / animalWeight) AND modded creatures like Aetherkin (reading live aetherScale),
    /// across both server and client sides and across corpse save/reload!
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

        public EntityBehaviorCrownHarvest(Entity entity, DropProfile profile, bool allowRollNewScale = true) : base(entity)
        {
            this.profile = profile;
            InitializeScaleIfNeeded(allowRollNewScale);

            if (entity.Api?.Side == EnumAppSide.Client)
            {
                entity.WatchedAttributes.RegisterModifiedListener(AttrScale, ApplyVanillaVisualScale);
            }
        }

        public override string PropertyName() => "fangforgecrownharvest";

        void InitializeScaleIfNeeded(bool allowRollNewScale)
        {
            if (profile?.ScaleConfig == null || entity?.Api == null) return;
            var sc = profile.ScaleConfig;

            // Never overwrite an external growth mod's scale (e.g., Aetherkin's aetherScale)
            if (entity.WatchedAttributes.HasAttribute("aetherScale")) return;
            if (!string.IsNullOrEmpty(sc.ScaleAttr) && sc.ScaleAttr != AttrScale && entity.WatchedAttributes.HasAttribute(sc.ScaleAttr)) return;

            if (allowRollNewScale && entity.Api.Side == EnumAppSide.Server && !entity.WatchedAttributes.HasAttribute(AttrScale))
            {
                double u = entity.World.Rand.NextDouble();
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

        public void ApplyVanillaVisualScale()
        {
            if (entity.WatchedAttributes.HasAttribute("aetherScale")) return; // Owned by Aetherkin
            if (!entity.WatchedAttributes.HasAttribute(AttrScale)) return;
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

        public bool IsDomesticatedLivestock() =>
            entity.WatchedAttributes.GetInt("generation", 0) >= 3;

        public bool ShouldSuppressCrownDrops() =>
            (profile != null && profile.SuppressCrownOnBonded && IsBondedAnimal()) || IsDomesticatedLivestock();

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

        /// <summary>Evaluates transparent Hunt Grade (C -> B -> A -> S -> S+) per combat rewards spec.</summary>
        public static string EvaluateHuntGrade(CrownTier crown, int brokenCount, string killQuality, bool isCapture, bool hadHunterDeath, out int score)
        {
            int pts = 30; // Base adult hunt completed
            pts += Math.Min(4, Math.Max(0, brokenCount)) * 20; // +20 per distinct part broken (cap +80)
            if (isCapture || killQuality is "clean" or "fracture" or "temporal_purge") pts += 15;
            if (!hadHunterDeath) pts += 15;
            pts += crown switch
            {
                CrownTier.Ancient => 50,
                CrownTier.Gold => 35,
                CrownTier.Silver => 20,
                CrownTier.Mini => 15,
                _ => 0
            };
            score = pts;
            if (pts >= 130) return "S+";
            if (pts >= 100) return "S";
            if (pts >= 75) return "A";
            if (pts >= 50) return "B";
            return "C";
        }

        /// <summary>Capture / Subdue reward pool: boosts pristine hides/pelts, intact glands/organs, and gems!</summary>
        public ItemStack[] RollCaptureLoot(IPlayer byPlayer) =>
            RollCaptureLoot(byPlayer, out _, out _, out _);

        public ItemStack[] RollCaptureLoot(IPlayer byPlayer, out string[] droppedCodesOut, out string huntGradeOut, out int huntScoreOut)
        {
            droppedCodesOut = Array.Empty<string>();
            huntGradeOut = "B";
            huntScoreOut = 50;
            if (profile == null || entity.Api.Side != EnumAppSide.Server) return Array.Empty<ItemStack>();
            var rand = entity.World.Rand;
            float scale = ResolveScale();
            bool suppressCrown = ShouldSuppressCrownDrops();
            CrownTier crown = suppressCrown ? CrownTier.None : EvaluateCrown(scale);
            var results = new List<ItemStack>();
            var codes = new List<string>();

            var source = (profile.CombatProfile?.CaptureDrops != null && profile.CombatProfile.CaptureDrops.Count > 0)
                ? profile.CombatProfile.CaptureDrops
                : profile.Drops;

            EvaluateCarveJewelBonuses(byPlayer, out _, out float jewelRareMult);

            foreach (var entry in source)
            {
                if (!PassesGate(entry, crown, scale, bonded: suppressCrown)) continue;
                // Capture vs Slay split: skull trophies strictly require Slay (0% on live capture)
                if (entry.Code.Contains("skull", StringComparison.OrdinalIgnoreCase)) continue;

                bool isDelicate = entry.Code.Contains("pelt") || entry.Code.Contains("hide") || entry.Code.Contains("silk") ||
                                  entry.Code.Contains("membrane") || entry.Code.Contains("gland") || entry.Code.Contains("sac") ||
                                  entry.Code.Contains("lens") || entry.Code.Contains("bladder") || entry.Code.Contains("gem") ||
                                  entry.Code.Contains("pearl");
                bool isSkeletal = !isDelicate && (entry.Code.Contains("bone") || entry.Code.Contains("marrow") ||
                                  entry.Code.Contains("plate") || entry.Code.Contains("carapace") || entry.Code.Contains("hoof"));
                bool isRare = entry.Rarity is "rare" or "mantle" or "ancient";
                float mult = (isDelicate ? 1.55f : (isSkeletal ? 0.45f : 0.85f)) * (isRare ? jewelRareMult : 1.0f);
                if (rand.NextDouble() > Math.Min(1.0f, entry.Chance * mult)) continue;

                int qty = entry.QtyMin == entry.QtyMax ? entry.QtyMin : rand.Next(entry.QtyMin, entry.QtyMax + 1);
                if (isDelicate && entry.Rarity is "common" or "uncommon") qty = Math.Max(1, (int)Math.Ceiling(qty * 1.35f));
                AddDropMerged(results, codes, entry, qty, scale, crown, byPlayer);
            }

            var combat = entity.GetBehavior<EntityBehaviorMonsterCombat>();
            int brokenCount = combat?.BrokenParts.Count ?? 0;
            bool hadDeath = combat?.HadHunterDeath ?? false;
            string killQuality = entity.WatchedAttributes.GetString(EntityBehaviorMonsterCombat.AttrKillQuality, "clean");
            huntGradeOut = EvaluateHuntGrade(crown, brokenCount, killQuality, isCapture: true, hadHunterDeath: hadDeath, out huntScoreOut);

            // Reward hunters for part breaks / high Hunt Grade with the best single Armor Sphere tier
            if (!suppressCrown)
            {
                string sphereCode = null;
                if (huntGradeOut == "S+") sphereCode = "fangforge:armorsphere-crown";
                else if (huntGradeOut == "S" || brokenCount >= 2) sphereCode = "fangforge:armorsphere-marrow";
                else if (huntGradeOut == "A" || brokenCount >= 1) sphereCode = "fangforge:armorsphere-bone";

                if (sphereCode != null)
                {
                    AddDropMerged(results, codes, new DropEntry { Code = sphereCode, Rarity = "uncommon", QtyMin = 1, QtyMax = 1, Chance = 1f }, 1, scale, crown, byPlayer);
                }
            }
            droppedCodesOut = codes.ToArray();
            return results.ToArray();
        }

        public void StampTrophy(ItemStack stack, IPlayer byPlayer)
        {
            if (stack == null || profile == null) return;
            float scale = ResolveScale();
            CrownTier crown = ShouldSuppressCrownDrops() ? CrownTier.None : EvaluateCrown(scale);
            float len = (profile.ScaleConfig?.BaseLengthBlocks ?? 1.6f) * scale;
            stack.Attributes.SetString("fangforgeRecordSpecies", entity.Code?.ToString() ?? "");
            stack.Attributes.SetFloat("fangforgeRecordScale", scale);
            stack.Attributes.SetFloat("fangforgeRecordLength", len);
            stack.Attributes.SetString("fangforgeRecordCrown", CrownLabel(crown));
            stack.Attributes.SetString("fangforgeRecordHunter", byPlayer?.PlayerName ?? "Hunter");
            stack.Attributes.SetDouble("fangforgeRecordDay", entity.World.Calendar?.TotalDays ?? 0.0);
        }

        void EvaluateCarveJewelBonuses(IPlayer byPlayer, out int bonusPulls, out float rareBonusMult)
        {
            bonusPulls = 0;
            rareBonusMult = 1.0f;
            var ep = byPlayer?.Entity;
            var reg = FangForgeSystem.GetRegistry(entity?.Api);
            if (ep == null || reg == null || reg.Jewels.Count == 0) return;

            double rawPulls = 0.0;
            float mult = 1.0f;

            void AccumJewel(string jcode)
            {
                if (string.IsNullOrEmpty(jcode)) return;
                if (!reg.Jewels.TryGetValue(jcode, out var jdef) || jdef.Traits == null) return;
                foreach (var tr in jdef.Traits)
                {
                    if (!string.Equals(tr.Type, "carveBonus", StringComparison.OrdinalIgnoreCase)) continue;
                    if (tr.Value > 0.0) rawPulls += tr.Value;
                    if (tr.Multiplier > 0.1f) mult *= tr.Multiplier;
                }
            }

            void ScanWeapon(ItemStack st)
            {
                if (st?.Collectible == null) return;
                foreach (var jc in CollectibleBehaviorFangWeapon.GetSockets(st))
                    AccumJewel(jc);
            }

            ScanWeapon(ep.RightHandItemSlot?.Itemstack);
            ScanWeapon(ep.LeftHandItemSlot?.Itemstack);

            var charInv = byPlayer.InventoryManager?.GetOwnInventory(Vintagestory.API.Config.GlobalConstants.characterInvClassName);
            if (charInv != null)
            {
                foreach (var slot in charInv)
                {
                    var ast = slot?.Itemstack;
                    if (ast?.Collectible == null) continue;
                    string armorSock = CollectibleBehaviorFangArmor.GetSocket(ast);
                    if (!string.IsNullOrEmpty(armorSock))
                        AccumJewel(armorSock);
                }
            }

            bonusPulls = GameMath.Clamp((int)Math.Round(rawPulls), 0, 2);
            rareBonusMult = GameMath.Clamp(mult, 1.0f, 1.45f);
        }

        ItemStack[] RollLoot(IPlayer byPlayer, int knifeTier)
        {
            var rand = entity.World.Rand;
            float scale = ResolveScale();
            bool bonded = ShouldSuppressCrownDrops();
            CrownTier crown = bonded ? CrownTier.None : EvaluateCrown(scale);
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

            // Socketed Butcher's Edge / Monarch Crown Trophy Jewel carve bonuses (held or worn Lv 3+ armor!)
            EvaluateCarveJewelBonuses(byPlayer, out int jewelBonusPulls, out float jewelRareMult);
            rareMult *= jewelRareMult;

            string quality = entity.WatchedAttributes.GetString(EntityBehaviorMonsterCombat.AttrKillQuality, "clean");
            int elderTier = entity.WatchedAttributes.GetInt("aetherElderTier", 0);
            var combat = entity.GetBehavior<EntityBehaviorMonsterCombat>();
            string[] brokenList = combat != null && combat.BrokenParts.Count > 0
                ? System.Linq.Enumerable.ToArray(combat.BrokenParts)
                : ParseBrokenPartsAttr();
            int brokenCount = brokenList.Length > 0 ? brokenList.Length : (partBreak ? 1 : 0);
            bool hadDeath = combat?.HadHunterDeath ?? entity.WatchedAttributes.GetBool(EntityBehaviorMonsterCombat.AttrHunterDied, false);
            string huntGrade = EvaluateHuntGrade(crown, brokenCount, quality, isCapture: false, hadHunterDeath: hadDeath, out int huntScore);

            var results = new List<ItemStack>();
            var droppedCodes = new List<string>();
            int pulls = Math.Max(1, profile.CarvePulls) + jewelBonusPulls;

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
                    AddDropMerged(results, droppedCodes, entry, qty, scale, crown, byPlayer);
                }
            }

            if (partBreak && !bonded && profile.PartBreakDrops != null)
            {
                foreach (var pb in profile.PartBreakDrops)
                {
                    if (!PassesGate(pb, crown, scale, bonded)) continue;
                    if (rand.NextDouble() > pb.Chance) continue;
                    int qty = pb.QtyMin == pb.QtyMax ? pb.QtyMin : rand.Next(pb.QtyMin, pb.QtyMax + 1);
                    AddDropMerged(results, droppedCodes, pb, Math.Max(1, qty), scale, crown, byPlayer);
                }
            }

            // Pack-defined Elder Multi-Break Bonuses (COMBAT_REWARDS_AND_MATERIALS.md §1C / §5)
            bool grantedElderPackBonus = false;
            if (!bonded && profile.CombatProfile?.ElderBreakBonuses != null && profile.CombatProfile.ElderBreakBonuses.Count > 0)
            {
                foreach (var eb in profile.CombatProfile.ElderBreakBonuses)
                {
                    if (eb?.Drops == null || scale < eb.MinScale || brokenCount < eb.MinBreaks) continue;
                    int countBefore = results.Count;
                    int totalBefore = 0;
                    for (int i = 0; i < results.Count; i++) totalBefore += results[i].StackSize;
                    foreach (var drop in eb.Drops)
                    {
                        if (!PassesGate(drop, crown, scale, bonded)) continue;
                        if (rand.NextDouble() > drop.Chance) continue;
                        int qty = drop.QtyMin == drop.QtyMax ? drop.QtyMin : rand.Next(drop.QtyMin, drop.QtyMax + 1);
                        AddDropMerged(results, droppedCodes, drop, Math.Max(1, qty), scale, crown, byPlayer);
                    }
                    int totalAfter = 0;
                    for (int i = 0; i < results.Count; i++) totalAfter += results[i].StackSize;
                    if (results.Count > countBefore || totalAfter > totalBefore)
                    {
                        grantedElderPackBonus = true;
                    }
                }
            }

            // Elder Multi-Break & Hunt Grade Armor Sphere Bonus (best single tier, never double-dipped!)
            if (!bonded && !grantedElderPackBonus)
            {
                string sphere = null;
                int qty = 1;
                if (huntGrade == "S+" || (brokenCount >= 2 && (elderTier >= 2 || crown >= CrownTier.Gold)))
                {
                    sphere = "fangforge:armorsphere-crown";
                    qty = brokenCount >= 3 ? 2 : 1;
                }
                else if (huntGrade == "S" || brokenCount >= 2)
                {
                    sphere = "fangforge:armorsphere-marrow";
                    qty = brokenCount >= 3 ? 2 : 1;
                }
                else if (huntGrade == "A")
                {
                    sphere = "fangforge:armorsphere-bone";
                }

                if (sphere != null)
                {
                    AddDropMerged(results, droppedCodes, new DropEntry { Code = sphere, Rarity = "rare", QtyMin = qty, QtyMax = qty, Chance = 1f }, qty, scale, crown, byPlayer);
                }
            }

            // Publish fangforge:crown-carve event with full PLUGIN_API.md contract fields
            if (entity.Api is ICoreServerAPI sapi)
            {
                var ev = new TreeAttribute();
                ev.SetLong("entityId", entity.EntityId);
                ev.SetString("species", entity.Code?.ToString() ?? "");
                ev.SetFloat("scale", scale);
                ev.SetString("crownTier", CrownLabel(crown));
                ev.SetBool("partBreak", partBreak);
                ev.SetStringArray("breaks", brokenList);
                ev.SetInt("brokenPartCount", brokenCount);
                ev.SetString("killQuality", quality);
                ev.SetString("huntGrade", huntGrade);
                ev.SetInt("huntScore", huntScore);
                ev.SetInt("knifeTier", knifeTier);
                ev.SetString("playerUid", byPlayer?.PlayerUID ?? "");
                ev.SetBool("isBonded", bonded);
                ev.SetStringArray("droppedCodes", droppedCodes.ToArray());
                if (!FangForgeSystem.IsVillagerLinkDisabled(sapi))
                {
                    sapi.Event.PushEvent("fangforge:crown-carve", ev);
                }

                if (byPlayer is IServerPlayer sp && results.Count > 0)
                {
                    string crownTag = crown is CrownTier.Ancient or CrownTier.Gold or CrownTier.Silver or CrownTier.Mini
                        ? $" [{FormatCrownName(crown)} · {scale:0.00}×]"
                        : "";
                    string pbTag = partBreak ? " + Part Break" : "";
                    sp.SendMessage(0, $"[Fang & Forge] Carved {results.Count} hunt material stack(s) from {entity.GetName()}{crownTag}{pbTag} [Grade {huntGrade}].", EnumChatType.Notification);
                }
            }

            return results.ToArray();
        }

        string[] ParseBrokenPartsAttr()
        {
            string raw = entity.WatchedAttributes.GetString(EntityBehaviorMonsterCombat.AttrBrokenParts, "");
            if (string.IsNullOrWhiteSpace(raw)) return Array.Empty<string>();
            var list = new List<string>();
            foreach (var p in raw.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                string trimmed = p.Trim();
                if (!string.IsNullOrEmpty(trimmed)) list.Add(trimmed);
            }
            return list.ToArray();
        }

        void AddDropMerged(List<ItemStack> results, List<string> codes, DropEntry entry, int qty, float scale, CrownTier crown, IPlayer byPlayer)
        {
            var loc = new AssetLocation(entry.Code);
            CollectibleObject obj = (CollectibleObject)entity.World.GetItem(loc) ?? entity.World.GetBlock(loc);
            if (obj == null) return;

            if (!codes.Contains(entry.Code)) codes.Add(entry.Code);

            // Merge stackable non-trophy drops across multi-pull carves so Sovereign Wyrms drop crisp stacks!
            if (!entry.StampTrophyRecord)
            {
                int remaining = qty;
                int maxStack = Math.Max(1, obj.MaxStackSize);
                for (int i = 0; i < results.Count && remaining > 0; i++)
                {
                    var existing = results[i];
                    if (existing.Collectible != obj) continue;
                    if (existing.Attributes.HasAttribute("fangforgeRecordSpecies")) continue;
                    int room = maxStack - existing.StackSize;
                    if (room <= 0) continue;
                    int add = Math.Min(room, remaining);
                    existing.StackSize += add;
                    remaining -= add;
                }
                while (remaining > 0)
                {
                    int take = Math.Min(maxStack, remaining);
                    results.Add(new ItemStack(obj, take));
                    remaining -= take;
                }
                return;
            }

            var stack = new ItemStack(obj, qty);
            StampTrophy(stack, byPlayer);

            if (entity.Api is ICoreServerAPI sapi && !FangForgeSystem.IsVillagerLinkDisabled(sapi))
            {
                float len = (profile.ScaleConfig?.BaseLengthBlocks ?? 1.6f) * scale;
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

            results.Add(stack);
        }

        static bool PassesGate(DropEntry entry, CrownTier crown, float scale, bool bonded)
        {
            if (bonded && (entry.Rarity is "mantle" or "ancient" || entry.StampTrophyRecord)) return false;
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
            if (!ShouldSuppressCrownDrops())
            {
                float s = ResolveScale();
                CrownTier c = EvaluateCrown(s);
                if (c is CrownTier.Ancient or CrownTier.Gold or CrownTier.Silver or CrownTier.Mini)
                {
                    infotext.AppendLine($"Hunt Crown: {FormatCrownName(c)} ({s:0.00}×)");
                }
            }
            if (entity.WatchedAttributes.GetBool(AttrPartBreak, false))
            {
                infotext.AppendLine("Part Break: Ready for Bonus Carve");
            }
        }
    }
}
