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

        public static int GetMaxSocketsForRank(ICoreAPI api, ItemStack stack, int rank)
        {
            string code = stack?.Collectible?.Code?.ToString() ?? "";
            var line = FangForgeSystem.GetRegistry(api)?.WeaponLines.TryGetValue(code, out var wl) == true ? wl : null;
            var rdef = line?.Ranks?.FirstOrDefault(r => r.Rank == rank);
            return rdef?.Sockets ?? Math.Min(3, rank);
        }

        public static int GetMaxMajorSocketsForRank(ICoreAPI api, ItemStack stack, int rank)
        {
            string code = stack?.Collectible?.Code?.ToString() ?? "";
            var line = FangForgeSystem.GetRegistry(api)?.WeaponLines.TryGetValue(code, out var wl) == true ? wl : null;
            var rdef = line?.Ranks?.FirstOrDefault(r => r.Rank == rank);
            if (rdef?.MajorSockets != null) return Math.Max(0, rdef.MajorSockets.Value);
            return rank >= 4 ? 2 : (rank >= 3 ? 1 : 0);
        }

        public static bool IsMajorJewel(ICoreAPI api, string jewelCode)
        {
            if (string.IsNullOrEmpty(jewelCode)) return false;
            var reg = FangForgeSystem.GetRegistry(api);
            if (reg != null && reg.Jewels.TryGetValue(jewelCode, out var jdef))
            {
                return string.Equals(jdef.SlotSize, "major", StringComparison.OrdinalIgnoreCase);
            }
            return false;
        }

        public static bool CanSocketJewel(ICoreAPI api, ItemStack weaponStack, string jewelCode, out string denyReason)
        {
            denyReason = "";
            if (weaponStack == null || string.IsNullOrEmpty(jewelCode))
            {
                denyReason = "Missing weapon or jewel.";
                return false;
            }
            int rank = GetRank(weaponStack);
            var existing = GetSockets(weaponStack);
            int maxSockets = GetMaxSocketsForRank(api, weaponStack, rank);
            if (existing.Length >= maxSockets)
            {
                denyReason = $"All {maxSockets} Trophy Socket(s) on {weaponStack.GetName()} are full (upgrade Rank to unlock more).";
                return false;
            }

            if (IsMajorJewel(api, jewelCode))
            {
                int maxMajor = GetMaxMajorSocketsForRank(api, weaponStack, rank);
                int usedMajor = 0;
                foreach (var s in existing)
                {
                    if (IsMajorJewel(api, s)) usedMajor++;
                }
                if (usedMajor >= maxMajor)
                {
                    denyReason = maxMajor <= 0
                        ? $"Major Trophy Jewels require a Major Socket (upgrade {weaponStack.GetName()} to Rank III+)."
                        : $"All {maxMajor} Major Socket(s) on {weaponStack.GetName()} are already occupied.";
                    return false;
                }
            }
            return true;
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
                    string jcode = jewelSlot.Itemstack.Collectible.Code.ToString();
                    if (!CanSocketJewel(api, inputWeapon, jcode, out _))
                    {
                        // Full sockets or missing Major socket capacity: refuse crafting cleanly so existing jewels are NEVER destroyed!
                        outputSlot.Itemstack = null;
                        bhHandling = EnumHandling.PreventSubsequent;
                        return;
                    }
                    prevSockets.Add(jcode);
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
                if (jewelSlot?.Itemstack != null && !CanSocketJewel(api, inputWeapon, jewelSlot.Itemstack.Collectible.Code?.ToString(), out _))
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

            var useApi = api ?? world?.Api;
            var reg = FangForgeSystem.GetRegistry(useApi);
            var line = reg?.WeaponLines.TryGetValue(collObj.Code?.ToString() ?? "", out var wl) == true ? wl : null;
            var rdef = line?.Ranks?.FirstOrDefault(r => r.Rank == rank);
            int maxSockets = GetMaxSocketsForRank(useApi, st, rank);
            int maxMajor = GetMaxMajorSocketsForRank(useApi, st, rank);
            if (rdef != null)
            {
                dsc.AppendLine($"Forged Attack Power: {rdef.Damage:0.0} (Tier {rdef.Tier})");
            }

            var sockets = GetSockets(st);
            string majorInfo = maxMajor > 0 ? $" · {maxMajor} Major" : "";
            dsc.AppendLine($"Trophy Sockets ({sockets.Length}/{maxSockets}{majorInfo}): {(sockets.Length == 0 ? "Empty" : string.Join(", ", sockets.Select(s => FormatJewelName(s, reg))))}");

            if (reg != null && sockets.Length > 0)
            {
                AppendSocketedJewelSummary(dsc, reg, sockets, "while equipped");
            }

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

        internal static string FormatJewelName(string code, FangForgeRegistry reg = null)
        {
            if (string.IsNullOrWhiteSpace(code)) return "Empty";
            if (reg != null && reg.Jewels.TryGetValue(code, out var jdef) && !string.IsNullOrWhiteSpace(jdef.DisplayLabel))
            {
                return jdef.DisplayLabel.EndsWith("Jewel", StringComparison.OrdinalIgnoreCase)
                    ? jdef.DisplayLabel
                    : jdef.DisplayLabel + " Jewel";
            }
            int idx = code.LastIndexOf("jewel-", StringComparison.OrdinalIgnoreCase);
            string tail = idx >= 0 ? code.Substring(idx + 6) : code;
            if (string.IsNullOrEmpty(tail)) return code;
            return char.ToUpperInvariant(tail[0]) + tail.Substring(1) + " Jewel";
        }

        internal static void AppendSocketedJewelSummary(StringBuilder dsc, FangForgeRegistry reg, string[] jewelCodes, string wornLabel)
        {
            if (dsc == null || reg == null || jewelCodes == null || jewelCodes.Length == 0) return;
            double warmthSum = 0.0;
            double speedSum = 0.0;
            double carvePullSum = 0.0;
            float carveRareMult = 1.0f;
            float allDmgMult = 1.0f;
            float ambushMult = 1.0f;

            foreach (var jc in jewelCodes)
            {
                if (string.IsNullOrEmpty(jc)) continue;
                if (!reg.Jewels.TryGetValue(jc, out var jdef) || jdef.Traits == null) continue;
                foreach (var jt in jdef.Traits)
                {
                    if (string.Equals(jt.Type, "warmth", StringComparison.OrdinalIgnoreCase) && jt.Value > 0.0)
                        warmthSum += jt.Value;
                    else if (string.Equals(jt.Type, "walkSpeedBonus", StringComparison.OrdinalIgnoreCase) && jt.Value > 0.0)
                        speedSum += jt.Value;
                    else if (string.Equals(jt.Type, "carveBonus", StringComparison.OrdinalIgnoreCase))
                    {
                        if (jt.Value > 0.0) carvePullSum += jt.Value;
                        if (jt.Multiplier > 0.1f) carveRareMult *= jt.Multiplier;
                    }
                    else if (string.Equals(jt.Type, "allDamageMult", StringComparison.OrdinalIgnoreCase) && jt.Multiplier > 0.1f)
                        allDmgMult *= jt.Multiplier;
                    else if (string.Equals(jt.Type, "ambushMult", StringComparison.OrdinalIgnoreCase) && jt.Multiplier > 0.1f)
                        ambushMult *= jt.Multiplier;
                }
            }

            if (warmthSum > 0.05)
                dsc.AppendLine($"Socketed Warmth: +{warmthSum:0.0}°C cold resilience {wornLabel}");
            if (speedSum > 0.005)
                dsc.AppendLine($"Socketed Stride: +{(int)Math.Round(Math.Min(0.16, speedSum) * 100.0)}% walk speed {wornLabel}");
            if (allDmgMult > 1.005f)
                dsc.AppendLine($"Socketed Might: +{(int)Math.Round((allDmgMult - 1f) * 100f)}% damage vs all creatures");
            if (ambushMult > 1.005f)
                dsc.AppendLine($"Socketed Ambush: +{(int)Math.Round((ambushMult - 1f) * 100f)}% opening-strike damage");
            if (carvePullSum > 0.05 || carveRareMult > 1.005f)
            {
                int pulls = Math.Min(2, (int)Math.Round(carvePullSum));
                int rarePct = (int)Math.Round((Math.Min(1.45f, carveRareMult) - 1f) * 100f);
                if (pulls > 0 && rarePct > 0)
                    dsc.AppendLine($"Socketed Carve: +{pulls} carve pull & +{rarePct}% rare loot roll");
                else if (pulls > 0)
                    dsc.AppendLine($"Socketed Carve: +{pulls} bonus carve pull");
                else
                    dsc.AppendLine($"Socketed Carve: +{rarePct}% rare & Crown roll bonus");
            }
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
    /// upgrades past Lv 5), Lv 3+ Trophy Jewel socketing (preserving socketed jewels across
    /// upgrades &amp; refusing overwrites), durability scaling, and set membership tooltips.
    /// </summary>
    public sealed class CollectibleBehaviorFangArmor : CollectibleBehavior
    {
        public const string AttrArmorLevel = "fangforgeArmorLevel";
        public const string AttrArmorSocket = "fangforgeArmorSocket";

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

        public static string GetSocket(ItemStack stack)
        {
            string s = stack?.Attributes?.GetString(AttrArmorSocket, "") ?? "";
            return string.IsNullOrWhiteSpace(s) ? "" : s.Trim();
        }

        public static bool CanSocketJewel(ICoreAPI api, ItemStack armorStack, string jewelCode, out string denyReason)
        {
            denyReason = "";
            if (armorStack == null || string.IsNullOrWhiteSpace(jewelCode))
            {
                denyReason = "Missing armor piece or jewel.";
                return false;
            }
            int lv = GetLevel(armorStack);
            if (lv < 3)
            {
                denyReason = $"Armor Trophy Socket unlocks at Lv 3 (temper {armorStack.GetName()} with Armor Spheres first — currently Lv {lv}/5).";
                return false;
            }
            string existing = GetSocket(armorStack);
            if (!string.IsNullOrEmpty(existing))
            {
                denyReason = $"{armorStack.GetName()}'s Armor Trophy Socket is already occupied (extract first with a Chisel on the Hunter's Anvil).";
                return false;
            }
            return true;
        }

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

        static void ClassifyArmorInputs(ItemSlot[] allInputSlots, out ItemSlot armorSlot, out ItemSlot sphereSlot, out ItemSlot jewelSlot)
        {
            armorSlot = null;
            sphereSlot = null;
            jewelSlot = null;
            if (allInputSlots == null) return;
            foreach (var slot in allInputSlots)
            {
                var st = slot?.Itemstack;
                if (st?.Collectible == null) continue;
                string code = st.Collectible.Code?.ToString() ?? "";
                if (st.Collectible.HasBehavior<CollectibleBehaviorFangArmor>()) armorSlot = slot;
                else if (code.Contains(":jewel-", StringComparison.OrdinalIgnoreCase)) jewelSlot = slot;
                else if (code.Contains("armorsphere-", StringComparison.OrdinalIgnoreCase)) sphereSlot = slot;
            }
        }

        public override void OnCreatedByCrafting(ItemSlot[] allInputSlots, ItemSlot outputSlot, IRecipeBase byRecipe, ref EnumHandling bhHandling)
        {
            base.OnCreatedByCrafting(allInputSlots, outputSlot, byRecipe, ref bhHandling);
            if (outputSlot?.Itemstack == null || allInputSlots == null) return;

            ClassifyArmorInputs(allInputSlots, out var armorSlot, out var sphereSlot, out var jewelSlot);
            var inputArmor = armorSlot?.Itemstack;

            if (inputArmor != null)
            {
                int prevLv = GetLevel(inputArmor);
                string prevSocket = GetSocket(inputArmor);
                int oldMaxDur = Math.Max(1, inputArmor.Collectible.GetMaxDurability(inputArmor));
                int oldRemDur = inputArmor.Collectible.GetRemainingDurability(inputArmor);
                double durRatio = GameMath.Clamp((double)oldRemDur / oldMaxDur, 0.01, 1.0);

                if (jewelSlot?.Itemstack != null)
                {
                    string jcode = jewelSlot.Itemstack.Collectible.Code?.ToString() ?? "";
                    if (!CanSocketJewel(api, inputArmor, jcode, out _))
                    {
                        outputSlot.Itemstack = null;
                        bhHandling = EnumHandling.PreventSubsequent;
                        return;
                    }
                    outputSlot.Itemstack.Attributes.SetInt(AttrArmorLevel, prevLv);
                    outputSlot.Itemstack.Attributes.SetString(AttrArmorSocket, jcode);
                }
                else if (sphereSlot?.Itemstack != null)
                {
                    if (prevLv >= 5)
                    {
                        outputSlot.Itemstack = null;
                        bhHandling = EnumHandling.PreventSubsequent;
                        return;
                    }
                    outputSlot.Itemstack.Attributes.SetInt(AttrArmorLevel, Math.Min(5, prevLv + 1));
                    if (!string.IsNullOrEmpty(prevSocket))
                    {
                        outputSlot.Itemstack.Attributes.SetString(AttrArmorSocket, prevSocket);
                    }
                }
                else
                {
                    outputSlot.Itemstack.Attributes.SetInt(AttrArmorLevel, prevLv);
                    if (!string.IsNullOrEmpty(prevSocket))
                    {
                        outputSlot.Itemstack.Attributes.SetString(AttrArmorSocket, prevSocket);
                    }
                }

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
            ClassifyArmorInputs(slots, out var armorSlot, out var sphereSlot, out var jewelSlot);
            var inputArmor = armorSlot?.Itemstack;
            if (inputArmor != null)
            {
                if (jewelSlot?.Itemstack != null && !CanSocketJewel(api, inputArmor, jewelSlot.Itemstack.Collectible.Code?.ToString(), out _))
                {
                    bhHandling = EnumHandling.PreventDefault;
                    return true;
                }
                if (sphereSlot?.Itemstack != null && GetLevel(inputArmor) >= 5)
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
            string sock = GetSocket(st);
            if (lv < 3)
            {
                dsc.AppendLine("Armor Trophy Socket: Locked (temper to Lv 3 to unlock)");
            }
            else if (string.IsNullOrEmpty(sock))
            {
                dsc.AppendLine("Armor Trophy Socket (0/1): Empty");
            }
            else
            {
                dsc.AppendLine($"Armor Trophy Socket (1/1): {CollectibleBehaviorFangWeapon.FormatJewelName(sock, reg)}");
                if (reg != null)
                {
                    CollectibleBehaviorFangWeapon.AppendSocketedJewelSummary(dsc, reg, new[] { sock }, "while worn");
                }
            }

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
        const string StatKeyHearthRug = "fangforgehearthrug";
        const string StatKeyJewelSpeed = "fangforgejewelspeed";

        float tickAccum;
        string lastEquipmentSig = "";
        float appliedRugHungerBonus;
        float appliedJewelWalkSpeed;
        readonly HashSet<string> appliedStats2 = new(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> appliedStats3 = new(StringComparer.OrdinalIgnoreCase);

        public EntityBehaviorFangArmorSets(Entity entity) : base(entity) { }

        public override string PropertyName() => "fangforgearmorsets";

        public override void OnEntityDespawn(EntityDespawnData despawn)
        {
            if (entity?.Stats != null)
            {
                foreach (var stat in appliedStats2) entity.Stats.Remove(stat, StatKey2pc);
                foreach (var stat in appliedStats3) entity.Stats.Remove(stat, StatKey3pc);
                if (Math.Abs(appliedRugHungerBonus) > 0.0001f)
                {
                    entity.Stats.Remove("hungerrate", StatKeyHearthRug);
                }
                if (Math.Abs(appliedJewelWalkSpeed) > 0.0001f)
                {
                    entity.Stats.Remove("walkspeed", StatKeyJewelSpeed);
                }
            }
            appliedStats2.Clear();
            appliedStats3.Clear();
            lastEquipmentSig = "";
            appliedRugHungerBonus = 0f;
            appliedJewelWalkSpeed = 0f;
            base.OnEntityDespawn(despawn);
        }

        public override void OnGameTick(float dt)
        {
            base.OnGameTick(dt);
            if (entity.Api?.Side != EnumAppSide.Server || !entity.Alive) return;
            if (FangForgeSystem.IsVillagerLinkDisabled(entity.Api)) return;
            tickAccum += dt;
            if (tickAccum < 1.0f) return;
            tickAccum = 0f;

            var ep = entity as EntityPlayer;
            var reg = FangForgeSystem.GetRegistry(entity.Api);
            if (ep?.Player == null || reg == null) return;

            var charInv = ep.Player.InventoryManager?.GetOwnInventory(GlobalConstants.characterInvClassName);

            // Apply passive cold-resilience warmth & stride speed from held/worn jewels & Hearth Rugs,
            // plus cozy indoor hunger-drain slowdown while standing on a Hearth Rug!
            ApplyPassiveWarmthAndRugAura(ep, reg, charInv);

            if (reg.ArmorSets.Count == 0 || charInv == null) return;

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

        void ApplyPassiveWarmthAndRugAura(EntityPlayer ep, FangForgeRegistry reg, IInventory charInv)
        {
            double warmthPoints = 0.0;
            double jewelSpeedPoints = 0.0;
            void AddJewelPassives(string jc)
            {
                if (string.IsNullOrEmpty(jc)) return;
                if (reg.Jewels.TryGetValue(jc, out var jdef) && jdef.Traits != null)
                {
                    foreach (var tr in jdef.Traits)
                    {
                        if (string.Equals(tr.Type, "warmth", StringComparison.OrdinalIgnoreCase) && tr.Value > 0.0)
                            warmthPoints += tr.Value;
                        else if (string.Equals(tr.Type, "walkSpeedBonus", StringComparison.OrdinalIgnoreCase) && tr.Value > 0.0)
                            jewelSpeedPoints += tr.Value;
                    }
                }
            }
            void ScanWeaponStack(ItemStack st)
            {
                if (st?.Collectible == null) return;
                foreach (var jc in CollectibleBehaviorFangWeapon.GetSockets(st))
                {
                    AddJewelPassives(jc);
                }
            }

            ScanWeaponStack(ep.RightHandItemSlot?.Itemstack);
            ScanWeaponStack(ep.LeftHandItemSlot?.Itemstack);

            if (charInv != null)
            {
                foreach (var slot in charInv)
                {
                    var st = slot?.Itemstack;
                    if (st?.Collectible == null) continue;
                    string armorSock = CollectibleBehaviorFangArmor.GetSocket(st);
                    if (!string.IsNullOrEmpty(armorSock))
                    {
                        AddJewelPassives(armorSock);
                    }
                }
            }

            float clampedJewelSpeed = GameMath.Clamp((float)jewelSpeedPoints, 0f, 0.16f);
            if (Math.Abs(clampedJewelSpeed - appliedJewelWalkSpeed) > 0.0001f && entity.Stats != null)
            {
                appliedJewelWalkSpeed = clampedJewelSpeed;
                if (clampedJewelSpeed > 0.0001f)
                {
                    entity.Stats.Set("walkspeed", StatKeyJewelSpeed, clampedJewelSpeed, false);
                }
                else
                {
                    entity.Stats.Remove("walkspeed", StatKeyJewelSpeed);
                }
            }

            // Bearskin / Polar Hearth Rug floor insulation warmth & cozy hunger slowdown while standing/resting on a rug
            float rugHunger = 0f;
            var ba = ep.World?.BlockAccessor;
            if (ba != null)
            {
                var bp = ep.Pos.AsBlockPos;
                var atFeet = ba.GetBlock(bp);
                string fcode = atFeet?.Code?.Path ?? "";
                if (!fcode.Contains("hearthrug"))
                {
                    var below = ba.GetBlock(new BlockPos(bp.X, bp.Y - 1, bp.Z, bp.dimension));
                    fcode = below?.Code?.Path ?? "";
                }
                if (fcode.Contains("hearthrug-polar"))
                {
                    warmthPoints += 4.0;
                    rugHunger = -0.18f;
                }
                else if (fcode.Contains("hearthrug"))
                {
                    warmthPoints += 2.5;
                    rugHunger = -0.12f;
                }
            }

            if (Math.Abs(rugHunger - appliedRugHungerBonus) > 0.0001f && entity.Stats != null)
            {
                appliedRugHungerBonus = rugHunger;
                if (Math.Abs(rugHunger) > 0.0001f)
                {
                    entity.Stats.Set("hungerrate", StatKeyHearthRug, rugHunger, false);
                }
                else
                {
                    entity.Stats.Remove("hungerrate", StatKeyHearthRug);
                }
            }

            if (warmthPoints > 0.05)
            {
                var bt = ep.GetBehavior<Vintagestory.GameContent.EntityBehaviorBodyTemperature>();
                if (bt != null && bt.CurBodyTemperature < 36.7f)
                {
                    float delta = GameMath.Clamp((float)(warmthPoints * 0.045), 0.05f, 0.25f);
                    bt.CurBodyTemperature = Math.Min(36.9f, bt.CurBodyTemperature + delta);
                }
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
