using System;
using System.Collections.Generic;
using ProtoBuf;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace FangAndForge
{
    public enum SwingDirection
    {
        Overhead = 0,
        Left = 1,
        Right = 2,
        Thrust = 3
    }

    public enum WeaponArchetype
    {
        Improvised = 0,
        KnifeDagger = 1,
        FalxBlade = 2,
        Axe = 3,
        SpearPolearm = 4,
        MaulHammer = 5,
        BowRanged = 6,
        Harpoon = 7
    }

    public enum ArmorMaterialClass
    {
        Unarmored = 0,
        LeatherHide = 1,
        ChainLamellar = 2,
        RigidPlate = 3
    }

    public readonly record struct WeaponCombatProfile(
        WeaponArchetype Archetype,
        EnumDamageType DamageType,
        float ReachBlocks,
        float SweepHalfArcDeg,
        float CapsuleRadius,
        float StaminaCost,
        float PoiseDamage,
        float BleedFactor,
        float FractureFactor,
        float ConcussionFactor,
        bool WallClankSensitive,
        bool CanSpearBrace,
        bool IsCombatWeapon,
        float BaseAttackPower,
        int SwingCooldownMs = 340);

    public readonly record struct ArmorMatchupResult(
        ArmorMaterialClass DefenderArmor,
        float DamageMultiplier,
        bool Deflected,
        float BleedMultiplier,
        float FractureMultiplier,
        float ConcussionMultiplier);

    [ProtoContract]
    public sealed class FangForgeCombatConfig
    {
        [ProtoMember(1)] public int ParryWindowMs { get; set; } = 180;
        [ProtoMember(2)] public int LagCompensationMs { get; set; } = 150;
        [ProtoMember(3)] public int CounterWindowMs { get; set; } = 1600;
        [ProtoMember(4)] public float MaxStamina { get; set; } = 100f;
        [ProtoMember(5)] public float StaminaRegenPerSec { get; set; } = 22f;
        [ProtoMember(6)] public float ExhaustedRegenPerSec { get; set; } = 14f;
        [ProtoMember(7)] public float GuardStaminaPerDamage { get; set; } = 2.6f;
        [ProtoMember(8)] public bool FriendlyFireClamp { get; set; } = true;
        [ProtoMember(9)] public bool EnableTrauma { get; set; } = true;
        [ProtoMember(10)] public bool EnableWallClank { get; set; } = true;
        [ProtoMember(11)] public float BossPoiseThresholdHp { get; set; } = 30f;
        [ProtoMember(12)] public int BossMaxConsecutiveStaggers { get; set; } = 2;
        [ProtoMember(13)] public float BossPoiseImmunitySec { get; set; } = 4.5f;
        [ProtoMember(14)] public int TelegraphMinWindupMs { get; set; } = 450;
        [ProtoMember(15)] public float DodgeStaminaCost { get; set; } = 18f;
        [ProtoMember(16)] public int DodgeCooldownMs { get; set; } = 650;

        public void Sanitize()
        {
            ParryWindowMs = GameMath.Clamp(ParryWindowMs, 80, 450);
            LagCompensationMs = GameMath.Clamp(LagCompensationMs, 0, 250);
            CounterWindowMs = GameMath.Clamp(CounterWindowMs, 500, 4000);
            MaxStamina = GameMath.Clamp(MaxStamina, 40f, 300f);
            StaminaRegenPerSec = GameMath.Clamp(StaminaRegenPerSec, 5f, 80f);
            ExhaustedRegenPerSec = GameMath.Clamp(ExhaustedRegenPerSec, 3f, 60f);
            GuardStaminaPerDamage = GameMath.Clamp(GuardStaminaPerDamage, 0.5f, 10f);
            BossPoiseThresholdHp = GameMath.Clamp(BossPoiseThresholdHp, 10f, 500f);
            BossMaxConsecutiveStaggers = GameMath.Clamp(BossMaxConsecutiveStaggers, 1, 8);
            BossPoiseImmunitySec = GameMath.Clamp(BossPoiseImmunitySec, 1.0f, 20f);
            TelegraphMinWindupMs = GameMath.Clamp(TelegraphMinWindupMs, 300, 1500);
            DodgeStaminaCost = GameMath.Clamp(DodgeStaminaCost, 5f, 60f);
            DodgeCooldownMs = GameMath.Clamp(DodgeCooldownMs, 300, 2500);
        }

        public static FangForgeCombatConfig Load(ICoreAPI api)
        {
            FangForgeCombatConfig cfg = null;
            try
            {
                cfg = api?.LoadModConfig<FangForgeCombatConfig>("fangforge/combat.json");
            }
            catch (Exception ex)
            {
                api?.Logger?.Warning("[fangforge] Failed to load ModConfig/fangforge/combat.json, using defaults: {0}", ex.Message);
            }
            if (cfg == null)
            {
                cfg = new FangForgeCombatConfig();
                if (api?.Side == EnumAppSide.Server)
                {
                    try { api.StoreModConfig(cfg, "fangforge/combat.json"); } catch { }
                }
            }
            cfg.Sanitize();
            return cfg;
        }
    }

    /// <summary>
    /// Heuristic weapon classifier (P06 Balance): maps Fang &amp; Forge weapons, vanilla tools/weapons,
    /// and unpatched 3rd-party modded weapons to grounded physical melee parameters (reach, arc,
    /// stamina cost, damage class, wall-clank sensitivity, and trauma affinities).
    /// </summary>
    public static class FangForgeWeaponHeuristics
    {
        public static bool IsShield(ItemStack stack)
        {
            var coll = stack?.Collectible;
            if (coll == null) return false;
            if (coll is ItemShield) return true;
            string code = coll.Code?.ToString()?.ToLowerInvariant() ?? "";
            return code.Contains("shield") || code.Contains("buckler") || code.Contains("targe");
        }

        public static bool IsNonCombatUtilityTool(ItemStack stack)
        {
            var coll = stack?.Collectible;
            if (coll == null) return false;
            if (coll.Tool is EnumTool.Pickaxe or EnumTool.Shovel or EnumTool.Hoe or EnumTool.Saw
                or EnumTool.Chisel or EnumTool.Shears or EnumTool.Scythe or EnumTool.Wrench)
            {
                return true;
            }
            if (coll.Tool == EnumTool.Hammer)
            {
                string lower = coll.Code?.ToString()?.ToLowerInvariant() ?? "";
                if (coll.Code?.Domain != "fangforge" && !lower.Contains("warhammer") && !lower.Contains("maul") && !lower.Contains("mace"))
                {
                    return true;
                }
            }
            return false;
        }

        public static WeaponCombatProfile Classify(ItemStack stack, ICoreAPI api)
        {
            var coll = stack?.Collectible;
            if (coll == null)
            {
                return new WeaponCombatProfile(
                    WeaponArchetype.Improvised, EnumDamageType.BluntAttack,
                    2.1f, 38f, 0.30f, 8f, 8f, 0.05f, 0.08f, 0.12f,
                    WallClankSensitive: false, CanSpearBrace: false, IsCombatWeapon: false, BaseAttackPower: 1.0f, SwingCooldownMs: 280);
            }

            string code = coll.Code?.ToString() ?? "";
            string lower = code.ToLowerInvariant();
            float power = Math.Max(1.0f, coll.GetAttackPower(stack));
            float rawRange = coll.AttackRange > 0.1f ? coll.AttackRange : 2.2f;

            // 1. Explicit Fang & Forge pack WeaponLine definition
            var reg = FangForgeSystem.GetRegistry(api);
            string explicitClass = null;
            if (reg != null && reg.WeaponLines.TryGetValue(code, out var line) && !string.IsNullOrWhiteSpace(line.WeaponClass))
            {
                explicitClass = line.WeaponClass.Trim().ToLowerInvariant();
            }
            else if (coll.Attributes?["fangforgeWeaponClass"]?.Exists == true)
            {
                explicitClass = coll.Attributes["fangforgeWeaponClass"].AsString("")?.Trim().ToLowerInvariant();
            }

            WeaponArchetype arch = ResolveArchetype(explicitClass, coll.Tool, lower, rawRange);
            return BuildProfile(arch, power, rawRange);
        }

        static WeaponArchetype ResolveArchetype(string explicitClass, EnumTool? tool, string lower, float rawRange)
        {
            if (!string.IsNullOrEmpty(explicitClass))
            {
                if (explicitClass is "falx" or "sword" or "blade" or "saber" or "katana") return WeaponArchetype.FalxBlade;
                if (explicitClass is "spear" or "lance" or "halberd" or "pike" or "polearm" or "glaive") return WeaponArchetype.SpearPolearm;
                if (explicitClass is "maul" or "hammer" or "warhammer" or "mace" or "club") return WeaponArchetype.MaulHammer;
                if (explicitClass is "axe" or "cleaver" or "hatchet") return WeaponArchetype.Axe;
                if (explicitClass is "knife" or "dagger") return WeaponArchetype.KnifeDagger;
                if (explicitClass is "bow" or "crossbow") return WeaponArchetype.BowRanged;
                if (explicitClass is "harpoon") return WeaponArchetype.Harpoon;
            }

            if (lower.Contains("harpoon")) return WeaponArchetype.Harpoon;
            if (tool is EnumTool.Bow or EnumTool.Sling || lower.Contains("bow-") || lower.Contains("crossbow")) return WeaponArchetype.BowRanged;
            if (tool is EnumTool.Spear || lower.Contains("spear") || lower.Contains("halberd") || lower.Contains("pike") || lower.Contains("lance") || lower.Contains("polearm") || lower.Contains("glaive"))
                return WeaponArchetype.SpearPolearm;
            if (lower.Contains("maul") || lower.Contains("warhammer") || lower.Contains("mace") || lower.Contains("club") || lower.Contains("flail"))
                return WeaponArchetype.MaulHammer;
            if (tool is EnumTool.Sword || lower.Contains("falx") || lower.Contains("sword") || lower.Contains("blade") || lower.Contains("saber") || lower.Contains("katana") || lower.Contains("longsword"))
                return WeaponArchetype.FalxBlade;
            if (tool is EnumTool.Axe || lower.Contains("battleaxe") || lower.Contains("axe-") || lower.Contains("cleaver") || lower.Contains("hatchet"))
                return WeaponArchetype.Axe;
            if (tool is EnumTool.Knife || lower.Contains("knife") || lower.Contains("dagger"))
                return WeaponArchetype.KnifeDagger;

            if (rawRange >= 3.2f) return WeaponArchetype.SpearPolearm;
            return WeaponArchetype.Improvised;
        }

        static WeaponCombatProfile BuildProfile(WeaponArchetype arch, float power, float rawRange)
        {
            return arch switch
            {
                WeaponArchetype.SpearPolearm => new WeaponCombatProfile(
                    arch, EnumDamageType.PiercingAttack,
                    ReachBlocks: GameMath.Clamp(Math.Max(rawRange, 3.45f), 3.1f, 4.2f),
                    SweepHalfArcDeg: 28f, CapsuleRadius: 0.36f,
                    StaminaCost: 14f, PoiseDamage: 20f,
                    BleedFactor: 0.42f, FractureFactor: 0.12f, ConcussionFactor: 0.10f,
                    WallClankSensitive: true, CanSpearBrace: true, IsCombatWeapon: true, BaseAttackPower: power, SwingCooldownMs: 360),

                WeaponArchetype.MaulHammer => new WeaponCombatProfile(
                    arch, EnumDamageType.BluntAttack,
                    ReachBlocks: GameMath.Clamp(Math.Max(rawRange, 2.55f), 2.2f, 3.2f),
                    SweepHalfArcDeg: 46f, CapsuleRadius: 0.44f,
                    StaminaCost: 22f, PoiseDamage: 38f,
                    BleedFactor: 0.08f, FractureFactor: 0.42f, ConcussionFactor: 0.48f,
                    WallClankSensitive: false, CanSpearBrace: false, IsCombatWeapon: true, BaseAttackPower: power, SwingCooldownMs: 480),

                WeaponArchetype.FalxBlade => new WeaponCombatProfile(
                    arch, EnumDamageType.SlashingAttack,
                    ReachBlocks: GameMath.Clamp(Math.Max(rawRange, 2.75f), 2.4f, 3.35f),
                    SweepHalfArcDeg: 58f, CapsuleRadius: 0.38f,
                    StaminaCost: 13f, PoiseDamage: 18f,
                    BleedFactor: 0.46f, FractureFactor: 0.10f, ConcussionFactor: 0.08f,
                    WallClankSensitive: true, CanSpearBrace: false, IsCombatWeapon: true, BaseAttackPower: power, SwingCooldownMs: 340),

                WeaponArchetype.Axe => new WeaponCombatProfile(
                    arch, EnumDamageType.SlashingAttack,
                    ReachBlocks: GameMath.Clamp(Math.Max(rawRange, 2.5f), 2.2f, 3.1f),
                    SweepHalfArcDeg: 50f, CapsuleRadius: 0.38f,
                    StaminaCost: 16f, PoiseDamage: 24f,
                    BleedFactor: 0.32f, FractureFactor: 0.24f, ConcussionFactor: 0.16f,
                    WallClankSensitive: false, CanSpearBrace: false, IsCombatWeapon: true, BaseAttackPower: power, SwingCooldownMs: 400),

                WeaponArchetype.KnifeDagger => new WeaponCombatProfile(
                    arch, EnumDamageType.PiercingAttack,
                    ReachBlocks: GameMath.Clamp(rawRange, 1.85f, 2.35f),
                    SweepHalfArcDeg: 34f, CapsuleRadius: 0.30f,
                    StaminaCost: 8f, PoiseDamage: 9f,
                    BleedFactor: 0.38f, FractureFactor: 0.04f, ConcussionFactor: 0.04f,
                    WallClankSensitive: false, CanSpearBrace: false, IsCombatWeapon: true, BaseAttackPower: power, SwingCooldownMs: 240),

                WeaponArchetype.Harpoon => new WeaponCombatProfile(
                    arch, EnumDamageType.PiercingAttack,
                    ReachBlocks: GameMath.Clamp(Math.Max(rawRange, 2.5f), 2.2f, 3.2f),
                    SweepHalfArcDeg: 30f, CapsuleRadius: 0.34f,
                    StaminaCost: 14f, PoiseDamage: 18f,
                    BleedFactor: 0.35f, FractureFactor: 0.10f, ConcussionFactor: 0.10f,
                    WallClankSensitive: false, CanSpearBrace: false, IsCombatWeapon: true, BaseAttackPower: power, SwingCooldownMs: 380),

                WeaponArchetype.BowRanged => new WeaponCombatProfile(
                    arch, EnumDamageType.PiercingAttack,
                    ReachBlocks: 2.1f, SweepHalfArcDeg: 25f, CapsuleRadius: 0.30f,
                    StaminaCost: 10f, PoiseDamage: 10f,
                    BleedFactor: 0.25f, FractureFactor: 0.05f, ConcussionFactor: 0.05f,
                    WallClankSensitive: false, CanSpearBrace: false, IsCombatWeapon: true, BaseAttackPower: power, SwingCooldownMs: 320),

                _ => new WeaponCombatProfile(
                    WeaponArchetype.Improvised, EnumDamageType.BluntAttack,
                    ReachBlocks: GameMath.Clamp(rawRange, 2.0f, 2.5f),
                    SweepHalfArcDeg: 40f, CapsuleRadius: 0.32f,
                    StaminaCost: 10f, PoiseDamage: 12f,
                    BleedFactor: 0.06f, FractureFactor: 0.12f, ConcussionFactor: 0.14f,
                    WallClankSensitive: false, CanSpearBrace: false, IsCombatWeapon: false, BaseAttackPower: power, SwingCooldownMs: 280),
            };
        }
    }

    /// <summary>
    /// Armor-material deflection matrix (P06 Core 1.1):
    ///   - Slash vs Rigid Plate deflects cleanly with metallic sparks into reduced bruise damage
    ///     (unless defender is staggered/opened by a timed parry counterstrike).
    ///   - Blunt vs Rigid Plate bruises straight through with heightened Concussion &amp; Fracture shock.
    ///   - Pierce/Slash vs Unarmored/Leather drives heavy Bleed trauma.
    /// </summary>
    public static class FangForgeArmorMatrix
    {
        public static ArmorMaterialClass ClassifyDefenderArmor(Entity defender)
        {
            if (defender == null) return ArmorMaterialClass.Unarmored;

            if (defender is EntityPlayer ep && ep.Player?.InventoryManager != null)
            {
                var charInv = ep.Player.InventoryManager.GetOwnInventory(GlobalConstants.characterInvClassName);
                if (charInv == null) return ArmorMaterialClass.Unarmored;

                int armorPieces = 0;
                float weightScore = 0f;
                foreach (var slot in charInv)
                {
                    var st = slot?.Itemstack;
                    if (st?.Collectible == null) continue;
                    var supplier = st.Collectible.GetCollectibleInterface<IWearableStatsSupplier>();
                    if (supplier == null || !supplier.IsArmorType(slot)) continue;

                    armorPieces++;
                    string code = st.Collectible.Code?.ToString()?.ToLowerInvariant() ?? "";
                    var pmod = supplier.GetProtectionModifiers(slot);
                    int tier = pmod?.ProtectionTier ?? 0;
                    float rel = pmod?.RelativeProtection ?? 0f;

                    // Check armor construction BEFORE metal material so iron/steel chainmail & scale classify as ChainLamellar!
                    if (code.Contains("chain") || code.Contains("lamellar") || code.Contains("scale")
                        || code.Contains("brigandine") || code.Contains("mail"))
                    {
                        weightScore += 2.0f;
                    }
                    else if (code.Contains("plate") || code.Contains("clockwork") || code.Contains("blackguard")
                             || code.Contains("forlorn") || code.Contains("obsidian") || code.Contains("basalt")
                             || code.Contains("kilndrake") || code.Contains("pyroclast") || code.Contains("sovereign")
                             || (tier >= 3 && rel >= 0.85f))
                    {
                        weightScore += 3.0f;
                    }
                    else if (code.Contains("leather") || code.Contains("gambeson") || code.Contains("tailored")
                             || code.Contains("jerkin") || code.Contains("improvised") || code.Contains("wood")
                             || code.Contains("pelt") || code.Contains("hide") || code.Contains("fur")
                             || code.Contains("lupine") || code.Contains("ursine"))
                    {
                        weightScore += 1.0f;
                    }
                    else if (tier >= 2)
                    {
                        weightScore += 2.0f;
                    }
                    else
                    {
                        weightScore += 1.0f;
                    }
                }

                if (armorPieces == 0) return ArmorMaterialClass.Unarmored;
                float avg = weightScore / armorPieces;
                if (avg >= 2.45f) return ArmorMaterialClass.RigidPlate;
                if (avg >= 1.60f) return ArmorMaterialClass.ChainLamellar;
                return ArmorMaterialClass.LeatherHide;
            }

            // Non-player entity armor classification (mechanical constructs / armored titans / cracked carapaces)
            string ecode = defender.Code?.ToString()?.ToLowerInvariant() ?? "";
            string broken = defender.WatchedAttributes.GetString(EntityBehaviorMonsterCombat.AttrBrokenParts, "");
            bool carapaceCracked = broken.Contains("carapace", StringComparison.OrdinalIgnoreCase);

            bool isMech = (defender.Properties?.Attributes?["isMechanical"]?.AsBool(false) ?? false)
                          || ecode.Contains("locust") || ecode.Contains("bell") || ecode.Contains("sawblade") || ecode.Contains("eidolon");
            if (isMech)
            {
                return carapaceCracked ? ArmorMaterialClass.ChainLamellar : ArmorMaterialClass.RigidPlate;
            }
            if (ecode.Contains("bear") || ecode.Contains("pig") || ecode.Contains("boar") || ecode.Contains("shiver"))
            {
                return carapaceCracked ? ArmorMaterialClass.LeatherHide : ArmorMaterialClass.ChainLamellar;
            }
            return ArmorMaterialClass.LeatherHide;
        }

        public static ArmorMatchupResult Evaluate(EnumDamageType damageType, ArmorMaterialClass armorClass, bool isCounterstrike)
        {
            if (isCounterstrike)
            {
                // Timed-parry counterstrikes find armor gaps and bypass plate deflection!
                return new ArmorMatchupResult(armorClass, 1.35f, false, 1.15f, 1.25f, 1.25f);
            }

            bool isSlash = damageType == EnumDamageType.SlashingAttack;
            bool isBlunt = damageType is EnumDamageType.BluntAttack or EnumDamageType.Crushing;
            bool isPierce = damageType == EnumDamageType.PiercingAttack;

            if (isSlash)
            {
                return armorClass switch
                {
                    ArmorMaterialClass.RigidPlate => new ArmorMatchupResult(armorClass, 0.58f, true, 0.20f, 0.15f, 0.15f),
                    ArmorMaterialClass.ChainLamellar => new ArmorMatchupResult(armorClass, 0.82f, false, 0.55f, 0.45f, 0.35f),
                    ArmorMaterialClass.LeatherHide => new ArmorMatchupResult(armorClass, 1.05f, false, 1.15f, 0.70f, 0.50f),
                    _ => new ArmorMatchupResult(armorClass, 1.15f, false, 1.45f, 0.80f, 0.50f)
                };
            }

            if (isBlunt)
            {
                return armorClass switch
                {
                    ArmorMaterialClass.RigidPlate => new ArmorMatchupResult(armorClass, 1.22f, false, 0.15f, 1.35f, 1.55f),
                    ArmorMaterialClass.ChainLamellar => new ArmorMatchupResult(armorClass, 1.12f, false, 0.20f, 1.25f, 1.35f),
                    ArmorMaterialClass.LeatherHide => new ArmorMatchupResult(armorClass, 1.00f, false, 0.25f, 1.15f, 1.20f),
                    _ => new ArmorMatchupResult(armorClass, 1.00f, false, 0.30f, 1.10f, 1.15f)
                };
            }

            if (isPierce)
            {
                return armorClass switch
                {
                    ArmorMaterialClass.RigidPlate => new ArmorMatchupResult(armorClass, 0.78f, false, 0.40f, 0.35f, 0.25f),
                    ArmorMaterialClass.ChainLamellar => new ArmorMatchupResult(armorClass, 0.95f, false, 0.85f, 0.60f, 0.35f),
                    ArmorMaterialClass.LeatherHide => new ArmorMatchupResult(armorClass, 1.10f, false, 1.30f, 0.75f, 0.45f),
                    _ => new ArmorMatchupResult(armorClass, 1.20f, false, 1.50f, 0.80f, 0.50f)
                };
            }

            return new ArmorMatchupResult(armorClass, 1.0f, false, 0.50f, 0.50f, 0.50f);
        }

        public static string ClassifyProjectileKind(EntityProjectile proj)
        {
            if (proj == null) return "broadhead";
            string pcode = (proj.ProjectileStack?.Collectible?.Code?.ToString()
                            ?? proj.Code?.ToString()
                            ?? "").ToLowerInvariant();
            string wcode = (proj.WeaponStack?.Collectible?.Code?.ToString() ?? "").ToLowerInvariant();

            if (pcode.Contains("bullet") || pcode.Contains("stone") || wcode.Contains("sling"))
                return "sling";

            if (pcode.Contains("steel") || pcode.Contains("meteoriciron") || pcode.Contains("iron")
                || pcode.Contains("bodkin") || pcode.Contains("erel")
                || pcode.Contains("harpoonbolt-elder") || pcode.Contains("harpoonbolt-explosive")
                || wcode.Contains("crossbow"))
                return "bodkin";

            return "broadhead";
        }

        /// <summary>
        /// Ranged Armor Penetration Curves (P06 Five W's):
        ///   - Bodkin / Iron-Steel Arrows, Crossbow &amp; Heavy Harpoon Bolts punch cleanly through Rigid Plate.
        ///   - Broadhead / Flint / Crude / Bone / Bronze Arrows deflect off Rigid Plate with sparks while
        ///     driving heightened Bleed laceration against Unarmored flesh and Leather hides.
        ///   - Sling bullets transfer Blunt concussion shock even through heavy armor.
        /// </summary>
        public static ArmorMatchupResult EvaluateProjectileMatchup(EntityProjectile proj, ArmorMaterialClass armorClass, bool isCounterstrike)
        {
            if (isCounterstrike)
            {
                return new ArmorMatchupResult(armorClass, 1.35f, false, 1.15f, 1.25f, 1.25f);
            }

            string kind = ClassifyProjectileKind(proj);
            if (kind == "sling")
            {
                return armorClass switch
                {
                    ArmorMaterialClass.RigidPlate => new ArmorMatchupResult(armorClass, 1.10f, false, 0.15f, 1.15f, 1.35f),
                    ArmorMaterialClass.ChainLamellar => new ArmorMatchupResult(armorClass, 1.05f, false, 0.20f, 1.10f, 1.25f),
                    ArmorMaterialClass.LeatherHide => new ArmorMatchupResult(armorClass, 1.00f, false, 0.25f, 1.05f, 1.15f),
                    _ => new ArmorMatchupResult(armorClass, 1.00f, false, 0.25f, 1.05f, 1.15f)
                };
            }

            if (kind == "bodkin")
            {
                return armorClass switch
                {
                    ArmorMaterialClass.RigidPlate => new ArmorMatchupResult(armorClass, 1.08f, false, 0.65f, 0.55f, 0.35f),
                    ArmorMaterialClass.ChainLamellar => new ArmorMatchupResult(armorClass, 1.12f, false, 0.95f, 0.65f, 0.35f),
                    ArmorMaterialClass.LeatherHide => new ArmorMatchupResult(armorClass, 1.05f, false, 1.15f, 0.65f, 0.40f),
                    _ => new ArmorMatchupResult(armorClass, 1.08f, false, 1.25f, 0.70f, 0.40f)
                };
            }

            // Broadhead / flint / crude / bone / bronze arrows: spark-deflected off Rigid Plate, lethal bleed vs flesh/hide
            return armorClass switch
            {
                ArmorMaterialClass.RigidPlate => new ArmorMatchupResult(armorClass, 0.55f, true, 0.20f, 0.15f, 0.15f),
                ArmorMaterialClass.ChainLamellar => new ArmorMatchupResult(armorClass, 0.85f, false, 0.65f, 0.45f, 0.30f),
                ArmorMaterialClass.LeatherHide => new ArmorMatchupResult(armorClass, 1.18f, false, 1.45f, 0.75f, 0.45f),
                _ => new ArmorMatchupResult(armorClass, 1.28f, false, 1.75f, 0.85f, 0.50f)
            };
        }
    }
}
