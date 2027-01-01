using System;
using System.Collections.Generic;
using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace FangAndForge
{
    public readonly record struct HarpoonBoltSpec(
        string Tier,
        string Code,
        float PierceDamage,
        float PartBreakMult,
        double MaxLength,
        double PullOutNewtons,
        double LineBreakNewtons,
        double BaseReelPullN,
        bool IsChain);

    public readonly record struct HarpoonGunSpec(
        string Tier,
        double RangeBlocks,
        double WinchPullMult,
        double CooldownSec);

    public enum HarpoonTargetKind
    {
        None = 0,
        ShipHull = 1,
        Creature = 2
    }

    public sealed class ActiveHarpoonTether
    {
        public long ShooterEntityId;
        public string ShooterUid = "";
        public HarpoonTargetKind TargetKind;
        public HarpoonBoltSpec Bolt;
        public double GunWinchMult = 1.0;

        // Anchor (shooter side): either aboard a moving Atlas Core ship, braced on solid ground, or held in hand
        public Guid ShooterBodyId;
        public Vec3d ShooterLocalAnchor;
        public BlockPos ShooterLocalCell;
        public bool IsBracedOnGround;
        public Vec3d GroundAnchorPos;

        // Target side: either another Atlas Core SubGridBody OR a living creature entity
        public Guid TargetBodyId;
        public Vec3d TargetLocalAnchor;
        public long TargetEntityId;
        public Vec3d TargetLocalOffset = new(0, 0.7, 0);

        // Native Atlas Core IRope when Boat<->Boat (v0.3.0-rc.9) OR Boat/Land<->Entity (vs-atlas-core#81)
        public Guid AtlasRopeId;
        public bool UsesNativeAtlasEntityRope;

        // Live physics state
        public double CurrentLength;
        public double MaxLength;
        public double ActiveReelBoostUntilSec;
        public double OverloadSeconds;
        public double PullOutSeconds;
        public double LastTensionN;
        public float LastStrain;
        public double LastParticleTime;
        public double LastTugPacketTime;
        public double CreatedAtSec;
        public double MaxDurationSec = 45.0;
    }

    public sealed class HarpoonFireResult
    {
        public bool Fired;
        public bool Hit;
        public HarpoonTargetKind TargetKind;
        public long TargetEntityId;
        public Guid TargetBodyId;
        public Guid AtlasRopeId;
        public string FailureReason = "";
        public string HitZone = "";
    }

    /// <summary>
    /// Server-authoritative Monster Hunter Harpoon &amp; Mass-Ratio Tug-of-War Manager:
    ///   - Zero player magic: pure torsion/black-powder barbed harpoon launcher with drum winch.
    ///   - Boat &lt;-&gt; Boat (with Atlas Core): creates a live native `IRope` (`RopeTie.Body` &lt;-&gt; `RopeTie.Body`)
    ///     with `DriveRope` winching &amp; `Note = "fangforge:harpoon:..."` compatible with RopeWerks.
    ///   - Boat/Hunter &lt;-&gt; Creature:
    ///       * Uses native `RopeTie.Entity` automatically when `vs-atlas-core#81` is installed.
    ///       * On Atlas Core v0.3.0-rc.9 or standalone: runs Newton's 3rd-Law equal-and-opposite mass-ratio
    ///         tug-of-war (`ISubGridBody.AddForce` on ship + `fangforgeTetherForceX/Y/Z` &amp; bounded impulse
    ///         on creature), so heavy airships reel in smaller flyers while massive Elder dragons physically
    ///         drag lighter boats across the sky until anchored, snapped, or ripped free!
    /// </summary>
    public static class FangForgeHarpoonManager
    {
        public const string AttrTetherForceX = "fangforgeTetherForceX";
        public const string AttrTetherForceY = "fangforgeTetherForceY";
        public const string AttrTetherForceZ = "fangforgeTetherForceZ";
        public const string AttrTetherStrain = "fangforgeTetherStrain";
        public const string AttrTetherAnchorX = "fangforgeTetherAnchorX";
        public const string AttrTetherAnchorY = "fangforgeTetherAnchorY";
        public const string AttrTetherAnchorZ = "fangforgeTetherAnchorZ";
        public const string AttrTetherUntil = "fangforgeTetherUntil";
        public const string AttrTetherShooterId = "fangforgeTetherShooterId";

        const double VsTickRate = 60.0;
        const double ElasticStiffnessNPerBlock = 3600.0;
        const double BracedGroundMassKg = 450.0;
        const double BracedSlipNewtons = 4800.0;
        const double HunterMassKg = 80.0;

        static readonly Dictionary<string, HarpoonBoltSpec> Bolts = new(StringComparer.OrdinalIgnoreCase)
        {
            ["iron"] = new HarpoonBoltSpec("iron", "fangforge:harpoonbolt-iron", 7.5f, 1.45f, 34.0, 6500.0, 14000.0, 3500.0, false),
            ["steel"] = new HarpoonBoltSpec("steel", "fangforge:harpoonbolt-steel", 10.5f, 1.65f, 52.0, 18000.0, 42000.0, 7500.0, true),
            ["explosive"] = new HarpoonBoltSpec("explosive", "fangforge:harpoonbolt-explosive", 11.0f, 2.15f, 44.0, 15000.0, 38000.0, 6800.0, true),
            ["piercing"] = new HarpoonBoltSpec("piercing", "fangforge:harpoonbolt-piercing", 13.0f, 1.85f, 56.0, 26000.0, 64000.0, 10500.0, true),
            ["elder"] = new HarpoonBoltSpec("elder", "fangforge:harpoonbolt-elder", 13.5f, 1.90f, 68.0, 38000.0, 95000.0, 14000.0, true)
        };

        static readonly Dictionary<string, HarpoonGunSpec> Guns = new(StringComparer.OrdinalIgnoreCase)
        {
            ["iron"] = new HarpoonGunSpec("iron", 44.0, 1.00, 1.10),
            ["steel"] = new HarpoonGunSpec("steel", 68.0, 1.65, 0.90)
        };

        static readonly Dictionary<long, ActiveHarpoonTether> ActiveByShooter = new();
        static readonly Dictionary<long, double> CooldownUntilSec = new();
        static ICoreServerAPI sapi;
        static long tickListenerId;

        public static HarpoonBoltSpec GetBoltSpec(string tier) =>
            Bolts.TryGetValue(tier ?? "iron", out var s) ? s : Bolts["iron"];

        public static HarpoonGunSpec GetGunSpec(string tier) =>
            Guns.TryGetValue(tier ?? "iron", out var s) ? s : Guns["iron"];

        public static void Start(ICoreServerAPI api)
        {
            Clear();
            sapi = api;
            if (api == null) return;
            tickListenerId = api.Event.RegisterGameTickListener(OnServerTick, 50);
            api.Event.OnEntityDespawn += OnEntityDespawn;
            api.Event.PlayerDisconnect += OnPlayerDisconnect;
        }

        public static void Clear()
        {
            if (sapi != null)
            {
                if (tickListenerId != 0) sapi.Event.UnregisterGameTickListener(tickListenerId);
                sapi.Event.OnEntityDespawn -= OnEntityDespawn;
                sapi.Event.PlayerDisconnect -= OnPlayerDisconnect;
                foreach (var t in new List<ActiveHarpoonTether>(ActiveByShooter.Values))
                {
                    CleanupTetherResources(t);
                }
            }
            tickListenerId = 0;
            ActiveByShooter.Clear();
            CooldownUntilSec.Clear();
            sapi = null;
        }

        public static bool HasActiveTether(long shooterEntityId) => ActiveByShooter.ContainsKey(shooterEntityId);

        public static ActiveHarpoonTether GetActiveTether(long shooterEntityId) =>
            ActiveByShooter.TryGetValue(shooterEntityId, out var t) ? t : null;

        public static bool IsEntityTethered(Entity entity)
        {
            if (entity == null) return false;
            double nowH = entity.World?.Calendar?.TotalHours ?? 0.0;
            double until = entity.WatchedAttributes.GetDouble(AttrTetherUntil, 0.0);
            return until > nowH;
        }

        public static void ClearEntityTetherAttributes(Entity target)
        {
            if (target == null) return;
            target.WatchedAttributes.SetDouble(AttrTetherForceX, 0.0);
            target.WatchedAttributes.SetDouble(AttrTetherForceY, 0.0);
            target.WatchedAttributes.SetDouble(AttrTetherForceZ, 0.0);
            target.WatchedAttributes.SetFloat(AttrTetherStrain, 0f);
            target.WatchedAttributes.SetDouble(AttrTetherUntil, 0.0);
            target.WatchedAttributes.SetLong(AttrTetherShooterId, 0);
            target.WatchedAttributes.MarkPathDirty(AttrTetherStrain);
            target.WatchedAttributes.MarkPathDirty(AttrTetherUntil);
        }

        static double NowSec() => (sapi?.World?.ElapsedMilliseconds ?? 0L) / 1000.0;

        static double RealSecondsToGameHours(double realSec)
        {
            double speed = Math.Max(1.0, sapi?.World?.Calendar?.SpeedOfTime ?? 60.0);
            return (realSec * speed) / 3600.0;
        }

        static void OnEntityDespawn(Entity entity, EntityDespawnData reason)
        {
            if (entity == null) return;
            if (ActiveByShooter.TryGetValue(entity.EntityId, out var own))
            {
                ActiveByShooter.Remove(entity.EntityId);
                CleanupTetherResources(own);
            }
            var toDrop = new List<long>();
            foreach (var kv in ActiveByShooter)
            {
                if (kv.Value.TargetEntityId == entity.EntityId) toDrop.Add(kv.Key);
            }
            foreach (long sid in toDrop)
            {
                if (ActiveByShooter.TryGetValue(sid, out var t))
                {
                    ActiveByShooter.Remove(sid);
                    CleanupTetherResources(t);
                }
            }
        }

        static void OnPlayerDisconnect(IServerPlayer player)
        {
            var pe = player?.Entity;
            if (pe != null && ActiveByShooter.TryGetValue(pe.EntityId, out var t))
            {
                ActiveByShooter.Remove(pe.EntityId);
                CleanupTetherResources(t);
            }
        }

        static void CleanupTetherResources(ActiveHarpoonTether t)
        {
            if (t == null || sapi == null) return;
            if (t.AtlasRopeId != Guid.Empty)
            {
                FangForgeAtlasBridge.TryRemoveRope(sapi, t.AtlasRopeId);
                t.AtlasRopeId = Guid.Empty;
            }
            if (t.TargetEntityId > 0)
            {
                var target = sapi.World?.GetEntityById(t.TargetEntityId);
                if (target != null) ClearEntityTetherAttributes(target);
            }
        }

        public static bool ReleaseHarpoon(EntityAgent shooter, bool notify = true)
        {
            if (shooter == null) return false;
            if (!ActiveByShooter.TryGetValue(shooter.EntityId, out var t)) return false;
            ActiveByShooter.Remove(shooter.EntityId);
            CleanupTetherResources(t);
            shooter.World?.PlaySoundAt(new AssetLocation("game:sounds/effect/toolbreak"), shooter, null, true, 16f);
            if (notify)
            {
                ((shooter as EntityPlayer)?.Player as IServerPlayer)?.SendMessage(
                    0, "[Fang & Forge] Harpoon tether released.", EnumChatType.Notification);
            }
            return true;
        }

        public static bool TryReelHarpoon(EntityAgent shooter)
        {
            if (shooter == null || sapi == null) return false;
            if (!ActiveByShooter.TryGetValue(shooter.EntityId, out var t)) return false;

            double now = NowSec();
            t.ActiveReelBoostUntilSec = now + 1.5;
            if (t.TargetKind == HarpoonTargetKind.ShipHull)
            {
                t.CurrentLength = Math.Max(4.5, t.CurrentLength - 2.0);
            }
            if (t.AtlasRopeId != Guid.Empty)
            {
                double boostedPull = Math.Min(t.Bolt.BaseReelPullN * t.GunWinchMult * 1.5, t.Bolt.LineBreakNewtons * 0.75);
                FangForgeAtlasBridge.TryDriveRope(sapi, t.AtlasRopeId, t.Bolt.LineBreakNewtons * 0.45, boostedPull, 4.5, 6.0);
            }

            shooter.World?.PlaySoundAt(new AssetLocation("game:sounds/effect/latch"), shooter, null, true, 18f);
            ((shooter as EntityPlayer)?.Player as IServerPlayer)?.SendMessage(
                0, $"[Fang & Forge] Reeling harpoon line ({t.CurrentLength:0.0} m remaining · tension {t.LastTensionN / 9.81:0} kgf)!",
                EnumChatType.Notification);
            return true;
        }

        /// <summary>
        /// Consumes 1 barbed harpoon bolt from the player's inventory (preferring steel/elder/iron or explicit override),
        /// returning its spec. In Creative mode, allows firing without depleting inventory.
        /// </summary>
        public static bool TryConsumeBolt(EntityAgent shooter, bool requireAmmoInSurvival, out HarpoonBoltSpec spec, string preferredTier = null)
        {
            spec = Bolts["iron"];
            var player = (shooter as EntityPlayer)?.Player as IServerPlayer;
            bool isCreative = player?.WorldData?.CurrentGameMode == EnumGameMode.Creative;

            if (player?.InventoryManager != null)
            {
                ItemSlot bestSlot = null;
                HarpoonBoltSpec bestSpec = default;
                int bestPriority = -1;

                foreach (var inv in player.InventoryManager.Inventories.Values)
                {
                    if (inv == null) continue;
                    string cls = inv.ClassName ?? "";
                    if (cls != "hotbar" && cls != "backpack") continue;
                    foreach (var slot in inv)
                    {
                        var st = slot?.Itemstack;
                        if (st?.Collectible?.Code == null || st.StackSize <= 0) continue;
                        if (st.Collectible.Code.Domain != "fangforge") continue;
                        string path = st.Collectible.Code.Path ?? "";
                        if (!path.StartsWith("harpoonbolt-", StringComparison.OrdinalIgnoreCase)) continue;
                        string tier = path.Substring("harpoonbolt-".Length);
                        if (!Bolts.TryGetValue(tier, out var bs)) continue;
                        if (!string.IsNullOrEmpty(preferredTier) && !string.Equals(tier, preferredTier, StringComparison.OrdinalIgnoreCase))
                            continue;

                        int prio = tier switch { "elder" => 5, "piercing" => 4, "explosive" => 3, "steel" => 2, _ => 1 };
                        if (prio > bestPriority)
                        {
                            bestPriority = prio;
                            bestSlot = slot;
                            bestSpec = bs;
                        }
                    }
                }

                if (bestSlot != null)
                {
                    spec = bestSpec;
                    if (!isCreative)
                    {
                        bestSlot.TakeOut(1);
                        bestSlot.MarkDirty();
                    }
                    return true;
                }
            }

            if (isCreative || !requireAmmoInSurvival)
            {
                spec = GetBoltSpec(preferredTier ?? "iron");
                return true;
            }

            return false;
        }

        /// <summary>
        /// Fires a mechanical harpoon bolt along the shooter's aim ray (or an explicit aim direction for testing).
        /// Resolves solid terrain occlusion, moving Atlas Core SubGridBody ships, and wild living creatures.
        /// </summary>
        public static HarpoonFireResult TryFireHarpoon(
            EntityAgent shooter,
            ItemStack gunStack,
            ItemSlot gunSlot,
            Vec3d overrideOrigin = null,
            Vec3d overrideDir = null,
            bool requireAmmoInSurvival = true,
            string preferredBoltTier = null)
        {
            var res = new HarpoonFireResult();
            if (shooter == null || shooter.World?.Side != EnumAppSide.Server || sapi == null)
            {
                res.FailureReason = "server-only";
                return res;
            }

            double now = NowSec();
            if (CooldownUntilSec.TryGetValue(shooter.EntityId, out double cd) && now < cd)
            {
                res.FailureReason = "cooldown";
                return res;
            }

            string gunTier = "iron";
            if (gunStack?.Collectible?.Variant != null && gunStack.Collectible.Variant.TryGetValue("tier", out var vt))
                gunTier = vt;
            var gunSpec = GetGunSpec(gunTier);
            int rank = CollectibleBehaviorFangWeapon.GetRank(gunStack);
            double rankWinchMult = gunSpec.WinchPullMult * (1.0 + (rank - 1) * 0.16);
            float rankDmgMult = 1.0f + (rank - 1) * 0.14f;

            if (!TryConsumeBolt(shooter, requireAmmoInSurvival, out var bolt, preferredBoltTier))
            {
                res.FailureReason = "no-ammo";
                ((shooter as EntityPlayer)?.Player as IServerPlayer)?.SendMessage(
                    0, "[Fang & Forge] Out of harpoon bolts! Craft Iron, Steel, or Elder Barbed Harpoons.", EnumChatType.Notification);
                return res;
            }

            // Release any prior tether owned by this shooter cleanly before firing a new line
            ReleaseHarpoon(shooter, notify: false);

            res.Fired = true;
            CooldownUntilSec[shooter.EntityId] = now + gunSpec.CooldownSec;
            bool isCreative = ((shooter as EntityPlayer)?.Player as IServerPlayer)?.WorldData?.CurrentGameMode == EnumGameMode.Creative;
            if (!isCreative && gunSlot?.Itemstack != null)
            {
                gunSlot.Itemstack.Collectible.DamageItem(shooter.World, shooter, gunSlot, 1);
                gunSlot.MarkDirty();
            }

            Vec3d eye = overrideOrigin?.Clone() ?? shooter.Pos.XYZ.Add(shooter.LocalEyePos);
            Vec3d dir;
            if (overrideDir != null && overrideDir.Length() > 1e-5)
            {
                dir = overrideDir.Clone().Normalize();
            }
            else
            {
                // Use VS's canonical EntityPos.GetViewVector() (VS Pitch=PI is level; manual sin/cos would invert 180 deg!)
                Vec3f view = shooter.Pos.GetViewVector();
                dir = new Vec3d(view.X, view.Y, view.Z);
                if (!double.IsFinite(dir.X) || !double.IsFinite(dir.Y) || !double.IsFinite(dir.Z) || dir.Length() < 1e-5)
                    dir.Set(0, 0, 1);
                else
                    dir.Normalize();
            }

            double maxRange = Math.Min(gunSpec.RangeBlocks, bolt.MaxLength);

            // Launch sound & muzzle smoke/spark burst (zero magic — mechanical/black-powder kick!)
            shooter.World.PlaySoundAt(new AssetLocation("game:sounds/bow-release"), shooter, null, true, 24f);
            SpawnMuzzleBurst(shooter.World, eye.AddCopy(dir.X * 0.6, dir.Y * 0.6, dir.Z * 0.6), dir);

            // 1. Check solid terrain wall distance so bolts never tunnel through hills/walls
            double maxClearDist = ComputeTerrainClearDistance(shooter.World, eye, dir, maxRange, shooter.Pos.Dimension);

            // 2. Check shooter's current Atlas Core boat (supports both AI carriers and EntityPlayer via WhereAboard!)
            FangForgeAtlasBridge.TryGetAboardBody(shooter, out object shooterBody, out Guid shooterBodyId, out _, out Vec3d shooterDeckLocal);

            // 3. Check Atlas Core moving ship/airship hulls
            bool hitShip = false;
            object hitShipBody = null;
            Guid hitShipId = Guid.Empty;
            BlockPos hitShipLocalCell = null;
            Vec3d hitShipWorldPos = null;
            double hitShipDist = double.MaxValue;

            if (FangForgeAtlasBridge.TryRaycastSubGrids(sapi, eye, dir, maxClearDist,
                out var sb, out var sbId, out var sbCell, out var sbWorld, out double sbDist))
            {
                if (sbId != shooterBodyId && sbDist <= maxClearDist)
                {
                    hitShip = true;
                    hitShipBody = sb;
                    hitShipId = sbId;
                    hitShipLocalCell = sbCell;
                    hitShipWorldPos = sbWorld;
                    hitShipDist = sbDist;
                }
            }

            // 4. Check wild living entities along the ray (bounding-box / capsule sweep)
            Entity hitEntity = null;
            Vec3d hitEntityWorldPos = null;
            double hitEntityDist = double.MaxValue;
            string refusedReason = "";

            Vec3d mid = eye.AddCopy(dir.X * (maxClearDist * 0.5), dir.Y * (maxClearDist * 0.5), dir.Z * (maxClearDist * 0.5));
            float searchRad = (float)(maxClearDist * 0.55 + 6.0);
            var candidates = shooter.World.GetEntitiesAround(mid, searchRad, searchRad, e =>
                e != null && e.Alive && e.EntityId != shooter.EntityId && e is not EntityPlayer);

            foreach (var cand in candidates)
            {
                if (!RayIntersectsEntity(eye, dir, maxClearDist, cand, out double d, out Vec3d worldHit)) continue;
                if (d >= hitEntityDist) continue;

                if (IsProtectedEntity(cand))
                {
                    refusedReason = "protected-target";
                    continue;
                }

                hitEntity = cand;
                hitEntityDist = d;
                hitEntityWorldPos = worldHit;
            }

            // 5. Pick closest valid hit (entity vs. ship hull)
            if (hitEntity != null && hitEntityDist <= hitShipDist)
            {
                return AttachToCreature(shooter, gunStack, bolt, rankWinchMult, rankDmgMult,
                    shooterBody, shooterBodyId, shooterDeckLocal, eye, hitEntity, hitEntityWorldPos, hitEntityDist, res);
            }

            if (hitShip && hitShipBody != null)
            {
                return AttachToShip(shooter, bolt, rankWinchMult,
                    shooterBody, shooterBodyId, shooterDeckLocal, eye, hitShipBody, hitShipId, hitShipLocalCell, hitShipWorldPos, hitShipDist, res);
            }

            res.FailureReason = string.IsNullOrEmpty(refusedReason) ? "miss" : refusedReason;
            if (refusedReason == "protected-target")
            {
                ((shooter as EntityPlayer)?.Player as IServerPlayer)?.SendMessage(
                    0, "[Fang & Forge] Harpoon deflected — cannot harpoon bonded companions or friendly villagers.", EnumChatType.Notification);
            }
            return res;
        }

        static bool IsProtectedEntity(Entity target)
        {
            if (target == null) return true;
            var harvest = target.GetBehavior<EntityBehaviorCrownHarvest>();
            if (harvest != null && harvest.IsBondedAnimal()) return true;
            if (target.WatchedAttributes.GetBool("aetherTamed", false) ||
                !string.IsNullOrEmpty(target.WatchedAttributes.GetString("aetherOwnerUid", "")))
                return true;
            string domain = target.Code?.Domain ?? "";
            if (string.Equals(domain, "kinandcraft", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(domain, "villagersample", StringComparison.OrdinalIgnoreCase))
                return true;
            string code = target.Code?.ToString()?.ToLowerInvariant() ?? "";
            if (code.Contains("trader") || code.Contains("villager") || code.Contains("resident") ||
                code.Contains("kinandcraft") || code.Contains("hacked") || code.Contains("tamed") || code.Contains("tamewolf")) return true;
            return false;
        }

        static HarpoonFireResult AttachToShip(
            EntityAgent shooter,
            HarpoonBoltSpec bolt,
            double rankWinchMult,
            object shooterBody,
            Guid shooterBodyId,
            Vec3d shooterDeckLocal,
            Vec3d eye,
            object hitShipBody,
            Guid hitShipId,
            BlockPos hitShipCell,
            Vec3d hitShipWorldPos,
            double hitDist,
            HarpoonFireResult res)
        {
            var player = (shooter as EntityPlayer)?.Player as IServerPlayer;
            string uid = player?.PlayerUID ?? shooter.EntityId.ToString();
            Vec3d targetLocal = FangForgeAtlasBridge.BodyWorldToLocal(hitShipBody, hitShipWorldPos) ?? new Vec3d();

            Vec3d shooterLocalAnchor = null;
            BlockPos shooterLocalCell = null;
            Vec3d worldFallbackPos = null;
            BlockPos worldFallbackCell = null;
            bool bracedOnGround = false;

            if (shooterBody != null && shooterBodyId != Guid.Empty)
            {
                Vec3d deckWorld = shooter.Pos.XYZ.Add(0, 0.35, 0);
                shooterLocalAnchor = shooterDeckLocal?.Clone() ?? FangForgeAtlasBridge.BodyWorldToLocal(shooterBody, deckWorld) ?? new Vec3d();
                // Leave cell null so standing above slabs/decks never triggers Atlas Core's air-cell check!
                shooterLocalCell = null;
            }
            else if (shooter.OnGround)
            {
                bracedOnGround = true;
                worldFallbackPos = shooter.Pos.XYZ.Add(0, 0.25, 0);
                var under = new BlockPos(
                    (int)Math.Floor(shooter.Pos.X),
                    (int)Math.Floor(shooter.Pos.Y - 0.25),
                    (int)Math.Floor(shooter.Pos.Z), shooter.Pos.Dimension);
                var blk = shooter.World.BlockAccessor.GetBlock(under, BlockLayersAccess.Solid);
                worldFallbackCell = (blk != null && blk.Id != 0) ? under : null;
            }

            Vec3d anchorEndWorld = shooterBody != null && shooterBodyId != Guid.Empty
                ? (FangForgeAtlasBridge.BodyLocalToWorld(shooterBody, shooterLocalAnchor) ?? shooter.Pos.XYZ.Add(0, 0.35, 0))
                : (worldFallbackPos ?? eye);
            double actualSpan = anchorEndWorld.DistanceTo(hitShipWorldPos);
            double ropeInitialLen = Math.Clamp(Math.Max(hitDist, actualSpan) + 0.5, 2.0, bolt.MaxLength);

            string note = $"fangforge:harpoon:{uid}:{bolt.Tier}:{(int)bolt.PullOutNewtons}";
            double winchPull = bolt.BaseReelPullN * rankWinchMult;

            bool madeRope = FangForgeAtlasBridge.TryCreateShipHarpoonRope(
                sapi,
                hitShipId, targetLocal, hitShipCell,
                shooterBodyId, shooterLocalAnchor, shooterLocalCell,
                worldFallbackPos, worldFallbackCell,
                shooter.EntityId,
                bolt.Code,
                ropeInitialLen,
                bolt.MaxLength,
                bolt.LineBreakNewtons,
                bolt.LineBreakNewtons * 0.45,
                winchPull,
                bolt.IsChain,
                note,
                out Guid ropeId);

            if (!madeRope)
            {
                res.FailureReason = "atlas-rope-failed";
                return res;
            }

            var tether = new ActiveHarpoonTether
            {
                ShooterEntityId = shooter.EntityId,
                ShooterUid = uid,
                TargetKind = HarpoonTargetKind.ShipHull,
                Bolt = bolt,
                GunWinchMult = rankWinchMult,
                ShooterBodyId = shooterBodyId,
                ShooterLocalAnchor = shooterLocalAnchor,
                ShooterLocalCell = shooterLocalCell,
                IsBracedOnGround = bracedOnGround,
                GroundAnchorPos = worldFallbackPos,
                TargetBodyId = hitShipId,
                TargetLocalAnchor = targetLocal,
                AtlasRopeId = ropeId,
                CurrentLength = Math.Max(2.0, hitDist + 0.5),
                MaxLength = bolt.MaxLength,
                CreatedAtSec = NowSec()
            };
            ActiveByShooter[shooter.EntityId] = tether;

            shooter.World.PlaySoundAt(new AssetLocation("fangforge:sounds/combat/part-break"), hitShipWorldPos.X, hitShipWorldPos.Y, hitShipWorldPos.Z, null, true, 26f);
            SpawnImpactBurst(shooter.World, hitShipWorldPos, isMetal: true);
            SpawnTetherLineParticles(shooter.World, eye, hitShipWorldPos, bolt.IsChain, 0.25f);

            player?.SendMessage(0,
                $"[Fang & Forge] Harpoon anchored to vessel hull ({hitDist:0.0} m)! Right-click to reel in, Shift+Right-click to release, or grab the rope to swing/board.",
                EnumChatType.Notification);

            res.Hit = true;
            res.TargetKind = HarpoonTargetKind.ShipHull;
            res.TargetBodyId = hitShipId;
            res.AtlasRopeId = ropeId;
            return res;
        }

        static HarpoonFireResult AttachToCreature(
            EntityAgent shooter,
            ItemStack gunStack,
            HarpoonBoltSpec bolt,
            double rankWinchMult,
            float rankDmgMult,
            object shooterBody,
            Guid shooterBodyId,
            Vec3d shooterDeckLocal,
            Vec3d eye,
            Entity target,
            Vec3d worldHitPos,
            double hitDist,
            HarpoonFireResult res)
        {
            var player = (shooter as EntityPlayer)?.Player as IServerPlayer;
            string uid = player?.PlayerUID ?? shooter.EntityId.ToString();

            Vec3d relHit = worldHitPos.SubCopy(target.Pos.XYZ);
            var dmgSrc = new DamageSource
            {
                Source = EnumDamageSource.Player,
                Type = EnumDamageType.PiercingAttack,
                SourceEntity = shooter,
                CauseEntity = shooter,
                HitPosition = relHit
            };

            float totalDmg = bolt.PierceDamage * rankDmgMult;
            target.ReceiveDamage(dmgSrc, totalDmg);

            var combat = target.GetBehavior<EntityBehaviorMonsterCombat>();
            string zone = combat?.ResolveHitZone(dmgSrc, shooter) ?? "core";
            if (combat != null)
            {
                combat.ApplyHarpoonImpact(totalDmg * (bolt.PartBreakMult - 1.0f), zone, player);
            }

            // FF-SPEC-14: Explosive Blast-Cap Bolt triggers a localized armor-cracking micro-charge on impact!
            if (string.Equals(bolt.Tier, "explosive", StringComparison.OrdinalIgnoreCase) && target.Alive)
            {
                target.ReceiveDamage(new DamageSource
                {
                    Source = EnumDamageSource.Explosion,
                    Type = EnumDamageType.Crushing,
                    SourceEntity = shooter,
                    CauseEntity = shooter,
                    IgnoreInvFrames = true,
                    HitPosition = relHit
                }, 9.5f * rankDmgMult);
                combat?.ApplyOrdnanceStagger(2.4);
                shooter.World.PlaySoundAt(new AssetLocation("game:sounds/effect/mediumexplosion"), worldHitPos.X, worldHitPos.Y, worldHitPos.Z, null, true, 26f);
            }

            // If the impact killed the creature outright, don't leave a dangling tether
            if (!target.Alive)
            {
                SpawnImpactBurst(shooter.World, worldHitPos, isMetal: false);
                res.Hit = true;
                res.TargetKind = HarpoonTargetKind.Creature;
                res.TargetEntityId = target.EntityId;
                res.HitZone = zone;
                return res;
            }

            // Determine anchor side (moving Atlas Core ship deck, ground stake when sneaking on land, or hunter hand)
            Vec3d shooterLocalAnchor = null;
            BlockPos shooterLocalCell = null;
            bool bracedOnGround = false;
            Vec3d groundAnchor = null;
            BlockPos groundCell = null;

            if (shooterBody != null && shooterBodyId != Guid.Empty)
            {
                Vec3d deckWorld = shooter.Pos.XYZ.Add(0, 0.35, 0);
                shooterLocalAnchor = shooterDeckLocal?.Clone() ?? FangForgeAtlasBridge.BodyWorldToLocal(shooterBody, deckWorld) ?? new Vec3d();
                shooterLocalCell = null;
            }
            else if (shooter.OnGround && (shooter.Controls?.Sneak == true || shooter.Controls?.ShiftKey == true))
            {
                bracedOnGround = true;
                groundAnchor = shooter.Pos.XYZ.Add(0, 0.25, 0);
                var under = new BlockPos(
                    (int)Math.Floor(shooter.Pos.X),
                    (int)Math.Floor(shooter.Pos.Y - 0.25),
                    (int)Math.Floor(shooter.Pos.Z), shooter.Pos.Dimension);
                var blk = shooter.World.BlockAccessor.GetBlock(under, BlockLayersAccess.Solid);
                groundCell = (blk != null && blk.Id != 0) ? under : null;
            }

            // Forward-compatible: use native Atlas Core `RopeTie.Entity` automatically once vs-atlas-core#81 lands!
            Guid nativeRopeId = Guid.Empty;
            bool usesNativeEntityRope = false;
            string note = $"fangforge:harpoon:{uid}:{bolt.Tier}:{(int)bolt.PullOutNewtons}";
            if (FangForgeAtlasBridge.SupportsNativeEntityRope(sapi))
            {
                usesNativeEntityRope = FangForgeAtlasBridge.TryCreateNativeEntityHarpoonRope(
                    sapi,
                    target.EntityId, relHit, bolt.PullOutNewtons,
                    shooterBodyId, shooterLocalAnchor, shooterLocalCell,
                    groundAnchor, groundCell,
                    shooter.EntityId,
                    bolt.Code,
                    Math.Max(2.0, hitDist + 0.5),
                    bolt.MaxLength,
                    bolt.LineBreakNewtons,
                    bolt.LineBreakNewtons * 0.45,
                    bolt.BaseReelPullN * rankWinchMult,
                    bolt.IsChain,
                    note,
                    out nativeRopeId);
            }

            var tether = new ActiveHarpoonTether
            {
                ShooterEntityId = shooter.EntityId,
                ShooterUid = uid,
                TargetKind = HarpoonTargetKind.Creature,
                Bolt = bolt,
                GunWinchMult = rankWinchMult,
                ShooterBodyId = shooterBodyId,
                ShooterLocalAnchor = shooterLocalAnchor,
                ShooterLocalCell = shooterLocalCell,
                IsBracedOnGround = bracedOnGround,
                GroundAnchorPos = groundAnchor,
                TargetEntityId = target.EntityId,
                TargetLocalOffset = new Vec3d(
                    GameMath.Clamp(relHit.X, -2.5, 2.5),
                    GameMath.Clamp(relHit.Y, 0.2, Math.Max(1.0, (target.SelectionBox?.Y2 ?? 1.4f))),
                    GameMath.Clamp(relHit.Z, -2.5, 2.5)),
                AtlasRopeId = nativeRopeId,
                UsesNativeAtlasEntityRope = usesNativeEntityRope,
                CurrentLength = Math.Max(3.0, hitDist + 0.5),
                MaxLength = bolt.MaxLength,
                CreatedAtSec = NowSec()
            };
            ActiveByShooter[shooter.EntityId] = tether;

            // Mark immediately tethered so Aetherkin & aerial strike bonus react on frame 1!
            double nowH = sapi.World.Calendar?.TotalHours ?? 0.0;
            target.WatchedAttributes.SetDouble(AttrTetherUntil, nowH + RealSecondsToGameHours(2.0));
            target.WatchedAttributes.SetLong(AttrTetherShooterId, shooter.EntityId);
            target.WatchedAttributes.MarkPathDirty(AttrTetherUntil);

            shooter.World.PlaySoundAt(new AssetLocation("fangforge:sounds/combat/part-break"), target, null, true, 24f);
            SpawnImpactBurst(shooter.World, worldHitPos, isMetal: false);
            SpawnTetherLineParticles(shooter.World, eye, worldHitPos, bolt.IsChain, 0.30f);

            double targetMass = FangForgeAtlasBridge.EstimateEntityMassKg(target);
            double anchorMass = shooterBody != null ? FangForgeAtlasBridge.GetBodyMassKg(shooterBody) : (bracedOnGround ? BracedGroundMassKg : HunterMassKg);
            string balanceHint = targetMass > anchorMass * 1.15
                ? $"WARNING: {target.GetName()} ({targetMass:0} kg) outweighs your anchor ({anchorMass:0} kg) — brace or it will drag you!"
                : $"Tether locked onto {target.GetName()} ({targetMass:0} kg vs {anchorMass:0} kg anchor) — Right-click to reel, Shift+Right-click to release!";
            player?.SendMessage(0, $"[Fang & Forge] Harpoon struck {zone.ToUpperInvariant()}! {balanceHint}", EnumChatType.Notification);

            res.Hit = true;
            res.TargetKind = HarpoonTargetKind.Creature;
            res.TargetEntityId = target.EntityId;
            res.AtlasRopeId = nativeRopeId;
            res.HitZone = zone;
            return res;
        }

        static void OnServerTick(float dt)
        {
            if (sapi == null || ActiveByShooter.Count == 0) return;
            double now = NowSec();
            double stepDt = Math.Clamp(dt, 0.01, 0.12);
            var expired = new List<long>();

            foreach (var kv in ActiveByShooter)
            {
                var t = kv.Value;
                if (now - t.CreatedAtSec > t.MaxDurationSec)
                {
                    expired.Add(kv.Key);
                    continue;
                }

                var shooter = sapi.World.GetEntityById(t.ShooterEntityId) as EntityAgent;
                if (shooter == null || !shooter.Alive)
                {
                    expired.Add(kv.Key);
                    continue;
                }

                if (t.TargetKind == HarpoonTargetKind.ShipHull)
                {
                    if (!TickShipTether(t, shooter, now)) expired.Add(kv.Key);
                }
                else if (t.TargetKind == HarpoonTargetKind.Creature)
                {
                    if (!TickCreatureTether(t, shooter, stepDt, now)) expired.Add(kv.Key);
                }
            }

            foreach (long sid in expired)
            {
                if (ActiveByShooter.TryGetValue(sid, out var t))
                {
                    ActiveByShooter.Remove(sid);
                    CleanupTetherResources(t);
                }
            }
        }

        static bool TickShipTether(ActiveHarpoonTether t, EntityAgent shooter, double now)
        {
            if (t.AtlasRopeId == Guid.Empty) return false;
            if (!FangForgeAtlasBridge.TryGetRopeState(sapi, t.AtlasRopeId, out double len, out double tension, out double strain))
            {
                ((shooter as EntityPlayer)?.Player as IServerPlayer)?.SendMessage(
                    0, "[Fang & Forge] Vessel harpoon line snapped or came loose!", EnumChatType.Notification);
                return false;
            }
            t.CurrentLength = len;
            t.LastTensionN = tension;
            t.LastStrain = (float)strain;

            if (now > t.ActiveReelBoostUntilSec && t.ActiveReelBoostUntilSec > 0)
            {
                t.ActiveReelBoostUntilSec = 0;
                double basePull = t.Bolt.BaseReelPullN * t.GunWinchMult;
                FangForgeAtlasBridge.TryDriveRope(sapi, t.AtlasRopeId, t.Bolt.LineBreakNewtons * 0.45, basePull, 2.8, 8.0);
            }
            return true;
        }

        static bool TickCreatureTether(ActiveHarpoonTether t, EntityAgent shooter, double dt, double now)
        {
            var target = sapi.World.GetEntityById(t.TargetEntityId);
            if (target == null || !target.Alive || target.Pos.Dimension != shooter.Pos.Dimension) return false;

            // Keep tether heartbeat fresh so Aetherkin & combat bonuses know the line is live
            double nowH = sapi.World.Calendar?.TotalHours ?? 0.0;
            target.WatchedAttributes.SetDouble(AttrTetherUntil, nowH + RealSecondsToGameHours(1.5));

            // If Atlas Core #81 native RopeTie.Entity owns the physics, just monitor its life/strain!
            if (t.UsesNativeAtlasEntityRope && t.AtlasRopeId != Guid.Empty)
            {
                if (!FangForgeAtlasBridge.TryGetRopeState(sapi, t.AtlasRopeId, out double len, out double tension, out double strain))
                {
                    ((shooter as EntityPlayer)?.Player as IServerPlayer)?.SendMessage(
                        0, $"[Fang & Forge] Harpoon tore loose from {target.GetName()}!", EnumChatType.Notification);
                    return false;
                }
                t.CurrentLength = len;
                t.LastTensionN = tension;
                t.LastStrain = (float)strain;
                target.WatchedAttributes.SetFloat(AttrTetherStrain, (float)Math.Clamp(strain, 0.0, 1.0));
                if (now > t.ActiveReelBoostUntilSec && t.ActiveReelBoostUntilSec > 0)
                {
                    t.ActiveReelBoostUntilSec = 0;
                    double basePull = Math.Min(t.Bolt.BaseReelPullN * t.GunWinchMult, t.Bolt.LineBreakNewtons * 0.70);
                    FangForgeAtlasBridge.TryDriveRope(sapi, t.AtlasRopeId, t.Bolt.LineBreakNewtons * 0.45, basePull, 3.2, 12.0);
                }
                return true;
            }

            // === Newton's 3rd-Law Mass-Ratio Tug-of-War Solver (Atlas Core v0.3.0-rc.9 & Standalone) ===
            object shooterBody = t.ShooterBodyId != Guid.Empty ? FangForgeAtlasBridge.GetBodyById(sapi, t.ShooterBodyId) : null;
            Vec3d anchorPos;
            double anchorMassKg;
            bool anchorImmovable = false;

            if (shooterBody != null && t.ShooterLocalAnchor != null)
            {
                anchorPos = FangForgeAtlasBridge.BodyLocalToWorld(shooterBody, t.ShooterLocalAnchor) ?? shooter.Pos.XYZ.Add(0, 0.6, 0);
                anchorMassKg = FangForgeAtlasBridge.GetBodyMassKg(shooterBody);
                anchorImmovable = FangForgeAtlasBridge.IsBodyAnchored(shooterBody);
            }
            else if (t.IsBracedOnGround && t.GroundAnchorPos != null)
            {
                anchorPos = t.GroundAnchorPos;
                anchorMassKg = BracedGroundMassKg;
            }
            else
            {
                anchorPos = shooter.Pos.XYZ.Add(0, 1.0, 0);
                anchorMassKg = HunterMassKg;
            }

            Vec3d targetPos = target.Pos.XYZ.Add(t.TargetLocalOffset);
            Vec3d delta = targetPos - anchorPos;
            double dist = delta.Length();
            if (!double.IsFinite(dist) || dist < 1e-4) return true;

            // Safety hard cutoff if teleported beyond 1.6x max line length
            if (dist > t.MaxLength * 1.65)
            {
                ((shooter as EntityPlayer)?.Player as IServerPlayer)?.SendMessage(
                    0, $"[Fang & Forge] {target.GetName()} snapped the harpoon line!", EnumChatType.Notification);
                return false;
            }

            Vec3d dirToTarget = delta / dist;
            double targetMassKg = FangForgeAtlasBridge.EstimateEntityMassKg(target);

            bool reeling = now <= t.ActiveReelBoostUntilSec;
            double safeWinchCapN = Math.Min(t.Bolt.PullOutNewtons, t.Bolt.LineBreakNewtons) * 0.78;
            double reelPullN = Math.Min(t.Bolt.BaseReelPullN * t.GunWinchMult * (reeling ? 1.45 : 0.65), safeWinchCapN);

            // Real winch drum behavior: smoothly wind in line when reeling & below slip-clutch threshold!
            if (reeling && dist > 3.2 && t.LastTensionN < safeWinchCapN * 0.95)
            {
                t.CurrentLength = Math.Max(3.2, Math.Min(t.CurrentLength, dist) - 3.6 * dt);
            }

            double stretch = Math.Max(0.0, dist - t.CurrentLength);
            double tensionN = 0.0;
            double limitN = Math.Min(t.Bolt.PullOutNewtons, t.Bolt.LineBreakNewtons);

            if (stretch > 0.01)
            {
                // Real elastic line tension calibrated to bolt/line working load + relative separation velocity damping
                Vec3d anchorVel = shooterBody != null
                    ? FangForgeAtlasBridge.GetBodyVelocity(shooterBody)
                    : (t.IsBracedOnGround ? new Vec3d() : new Vec3d(shooter.Pos.Motion.X * VsTickRate, shooter.Pos.Motion.Y * VsTickRate, shooter.Pos.Motion.Z * VsTickRate));
                Vec3d targetVel = new(target.Pos.Motion.X * VsTickRate, target.Pos.Motion.Y * VsTickRate, target.Pos.Motion.Z * VsTickRate);
                double relOutSpeed = Math.Max(0.0, (targetVel - anchorVel).Dot(dirToTarget));

                // Effective coupled mass: m_eff = (m1 * m2) / (m1 + m2)
                double effMass = anchorImmovable
                    ? targetMassKg
                    : (anchorMassKg * targetMassKg) / Math.Max(1.0, anchorMassKg + targetMassKg);

                // Bolt-calibrated cable stiffness (~22% of working load per meter of elastic stretch -> 4.5 m hits 100% pull-out)
                double springStiffNPerBlock = Math.Max(ElasticStiffnessNPerBlock * 0.35, limitN * 0.22);
                double springN = stretch * springStiffNPerBlock;
                double dampN = Math.Min(limitN * 0.45, relOutSpeed * Math.Min(effMass, 900.0) * 1.1);
                tensionN = Math.Max(reelPullN, springN + dampN);
            }
            else if (reeling && dist > 3.2)
            {
                tensionN = reelPullN;
            }

            double capN = t.Bolt.LineBreakNewtons * 1.70;
            tensionN = Math.Clamp(tensionN, 0.0, capN);
            t.LastTensionN = tensionN;
            t.LastStrain = (float)Math.Clamp(tensionN / Math.Max(1.0, limitN), 0.0, 1.5);

            // === APPLY EQUAL-AND-OPPOSITE NEWTON'S 3RD-LAW FORCES (even on the tick a line reaches breaking load!) ===
            double appliedTensionN = Math.Min(tensionN, limitN * 1.15);
            Vec3d forceOnAnchor = dirToTarget * appliedTensionN;      // Pulls boat / hunter TOWARD creature
            Vec3d forceOnTarget = dirToTarget * (-appliedTensionN);   // Pulls creature TOWARD boat / hunter

            if (appliedTensionN > 1.0)
            {
                // 1. Apply pull to ANCHOR (Atlas Core boat OR ground-braced/standing hunter!)
                if (shooterBody != null)
                {
                    if (!anchorImmovable)
                    {
                        // Exact Newton's 3rd-Law impulse J = F * dt directly into Atlas Core's SubGridBody
                        // (tick-rate independent between our 20 Hz harpoon tick & Atlas Core's 30 Hz step!)
                        FangForgeAtlasBridge.TryAddBodyImpulse(shooterBody, forceOnAnchor * dt, anchorPos);
                    }
                }
                else if (t.IsBracedOnGround)
                {
                    if (appliedTensionN > BracedSlipNewtons)
                    {
                        // Massive beast breaks the ground stake brace — hunter gets dragged!
                        t.IsBracedOnGround = false;
                        ((shooter as EntityPlayer)?.Player as IServerPlayer)?.SendMessage(
                            0, $"[Fang & Forge] {target.GetName()} ripped your ground brace loose — you're being dragged!", EnumChatType.Notification);
                    }
                }
                else
                {
                    // Standing hunter on foot feels true F / m_hunter tug (bigger creature drags you!)
                    double accel = Math.Min(16.0, appliedTensionN / Math.Max(40.0, anchorMassKg));
                    double dv = accel * dt / VsTickRate;
                    double ix = dirToTarget.X * dv;
                    double iy = dirToTarget.Y * dv * 0.65;
                    double iz = dirToTarget.Z * dv;
                    shooter.Pos.Motion.X = GameMath.Clamp(shooter.Pos.Motion.X + ix, -0.35, 0.35);
                    shooter.Pos.Motion.Y = GameMath.Clamp(shooter.Pos.Motion.Y + iy, -0.25, 0.28);
                    shooter.Pos.Motion.Z = GameMath.Clamp(shooter.Pos.Motion.Z + iz, -0.35, 0.35);
                    if (shooter is EntityPlayer epShooter && epShooter.Player is IServerPlayer spShooter
                        && now - t.LastTugPacketTime >= 0.10)
                    {
                        t.LastTugPacketTime = now;
                        FangForgeCombatManager.SendFeedback(spShooter, new CombatFeedbackPacket
                        {
                            EventKind = "harpoon_tug",
                            ImpulseX = (float)GameMath.Clamp(ix * 2.0, -0.35, 0.35),
                            ImpulseY = (float)GameMath.Clamp(iy * 2.0, -0.25, 0.28),
                            ImpulseZ = (float)GameMath.Clamp(iz * 2.0, -0.35, 0.35),
                            TargetEntityId = target.EntityId
                        });
                    }
                }

                // 2. Publish zero-DLL tether force vector to creature WatchedAttributes (consumed by Aetherkin flight solver!)
                target.WatchedAttributes.SetDouble(AttrTetherForceX, forceOnTarget.X);
                target.WatchedAttributes.SetDouble(AttrTetherForceY, forceOnTarget.Y);
                target.WatchedAttributes.SetDouble(AttrTetherForceZ, forceOnTarget.Z);
                target.WatchedAttributes.SetFloat(AttrTetherStrain, (float)Math.Clamp(t.LastStrain, 0f, 1f));
                target.WatchedAttributes.SetDouble(AttrTetherAnchorX, anchorPos.X);
                target.WatchedAttributes.SetDouble(AttrTetherAnchorY, anchorPos.Y);
                target.WatchedAttributes.SetDouble(AttrTetherAnchorZ, anchorPos.Z);
                target.WatchedAttributes.MarkPathDirty(AttrTetherStrain);

                // 3. For creatures WITHOUT Aetherkin's custom `aetherflight` force integrator (vanilla mobs & terrestrial),
                //    apply bounded F / m_target impulse directly to Pos.Motion!
                bool hasCustomFlightSolver = target.HasBehavior("aetherflight");
                if (!hasCustomFlightSolver)
                {
                    double accelTarget = Math.Min(18.0, appliedTensionN / Math.Max(10.0, targetMassKg));
                    double dvT = accelTarget * dt / VsTickRate;
                    target.Pos.Motion.X = GameMath.Clamp(target.Pos.Motion.X - dirToTarget.X * dvT, -0.38, 0.38);
                    target.Pos.Motion.Y = GameMath.Clamp(target.Pos.Motion.Y - dirToTarget.Y * dvT, -0.30, 0.25);
                    target.Pos.Motion.Z = GameMath.Clamp(target.Pos.Motion.Z - dirToTarget.Z * dvT, -0.38, 0.38);
                }
            }
            else
            {
                target.WatchedAttributes.SetDouble(AttrTetherForceX, 0.0);
                target.WatchedAttributes.SetDouble(AttrTetherForceY, 0.0);
                target.WatchedAttributes.SetDouble(AttrTetherForceZ, 0.0);
                target.WatchedAttributes.SetFloat(AttrTetherStrain, 0.05f);
            }

            // Check line break & harpoon flesh rip-out (exact Atlas Core 0.1s sustained or 1.6x shock!)
            if (tensionN > t.Bolt.LineBreakNewtons)
            {
                t.OverloadSeconds += dt;
                if (t.OverloadSeconds >= 0.10 || tensionN >= t.Bolt.LineBreakNewtons * 1.6)
                {
                    sapi.World.PlaySoundAt(new AssetLocation("game:sounds/effect/toolbreak"), anchorPos.X, anchorPos.Y, anchorPos.Z, null, true, 24f);
                    ((shooter as EntityPlayer)?.Player as IServerPlayer)?.SendMessage(
                        0, $"[Fang & Forge] SNAP! {target.GetName()} broke the {t.Bolt.Tier} harpoon line ({tensionN / 9.81:0} kgf)!", EnumChatType.Notification);
                    return false;
                }
            }
            else t.OverloadSeconds = 0.0;

            if (tensionN > t.Bolt.PullOutNewtons)
            {
                t.PullOutSeconds += dt;
                if (t.PullOutSeconds >= 0.12 || tensionN >= t.Bolt.PullOutNewtons * 1.6)
                {
                    // Harpoon tears out of monster flesh/scales for bonus rip-out damage!
                    var tearSrc = new DamageSource
                    {
                        Source = EnumDamageSource.Player,
                        Type = EnumDamageType.PiercingAttack,
                        SourceEntity = shooter,
                        CauseEntity = shooter
                    };
                    target.ReceiveDamage(tearSrc, 4.5f);
                    SpawnImpactBurst(sapi.World, targetPos, isMetal: false);
                    sapi.World.PlaySoundAt(new AssetLocation("fangforge:sounds/combat/part-break"), target, null, true, 24f);
                    ((shooter as EntityPlayer)?.Player as IServerPlayer)?.SendMessage(
                        0, $"[Fang & Forge] RIP! Harpoon tore free from {target.GetName()} under extreme tension ({tensionN / 9.81:0} kgf)!", EnumChatType.Notification);
                    return false;
                }
            }
            else t.PullOutSeconds = 0.0;

            // Visual taut chain/rope particle trail every 120ms so players see the harpoon cable clearly!
            if (now - t.LastParticleTime >= 0.12)
            {
                t.LastParticleTime = now;
                SpawnTetherLineParticles(sapi.World, anchorPos, targetPos, t.Bolt.IsChain, t.LastStrain);
            }

            return true;
        }

        static double ComputeTerrainClearDistance(IWorldAccessor world, Vec3d origin, Vec3d dir, double maxRange, int dimension)
        {
            var ba = world.BlockAccessor;
            var pos = new BlockPos(dimension);
            for (double d = 0.75; d <= maxRange; d += 0.35)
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

        static bool RayIntersectsEntity(Vec3d origin, Vec3d dir, double maxDist, Entity ent, out double hitDist, out Vec3d hitWorld)
        {
            hitDist = double.MaxValue;
            hitWorld = null;
            var box = ent.SelectionBox ?? ent.CollisionBox;
            double pad = 0.38; // Generous hitbox margin for fast aerial dragon shots
            double minX = ent.Pos.X + (box?.X1 ?? -0.5) - pad;
            double maxX = ent.Pos.X + (box?.X2 ?? 0.5) + pad;
            double minY = ent.Pos.Y + (box?.Y1 ?? 0.0) - pad * 0.5;
            double maxY = ent.Pos.Y + (box?.Y2 ?? 1.4) + pad;
            double minZ = ent.Pos.Z + (box?.Z1 ?? -0.5) - pad;
            double maxZ = ent.Pos.Z + (box?.Z2 ?? 0.5) + pad;

            double tmin = 0.0;
            double tmax = maxDist;
            if (!Slab(origin.X, dir.X, minX, maxX, ref tmin, ref tmax)) return false;
            if (!Slab(origin.Y, dir.Y, minY, maxY, ref tmin, ref tmax)) return false;
            if (!Slab(origin.Z, dir.Z, minZ, maxZ, ref tmin, ref tmax)) return false;

            hitDist = Math.Max(0.2, tmin);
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

        static void SpawnMuzzleBurst(IWorldAccessor world, Vec3d at, Vec3d dir)
        {
            var p = new SimpleParticleProperties(
                10, 14,
                ColorUtil.ToRgba(210, 232, 224, 206),
                at.AddCopy(-0.12, -0.12, -0.12),
                at.AddCopy(0.12, 0.12, 0.12),
                new Vec3f((float)(dir.X * 1.4 - 0.3), (float)(dir.Y * 1.4 - 0.2), (float)(dir.Z * 1.4 - 0.3)),
                new Vec3f((float)(dir.X * 2.8 + 0.3), (float)(dir.Y * 2.8 + 0.4), (float)(dir.Z * 2.8 + 0.3)),
                0.38f, 0.02f, 0.22f, 0.45f, EnumParticleModel.Quad);
            world.SpawnParticles(p);
        }

        static void SpawnImpactBurst(IWorldAccessor world, Vec3d at, bool isMetal)
        {
            int col = isMetal ? ColorUtil.ToRgba(240, 255, 212, 110) : ColorUtil.ToRgba(235, 232, 86, 62);
            var p = new SimpleParticleProperties(
                14, 20, col,
                at.AddCopy(-0.2, -0.2, -0.2),
                at.AddCopy(0.2, 0.2, 0.2),
                new Vec3f(-1.6f, 0.2f, -1.6f),
                new Vec3f(1.6f, 1.8f, 1.6f),
                0.45f, 0.25f, 0.18f, 0.36f, EnumParticleModel.Quad);
            p.VertexFlags = isMetal ? 220 : 120;
            world.SpawnParticles(p);
        }

        static void SpawnTetherLineParticles(IWorldAccessor world, Vec3d a, Vec3d b, bool isChain, float strain)
        {
            double dist = a.DistanceTo(b);
            int steps = Math.Clamp((int)(dist / 1.4), 3, 28);
            int col = strain > 0.72f
                ? ColorUtil.ToRgba(235, 255, 138, 72)
                : (isChain ? ColorUtil.ToRgba(210, 178, 188, 198) : ColorUtil.ToRgba(205, 196, 166, 122));

            for (int i = 1; i < steps; i++)
            {
                double t = (double)i / steps;
                double sag = strain > 0.35f ? 0.0 : Math.Sin(t * Math.PI) * Math.Min(1.2, dist * 0.04);
                var pt = new Vec3d(
                    a.X + (b.X - a.X) * t,
                    a.Y + (b.Y - a.Y) * t - sag,
                    a.Z + (b.Z - a.Z) * t);
                var p = new SimpleParticleProperties(
                    1, 1, col,
                    pt, pt,
                    new Vec3f(0, 0, 0), new Vec3f(0, 0, 0),
                    0.18f, 0f, isChain ? 0.16f : 0.13f, isChain ? 0.22f : 0.17f,
                    EnumParticleModel.Quad);
                world.SpawnParticles(p);
            }
        }
    }

    /// <summary>
    /// Monster Hunter World-style mechanical Heavy Harpoon Gun (`fangforge:harpoongun-iron`, `fangforge:harpoongun-steel`).
    /// Right-click fires a barbed bolt (or cranks/reels an active tether); Shift+Right-click quick-releases the tether.
    /// Supports Rank I-IV upgrades &amp; Jewel sockets via `fangforgeweapon`!
    /// </summary>
    public sealed class ItemHarpoonGun : Item
    {
        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handling)
        {
            if (!firstEvent || slot?.Itemstack == null || byEntity == null) return;
            handling = EnumHandHandling.PreventDefault;
            if (byEntity.World.Side != EnumAppSide.Server) return;
            if (FangForgeSystem.IsVillagerLinkDisabled(byEntity.Api)) return;

            bool sneak = byEntity.Controls?.Sneak == true || byEntity.Controls?.ShiftKey == true;
            if (FangForgeHarpoonManager.HasActiveTether(byEntity.EntityId))
            {
                if (sneak) FangForgeHarpoonManager.ReleaseHarpoon(byEntity, notify: true);
                else FangForgeHarpoonManager.TryReelHarpoon(byEntity);
                return;
            }

            FangForgeHarpoonManager.TryFireHarpoon(byEntity, slot.Itemstack, slot);
        }

        public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot inSlot)
        {
            return new[]
            {
                new WorldInteraction
                {
                    ActionLangCode = "Fire Harpoon / Crank Reel",
                    MouseButton = EnumMouseButton.Right
                },
                new WorldInteraction
                {
                    ActionLangCode = "Brace on Land (Sneak+Fire) / Quick-Release Tether",
                    HotKeyCode = "shift",
                    MouseButton = EnumMouseButton.Right
                }
            };
        }

        public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {
            base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
            string tier = Variant != null && Variant.TryGetValue("tier", out var vt) ? vt : "iron";
            var spec = FangForgeHarpoonManager.GetGunSpec(tier);
            int rank = CollectibleBehaviorFangWeapon.GetRank(inSlot?.Itemstack);
            double winchMult = spec.WinchPullMult * (1.0 + (rank - 1) * 0.16);

            dsc.AppendLine($"Mechanical Harpoon Launcher · Max Range: {spec.RangeBlocks:0} blocks · Winch Pull: {winchMult:0.00}x");
            dsc.AppendLine("Fires Iron, Steel, Explosive, Piercing, or Elder Barbed Harpoon Bolts into monsters or Atlas Core hulls.");
            dsc.AppendLine("Mass-ratio tug-of-war: heavy ships reel in flyers; massive Elder dragons drag lighter skiffs!");
            dsc.AppendLine("Right-click: Fire / Crank Reel · Shift+Right-click: Brace / Quick-Release.");
        }
    }

    /// <summary>Barbed hunting harpoon bolts (`fangforge:harpoonbolt-iron`, `steel`, `elder`) loaded by ItemHarpoonGun.</summary>
    public sealed class ItemHarpoonBolt : Item
    {
        public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {
            base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
            string tier = Variant != null && Variant.TryGetValue("tier", out var vt) ? vt : "iron";
            var spec = FangForgeHarpoonManager.GetBoltSpec(tier);
            dsc.AppendLine($"Harpoon Ammo · Pierce Damage: {spec.PierceDamage:0.0} · Part-Break: {spec.PartBreakMult:0.00}x");
            dsc.AppendLine($"Tether: {spec.MaxLength:0} m ({(spec.IsChain ? "Forged Chain" : "Braided Rope")}) · Hold: {spec.PullOutNewtons / 9810.0:0.0} t · Break: {spec.LineBreakNewtons / 9810.0:0.0} t");
            if (string.Equals(tier, "explosive", StringComparison.OrdinalIgnoreCase))
            {
                dsc.AppendLine("Blast-Cap Payload: detonates on impact for +9.5 Crushing explosion damage & stagger!");
            }
            else if (string.Equals(tier, "piercing", StringComparison.OrdinalIgnoreCase))
            {
                dsc.AppendLine("Armor-Piercing Barbs: heavy carapace penetration & reinforced steel anchor hold.");
            }
        }
    }
}
