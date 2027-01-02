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
using Vintagestory.GameContent;

namespace FangAndForge
{
    /// <summary>
    /// Zero-Harmony Monster Hunter combat mechanics behavior (`fangforgemonstercombat`):
    ///   - 6 targeted hit-zones (head, wings, tail, carapace, limbs, core) resolved cleanly in local
    ///     entity space normalized against real SelectionBox dimensions (works on vanilla bears AND
    ///     capped-hitbox 48-block multi-legged Elder Sovereign Wyrms!).
    ///   - Slash / Blunt / Pierce damage-type matchups &amp; cumulative per-part break thresholds:
    ///       * Head Break: breaks horns/antlers/skull (bonus carve guaranteed)
    ///       * Tail Sever (Slash required!): spawns a live severed tail material drop right mid-fight!
    ///       * Wing Shred: grounds flying creatures via Calendar.TotalHours (`fangforgeGroundedUntil`)
    ///       * Carapace Crack: exposes armored hides to Slash damage (`0.78x -> 1.20x`)
    ///       * Limb Break: triggers a 4.5s Stagger / Topple window
    ///   - 4 Monster Tempo States (`Calm` -> `Enraged` -> `Exhausted` -> `Limping` Capture-Ready)
    ///   - Kill-Quality tracking (`clean` / `fracture` / `scorched` / `temporal_purge`)
    ///   - Capture / Subdue interaction (`fangforge:snare-rope`, `fangforge:bait-sedative`) on
    ///     wounded (&lt;= 28% HP) wild living creatures (mechanical constructs cannot be sedated/captured).
    /// </summary>
    public sealed class EntityBehaviorMonsterCombat : EntityBehavior
    {
        public const string AttrState = "fangforgeState";
        public const string AttrBrokenParts = "fangforgeBrokenParts";
        public const string AttrKillQuality = "fangforgeKillQuality";
        public const string AttrGroundedUntil = "fangforgeGroundedUntil";
        public const string AttrToppledUntil = "fangforgeToppledUntil";
        public const string AttrWingsShredded = "fangforgeWingsShredded";
        public const string AttrBladderVentedUntil = "fangforgeBladderVentedUntil";
        public const string AttrCaptureReady = "fangforgeCaptureReady";
        public const string AttrHunterDied = "fangforgeHunterDied";

