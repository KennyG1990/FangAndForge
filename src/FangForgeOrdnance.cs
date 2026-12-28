using System;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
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
                // Throw forward 4.5 blocks along player aim
                double yaw = byEntity.Pos.Yaw;
                double pitch = byEntity.Pos.Pitch;
                origin = byEntity.Pos.XYZ.Add(byEntity.LocalEyePos).Add(
                    Math.Sin(yaw) * Math.Cos(pitch) * 4.5,
                    -Math.Sin(pitch) * 4.5,
                    Math.Cos(yaw) * Math.Cos(pitch) * 4.5
                );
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
                // Safety: never blast bonded companions or friendly villagers/traders!
                var harvest = target.GetBehavior<EntityBehaviorCrownHarvest>();
                if (harvest != null && harvest.IsBondedAnimal()) continue;
                string tcode = target.Code?.ToString()?.ToLowerInvariant() ?? "";
                if (tcode.Contains("trader") || tcode.Contains("villager") || tcode.Contains("hacked")) continue;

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
}
