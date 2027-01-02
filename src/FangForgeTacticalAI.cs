using System;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace FangAndForge
{
    /// <summary>
    /// P06 Tactical Enemy AI — Telegraphed Strike (`fangforgetelegraphstrike`):
    ///   - Guarantees a readable >= 450ms visual + audio windup telegraph (`fangforgeTelegraphUntil`)
    ///     before impact so lethal strikes are always readable and parryable.
    ///   - Cancels cleanly without freezing pathfinding if the creature is parried, spear-braced, or staggered mid-windup.
    /// </summary>
    public sealed class AiTaskTelegraphStrike : AiTaskBase
    {
        public const string AttrTelegraphUntil = "fangforgeTelegraphUntil";

        Entity targetEntity;
        float damage = 4.5f;
        int damageTier = 1;
        EnumDamageType damageType = EnumDamageType.SlashingAttack;
        int windupMs = 520;
        int totalDurationMs = 850;
        float attackRange = 2.6f;
        float minDist = 2.2f;
        float minVerDist = 1.6f;
        string reqEmotion;
        string forbidEmotion;
        string[] onlyForTypes;
        int maxGen = -1;
        float elapsedMs;
        bool damageInflicted;

        public AiTaskTelegraphStrike(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
            : base(entity, taskConfig, aiConfig)
        {
            damage = ResolveFloatByType(entity, taskConfig, "damageByType", "damage", 4.5f);
            damageTier = ResolveIntByType(entity, taskConfig, "damageTierByType", "damageTier", 1);
            windupMs = Math.Max(450, taskConfig["windupMs"].AsInt(520));
            totalDurationMs = Math.Max(windupMs + 260, taskConfig["attackDurationMs"].AsInt(850));
            attackRange = taskConfig["attackRange"].AsFloat(2.6f);
            minDist = taskConfig["minDist"].AsFloat(2.2f);
            minVerDist = taskConfig["minVerDist"].AsFloat(1.6f);
            reqEmotion = taskConfig["whenInEmotionState"].AsString(null);
            forbidEmotion = taskConfig["whenNotInEmotionState"].AsString(null);
            onlyForTypes = taskConfig["onlyForTypes"]?.AsArray<string>();
            maxGen = taskConfig["maxGeneration"].AsInt(-1);

            string dtStr = ResolveStringByType(entity, taskConfig, "damageTypeByType", "damageType", "SlashingAttack");
            if (Enum.TryParse(dtStr, ignoreCase: true, out EnumDamageType parsed))
            {
                damageType = parsed;
            }
        }

        public static bool MatchesVariantFilter(Entity entity, string[] onlyForTypes)
        {
            if (onlyForTypes == null || onlyForTypes.Length == 0) return true;
            string path = entity?.Code?.Path;
            if (string.IsNullOrEmpty(path)) return false;
            for (int i = 0; i < onlyForTypes.Length; i++)
            {
                if (!string.IsNullOrEmpty(onlyForTypes[i]) && Vintagestory.API.Util.WildcardUtil.Match(onlyForTypes[i], path))
                    return true;
            }
            return false;
        }

        public static bool PassesEmotionAndGenGuards(Entity entity, string reqEmotion, string forbidEmotion, int maxGen)
        {
            if (maxGen >= 0 && entity.WatchedAttributes.GetInt("generation", 0) > maxGen) return false;
            if (!string.IsNullOrEmpty(reqEmotion) || !string.IsNullOrEmpty(forbidEmotion))
            {
                var emo = entity.GetBehavior<EntityBehaviorEmotionStates>();
                if (!string.IsNullOrEmpty(reqEmotion) && (emo == null || !emo.IsInEmotionState(reqEmotion))) return false;
                if (!string.IsNullOrEmpty(forbidEmotion) && emo != null && emo.IsInEmotionState(forbidEmotion)) return false;
            }
            return true;
        }

        public static bool HasClearLineOfSight(Entity from, Entity to)
        {
            var ba = from?.World?.BlockAccessor;
            if (ba == null || to == null) return false;
            if (from.Pos.Dimension != to.Pos.Dimension) return false;
            Vec3d start = from.Pos.XYZ.Add(0, Math.Max(0.45, (from.SelectionBox?.Y2 ?? 1.1f) * 0.72), 0);
            Vec3d end = to.Pos.XYZ.Add(0, Math.Max(0.6, (to.SelectionBox?.Y2 ?? 1.7f) * 0.68), 0);
            Vec3d delta = end.SubCopy(start);
            double dist = delta.Length();
            if (dist < 0.35) return true;
            delta.Normalize();

            var pos = new BlockPos(from.Pos.Dimension);
            for (double d = 0.25; d < dist - 0.20; d += 0.22)
            {
                double x = start.X + delta.X * d;
                double y = start.Y + delta.Y * d;
                double z = start.Z + delta.Z * d;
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
                        return false;
                }
            }
            return true;
        }

        static float ResolveFloatByType(Entity entity, JsonObject cfg, string byTypeKey, string fallbackKey, float defVal)
        {
            if (cfg[byTypeKey]?.Exists == true && entity?.Code?.Path != null)
            {
                var map = cfg[byTypeKey].AsObject<System.Collections.Generic.Dictionary<string, float>>();
                if (map != null)
                {
                    foreach (var kv in map)
                    {
                        if (Vintagestory.API.Util.WildcardUtil.Match(kv.Key, entity.Code.Path))
                            return kv.Value;
                    }
                }
            }
            return cfg[fallbackKey].AsFloat(defVal);
        }

        static int ResolveIntByType(Entity entity, JsonObject cfg, string byTypeKey, string fallbackKey, int defVal)
        {
            if (cfg[byTypeKey]?.Exists == true && entity?.Code?.Path != null)
            {
                var map = cfg[byTypeKey].AsObject<System.Collections.Generic.Dictionary<string, int>>();
                if (map != null)
                {
                    foreach (var kv in map)
                    {
                        if (Vintagestory.API.Util.WildcardUtil.Match(kv.Key, entity.Code.Path))
                            return kv.Value;
                    }
                }
            }
            return cfg[fallbackKey].AsInt(defVal);
        }

        static string ResolveStringByType(Entity entity, JsonObject cfg, string byTypeKey, string fallbackKey, string defVal)
        {
            if (cfg[byTypeKey]?.Exists == true && entity?.Code?.Path != null)
            {
                var map = cfg[byTypeKey].AsObject<System.Collections.Generic.Dictionary<string, string>>();
                if (map != null)
                {
                    foreach (var kv in map)
                    {
                        if (Vintagestory.API.Util.WildcardUtil.Match(kv.Key, entity.Code.Path))
                            return kv.Value ?? defVal;
                    }
                }
            }
            return cfg[fallbackKey].AsString(defVal) ?? defVal;
        }

        bool IsCurrentlyStaggered()
        {
            double nowH = entity?.World?.Calendar?.TotalHours ?? 0.0;
            double toppledUntil = entity?.WatchedAttributes?.GetDouble(EntityBehaviorMonsterCombat.AttrToppledUntil, 0.0) ?? 0.0;
            return toppledUntil > nowH && toppledUntil <= nowH + 1.0;
        }

        public override bool ShouldExecute()
        {
            if (entity == null || !entity.Alive || IsCurrentlyStaggered()) return false;
            if (cooldownUntilMs > entity.World.ElapsedMilliseconds) return false;
            if (FangForgeSystem.IsVillagerLinkDisabled(entity.Api)) return false;
            if (!MatchesVariantFilter(entity, onlyForTypes)) return false;
            if (!PassesEmotionAndGenGuards(entity, reqEmotion, forbidEmotion, maxGen)) return false;

            targetEntity = FindNearestHostilePlayer(minDist + 0.6f, minVerDist);
            return targetEntity != null && targetEntity.Alive;
        }

        public override void StartExecute()
        {
            base.StartExecute();
            elapsedMs = 0f;
            damageInflicted = false;

            int effectiveWindup = Math.Max(windupMs, FangForgeCombatManager.GetConfig(entity.Api).TelegraphMinWindupMs);
            EmitTelegraphCue(entity, effectiveWindup);
        }

        public override bool ContinueExecute(float dt)
        {
            if (entity == null || !entity.Alive || targetEntity == null || !targetEntity.Alive) return false;
            if (IsCurrentlyStaggered())
            {
                // Interrupted cleanly by Timed Parry or Spear Brace!
                return false;
            }

            elapsedMs += dt * 1000f;

            // Face target smoothly during windup
            double dx = targetEntity.Pos.X - entity.Pos.X;
            double dz = targetEntity.Pos.Z - entity.Pos.Z;
            if (dx * dx + dz * dz > 1e-4)
            {
                entity.Pos.Yaw = (float)Math.Atan2(dx, dz);
            }

            int effectiveWindup = Math.Max(windupMs, FangForgeCombatManager.GetConfig(entity.Api).TelegraphMinWindupMs);
            int effectiveTotalDuration = Math.Max(totalDurationMs, effectiveWindup + 260);
            if (!damageInflicted && elapsedMs >= effectiveWindup)
            {
                damageInflicted = true;
                ClearTelegraphCue(entity);

                double dist = entity.Pos.XYZ.DistanceTo(targetEntity.Pos.XYZ);
                if (dist <= attackRange + 0.75 && HasClearLineOfSight(entity, targetEntity))
                {
                    targetEntity.ReceiveDamage(new DamageSource
                    {
                        Source = EnumDamageSource.Entity,
                        Type = damageType,
                        SourceEntity = entity,
                        CauseEntity = entity,
                        DamageTier = damageTier,
                        HitPosition = new Vec3d(0, (targetEntity.SelectionBox?.Y2 ?? 1.7f) * 0.55, 0)
                    }, damage);
                }
            }

            return elapsedMs < effectiveTotalDuration;
        }

        public override void FinishExecute(bool cancelled)
        {
            ClearTelegraphCue(entity);
            targetEntity = null;
            base.FinishExecute(cancelled);
        }

        Entity FindNearestHostilePlayer(float maxHorDist, float maxVerDist)
        {
            Entity best = null;
            double bestDistSq = maxHorDist * maxHorDist;
            var players = entity.World.AllOnlinePlayers;
            if (players == null) return null;

            foreach (var pl in players)
            {
                var pe = pl?.Entity;
                if (pe == null || !pe.Alive || pe.Pos.Dimension != entity.Pos.Dimension) continue;
                if (pl.WorldData?.CurrentGameMode is EnumGameMode.Creative or EnumGameMode.Spectator) continue;
                double dy = Math.Abs(pe.Pos.Y - entity.Pos.Y);
                if (dy > maxVerDist) continue;
                double dx = pe.Pos.X - entity.Pos.X;
                double dz = pe.Pos.Z - entity.Pos.Z;
                double d2 = dx * dx + dz * dz;
                if (d2 <= bestDistSq && HasClearLineOfSight(entity, pe))
                {
                    bestDistSq = d2;
                    best = pe;
                }
            }
            return best;
        }

        public static void EmitTelegraphCue(Entity attacker, int windupMs)
        {
            if (attacker?.World == null) return;
            double nowH = attacker.World.Calendar?.TotalHours ?? 0.0;
            double speed = Math.Max(1.0, attacker.World.Calendar?.SpeedOfTime ?? 60.0);
            double untilH = nowH + ((windupMs / 1000.0) * speed) / 3600.0;

            attacker.WatchedAttributes.SetDouble(AttrTelegraphUntil, untilH);
            attacker.WatchedAttributes.MarkPathDirty(AttrTelegraphUntil);

            Vec3d headPos = attacker.Pos.XYZ.Add(0, Math.Max(0.7, (attacker.SelectionBox?.Y2 ?? 1.2f) * 0.85), 0);
            var glint = new SimpleParticleProperties(
                6, 10, ColorUtil.ToRgba(240, 255, 192, 64),
                headPos.AddCopy(-0.25, -0.15, -0.25),
                headPos.AddCopy(0.25, 0.25, 0.25),
                new Vec3f(-0.4f, 0.3f, -0.4f),
                new Vec3f(0.4f, 0.9f, 0.4f),
                Math.Max(0.45f, windupMs / 1000f), 0.0f, 0.16f, 0.28f, EnumParticleModel.Quad);
            glint.VertexFlags = 240;
            attacker.World.SpawnParticles(glint);
        }

        internal static void ClearTelegraphCue(Entity attacker)
        {
            if (attacker?.WatchedAttributes == null) return;
            if (attacker.WatchedAttributes.HasAttribute(AttrTelegraphUntil))
            {
                attacker.WatchedAttributes.SetDouble(AttrTelegraphUntil, 0.0);
                attacker.WatchedAttributes.MarkPathDirty(AttrTelegraphUntil);
            }
        }
    }

    /// <summary>
    /// P06 Tactical Enemy AI — Pack Flanking &amp; Wounded Retreat (`fangforgeflankplayer`):
    ///   - Predators circle toward a player's flank/rear rather than blindly charging head-on into braced spears.
    ///   - Critically wounded living wildlife (&lt;= 22% HP) breaks off and retreats cleanly instead of fighting blindly to 0 HP.
    ///   - Respects `whenInEmotionState`, `whenNotInEmotionState`, and `maxGeneration` so peaceful/domesticated animals
    ///     and saturated predators never flank players inappropriately.
    /// </summary>
    public sealed class AiTaskFlankPlayer : AiTaskBase
    {
        EntityPlayer targetPlayer;
        float moveSpeed = 0.032f;
        float flankRadius = 3.2f;
        float seekingRange = 14f;
        bool retreatWhenWounded = true;
        string reqEmotion;
        string forbidEmotion;
        int maxGen = -1;
        float elapsedSec;
        int flankSide = 1;
        bool navDone;

        public AiTaskFlankPlayer(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
            : base(entity, taskConfig, aiConfig)
        {
            moveSpeed = taskConfig["movespeed"].AsFloat(0.032f);
            flankRadius = taskConfig["flankRadius"].AsFloat(3.2f);
            seekingRange = taskConfig["seekingRange"].AsFloat(14f);
            retreatWhenWounded = taskConfig["retreatWhenWounded"].AsBool(true);
            reqEmotion = taskConfig["whenInEmotionState"].AsString(null);
            forbidEmotion = taskConfig["whenNotInEmotionState"].AsString(null);
            maxGen = taskConfig["maxGeneration"].AsInt(-1);
        }

        bool IsWoundedRetreat()
        {
            if (!retreatWhenWounded) return false;
            bool isMech = entity.Properties?.Attributes?["isMechanical"]?.AsBool(false) ?? false;
            if (isMech) return false;
            var hp = entity.GetBehavior<EntityBehaviorHealth>();
            return hp != null && hp.MaxHealth > 0f && (hp.Health / hp.MaxHealth) <= 0.22f;
        }

        public override bool ShouldExecute()
        {
            if (entity == null || !entity.Alive) return false;
            if (cooldownUntilMs > entity.World.ElapsedMilliseconds) return false;
            if (FangForgeSystem.IsVillagerLinkDisabled(entity.Api)) return false;

            double nowH = entity.World.Calendar?.TotalHours ?? 0.0;
            double toppledUntil = entity.WatchedAttributes.GetDouble(EntityBehaviorMonsterCombat.AttrToppledUntil, 0.0);
            if (toppledUntil > nowH && toppledUntil <= nowH + 1.0) return false;

            targetPlayer = FindTargetPlayer();
            if (targetPlayer == null) return false;

            if (IsWoundedRetreat()) return true;

            if (!AiTaskTelegraphStrike.PassesEmotionAndGenGuards(entity, reqEmotion, forbidEmotion, maxGen)) return false;

            // Flank when player is facing us directly (especially if spear-bracing!) at medium range (2.0..9.5m)
            double dist = entity.Pos.XYZ.DistanceTo(targetPlayer.Pos.XYZ);
            if (dist < 2.0 || dist > 9.5) return false;

            Vec3f pView = targetPlayer.Pos.GetViewVector();
            Vec3d toSelf = entity.Pos.XYZ.SubCopy(targetPlayer.Pos.XYZ);
            toSelf.Y = 0;
            if (toSelf.Length() < 1e-4) return false;
            toSelf.Normalize();
            double facingDot = pView.X * toSelf.X + pView.Z * toSelf.Z;
            bool playerBracing = targetPlayer.WatchedAttributes.GetBool(EntityBehaviorCombatState.AttrBracing, false);
            return facingDot > 0.65 && (playerBracing || rand.NextDouble() < 0.45);
        }

        public override void StartExecute()
        {
            base.StartExecute();
            elapsedSec = 0f;
            navDone = false;
            flankSide = rand.Next(2) == 0 ? 1 : -1;

            if (targetPlayer == null || pathTraverser == null) { navDone = true; return; }

            Vec3d dest;
            if (IsWoundedRetreat())
            {
                Vec3d away = entity.Pos.XYZ.SubCopy(targetPlayer.Pos.XYZ);
                away.Y = 0;
                if (away.Length() < 1e-4) away.Set(1, 0, 0);
                else away.Normalize();
                dest = entity.Pos.XYZ.AddCopy(away.X * 10.0, 0, away.Z * 10.0);
            }
            else
            {
                Vec3f pView = targetPlayer.Pos.GetViewVector();
                Vec3d fwd = new(pView.X, 0, pView.Z);
                if (fwd.Length() < 1e-4) fwd.Set(0, 0, 1);
                else fwd.Normalize();
                Vec3d side = new(-fwd.Z * flankSide, 0, fwd.X * flankSide);
                // Aim for a flanking point 70% to the side and 45% behind the player
                dest = targetPlayer.Pos.XYZ.AddCopy(
                    (side.X * 0.85 - fwd.X * 0.45) * flankRadius,
                    0,
                    (side.Z * 0.85 - fwd.Z * 0.45) * flankRadius);
            }

            pathTraverser.NavigateTo_Async(dest, moveSpeed, 0.8f, () => navDone = true, () => navDone = true, null, 1000, 1);
        }

        public override bool ContinueExecute(float dt)
        {
            elapsedSec += dt;
            if (navDone || elapsedSec >= 3.2f || targetPlayer == null || !targetPlayer.Alive) return false;

            double nowH = entity.World.Calendar?.TotalHours ?? 0.0;
            double toppledUntil = entity.WatchedAttributes.GetDouble(EntityBehaviorMonsterCombat.AttrToppledUntil, 0.0);
            if (toppledUntil > nowH && toppledUntil <= nowH + 1.0) return false;

            return pathTraverser != null && pathTraverser.Active;
        }

        public override void FinishExecute(bool cancelled)
        {
            pathTraverser?.Stop();
            targetPlayer = null;
            base.FinishExecute(cancelled);
        }

        EntityPlayer FindTargetPlayer()
        {
            EntityPlayer best = null;
            double bestD2 = seekingRange * seekingRange;
            var players = entity.World.AllOnlinePlayers;
            if (players == null) return null;
            foreach (var pl in players)
            {
                var pe = pl?.Entity;
                if (pe == null || !pe.Alive || pe.Pos.Dimension != entity.Pos.Dimension) continue;
                if (pl.WorldData?.CurrentGameMode is EnumGameMode.Creative or EnumGameMode.Spectator) continue;
                double d2 = pe.Pos.SquareDistanceTo(entity.Pos);
                if (d2 < bestD2 && AiTaskTelegraphStrike.HasClearLineOfSight(entity, pe))
                {
                    bestD2 = d2;
                    best = pe;
                }
            }
            return best;
        }
    }

    /// <summary>
    /// P06 Tactical Enemy AI — Armored / Clockwork Tactical Guard &amp; Step-Back (`fangforgeshieldguard`):
    ///   - Higher-tier corrupt/nightmare drifters and clockwork sawblade locusts raise a readable defensive guard
    ///     (iron-blue glint) and step back when winded/wounded instead of mindlessly trading into blades.
    ///   - While guarding, Slash/Pierce attacks deflect with sparks (0.35x); Blunt mauls, explosives, or timed-parry
    ///     Counterstrikes shatter the guard cleanly (1.25x + 1.8s stagger)!
    /// </summary>
    public sealed class AiTaskShieldGuard : AiTaskBase
    {
        public const string AttrAiGuarding = "fangforgeAiGuarding";
        public const string AttrAiGuardUntil = "fangforgeAiGuardUntil";

        EntityPlayer targetPlayer;
        float guardDurationSec = 1.8f;
        float minRange = 1.5f;
        float maxRange = 5.5f;
        bool stepBackWhenWinded = true;
        float stepBackSpeed = 0.022f;
        string reqEmotion;
        string forbidEmotion;
        string[] onlyForTypes;
        int maxGen = -1;
        float elapsedSec;
        bool stepBackIssued;

        public AiTaskShieldGuard(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
            : base(entity, taskConfig, aiConfig)
        {
            guardDurationSec = Math.Max(0.8f, taskConfig["guardDurationSec"].AsFloat(1.8f));
            minRange = taskConfig["minRange"].AsFloat(1.5f);
            maxRange = taskConfig["maxRange"].AsFloat(5.5f);
            stepBackWhenWinded = taskConfig["stepBackWhenWinded"].AsBool(true);
            stepBackSpeed = taskConfig["movespeed"].AsFloat(0.022f);
            reqEmotion = taskConfig["whenInEmotionState"].AsString(null);
            forbidEmotion = taskConfig["whenNotInEmotionState"].AsString(null);
            onlyForTypes = taskConfig["onlyForTypes"]?.AsArray<string>();
            maxGen = taskConfig["maxGeneration"].AsInt(-1);
        }

        public static bool IsEntityGuarding(Entity ent)
        {
            if (ent == null || !ent.Alive || ent.WatchedAttributes == null) return false;
            if (!ent.WatchedAttributes.GetBool(AttrAiGuarding, false)) return false;
            double nowH = ent.World?.Calendar?.TotalHours ?? 0.0;
            double untilH = ent.WatchedAttributes.GetDouble(AttrAiGuardUntil, 0.0);
            return untilH > nowH && untilH <= nowH + 1.0;
        }

        public static void SetGuardState(Entity ent, double realSeconds)
        {
            if (ent?.World == null || ent.WatchedAttributes == null) return;
            double nowH = ent.World.Calendar?.TotalHours ?? 0.0;
            double speed = Math.Max(1.0, ent.World.Calendar?.SpeedOfTime ?? 60.0);
            double untilH = nowH + (Math.Max(0.25, realSeconds) * speed) / 3600.0;
            ent.WatchedAttributes.SetBool(AttrAiGuarding, true);
            ent.WatchedAttributes.SetDouble(AttrAiGuardUntil, untilH);
            ent.WatchedAttributes.MarkPathDirty(AttrAiGuarding);
            ent.WatchedAttributes.MarkPathDirty(AttrAiGuardUntil);

            Vec3d glintPos = ent.Pos.XYZ.Add(0, Math.Max(0.6, (ent.SelectionBox?.Y2 ?? 1.1f) * 0.65), 0);
            var glint = new SimpleParticleProperties(
                6, 10, ColorUtil.ToRgba(235, 138, 198, 255),
                glintPos.AddCopy(-0.30, -0.20, -0.30),
                glintPos.AddCopy(0.30, 0.30, 0.30),
                new Vec3f(-0.3f, 0.2f, -0.3f),
                new Vec3f(0.3f, 0.6f, 0.3f),
                Math.Max(0.5f, (float)Math.Min(1.5, realSeconds)), 0.0f, 0.14f, 0.24f, EnumParticleModel.Quad);
            glint.VertexFlags = 230;
            ent.World.SpawnParticles(glint);
        }

        public static void ClearGuardState(Entity ent)
        {
            if (ent?.WatchedAttributes == null) return;
            if (ent.WatchedAttributes.GetBool(AttrAiGuarding, false) || ent.WatchedAttributes.HasAttribute(AttrAiGuardUntil))
            {
                ent.WatchedAttributes.SetBool(AttrAiGuarding, false);
                ent.WatchedAttributes.SetDouble(AttrAiGuardUntil, 0.0);
                ent.WatchedAttributes.MarkPathDirty(AttrAiGuarding);
                ent.WatchedAttributes.MarkPathDirty(AttrAiGuardUntil);
            }
        }

        bool IsCurrentlyStaggered()
        {
            double nowH = entity?.World?.Calendar?.TotalHours ?? 0.0;
            double toppledUntil = entity?.WatchedAttributes?.GetDouble(EntityBehaviorMonsterCombat.AttrToppledUntil, 0.0) ?? 0.0;
            return toppledUntil > nowH && toppledUntil <= nowH + 1.0;
        }

        public override bool ShouldExecute()
        {
            if (entity == null || !entity.Alive || IsCurrentlyStaggered()) return false;
            if (cooldownUntilMs > entity.World.ElapsedMilliseconds) return false;
            if (FangForgeSystem.IsVillagerLinkDisabled(entity.Api)) return false;
            if (!AiTaskTelegraphStrike.MatchesVariantFilter(entity, onlyForTypes)) return false;
            if (!AiTaskTelegraphStrike.PassesEmotionAndGenGuards(entity, reqEmotion, forbidEmotion, maxGen)) return false;

            targetPlayer = FindThreatPlayer();
            if (targetPlayer == null) return false;

            // Favor tactical guard when hurt/winded or when facing an armed player in close range
            var hp = entity.GetBehavior<EntityBehaviorHealth>();
            bool wounded = hp != null && hp.MaxHealth > 0f && (hp.Health / hp.MaxHealth) < 0.72f;
            return wounded || rand.NextDouble() < 0.35;
        }

        public override void StartExecute()
        {
            base.StartExecute();
            elapsedSec = 0f;
            stepBackIssued = false;
            SetGuardState(entity, guardDurationSec);

            if (stepBackWhenWinded && targetPlayer != null && pathTraverser != null)
            {
                var hp = entity.GetBehavior<EntityBehaviorHealth>();
                bool winded = (hp != null && hp.MaxHealth > 0f && (hp.Health / hp.MaxHealth) <= 0.55f)
                              || entity.WatchedAttributes.GetString(EntityBehaviorMonsterCombat.AttrState, "") == "exhausted";
                if (winded)
                {
                    Vec3d away = entity.Pos.XYZ.SubCopy(targetPlayer.Pos.XYZ);
                    away.Y = 0;
                    if (away.Length() > 1e-4)
                    {
                        away.Normalize();
                        Vec3d dest = entity.Pos.XYZ.AddCopy(away.X * 2.6, 0, away.Z * 2.6);
                        pathTraverser.NavigateTo_Async(dest, stepBackSpeed, 0.5f, null, null, null, 400, 1);
                        stepBackIssued = true;
                    }
                }
            }
        }

        public override bool ContinueExecute(float dt)
        {
            elapsedSec += dt;
            if (entity == null || !entity.Alive || targetPlayer == null || !targetPlayer.Alive) return false;
            if (IsCurrentlyStaggered() || !IsEntityGuarding(entity)) return false;

            double dx = targetPlayer.Pos.X - entity.Pos.X;
            double dz = targetPlayer.Pos.Z - entity.Pos.Z;
            if (dx * dx + dz * dz > 1e-4)
            {
                entity.Pos.Yaw = (float)Math.Atan2(dx, dz);
            }

            if (!stepBackIssued)
            {
                entity.Pos.Motion.X *= 0.45;
                entity.Pos.Motion.Z *= 0.45;
            }
            return elapsedSec < guardDurationSec;
        }

        public override void FinishExecute(bool cancelled)
        {
            if (stepBackIssued) pathTraverser?.Stop();
            ClearGuardState(entity);
            targetPlayer = null;
            base.FinishExecute(cancelled);
        }

        EntityPlayer FindThreatPlayer()
        {
            EntityPlayer best = null;
            double bestD2 = maxRange * maxRange;
            double minD2 = minRange * minRange;
            var players = entity.World.AllOnlinePlayers;
            if (players == null) return null;

            foreach (var pl in players)
            {
                var pe = pl?.Entity;
                if (pe == null || !pe.Alive || pe.Pos.Dimension != entity.Pos.Dimension) continue;
                if (pl.WorldData?.CurrentGameMode is EnumGameMode.Creative or EnumGameMode.Spectator) continue;
                if (Math.Abs(pe.Pos.Y - entity.Pos.Y) > 2.2) continue;
                double d2 = pe.Pos.SquareDistanceTo(entity.Pos);
                if (d2 >= minD2 && d2 <= bestD2 && AiTaskTelegraphStrike.HasClearLineOfSight(entity, pe))
                {
                    bestD2 = d2;
                    best = pe;
                }
            }
            return best;
        }
    }
}