        readonly DropProfile profile;
        readonly Dictionary<string, float> partDamage = new(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> brokenParts = new(StringComparer.OrdinalIgnoreCase);

        float recentBurstDmg;
        float burstDecayTimer;
        double enrageUntilHours;
        double exhaustedUntilHours;
        double toppledUntilHours;
        double lastAerialNotifySec;
        float tickAccum;
        bool captured;

        // Kill-quality damage accumulators
        float bluntOrCrushDmg;
        float fireOrExplosiveDmg;
        float cleanPrecisionDmg;

        public IReadOnlyCollection<string> BrokenParts => brokenParts;
        public string State => entity.WatchedAttributes.GetString(AttrState, "calm");
        public bool HadHunterDeath => entity.WatchedAttributes.GetBool(AttrHunterDied, false);
        public bool LastHitGuardDeflected { get; private set; }
        public bool LastHitGuardBroken { get; private set; }

        public void RecordHunterDeath()
        {
            if (entity?.Api?.Side != EnumAppSide.Server || !entity.Alive) return;
            entity.WatchedAttributes.SetBool(AttrHunterDied, true);
            entity.WatchedAttributes.MarkPathDirty(AttrHunterDied);
        }

        public EntityBehaviorMonsterCombat(Entity entity, DropProfile profile) : base(entity)
        {
            this.profile = profile;
            if (entity.Api?.Side == EnumAppSide.Server)
            {
                if (!entity.WatchedAttributes.HasAttribute(AttrState))
                {
                    entity.WatchedAttributes.SetString(AttrState, "calm");
                }
                LoadBrokenPartsFromAttr();
                SanitizeLoadedTimers();

                var hp = entity.GetBehavior<EntityBehaviorHealth>();
                if (hp != null)
                {
                    hp.onDamaged += HandleHealthDamaged;
                }
                var taskAi = entity.GetBehavior<EntityBehaviorTaskAI>();
                if (taskAi?.TaskManager != null)
                {
                    taskAi.TaskManager.OnTaskStarted += HandleAiTaskStarted;
                }
            }
        }

        public override void OnEntityDeath(DamageSource damageSourceForDeath)
        {
            base.OnEntityDeath(damageSourceForDeath);
            if (entity?.Api?.Side == EnumAppSide.Server)
            {
                if (entity.WatchedAttributes.GetBool(AttrCaptureReady, false))
                {
                    entity.WatchedAttributes.SetBool(AttrCaptureReady, false);
                    entity.WatchedAttributes.MarkPathDirty(AttrCaptureReady);
                }
                if (State != "dead")
                {
                    entity.WatchedAttributes.SetString(AttrState, "dead");
                    entity.WatchedAttributes.MarkPathDirty(AttrState);
                }
            }
        }

        public override void OnEntityDespawn(EntityDespawnData despawn)
        {
            base.OnEntityDespawn(despawn);
            if (entity.Api?.Side == EnumAppSide.Server)
            {
                var hp = entity.GetBehavior<EntityBehaviorHealth>();
                if (hp != null) hp.onDamaged -= HandleHealthDamaged;
                var taskAi = entity.GetBehavior<EntityBehaviorTaskAI>();
                if (taskAi?.TaskManager != null) taskAi.TaskManager.OnTaskStarted -= HandleAiTaskStarted;
            }
        }

        void HandleAiTaskStarted(IAiTask task)
        {
            if (entity?.Api?.Side != EnumAppSide.Server || !entity.Alive || task == null) return;
            if (task is AiTaskMeleeAttack or AiTaskTelegraphStrike)
            {
                if (NowHours() < toppledUntilHours)
                {
                    // Suppress melee attacks smoothly while toppled/staggered without breaking pathfinder!
                    var taskAi = entity.GetBehavior<EntityBehaviorTaskAI>();
                    try { taskAi?.TaskManager?.StopTask(task.GetType()); } catch { }
                    return;
                }
                if (task is AiTaskMeleeAttack)
                {
                    AiTaskTelegraphStrike.EmitTelegraphCue(entity, FangForgeCombatManager.GetConfig(entity.Api).TelegraphMinWindupMs);
                }
            }
        }

        public override string PropertyName() => "fangforgemonstercombat";

        double NowHours() => entity.World?.Calendar?.TotalHours ?? 0.0;

        double RealSecondsToGameHours(double realSec)
        {
            double speed = Math.Max(1.0, entity.World?.Calendar?.SpeedOfTime ?? 60.0);
            return (realSec * speed) / 3600.0;
        }

        void SanitizeLoadedTimers()
        {
            double now = NowHours();
            double maxPlausible = RealSecondsToGameHours(30.0);
            double grounded = entity.WatchedAttributes.GetDouble(AttrGroundedUntil, 0.0);
            if (grounded > now + maxPlausible || grounded <= now)
            {
                if (entity.WatchedAttributes.HasAttribute(AttrGroundedUntil))
                {
                    entity.WatchedAttributes.SetDouble(AttrGroundedUntil, 0.0);
                    entity.WatchedAttributes.MarkPathDirty(AttrGroundedUntil);
                }
            }
            double vented = entity.WatchedAttributes.GetDouble(AttrBladderVentedUntil, 0.0);
            if (vented > now + maxPlausible || vented <= now)
            {
                if (entity.WatchedAttributes.HasAttribute(AttrBladderVentedUntil))
                {
                    entity.WatchedAttributes.SetDouble(AttrBladderVentedUntil, 0.0);
                    entity.WatchedAttributes.MarkPathDirty(AttrBladderVentedUntil);
                }
            }
            double toppled = entity.WatchedAttributes.GetDouble(AttrToppledUntil, 0.0);
            if (toppled > now + maxPlausible || toppled <= now)
            {
                toppledUntilHours = 0.0;
                if (entity.WatchedAttributes.HasAttribute(AttrToppledUntil))
                {
                    entity.WatchedAttributes.SetDouble(AttrToppledUntil, 0.0);
                }
            }
            else
            {
                toppledUntilHours = toppled;
            }
            // Clear any stale harpoon tether or AI guard attributes persisted across a save/reload!
            if (entity.WatchedAttributes.HasAttribute(FangForgeHarpoonManager.AttrTetherUntil))
            {
                FangForgeHarpoonManager.ClearEntityTetherAttributes(entity);
            }
            if (entity.WatchedAttributes.GetBool(AiTaskShieldGuard.AttrAiGuarding, false))
            {
                AiTaskShieldGuard.ClearGuardState(entity);
            }
        }

        public void ApplyHarpoonImpact(float bonusPartDmg, string zone, IServerPlayer player)
        {
            if (entity.Api?.Side != EnumAppSide.Server || !entity.Alive || bonusPartDmg <= 0f || string.IsNullOrEmpty(zone)) return;
            if (brokenParts.Contains(zone) || !IsZoneBreakable(zone)) return;
            var hp = entity.GetBehavior<EntityBehaviorHealth>();
            float maxHp = Math.Max(10f, hp?.MaxHealth ?? 20f);
            float threshold = GetBreakThreshold(zone, maxHp);
            float next = (partDamage.TryGetValue(zone, out float prev) ? prev : 0f) + bonusPartDmg;
            if (zone == "tail") next = Math.Min(next, threshold * 0.95f); // Tail sever strictly requires Slash!
            partDamage[zone] = next;
            if (next >= threshold)
            {
                TriggerPartBreak(zone, player, NowHours());
            }
        }

        public void ApplyOrdnanceStagger(double realSeconds)
        {
            if (entity.Api?.Side != EnumAppSide.Server || !entity.Alive) return;
            double until = NowHours() + RealSecondsToGameHours(realSeconds);
            if (until > toppledUntilHours)
            {
                toppledUntilHours = until;
                entity.WatchedAttributes.SetDouble(AttrToppledUntil, toppledUntilHours);
                entity.WatchedAttributes.MarkPathDirty(AttrToppledUntil);
            }
        }

        public void ApplyAerialGrounding(double realSeconds)
        {
            if (entity.Api?.Side != EnumAppSide.Server || !entity.Alive) return;
            double until = NowHours() + RealSecondsToGameHours(realSeconds);
            entity.WatchedAttributes.SetDouble(AttrGroundedUntil, until);
            entity.WatchedAttributes.MarkPathDirty(AttrGroundedUntil);
            entity.Pos.Motion.Y = -0.20;
        }

        public void ApplyBladderVent(double realSeconds)
        {
            if (entity.Api?.Side != EnumAppSide.Server || !entity.Alive) return;
            double until = NowHours() + RealSecondsToGameHours(realSeconds);
            entity.WatchedAttributes.SetDouble(AttrBladderVentedUntil, until);
            entity.WatchedAttributes.MarkPathDirty(AttrBladderVentedUntil);
        }

        void LoadBrokenPartsFromAttr()
        {
            brokenParts.Clear();
            string raw = entity.WatchedAttributes.GetString(AttrBrokenParts, "");
            if (string.IsNullOrEmpty(raw)) return;
            foreach (var p in raw.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                brokenParts.Add(p.Trim());
            }
        }

        void SaveBrokenParts()
        {
            entity.WatchedAttributes.SetString(AttrBrokenParts, string.Join(",", brokenParts));
            entity.WatchedAttributes.SetBool(EntityBehaviorCrownHarvest.AttrPartBreak, brokenParts.Count > 0);
            entity.WatchedAttributes.MarkPathDirty(AttrBrokenParts);
            entity.WatchedAttributes.MarkPathDirty(EntityBehaviorCrownHarvest.AttrPartBreak);
        }

        public override void OnGameTick(float dt)
        {
            base.OnGameTick(dt);
            if (entity.Api?.Side != EnumAppSide.Server || !entity.Alive) return;

            tickAccum += dt;
            if (tickAccum < 0.5f) return;
            float elapsed = tickAccum;
            tickAccum = 0f;

            double nowH = NowHours();

            if (recentBurstDmg > 0f)
            {
                burstDecayTimer += elapsed;
                if (burstDecayTimer >= 1.0f)
                {
                    recentBurstDmg = Math.Max(0f, recentBurstDmg - 2.5f);
                    burstDecayTimer = 0f;
                }
            }

            // Apply brief Topple stagger damping
            if (nowH < toppledUntilHours)
            {
                entity.Pos.Motion.X *= 0.25;
                entity.Pos.Motion.Z *= 0.25;
            }

            // Update Monster Tempo State machine
            var hp = entity.GetBehavior<EntityBehaviorHealth>();
            float hpPct = (hp != null && hp.MaxHealth > 0f) ? (hp.Health / hp.MaxHealth) : 1.0f;

            string nextState = "calm";
            if (hpPct <= 0.25f)
            {
                nextState = "limping";
                entity.Stats.Set("walkspeed", "fangforgestate", -0.28f, false);
            }
            else if (nowH < enrageUntilHours)
            {
                nextState = "enraged";
                entity.Stats.Set("walkspeed", "fangforgestate", 0.20f, false);
            }
            else if (nowH < exhaustedUntilHours)
            {
                nextState = "exhausted";
                entity.Stats.Set("walkspeed", "fangforgestate", -0.22f, false);
            }
            else
            {
                entity.Stats.Remove("walkspeed", "fangforgestate");
            }

            if (State != nextState)
            {
                entity.WatchedAttributes.SetString(AttrState, nextState);
                entity.WatchedAttributes.MarkPathDirty(AttrState);
            }

            bool isMech = IsTagPresent("mechanical") || (entity.Properties?.Attributes?["isMechanical"]?.AsBool(false) ?? false);
            var harvest = entity.GetBehavior<EntityBehaviorCrownHarvest>();
            bool bondedBlocked = harvest != null && profile != null && profile.SuppressCrownOnBonded && harvest.IsBondedAnimal();
            bool captureReady = hpPct <= 0.28f && !isMech && !bondedBlocked;
            if (entity.WatchedAttributes.GetBool(AttrCaptureReady, false) != captureReady)
            {
                entity.WatchedAttributes.SetBool(AttrCaptureReady, captureReady);
                entity.WatchedAttributes.MarkPathDirty(AttrCaptureReady);
            }
        }

        float HandleHealthDamaged(float damage, DamageSource damageSource)
        {
            LastHitGuardDeflected = false;
            LastHitGuardBroken = false;
            if (entity.Api?.Side != EnumAppSide.Server || !entity.Alive || damage <= 0f || profile == null) return damage;

            var attacker = damageSource?.GetCauseEntity() as EntityAgent;
            var attackerPlayer = (attacker as EntityPlayer)?.Player as IServerPlayer;
            var hp = entity.GetBehavior<EntityBehaviorHealth>();
            float maxHp = Math.Max(10f, hp?.MaxHealth ?? 20f);

            // 1. Resolve true weapon damage class (VS 1.22.8 EntityAgent melee sends BluntAttack for all tools!)
            ResolveEffectiveDamageClass(damageSource, attacker, out bool isSlash, out bool isBlunt, out bool isPierce);
            var dtype = damageSource?.Type ?? EnumDamageType.SlashingAttack;
            bool isExplosion = damageSource?.Source == EnumDamageSource.Explosion;

            // Track Kill Quality damage mix
            if (isExplosion) fireOrExplosiveDmg += damage;
            else if (dtype is EnumDamageType.Fire or EnumDamageType.Heat or EnumDamageType.Frost) fireOrExplosiveDmg += damage;
            else if (isBlunt) bluntOrCrushDmg += damage;
            else cleanPrecisionDmg += damage;
            UpdateKillQuality();

            // 2. Resolve targeted Hit-Zone cleanly in local entity space (SelectionBox-normalized!)
            string zone = ResolveHitZone(damageSource, attacker);

            // 3. Apply Hit-Zone & State damage multipliers BEFORE EntityBehaviorHealth subtracts HP!
            float dmgMult = 1.0f;
            float partMult = 1.0f;
            double nowH = NowHours();
            bool isToppled = nowH < toppledUntilHours;
            bool isExhausted = State == "exhausted";

            switch (zone)
            {
                case "head":
                    dmgMult = isBlunt ? 1.25f : 1.12f;
                    partMult = isBlunt ? 1.40f : 1.10f;
                    break;
                case "tail":
                    dmgMult = isSlash ? 1.15f : 0.95f;
                    partMult = isSlash ? 1.45f : 0.25f;
                    break;
                case "wings":
                    dmgMult = (isPierce || isSlash) ? 1.18f : 0.95f;
                    partMult = (isPierce || isSlash) ? 1.35f : 0.90f;
                    break;
                case "carapace":
                    bool cracked = brokenParts.Contains("carapace");
                    dmgMult = cracked ? (isSlash ? 1.20f : 1.10f) : (isBlunt ? 1.20f : 0.78f);
                    partMult = isBlunt ? 1.50f : 0.70f;
                    break;
                case "limbs":
                    dmgMult = 1.0f;
                    partMult = isBlunt ? 1.25f : 1.10f;
                    break;
                case "core":
                    bool exposed = State == "enraged" || isToppled || brokenParts.Contains("carapace");
                    dmgMult = exposed ? 1.32f : 0.95f;
                    partMult = exposed ? 1.30f : 0.80f;
                    break;
            }

            if (isExplosion) partMult *= 1.65f;
            if (isExhausted) partMult *= 1.35f;
            if (isToppled) dmgMult *= 1.18f;

            // Monster Hunter Elemental / Physical Weakness Bonus (+12% when exploiting CombatProfile.Weaknesses!)
            if (MatchesProfileWeakness(dtype, isSlash, isBlunt, isPierce, isExplosion, out string matchedWeakness))
            {
                dmgMult *= 1.12f;
                entity.WatchedAttributes.SetString("fangforgeLastWeakness", matchedWeakness);
            }
            else if (entity.WatchedAttributes.HasAttribute("fangforgeLastWeakness"))
            {
                entity.WatchedAttributes.RemoveAttribute("fangforgeLastWeakness");
            }

            bool isCounter = attacker?.GetBehavior<EntityBehaviorCombatState>()?.HasCounterWindow() ?? false;
            var attackerCombat = attacker?.GetBehavior<EntityBehaviorCombatState>();

            // P06 Tactical Enemy Shield Guard: Slash/Pierce deflects with sparks; Blunt/Explosive/Counterstrike shatters guard!
            if (AiTaskShieldGuard.IsEntityGuarding(entity))
            {
                if (isBlunt || isExplosion || isCounter)
                {
                    LastHitGuardBroken = true;
                    AiTaskShieldGuard.ClearGuardState(entity);
                    PlayerWeaponSweepSystem.TryInterruptAndStagger(entity, 1.8, FangForgeCombatManager.GetConfig(entity.Api));
                    dmgMult *= 1.25f;
                    partMult *= 1.30f;
                    EntityBehaviorCombatState.SpawnSparks(entity.World, entity.Pos.XYZ.Add(0, 0.9, 0), ColorUtil.ToRgba(250, 255, 206, 84), 22);
                    entity.World.PlaySoundAt(new AssetLocation("game:sounds/effect/crusher-impact1"), entity, null, true, 20f);
                    if (attackerPlayer != null)
                    {
                        var cs = attackerCombat;
                        FangForgeCombatManager.SendFeedback(attackerPlayer, new CombatFeedbackPacket
                        {
                            EventKind = "guard_break",
                            HitStopMs = 65,
                            HitZone = zone,
                            DamageApplied = damage * dmgMult,
                            Stamina = cs?.Stamina ?? 100f,
                            MaxStamina = cs?.MaxStamina ?? 100f,
                            Posture = cs?.Posture ?? 100f,
                            TargetEntityId = entity.EntityId,
                            Detail = $"GUARD BREAK on {entity.GetName()}!"
                        });
                        attackerPlayer.SendMessage(0, $"[Fang & Forge] GUARD BREAK! Shattered {entity.GetName()}'s defensive stance (1.8s stagger)!", EnumChatType.Notification);
                    }
                }
                else
                {
                    LastHitGuardDeflected = true;
                    dmgMult *= 0.35f;
                    partMult *= 0.30f;
                    EntityBehaviorCombatState.SpawnSparks(entity.World, entity.Pos.XYZ.Add(0, 0.9, 0), ColorUtil.ToRgba(240, 168, 212, 255), 14);
                    entity.World.PlaySoundAt(new AssetLocation("game:sounds/effect/anvilhit1"), entity, null, true, 18f);
                    if (attackerPlayer != null)
                    {
                        var cs = attackerCombat;
                        FangForgeCombatManager.SendFeedback(attackerPlayer, new CombatFeedbackPacket
                        {
                            EventKind = "armor_deflect",
                            HitStopMs = 30,
                            HitZone = zone,
                            DamageApplied = damage * dmgMult,
                            Stamina = cs?.Stamina ?? 100f,
                            MaxStamina = cs?.MaxStamina ?? 100f,
                            Posture = cs?.Posture ?? 100f,
                            TargetEntityId = entity.EntityId,
                            Detail = "Enemy guard deflected Slash — crush with Blunt or Counterstrike!"
                        });
                    }
                }
            }

            // P06 Ranged Synergy: Bodkin/Steel vs Broadhead/Flint armor-material penetration curve on projectile hits!
            if (damageSource?.SourceEntity is EntityProjectile proj)
            {
                var defenderArmor = FangForgeArmorMatrix.ClassifyDefenderArmor(entity);
                var projMatch = FangForgeArmorMatrix.EvaluateProjectileMatchup(proj, defenderArmor, isCounter);
                dmgMult *= projMatch.DamageMultiplier;
                if (isCounter) attackerCombat?.ConsumeCounterWindow();
                if (projMatch.Deflected)
                {
                    EntityBehaviorCombatState.SpawnSparks(entity.World, entity.Pos.XYZ.Add(0, 0.85, 0), ColorUtil.ToRgba(235, 255, 184, 96), 10);
                    entity.World.PlaySoundAt(new AssetLocation("game:sounds/effect/anvilhit1"), entity, null, true, 16f);
                }
            }

            // Monster Hunter Aerial / Rope-Swinging Boarding Strike Bonus (works with Atlas Core ropes & mid-air leaps!)
            if (attacker != null && !isExplosion)
            {
                bool onAtlasRope = FangForgeAtlasBridge.IsOnRope(attacker);
                bool airborne = !attacker.OnGround && !attacker.Swimming && !attacker.FeetInLiquid && attacker.MountedOn == null;
                if (onAtlasRope || airborne)
                {
                    bool targetTethered = FangForgeHarpoonManager.IsEntityTethered(entity);
                    float aerialDmg = targetTethered ? 1.45f : 1.35f;
                    float aerialPart = targetTethered ? 1.65f : 1.50f;
                    dmgMult *= aerialDmg;
                    partMult *= aerialPart;
                    entity.WatchedAttributes.SetFloat("fangforgeLastAerialMult", aerialDmg);
                    SpawnCombatBurst(ColorUtil.ToRgba(240, 128, 244, 255), 14);
                    double nowSec = (entity.World?.ElapsedMilliseconds ?? 0L) / 1000.0;
                    if (attackerPlayer != null && nowSec - lastAerialNotifySec >= 1.5)
                    {
                        lastAerialNotifySec = nowSec;
                        string tag = targetTethered ? "AERIAL BOARDING STRIKE" : (onAtlasRope ? "ROPE-SWING STRIKE" : "AERIAL STRIKE");
                        attackerPlayer.SendMessage(0,
                            $"[Fang & Forge] {tag}! (+{(int)Math.Round((aerialDmg - 1f) * 100)}% dmg · +{(int)Math.Round((aerialPart - 1f) * 100)}% part-break)",
                            EnumChatType.Notification);
                    }
                }
            }

            // Apply Fang & Forge weapon tag bonuses & active combat jewels (Part-Breaker / Slugger / Wyrm-Slayer!)
            double sluggerToppleBonusSec = 0.0;
            if (attacker != null || damageSource?.SourceEntity is EntityProjectile)
            {
                dmgMult *= ComputeFangWeaponMultiplier(damageSource, attacker, out float jewelPartMult, out float jewelSluggerMult, out sluggerToppleBonusSec);
                partMult *= jewelPartMult;
                if (isBlunt && zone is "head" or "carapace" or "limbs")
                {
                    partMult *= jewelSluggerMult;
                }
            }

            damage *= dmgMult;

            // Dispatch zero-DLL fangforge.weaponTraits customHook ("hit") across weapon innate traits & socketed weapon/armor jewels
            if (attacker != null && entity.Api is ICoreServerAPI sapiHook)
            {
                var hookReg = FangForgeSystem.GetRegistry(sapiHook);
                var hookWeapon = FangForgeSystem.ResolveAttackWeaponStack(damageSource);
                float hookBonus = FangForgeSystem.InvokeWeaponTraitHooks(sapiHook, hookReg, attacker, entity, hookWeapon, "hit");
                if (hookBonus > 0f)
                {
                    damage += hookBonus;
                }
            }

            // 4. Accumulate Hit-Zone Part-Break damage & trigger breaks!
            if (!brokenParts.Contains(zone) && IsZoneBreakable(zone))
            {
                float threshold = GetBreakThreshold(zone, maxHp);
                float next = (partDamage.TryGetValue(zone, out float prev) ? prev : 0f) + damage * partMult;

                // Monster Hunter rule: Tail Sever strictly requires Slash damage to slice the tail off!
                if (zone == "tail" && !isSlash)
                {
                    partDamage[zone] = Math.Min(next, threshold * 0.95f);
                }
                else
                {
                    partDamage[zone] = next;
                    if (next >= threshold)
                    {
                        TriggerPartBreak(zone, attackerPlayer, nowH, isBlunt ? sluggerToppleBonusSec : 0.0);
                    }
                }
            }

            // 5. Monster Enrage trigger on heavy burst damage (only on sturdy beasts/dragons >= 28 HP)
            if (maxHp >= 28f && State == "calm")
            {
                recentBurstDmg += damage;
                if (recentBurstDmg >= maxHp * 0.24f)
                {
                    recentBurstDmg = 0f;
                    enrageUntilHours = nowH + RealSecondsToGameHours(22.0);
                    exhaustedUntilHours = enrageUntilHours + RealSecondsToGameHours(14.0);
                    entity.WatchedAttributes.SetString(AttrState, "enraged");
                    entity.WatchedAttributes.MarkPathDirty(AttrState);
                    SpawnCombatBurst(ColorUtil.ToRgba(235, 255, 118, 42), 20);
                    attackerPlayer?.SendMessage(0, $"[Fang & Forge] {entity.GetName()} is ENRAGED! Watch its strikes — its Core is exposed!", EnumChatType.Notification);
                }
            }

            return damage;
        }

        public string ResolveHitZone(DamageSource src, EntityAgent attacker)
        {
            // Project hit position (or attacker eye-ray at exact entity distance) into entity's local Forward/Up frame
            Vec3d hitWorld;
            if (src?.HitPosition != null)
            {
                hitWorld = entity.Pos.XYZ.Add(src.HitPosition);
            }
            else if (attacker != null)
            {
                Vec3d eye = attacker.Pos.XYZ.Add(attacker.LocalEyePos);
                double dist = GameMath.Clamp(eye.DistanceTo(entity.Pos.XYZ), 0.7, 8.5);
                Vec3f view = attacker.Pos.GetViewVector();
                hitWorld = eye.Add(view.X * dist, view.Y * dist, view.Z * dist);
            }
            else
            {
                hitWorld = entity.Pos.XYZ.Add(0, (entity.SelectionBox?.Y2 ?? 1.2f) * 0.5, 0);
            }

            double dx = hitWorld.X - entity.Pos.X;
            double dy = hitWorld.Y - entity.Pos.Y;
            double dz = hitWorld.Z - entity.Pos.Z;

            double yaw = entity.Pos.Yaw;
            double fx = Math.Sin(yaw);
            double fz = Math.Cos(yaw);
            double rx = Math.Cos(yaw);
            double rz = -Math.Sin(yaw);

            double localFwd = dx * fx + dz * fz;
            double localSide = Math.Abs(dx * rx + dz * rz);

            // Normalize against real SelectionBox dimensions so capped 9.5-block Elder Dragons still expose head/tail/wings!
            float scale = entity.GetBehavior<EntityBehaviorCrownHarvest>()?.ResolveScale() ?? 1.0f;
            float baseLen = profile.ScaleConfig?.BaseLengthBlocks ?? 1.6f;
            float boxSpan = entity.SelectionBox != null
                ? Math.Max(entity.SelectionBox.XSize, entity.SelectionBox.ZSize)
                : baseLen * scale;
            float effectiveSpan = Math.Min(baseLen * scale, Math.Max(1.0f, boxSpan));
            float halfLen = Math.Max(0.45f, effectiveSpan * 0.45f);
            float h = Math.Max(0.8f, entity.SelectionBox?.Y2 ?? 1.2f);

            bool isAir = entity.Properties?.Habitat == EnumHabitat.Air;
            bool hasWings = isAir || (profile.CombatProfile?.BreakableZones?.Contains("wings") ?? false);

            if (hasWings && localSide > halfLen * 0.52 && dy > h * 0.30) return "wings";
            if (localFwd >= halfLen * 0.38) return "head";
            if (localFwd <= -halfLen * 0.36) return "tail";
            if (dy < h * 0.34) return "limbs";
            if (dy > h * 0.72) return "carapace";
            return "core";
        }

        bool IsZoneBreakable(string zone)
        {
            var cp = profile.CombatProfile;
            if (cp?.BreakableZones != null && cp.BreakableZones.Length > 0)
            {
                return cp.BreakableZones.Any(z => string.Equals(z, zone, StringComparison.OrdinalIgnoreCase));
            }
            if (zone == "wings") return entity.Properties?.Habitat == EnumHabitat.Air;
            return zone is "head" or "tail" or "carapace" or "limbs";
        }

        float GetBreakThreshold(string zone, float maxHp)
        {
            float frac = zone switch
            {
                "head" => 0.24f,
                "tail" => 0.26f,
                "wings" => 0.22f,
                "carapace" => 0.28f,
                "limbs" => 0.22f,
                _ => 0.30f
            };
            return Math.Max(5.0f, maxHp * frac);
        }

        void TriggerPartBreak(string zone, IServerPlayer player, double nowH, double extraToppleSec = 0.0)
        {
            brokenParts.Add(zone);
            SaveBrokenParts();

            double toppleDur = (zone == "limbs" ? 4.5 : 2.5) + Math.Max(0.0, extraToppleSec);
            string msg = zone switch
            {
                "head" => $"HEAD BREAK on {entity.GetName()}! Horns/Skull fractured — bonus trophy carve unlocked!",
                "tail" => $"TAIL SEVERED on {entity.GetName()}! Grab the severed tail material on the ground!",
                "wings" => $"WING SHRED on {entity.GetName()}! Forced out of the sky for recovery!",
                "carapace" => $"CARAPACE CRACKED on {entity.GetName()}! Armor exposed to Slash weapons!",
                "limbs" => $"LIMB BREAK on {entity.GetName()}! Toppled for {toppleDur:0.0}s!",
                _ => $"CORE FRACTURED on {entity.GetName()}!"
            };

            SpawnCombatBurst(ColorUtil.ToRgba(240, 255, 224, 108), 26);
            entity.World.PlaySoundAt(new AssetLocation("fangforge:sounds/combat/part-break"), entity, null, true, 22f);
            player?.SendMessage(0, $"[Fang & Forge] {msg}", EnumChatType.Notification);

            if (zone == "limbs" || zone == "head")
            {
                toppledUntilHours = nowH + RealSecondsToGameHours(toppleDur);
                entity.WatchedAttributes.SetDouble(AttrToppledUntil, toppledUntilHours);
                entity.WatchedAttributes.MarkPathDirty(AttrToppledUntil);
            }
            if (zone == "wings" && entity.Properties?.Habitat == EnumHabitat.Air)
            {
                var harvest = entity.GetBehavior<EntityBehaviorCrownHarvest>();
                if (harvest == null || !harvest.IsBondedAnimal())
                {
                    entity.WatchedAttributes.SetBool(AttrWingsShredded, true);
                    entity.WatchedAttributes.MarkPathDirty(AttrWingsShredded);
                }
                ApplyAerialGrounding(7.5);
            }
            if ((zone == "core" || zone == "carapace") && entity.Properties?.Habitat == EnumHabitat.Air)
            {
                ApplyBladderVent(8.0);
            }
            SpawnMidFightBreakDrop(zone, player);
        }

        void SpawnMidFightBreakDrop(string zone, IServerPlayer player)
        {
            var zoneDrops = profile.CombatProfile?.ZoneBreakDrops;
            if (zoneDrops == null || !zoneDrops.TryGetValue(zone, out var list) || list == null || list.Count == 0) return;

            var rand = entity.World.Rand;
            var harvest = entity.GetBehavior<EntityBehaviorCrownHarvest>();
            if (harvest != null && harvest.ShouldSuppressCrownDrops()) return;

            foreach (var entry in list)
            {
                if (rand.NextDouble() > entry.Chance) continue;
                var loc = new AssetLocation(entry.Code);
                CollectibleObject obj = (CollectibleObject)entity.World.GetItem(loc) ?? entity.World.GetBlock(loc);
                if (obj == null) continue;
                int qty = entry.QtyMin == entry.QtyMax ? entry.QtyMin : rand.Next(entry.QtyMin, entry.QtyMax + 1);
                var stack = new ItemStack(obj, Math.Max(1, qty));
                if (entry.StampTrophyRecord && harvest != null)
                {
                    harvest.StampTrophy(stack, player);
                }
                entity.World.SpawnItemEntity(stack, entity.Pos.XYZ.Add(0, 0.5, 0));
            }
        }

        bool MatchesProfileWeakness(EnumDamageType dtype, bool isSlash, bool isBlunt, bool isPierce, bool isExplosion, out string matched)
        {
            matched = "";
            var list = profile?.CombatProfile?.Weaknesses;
            if (list == null || list.Length == 0) return false;
            for (int i = 0; i < list.Length; i++)
            {
                string w = (list[i] ?? "").Trim().ToLowerInvariant();
                if (string.IsNullOrEmpty(w)) continue;
                bool hit = w switch
                {
                    "slash" or "slashing" => isSlash,
                    "blunt" or "crushing" => isBlunt || dtype == EnumDamageType.Crushing,
                    "pierce" or "piercing" => isPierce,
                    "fire" or "heat" => dtype is EnumDamageType.Fire or EnumDamageType.Heat,
                    "frost" or "cold" => dtype == EnumDamageType.Frost,
                    "acid" => dtype == EnumDamageType.Acid,
                    "electricity" or "lightning" => dtype == EnumDamageType.Electricity,
                    "explosion" or "blast" => isExplosion,
                    _ => false
                };
                if (hit)
                {
                    matched = w;
                    return true;
                }
            }
            return false;
        }

        void ResolveEffectiveDamageClass(DamageSource src, EntityAgent attacker, out bool isSlash, out bool isBlunt, out bool isPierce)
        {
            var dtype = src?.Type ?? EnumDamageType.BluntAttack;
            isSlash = dtype == EnumDamageType.SlashingAttack;
            isPierce = dtype == EnumDamageType.PiercingAttack;
            isBlunt = dtype is EnumDamageType.BluntAttack or EnumDamageType.Crushing;

            // Explicit non-Blunt damage types (SlashingAttack, PiercingAttack, Fire, Heat, Frost, Poison, Electricity, Acid, Crushing, Explosion) keep their explicit type.
            if (dtype != EnumDamageType.BluntAttack || src?.Source == EnumDamageSource.Explosion) return;
            if (src?.SourceEntity is EntityProjectile proj)
            {
                if (FangForgeArmorMatrix.ClassifyProjectileKind(proj) == "sling")
                {
                    isBlunt = true;
                    isPierce = false;
                }
                else
                {
                    isPierce = true;
                    isBlunt = false;
                }
                return;
            }

            // VS 1.22.8 EntityAgent melee swings always emit EnumDamageType.BluntAttack — classify from wielded weapon!
            var hand = attacker?.RightHandItemSlot?.Itemstack;
            var coll = hand?.Collectible;
            if (coll == null) return;

            var reg = FangForgeSystem.GetRegistry(entity.Api);
            string code = coll.Code?.ToString() ?? "";
            if (reg != null && reg.WeaponLines.TryGetValue(code, out var wl))
            {
                string wc = (wl.WeaponClass ?? "").ToLowerInvariant();
                if (wc is "falx" or "sword" or "blade" or "axe" or "glaive") { isSlash = true; isBlunt = false; return; }
                if (wc is "spear" or "lance" or "harpoon" or "bow") { isPierce = true; isBlunt = false; return; }
                if (wc is "maul" or "hammer" or "club") { isBlunt = true; return; }
            }

            var tool = coll.Tool;
            if (tool is EnumTool.Sword or EnumTool.Axe or EnumTool.Knife or EnumTool.Shears or EnumTool.Scythe)
            {
                isSlash = true;
                isBlunt = false;
            }
            else if (tool is EnumTool.Spear or EnumTool.Bow or EnumTool.Sling)
            {
                isPierce = true;
                isBlunt = false;
            }
            else if (tool is EnumTool.Hammer || code.Contains("maul", StringComparison.OrdinalIgnoreCase) || code.Contains("club", StringComparison.OrdinalIgnoreCase))
            {
                isBlunt = true;
            }
            else if (code.Contains("falx", StringComparison.OrdinalIgnoreCase) || code.Contains("blade", StringComparison.OrdinalIgnoreCase) || code.Contains("cleaver", StringComparison.OrdinalIgnoreCase))
            {
                isSlash = true;
                isBlunt = false;
            }
            else if (code.Contains("spear", StringComparison.OrdinalIgnoreCase))
            {
                isPierce = true;
                isBlunt = false;
            }
        }

        float ComputeFangWeaponMultiplier(DamageSource src, EntityAgent attacker, out float jewelPartMult, out float jewelSluggerMult, out double toppleBonusSec)
        {
            jewelPartMult = 1.0f;
            jewelSluggerMult = 1.0f;
            toppleBonusSec = 0.0;

            var reg = FangForgeSystem.GetRegistry(entity.Api);
            if (reg == null) return 1.0f;

            bool isProjectile = src?.SourceEntity is EntityProjectile;
            var st = FangForgeSystem.ResolveAttackWeaponStack(src);

            float mult = 1.0f;
            // Melee weapons already apply Rank damage natively via CollectibleBehaviorFangWeapon.GetAttackPower!
            // Bows & thrown spears bypass GetAttackPower, so scale projectile damage cleanly by Rank ratio here.
            if (isProjectile && st?.Collectible?.Code != null)
            {
                int rank = CollectibleBehaviorFangWeapon.GetRank(st);
                if (rank > 1)
                {
                    if (reg.WeaponLines.TryGetValue(st.Collectible.Code.ToString(), out var rankLine) && rankLine?.Ranks != null)
                    {
                        var r1 = rankLine.Ranks.FirstOrDefault(r => r.Rank == 1);
                        var rCur = rankLine.Ranks.FirstOrDefault(r => r.Rank == rank);
                        mult *= (r1 != null && rCur != null && r1.Damage > 0.1f)
                            ? (rCur.Damage / r1.Damage)
                            : (1.0f + (rank - 1) * 0.16f);
                    }
                    else
                    {
                        mult *= 1.0f + (rank - 1) * 0.16f;
                    }
                }
            }

            string targetCode = entity.Code?.ToString()?.ToLowerInvariant() ?? "";
            var targetHpBeh = entity.GetBehavior<EntityBehaviorHealth>();
            bool targetUndamaged = targetHpBeh != null && targetHpBeh.MaxHealth > 0.1f && targetHpBeh.Health >= targetHpBeh.MaxHealth - 0.05f;
            float partAccum = 1.0f;
            float sluggerAccum = 1.0f;
            double toppleAccum = 0.0;

            void ApplyTraits(List<TraitDef> traits)
            {
                if (traits == null) return;
                foreach (var tr in traits)
                {
                    if (tr.Type == "partBreakMult" && tr.Multiplier > 0f)
                    {
                        partAccum *= tr.Multiplier;
                        continue;
                    }
                    if (tr.Type == "sluggerBonus")
                    {
                        if (tr.Multiplier > 0f) sluggerAccum *= tr.Multiplier;
                        if (tr.Value > 0.0) toppleAccum += tr.Value;
                        continue;
                    }
                    if (tr.Type == "allDamageMult" && tr.Multiplier > 0f)
                    {
                        mult *= tr.Multiplier;
                        continue;
                    }
                    if (tr.Type == "ambushMult" && tr.Multiplier > 0f)
                    {
                        if (targetUndamaged) mult *= tr.Multiplier;
                        continue;
                    }
                    if (tr.Type != "bonusDamageVsTags" || tr.Tags == null || tr.Tags.Length == 0) continue;
                    bool tagMatch = false;
                    // Silent TryCreateTagSet: never logs warnings when a pack lists entity-code substrings!
                    if (entity.Api?.EntityTagRegistry != null && entity.Properties != null)
                    {
                        foreach (var tg in tr.Tags)
                        {
                            if (entity.Api.EntityTagRegistry.TryCreateTagSet(out var singleMask, new[] { tg }.AsSpan()) == TagRegistryError.None &&
                                entity.Properties.Tags.Overlaps(singleMask))
                            {
                                tagMatch = true;
                                break;
                            }
                        }
                    }
                    if (!tagMatch)
                    {
                        foreach (var tg in tr.Tags)
                        {
                            if (targetCode.Contains(tg, StringComparison.OrdinalIgnoreCase)) { tagMatch = true; break; }
                        }
                    }
                    if (tagMatch) mult *= tr.Multiplier;
                }
            }

            if (st?.Collectible?.Code != null)
            {
                if (reg.WeaponLines.TryGetValue(st.Collectible.Code.ToString(), out var wl))
                {
                    ApplyTraits(wl.InnateTraits);
                }
                foreach (var jcode in CollectibleBehaviorFangWeapon.GetSockets(st))
                {
                    if (reg.Jewels.TryGetValue(jcode, out var jdef)) ApplyTraits(jdef.Traits);
                }
            }

            // Also apply Trophy / Resonance Jewels socketed into worn Lv 3+ Fang & Forge armor pieces!
            if (attacker is EntityPlayer ep)
            {
                var charInv = ep.Player?.InventoryManager?.GetOwnInventory(GlobalConstants.characterInvClassName);
                if (charInv != null)
                {
                    foreach (var slot in charInv)
                    {
                        var ast = slot?.Itemstack;
                        if (ast?.Collectible == null) continue;
                        string armorSock = CollectibleBehaviorFangArmor.GetSocket(ast);
                        if (!string.IsNullOrEmpty(armorSock) && reg.Jewels.TryGetValue(armorSock, out var ajdef))
                        {
                            ApplyTraits(ajdef.Traits);
                        }
                    }
                }
            }

            jewelPartMult = partAccum;
            jewelSluggerMult = sluggerAccum;
            toppleBonusSec = toppleAccum;
            return mult;
        }

        void UpdateKillQuality()
        {
            float total = bluntOrCrushDmg + fireOrExplosiveDmg + cleanPrecisionDmg;
            if (total <= 0.1f) return;
            string q = "clean";
            if (fireOrExplosiveDmg / total >= 0.45f) q = "scorched";
            else if (bluntOrCrushDmg / total >= 0.45f) q = "fracture";
            else if (IsTagPresent("rust-creature") || IsTagPresent("mechanical"))
                q = "temporal_purge";
            entity.WatchedAttributes.SetString(AttrKillQuality, q);
        }

        bool IsTagPresent(string tag)
        {
            if (entity.Api?.EntityTagRegistry == null || entity.Properties == null) return false;
            return entity.Api.EntityTagRegistry.TryCreateTagSet(out var mask, new[] { tag }.AsSpan()) == TagRegistryError.None
                   && entity.Properties.Tags.Overlaps(mask);
        }

        public override void OnInteract(EntityAgent byEntity, ItemSlot slot, Vec3d hitPosition, EnumInteractMode mode, ref EnumHandling handled)
        {
            if (mode != EnumInteractMode.Interact || !entity.Alive || captured) return;
            if (entity.Api?.Side != EnumAppSide.Server || FangForgeSystem.IsVillagerLinkDisabled(entity.Api)) return;
            var player = (byEntity as EntityPlayer)?.Player as IServerPlayer;
            if (player == null) return;

            string itemCode = slot?.Itemstack?.Collectible?.Code?.ToString() ?? "";
            bool isCaptureTool = itemCode is "fangforge:snare-rope" or "fangforge:bait-sedative";
            if (!isCaptureTool) return;

            bool isMechanical = IsTagPresent("mechanical") || (entity.Properties?.Attributes?["isMechanical"]?.AsBool(false) ?? false);
            bool isRustHorror = IsTagPresent("rust-creature");
            if (isMechanical)
            {
                player.SendMessage(0, $"[Fang & Forge] {entity.GetName()} is a mechanical construct and cannot be captured.", EnumChatType.Notification);
                handled = EnumHandling.PreventDefault;
                return;
            }
            if (isRustHorror && itemCode == "fangforge:bait-sedative")
            {
                player.SendMessage(0, $"[Fang & Forge] Sedative Hunt Bait does not affect temporal horrors — use a Hunter's Capture Snare instead.", EnumChatType.Notification);
                handled = EnumHandling.PreventDefault;
                return;
            }

            var hp = entity.GetBehavior<EntityBehaviorHealth>();
            float hpPct = (hp != null && hp.MaxHealth > 0f) ? (hp.Health / hp.MaxHealth) : 1.0f;
            if (hpPct > 0.28f)
            {
                player.SendMessage(0, $"[Fang & Forge] {entity.GetName()} is too strong to capture yet ({(int)(hpPct * 100)}% HP — weaken below 28% HP!).", EnumChatType.Notification);
                handled = EnumHandling.PreventDefault;
                return;
            }

            var harvest = entity.GetBehavior<EntityBehaviorCrownHarvest>();
            if (harvest != null && profile.SuppressCrownOnBonded && harvest.IsBondedAnimal())
            {
                player.SendMessage(0, $"[Fang & Forge] Cannot hunt-capture a bonded companion.", EnumChatType.Notification);
                handled = EnumHandling.PreventDefault;
                return;
            }

            captured = true;
            slot.TakeOut(1);
            slot.MarkDirty();

            string[] capturedCodes = Array.Empty<string>();
            string huntGrade = "B";
            int huntScore = 50;
            var drops = harvest != null
                ? harvest.RollCaptureLoot(player, out capturedCodes, out huntGrade, out huntScore)
                : Array.Empty<ItemStack>();
            foreach (var st in drops)
            {
                if (!player.InventoryManager.TryGiveItemstack(st, true))
                {
                    entity.World.SpawnItemEntity(st, entity.Pos.XYZ.Add(0, 0.5, 0));
                }
            }

            SpawnCombatBurst(ColorUtil.ToRgba(235, 112, 246, 224), 34);
            entity.World.PlaySoundAt(new AssetLocation("game:sounds/effect/translocate-active"), entity, null, true, 16f);
            player.SendMessage(0, $"[Fang & Forge] CAPTURED {entity.GetName()} [Grade {huntGrade}]! Received {drops.Length} pristine capture material stack(s)!", EnumChatType.Notification);

            if (entity.Api is ICoreServerAPI sapi && !FangForgeSystem.IsVillagerLinkDisabled(sapi))
            {
                float scale = harvest?.ResolveScale() ?? 1.0f;
                CrownTier crown = (harvest != null && !harvest.ShouldSuppressCrownDrops())
                    ? harvest.EvaluateCrown(scale)
                    : CrownTier.None;
                var ev = new TreeAttribute();
                ev.SetLong("entityId", entity.EntityId);
                ev.SetString("species", entity.Code?.ToString() ?? "");
                ev.SetString("playerUid", player.PlayerUID);
                ev.SetFloat("scale", scale);
                ev.SetString("crownTier", EntityBehaviorCrownHarvest.CrownLabel(crown));
                ev.SetStringArray("breaks", brokenParts.ToArray());
                ev.SetInt("brokenPartCount", brokenParts.Count);
                ev.SetString("captureTool", itemCode);
                ev.SetString("huntGrade", huntGrade);
                ev.SetInt("huntScore", huntScore);
                ev.SetStringArray("droppedCodes", capturedCodes);
                sapi.Event.PushEvent("fangforge:crown-capture", ev);
            }

            entity.Die(EnumDespawnReason.Removed, null);
            handled = EnumHandling.PreventDefault;
        }

        void SpawnCombatBurst(int rgba, int count)
        {
            var p = new SimpleParticleProperties(
                count, count + 6, rgba,
                entity.Pos.XYZ.Add(-0.6, 0.3, -0.6),
                entity.Pos.XYZ.Add(0.6, 1.3, 0.6),
                new Vec3f(-0.45f, 0.35f, -0.45f),
                new Vec3f(0.45f, 1.15f, 0.45f),
                0.85f, -0.04f, 0.20f, 0.38f, EnumParticleModel.Quad
            );
            p.VertexFlags = 220;
            p.SelfPropelled = true;
            entity.World.SpawnParticles(p);
        }

        public override void GetInfoText(StringBuilder infotext)
        {
            base.GetInfoText(infotext);
            if (!entity.Alive) return;
            string st = State;
            if (st == "enraged") infotext.AppendLine("Combat State: ENRAGED (Core Exposed!)");
            else if (st == "exhausted") infotext.AppendLine("Combat State: Exhausted (+35% Part-Break)");
            else if (st == "limping") infotext.AppendLine("Combat State: Limping — CAPTURE READY (Use Snare/Bait)");

            string raw = entity.WatchedAttributes.GetString(AttrBrokenParts, "");
            if (!string.IsNullOrEmpty(raw))
            {
                infotext.AppendLine($"Broken Parts: {raw.Replace(",", " · ")}");
            }
            if (FangForgeHarpoonManager.IsEntityTethered(entity))
            {
                int strainPct = (int)Math.Round(GameMath.Clamp(entity.WatchedAttributes.GetFloat(FangForgeHarpoonManager.AttrTetherStrain, 0f), 0f, 1f) * 100f);
                infotext.AppendLine($"Harpoon Tethered · Line Tension: {strainPct}% (+45% Aerial Strike Bonus)");
            }
            double telegraphUntil = entity.WatchedAttributes.GetDouble(AiTaskTelegraphStrike.AttrTelegraphUntil, 0.0);
            if (telegraphUntil > NowHours())
            {
                infotext.AppendLine("Attack Windup: TELEGRAPHING (Parry Window!)");
            }
        }
    }
}
