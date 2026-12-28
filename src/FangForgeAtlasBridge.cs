using System;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace FangAndForge
{
    /// <summary>
    /// Zero-DLL runtime reflection bridge to Atlas Core (`atlasphysics` / `ObjectCache["atlasphysics.api"]`).
    /// - Never takes a compile-time dependency on AtlasCore.dll; Fang &amp; Forge runs 100% standalone when absent.
    /// - Works natively with Atlas Core v0.3.0-rc.9 (`Aboard`, `IsOnRope`, `RaycastSubGrids`, `AddRope`,
    ///   `DriveRope`, `GetRope`, `RemoveRope`, `ISubGridBody.AddForce/Wake/Moves/IsAnchored/LocalToWorld`).
    /// - Automatically upgrades to native `RopeEnd.ToEntity(...)` the moment `vs-atlas-core#81` ships!
    /// </summary>
    public static class FangForgeAtlasBridge
    {
        public const string AtlasApiCacheKey = "atlasphysics.api";

        static object cachedApi;
        static Type cachedApiType;

        static MethodInfo miAboard;
        static MethodInfo miWhereAboard;
        static MethodInfo miGetAllBodies;
        static MethodInfo miGetBody;
        static MethodInfo miIsOnRope;
        static MethodInfo miRaycastSubGrids;
        static MethodInfo miAddRope;
        static MethodInfo miDriveRope;
        static MethodInfo miGetRope;
        static MethodInfo miRemoveRope;

        static Type typeRopeSpec;
        static Type typeRopeEnd;
        static Type typeRopeDrive;
        static Type typeRopeGrip;
        static MethodInfo miRopeEndToBody;
        static MethodInfo miRopeEndToWorld;
        static MethodInfo miRopeEndInHand;
        static MethodInfo miRopeEndToEntity;

        static PropertyInfo piBodyId;
        static PropertyInfo piBodyMoves;
        static PropertyInfo piBodyMass;
        static PropertyInfo piBodyIsAnchored;
        static PropertyInfo piBodyLinearVelocity;
        static MethodInfo miBodyLocalToWorld;
        static MethodInfo miBodyWorldToLocal;
        static MethodInfo miBodyAddForce;
        static MethodInfo miBodyAddImpulse;
        static MethodInfo miBodyWake;

        static PropertyInfo piHitBody;
        static PropertyInfo piHitLocalPos;
        static PropertyInfo piHitWorldHitPos;
        static PropertyInfo piHitDistance;

        static PropertyInfo piRopeId;
        static PropertyInfo piRopeLength;
        static PropertyInfo piRopeTension;
        static PropertyInfo piRopeStrain;
        static PropertyInfo piRopeNote;
        static PropertyInfo piRopeA;
        static PropertyInfo piRopeB;
        static PropertyInfo piRopeEndTie;

        public static void ClearCache()
        {
            cachedApi = null;
            cachedApiType = null;
            miAboard = null;
            miWhereAboard = null;
            miGetAllBodies = null;
            miGetBody = null;
            miIsOnRope = null;
            miRaycastSubGrids = null;
            miAddRope = null;
            miDriveRope = null;
            miGetRope = null;
            miRemoveRope = null;
            typeRopeSpec = null;
            typeRopeEnd = null;
            typeRopeDrive = null;
            typeRopeGrip = null;
            miRopeEndToBody = null;
            miRopeEndToWorld = null;
            miRopeEndInHand = null;
            miRopeEndToEntity = null;
            piBodyId = null;
            piBodyMoves = null;
            piBodyMass = null;
            piBodyIsAnchored = null;
            piBodyLinearVelocity = null;
            miBodyLocalToWorld = null;
            miBodyWorldToLocal = null;
            miBodyAddForce = null;
            miBodyAddImpulse = null;
            miBodyWake = null;
            piHitBody = null;
            piHitLocalPos = null;
            piHitWorldHitPos = null;
            piHitDistance = null;
            piRopeId = null;
            piRopeLength = null;
            piRopeTension = null;
            piRopeStrain = null;
            piRopeNote = null;
            piRopeA = null;
            piRopeB = null;
            piRopeEndTie = null;
        }

        static object ResolveApi(ICoreAPI api)
        {
            if (api?.ObjectCache == null) return null;
            if (!api.ObjectCache.TryGetValue(AtlasApiCacheKey, out var obj) || obj == null) return null;
            if (!ReferenceEquals(obj, cachedApi))
            {
                ClearCache();
                cachedApi = obj;
                cachedApiType = obj.GetType();
                var asm = cachedApiType.Assembly;

                miAboard = cachedApiType.GetMethod("Aboard", new[] { typeof(Entity) });
                miWhereAboard = cachedApiType.GetMethod("WhereAboard", new[] { typeof(long), typeof(Guid) });
                miGetAllBodies = cachedApiType.GetMethod("GetAllBodies", Type.EmptyTypes);
                miGetBody = cachedApiType.GetMethod("GetBody", new[] { typeof(Guid) });
                miIsOnRope = cachedApiType.GetMethod("IsOnRope", new[] { typeof(long) });
                miRaycastSubGrids = cachedApiType.GetMethod("RaycastSubGrids", new[] { typeof(Vec3d), typeof(Vec3d), typeof(double) });
                miGetRope = cachedApiType.GetMethod("GetRope", new[] { typeof(Guid) });
                miRemoveRope = cachedApiType.GetMethod("RemoveRope", new[] { typeof(Guid) });

                typeRopeSpec = asm.GetType("AtlasCore.Api.RopeSpec");
                typeRopeEnd = asm.GetType("AtlasCore.Api.RopeEnd");
                typeRopeDrive = asm.GetType("AtlasCore.Api.RopeDrive");
                typeRopeGrip = asm.GetType("AtlasCore.Api.RopeGrip");

                if (typeRopeSpec != null && typeRopeEnd != null)
                {
                    foreach (var m in cachedApiType.GetMethods())
                    {
                        if (m.Name == "AddRope" && m.GetParameters().Length == 6)
                        {
                            miAddRope = m;
                            break;
                        }
                    }
                    miRopeEndToBody = typeRopeEnd.GetMethod("ToBody", BindingFlags.Public | BindingFlags.Static);
                    miRopeEndToWorld = typeRopeEnd.GetMethod("ToWorld", BindingFlags.Public | BindingFlags.Static);
                    miRopeEndInHand = typeRopeEnd.GetMethod("InHand", BindingFlags.Public | BindingFlags.Static);
                    // Forward-compatible auto-detection for vs-atlas-core#81 (`RopeEnd.ToEntity`)
                    miRopeEndToEntity = typeRopeEnd.GetMethod("ToEntity", BindingFlags.Public | BindingFlags.Static);
                }

                if (typeRopeDrive != null)
                {
                    miDriveRope = cachedApiType.GetMethod("DriveRope", new[] { typeof(Guid), typeRopeDrive });
                }
            }
            return cachedApi;
        }

        static void BindBodyMembers(object body)
        {
            if (body == null || piBodyId != null) return;
            var t = body.GetType();
            piBodyId = t.GetProperty("Id");
            piBodyMoves = t.GetProperty("Moves");
            piBodyMass = t.GetProperty("Mass");
            piBodyIsAnchored = t.GetProperty("IsAnchored");
            piBodyLinearVelocity = t.GetProperty("LinearVelocity");
            miBodyLocalToWorld = t.GetMethod("LocalToWorld", new[] { typeof(Vec3d) });
            miBodyWorldToLocal = t.GetMethod("WorldToLocal", new[] { typeof(Vec3d) });
            miBodyAddForce = t.GetMethod("AddForce", new[] { typeof(Vec3d), typeof(Vec3d) });
            miBodyAddImpulse = t.GetMethod("AddImpulse", new[] { typeof(Vec3d), typeof(Vec3d) });
            miBodyWake = t.GetMethod("Wake", Type.EmptyTypes);
        }

        public static bool IsInstalled(ICoreAPI api) => ResolveApi(api) != null;

        public static bool SupportsNativeEntityRope(ICoreAPI api) => ResolveApi(api) != null && miRopeEndToEntity != null;

        public static bool IsOnRope(Entity entity)
        {
            if (entity == null) return false;
            var atlas = ResolveApi(entity.Api);
            if (atlas == null || miIsOnRope == null) return false;
            try
            {
                return miIsOnRope.Invoke(atlas, new object[] { entity.EntityId }) is bool b && b;
            }
            catch
            {
                return false;
            }
        }

        public static bool TryGetAboardBody(Entity entity, out object body, out Guid bodyId, out double massKg, out Vec3d deckLocalPos)
        {
            body = null;
            bodyId = Guid.Empty;
            massKg = 0.0;
            deckLocalPos = null;
            if (entity == null || entity.Api?.Side != EnumAppSide.Server) return false;
            var atlas = ResolveApi(entity.Api);
            if (atlas == null) return false;
            try
            {
                // 1. Check mob/entity carrier map (`Aboard(Entity)`)
                if (miAboard != null)
                {
                    body = miAboard.Invoke(atlas, new object[] { entity });
                    if (body != null)
                    {
                        BindBodyMembers(body);
                        if (piBodyId?.GetValue(body) is Guid id && id != Guid.Empty)
                        {
                            bodyId = id;
                            massKg = GetBodyMassKg(body);
                            deckLocalPos = BodyWorldToLocal(body, entity.Pos.XYZ.Add(0, 0.35, 0));
                            return true;
                        }
                    }
                }

                // 2. Server-side EntityPlayer deck occupancy is tracked in Atlas Core via `WhereAboard(entityId, bodyId)`!
                if (miWhereAboard != null && miGetAllBodies != null)
                {
                    if (miGetAllBodies.Invoke(atlas, null) is System.Collections.IEnumerable all)
                    {
                        foreach (var b in all)
                        {
                            if (b == null) continue;
                            BindBodyMembers(b);
                            if (piBodyId?.GetValue(b) is not Guid id || id == Guid.Empty) continue;
                            if (miWhereAboard.Invoke(atlas, new object[] { entity.EntityId, id }) is Vec3d local &&
                                double.IsFinite(local.X) && double.IsFinite(local.Y) && double.IsFinite(local.Z))
                            {
                                body = b;
                                bodyId = id;
                                massKg = GetBodyMassKg(b);
                                deckLocalPos = local.AddCopy(0, 0.35, 0);
                                return true;
                            }
                        }
                    }
                }
                return false;
            }
            catch
            {
                body = null;
                bodyId = Guid.Empty;
                deckLocalPos = null;
                return false;
            }
        }

        public static object GetBodyById(ICoreAPI api, Guid bodyId)
        {
            if (bodyId == Guid.Empty) return null;
            var atlas = ResolveApi(api);
            if (atlas == null || miGetBody == null) return null;
            try
            {
                var body = miGetBody.Invoke(atlas, new object[] { bodyId });
                if (body != null) BindBodyMembers(body);
                return body;
            }
            catch
            {
                return null;
            }
        }

        public static double GetBodyMassKg(object body)
        {
            if (body == null) return 0.0;
            BindBodyMembers(body);
            try
            {
                if (piBodyMoves?.GetValue(body) is double mv && mv > 1.0) return mv;
                if (piBodyMass?.GetValue(body) is double m && m > 1.0) return m;
            }
            catch { }
            return 1000.0;
        }

        public static bool IsBodyAnchored(object body)
        {
            if (body == null) return true;
            BindBodyMembers(body);
            try
            {
                return piBodyIsAnchored?.GetValue(body) is bool b && b;
            }
            catch
            {
                return false;
            }
        }

        public static Vec3d GetBodyVelocity(object body)
        {
            if (body == null) return new Vec3d();
            BindBodyMembers(body);
            try
            {
                return (piBodyLinearVelocity?.GetValue(body) as Vec3d)?.Clone() ?? new Vec3d();
            }
            catch
            {
                return new Vec3d();
            }
        }

        public static Vec3d BodyLocalToWorld(object body, Vec3d localPos)
        {
            if (body == null || localPos == null) return null;
            BindBodyMembers(body);
            try
            {
                return miBodyLocalToWorld?.Invoke(body, new object[] { localPos }) as Vec3d;
            }
            catch
            {
                return null;
            }
        }

        public static Vec3d BodyWorldToLocal(object body, Vec3d worldPos)
        {
            if (body == null || worldPos == null) return null;
            BindBodyMembers(body);
            try
            {
                return miBodyWorldToLocal?.Invoke(body, new object[] { worldPos }) as Vec3d;
            }
            catch
            {
                return null;
            }
        }

        public static bool TryAddBodyImpulse(object body, Vec3d worldImpulse, Vec3d worldPoint)
        {
            if (body == null || worldImpulse == null) return false;
            BindBodyMembers(body);
            try
            {
                if (IsBodyAnchored(body)) return false;
                miBodyWake?.Invoke(body, null);
                if (miBodyAddImpulse != null)
                {
                    miBodyAddImpulse.Invoke(body, new object[] { worldImpulse, worldPoint });
                    return true;
                }
                miBodyAddForce?.Invoke(body, new object[] { worldImpulse * 20.0, worldPoint });
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool TryRaycastSubGrids(
            ICoreAPI api,
            Vec3d origin,
            Vec3d dir,
            double maxRange,
            out object hitBody,
            out Guid hitBodyId,
            out BlockPos localPos,
            out Vec3d worldHitPos,
            out double distance)
        {
            hitBody = null;
            hitBodyId = Guid.Empty;
            localPos = null;
            worldHitPos = null;
            distance = double.MaxValue;

            var atlas = ResolveApi(api);
            if (atlas == null || miRaycastSubGrids == null) return false;
            try
            {
                object hit = miRaycastSubGrids.Invoke(atlas, new object[] { origin, dir, maxRange });
                if (hit == null) return false;
                if (piHitBody == null)
                {
                    var ht = hit.GetType();
                    piHitBody = ht.GetProperty("Body");
                    piHitLocalPos = ht.GetProperty("LocalPos");
                    piHitWorldHitPos = ht.GetProperty("WorldHitPos");
                    piHitDistance = ht.GetProperty("Distance");
                }

                hitBody = piHitBody?.GetValue(hit);
                if (hitBody == null) return false;
                BindBodyMembers(hitBody);
                if (piBodyId?.GetValue(hitBody) is Guid id) hitBodyId = id;
                localPos = piHitLocalPos?.GetValue(hit) as BlockPos;
                worldHitPos = piHitWorldHitPos?.GetValue(hit) as Vec3d;
                distance = piHitDistance?.GetValue(hit) is double d ? d : origin.DistanceTo(worldHitPos ?? origin);
                return hitBodyId != Guid.Empty && worldHitPos != null;
            }
            catch
            {
                return false;
            }
        }

        static object BuildRopeSpec(string boltCode, double breakNewtons, bool isChain)
        {
            if (typeRopeSpec == null) return null;
            object spec = Activator.CreateInstance(typeRopeSpec);
            typeRopeSpec.GetProperty("Kind")?.SetValue(spec, boltCode ?? "fangforge:harpoonbolt-iron");
            typeRopeSpec.GetProperty("Texture")?.SetValue(spec, isChain ? "game:block/metal/plate/iron" : "game:block/cloth/reedrope");
            typeRopeSpec.GetProperty("Thickness")?.SetValue(spec, isChain ? 0.08 : 0.065);
            typeRopeSpec.GetProperty("KgPerBlock")?.SetValue(spec, isChain ? 1.8 : 0.45);
            typeRopeSpec.GetProperty("Breaks")?.SetValue(spec, breakNewtons);
            typeRopeSpec.GetProperty("Stretch")?.SetValue(spec, isChain ? 0.025 : 0.075);
            typeRopeSpec.GetProperty("Straight")?.SetValue(spec, false);
            typeRopeSpec.GetProperty("Chain")?.SetValue(spec, isChain);
            if (typeRopeGrip != null)
            {
                object gripRope = Enum.Parse(typeRopeGrip, "Rope");
                typeRopeSpec.GetProperty("Grip")?.SetValue(spec, gripRope);
            }
            return spec;
        }

        static object BuildRopeDrive(double holdsN, double pullN, double inSpeed, double outSpeed)
        {
            if (typeRopeDrive == null) return null;
            object drive = Activator.CreateInstance(typeRopeDrive);
            typeRopeDrive.GetProperty("Holds")?.SetValue(drive, holdsN);
            typeRopeDrive.GetProperty("HoldsPerBlock")?.SetValue(drive, 12.0);
            typeRopeDrive.GetProperty("OutAtMost")?.SetValue(drive, outSpeed);
            typeRopeDrive.GetProperty("Pulls")?.SetValue(drive, pullN);
            typeRopeDrive.GetProperty("InAtMost")?.SetValue(drive, inSpeed);
            typeRopeDrive.GetProperty("Power")?.SetValue(drive, 1e9);
            return drive;
        }

        static void BindRopeMembers(object rope)
        {
            if (rope == null || piRopeId != null) return;
            var t = rope.GetType();
            piRopeId = t.GetProperty("Id");
            piRopeLength = t.GetProperty("Length");
            piRopeTension = t.GetProperty("Tension");
            piRopeStrain = t.GetProperty("Strain");
            piRopeNote = t.GetProperty("Note");
            piRopeA = t.GetProperty("A");
            piRopeB = t.GetProperty("B");
            if (typeRopeEnd != null) piRopeEndTie = typeRopeEnd.GetProperty("Tie");
        }

        /// <summary>
        /// Creates a real native Atlas Core `IRope` attached to a hit `ISubGridBody` hull (boat/airship)
        /// from either the shooter's own `ISubGridBody` deck, a braced world block, or the shooter's hand,
        /// with a `RopeDrive` winch drum at end B (`shooter` side) for real boat-to-boat reeling &amp; boarding!
        /// </summary>
        public static bool TryCreateShipHarpoonRope(
            ICoreAPI api,
            Guid targetBodyId,
            Vec3d targetLocalHit,
            BlockPos targetCell,
            Guid shooterBodyId,
            Vec3d shooterLocalAnchor,
            BlockPos shooterLocalCell,
            Vec3d worldFallbackPos,
            BlockPos worldFallbackCell,
            long shooterEntityId,
            string boltCode,
            double initialLength,
            double maxLength,
            double breakNewtons,
            double winchHoldN,
            double winchPullN,
            bool isChain,
            string note,
            out Guid ropeId)
        {
            ropeId = Guid.Empty;
            var atlas = ResolveApi(api);
            if (atlas == null || miAddRope == null || miRopeEndToBody == null) return false;

            try
            {
                object spec = BuildRopeSpec(boltCode, breakNewtons, isChain);
                object endA = miRopeEndToBody.Invoke(null, new object[] { targetBodyId, targetLocalHit, targetCell });
                object endB;
                if (shooterBodyId != Guid.Empty && shooterLocalAnchor != null)
                {
                    endB = miRopeEndToBody.Invoke(null, new object[] { shooterBodyId, shooterLocalAnchor, shooterLocalCell });
                }
                else if (worldFallbackPos != null && miRopeEndToWorld != null)
                {
                    endB = miRopeEndToWorld.Invoke(null, new object[] { worldFallbackPos, worldFallbackCell });
                }
                else if (miRopeEndInHand != null)
                {
                    endB = miRopeEndInHand.Invoke(null, new object[] { shooterEntityId });
                }
                else
                {
                    return false;
                }

                double len = Math.Max(1.0, initialLength);
                double full = Math.Max(len, maxLength);
                object rope = miAddRope.Invoke(atlas, new object[] { spec, endA, endB, len, full, null });
                if (rope == null) return false;

                BindRopeMembers(rope);
                if (piRopeId?.GetValue(rope) is not Guid id || id == Guid.Empty) return false;
                ropeId = id;
                if (!string.IsNullOrEmpty(note)) piRopeNote?.SetValue(rope, note);

                if (miDriveRope != null && winchPullN > 0.0)
                {
                    object drive = BuildRopeDrive(winchHoldN, winchPullN, 3.2, 8.0);
                    if (drive != null) miDriveRope.Invoke(atlas, new object[] { ropeId, drive });
                }
                return true;
            }
            catch
            {
                ropeId = Guid.Empty;
                return false;
            }
        }

        /// <summary>
        /// Forward-compatible hook for `vs-atlas-core#81`: when Atlas Core exposes `RopeEnd.ToEntity`,
        /// Fang &amp; Forge automatically creates a native two-way dynamic `RopeTie.Entity` tether!
        /// </summary>
        public static bool TryCreateNativeEntityHarpoonRope(
            ICoreAPI api,
            long targetEntityId,
            Vec3d localOffset,
            double pullOutNewtons,
            Guid shooterBodyId,
            Vec3d shooterLocalAnchor,
            BlockPos shooterLocalCell,
            Vec3d worldFallbackPos,
            BlockPos worldFallbackCell,
            long shooterEntityId,
            string boltCode,
            double initialLength,
            double maxLength,
            double breakNewtons,
            double winchHoldN,
            double winchPullN,
            bool isChain,
            string note,
            out Guid ropeId)
        {
            ropeId = Guid.Empty;
            var atlas = ResolveApi(api);
            if (atlas == null || miAddRope == null || miRopeEndToEntity == null) return false;

            try
            {
                var parms = miRopeEndToEntity.GetParameters();
                object[] args = parms.Length switch
                {
                    1 => new object[] { targetEntityId },
                    2 => new object[] { targetEntityId, localOffset ?? new Vec3d(0, 0.5, 0) },
                    _ => new object[] { targetEntityId, localOffset ?? new Vec3d(0, 0.5, 0), pullOutNewtons }
                };
                object endA = miRopeEndToEntity.Invoke(null, args);
                object endB;
                if (shooterBodyId != Guid.Empty && shooterLocalAnchor != null && miRopeEndToBody != null)
                    endB = miRopeEndToBody.Invoke(null, new object[] { shooterBodyId, shooterLocalAnchor, shooterLocalCell });
                else if (worldFallbackPos != null && miRopeEndToWorld != null)
                    endB = miRopeEndToWorld.Invoke(null, new object[] { worldFallbackPos, worldFallbackCell });
                else if (miRopeEndInHand != null)
                    endB = miRopeEndInHand.Invoke(null, new object[] { shooterEntityId });
                else
                    return false;

                object spec = BuildRopeSpec(boltCode, breakNewtons, isChain);
                double len = Math.Max(1.0, initialLength);
                double full = Math.Max(len, maxLength);
                object rope = miAddRope.Invoke(atlas, new object[] { spec, endA, endB, len, full, null });
                if (rope == null) return false;

                BindRopeMembers(rope);
                if (piRopeId?.GetValue(rope) is not Guid id || id == Guid.Empty) return false;
                ropeId = id;
                if (!string.IsNullOrEmpty(note)) piRopeNote?.SetValue(rope, note);

                if (miDriveRope != null && winchPullN > 0.0)
                {
                    object drive = BuildRopeDrive(winchHoldN, winchPullN, 3.8, 12.0);
                    if (drive != null) miDriveRope.Invoke(atlas, new object[] { ropeId, drive });
                }
                return true;
            }
            catch
            {
                ropeId = Guid.Empty;
                return false;
            }
        }

        public static bool TryDriveRope(ICoreAPI api, Guid ropeId, double holdsN, double pullN, double inSpeed, double outSpeed)
        {
            if (ropeId == Guid.Empty) return false;
            var atlas = ResolveApi(api);
            if (atlas == null || miDriveRope == null) return false;
            try
            {
                object drive = BuildRopeDrive(holdsN, pullN, inSpeed, outSpeed);
                if (drive == null) return false;
                miDriveRope.Invoke(atlas, new object[] { ropeId, drive });
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool TryGetRopeState(ICoreAPI api, Guid ropeId, out double length, out double tension, out double strain)
        {
            length = 0;
            tension = 0;
            strain = 0;
            if (ropeId == Guid.Empty) return false;
            var atlas = ResolveApi(api);
            if (atlas == null || miGetRope == null) return false;
            try
            {
                object rope = miGetRope.Invoke(atlas, new object[] { ropeId });
                if (rope == null) return false;
                BindRopeMembers(rope);
                // Detect snapped, cut, or detached ends immediately (Atlas Core leaves snapped stumps in reg.Ropes with Tie == Loose!)
                if (piRopeA != null && piRopeB != null && piRopeEndTie != null)
                {
                    object endA = piRopeA.GetValue(rope);
                    object endB = piRopeB.GetValue(rope);
                    string tieA = endA != null ? piRopeEndTie.GetValue(endA)?.ToString() : "Loose";
                    string tieB = endB != null ? piRopeEndTie.GetValue(endB)?.ToString() : "Loose";
                    if (string.Equals(tieA, "Loose", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(tieB, "Loose", StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }
                length = piRopeLength?.GetValue(rope) is double l && double.IsFinite(l) ? l : 0;
                tension = piRopeTension?.GetValue(rope) is double t && double.IsFinite(t) ? t : 0;
                strain = piRopeStrain?.GetValue(rope) is double s && double.IsFinite(s) ? s : 0;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static void TryRemoveRope(ICoreAPI api, Guid ropeId)
        {
            if (ropeId == Guid.Empty) return;
            var atlas = ResolveApi(api);
            if (atlas == null || miRemoveRope == null) return;
            try
            {
                miRemoveRope.Invoke(atlas, new object[] { ropeId });
            }
            catch { }
        }

        /// <summary>
        /// Zero-DLL entity mass lookup matching `vs-atlas-core#81`:
        ///   1. `atlasMassKg` WatchedAttribute (canonical cross-mod mass key)
        ///   2. `aetherMassKg` WatchedAttribute (live dynamic mass published by Aetherkin, up to 26,614 kg Elders!)
        ///   3. `EntityProperties.Weight`
        ///   4. Bounding-box volume density estimate scaled by Crown/growth scale.
        /// </summary>
        public static double EstimateEntityMassKg(Entity entity)
        {
            if (entity == null) return 80.0;

            double atlasMass = entity.WatchedAttributes.GetDouble("atlasMassKg", -1.0);
            if (atlasMass > 1.0 && double.IsFinite(atlasMass)) return atlasMass;

            float aetherMass = entity.WatchedAttributes.GetFloat("aetherMassKg", -1f);
            if (aetherMass > 1.0f && float.IsFinite(aetherMass)) return aetherMass;

            float propWeight = entity.Properties?.Weight ?? 0f;
            if (propWeight > 1.0f && float.IsFinite(propWeight))
            {
                float ffScale = entity.WatchedAttributes.GetFloat("fangforgeScale", 1.0f);
                if (!float.IsFinite(ffScale)) ffScale = 1.0f;
                return Math.Clamp(propWeight * Math.Pow(Math.Max(0.5f, ffScale), 3.0), 8.0, 40000.0);
            }

            var box = entity.SelectionBox ?? entity.CollisionBox;
            if (box != null)
            {
                double vol = Math.Max(0.05, box.XSize * box.YSize * box.ZSize);
                return Math.Clamp(vol * 110.0, 12.0, 40000.0);
            }

            return 80.0;
        }
    }
}
