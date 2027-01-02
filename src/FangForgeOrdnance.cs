using System;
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
    /// Monster Hunter World-style physical/explosive hunter ordnance (zero player magic):
    ///   - `fangforge:bomb-barrel` (Hunter's Blast Barrel): Heavy Crushing/Blast damage + bonus
    ///     carapace/head part-break damage & stagger to nearby wild monsters without destroying blocks.
    ///   - `fangforge:bomb-concussive` (Concussive Flash-Charge): Sharp acoustic shockwave that
    ///     grounds flying monsters (`fangforgeGroundedUntil`) and staggers wild beasts (`toppledUntil`).
    /// </summary>
    public sealed class ItemHunterBomb : Item
    {
        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handling)
        {
            if (!firstEvent || slot?.Itemstack == null || byEntity == null) return;
            handling = EnumHandHandling.PreventDefault;

            if (byEntity.World.Side != EnumAppSide.Server) return;
            if (FangForgeSystem.IsVillagerLinkDisabled(byEntity.Api)) return;

            string kind = Variant != null && Variant.TryGetValue("kind", out var k) ? k : "barrel";
            bool isConcussive = string.Equals(kind, "concussive", StringComparison.OrdinalIgnoreCase);

            Vec3d origin;
            if (entitySel?.Entity != null)
            {
                origin = entitySel.Entity.Pos.XYZ.Add(0, 0.6, 0);
            }
            else if (blockSel?.Position != null)
            {
                origin = blockSel.Position.ToVec3d().Add(0.5, 1.0, 0.5);
            }
            else
            {
                // Throw forward 4.5 blocks along VS's canonical view vector (Pitch=PI is level!)
                Vec3f view = byEntity.Pos.GetViewVector();
                origin = byEntity.Pos.XYZ.Add(byEntity.LocalEyePos).Add(view.X * 4.5, view.Y * 4.5, view.Z * 4.5);
            }

            double radius = isConcussive ? 7.0 : 4.2;
            float baseDamage = isConcussive ? 3.5f : 14.0f;
            var player = (byEntity as EntityPlayer)?.Player as IServerPlayer;

            if (player == null || player.WorldData.CurrentGameMode != EnumGameMode.Creative)
            {
                slot.TakeOut(1);
                slot.MarkDirty();
            }

            // Visual & audio ordnance blast (zero block griefing!)
            int burstColor = isConcussive
                ? ColorUtil.ToRgba(245, 244, 248, 224)
                : ColorUtil.ToRgba(245, 255, 134, 42);
            var particles = new SimpleParticleProperties(
                isConcussive ? 36 : 44,
                isConcussive ? 48 : 60,
                burstColor,
                origin.AddCopy(-0.7, -0.3, -0.7),
                origin.AddCopy(0.7, 1.1, 0.7),
                new Vec3f(-2.6f, 0.5f, -2.6f),
                new Vec3f(2.6f, 2.8f, 2.6f),
                isConcussive ? 0.55f : 0.95f,
                isConcussive ? 0.0f : 0.08f,
                0.35f,
                isConcussive ? 0.85f : 1.15f,
                EnumParticleModel.Quad
            );
            particles.VertexFlags = 240;
            particles.SelfPropelled = true;
            byEntity.World.SpawnParticles(particles);

            string soundPath = isConcussive ? "game:sounds/effect/toolbreak" : "game:sounds/effect/mediumexplosion";
            byEntity.World.PlaySoundAt(new AssetLocation(soundPath), origin.X, origin.Y, origin.Z, null, true, 28f);

            var entities = byEntity.World.GetEntitiesAround(origin, (float)radius, (float)radius, e =>
                e != null && e.Alive && e.EntityId != byEntity.EntityId && e is not EntityPlayer);

            int affected = 0;
            int grounded = 0;
            foreach (var target in entities)
            {
                // Safety: never blast bonded companions or friendly villagers/traders/residents/tamewolves!
                if (BlockEntitySnareTrap.IsProtectedFriendly(target)) continue;

                double dist = origin.DistanceTo(target.Pos.XYZ);
                float falloff = GameMath.Clamp(1.0f - (float)(dist / (radius + 0.8)), 0.35f, 1.0f);

                var src = new DamageSource
                {
                    Source = EnumDamageSource.Explosion,
                    Type = EnumDamageType.Crushing,
                    SourceEntity = byEntity,
                    CauseEntity = byEntity,
                    HitPosition = new Vec3d(0, (target.SelectionBox?.Y2 ?? 1.0f) * 0.78, 0)
                };
                target.ReceiveDamage(src, baseDamage * falloff);
                affected++;

                var combat = target.GetBehavior<EntityBehaviorMonsterCombat>();
                if (combat != null)
                {
                    if (isConcussive)
                    {
                        combat.ApplyOrdnanceStagger(3.2);
                        if (target.Properties?.Habitat == EnumHabitat.Air)
                        {
                            combat.ApplyAerialGrounding(8.5);
                            combat.ApplyBladderVent(8.5);
                            grounded++;
                        }
                    }
                    else
                    {
                        combat.ApplyOrdnanceStagger(2.0);
                    }
                }
            }

            if (player != null)
            {
                if (isConcussive)
                {
                    string extra = grounded > 0 ? $" Grounded {grounded} airborne monster(s)!" : "";
                    player.SendMessage(0, $"[Fang & Forge] Concussive Flash-Charge stunned {affected} target(s)!{extra}", EnumChatType.Notification);
                }
                else
                {
                    player.SendMessage(0, $"[Fang & Forge] Blast Barrel detonated — blasted {affected} wild monster(s) with heavy armor-cracking force!", EnumChatType.Notification);
                }
            }
        }

        public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {
            base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
            string kind = Variant != null && Variant.TryGetValue("kind", out var k) ? k : "barrel";
            if (string.Equals(kind, "concussive", StringComparison.OrdinalIgnoreCase))
            {
                dsc.AppendLine("Hunter Ordnance: Acoustic flash-charge (no block damage).");
                dsc.AppendLine("Grounds flying monsters for 8.5s & staggers wild beasts within 7 blocks.");
            }
            else
            {
                dsc.AppendLine("Hunter Ordnance: Black-powder barrel bomb (no block damage).");
                dsc.AppendLine("Deals heavy Crushing blast damage to crack tough carapaces & stagger monsters.");
            }
        }
    }

    /// <summary>
    /// FF-SPEC-14: Persistent Mechanical Spring-Jaw Snare Trap (`fangforge:snaretrap`).
    /// Arms automatically on placement; snaps shut on any wild beast/monster stepping within 1.5 blocks
    /// (strictly ignoring players, villagers, traders, and bonded companions!), dealing Pierce limb damage
    /// and a 6.0s Topple + Aerial Grounding window. Persists Armed/Sprung state across save/reload;
    /// right-click a sprung trap to re-arm cleanly.
    /// </summary>
    public sealed class BlockSnareTrap : Block
    {
        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
        {
            if (blockSel?.Position == null || byPlayer == null)
                return base.OnBlockInteractStart(world, byPlayer, blockSel);

            if (world.BlockAccessor.GetBlockEntity(blockSel.Position) is not BlockEntitySnareTrap be)
                return base.OnBlockInteractStart(world, byPlayer, blockSel);

            return be.OnInteract(byPlayer);
        }
    }

    public sealed class BlockEntitySnareTrap : BlockEntity
    {
        public bool Armed { get; private set; } = true;
        public int SprungCount { get; private set; }

        public override void Initialize(ICoreAPI api)
        {
            base.Initialize(api);
            if (api.Side == EnumAppSide.Server)
            {
                RegisterGameTickListener(OnTrapTick, 250);
            }
        }

        public bool OnInteract(IPlayer byPlayer)
        {
            if (Api == null || byPlayer == null) return false;
            var sp = byPlayer as IServerPlayer;
            if (Api.Side == EnumAppSide.Server)
            {
                if (FangForgeSystem.IsVillagerLinkDisabled(Api)) return true;
                if (!Armed)
                {
                    Armed = true;
                    MarkDirty(true);
                    Api.World.PlaySoundAt(new AssetLocation("game:sounds/effect/latch"), Pos.X + 0.5, Pos.Y + 0.2, Pos.Z + 0.5, null, true, 16f);
                    sp?.SendMessage(0, "[Fang & Forge] Spring-Jaw Snare Trap re-armed!", EnumChatType.Notification);
                }
                else
                {
                    sp?.SendMessage(0, "[Fang & Forge] Snare Trap is ARMED and ready for wild quarries.", EnumChatType.Notification);
                }
            }
            return true;
        }

        void OnTrapTick(float dt) => TrySpringNow();

        /// <summary>Checks for any wild quarry within 1.5 blocks; returns true if the trap snapped shut.</summary>
        public bool TrySpringNow()
        {
            if (!Armed || Api?.Side != EnumAppSide.Server || Api.World == null) return false;
            if (FangForgeSystem.IsVillagerLinkDisabled(Api)) return false;
            var center = Pos.ToVec3d().Add(0.5, 0.35, 0.5);
            var cands = Api.World.GetEntitiesAround(center, 1.55f, 1.55f, e =>
                e is EntityAgent && e.Alive && e is not EntityPlayer &&
                e.GetBehavior<EntityBehaviorHealth>() != null);

            foreach (var target in cands)
            {
                if (IsProtectedFriendly(target)) continue;

                Armed = false;
                SprungCount++;
                MarkDirty(true);

                target.ReceiveDamage(new DamageSource
                {
                    Source = EnumDamageSource.Block,
                    Type = EnumDamageType.PiercingAttack,
                    HitPosition = new Vec3d(0, 0.25, 0)
                }, 10.0f);
                target.Pos.Motion.Mul(0.15);

                var combat = target.GetBehavior<EntityBehaviorMonsterCombat>();
                if (combat != null)
                {
                    combat.ApplyOrdnanceStagger(6.0);
                    if (target.Properties?.Habitat == EnumHabitat.Air)
                    {
                        combat.ApplyAerialGrounding(6.0);
                    }
                }

                Api.World.PlaySoundAt(new AssetLocation("fangforge:sounds/combat/part-break"), center.X, center.Y, center.Z, null, true, 24f);
                var sparks = new SimpleParticleProperties(
                    20, 28, ColorUtil.ToRgba(240, 238, 224, 178),
                    center.AddCopy(-0.3, 0, -0.3), center.AddCopy(0.3, 0.6, 0.3),
                    new Vec3f(-1.4f, 0.7f, -1.4f), new Vec3f(1.4f, 1.8f, 1.4f),
                    0.55f, 0.35f, 0.16f, 0.30f, EnumParticleModel.Quad
                );
                Api.World.SpawnParticles(sparks);
                return true;
            }
            return false;
        }

        internal static bool IsProtectedFriendly(Entity target)
        {
            if (target is not EntityAgent || target is EntityPlayer || target.GetBehavior<EntityBehaviorHealth>() == null)
                return true;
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
            return code.Contains("trader") || code.Contains("villager") || code.Contains("resident") ||
                   code.Contains("kinandcraft") || code.Contains("hacked") || code.Contains("tamed") || code.Contains("tamewolf");
        }

        public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc)
        {
            base.GetBlockInfo(forPlayer, dsc);
            if (FangForgeSystem.IsVillagerLinkDisabled(Api)) return;
            dsc.AppendLine(Armed
                ? "Status: ARMED (snaps shut on wild beasts/monsters; ignores players & bonded companions)"
                : "Status: SPRUNG (right-click to re-arm)");
        }

        public override void ToTreeAttributes(ITreeAttribute tree)
        {
            base.ToTreeAttributes(tree);
            tree.SetBool("armed", Armed);
            tree.SetInt("sprungCount", SprungCount);
        }

        public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldForResolving)
        {
            base.FromTreeAttributes(tree, worldForResolving);
            Armed = tree.GetBool("armed", true);
            SprungCount = tree.GetInt("sprungCount", 0);
        }
    }

    /// <summary>
    /// FF-SPEC-14: Weighted Iron Hunter's Bola (`fangforge:bola-iron`).
    /// Thrown physical restraint (zero player magic) that tangles limbs &amp; grounds wild quarries
    /// up to 14 blocks ahead (5.5s stagger + 7.5s aerial grounding), strictly refusing bonded companions.
    /// </summary>
    public sealed class ItemHunterBola : Item
    {
        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handling)
        {
            if (!firstEvent || slot?.Itemstack == null || byEntity == null) return;
            handling = EnumHandHandling.PreventDefault;
            if (byEntity.World.Side != EnumAppSide.Server) return;
            if (FangForgeSystem.IsVillagerLinkDisabled(byEntity.Api)) return;

            var player = (byEntity as EntityPlayer)?.Player as IServerPlayer;
            Entity target = entitySel?.Entity;
            if (target != null && (target is not EntityAgent || target is EntityPlayer || target.GetBehavior<EntityBehaviorHealth>() == null))
            {
                if (target is EntityPlayer)
                {
                    player?.SendMessage(0, "[Fang & Forge] Bola withheld — will not entangle other players.", EnumChatType.Notification);
                    return;
                }
                target = null;
            }
            if (target == null)
            {
                Vec3d eye = byEntity.Pos.XYZ.Add(byEntity.LocalEyePos);
                Vec3f view = byEntity.Pos.GetViewVector();
                var dir = new Vec3d(view.X, view.Y, view.Z).Normalize();
                var nearby = byEntity.World.GetEntitiesAround(eye.AddCopy(dir.X * 7.0, dir.Y * 7.0, dir.Z * 7.0), 8.5f, 8.5f,
                    e => e is EntityAgent && e.Alive && e.EntityId != byEntity.EntityId && e is not EntityPlayer &&
                         e.GetBehavior<EntityBehaviorHealth>() != null);
                double bestScore = double.MaxValue;
                foreach (var cand in nearby)
                {
                    Vec3d toC = cand.Pos.XYZ.Add(0, (cand.SelectionBox?.Y2 ?? 1.0f) * 0.5, 0).SubCopy(eye);
                    double dist = toC.Length();
                    if (dist < 0.5 || dist > 14.5) continue;
                    double dot = toC.Dot(dir) / dist;
                    if (dot < 0.86) continue;
                    double perp = Math.Sqrt(Math.Max(0.0, 1.0 - dot * dot)) * dist;
                    if (perp < 2.2 && dist < bestScore)
                    {
                        bestScore = dist;
                        target = cand;
                    }
                }
            }

            if (target == null)
            {
                player?.SendMessage(0, "[Fang & Forge] Bola missed — aim directly at a wild beast or low-flying monster (14m range).", EnumChatType.Notification);
                return;
            }

            if (BlockEntitySnareTrap.IsProtectedFriendly(target))
            {
                player?.SendMessage(0, "[Fang & Forge] Bola withheld — will not entangle bonded companions or villagers.", EnumChatType.Notification);
                return;
            }

            if (player == null || player.WorldData.CurrentGameMode != EnumGameMode.Creative)
            {
                slot.TakeOut(1);
                slot.MarkDirty();
            }

            target.ReceiveDamage(new DamageSource
            {
                Source = EnumDamageSource.Player,
                Type = EnumDamageType.BluntAttack,
                SourceEntity = byEntity,
                CauseEntity = byEntity,
                HitPosition = new Vec3d(0, 0.35, 0)
            }, 3.5f);
            target.Pos.Motion.Mul(0.18);

            var combat = target.GetBehavior<EntityBehaviorMonsterCombat>();
            if (combat != null)
            {
                combat.ApplyOrdnanceStagger(5.5);
                if (target.Properties?.Habitat == EnumHabitat.Air)
                {
                    combat.ApplyAerialGrounding(7.5);
                }
            }

            byEntity.World.PlaySoundAt(new AssetLocation("game:sounds/effect/toolbreak"), target, null, true, 20f);
            player?.SendMessage(0, $"[Fang & Forge] Weighted Bola entangled {target.GetName()}! (Toppled 5.5s)", EnumChatType.Notification);
        }

        public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {
            base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
            dsc.AppendLine("Physical Hunter Restraint (Zero Player Magic)");
            dsc.AppendLine("Right-click to hurl up to 14m: tangles limbs (5.5s topple) & grounds wild flyers (7.5s).");
        }
    }
}
