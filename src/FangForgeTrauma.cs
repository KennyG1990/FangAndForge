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
    /// <summary>
    /// P06 4-State Physical Battlefield Trauma (`fangforgetrauma`):
    ///   - Bleed (Lv 1-3): periodic crimson blood loss, worsens in cold/wet conditions; cleared by Torn Wrap / Bandage / Ember Cautery.
    ///   - Fracture: walk-speed limp (-28% unsplinted -> -8% splinted), heals 3x faster splinted &amp; 6x near warm hearths.
    ///   - Concussion: stamina regeneration penalty (-35%) from heavy Blunt / Plate shock; cleared by Stitch Salve or rest.
    ///   - Sepsis: develops if dirty wounds linger untreated (-35% healing effectiveness + slow fever drain); cleared by Aqua Vitae.
    ///   - Persistence &amp; Uninstall Safety: all durations persist in WatchedAttributes; all stat modifiers use
    ///     non-persistent key `fangforgetrauma` and auto-detach cleanly on recovery, death, or despawn.
    /// </summary>
    public sealed class EntityBehaviorTrauma : EntityBehavior
    {
        public const string TraumaStatKey = "fangforgetrauma";
        public const string AttrBleedSeverity = "fangforgeBleedSeverity";
        public const string AttrBleedSec = "fangforgeBleedSec";
        public const string AttrFractureSec = "fangforgeFractureSec";
        public const string AttrFractureSplinted = "fangforgeFractureSplinted";
        public const string AttrConcussionSec = "fangforgeConcussionSec";
        public const string AttrSepsisSec = "fangforgeSepsisSec";
        public const string AttrWoundDirty = "fangforgeWoundDirty";
        public const string AttrUntreatedSec = "fangforgeTraumaUntreatedSec";

        float tickAccum;
        float bleedTickAccum;
        float sepsisTickAccum;
        string lastAppliedStatSig = "";
        long lastExternalDamageMs;

        public long LastExternalDamageMs => lastExternalDamageMs;
        public int BleedSeverity => entity?.WatchedAttributes?.GetInt(AttrBleedSeverity, 0) ?? 0;
        public float BleedSeconds => entity?.WatchedAttributes?.GetFloat(AttrBleedSec, 0f) ?? 0f;
        public float FractureSeconds => entity?.WatchedAttributes?.GetFloat(AttrFractureSec, 0f) ?? 0f;
        public bool FractureSplinted => entity?.WatchedAttributes?.GetBool(AttrFractureSplinted, false) ?? false;
        public float ConcussionSeconds => entity?.WatchedAttributes?.GetFloat(AttrConcussionSec, 0f) ?? 0f;
        public float SepsisSeconds => entity?.WatchedAttributes?.GetFloat(AttrSepsisSec, 0f) ?? 0f;
        public bool WoundDirty => entity?.WatchedAttributes?.GetBool(AttrWoundDirty, false) ?? false;

        public bool HasAnyTrauma =>
            BleedSeverity > 0 || FractureSeconds > 0f || ConcussionSeconds > 0f || SepsisSeconds > 0f;

        public EntityBehaviorTrauma(Entity entity) : base(entity)
        {
            if (entity?.Api?.Side == EnumAppSide.Server)
            {
                RefreshStatModifiers();
                var hp = entity.GetBehavior<EntityBehaviorHealth>();
                if (hp != null)
                {
                    hp.onDamaged += HandleExternalDamageTrack;
                }
            }
        }

        float HandleExternalDamageTrack(float damage, DamageSource damageSource)
        {
            if (damage > 0.05f && damageSource != null && damageSource.Source != EnumDamageSource.Internal)
            {
                lastExternalDamageMs = entity?.World?.ElapsedMilliseconds ?? lastExternalDamageMs + 1;
            }
            return damage;
        }

        public override string PropertyName() => "fangforgetrauma";

        public override void OnEntityDespawn(EntityDespawnData despawn)
        {
            if (entity?.Api?.Side == EnumAppSide.Server)
            {
                var hp = entity.GetBehavior<EntityBehaviorHealth>();
                if (hp != null) hp.onDamaged -= HandleExternalDamageTrack;
                ItemFieldMedicine.ClearForEntity(entity.EntityId);
            }
            ClearStatModifiers();
            base.OnEntityDespawn(despawn);
        }

        public override void OnEntityDeath(DamageSource damageSourceForDeath)
        {
            if (entity != null) ItemFieldMedicine.ClearForEntity(entity.EntityId);
            ClearAllTrauma(notify: false);
            base.OnEntityDeath(damageSourceForDeath);
        }

        public void ClearStatModifiers()
        {
            if (entity?.Stats == null) return;
            entity.Stats.Remove("walkspeed", TraumaStatKey);
            entity.Stats.Remove("healingeffectivness", TraumaStatKey);
            lastAppliedStatSig = "";
        }

        public void ClearAllTrauma(bool notify = true)
        {
            if (entity?.WatchedAttributes == null) return;
            entity.WatchedAttributes.SetInt(AttrBleedSeverity, 0);
            entity.WatchedAttributes.SetFloat(AttrBleedSec, 0f);
            entity.WatchedAttributes.SetFloat(AttrFractureSec, 0f);
            entity.WatchedAttributes.SetBool(AttrFractureSplinted, false);
            entity.WatchedAttributes.SetFloat(AttrConcussionSec, 0f);
            entity.WatchedAttributes.SetFloat(AttrSepsisSec, 0f);
            entity.WatchedAttributes.SetBool(AttrWoundDirty, false);
            entity.WatchedAttributes.SetFloat(AttrUntreatedSec, 0f);
            MarkAllDirty();
            ClearStatModifiers();
            PublishTraumaEvent("cleared");
            if (notify)
            {
                ((entity as EntityPlayer)?.Player as IServerPlayer)?.SendMessage(
                    0, "[Fang & Forge] All battlefield trauma conditions have cleared cleanly.", EnumChatType.Notification);
            }
        }

        public void OnPlayerStruck(EnumDamageType dmgType, float finalDmg, ArmorMatchupResult matchup, Entity attacker)
        {
            if (entity?.Api?.Side != EnumAppSide.Server || !entity.Alive || finalDmg < 1.5f) return;
            var rand = entity.World.Rand;
            bool isSlashOrPierce = dmgType is EnumDamageType.SlashingAttack or EnumDamageType.PiercingAttack;
            bool isBlunt = dmgType is EnumDamageType.BluntAttack or EnumDamageType.Crushing;

            // Slash/Pierce against flesh/leather drives Bleed
            if (isSlashOrPierce && !matchup.Deflected && finalDmg >= 2.0f)
            {
                float bleedChance = GameMath.Clamp(0.28f * matchup.BleedMultiplier * (finalDmg / 4.0f), 0.08f, 0.92f);
                if (rand.NextDouble() <= bleedChance)
                {
                    int addSev = finalDmg >= 6.5f ? 2 : 1;
                    ApplyBleed(Math.Min(3, BleedSeverity + addSev), 35f + finalDmg * 4f, dirty: true);
                }
            }

            // Blunt / Plate Shock drives Concussion & Fracture
            if (isBlunt && finalDmg >= 2.8f)
            {
                float concChance = GameMath.Clamp(0.24f * matchup.ConcussionMultiplier * (finalDmg / 5.0f), 0.08f, 0.85f);
                if (rand.NextDouble() <= concChance)
                {
                    ApplyConcussion(12f + finalDmg * 1.5f);
                }

                if (finalDmg >= 4.2f)
                {
                    float fracChance = GameMath.Clamp(0.18f * matchup.FractureMultiplier * (finalDmg / 6.0f), 0.06f, 0.75f);
                    if (rand.NextDouble() <= fracChance)
                    {
                        ApplyFracture(120f + finalDmg * 12f);
                    }
                }
            }
        }

        public void ApplyBleed(int severity, float durationSec, bool dirty = true)
        {
            if (entity?.Api?.Side != EnumAppSide.Server || !entity.Alive) return;
            int clamped = GameMath.Clamp(severity, 1, 3);
            int nextSev = Math.Max(BleedSeverity, clamped);
            float nextDur = Math.Max(BleedSeconds, Math.Max(5f, durationSec));
            entity.WatchedAttributes.SetInt(AttrBleedSeverity, nextSev);
            entity.WatchedAttributes.SetFloat(AttrBleedSec, nextDur);
            if (dirty) entity.WatchedAttributes.SetBool(AttrWoundDirty, true);
            MarkAllDirty();
            PublishTraumaEvent("bleed");
            ((entity as EntityPlayer)?.Player as IServerPlayer)?.SendMessage(
                0, $"[Fang & Forge] BLEEDING (Lv {nextSev})! Use a Torn Wrap, Linen Bandage, or Ember Cautery to stem the wound.", EnumChatType.Notification);
        }

        public void ApplyFracture(float durationSec)
        {
            if (entity?.Api?.Side != EnumAppSide.Server || !entity.Alive) return;
            float nextDur = Math.Max(FractureSeconds, Math.Max(15f, durationSec));
            entity.WatchedAttributes.SetFloat(AttrFractureSec, nextDur);
            entity.WatchedAttributes.SetBool(AttrFractureSplinted, false);
            MarkAllDirty();
            RefreshStatModifiers();
            PublishTraumaEvent("fracture");
            ((entity as EntityPlayer)?.Player as IServerPlayer)?.SendMessage(
                0, "[Fang & Forge] LIMB FRACTURE! Movement slowed (-28%) — bind with a Split-Stick Splint to stabilize and recover.", EnumChatType.Notification);
        }

        public void ApplyConcussion(float durationSec)
        {
            if (entity?.Api?.Side != EnumAppSide.Server || !entity.Alive) return;
            float nextDur = Math.Max(ConcussionSeconds, Math.Max(6f, durationSec));
            entity.WatchedAttributes.SetFloat(AttrConcussionSec, nextDur);
            MarkAllDirty();
            PublishTraumaEvent("concussion");
            ((entity as EntityPlayer)?.Player as IServerPlayer)?.SendMessage(
                0, "[Fang & Forge] CONCUSSION! Stamina recovery impaired — clear with Horsetail-Comfrey Stitch Salve or rest.", EnumChatType.Notification);
        }

        public void ApplySepsis(float durationSec)
        {
            if (entity?.Api?.Side != EnumAppSide.Server || !entity.Alive) return;
            float nextDur = Math.Max(SepsisSeconds, Math.Max(20f, durationSec));
            entity.WatchedAttributes.SetFloat(AttrSepsisSec, nextDur);
            entity.WatchedAttributes.SetBool(AttrWoundDirty, true);
            MarkAllDirty();
            RefreshStatModifiers();
            PublishTraumaEvent("sepsis");
            ((entity as EntityPlayer)?.Player as IServerPlayer)?.SendMessage(
                0, "[Fang & Forge] WOUND SEPSIS! Healing impaired (-35%) — disinfect with a Distilled Aqua Vitae Swab!", EnumChatType.Notification);
        }

        public bool TreatBleed(int maxLevelsCleared, bool disinfect, float bonusHeal = 0f)
        {
            if (entity?.Api?.Side != EnumAppSide.Server || !entity.Alive) return false;
            int sev = BleedSeverity;
            var hp = entity.GetBehavior<EntityBehaviorHealth>();
            bool needsHeal = bonusHeal > 0f && hp != null && hp.Health < hp.MaxHealth - 0.01f;
            if (sev <= 0 && !needsHeal) return false;

            int remaining = Math.Max(0, sev - Math.Max(1, maxLevelsCleared));
            entity.WatchedAttributes.SetInt(AttrBleedSeverity, remaining);
            if (remaining == 0)
            {
                entity.WatchedAttributes.SetFloat(AttrBleedSec, 0f);
                entity.WatchedAttributes.SetFloat(AttrUntreatedSec, 0f);
            }
            if (disinfect)
            {
                entity.WatchedAttributes.SetBool(AttrWoundDirty, false);
            }
            if (needsHeal) HealEntity(bonusHeal);
            MarkAllDirty();
            PublishTraumaEvent(remaining == 0 ? "bleed_cleared" : "bleed_reduced");
            return true;
        }

        public bool TreatFractureSplint()
        {
            if (entity?.Api?.Side != EnumAppSide.Server || !entity.Alive) return false;
            if (FractureSeconds <= 0f || FractureSplinted) return false;
            entity.WatchedAttributes.SetBool(AttrFractureSplinted, true);
            MarkAllDirty();
            RefreshStatModifiers();
            PublishTraumaEvent("fracture_splinted");
            return true;
        }

        public bool TreatSepsis()
        {
            if (entity?.Api?.Side != EnumAppSide.Server || !entity.Alive) return false;
            if (SepsisSeconds <= 0f && !WoundDirty) return false;
            entity.WatchedAttributes.SetFloat(AttrSepsisSec, 0f);
            entity.WatchedAttributes.SetBool(AttrWoundDirty, false);
            entity.WatchedAttributes.SetFloat(AttrUntreatedSec, 0f);
            MarkAllDirty();
            RefreshStatModifiers();
            PublishTraumaEvent("sepsis_cleared");
            return true;
        }

        public bool TreatConcussion(float bonusHeal = 0f)
        {
            if (entity?.Api?.Side != EnumAppSide.Server || !entity.Alive) return false;
            bool hadAny = ConcussionSeconds > 0f || FractureSeconds > 0f;
            var hp = entity.GetBehavior<EntityBehaviorHealth>();
            bool needsHeal = bonusHeal > 0f && hp != null && hp.Health < hp.MaxHealth - 0.01f;
            if (!hadAny && !needsHeal) return false;
            entity.WatchedAttributes.SetFloat(AttrConcussionSec, 0f);
            if (FractureSeconds > 0f)
            {
                float reduced = Math.Max(0f, FractureSeconds - 30f);
                entity.WatchedAttributes.SetFloat(AttrFractureSec, reduced);
                if (reduced <= 0f) entity.WatchedAttributes.SetBool(AttrFractureSplinted, false);
            }
            if (needsHeal) HealEntity(bonusHeal);
            MarkAllDirty();
            RefreshStatModifiers();
            PublishTraumaEvent("concussion_cleared");
            return true;
        }

        public bool TreatCautery()
        {
            if (entity?.Api?.Side != EnumAppSide.Server || !entity.Alive) return false;
            if (BleedSeverity <= 0 && !WoundDirty) return false;
            entity.WatchedAttributes.SetInt(AttrBleedSeverity, 0);
            entity.WatchedAttributes.SetFloat(AttrBleedSec, 0f);
            entity.WatchedAttributes.SetBool(AttrWoundDirty, false);
            entity.WatchedAttributes.SetFloat(AttrUntreatedSec, 0f);
            MarkAllDirty();
            // Emergency cautery seals the wound at a sharp 1.5 HP sear cost (non-lethal clamp at 1 HP)
            var hp = entity.GetBehavior<EntityBehaviorHealth>();
            if (hp != null && hp.Health > 2.0f)
            {
                entity.ReceiveDamage(new DamageSource
                {
                    Source = EnumDamageSource.Internal,
                    Type = EnumDamageType.Heat,
                    IgnoreInvFrames = true
                }, 1.5f);
            }
            PublishTraumaEvent("cauterized");
            return true;
        }

        void HealEntity(float amount)
        {
            var hp = entity.GetBehavior<EntityBehaviorHealth>();
            if (hp == null || !entity.Alive) return;
            float eff = SepsisSeconds > 0f ? 0.65f : 1.0f;
            hp.Health = Math.Min(hp.MaxHealth, hp.Health + amount * eff);
        }

        public override void OnGameTick(float dt)
        {
            base.OnGameTick(dt);
            if (entity?.Api?.Side != EnumAppSide.Server || !entity.Alive) return;

            tickAccum += dt;
            if (tickAccum < 1.0f) return;
            float elapsed = tickAccum;
            tickAccum = 0f;

            bool changed = false;

            // 1. Active Bleed tick
            int bSev = BleedSeverity;
            float bSec = BleedSeconds;
            if (bSev > 0)
            {
                bSec = Math.Max(0f, bSec - elapsed);
                entity.WatchedAttributes.SetFloat(AttrBleedSec, bSec);
                changed = true;

                // Untreated dirty bleed progresses toward Sepsis after 45s
                if (WoundDirty)
                {
                    float untreated = entity.WatchedAttributes.GetFloat(AttrUntreatedSec, 0f) + elapsed;
                    entity.WatchedAttributes.SetFloat(AttrUntreatedSec, untreated);
                    if (untreated >= 45f && SepsisSeconds <= 0f)
                    {
                        ApplySepsis(90f);
                    }
                }

                bleedTickAccum += elapsed;
                if (bleedTickAccum >= 3.0f)
                {
                    bleedTickAccum = 0f;
                    float coldMult = 1.0f;
                    var bt = entity.GetBehavior<EntityBehaviorBodyTemperature>();
                    if (bt != null && bt.CurBodyTemperature < 36.2f) coldMult = 1.25f;
                    float bleedDmg = 0.25f * bSev * coldMult;
                    entity.ReceiveDamage(new DamageSource
                    {
                        Source = EnumDamageSource.Internal,
                        Type = EnumDamageType.Injury,
                        IgnoreInvFrames = true
                    }, bleedDmg);

                    // Subtle crimson blood-drip cue
                    var drip = new SimpleParticleProperties(
                        2, 4, ColorUtil.ToRgba(210, 178, 24, 24),
                        entity.Pos.XYZ.Add(-0.2, 0.4, -0.2),
                        entity.Pos.XYZ.Add(0.2, 1.0, 0.2),
                        new Vec3f(-0.15f, -0.2f, -0.15f),
                        new Vec3f(0.15f, 0.1f, 0.15f),
                        0.45f, 0.6f, 0.10f, 0.18f, EnumParticleModel.Quad);
                    entity.World.SpawnParticles(drip);
                }

                if (bSec <= 0f)
                {
                    entity.WatchedAttributes.SetInt(AttrBleedSeverity, 0);
                    PublishTraumaEvent("bleed_expired");
                }
            }

            // 2. Fracture recovery (3x faster when splinted, 6x near warm hearth/firepit!)
            float fSec = FractureSeconds;
            if (fSec > 0f)
            {
                float rate = FractureSplinted ? (IsNearWarmHearth() ? 6.0f : 3.0f) : 1.0f;
                fSec = Math.Max(0f, fSec - elapsed * rate);
                entity.WatchedAttributes.SetFloat(AttrFractureSec, fSec);
                if (fSec <= 0f)
                {
                    entity.WatchedAttributes.SetBool(AttrFractureSplinted, false);
                    PublishTraumaEvent("fracture_healed");
                    ((entity as EntityPlayer)?.Player as IServerPlayer)?.SendMessage(
                        0, "[Fang & Forge] Your fractured limb has fully mended!", EnumChatType.Notification);
                }
                changed = true;
            }

            // 3. Concussion countdown
            float cSec = ConcussionSeconds;
            if (cSec > 0f)
            {
                cSec = Math.Max(0f, cSec - elapsed);
                entity.WatchedAttributes.SetFloat(AttrConcussionSec, cSec);
                changed = true;
            }

            // 4. Sepsis fever drain
            float sSec = SepsisSeconds;
            if (sSec > 0f)
            {
                sSec = Math.Max(0f, sSec - elapsed);
                entity.WatchedAttributes.SetFloat(AttrSepsisSec, sSec);
                changed = true;

                sepsisTickAccum += elapsed;
                if (sepsisTickAccum >= 5.0f)
                {
                    sepsisTickAccum = 0f;
                    var hp = entity.GetBehavior<EntityBehaviorHealth>();
                    if (hp != null && hp.Health > 1.5f)
                    {
                        entity.ReceiveDamage(new DamageSource
                        {
                            Source = EnumDamageSource.Internal,
                            Type = EnumDamageType.Poison,
                            IgnoreInvFrames = true
                        }, 0.20f);
                    }
                }
            }

            if (changed)
            {
                MarkAllDirty();
                RefreshStatModifiers();
            }
        }

        bool IsNearWarmHearth()
        {
            var bt = entity.GetBehavior<EntityBehaviorBodyTemperature>();
            if (bt != null && bt.CurBodyTemperature >= 36.8f) return true;
            var ba = entity.World?.BlockAccessor;
            if (ba == null) return false;
            var center = entity.Pos.AsBlockPos;
            var pos = new BlockPos(center.dimension);
            for (int dx = -4; dx <= 4; dx += 2)
            {
                for (int dy = -1; dy <= 2; dy++)
                {
                    for (int dz = -4; dz <= 4; dz += 2)
                    {
                        pos.Set(center.X + dx, center.Y + dy, center.Z + dz);
                        var blk = ba.GetBlock(pos);
                        string code = blk?.Code?.Path ?? "";
                        if (code.Contains("firepit-lit") || code.Contains("hearthbrick") || code.Contains("hearthrug"))
                            return true;
                    }
                }
            }
            return false;
        }

        void RefreshStatModifiers()
        {
            if (entity?.Stats == null) return;
            bool hasFrac = FractureSeconds > 0f;
            bool splinted = FractureSplinted;
            bool hasSepsis = SepsisSeconds > 0f;
            string sig = $"{hasFrac}:{splinted}:{hasSepsis}";
            if (sig == lastAppliedStatSig) return;
            lastAppliedStatSig = sig;

            if (hasFrac)
            {
                entity.Stats.Set("walkspeed", TraumaStatKey, splinted ? -0.08f : -0.28f, false);
            }
            else
            {
                entity.Stats.Remove("walkspeed", TraumaStatKey);
            }

            if (hasSepsis)
            {
                entity.Stats.Set("healingeffectivness", TraumaStatKey, -0.35f, false);
            }
            else
            {
                entity.Stats.Remove("healingeffectivness", TraumaStatKey);
            }
        }

        void MarkAllDirty()
        {
            entity.WatchedAttributes.MarkPathDirty(AttrBleedSeverity);
            entity.WatchedAttributes.MarkPathDirty(AttrBleedSec);
            entity.WatchedAttributes.MarkPathDirty(AttrFractureSec);
            entity.WatchedAttributes.MarkPathDirty(AttrFractureSplinted);
            entity.WatchedAttributes.MarkPathDirty(AttrConcussionSec);
            entity.WatchedAttributes.MarkPathDirty(AttrSepsisSec);
            entity.WatchedAttributes.MarkPathDirty(AttrWoundDirty);
        }

        void PublishTraumaEvent(string reason)
        {
            if (entity?.Api is not ICoreServerAPI sapi) return;
            var ev = new TreeAttribute();
            ev.SetLong("entityId", entity.EntityId);
            ev.SetString("playerUid", (entity as EntityPlayer)?.PlayerUID ?? "");
            ev.SetString("reason", reason);
            ev.SetInt("bleedSeverity", BleedSeverity);
            ev.SetBool("fractured", FractureSeconds > 0f);
            ev.SetBool("splinted", FractureSplinted);
            ev.SetBool("concussed", ConcussionSeconds > 0f);
            ev.SetBool("septic", SepsisSeconds > 0f);
            sapi.Event.PushEvent("fangforge:trauma-changed", ev);
        }

        public override void GetInfoText(StringBuilder infotext)
        {
            base.GetInfoText(infotext);
            if (!HasAnyTrauma) return;
            var parts = new List<string>();
            if (BleedSeverity > 0) parts.Add($"Bleed Lv{BleedSeverity}");
            if (FractureSeconds > 0f) parts.Add(FractureSplinted ? "Fracture (Splinted)" : "Fracture (Limp)");
            if (ConcussionSeconds > 0f) parts.Add("Concussion");
            if (SepsisSeconds > 0f) parts.Add("Sepsis");
            infotext.AppendLine("Trauma: " + string.Join(" · ", parts));
        }
    }

    /// <summary>
    /// P06 Physical Field Medicine (`fangforge:med-tornwrap`, `med-bandage`, `med-splint`,
    /// `med-aquavitae`, `med-cautery`, `med-salve`):
    ///   - Zero player magic: tactile, timed craft medicine usable on self OR an injured co-op teammate.
    ///   - Cancel-safe: sprinting, fleeing >1.25 blocks, taking external combat/environmental damage,
    ///     ally moving out of reach/disconnecting, or releasing early cancels cleanly and NEVER consumes the item!
    ///   - Internal Bleed/Sepsis ticks do NOT self-interrupt active bandaging/wrapping/tincture treatment.
    /// </summary>
    public sealed class ItemFieldMedicine : Item
    {
        sealed class ActiveTreatmentState
        {
            public Vec3d StartPos;
            public long StartExternalDamageMs;
            public long TargetEntityId;
            public bool Completed;
        }

        static readonly Dictionary<long, ActiveTreatmentState> ActiveUse = new();

        public static void Clear() => ActiveUse.Clear();

        internal static void ClearForEntity(long entityId) => ActiveUse.Remove(entityId);

        string MedKind => Variant != null && Variant.TryGetValue("kind", out var k) ? k : "bandage";

        public float ApplyDurationSec => MedKind.ToLowerInvariant() switch
        {
            "tornwrap" => 3.5f,
            "bandage" => 2.5f,
            "splint" => 3.0f,
            "aquavitae" => 2.0f,
            "cautery" => 1.4f,
            "salve" => 2.4f,
            _ => 2.5f
        };

        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handling)
        {
            if (!firstEvent || slot?.Itemstack == null || byEntity == null) return;
            handling = EnumHandHandling.PreventDefault;

            if (byEntity.World.Side != EnumAppSide.Server) return;
            if (FangForgeSystem.IsVillagerLinkDisabled(byEntity.Api)) return;

            Entity target = ResolveTarget(byEntity, entitySel);
            var trauma = target?.GetBehavior<EntityBehaviorTrauma>();
            var sp = (byEntity as EntityPlayer)?.Player as IServerPlayer;

            if (trauma == null || !CanTreatTarget(trauma, target, MedKind))
            {
                sp?.SendMessage(0, $"[Field Medicine] No matching injury for {slot.Itemstack.GetName()} right now.", EnumChatType.Notification);
                return;
            }

            var selfTrauma = byEntity.GetBehavior<EntityBehaviorTrauma>();
            ActiveUse[byEntity.EntityId] = new ActiveTreatmentState
            {
                StartPos = byEntity.Pos.XYZ.Clone(),
                StartExternalDamageMs = selfTrauma?.LastExternalDamageMs ?? 0L,
                TargetEntityId = target.EntityId,
                Completed = false
            };

            byEntity.World.PlaySoundAt(new AssetLocation("game:sounds/player/poultice"), byEntity, null, true, 10f);
        }

        static bool IsTreatmentInterrupted(EntityAgent byEntity, ActiveTreatmentState st, out Entity target)
        {
            target = null;
            if (byEntity == null || !byEntity.Alive || st == null) return true;

            target = st.TargetEntityId == byEntity.EntityId
                ? byEntity
                : byEntity.World.GetEntityById(st.TargetEntityId);

            // Anti-glitch cancel-safety: sprinting, running away, ally moving/disconnecting/changing dimension,
            // or taking EXTERNAL damage cancels cleanly WITHOUT consuming the item
            // (internal Bleed/Sepsis ticks do NOT self-cancel treatment!).
            bool sprinting = byEntity.Controls?.Sprint == true;
            bool movedTooFar = st.StartPos != null && byEntity.Pos.XYZ.DistanceTo(st.StartPos) > 1.25;
            long curExtDmgMs = byEntity.GetBehavior<EntityBehaviorTrauma>()?.LastExternalDamageMs ?? st.StartExternalDamageMs;
            bool tookExternalHit = curExtDmgMs > st.StartExternalDamageMs;
            bool targetInvalid = target == null || !target.Alive
                || target.Pos.Dimension != byEntity.Pos.Dimension
                || (target.EntityId != byEntity.EntityId && byEntity.Pos.XYZ.DistanceTo(target.Pos.XYZ) > 3.8);

            return sprinting || movedTooFar || tookExternalHit || targetInvalid;
        }

        public override bool OnHeldInteractStep(float secondsUsed, ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel)
        {
            if (byEntity == null || slot?.Itemstack == null) return false;
            if (byEntity.World.Side != EnumAppSide.Server) return secondsUsed < ApplyDurationSec;

            if (!ActiveUse.TryGetValue(byEntity.EntityId, out var st)) return false;

            if (IsTreatmentInterrupted(byEntity, st, out var target))
            {
                ActiveUse.Remove(byEntity.EntityId);
                ((byEntity as EntityPlayer)?.Player as IServerPlayer)?.SendMessage(
                    0, "[Field Medicine] Treatment interrupted — item preserved!", EnumChatType.Notification);
                return false;
            }

            if (secondsUsed >= ApplyDurationSec && !st.Completed)
            {
                st.Completed = true;
                FinishTreatment(byEntity, target, slot);
                ActiveUse.Remove(byEntity.EntityId);
                return false;
            }

            return true;
        }

        public override bool OnHeldInteractCancel(float secondsUsed, ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel, EnumItemUseCancelReason cancelReason)
        {
            if (byEntity != null) ActiveUse.Remove(byEntity.EntityId);
            return true;
        }

        public override void OnHeldInteractStop(float secondsUsed, ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel)
        {
            if (byEntity == null || byEntity.World.Side != EnumAppSide.Server) return;
            if (!ActiveUse.TryGetValue(byEntity.EntityId, out var st)) return;
            ActiveUse.Remove(byEntity.EntityId);

            if (!st.Completed && secondsUsed >= ApplyDurationSec)
            {
                if (IsTreatmentInterrupted(byEntity, st, out var target))
                {
                    ((byEntity as EntityPlayer)?.Player as IServerPlayer)?.SendMessage(
                        0, "[Field Medicine] Treatment interrupted — item preserved!", EnumChatType.Notification);
                    return;
                }
                FinishTreatment(byEntity, target, slot);
            }
            // Released before ApplyDurationSec -> do NOT consume item!
        }

        /// <summary>Server helper used by both timed use completion and automated multiplayer tests.</summary>
        public bool FinishTreatment(EntityAgent user, Entity target, ItemSlot slot)
        {
            if (user == null || target == null || !target.Alive || slot?.Itemstack == null || user.World.Side != EnumAppSide.Server)
                return false;

            var trauma = target.GetBehavior<EntityBehaviorTrauma>();
            if (trauma == null) return false;

            string kind = MedKind.ToLowerInvariant();
            bool applied = kind switch
            {
                "tornwrap" => trauma.TreatBleed(maxLevelsCleared: 2, disinfect: false, bonusHeal: 0.5f),
                "bandage" => trauma.TreatBleed(maxLevelsCleared: 3, disinfect: true, bonusHeal: 1.5f),
                "splint" => trauma.TreatFractureSplint(),
                "aquavitae" => trauma.TreatSepsis(),
                "cautery" => trauma.TreatCautery(),
                "salve" => trauma.TreatConcussion(bonusHeal: 2.5f),
                _ => false
            };

            if (!applied) return false;

            var sp = (user as EntityPlayer)?.Player as IServerPlayer;
            if (sp == null || sp.WorldData?.CurrentGameMode != EnumGameMode.Creative)
            {
                slot.TakeOut(1);
                slot.MarkDirty();
            }

            string sfx = kind == "cautery" ? "game:sounds/effect/extinguish1" : "game:sounds/player/poultice-applied";
            user.World.PlaySoundAt(new AssetLocation(sfx), target, null, true, 14f);

            string summary = kind switch
            {
                "tornwrap" => "Wrapped wound with Primitive Torn Wrap (bleeding stemmed).",
                "bandage" => "Bound wound with Linen Field Bandage (bleeding cleared & disinfected).",
                "splint" => "Stabilized Fracture with Split-Stick Splint (limp reduced, 3x recovery speed).",
                "aquavitae" => "Disinfected wound with Distilled Aqua Vitae (Sepsis cleared).",
                "cautery" => "Seared wound shut with Ember Cautery (emergency bleed sealed!).",
                "salve" => "Applied Horsetail-Comfrey Stitch Salve (Concussion cleared & soothing relief).",
                _ => "Applied field medicine."
            };
            bool treatingAlly = target.EntityId != user.EntityId;
            sp?.SendMessage(0, $"[Field Medicine] {(treatingAlly ? $"Treated {target.GetName()}: " : "")}{summary}", EnumChatType.Notification);
            if (treatingAlly)
            {
                ((target as EntityPlayer)?.Player as IServerPlayer)?.SendMessage(
                    0, $"[Field Medicine] {user.GetName()} treated your injuries: {summary}", EnumChatType.Notification);
            }
            return true;
        }

        static Entity ResolveTarget(EntityAgent byEntity, EntitySelection entitySel)
        {
            if (entitySel?.Entity is EntityPlayer ally && ally.EntityId != byEntity.EntityId
                && ally.Alive && ally.Pos.Dimension == byEntity.Pos.Dimension)
            {
                if (ally.Pos.XYZ.DistanceTo(byEntity.Pos.XYZ) <= 3.2) return ally;
            }
            return byEntity;
        }

        static bool CanTreatTarget(EntityBehaviorTrauma trauma, Entity target, string kind)
        {
            var hp = target.GetBehavior<EntityBehaviorHealth>();
            bool hurt = hp != null && hp.Health < hp.MaxHealth - 0.1f;
            return kind.ToLowerInvariant() switch
            {
                "tornwrap" => trauma.BleedSeverity > 0,
                "bandage" => trauma.BleedSeverity > 0 || hurt,
                "splint" => trauma.FractureSeconds > 0f && !trauma.FractureSplinted,
                "aquavitae" => trauma.SepsisSeconds > 0f || trauma.WoundDirty,
                "cautery" => trauma.BleedSeverity > 0 || trauma.WoundDirty,
                "salve" => trauma.ConcussionSeconds > 0f || trauma.FractureSeconds > 0f || hurt,
                _ => false
            };
        }

        public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {
            base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
            dsc.AppendLine($"Field Medicine (Hold RMB {ApplyDurationSec:0.0}s · cancels safely if hit or sprinting)");
            switch (MedKind.ToLowerInvariant())
            {
                case "tornwrap":
                    dsc.AppendLine("Emergency hand-crafted cloth/fiber wrap: stems Bleed Lv 1-2 anywhere.");
                    break;
                case "bandage":
                    dsc.AppendLine("Linen Tourniquet & Bandage: clears all Bleed, disinfects wound & restores 1.5 HP.");
                    break;
                case "splint":
                    dsc.AppendLine("Split-Stick & Twine Splint: stabilizes Limb Fracture (-28% -> -8% limp, 3x recovery; 6x by hearth).");
                    break;
                case "aquavitae":
                    dsc.AppendLine("Distilled Aqua Vitae Swab: cures Wound Sepsis & sterilizes dirty wounds.");
                    break;
                case "cautery":
                    dsc.AppendLine("Ember-Heated Cautery Blade: rapid 1.4s emergency Bleed seal & sterilization (1.5 HP sear).");
                    break;
                case "salve":
                    dsc.AppendLine("Horsetail-Comfrey Stitch Salve: clears Concussion, eases Fracture & restores 2.5 HP.");
                    break;
            }
            dsc.AppendLine("Aim at an injured teammate to treat them in co-op.");
        }
    }
}
