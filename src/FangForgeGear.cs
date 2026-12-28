using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace FangAndForge
{
    /// <summary>
    /// Generic Monster Hunter upgradable weapon &amp; socketed Jewel behavior (`fangforgeweapon`).
    /// Supports Rank I-IV upgrades in grid recipes (preserving durability ratio &amp; refusing
    /// wasted upgrades past Rank IV), socketable Trophy Jewels (never silently destroying full
    /// sockets), native GetAttackPower scaling, dynamic durability scaling, and zero-DLL custom hooks.
    /// </summary>
    public sealed class CollectibleBehaviorFangWeapon : CollectibleBehavior
    {
        public const string AttrRank = "fangforgeRank";
        public const string AttrSockets = "fangforgeSockets";
        public const string AttrForgedBy = "fangforgeForgedBy";

        ICoreAPI api;

        public CollectibleBehaviorFangWeapon(CollectibleObject collObj) : base(collObj) { }

        public override void OnLoaded(ICoreAPI api)
        {
            base.OnLoaded(api);
            this.api = api;
        }

        /// <summary>
        /// Ensures behavior API binding even on vanilla subclasses like <see cref="Vintagestory.GameContent.ItemBow"/>
        /// whose <c>OnLoaded</c> omits <c>base.OnLoaded(api)</c>.
        /// </summary>
        internal void EnsureApi(ICoreAPI api)
        {
            if (this.api == null && api != null) this.api = api;
        }

        public static int GetRank(ItemStack stack) =>
            GameMath.Clamp(stack?.Attributes?.GetInt(AttrRank, 1) ?? 1, 1, 4);

        public static string[] GetSockets(ItemStack stack) =>
            (stack?.Attributes?[AttrSockets] as StringArrayAttribute)?.value ?? Array.Empty<string>();

        int GetMaxSocketsForRank(ItemStack stack, int rank)
        {
            var line = FangForgeSystem.GetRegistry(api)?.WeaponLines.TryGetValue(collObj.Code?.ToString() ?? "", out var wl) == true ? wl : null;
            var rdef = line?.Ranks?.FirstOrDefault(r => r.Rank == rank);
            return rdef?.Sockets ?? Math.Min(3, rank);
        }

        public override float GetAttackPower(ItemStack itemstack, float baseAttackPower, ref EnumHandling bhHandling)
        {
            int rank = GetRank(itemstack);
            var line = FangForgeSystem.GetRegistry(api)?.WeaponLines.TryGetValue(collObj.Code?.ToString() ?? "", out var wl) == true ? wl : null;
            var rdef = line?.Ranks?.FirstOrDefault(r => r.Rank == rank);
            if (rdef != null && rdef.Damage > 0f)
            {
                bhHandling = EnumHandling.PreventDefault;
                return rdef.Damage;
            }
            if (rank > 1)
            {
                bhHandling = EnumHandling.PreventDefault;
                return baseAttackPower * (1.0f + (rank - 1) * 0.16f);
            }
            return base.GetAttackPower(itemstack, baseAttackPower, ref bhHandling);
        }

        public override int GetMaxDurability(ItemStack itemstack, int durability, ref EnumHandling bhHandling)
        {
            int rank = GetRank(itemstack);
            var line = FangForgeSystem.GetRegistry(api)?.WeaponLines.TryGetValue(collObj.Code?.ToString() ?? "", out var wl) == true ? wl : null;
            var rdef = line?.Ranks?.FirstOrDefault(r => r.Rank == rank);
            if (rdef != null && rdef.Durability > 0)
            {
                bhHandling = EnumHandling.PreventDefault;
                return rdef.Durability;
            }
            if (rank > 1)
            {
                bhHandling = EnumHandling.PreventDefault;
                return (int)Math.Round(durability * (1.0 + (rank - 1) * 0.45));
            }
            return base.GetMaxDurability(itemstack, durability, ref bhHandling);
        }

        static void ClassifyInputs(ItemSlot[] allInputSlots, out ItemSlot weaponSlot, out ItemSlot jewelSlot, out ItemSlot upgradeSlot)
        {
            weaponSlot = null;
            jewelSlot = null;
            upgradeSlot = null;
            if (allInputSlots == null) return;
            foreach (var slot in allInputSlots)
            {
                var st = slot?.Itemstack;
                if (st?.Collectible == null) continue;
                string code = st.Collectible.Code?.ToString() ?? "";
                if (st.Collectible.HasBehavior<CollectibleBehaviorFangWeapon>()) weaponSlot = slot;
                else if (code.Contains(":jewel-", StringComparison.OrdinalIgnoreCase)) jewelSlot = slot;
                else if (code.Contains("armorsphere-", StringComparison.OrdinalIgnoreCase) ||
                         code.Contains("crown", StringComparison.OrdinalIgnoreCase) ||
                         code.Contains("mantle", StringComparison.OrdinalIgnoreCase) ||
                         code.Contains("gem", StringComparison.OrdinalIgnoreCase) ||
                         code.Contains("heart", StringComparison.OrdinalIgnoreCase))
                {
                    upgradeSlot = slot;
                }
            }
        }

        public override void OnCreatedByCrafting(ItemSlot[] allInputSlots, ItemSlot outputSlot, IRecipeBase byRecipe, ref EnumHandling bhHandling)
        {
            base.OnCreatedByCrafting(allInputSlots, outputSlot, byRecipe, ref bhHandling);
            if (outputSlot?.Itemstack == null || allInputSlots == null) return;

            ClassifyInputs(allInputSlots, out var weaponSlot, out var jewelSlot, out var upgradeSlot);
            var inputWeapon = weaponSlot?.Itemstack;

            if (inputWeapon != null)
            {
                int prevRank = GetRank(inputWeapon);
                var prevSockets = new List<string>(GetSockets(inputWeapon));
                int oldMaxDur = Math.Max(1, inputWeapon.Collectible.GetMaxDurability(inputWeapon));
                int oldRemDur = inputWeapon.Collectible.GetRemainingDurability(inputWeapon);
                double durRatio = GameMath.Clamp((double)oldRemDur / oldMaxDur, 0.01, 1.0);

                if (jewelSlot?.Itemstack != null)
                {
                    int maxSockets = GetMaxSocketsForRank(inputWeapon, prevRank);
                    if (prevSockets.Count >= maxSockets)
                    {
                        // Full sockets: refuse crafting output cleanly so existing jewels are NEVER destroyed!
                        outputSlot.Itemstack = null;
                        bhHandling = EnumHandling.PreventSubsequent;
                        return;
                    }
                    prevSockets.Add(jewelSlot.Itemstack.Collectible.Code.ToString());
                    outputSlot.Itemstack.Attributes.SetInt(AttrRank, prevRank);
                }
                else if (upgradeSlot?.Itemstack != null)
                {
                    if (prevRank >= 4)
                    {
                        // Already Rank IV max: refuse crafting output cleanly so Armor Spheres are never wasted!
                        outputSlot.Itemstack = null;
                        bhHandling = EnumHandling.PreventSubsequent;
                        return;
                    }
                    outputSlot.Itemstack.Attributes.SetInt(AttrRank, Math.Min(4, prevRank + 1));
                }
                else
                {
                    outputSlot.Itemstack.Attributes.SetInt(AttrRank, prevRank);
                }

                if (prevSockets.Count > 0)
                {
                    outputSlot.Itemstack.Attributes[AttrSockets] = new StringArrayAttribute(prevSockets.ToArray());
                }

                // Preserve exact durability percentage across upgrades/socketing (blocks free full-repair exploit!)
                int newMaxDur = Math.Max(1, outputSlot.Itemstack.Collectible.GetMaxDurability(outputSlot.Itemstack));
                int preservedDur = GameMath.Clamp((int)Math.Round(newMaxDur * durRatio), 1, newMaxDur);
                outputSlot.Itemstack.Attributes.SetInt("durability", preservedDur);
            }
            else if (!outputSlot.Itemstack.Attributes.HasAttribute(AttrRank))
            {
                outputSlot.Itemstack.Attributes.SetInt(AttrRank, 1);
            }
        }

        public override bool ConsumeCraftingIngredients(ItemSlot[] slots, ItemSlot matchingSlot, IRecipeBase byRecipe, ref EnumHandling bhHandling)
        {
            ClassifyInputs(slots, out var weaponSlot, out var jewelSlot, out var upgradeSlot);
            var inputWeapon = weaponSlot?.Itemstack;
            if (inputWeapon != null)
            {
                int prevRank = GetRank(inputWeapon);
                if (jewelSlot?.Itemstack != null && GetSockets(inputWeapon).Length >= GetMaxSocketsForRank(inputWeapon, prevRank))
                {
                    bhHandling = EnumHandling.PreventDefault;
                    return true;
                }
                if (upgradeSlot?.Itemstack != null && prevRank >= 4)
                {
                    bhHandling = EnumHandling.PreventDefault;
                    return true;
                }
            }
            return base.ConsumeCraftingIngredients(slots, matchingSlot, byRecipe, ref bhHandling);
        }

        public override void GetHeldItemName(StringBuilder sb, ItemStack itemStack)
        {
            base.GetHeldItemName(sb, itemStack);
            int rank = GetRank(itemStack);
            if (rank > 1)
            {
                string roman = rank switch { 2 => "II", 3 => "III", 4 => "IV", _ => "I" };
                sb.Append($" [Rank {roman}]");
            }
        }

        public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {
            base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
            var st = inSlot?.Itemstack;
            if (st == null) return;

            int rank = GetRank(st);
            string rankName = rank switch
            {
                1 => "Rank I · Novice",
                2 => "Rank II · Tempered",
                3 => "Rank III · Elder",
                _ => "Rank IV · Sovereign Masterwork"
            };
            dsc.AppendLine($"Fang & Forge: {rankName}");

            var reg = FangForgeSystem.GetRegistry(api ?? world?.Api);
            var line = reg?.WeaponLines.TryGetValue(collObj.Code?.ToString() ?? "", out var wl) == true ? wl : null;
            var rdef = line?.Ranks?.FirstOrDefault(r => r.Rank == rank);
            int maxSockets = rdef?.Sockets ?? Math.Min(3, rank);
            if (rdef != null)
            {
                dsc.AppendLine($"Forged Attack Power: {rdef.Damage:0.0} (Tier {rdef.Tier})");
            }

            var sockets = GetSockets(st);
            dsc.AppendLine($"Trophy Sockets ({sockets.Length}/{maxSockets}): {(sockets.Length == 0 ? "Empty" : string.Join(", ", sockets.Select(FormatJewelName)))}");

            if (line?.InnateTraits != null && line.InnateTraits.Count > 0)
            {
                foreach (var tr in line.InnateTraits)
                {
                    if (tr.Type == "bonusDamageVsTags" && tr.Tags.Length > 0)
                    {
                        int pct = (int)Math.Round((tr.Multiplier - 1f) * 100f);
                        dsc.AppendLine($"Innate Trait: +{pct}% damage vs {string.Join("/", tr.Tags)}");
                    }
                    else if (tr.Type == "partBreakMult")
                    {
                        int pct = (int)Math.Round((tr.Multiplier - 1f) * 100f);
                        dsc.AppendLine($"Innate Trait: +{pct}% Part-Break buildup");
                    }
                    else if (tr.Type == "sluggerBonus")
                    {
                        int pct = (int)Math.Round((tr.Multiplier - 1f) * 100f);
                        dsc.AppendLine($"Innate Trait: +{pct}% Blunt KO buildup · +{tr.Value:0.0}s Topple");
                    }
                    else if (tr.Type == "customHook" && !string.IsNullOrEmpty(tr.HookId))
                    {
                        dsc.AppendLine($"Innate Trait: {FormatHookLabel(tr.HookId)}");
                    }
                }
            }
        }

        static string FormatJewelName(string code)
        {
            int idx = code.LastIndexOf("jewel-", StringComparison.OrdinalIgnoreCase);
            string tail = idx >= 0 ? code.Substring(idx + 6) : code;
            return char.ToUpperInvariant(tail[0]) + tail.Substring(1) + " Jewel";
        }

        static string FormatHookLabel(string hookId)
        {
            int idx = hookId.IndexOf(':');
            string tail = idx >= 0 ? hookId.Substring(idx + 1) : hookId;
            return tail.Replace('_', ' ');
        }
    }

    /// <summary>
    /// Generic Monster Hunter upgradable armor behavior (`fangforgearmor`).
    /// Supports Lv 1-5 Armor Sphere upgrades (preserving durability ratio &amp; refusing wasted
    /// upgrades past Lv 5), durability scaling, and set membership tooltips.
    /// </summary>
    public sealed class CollectibleBehaviorFangArmor : CollectibleBehavior
    {
        public const string AttrArmorLevel = "fangforgeArmorLevel";

        ICoreAPI api;

        public CollectibleBehaviorFangArmor(CollectibleObject collObj) : base(collObj) { }

        public override void OnLoaded(ICoreAPI api)
        {
            base.OnLoaded(api);
            this.api = api;
        }

        internal void EnsureApi(ICoreAPI api)
        {
            if (this.api == null && api != null) this.api = api;
        }

        public static int GetLevel(ItemStack stack) =>
            GameMath.Clamp(stack?.Attributes?.GetInt(AttrArmorLevel, 1) ?? 1, 1, 5);

        public override int GetMaxDurability(ItemStack itemstack, int durability, ref EnumHandling bhHandling)
        {
            int lv = GetLevel(itemstack);
            if (lv > 1)
            {
                bhHandling = EnumHandling.PreventDefault;
                return (int)Math.Round(durability * (1.0 + (lv - 1) * 0.25));
            }
            return base.GetMaxDurability(itemstack, durability, ref bhHandling);
        }

        static void ClassifyArmorInputs(ItemSlot[] allInputSlots, out ItemSlot armorSlot, out ItemSlot sphereSlot)
        {
            armorSlot = null;
            sphereSlot = null;
            if (allInputSlots == null) return;
            foreach (var slot in allInputSlots)
            {
                var st = slot?.Itemstack;
                if (st?.Collectible == null) continue;
                string code = st.Collectible.Code?.ToString() ?? "";
                if (st.Collectible.HasBehavior<CollectibleBehaviorFangArmor>()) armorSlot = slot;
                else if (code.Contains("armorsphere-", StringComparison.OrdinalIgnoreCase)) sphereSlot = slot;
            }
        }

        public override void OnCreatedByCrafting(ItemSlot[] allInputSlots, ItemSlot outputSlot, IRecipeBase byRecipe, ref EnumHandling bhHandling)
        {
            base.OnCreatedByCrafting(allInputSlots, outputSlot, byRecipe, ref bhHandling);
            if (outputSlot?.Itemstack == null || allInputSlots == null) return;

            ClassifyArmorInputs(allInputSlots, out var armorSlot, out var sphereSlot);
            var inputArmor = armorSlot?.Itemstack;

            if (inputArmor != null && sphereSlot?.Itemstack != null)
            {
                int prevLv = GetLevel(inputArmor);
                if (prevLv >= 5)
                {
                    outputSlot.Itemstack = null;
                    bhHandling = EnumHandling.PreventSubsequent;
                    return;
                }

                int oldMaxDur = Math.Max(1, inputArmor.Collectible.GetMaxDurability(inputArmor));
                int oldRemDur = inputArmor.Collectible.GetRemainingDurability(inputArmor);
                double durRatio = GameMath.Clamp((double)oldRemDur / oldMaxDur, 0.01, 1.0);

                outputSlot.Itemstack.Attributes.SetInt(AttrArmorLevel, Math.Min(5, prevLv + 1));
                int newMaxDur = Math.Max(1, outputSlot.Itemstack.Collectible.GetMaxDurability(outputSlot.Itemstack));
                int preservedDur = GameMath.Clamp((int)Math.Round(newMaxDur * durRatio), 1, newMaxDur);
                outputSlot.Itemstack.Attributes.SetInt("durability", preservedDur);
            }
            else if (!outputSlot.Itemstack.Attributes.HasAttribute(AttrArmorLevel))
            {
                outputSlot.Itemstack.Attributes.SetInt(AttrArmorLevel, 1);
            }
        }

        public override bool ConsumeCraftingIngredients(ItemSlot[] slots, ItemSlot matchingSlot, IRecipeBase byRecipe, ref EnumHandling bhHandling)
        {
            ClassifyArmorInputs(slots, out var armorSlot, out var sphereSlot);
            if (armorSlot?.Itemstack != null && sphereSlot?.Itemstack != null && GetLevel(armorSlot.Itemstack) >= 5)
            {
                bhHandling = EnumHandling.PreventDefault;
                return true;
            }
            return base.ConsumeCraftingIngredients(slots, matchingSlot, byRecipe, ref bhHandling);
        }

        public override void GetHeldItemName(StringBuilder sb, ItemStack itemStack)
        {
            base.GetHeldItemName(sb, itemStack);
            int lv = GetLevel(itemStack);
            if (lv > 1) sb.Append($" [Lv {lv}]");
        }

        public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {
            base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
            var st = inSlot?.Itemstack;
            if (st == null) return;

            int lv = GetLevel(st);
            dsc.AppendLine($"Armor Upgrade: Lv {lv}/5 (upgrade with Armor Spheres)");

            var reg = FangForgeSystem.GetRegistry(api ?? world?.Api);
            var set = reg?.FindArmorSetForPiece(collObj.Code?.ToString() ?? "", out _);
            if (set != null)
            {
                dsc.AppendLine($"Armor Set: {set.DisplayName}");
                if (set.Bonus2pc != null)
                    dsc.AppendLine($"  (2pc) {set.Bonus2pc.Name}: {set.Bonus2pc.Summary}");
                if (set.Bonus3pc != null)
                    dsc.AppendLine($"  (3pc) {set.Bonus3pc.Name}: {set.Bonus3pc.Summary}");
            }
        }
    }

    /// <summary>
    /// Tooltip behavior for Trophy / Crown-stamped creature materials (`fangforgetrophy`).
    /// Shows exact Hunt Record species, Crown tier, length, and hunter name on any stamped drop!
    /// </summary>
    public sealed class CollectibleBehaviorFangTrophy : CollectibleBehavior
    {
        public CollectibleBehaviorFangTrophy(CollectibleObject collObj) : base(collObj) { }

        public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {
            base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
            var attr = inSlot?.Itemstack?.Attributes;
            if (attr == null || !attr.HasAttribute("fangforgeRecordSpecies")) return;

            string crown = attr.GetString("fangforgeRecordCrown", "standard");
            float scale = attr.GetFloat("fangforgeRecordScale", 1.0f);
            float len = attr.GetFloat("fangforgeRecordLength", 1.5f);
            string hunter = attr.GetString("fangforgeRecordHunter", "Hunter");
            string species = attr.GetString("fangforgeRecordSpecies", "");
            dsc.AppendLine($"Hunt Record: {species} · {crown.ToUpperInvariant()} ({scale:0.00}× · ~{len:0.0} blocks)");
            dsc.AppendLine($"Carved by: {hunter}");
        }
    }

    /// <summary>
    /// Evaluates active 2-piece &amp; 3-piece Monster Hunter armor set bonuses on players.
    /// Uses distinct stat keys (`fangforgeset2` &amp; `fangforgeset3`) so 2pc and 3pc stack cleanly,
    /// and caches the worn armor signature so entity stats (like `maxhealthExtraPoints`) are ONLY
    /// updated when worn armor actually changes — zero per-second health thrashing!
    /// </summary>
    public sealed class EntityBehaviorFangArmorSets : EntityBehavior
    {
        const string StatKey2pc = "fangforgeset2";
        const string StatKey3pc = "fangforgeset3";

        float tickAccum;
        string lastEquipmentSig = "";
        readonly HashSet<string> appliedStats2 = new(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> appliedStats3 = new(StringComparer.OrdinalIgnoreCase);

        public EntityBehaviorFangArmorSets(Entity entity) : base(entity) { }

        public override string PropertyName() => "fangforgearmorsets";

        public override void OnGameTick(float dt)
        {
            base.OnGameTick(dt);
            if (entity.Api?.Side != EnumAppSide.Server || !entity.Alive) return;
            tickAccum += dt;
            if (tickAccum < 1.0f) return;
            tickAccum = 0f;

            var ep = entity as EntityPlayer;
            var reg = FangForgeSystem.GetRegistry(entity.Api);
            if (ep?.Player == null || reg == null || reg.ArmorSets.Count == 0) return;

            var charInv = ep.Player.InventoryManager?.GetOwnInventory(GlobalConstants.characterInvClassName);
            if (charInv == null) return;

            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var levelSums = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var sigBuilder = new StringBuilder();

            foreach (var slot in charInv)
            {
                var st = slot?.Itemstack;
                if (st?.Collectible?.Code == null) continue;
                string code = st.Collectible.Code.ToString();
                var set = reg.FindArmorSetForPiece(code, out _);
                if (set == null) continue;
                int lv = CollectibleBehaviorFangArmor.GetLevel(st);
                counts[set.SetId] = counts.TryGetValue(set.SetId, out int c) ? c + 1 : 1;
                levelSums[set.SetId] = levelSums.TryGetValue(set.SetId, out int l) ? l + lv : lv;
                sigBuilder.Append(set.SetId).Append(':').Append(lv).Append(';');
            }

            string curSig = sigBuilder.ToString();
            bool statsChanged = curSig != lastEquipmentSig;

            if (statsChanged)
            {
                lastEquipmentSig = curSig;
                foreach (var stat in appliedStats2) entity.Stats.Remove(stat, StatKey2pc);
                foreach (var stat in appliedStats3) entity.Stats.Remove(stat, StatKey3pc);
                appliedStats2.Clear();
                appliedStats3.Clear();

                foreach (var kv in counts)
                {
                    int pieces = kv.Value;
                    if (pieces < 2 || !reg.ArmorSets.TryGetValue(kv.Key, out var set)) continue;
                    float avgLevel = levelSums[kv.Key] / (float)pieces;
                    float levelBoost = 1.0f + (avgLevel - 1.0f) * 0.12f;

                    ApplyStats(set.Bonus2pc, StatKey2pc, appliedStats2, levelBoost);
                    if (pieces >= 3)
                    {
                        ApplyStats(set.Bonus3pc, StatKey3pc, appliedStats3, levelBoost);
                    }
                }
            }

            // Always run periodic custom hooks (e.g., blizzard warmth / temporal calm)
            var hooks = entity.Api.ObjectCache.TryGetValue(FangForgeSystem.ArmorBonusesCacheKey, out var hObj)
                ? hObj as Dictionary<string, Action<ITreeAttribute>>
                : null;
            if (hooks == null || hooks.Count == 0) return;

            foreach (var kv in counts)
            {
                int pieces = kv.Value;
                if (pieces < 2 || !reg.ArmorSets.TryGetValue(kv.Key, out var set)) continue;
                float avgLevel = levelSums[kv.Key] / (float)pieces;
                InvokeCustomHook(set.Bonus2pc, set.SetId, pieces, avgLevel, ep, hooks);
                if (pieces >= 3) InvokeCustomHook(set.Bonus3pc, set.SetId, pieces, avgLevel, ep, hooks);
            }
        }

        void ApplyStats(ArmorBonusDef bonus, string statKey, HashSet<string> tracker, float levelBoost)
        {
            if (bonus?.Stats == null) return;
            foreach (var st in bonus.Stats)
            {
                entity.Stats.Set(st.Key, statKey, st.Value * levelBoost, false);
                tracker.Add(st.Key);
            }
        }

        static void InvokeCustomHook(
            ArmorBonusDef bonus,
            string setId,
            int pieces,
            float avgLevel,
            EntityPlayer ep,
            Dictionary<string, Action<ITreeAttribute>> hooks)
        {
            if (bonus == null || string.IsNullOrEmpty(bonus.CustomHook)) return;
            if (!hooks.TryGetValue(bonus.CustomHook, out var cb)) return;

            var ctx = new TreeAttribute();
            ctx.SetString("playerUid", ep.PlayerUID);
            ctx.SetString("setId", setId);
            ctx.SetInt("pieces", pieces);
            ctx.SetFloat("avgLevel", avgLevel);
            ctx.SetString("event", "tick");
            try { cb(ctx); } catch { /* isolate external hook exceptions */ }
        }
    }
}
