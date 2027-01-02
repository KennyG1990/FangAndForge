using System;
using System.Collections.Generic;
using System.Text;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace FangAndForge
{
    [ProtoContract]
    public sealed class CombatSwingPacket
    {
        [ProtoMember(1)] public int Direction { get; set; }
        [ProtoMember(2)] public long ClientTimeMs { get; set; }
        [ProtoMember(3)] public float Yaw { get; set; }
        [ProtoMember(4)] public float Pitch { get; set; }
        [ProtoMember(5)] public int HotbarSlot { get; set; } = -1;
        [ProtoMember(6)] public long HintTargetId { get; set; }
    }

    [ProtoContract]
    public sealed class CombatGuardPacket
    {
        [ProtoMember(1)] public bool GuardActive { get; set; }
        [ProtoMember(2)] public bool SpearBrace { get; set; }
        [ProtoMember(3)] public long ClientTimeMs { get; set; }
        [ProtoMember(4)] public int ClientLatencyMs { get; set; }
    }

    [ProtoContract]
    public sealed class CombatFeedbackPacket
    {
        [ProtoMember(1)] public string EventKind { get; set; } = "";
        [ProtoMember(2)] public int ParryDeltaMs { get; set; }
        [ProtoMember(3)] public int HitStopMs { get; set; }
        [ProtoMember(4)] public string HitZone { get; set; } = "";
        [ProtoMember(5)] public float DamageApplied { get; set; }
        [ProtoMember(6)] public float Stamina { get; set; }
        [ProtoMember(7)] public float MaxStamina { get; set; }
        [ProtoMember(8)] public float Posture { get; set; }
        [ProtoMember(9)] public long TargetEntityId { get; set; }
        [ProtoMember(10)] public string Detail { get; set; } = "";
        [ProtoMember(11)] public float ImpulseX { get; set; }
        [ProtoMember(12)] public float ImpulseY { get; set; }
        [ProtoMember(13)] public float ImpulseZ { get; set; }
    }

    [ProtoContract]
    public sealed class CombatConfigSyncPacket
    {
        [ProtoMember(1)] public FangForgeCombatConfig Config { get; set; } = new();
    }

    [ProtoContract]
    public sealed class CombatDodgePacket
    {
        [ProtoMember(1)] public float MoveX { get; set; }
        [ProtoMember(2)] public float MoveZ { get; set; }
        [ProtoMember(3)] public float Yaw { get; set; }
        [ProtoMember(4)] public long ClientTimeMs { get; set; }
    }

    public sealed class SweepExecutionResult
    {
        public bool Executed;
        public bool WallClanked;
        public bool Deflected;
        public bool GuardDeflected;
        public bool GuardBroken;
        public bool FriendlyClamped;
        public bool Exhausted;
        public bool Counterstrike;
        public int TargetsHit;
        public long PrimaryTargetId;
        public string HitZone = "";
        public float TotalDamage;
        public Vec3d ClankPos;
    }

    /// <summary>
    /// P06 Player Combat State behavior (`fangforgecombatstate`):
    ///   - Lightweight Stamina, Posture, Active Guard, Lag-Tolerant Timed Parry (180ms window + <=150ms rewind),
    ///     Spear Brace vs Animal Charge, and zero non-combat tool stamina drain.
    ///   - Zero Harmony: attaches cleanly to EntityPlayer and detaches without leaving bricked stats.
    /// </summary>
    public sealed class EntityBehaviorCombatState : EntityBehavior
    {
        public const string AttrStamina = "fangforgeStamina";
        public const string AttrMaxStamina = "fangforgeMaxStamina";
        public const string AttrPosture = "fangforgePosture";
        public const string AttrGuarding = "fangforgeGuarding";
        public const string AttrBracing = "fangforgeBracing";
        public const string AttrCounterReady = "fangforgeCounterReady";
        public const string AttrLastParryDeltaMs = "fangforgeLastParryDeltaMs";
        public const string AttrParryCount = "fangforgeParryCount";
        public const string AttrWallClankCount = "fangforgeWallClankCount";
        public const string AttrInterruptCount = "fangforgeInterruptCount";
        public const string AttrExhausted = "fangforgeExhausted";
        public const string AttrDodgeCount = "fangforgeDodgeCount";
        public const string AttrLastDodgeImpulse = "fangforgeLastDodgeImpulse";

        float stamina = 100f;
        float maxStamina = 100f;
        float posture = 100f;
        bool guardActive;
        bool spearBraceActive;
        bool exhausted;
        long guardStartedServerMs;
        int guardLagCompMs;
        long counterWindowUntilMs;
        long lastSpendMs;
        long lastBraceTriggerMs;
        long lastSwingServerMs;
        long lastDodgeServerMs;
        long sidestepEvadeUntilMs;
        float tickAccum;
        float braceScanAccum;

        public bool GuardActive => guardActive;
        public bool SpearBraceActive => spearBraceActive;
        public float Stamina => stamina;
        public float MaxStamina => maxStamina;
        public float Posture => posture;
        public bool IsExhausted => exhausted;
        public bool LastHitParried { get; private set; }
        public bool LastHitBlocked { get; private set; }
        public bool LastHitEvaded { get; private set; }
        public ArmorMatchupResult LastIncomingMatchup { get; private set; }

        public EntityBehaviorCombatState(Entity entity) : base(entity)
        {
            var cfg = FangForgeCombatManager.GetConfig(entity?.Api);
            maxStamina = cfg.MaxStamina;
            stamina = entity?.WatchedAttributes?.GetFloat(AttrStamina, maxStamina) ?? maxStamina;
            posture = entity?.WatchedAttributes?.GetFloat(AttrPosture, 100f) ?? 100f;

            if (entity?.Api?.Side == EnumAppSide.Server)
            {
                SyncWatchedAttributes(forceDirty: true);
                var hp = entity.GetBehavior<EntityBehaviorHealth>();
                if (hp != null)
                {
                    hp.onDamaged += HandlePlayerDamaged;
                }
            }
        }

        public override string PropertyName() => "fangforgecombatstate";

        public override void OnEntityDespawn(EntityDespawnData despawn)
        {
            base.OnEntityDespawn(despawn);
            if (entity?.Api?.Side == EnumAppSide.Server)
            {
                var hp = entity.GetBehavior<EntityBehaviorHealth>();
                if (hp != null) hp.onDamaged -= HandlePlayerDamaged;
            }
        }

        public override void OnEntityDeath(DamageSource damageSourceForDeath)
        {
            guardActive = false;
            spearBraceActive = false;
            exhausted = false;
            guardStartedServerMs = 0;
            guardLagCompMs = 0;
            counterWindowUntilMs = 0;
            lastSwingServerMs = 0;
            lastDodgeServerMs = 0;
            sidestepEvadeUntilMs = 0;
            LastHitParried = false;
            LastHitBlocked = false;
            LastHitEvaded = false;
            stamina = maxStamina;
            posture = 100f;
            if (entity?.Api?.Side == EnumAppSide.Server && entity.WatchedAttributes != null)
            {
                entity.WatchedAttributes.SetBool(AttrGuarding, false);
                entity.WatchedAttributes.SetBool(AttrBracing, false);
                entity.WatchedAttributes.SetBool(AttrCounterReady, false);
                entity.WatchedAttributes.MarkPathDirty(AttrGuarding);
                entity.WatchedAttributes.MarkPathDirty(AttrBracing);
                entity.WatchedAttributes.MarkPathDirty(AttrCounterReady);
                SyncWatchedAttributes(forceDirty: true);
            }
            base.OnEntityDeath(damageSourceForDeath);
        }

        long NowMs() => entity?.World?.ElapsedMilliseconds ?? 0L;

        public bool TryConsumeSwingCooldown(int cooldownMs)
        {
            long now = NowMs();
            int minInterval = Math.Max(180, cooldownMs);
            if (lastSwingServerMs > 0 && now - lastSwingServerMs < minInterval) return false;
            lastSwingServerMs = now;
            return true;
        }

        /// <summary>
        /// Grounded Armor-Weighted Sidestep / Hop (P06 Five W's):
        ///   - Unarmored &amp; LeatherHide get a crisp footwork sidestep + brief graze evade window.
        ///   - ChainLamellar gets a moderate step + shorter graze window at higher stamina cost.
        ///   - RigidPlate gets zero i-frame roll spam (0ms evade, short heavy 0.16 step at 1.65x stamina)
        ///     so heavy armor relies on blocking, spacing, and shields!
        /// </summary>
        public bool TryExecuteSidestep(float moveX, float moveZ, float yaw)
        {
            if (entity?.Api?.Side != EnumAppSide.Server || !entity.Alive) return false;
            if (!entity.OnGround || exhausted) return false;
            var cfg = FangForgeCombatManager.GetConfig(entity.Api);
            long now = NowMs();
            if (lastDodgeServerMs > 0 && now - lastDodgeServerMs < Math.Max(300, cfg.DodgeCooldownMs))
                return false;

            var armor = FangForgeArmorMatrix.ClassifyDefenderArmor(entity);
            float stamMult;
            float impulseSpeed;
            float hopY;
            int evadeWindowMs;
            string soundPath;

            switch (armor)
            {
                case ArmorMaterialClass.Unarmored:
                    stamMult = 0.85f; impulseSpeed = 0.42f; hopY = 0.13f; evadeWindowMs = 200;
                    soundPath = "game:sounds/wearable/leather1";
                    break;
                case ArmorMaterialClass.LeatherHide:
                    stamMult = 1.00f; impulseSpeed = 0.36f; hopY = 0.12f; evadeWindowMs = 170;
                    soundPath = "game:sounds/wearable/leather1";
                    break;
                case ArmorMaterialClass.ChainLamellar:
                    stamMult = 1.30f; impulseSpeed = 0.26f; hopY = 0.07f; evadeWindowMs = 90;
                    soundPath = "game:sounds/wearable/chain1";
                    break;
                default: // RigidPlate
                    stamMult = 1.65f; impulseSpeed = 0.16f; hopY = 0.03f; evadeWindowMs = 0;
                    soundPath = "game:sounds/wearable/plate1";
                    break;
            }

            float cost = cfg.DodgeStaminaCost * stamMult;
            if (stamina < cost * 0.5f) return false;

            // Unsplinted limb fracture cuts sidestep stride sharply
            var trauma = entity.GetBehavior<EntityBehaviorTrauma>();
            if (trauma != null && trauma.FractureSeconds > 0f && !trauma.FractureSplinted)
            {
                impulseSpeed *= 0.55f;
                hopY *= 0.50f;
            }

            double dx = double.IsFinite(moveX) ? moveX : 0.0;
            double dz = double.IsFinite(moveZ) ? moveZ : 0.0;
            double len = Math.Sqrt(dx * dx + dz * dz);
            if (len < 1e-4)
            {
                double useYaw = double.IsFinite(yaw) ? yaw : entity.Pos.Yaw;
                dx = -Math.Sin(useYaw);
                dz = -Math.Cos(useYaw);
                len = 1.0;
            }
            dx /= len;
            dz /= len;

            lastDodgeServerMs = now;
            if (guardActive || spearBraceActive) SetGuardState(false, false, 0);
            SpendCombatStamina(cost);
            sidestepEvadeUntilMs = evadeWindowMs > 0 ? now + evadeWindowMs : 0L;

            entity.Pos.Motion.X = dx * impulseSpeed;
            entity.Pos.Motion.Y = Math.Max(entity.Pos.Motion.Y, hopY);
            entity.Pos.Motion.Z = dz * impulseSpeed;

            int count = entity.WatchedAttributes.GetInt(AttrDodgeCount, 0) + 1;
            entity.WatchedAttributes.SetInt(AttrDodgeCount, count);
            entity.WatchedAttributes.SetFloat(AttrLastDodgeImpulse, impulseSpeed);
            entity.WatchedAttributes.MarkPathDirty(AttrDodgeCount);
            entity.WatchedAttributes.MarkPathDirty(AttrLastDodgeImpulse);

            entity.World.PlaySoundAt(new AssetLocation(soundPath), entity, null, true, 16f);

            var sp = (entity as EntityPlayer)?.Player as IServerPlayer;
            FangForgeCombatManager.SendFeedback(sp, new CombatFeedbackPacket
            {
                EventKind = "sidestep",
                HitStopMs = 0,
                DamageApplied = impulseSpeed,
                Stamina = stamina,
                MaxStamina = maxStamina,
                Posture = posture,
                ImpulseX = (float)(dx * impulseSpeed),
                ImpulseY = hopY,
                ImpulseZ = (float)(dz * impulseSpeed),
                Detail = $"{armor} sidestep ({impulseSpeed:0.00})"
            });
            return true;
        }

        public bool HasCounterWindow() => NowMs() <= counterWindowUntilMs;

        public bool ConsumeCounterWindow()
        {
            if (NowMs() <= counterWindowUntilMs)
            {
                counterWindowUntilMs = 0;
                entity.WatchedAttributes.SetBool(AttrCounterReady, false);
                entity.WatchedAttributes.MarkPathDirty(AttrCounterReady);
                return true;
            }
            return false;
        }

        public void SetGuardState(bool active, bool brace, int clientLatencyMs)
        {
            if (entity?.Api?.Side != EnumAppSide.Server) return;
            if (!entity.Alive && (active || brace)) { active = false; brace = false; }
            var cfg = FangForgeCombatManager.GetConfig(entity.Api);
            long now = NowMs();

            bool wasActive = guardActive;
            guardActive = active;

            // Spear brace requires a spear/polearm in main hand and active brace/sneak
            var mainStack = (entity as EntityAgent)?.RightHandItemSlot?.Itemstack;
            var weaponProfile = FangForgeWeaponHeuristics.Classify(mainStack, entity.Api);
            spearBraceActive = brace && weaponProfile.CanSpearBrace;

            if (active && !wasActive)
            {
                guardStartedServerMs = now;
                guardLagCompMs = GameMath.Clamp(clientLatencyMs, 0, cfg.LagCompensationMs);
            }
            else if (!active)
            {
                guardStartedServerMs = 0;
                guardLagCompMs = 0;
            }

            entity.WatchedAttributes.SetBool(AttrGuarding, guardActive);
            entity.WatchedAttributes.SetBool(AttrBracing, spearBraceActive);
            entity.WatchedAttributes.MarkPathDirty(AttrGuarding);
            entity.WatchedAttributes.MarkPathDirty(AttrBracing);
        }

        /// <summary>Cancels guard/brace cleanly on active hotbar slot swaps so offhand torches &amp; animations never stick.</summary>
        public void OnActiveSlotChanged()
        {
            if (guardActive || spearBraceActive)
            {
                SetGuardState(false, false, 0);
            }
        }

        public bool SpendCombatStamina(float amount)
        {
            if (amount <= 0f) return true;
            lastSpendMs = NowMs();
            if (stamina >= amount)
            {
                stamina = Math.Max(0f, stamina - amount);
                if (stamina <= 0.01f) exhausted = true;
                SyncWatchedAttributes(forceDirty: true);
                return true;
            }
            stamina = 0f;
            exhausted = true;
            SyncWatchedAttributes(forceDirty: true);
            return false;
        }

        public void RestoreStamina(float amount)
        {
            stamina = Math.Min(maxStamina, stamina + Math.Max(0f, amount));
            if (stamina >= maxStamina * 0.25f) exhausted = false;
            SyncWatchedAttributes(forceDirty: true);
        }

        public void RecordWallClank()
        {
            int c = entity.WatchedAttributes.GetInt(AttrWallClankCount, 0) + 1;
            entity.WatchedAttributes.SetInt(AttrWallClankCount, c);
            entity.WatchedAttributes.MarkPathDirty(AttrWallClankCount);
        }

        public void RecordInterrupt()
        {
            int c = entity.WatchedAttributes.GetInt(AttrInterruptCount, 0) + 1;
            entity.WatchedAttributes.SetInt(AttrInterruptCount, c);
            entity.WatchedAttributes.MarkPathDirty(AttrInterruptCount);
        }

        public override void OnGameTick(float dt)
        {
            base.OnGameTick(dt);
            if (entity?.Api?.Side != EnumAppSide.Server || !entity.Alive) return;

            var cfg = FangForgeCombatManager.GetConfig(entity.Api);
            maxStamina = cfg.MaxStamina;
            long now = NowMs();

            // Clear expired counter window flag cleanly
            if (counterWindowUntilMs > 0 && now > counterWindowUntilMs)
            {
                counterWindowUntilMs = 0;
                entity.WatchedAttributes.SetBool(AttrCounterReady, false);
                entity.WatchedAttributes.MarkPathDirty(AttrCounterReady);
            }

            // Passive spear brace trigger if sneaking while holding a spear (also works with explicit CombatGuardPacket!)
            var ep = entity as EntityPlayer;
            if (ep != null && (spearBraceActive || (ep.Controls?.Sneak == true && guardActive)))
            {
                braceScanAccum += dt;
                if (braceScanAccum >= 0.12f)
                {
                    braceScanAccum = 0f;
                    TryCheckSpearBraceInterception(ep, cfg, now);
                }
            }

            tickAccum += dt;
            if (tickAccum < 0.20f) return;
            float elapsed = tickAccum;
            tickAccum = 0f;

            // P06 Ranged Synergy: lightweight stamina draw-hold drain strictly while holding a bow/crossbow drawn
            bool bowDrawing = false;
            if (ep != null && ep.Attributes.GetInt("aiming", 0) == 1)
            {
                var mainStack = ep.RightHandItemSlot?.Itemstack;
                if (mainStack != null && !FangForgeWeaponHeuristics.IsNonCombatUtilityTool(mainStack))
                {
                    var wp = FangForgeWeaponHeuristics.Classify(mainStack, entity.Api);
                    if (wp.Archetype == WeaponArchetype.BowRanged)
                    {
                        bowDrawing = true;
                        SpendCombatStamina(6.5f * elapsed);
                    }
                }
            }

            // Regenerate combat stamina after a brief 0.45s recovery pause (zero drain during mining/walking!)
            if (!bowDrawing && now - lastSpendMs >= 450 && stamina < maxStamina)
            {
                float rate = exhausted ? cfg.ExhaustedRegenPerSec : cfg.StaminaRegenPerSec;
                if (guardActive) rate *= 0.45f;
                var trauma = entity.GetBehavior<EntityBehaviorTrauma>();
                if (trauma != null && trauma.ConcussionSeconds > 0f) rate *= 0.65f;

                stamina = Math.Min(maxStamina, stamina + rate * elapsed);
                if (exhausted && stamina >= maxStamina * 0.25f) exhausted = false;
                SyncWatchedAttributes(forceDirty: true);
            }

            if (posture < 100f)
            {
                posture = Math.Min(100f, posture + 18f * elapsed);
                entity.WatchedAttributes.SetFloat(AttrPosture, posture);
            }
        }

        void TryCheckSpearBraceInterception(EntityPlayer ep, FangForgeCombatConfig cfg, long now)
        {
            if (now - lastBraceTriggerMs < 900) return;
            var mainSlot = ep.RightHandItemSlot;
            var weaponProfile = FangForgeWeaponHeuristics.Classify(mainSlot?.Itemstack, entity.Api);
            if (!weaponProfile.CanSpearBrace) return;

            Vec3f view = ep.Pos.GetViewVector();
            var fwd = new Vec3d(view.X, 0, view.Z);
            if (fwd.Length() < 1e-4) return;
            fwd.Normalize();

            var nearby = ep.World.GetEntitiesAround(ep.Pos.XYZ, weaponProfile.ReachBlocks + 0.6f, 2.5f,
                e => e is EntityAgent && e.Alive && e.EntityId != ep.EntityId && e is not EntityPlayer
                     && e.Pos.Dimension == ep.Pos.Dimension);

            foreach (var cand in nearby)
            {
                if (BlockEntitySnareTrap.IsProtectedFriendly(cand)) continue;
                Vec3d toCand = cand.Pos.XYZ.SubCopy(ep.Pos.XYZ);
                double dist = Math.Sqrt(toCand.X * toCand.X + toCand.Z * toCand.Z);
                if (dist < 0.3 || dist > weaponProfile.ReachBlocks + 0.45) continue;
                double dot = (toCand.X * fwd.X + toCand.Z * fwd.Z) / dist;
                if (dot < 0.45) continue;

                // Check if creature is charging/closing toward the braced spearman
                double closingSpeed = -(cand.Pos.Motion.X * (toCand.X / dist) + cand.Pos.Motion.Z * (toCand.Z / dist));
                if (closingSpeed < 0.045) continue;

                // Never impale or stagger creatures through solid walls!
                if (!AiTaskTelegraphStrike.HasClearLineOfSight(ep, cand)) continue;

                lastBraceTriggerMs = now;
                ExecuteSpearBraceImpact(ep, cand, weaponProfile, cfg);
                break;
            }
        }

        void ExecuteSpearBraceImpact(EntityPlayer ep, Entity charger, WeaponCombatProfile weaponProfile, FangForgeCombatConfig cfg)
        {
            float braceDmg = weaponProfile.BaseAttackPower * 1.35f;
            Vec3d relHit = new Vec3d(0, (charger.SelectionBox?.Y2 ?? 1.1f) * 0.72, 0);
            charger.ReceiveDamage(new DamageSource
            {
                Source = EnumDamageSource.Player,
                Type = EnumDamageType.PiercingAttack,
                SourceEntity = ep,
                CauseEntity = ep,
                HitPosition = relHit
            }, braceDmg);

            bool interrupted = PlayerWeaponSweepSystem.TryInterruptAndStagger(charger, 2.2, cfg);
            if (interrupted) RecordInterrupt();

            // Repel charger backward cleanly
            Vec3d push = charger.Pos.XYZ.SubCopy(ep.Pos.XYZ);
            push.Y = 0;
            if (push.Length() > 1e-4)
            {
                push.Normalize();
                charger.Pos.Motion.X = push.X * 0.22;
                charger.Pos.Motion.Y = 0.14;
                charger.Pos.Motion.Z = push.Z * 0.22;
            }

            SpawnSparks(ep.World, charger.Pos.XYZ.Add(0, 0.8, 0), ColorUtil.ToRgba(245, 255, 214, 96), 20);
            ep.World.PlaySoundAt(new AssetLocation("fangforge:sounds/combat/part-break"), charger, null, true, 20f);

            var sp = ep.Player as IServerPlayer;
            FangForgeCombatManager.SendFeedback(sp, new CombatFeedbackPacket
            {
                EventKind = "spear_brace",
                HitStopMs = 55,
                HitZone = "head",
                DamageApplied = braceDmg,
                Stamina = stamina,
                MaxStamina = maxStamina,
                Posture = posture,
                TargetEntityId = charger.EntityId,
                Detail = $"Spear Brace impaled charging {charger.GetName()}!"
            });
            sp?.SendMessage(0, $"[Fang & Forge] SPEAR BRACE! Intercepted charging {charger.GetName()} ({braceDmg:0.0} Pierce · 2.2s stagger)!", EnumChatType.Notification);
        }

        float HandlePlayerDamaged(float damage, DamageSource damageSource)
        {
            LastHitParried = false;
            LastHitBlocked = false;
            LastHitEvaded = false;
            LastIncomingMatchup = default;

            if (entity?.Api?.Side != EnumAppSide.Server || !entity.Alive || damage <= 0f || damageSource == null)
                return damage;

            // Only physical combat damage sources interact with parry/guard/armor deflection
            bool isPhysical = damageSource.Type is EnumDamageType.BluntAttack or EnumDamageType.SlashingAttack
                or EnumDamageType.PiercingAttack or EnumDamageType.Crushing;
            bool isEntityAttack = damageSource.Source is EnumDamageSource.Entity or EnumDamageSource.Player
                || damageSource.GetCauseEntity() != null;
            if (!isPhysical || !isEntityAttack) return damage;

            var cfg = FangForgeCombatManager.GetConfig(entity.Api);
            var ep = entity as EntityPlayer;
            var sp = ep?.Player as IServerPlayer;
            var attacker = damageSource.GetCauseEntity();
            long now = NowMs();

            // 0. Grounded Light/Medium Armor Sidestep Evasion Graze (RigidPlate gets 0ms evade — must block/parry!)
            if (sidestepEvadeUntilMs > now)
            {
                sidestepEvadeUntilMs = 0;
                LastHitEvaded = true;
                entity.World.PlaySoundAt(new AssetLocation("game:sounds/effect/swoosh"), entity, null, true, 16f);
                FangForgeCombatManager.SendFeedback(sp, new CombatFeedbackPacket
                {
                    EventKind = "evade",
                    HitStopMs = 25,
                    DamageApplied = 0f,
                    Stamina = stamina,
                    MaxStamina = maxStamina,
                    Posture = posture,
                    TargetEntityId = attacker?.EntityId ?? 0,
                    Detail = "Sidestepped incoming strike!"
                });
                return 0f;
            }

            // 1. Spear Brace interception if a melee enemy lunges straight into a braced spearman within reach & LOS
            bool isIndirectHit = damageSource.SourceEntity is EntityProjectile
                || (damageSource.SourceEntity != null && attacker != null && damageSource.SourceEntity.EntityId != attacker.EntityId);
            if (spearBraceActive && !isIndirectHit && attacker != null && attacker.EntityId != entity.EntityId
                && ep != null && attacker.Pos.Dimension == ep.Pos.Dimension && now - lastBraceTriggerMs >= 650)
            {
                var wp = FangForgeWeaponHeuristics.Classify(ep.RightHandItemSlot?.Itemstack, entity.Api);
                if (wp.CanSpearBrace
                    && ep.Pos.XYZ.DistanceTo(attacker.Pos.XYZ) <= wp.ReachBlocks + 1.25
                    && IsInFrontArc(ep, attacker.Pos.XYZ, 0.20)
                    && AiTaskTelegraphStrike.HasClearLineOfSight(ep, attacker))
                {
                    lastBraceTriggerMs = now;
                    LastHitParried = true;
                    ExecuteSpearBraceImpact(ep, attacker, wp, cfg);
                    return 0f;
                }
            }

            // 2. Lag-Tolerant Timed Parry Check (180ms base window + <= 150ms clamped latency tolerance!)
            if (guardActive && guardStartedServerMs > 0)
            {
                long rawDelta = Math.Max(0L, now - guardStartedServerMs);
                int effectiveWindow = cfg.ParryWindowMs + guardLagCompMs;
                if (rawDelta <= effectiveWindow)
                {
                    LastHitParried = true;
                    int parryCount = entity.WatchedAttributes.GetInt(AttrParryCount, 0) + 1;
                    entity.WatchedAttributes.SetInt(AttrParryCount, parryCount);
                    entity.WatchedAttributes.SetInt(AttrLastParryDeltaMs, (int)rawDelta);
                    entity.WatchedAttributes.SetBool(AttrCounterReady, true);
                    entity.WatchedAttributes.MarkPathDirty(AttrParryCount);
                    entity.WatchedAttributes.MarkPathDirty(AttrLastParryDeltaMs);
                    entity.WatchedAttributes.MarkPathDirty(AttrCounterReady);
                    FangForgeCombatManager.RecordParryTelemetry((int)rawDelta);

                    counterWindowUntilMs = now + cfg.CounterWindowMs;
                    RestoreStamina(15f);

                    bool staggered = false;
                    if (!isIndirectHit && attacker != null && attacker.EntityId != entity.EntityId
                        && attacker.Pos.Dimension == entity.Pos.Dimension
                        && entity.Pos.XYZ.DistanceTo(attacker.Pos.XYZ) <= 5.5)
                    {
                        staggered = PlayerWeaponSweepSystem.TryInterruptAndStagger(attacker, 1.5, cfg);
                        if (staggered) RecordInterrupt();
                    }

                    SpawnSparks(entity.World, entity.Pos.XYZ.Add(0, 1.15, 0), ColorUtil.ToRgba(250, 255, 198, 66), 24);
                    entity.World.PlaySoundAt(new AssetLocation("game:sounds/effect/anvilmergehit"), entity, null, true, 22f);

                    FangForgeCombatManager.SendFeedback(sp, new CombatFeedbackPacket
                    {
                        EventKind = "parry",
                        ParryDeltaMs = (int)rawDelta,
                        HitStopMs = 60,
                        DamageApplied = 0f,
                        Stamina = stamina,
                        MaxStamina = maxStamina,
                        Posture = posture,
                        TargetEntityId = attacker?.EntityId ?? 0,
                        Detail = staggered ? "TIMED PARRY! Attacker staggered!" : "TIMED PARRY!"
                    });
                    sp?.SendMessage(0, $"[Fang & Forge] TIMED PARRY ({rawDelta}ms)! Counterstrike window open!", EnumChatType.Notification);
                    return 0f;
                }

                // 3. Active Guard Block (outside the 180ms parry window)
                bool hasShield = FangForgeWeaponHeuristics.IsShield(ep?.LeftHandItemSlot?.Itemstack)
                                 || FangForgeWeaponHeuristics.IsShield(ep?.RightHandItemSlot?.Itemstack);
                float guardCost = damage * cfg.GuardStaminaPerDamage * (hasShield ? 0.65f : 1.0f);
                bool heldGuard = !exhausted && SpendCombatStamina(guardCost);
                if (heldGuard)
                {
                    LastHitBlocked = true;
                    float blockMult = hasShield ? 0.20f : 0.38f;
                    float reduced = damage * blockMult;
                    posture = Math.Max(0f, posture - damage * (damageSource.Type is EnumDamageType.BluntAttack or EnumDamageType.Crushing ? 4.5f : 2.2f));
                    entity.WatchedAttributes.SetFloat(AttrPosture, posture);

                    SpawnSparks(entity.World, entity.Pos.XYZ.Add(0, 1.1, 0), ColorUtil.ToRgba(220, 206, 212, 224), 10);
                    entity.World.PlaySoundAt(new AssetLocation("game:sounds/effect/toolbreak"), entity, null, true, 16f);
                    FangForgeCombatManager.SendFeedback(sp, new CombatFeedbackPacket
                    {
                        EventKind = "guard",
                        HitStopMs = 30,
                        DamageApplied = reduced,
                        Stamina = stamina,
                        MaxStamina = maxStamina,
                        Posture = posture,
                        TargetEntityId = attacker?.EntityId ?? 0,
                        Detail = hasShield ? "Shield Guard" : "Weapon Guard"
                    });
                    return reduced;
                }
            }

            // 4. Armor Material Deflection Matrix on Unblocked Hit (Ranged Bodkin-vs-Broadhead OR Melee)
            var armorClass = FangForgeArmorMatrix.ClassifyDefenderArmor(entity);
            var effDmgType = ResolveIncomingDamageType(damageSource, attacker, entity.Api);
            var attackerCombat = attacker?.GetBehavior<EntityBehaviorCombatState>();
            bool attackerCounter = attackerCombat?.HasCounterWindow() ?? false;
            ArmorMatchupResult matchup;
            if (damageSource.SourceEntity is EntityProjectile incomingProj)
            {
                matchup = FangForgeArmorMatrix.EvaluateProjectileMatchup(incomingProj, armorClass, attackerCounter);
                if (attackerCounter) attackerCombat.ConsumeCounterWindow();
            }
            else
            {
                matchup = FangForgeArmorMatrix.Evaluate(effDmgType, armorClass, attackerCounter);
            }
            LastIncomingMatchup = matchup;

            float finalDmg = damage * matchup.DamageMultiplier;
            if (matchup.Deflected)
            {
                SpawnSparks(entity.World, entity.Pos.XYZ.Add(0, 1.15, 0), ColorUtil.ToRgba(240, 255, 168, 86), 14);
                entity.World.PlaySoundAt(new AssetLocation("game:sounds/effect/anvilmergehit"), entity, null, true, 18f);
                FangForgeCombatManager.SendFeedback(sp, new CombatFeedbackPacket
                {
                    EventKind = "armor_deflect",
                    HitStopMs = 25,
                    DamageApplied = finalDmg,
                    Stamina = stamina,
                    MaxStamina = maxStamina,
                    Posture = posture,
                    TargetEntityId = attacker?.EntityId ?? 0,
                    Detail = damageSource.SourceEntity is EntityProjectile ? "Plate deflected broadhead arrow!" : "Plate deflected Slash!"
                });
            }

            // 5. Feed Physical Trauma Evaluator (Bleed / Fracture / Concussion / Sepsis)
            if (cfg.EnableTrauma)
            {
                var trauma = entity.GetBehavior<EntityBehaviorTrauma>();
                trauma?.OnPlayerStruck(effDmgType, finalDmg, matchup, attacker);
            }

            return finalDmg;
        }

        public static EnumDamageType ResolveIncomingDamageType(DamageSource src, Entity attacker, ICoreAPI api)
        {
            if (src == null) return EnumDamageType.BluntAttack;
            if (src.SourceEntity is EntityProjectile proj)
            {
                return FangForgeArmorMatrix.ClassifyProjectileKind(proj) == "sling"
                    ? EnumDamageType.BluntAttack
                    : EnumDamageType.PiercingAttack;
            }
            if (src.Type != EnumDamageType.BluntAttack) return src.Type;
            if (attacker is EntityAgent ag && ag.RightHandItemSlot?.Itemstack != null)
            {
                return FangForgeWeaponHeuristics.Classify(ag.RightHandItemSlot.Itemstack, api).DamageType;
            }
            string acode = attacker?.Code?.ToString()?.ToLowerInvariant() ?? "";
            if (acode.Contains("wolf") || acode.Contains("hyena") || acode.Contains("sawblade") || acode.Contains("shiver"))
                return EnumDamageType.SlashingAttack;
            if (acode.Contains("bowtorn") || acode.Contains("boar") || acode.Contains("pig"))
                return EnumDamageType.PiercingAttack;
            return EnumDamageType.BluntAttack;
        }

        static bool IsInFrontArc(EntityAgent self, Vec3d targetPos, double minDot)
        {
            Vec3f view = self.Pos.GetViewVector();
            var fwd = new Vec3d(view.X, 0, view.Z);
            var to = new Vec3d(targetPos.X - self.Pos.X, 0, targetPos.Z - self.Pos.Z);
            if (fwd.Length() < 1e-4 || to.Length() < 1e-4) return true;
            fwd.Normalize();
            to.Normalize();
            return fwd.Dot(to) >= minDot;
        }

        internal static void SpawnSparks(IWorldAccessor world, Vec3d at, int rgba, int count)
        {
            if (world == null || at == null) return;
            var p = new SimpleParticleProperties(
                count, count + 6, rgba,
                at.AddCopy(-0.22, -0.18, -0.22),
                at.AddCopy(0.22, 0.28, 0.22),
                new Vec3f(-2.1f, 0.4f, -2.1f),
                new Vec3f(2.1f, 2.4f, 2.1f),
                0.38f, 0.45f, 0.14f, 0.28f, EnumParticleModel.Quad);
            p.VertexFlags = 240;
            world.SpawnParticles(p);
        }

        void SyncWatchedAttributes(bool forceDirty)
        {
            if (entity?.WatchedAttributes == null) return;
            entity.WatchedAttributes.SetFloat(AttrStamina, stamina);
            entity.WatchedAttributes.SetFloat(AttrMaxStamina, maxStamina);
            entity.WatchedAttributes.SetFloat(AttrPosture, posture);
            entity.WatchedAttributes.SetBool(AttrExhausted, exhausted);
            if (forceDirty)
            {
                entity.WatchedAttributes.MarkPathDirty(AttrStamina);
                entity.WatchedAttributes.MarkPathDirty(AttrExhausted);
            }
        }
    }

    /// <summary>
    /// P06 Multi-Sample Directional Sweep Capsule, Wall-Clank Occlusion, Friendly-Fire Clamping,
    /// Direct Monster Hit-Zone Feed, and Safe AI Windup Interruption Engine.
    /// </summary>
    public static class PlayerWeaponSweepSystem
    {
        public const string AttrPoiseCount = "fangforgePoiseCount";
        public const string AttrPoiseImmuneUntil = "fangforgePoiseImmuneUntil";

        public static SweepExecutionResult ExecuteDirectionalSweep(
            ICoreServerAPI sapi,
            IServerPlayer player,
            SwingDirection dir,
            float yaw,
            float pitch,
            long hintTargetId = 0,
            bool enforceCooldown = true)
        {
            var result = new SweepExecutionResult();
            var pe = player?.Entity;
            if (sapi == null || pe == null || !pe.Alive) return result;

            var cfg = FangForgeCombatManager.GetConfig(sapi);
            var combatState = pe.GetBehavior<EntityBehaviorCombatState>();
            var mainSlot = pe.RightHandItemSlot;
            var stack = mainSlot?.Itemstack;
            var profile = FangForgeWeaponHeuristics.Classify(stack, sapi);

            // Server-authoritative swing rate-limit prevents packet-spam DPS exploits
            if (enforceCooldown && combatState != null && !combatState.TryConsumeSwingCooldown(profile.SwingCooldownMs))
            {
                return result;
            }

            // Spend stamina strictly on combat sweeps (never on block mining/woodchopping!)
            bool enoughStamina = combatState == null || combatState.SpendCombatStamina(profile.StaminaCost);
            result.Exhausted = !enoughStamina;
            // Inspect counterstrike window now, but keep it active during ReceiveDamage so PvP defenders'
            // HandlePlayerDamaged sees HasCounterWindow() == true and bypasses Rigid Plate deflection!
            bool isCounter = combatState != null && combatState.HasCounterWindow();
            result.Counterstrike = isCounter;
            result.Executed = true;

            int dimension = pe.Pos.Dimension;
            Vec3d eye = pe.Pos.XYZ.Add(pe.LocalEyePos.X, Math.Max(0.85, pe.LocalEyePos.Y - 0.35), pe.LocalEyePos.Z);
            // Derive forward/right/up vectors in VS right-handed frame (+X East, +Y Up, +Z South):
            // right = fwd x worldUp = (-fwd.Z, 0, fwd.X); up = right x fwd (points +Y when horizontal!)
            Vec3d fwd = ComputeAimForward(pe, yaw, pitch);
            Vec3d worldUp = new(0, 1, 0);
            Vec3d right = new(-fwd.Z, 0, fwd.X);
            if (right.Length() < 1e-4) right.Set(1, 0, 0);
            else right.Normalize();
            Vec3d up = new(
                right.Y * fwd.Z - right.Z * fwd.Y,
                right.Z * fwd.X - right.X * fwd.Z,
                right.X * fwd.Y - right.Y * fwd.X);
            if (up.Length() < 1e-4) up = worldUp.Clone();
            else up.Normalize();

            // Sample articulated 7-point sweep arc
            double reach = profile.ReachBlocks;
            double halfArcRad = profile.SweepHalfArcDeg * GameMath.DEG2RAD;
            const int arcSamples = 7;

            // 1. Wall-Clank Solid Block Check (Spike 0.2):
            //    Long swinging weapons (halberd/spear/falx) clank off solid stone walls/ceilings;
            //    narrow Thrusts only check straight ahead so spears shine in corridors!
            if (cfg.EnableWallClank)
            {
                bool checkWideArc = profile.WallClankSensitive && dir != SwingDirection.Thrust;
                if (TryDetectWallClank(pe.World, dimension, eye, fwd, right, up, dir, reach, halfArcRad, checkWideArc, out Vec3d clankPos))
                {
                    if (isCounter) combatState.ConsumeCounterWindow();
                    result.WallClanked = true;
                    result.ClankPos = clankPos;
                    combatState?.RecordWallClank();
                    FangForgeCombatManager.RecordSweepTelemetry(eye, fwd, dir, profile, result);
                    EntityBehaviorCombatState.SpawnSparks(pe.World, clankPos, ColorUtil.ToRgba(240, 244, 212, 146), 14);
                    pe.World.PlaySoundAt(new AssetLocation("game:sounds/effect/anvilmergehit"), clankPos.X, clankPos.Y, clankPos.Z, null, true, 16f);
                    FangForgeCombatManager.SendFeedback(player, new CombatFeedbackPacket
                    {
                        EventKind = "wall_clank",
                        HitStopMs = 40,
                        Stamina = combatState?.Stamina ?? 100f,
                        MaxStamina = combatState?.MaxStamina ?? 100f,
                        Posture = combatState?.Posture ?? 100f,
                        Detail = "Weapon clanked off solid stone!"
                    });
                    player.SendMessage(0, "[Fang & Forge] CLANK! Weapon arc struck solid stone — switch to a Thrust or shorter weapon in tight corridors!", EnumChatType.Notification);
                    return result;
                }
            }

            // 2. Sweep Capsule Entity Hit Collection
            float searchRad = (float)(reach + 2.2);
            var candidates = pe.World.GetEntitiesAround(eye.AddCopy(fwd.X * (reach * 0.5), fwd.Y * (reach * 0.5), fwd.Z * (reach * 0.5)),
                searchRad, searchRad, e => e != null && e.Alive && e.EntityId != pe.EntityId
                    && e.Pos.Dimension == dimension && e.GetBehavior<EntityBehaviorHealth>() != null);

            var hitMap = new Dictionary<long, (Entity Entity, Vec3d ImpactWorld, double Dist)>();

            for (int i = 0; i < arcSamples; i++)
            {
                double t = arcSamples > 1 ? (double)i / (arcSamples - 1) : 0.5; // 0..1
                Vec3d sampleDir = ComputeSweepSampleDir(fwd, right, up, dir, t, halfArcRad);

                // Respect intervening solid walls on every individual sample ray too (never ghost-hit through stone!)
                double clearDist = ComputeSolidClearDist(pe.World, dimension, eye, sampleDir, reach);
                if (clearDist < 0.35) continue;

                foreach (var cand in candidates)
                {
                    if (hitMap.ContainsKey(cand.EntityId)) continue;
                    if (!CapsuleRayHitsEntity(eye, sampleDir, clearDist, profile.CapsuleRadius, cand, out double hitDist, out Vec3d worldHit))
                        continue;

                    // Friendly-Fire Sweep Clamping (Issue #29):
                    // Evaluate player PvP rules FIRST (before IsProtectedFriendly, which protects players from monster ordnance).
                    if (cand is EntityPlayer otherPlayer)
                    {
                        bool allowPvp = sapi.Server.Config?.AllowPvP ?? true;
                        bool directTarget = hintTargetId == otherPlayer.EntityId || (dir == SwingDirection.Thrust && IsDirectCrosshair(eye, fwd, otherPlayer));
                        if (!allowPvp || (cfg.FriendlyFireClamp && !directTarget))
                        {
                            result.FriendlyClamped = true;
                            continue;
                        }
                    }
                    else if (BlockEntitySnareTrap.IsProtectedFriendly(cand))
                    {
                        // Never sweep-strike Kin & Craft residents/tamewolves, traders, hacked locusts, or bonded Aetherkin companions!
                        result.FriendlyClamped = true;
                        continue;
                    }

                    // Apply directional hit-zone bias cleanly to ImpactWorld so Overhead -> head/carapace, Left/Right -> flanks/tail/wings!
                    Vec3d biasedHit = ApplyDirectionalZoneBias(worldHit, cand, dir);
                    hitMap[cand.EntityId] = (cand, biasedHit, hitDist);
                }
            }

            if (hitMap.Count == 0)
            {
                FangForgeCombatManager.RecordSweepTelemetry(eye, fwd, dir, profile, result);
                return result;
            }

            // Sort hits closest-first so Thrust and 3-target cleave cap deterministically strike nearest foes
            var orderedHits = new List<(Entity Entity, Vec3d ImpactWorld, double Dist)>(hitMap.Values);
            orderedHits.Sort((a, b) => a.Dist.CompareTo(b.Dist));

            // 3. Deliver server-authoritative damage with exact HitPosition + DamageType into MonsterCombat & ArmorMatrix!
            float basePower = profile.BaseAttackPower * (result.Exhausted ? 0.55f : 1.0f);
            bool damagedWeapon = false;

            foreach (var entry in orderedHits)
            {
                var target = entry.Entity;
                Vec3d relHit = entry.ImpactWorld.SubCopy(target.Pos.XYZ);
                var monsterCombat = target.GetBehavior<EntityBehaviorMonsterCombat>();

                // Evaluate Armor Material Matrix for non-player creatures (players run it inside EntityBehaviorCombatState.HandlePlayerDamaged,
                // which also reads our live HasCounterWindow() to apply 1.35x and bypass Rigid Plate deflection once!)
                float dmgToSend = basePower;
                bool deflected = false;
                if (target is not EntityPlayer || target.GetBehavior<EntityBehaviorCombatState>() == null)
                {
                    var armorClass = FangForgeArmorMatrix.ClassifyDefenderArmor(target);
                    var matchup = FangForgeArmorMatrix.Evaluate(profile.DamageType, armorClass, isCounter);
                    dmgToSend *= matchup.DamageMultiplier;
                    deflected = matchup.Deflected;
                }

                var dmgSrc = new DamageSource
                {
                    Source = EnumDamageSource.Player,
                    Type = profile.DamageType,
                    SourceEntity = pe,
                    CauseEntity = pe,
                    HitPosition = relHit
                };

                string resolvedZone = monsterCombat?.ResolveHitZone(dmgSrc, pe) ?? "body";
                target.ReceiveDamage(dmgSrc, dmgToSend);

                bool guardBroken = monsterCombat?.LastHitGuardBroken == true;
                bool guardDeflected = monsterCombat?.LastHitGuardDeflected == true;
                if (guardBroken)
                {
                    result.GuardBroken = true;
                    combatState?.RecordInterrupt();
                }
                if (guardDeflected)
                {
                    result.Deflected = true;
                    result.GuardDeflected = true;
                }
                else if (deflected)
                {
                    result.Deflected = true;
                    EntityBehaviorCombatState.SpawnSparks(pe.World, entry.ImpactWorld, ColorUtil.ToRgba(235, 255, 178, 92), 12);
                    pe.World.PlaySoundAt(new AssetLocation("game:sounds/effect/anvilmergehit"), entry.ImpactWorld.X, entry.ImpactWorld.Y, entry.ImpactWorld.Z, null, true, 18f);
                }

                // Counterstrikes or heavy Maul overhead strikes attempt an AI windup interrupt
                // (skip if HandleHealthDamaged already performed a guard-break stagger on this hit so poise count isn't double-incremented!)
                if (!guardBroken && (isCounter || (profile.Archetype == WeaponArchetype.MaulHammer && dir == SwingDirection.Overhead)))
                {
                    if (TryInterruptAndStagger(target, isCounter ? 1.4 : 0.9, cfg))
                    {
                        combatState?.RecordInterrupt();
                    }
                }

                result.TargetsHit++;
                result.TotalDamage += dmgToSend;
                if (result.PrimaryTargetId == 0)
                {
                    result.PrimaryTargetId = target.EntityId;
                    result.HitZone = resolvedZone;
                }

                if (!damagedWeapon && stack != null && player.WorldData?.CurrentGameMode != EnumGameMode.Creative)
                {
                    damagedWeapon = true;
                    stack.Collectible.DamageItem(pe.World, pe, mainSlot, 1);
                    mainSlot.MarkDirty();
                }

                // Thrust only pierces the primary closest target; wide slashes cleave up to 3 foes
                if (dir == SwingDirection.Thrust || result.TargetsHit >= 3) break;
            }

            if (isCounter)
            {
                combatState.ConsumeCounterWindow();
            }

            FangForgeCombatManager.RecordSweepTelemetry(eye, fwd, dir, profile, result);

            if (!result.GuardBroken && !result.GuardDeflected)
            {
                FangForgeCombatManager.SendFeedback(player, new CombatFeedbackPacket
                {
                    EventKind = result.Deflected ? "armor_deflect" : "swing_hit",
                    HitStopMs = isCounter ? 65 : (profile.Archetype == WeaponArchetype.MaulHammer ? 55 : 35),
                    HitZone = result.HitZone,
                    DamageApplied = result.TotalDamage,
                    Stamina = combatState?.Stamina ?? 100f,
                    MaxStamina = combatState?.MaxStamina ?? 100f,
                    Posture = combatState?.Posture ?? 100f,
                    TargetEntityId = result.PrimaryTargetId,
                    Detail = $"{dir} {profile.DamageType} -> {result.HitZone}" + (isCounter ? " (COUNTER!)" : "")
                });
            }

            return result;
        }

        /// <summary>
        /// Spike 0.2 &amp; Balance #28: Smoothly interrupts vanilla/custom AI melee windups on stagger/parry
        /// without corrupting pathfinding cooldowns, respecting boss anti-stunlock poise immunity windows.
        /// </summary>
        public static bool TryInterruptAndStagger(Entity target, double staggerSec, FangForgeCombatConfig cfg)
        {
            if (target == null || !target.Alive || target.Api?.Side != EnumAppSide.Server) return false;
            if (target is EntityPlayer) return false;

            double nowHours = target.World?.Calendar?.TotalHours ?? 0.0;
            double speed = Math.Max(1.0, target.World?.Calendar?.SpeedOfTime ?? 60.0);
            double RealSecToHours(double sec) => (sec * speed) / 3600.0;

            var hp = target.GetBehavior<EntityBehaviorHealth>();
            float maxHp = hp?.MaxHealth ?? 20f;
            bool isSturdyOrBoss = maxHp >= (cfg?.BossPoiseThresholdHp ?? 30f);

            if (isSturdyOrBoss)
            {
                double immuneUntil = target.WatchedAttributes.GetDouble(AttrPoiseImmuneUntil, 0.0);
                if (immuneUntil > nowHours && immuneUntil <= nowHours + RealSecToHours(30.0))
                {
                    return false; // Anti-stunlock boss poise immunity active!
                }

                int count = target.WatchedAttributes.GetInt(AttrPoiseCount, 0) + 1;
                int maxChain = cfg?.BossMaxConsecutiveStaggers ?? 2;
                if (count >= maxChain)
                {
                    target.WatchedAttributes.SetInt(AttrPoiseCount, 0);
                    double immSec = cfg?.BossPoiseImmunitySec ?? 4.5f;
                    target.WatchedAttributes.SetDouble(AttrPoiseImmuneUntil, nowHours + RealSecToHours(immSec));
                    target.WatchedAttributes.MarkPathDirty(AttrPoiseImmuneUntil);
                }
                else
                {
                    target.WatchedAttributes.SetInt(AttrPoiseCount, count);
                }
            }

            // Interrupt active melee windup & shield-guard tasks safely via native AiTaskManager.StopTask
            var taskAi = target.GetBehavior<EntityBehaviorTaskAI>();
            if (taskAi?.TaskManager != null)
            {
                try
                {
                    taskAi.TaskManager.StopTask<AiTaskMeleeAttack>();
                    taskAi.TaskManager.StopTask<AiTaskTelegraphStrike>();
                    taskAi.TaskManager.StopTask<AiTaskShieldGuard>();
                }
                catch { /* isolate any custom AI task edge case */ }
            }
            AiTaskShieldGuard.ClearGuardState(target);

            // Apply stagger damping through EntityBehaviorMonsterCombat if present
            var monsterCombat = target.GetBehavior<EntityBehaviorMonsterCombat>();
            if (monsterCombat != null)
            {
                monsterCombat.ApplyOrdnanceStagger(staggerSec);
            }
            else
            {
                target.Pos.Motion.X *= 0.15;
                target.Pos.Motion.Z *= 0.15;
            }

            // Clear any active telegraph indicator on interrupt
            if (target.WatchedAttributes.HasAttribute("fangforgeTelegraphUntil"))
            {
                target.WatchedAttributes.SetDouble("fangforgeTelegraphUntil", 0.0);
                target.WatchedAttributes.MarkPathDirty("fangforgeTelegraphUntil");
            }
            return true;
        }

        static Vec3d ComputeAimForward(EntityPlayer pe, float yaw, float pitch)
        {
            if (Math.Abs(yaw) > 1e-4f || Math.Abs(pitch) > 1e-4f)
            {
                // VS canonical pitch convention: Pitch = PI is level horizon!
                var tmp = pe.Pos.Copy();
                tmp.Yaw = yaw;
                tmp.Pitch = pitch;
                Vec3f v = tmp.GetViewVector();
                var d = new Vec3d(v.X, v.Y, v.Z);
                if (double.IsFinite(d.X) && d.Length() > 1e-4) return d.Normalize();
            }
            Vec3f cur = pe.Pos.GetViewVector();
            var fallback = new Vec3d(cur.X, cur.Y, cur.Z);
            return fallback.Length() > 1e-4 ? fallback.Normalize() : new Vec3d(0, 0, 1);
        }

        static Vec3d ComputeSweepSampleDir(Vec3d fwd, Vec3d right, Vec3d up, SwingDirection dir, double t, double halfArcRad)
        {
            double angle = (t - 0.5) * 2.0 * halfArcRad;
            Vec3d v;
            switch (dir)
            {
                case SwingDirection.Overhead:
                    // Vertical chop from +32 deg above aim down to -18 deg below
                    double vAng = (0.55 - t) * 0.85;
                    v = fwd * Math.Cos(vAng) + up * Math.Sin(vAng);
                    break;
                case SwingDirection.Left:
                    v = fwd * Math.Cos(angle) + right * Math.Sin(angle);
                    break;
                case SwingDirection.Right:
                    v = fwd * Math.Cos(-angle) + right * Math.Sin(-angle);
                    break;
                default: // Thrust
                    double narrow = (t - 0.5) * 0.14;
                    v = fwd * Math.Cos(narrow) + right * Math.Sin(narrow);
                    break;
            }
            return v.Length() > 1e-5 ? v.Normalize() : fwd.Clone();
        }

        static bool TryDetectWallClank(
            IWorldAccessor world,
            int dimension,
            Vec3d eye,
            Vec3d fwd,
            Vec3d right,
            Vec3d up,
            SwingDirection dir,
            double reach,
            double halfArcRad,
            bool checkWideArc,
            out Vec3d clankPos)
        {
            clankPos = null;
            if (!checkWideArc)
            {
                // Narrow thrust: only clanks if there is a solid wall right in front within 0.85m
                double frontClear = ComputeSolidClearDist(world, dimension, eye, fwd, Math.Min(0.85, reach * 0.35));
                if (frontClear < Math.Min(0.82, reach * 0.34))
                {
                    clankPos = eye.AddCopy(fwd.X * frontClear, fwd.Y * frontClear, fwd.Z * frontClear);
                    return true;
                }
                return false;
            }

            // Wide Overhead/Left/Right arc with long weapons: check outer sweep wings for cave walls/low ceilings!
            double[] testTs = { 0.08, 0.25, 0.75, 0.92 };
            double clankDistThreshold = Math.Min(reach * 0.72, 1.85);
            foreach (double t in testTs)
            {
                Vec3d sdir = ComputeSweepSampleDir(fwd, right, up, dir, t, halfArcRad);
                double clear = ComputeSolidClearDist(world, dimension, eye, sdir, clankDistThreshold);
                if (clear < clankDistThreshold - 0.05)
                {
                    clankPos = eye.AddCopy(sdir.X * clear, sdir.Y * clear, sdir.Z * clear);
                    return true;
                }
            }
            return false;
        }

        static double ComputeSolidClearDist(IWorldAccessor world, int dimension, Vec3d origin, Vec3d dir, double maxRange)
        {
            var ba = world.BlockAccessor;
            var pos = new BlockPos(dimension);
            for (double d = 0.30; d <= maxRange; d += 0.20)
            {
                double x = origin.X + dir.X * d;
                double y = origin.Y + dir.Y * d;
                double z = origin.Z + dir.Z * d;
                int bx = (int)Math.Floor(x);
                int by = (int)Math.Floor(y);
                int bz = (int)Math.Floor(z);
                pos.Set(bx, by, bz);
                var blk = ba.GetBlock(pos, BlockLayersAccess.Solid);
                if (blk == null || blk.Id == 0 || blk.IsLiquid()) continue;
                var boxes = blk.GetCollisionBoxes(ba, pos);
                if (boxes == null || boxes.Length == 0) continue;
                double lx = x - bx, ly = y - by, lz = z - bz;
                for (int i = 0; i < boxes.Length; i++)
                {
                    var b = boxes[i];
                    if (b != null && lx >= b.X1 && lx <= b.X2 && ly >= b.Y1 && ly <= b.Y2 && lz >= b.Z1 && lz <= b.Z2)
                        return d;
                }
            }
            return maxRange;
        }

        static bool CapsuleRayHitsEntity(Vec3d origin, Vec3d dir, double maxDist, float radius, Entity ent, out double hitDist, out Vec3d hitWorld)
        {
            hitDist = double.MaxValue;
            hitWorld = null;
            var box = ent.SelectionBox ?? ent.CollisionBox;
            double pad = radius;
            double boxTop = box?.Y2 ?? 1.4;
            // Short/crawling enemies (crawling drifters ~0.6m, locusts ~0.55m) on the same floor are struck
            // by a level chest-height thrust/slash without forcing the player to stare straight at the ground.
            double lowTargetBoost = boxTop < 1.15 ? Math.Min(0.65, 1.15 - boxTop) : 0.0;
            double minX = ent.Pos.X + (box?.X1 ?? -0.45) - pad;
            double maxX = ent.Pos.X + (box?.X2 ?? 0.45) + pad;
            double minY = ent.Pos.Y + (box?.Y1 ?? 0.0) - pad * 0.4;
            double maxY = ent.Pos.Y + boxTop + pad + lowTargetBoost;
            double minZ = ent.Pos.Z + (box?.Z1 ?? -0.45) - pad;
            double maxZ = ent.Pos.Z + (box?.Z2 ?? 0.45) + pad;

            double tmin = 0.0;
            double tmax = maxDist;
            if (!Slab(origin.X, dir.X, minX, maxX, ref tmin, ref tmax)) return false;
            if (!Slab(origin.Y, dir.Y, minY, maxY, ref tmin, ref tmax)) return false;
            if (!Slab(origin.Z, dir.Z, minZ, maxZ, ref tmin, ref tmax)) return false;

            hitDist = Math.Max(0.25, tmin);
            hitWorld = origin.AddCopy(dir.X * hitDist, dir.Y * hitDist, dir.Z * hitDist);
            return true;
        }

        static bool Slab(double o, double d, double min, double max, ref double tmin, ref double tmax)
        {
            if (Math.Abs(d) < 1e-8) return o >= min && o <= max;
            double t1 = (min - o) / d;
            double t2 = (max - o) / d;
            if (t1 > t2) (t1, t2) = (t2, t1);
            if (t1 > tmin) tmin = t1;
            if (t2 < tmax) tmax = t2;
            return tmin <= tmax;
        }

        static bool IsDirectCrosshair(Vec3d eye, Vec3d fwd, Entity target)
        {
            Vec3d center = target.Pos.XYZ.Add(0, (target.SelectionBox?.Y2 ?? 1.6f) * 0.55, 0);
            Vec3d to = center.SubCopy(eye);
            double len = to.Length();
            if (len < 1e-4) return true;
            return (to.Dot(fwd) / len) >= 0.96;
        }

        static Vec3d ApplyDirectionalZoneBias(Vec3d worldHit, Entity target, SwingDirection dir)
        {
            float h = Math.Max(0.8f, target.SelectionBox?.Y2 ?? 1.2f);
            double yaw = target.Pos.Yaw;
            double fx = Math.Sin(yaw);
            double fz = Math.Cos(yaw);
            double halfLen = Math.Max(0.45, Math.Max(target.SelectionBox?.XSize ?? 1.0f, target.SelectionBox?.ZSize ?? 1.0f) * 0.45);

            var pt = worldHit.Clone();
            if (dir == SwingDirection.Overhead)
            {
                // Overhead chop biases impact high onto head/antlers or dorsal carapace
                pt.Y = Math.Max(pt.Y, target.Pos.Y + h * 0.78);
            }
            else if (dir == SwingDirection.Thrust)
            {
                // Precision thrust stays along aim line at chest/head height
                pt.Y = GameMath.Clamp(pt.Y, target.Pos.Y + h * 0.38, target.Pos.Y + h * 0.85);
            }
            else
            {
                // Horizontal Left/Right sweep biases slightly along local forward/rear depending on where the player stands relative to target
                double dx = worldHit.X - target.Pos.X;
                double dz = worldHit.Z - target.Pos.Z;
                double localFwd = dx * fx + dz * fz;
                if (localFwd < -0.10)
                {
                    // Sweeping from behind reliably catches the tail zone for clean Slash tail severs!
                    pt.X = target.Pos.X - fx * (halfLen * 0.55);
                    pt.Z = target.Pos.Z - fz * (halfLen * 0.55);
                }
            }
            return pt;
        }
    }

    /// <summary>
    /// Coordinates the `fangforge:combat` server/client network channel, config sync,
    /// active-slot cleanup hooks, server-measured lag compensation, and zero-Harmony desktop input bindings.
    /// </summary>
    public static class FangForgeCombatManager
    {
        public const string CombatChannelName = "fangforge:combat";
        public const string ConfigCacheKey = "fangforge.combatConfig";
        public const string TelemetrySweepCacheKey = "fangforge.telemetry.lastSweep";
        public const string TelemetryParryCacheKey = "fangforge.telemetry.parryHistory";

        static ICoreServerAPI sapi;
        static ICoreClientAPI capi;
        static IServerNetworkChannel serverChannel;
        static IClientNetworkChannel clientChannel;
        static FangForgeCombatConfig serverConfig = new();
        static FangForgeCombatConfig clientConfig = new();
        static CombatFeedbackPacket lastClientFeedback;
        static long lastClientFeedbackAtMs;
        static readonly object telemetryLock = new();
        static readonly Queue<int> parryDeltaRing = new(32);

        // Client input & HUD state (native VS 1.22.8 Input + Gui API, zero Harmony)
        static bool clientHooksRegistered;
        static bool clientGuardHeld;
        static double accumMouseDx;
        static double accumMouseDy;
        static long lastClientSwingMs;
        static long lastClientDodgeMs;
        static HudElementFangForgeCombat combatHud;

        public static CombatFeedbackPacket LastClientFeedback => lastClientFeedback;
        public static long LastClientFeedbackAtMs => lastClientFeedbackAtMs;

        public static SwingDirection CurrentPreviewDirection
        {
            get
            {
                var pe = capi?.World?.Player?.Entity;
                var profile = FangForgeWeaponHeuristics.Classify(pe?.RightHandItemSlot?.Itemstack, capi);
                return InferSwingDirection(profile);
            }
        }

        public static void RecordParryTelemetry(int deltaMs)
        {
            if (sapi?.ObjectCache == null) return;
            int[] snapshot;
            lock (telemetryLock)
            {
                if (parryDeltaRing.Count >= 32) parryDeltaRing.Dequeue();
                parryDeltaRing.Enqueue(Math.Max(0, deltaMs));
                snapshot = parryDeltaRing.ToArray();
            }
            sapi.ObjectCache[TelemetryParryCacheKey] = snapshot;
        }

        public static void RecordSweepTelemetry(Vec3d eye, Vec3d fwd, SwingDirection dir, WeaponCombatProfile profile, SweepExecutionResult res)
        {
            if (sapi?.ObjectCache == null || eye == null || fwd == null || res == null) return;
            sapi.ObjectCache[TelemetrySweepCacheKey] = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["originX"] = eye.X,
                ["originY"] = eye.Y,
                ["originZ"] = eye.Z,
                ["fwdX"] = fwd.X,
                ["fwdY"] = fwd.Y,
                ["fwdZ"] = fwd.Z,
                ["direction"] = dir.ToString(),
                ["reach"] = profile.ReachBlocks,
                ["halfArcDeg"] = profile.SweepHalfArcDeg,
                ["capsuleRadius"] = profile.CapsuleRadius,
                ["wallClanked"] = res.WallClanked,
                ["targetsHit"] = res.TargetsHit,
                ["hitZone"] = res.HitZone ?? "",
                ["damage"] = res.TotalDamage,
                ["counterstrike"] = res.Counterstrike,
                ["guardBroken"] = res.GuardBroken,
                ["timestampMs"] = sapi.World?.ElapsedMilliseconds ?? 0L
            };
        }

        public static FangForgeCombatConfig GetConfig(ICoreAPI api)
        {
            if (api?.ObjectCache != null && api.ObjectCache.TryGetValue(ConfigCacheKey, out var obj) && obj is FangForgeCombatConfig c)
                return c;
            return api?.Side == EnumAppSide.Client ? clientConfig : serverConfig;
        }

        public static void StartServer(ICoreServerAPI api, bool isResting = false)
        {
            sapi = api;
            lock (telemetryLock) { parryDeltaRing.Clear(); }
            serverConfig = isResting ? new FangForgeCombatConfig() : FangForgeCombatConfig.Load(api);
            api.ObjectCache[ConfigCacheKey] = serverConfig;

            serverChannel = api.Network.RegisterChannel(CombatChannelName)
                .RegisterMessageType<CombatSwingPacket>()
                .RegisterMessageType<CombatGuardPacket>()
                .RegisterMessageType<CombatFeedbackPacket>()
                .RegisterMessageType<CombatConfigSyncPacket>()
                .RegisterMessageType<CombatDodgePacket>()
                .SetMessageHandler<CombatSwingPacket>(OnClientSwing)
                .SetMessageHandler<CombatGuardPacket>(OnClientGuard)
                .SetMessageHandler<CombatDodgePacket>(OnClientDodge);

            if (!isResting)
            {
                api.Event.AfterActiveSlotChanged += OnAfterActiveSlotChanged;
            }
        }

        public static void StartClient(ICoreClientAPI api, bool isResting = false)
        {
            capi = api;
            clientConfig = new FangForgeCombatConfig();
            api.ObjectCache[ConfigCacheKey] = clientConfig;

            clientChannel = api.Network.RegisterChannel(CombatChannelName)
                .RegisterMessageType<CombatSwingPacket>()
                .RegisterMessageType<CombatGuardPacket>()
                .RegisterMessageType<CombatFeedbackPacket>()
                .RegisterMessageType<CombatConfigSyncPacket>()
                .RegisterMessageType<CombatDodgePacket>()
                .SetMessageHandler<CombatFeedbackPacket>(OnServerFeedback)
                .SetMessageHandler<CombatConfigSyncPacket>(OnServerConfigSync);

            if (!isResting)
            {
                api.Event.MouseMove += OnClientMouseMove;
                api.Input.InWorldAction += OnClientInWorldAction;
                api.Input.RegisterHotKey("fangforgeguard", "Fang & Forge: Guard / Timed Parry", GlKeys.R, HotkeyType.CharacterControls);
                api.Input.SetHotKeyHandler("fangforgeguard", OnClientGuardHotkey);
                api.Input.RegisterHotKey("fangforgedodge", "Fang & Forge: Armor-Weighted Sidestep", GlKeys.V, HotkeyType.CharacterControls);
                api.Input.SetHotKeyHandler("fangforgedodge", OnClientDodgeHotkey);
                clientHooksRegistered = true;

                combatHud?.TryClose();
                combatHud?.Dispose();
                combatHud = new HudElementFangForgeCombat(api);
                combatHud.TryOpen();
            }
        }

        public static void ClearServer()
        {
            if (sapi != null)
            {
                sapi.Event.AfterActiveSlotChanged -= OnAfterActiveSlotChanged;
                sapi.ObjectCache?.Remove(TelemetrySweepCacheKey);
                sapi.ObjectCache?.Remove(TelemetryParryCacheKey);
            }
            lock (telemetryLock) { parryDeltaRing.Clear(); }
            sapi = null;
            serverChannel = null;
            serverConfig = new FangForgeCombatConfig();
        }

        public static void ClearClient()
        {
            if (capi != null && clientHooksRegistered)
            {
                capi.Event.MouseMove -= OnClientMouseMove;
                capi.Input.InWorldAction -= OnClientInWorldAction;
            }
            combatHud?.TryClose();
            combatHud?.Dispose();
            combatHud = null;
            clientHooksRegistered = false;
            clientGuardHeld = false;
            accumMouseDx = 0;
            accumMouseDy = 0;
            lastClientSwingMs = 0;
            lastClientDodgeMs = 0;
            lastClientFeedbackAtMs = 0;
            capi = null;
            clientChannel = null;
            clientConfig = new FangForgeCombatConfig();
            lastClientFeedback = null;
        }

        public static void Clear()
        {
            ClearServer();
            ClearClient();
        }

        public static void SyncConfigToPlayer(IServerPlayer player)
        {
            if (serverChannel == null || player == null) return;
            serverChannel.SendPacket(new CombatConfigSyncPacket { Config = serverConfig }, player);
        }

        public static void SendFeedback(IServerPlayer player, CombatFeedbackPacket pkt)
        {
            if (serverChannel == null || player == null || pkt == null) return;
            serverChannel.SendPacket(pkt, player);
        }

        public static void SendClientSwing(SwingDirection dir, long hintTargetId = 0)
        {
            if (clientChannel == null || capi?.World?.Player?.Entity == null) return;
            var pe = capi.World.Player.Entity;
            clientChannel.SendPacket(new CombatSwingPacket
            {
                Direction = (int)dir,
                ClientTimeMs = capi.World.ElapsedMilliseconds,
                Yaw = pe.Pos.Yaw,
                Pitch = pe.Pos.Pitch,
                HotbarSlot = capi.World.Player.InventoryManager?.ActiveHotbarSlotNumber ?? -1,
                HintTargetId = hintTargetId
            });
        }

        public static void SendClientGuard(bool active, bool spearBrace = false)
        {
            if (clientChannel == null || capi?.World == null) return;
            clientChannel.SendPacket(new CombatGuardPacket
            {
                GuardActive = active,
                SpearBrace = spearBrace,
                ClientTimeMs = capi.World.ElapsedMilliseconds,
                ClientLatencyMs = 0
            });
        }

        public static void SendClientDodge(float moveX, float moveZ)
        {
            if (clientChannel == null || capi?.World?.Player?.Entity == null) return;
            var pe = capi.World.Player.Entity;
            clientChannel.SendPacket(new CombatDodgePacket
            {
                MoveX = moveX,
                MoveZ = moveZ,
                Yaw = pe.Pos.Yaw,
                ClientTimeMs = capi.World.ElapsedMilliseconds
            });
        }

        static void OnClientMouseMove(MouseEvent e)
        {
            if (capi == null || !capi.Input.MouseGrabbed || e == null) return;
            accumMouseDx = GameMath.Clamp(accumMouseDx * 0.65 + e.DeltaX, -64.0, 64.0);
            accumMouseDy = GameMath.Clamp(accumMouseDy * 0.65 + e.DeltaY, -64.0, 64.0);
        }

        static bool OnClientGuardHotkey(KeyCombination comb)
        {
            if (capi?.World?.Player?.Entity == null || !capi.Input.MouseGrabbed) return false;
            if (FangForgeSystem.IsVillagerLinkDisabled(capi)) return false;

            var pe = capi.World.Player.Entity;
            var mainStack = pe.RightHandItemSlot?.Itemstack;
            var profile = FangForgeWeaponHeuristics.Classify(mainStack, capi);
            clientGuardHeld = !clientGuardHeld;
            bool brace = clientGuardHeld && pe.Controls.Sneak && profile.CanSpearBrace;
            SendClientGuard(clientGuardHeld, brace);
            return true;
        }

        static bool OnClientDodgeHotkey(KeyCombination comb)
        {
            if (capi?.World?.Player?.Entity == null || !capi.Input.MouseGrabbed) return false;
            if (FangForgeSystem.IsVillagerLinkDisabled(capi)) return false;

            var pe = capi.World.Player.Entity;
            if (!pe.Alive || !pe.OnGround) return false;

            long now = capi.World.ElapsedMilliseconds;
            if (now - lastClientDodgeMs < Math.Max(300, clientConfig.DodgeCooldownMs)) return true;
            lastClientDodgeMs = now;

            // Compute desired sidestep direction from active movement keys (defaults to crisp step-back if neutral)
            float fwdInput = (pe.Controls.Forward ? 1f : 0f) - (pe.Controls.Backward ? 1f : 0f);
            float strafeInput = (pe.Controls.Right ? 1f : 0f) - (pe.Controls.Left ? 1f : 0f);
            if (Math.Abs(fwdInput) < 0.01f && Math.Abs(strafeInput) < 0.01f) fwdInput = -1f;

            double yaw = pe.Pos.Yaw;
            double fx = Math.Sin(yaw);
            double fz = Math.Cos(yaw);
            double rx = -fz;
            double rz = fx;
            float mx = (float)(fx * fwdInput + rx * strafeInput);
            float mz = (float)(fz * fwdInput + rz * strafeInput);

            if (clientGuardHeld)
            {
                clientGuardHeld = false;
                SendClientGuard(false, false);
            }
            SendClientDodge(mx, mz);
            return true;
        }

        static void OnClientInWorldAction(EnumEntityAction action, bool on, ref EnumHandling handled)
        {
            var player = capi?.World?.Player;
            var pe = player?.Entity;
            if (capi == null || pe == null || !pe.Alive) return;
            if (FangForgeSystem.IsVillagerLinkDisabled(capi)) return;

            if (action == EnumEntityAction.InWorldRightMouseDown)
            {
                if (!on)
                {
                    if (clientGuardHeld)
                    {
                        clientGuardHeld = false;
                        SendClientGuard(false, false);
                    }
                    return;
                }

                if (!capi.Input.MouseGrabbed || player.CurrentBlockSelection != null) return;
                var mainStack = pe.RightHandItemSlot?.Itemstack;
                var offStack = pe.LeftHandItemSlot?.Itemstack;
                if (mainStack?.Collectible is ItemFieldMedicine or ItemHunterBomb or ItemHunterBola or ItemHarpoonGun)
                    return;

                var profile = FangForgeWeaponHeuristics.Classify(mainStack, capi);
                bool hasShield = FangForgeWeaponHeuristics.IsShield(offStack) || FangForgeWeaponHeuristics.IsShield(mainStack);
                bool meleeGuardReady = profile.IsCombatWeapon
                    && profile.Archetype is not (WeaponArchetype.BowRanged or WeaponArchetype.Harpoon)
                    && !FangForgeWeaponHeuristics.IsNonCombatUtilityTool(mainStack)
                    && (offStack == null || hasShield);

                if (hasShield || meleeGuardReady)
                {
                    clientGuardHeld = true;
                    bool brace = pe.Controls.Sneak && profile.CanSpearBrace;
                    SendClientGuard(true, brace);
                }
                return;
            }

            if (action == EnumEntityAction.InWorldLeftMouseDown && on)
            {
                if (!capi.Input.MouseGrabbed) return;
                // Never intercept block mining, harvesting, or building when targeting a block with no creature under crosshair
                if (player.CurrentEntitySelection == null && player.CurrentBlockSelection != null) return;

                var mainStack = pe.RightHandItemSlot?.Itemstack;
                if (mainStack == null || FangForgeWeaponHeuristics.IsNonCombatUtilityTool(mainStack)) return;

                var profile = FangForgeWeaponHeuristics.Classify(mainStack, capi);
                if (!profile.IsCombatWeapon || profile.Archetype is WeaponArchetype.BowRanged or WeaponArchetype.Harpoon)
                    return;

                long now = capi.World.ElapsedMilliseconds;
                if (now - lastClientSwingMs < Math.Max(180, profile.SwingCooldownMs))
                {
                    handled = EnumHandling.PreventDefault;
                    return;
                }
                lastClientSwingMs = now;

                SwingDirection dir = InferSwingDirection(profile);
                accumMouseDx = 0;
                accumMouseDy = 0;
                long hintId = player.CurrentEntitySelection?.Entity?.EntityId ?? 0;

                if (clientGuardHeld)
                {
                    clientGuardHeld = false;
                    SendClientGuard(false, false);
                }

                SendClientSwing(dir, hintId);
                handled = EnumHandling.PreventDefault;
            }
        }

        static SwingDirection InferSwingDirection(WeaponCombatProfile profile)
        {
            double ax = Math.Abs(accumMouseDx);
            double ay = Math.Abs(accumMouseDy);
            if (ay > ax && ay >= 8.0) return SwingDirection.Overhead;
            if (accumMouseDx <= -8.0) return SwingDirection.Left;
            if (accumMouseDx >= 8.0) return SwingDirection.Right;
            if (profile.CanSpearBrace || profile.Archetype == WeaponArchetype.KnifeDagger) return SwingDirection.Thrust;
            return SwingDirection.Right;
        }

        static void OnAfterActiveSlotChanged(IServerPlayer player, ActiveSlotChangeEventArgs args)
        {
            player?.Entity?.GetBehavior<EntityBehaviorCombatState>()?.OnActiveSlotChanged();
        }

        static void OnClientSwing(IServerPlayer fromPlayer, CombatSwingPacket pkt)
        {
            if (sapi == null || fromPlayer == null || pkt == null) return;
            if (FangForgeSystem.IsVillagerLinkDisabled(sapi)) return;
            var dir = (SwingDirection)GameMath.Clamp(pkt.Direction, 0, 3);
            PlayerWeaponSweepSystem.ExecuteDirectionalSweep(sapi, fromPlayer, dir, pkt.Yaw, pkt.Pitch, pkt.HintTargetId, enforceCooldown: true);
        }

        static void OnClientGuard(IServerPlayer fromPlayer, CombatGuardPacket pkt)
        {
            if (sapi == null || fromPlayer?.Entity == null || pkt == null) return;
            if (FangForgeSystem.IsVillagerLinkDisabled(sapi)) return;
            var cs = fromPlayer.Entity.GetBehavior<EntityBehaviorCombatState>();
            // Always use server-measured RTT (IServerPlayer.Ping, in seconds) rather than trusting client-reported latency!
            float pingSec = fromPlayer.Ping;
            int serverPingMs = (!float.IsNaN(pingSec) && pingSec > 0f)
                ? (int)Math.Round(pingSec * 1000.0)
                : 0;
            cs?.SetGuardState(pkt.GuardActive, pkt.SpearBrace, serverPingMs);
        }

        static void OnClientDodge(IServerPlayer fromPlayer, CombatDodgePacket pkt)
        {
            if (sapi == null || fromPlayer?.Entity == null || pkt == null) return;
            if (FangForgeSystem.IsVillagerLinkDisabled(sapi)) return;
            var cs = fromPlayer.Entity.GetBehavior<EntityBehaviorCombatState>();
            cs?.TryExecuteSidestep(pkt.MoveX, pkt.MoveZ, pkt.Yaw);
        }

        static void OnServerFeedback(CombatFeedbackPacket pkt)
        {
            if (pkt == null) return;
            if (!string.Equals(pkt.EventKind, "harpoon_tug", StringComparison.OrdinalIgnoreCase))
            {
                lastClientFeedback = pkt;
                lastClientFeedbackAtMs = capi?.World?.ElapsedMilliseconds ?? 0L;
            }
            var pe = capi?.World?.Player?.Entity;
            if (pe == null) return;

            if (pkt.HitStopMs > 0)
            {
                pe.WatchedAttributes.SetInt("fangforgeLastHitStopMs", pkt.HitStopMs);
            }
            if (string.Equals(pkt.EventKind, "sidestep", StringComparison.OrdinalIgnoreCase) && pe.Alive)
            {
                if (float.IsFinite(pkt.ImpulseX) && float.IsFinite(pkt.ImpulseY) && float.IsFinite(pkt.ImpulseZ))
                {
                    pe.Pos.Motion.X = GameMath.Clamp(pkt.ImpulseX, -0.65f, 0.65f);
                    pe.Pos.Motion.Y = Math.Max(pe.Pos.Motion.Y, GameMath.Clamp(pkt.ImpulseY, 0f, 0.35f));
                    pe.Pos.Motion.Z = GameMath.Clamp(pkt.ImpulseZ, -0.65f, 0.65f);
                }
            }
            else if (string.Equals(pkt.EventKind, "harpoon_tug", StringComparison.OrdinalIgnoreCase) && pe.Alive)
            {
                if (float.IsFinite(pkt.ImpulseX) && float.IsFinite(pkt.ImpulseY) && float.IsFinite(pkt.ImpulseZ))
                {
                    pe.Pos.Motion.X = GameMath.Clamp(pe.Pos.Motion.X + pkt.ImpulseX, -0.45, 0.45);
                    pe.Pos.Motion.Y = GameMath.Clamp(pe.Pos.Motion.Y + pkt.ImpulseY, -0.25, 0.28);
                    pe.Pos.Motion.Z = GameMath.Clamp(pe.Pos.Motion.Z + pkt.ImpulseZ, -0.45, 0.45);
                }
            }
        }

        static void OnServerConfigSync(CombatConfigSyncPacket pkt)
        {
            if (pkt?.Config == null) return;
            pkt.Config.Sanitize();
            clientConfig = pkt.Config;
            if (capi?.ObjectCache != null) capi.ObjectCache[ConfigCacheKey] = clientConfig;
        }
    }
}
