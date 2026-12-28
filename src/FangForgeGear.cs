using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace FangAndForge
{
    /// <summary>
    /// Generic Monster Hunter upgradable weapon &amp; socketed Jewel behavior (`fangforgeweapon`).
    /// Supports Rank I-IV upgrades in grid recipes, socketable Trophy/Resonance Jewels,
    /// dynamic durability scaling, tag bonus damage, and zero-DLL custom hit/kill trait hooks.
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

        public static int GetRank(ItemStack stack) =>
            GameMath.Clamp(stack?.Attributes?.GetInt(AttrRank, 1) ?? 1, 1, 4);

        public static string[] GetSockets(ItemStack stack) =>
            (stack?.Attributes?[AttrSockets] as StringArrayAttribute)?.value ?? Array.Empty<string>();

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

        public override void OnCreatedByCrafting(ItemSlot[] allInputSlots, ItemSlot outputSlot, IRecipeBase byRecipe, ref EnumHandling bhHandling)
        {
            base.OnCreatedByCrafting(allInputSlots, outputSlot, byRecipe, ref bhHandling);
            if (outputSlot?.Itemstack == null || allInputSlots == null) return;

            ItemStack inputWeapon = null;
            ItemStack jewelInput = null;
            bool hasUpgradeMat = false;

            foreach (var slot in allInputSlots)
            {
                var st = slot?.Itemstack;
                if (st?.Collectible == null) continue;
                string code = st.Collectible.Code?.ToString() ?? "";
                if (st.Collectible.HasBehavior<CollectibleBehaviorFangWeapon>())
                {
                    inputWeapon = st;
                }
                else if (code.Contains(":jewel-", StringComparison.OrdinalIgnoreCase))
                {
                    jewelInput = st;
                }
                else if (code.Contains("armorsphere-", StringComparison.OrdinalIgnoreCase) ||
                         code.Contains("crown", StringComparison.OrdinalIgnoreCase) ||
                         code.Contains("mantle", StringComparison.OrdinalIgnoreCase) ||
                         code.Contains("gem", StringComparison.OrdinalIgnoreCase) ||
                         code.Contains("heart", StringComparison.OrdinalIgnoreCase))
                {
                    hasUpgradeMat = true;
                }
            }

            if (inputWeapon != null)
            {
                int prevRank = GetRank(inputWeapon);
                var prevSockets = new List<string>(GetSockets(inputWeapon));

                if (jewelInput != null)
                {
                    int maxSockets = Math.Min(3, prevRank);
                    if (prevSockets.Count < maxSockets)
                    {
                        prevSockets.Add(jewelInput.Collectible.Code.ToString());
                    }
                    else if (prevSockets.Count > 0)
                    {
                        prevSockets[prevSockets.Count - 1] = jewelInput.Collectible.Code.ToString();
                    }
                    outputSlot.Itemstack.Attributes.SetInt(AttrRank, prevRank);
                }
                else if (hasUpgradeMat)
                {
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
            }
            else if (!outputSlot.Itemstack.Attributes.HasAttribute(AttrRank))
            {
                outputSlot.Itemstack.Attributes.SetInt(AttrRank, 1);
            }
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
            dsc.AppendLine($"Resonance Sockets ({sockets.Length}/{maxSockets}): {(sockets.Length == 0 ? "Empty" : string.Join(", ", sockets.Select(FormatJewelName)))}");

            if (line?.InnateTraits != null && line.InnateTraits.Count > 0)
            {
                foreach (var tr in line.InnateTraits)
                {
                    if (tr.Type == "bonusDamageVsTags" && tr.Tags.Length > 0)
                    {
                        int pct = (int)Math.Round((tr.Multiplier - 1f) * 100f);
                        dsc.AppendLine($"Innate Trait: +{pct}% damage vs {string.Join("/", tr.Tags)}");
                    }
                    else if (tr.Type == "customHook" && !string.IsNullOrEmpty(tr.HookId))
                    {
                        dsc.AppendLine($"Innate Resonance: {FormatHookLabel(tr.HookId)}");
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
    /// Supports Lv 1-5 Armor Sphere upgrades, durability scaling, set membership tooltips,
    /// and seamless Crown/Trophy provenance.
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

        public override void OnCreatedByCrafting(ItemSlot[] allInputSlots, ItemSlot outputSlot, IRecipeBase byRecipe, ref EnumHandling bhHandling)
        {
            base.OnCreatedByCrafting(allInputSlots, outputSlot, byRecipe, ref bhHandling);
            if (outputSlot?.Itemstack == null || allInputSlots == null) return;

            ItemStack inputArmor = null;
            bool hasSphere = false;
            foreach (var slot in allInputSlots)
            {
                var st = slot?.Itemstack;
                if (st?.Collectible == null) continue;
                string code = st.Collectible.Code?.ToString() ?? "";
                if (st.Collectible.HasBehavior<CollectibleBehaviorFangArmor>()) inputArmor = st;
                else if (code.Contains("armorsphere-", StringComparison.OrdinalIgnoreCase)) hasSphere = true;
            }

            if (inputArmor != null && hasSphere)
            {
                outputSlot.Itemstack.Attributes.SetInt(AttrArmorLevel, Math.Min(5, GetLevel(inputArmor) + 1));
            }
            else if (!outputSlot.Itemstack.Attributes.HasAttribute(AttrArmorLevel))
            {
                outputSlot.Itemstack.Attributes.SetInt(AttrArmorLevel, 1);
            }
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
    /// Evaluates active 2-piece &amp; 3-piece Monster Hunter armor set bonuses on players every 1.0s
    /// (both vanilla Fang &amp; Forge sets AND external mod sets registered via packs / ObjectCache).
    /// </summary>
    public sealed class EntityBehaviorFangArmorSets : EntityBehavior
    {
        const string StatKey = "fangforgeset";
        float tickAccum;
        readonly HashSet<string> appliedStats = new(StringComparer.OrdinalIgnoreCase);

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

            foreach (var slot in charInv)
            {
                var st = slot?.Itemstack;
                if (st?.Collectible?.Code == null) continue;
                var set = reg.FindArmorSetForPiece(st.Collectible.Code.ToString(), out _);
                if (set == null) continue;
                counts[set.SetId] = counts.TryGetValue(set.SetId, out int c) ? c + 1 : 1;
                levelSums[set.SetId] = levelSums.TryGetValue(set.SetId, out int l) ? l + CollectibleBehaviorFangArmor.GetLevel(st) : CollectibleBehaviorFangArmor.GetLevel(st);
            }

            // Clear stale stat keys cleanly
            foreach (var stat in appliedStats) entity.Stats.Remove(stat, StatKey);
            appliedStats.Clear();

            var hooks = entity.Api.ObjectCache.TryGetValue("fangforge.armorBonuses", out var hObj)
                ? hObj as Dictionary<string, Action<ITreeAttribute>>
                : null;

            foreach (var kv in counts)
            {
                int pieces = kv.Value;
                if (pieces < 2 || !reg.ArmorSets.TryGetValue(kv.Key, out var set)) continue;

                float avgLevel = levelSums[kv.Key] / (float)pieces;
                float levelBoost = 1.0f + (avgLevel - 1.0f) * 0.12f;

                ApplyBonus(set.Bonus2pc, set.SetId, pieces, avgLevel, levelBoost, ep, hooks);
                if (pieces >= 3)
                {
                    ApplyBonus(set.Bonus3pc, set.SetId, pieces, avgLevel, levelBoost, ep, hooks);
                }
            }
        }

        void ApplyBonus(
            ArmorBonusDef bonus,
            string setId,
            int pieces,
            float avgLevel,
            float levelBoost,
            EntityPlayer ep,
            Dictionary<string, Action<ITreeAttribute>> hooks)
        {
            if (bonus == null) return;
            if (bonus.Stats != null)
            {
                foreach (var st in bonus.Stats)
                {
                    entity.Stats.Set(st.Key, StatKey, st.Value * levelBoost, false);
                    appliedStats.Add(st.Key);
                }
            }

            if (hooks != null && !string.IsNullOrEmpty(bonus.CustomHook) && hooks.TryGetValue(bonus.CustomHook, out var cb))
            {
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
}
