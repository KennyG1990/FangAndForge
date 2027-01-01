using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace FangAndForge
{
    /// <summary>
    /// Wall-mounted persistent Crown Trophy Plaque (`fangforge:trophyplaque-*`).
    /// Right-click with any Crown-stamped Fang &amp; Forge hunt material (or registered trophy item)
    /// to mount it and display its exact Hunt Record (species, Crown tier, scale, length, hunter)
    /// persistently across save/reload. Tap RMB with an empty hand to inspect; Shift+RMB to retrieve.
    /// </summary>
    public sealed class BlockTrophyPlaque : Block
    {
        public static bool IsMountableTrophy(ICoreAPI api, ItemStack stack)
        {
            if (stack?.Collectible == null) return false;
            if (stack.Attributes != null && stack.Attributes.HasAttribute("fangforgeRecordSpecies"))
                return true;
            if (stack.Collectible.HasBehavior<CollectibleBehaviorFangTrophy>())
                return true;
            string code = stack.Collectible.Code?.ToString() ?? "";
            var reg = FangForgeSystem.GetRegistry(api);
            if (reg != null && reg.Trophies.ContainsKey(code))
                return true;
            return false;
        }

        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
        {
            if (blockSel?.Position == null || byPlayer == null)
                return base.OnBlockInteractStart(world, byPlayer, blockSel);

            if (world.BlockAccessor.GetBlockEntity(blockSel.Position) is not BlockEntityTrophyPlaque be)
                return base.OnBlockInteractStart(world, byPlayer, blockSel);

            return be.OnInteract(byPlayer);
        }
    }

    public sealed class BlockEntityTrophyPlaque : BlockEntity
    {
        public ItemStack MountedStack { get; private set; }
        public string RecordSpecies { get; private set; } = "";
        public string RecordCrown { get; private set; } = "";
        public float RecordScale { get; private set; }
        public float RecordLength { get; private set; }
        public string RecordHunter { get; private set; } = "";
        public string RecordItemName { get; private set; } = "";

        public bool HasTrophy => MountedStack != null && MountedStack.StackSize > 0;

        public bool OnInteract(IPlayer byPlayer)
        {
            if (Api == null || byPlayer == null) return false;
            var slot = byPlayer.InventoryManager?.ActiveHotbarSlot;
            var held = slot?.Itemstack;
            var sp = byPlayer as IServerPlayer;
            bool sneaking = byPlayer.Entity?.Controls?.Sneak ?? false;

            // Shift + RMB: retrieve mounted trophy cleanly
            if (sneaking && HasTrophy)
            {
                if (Api.Side == EnumAppSide.Server)
                {
                    var give = MountedStack.Clone();
                    ClearMount();
                    MarkDirty(true);
                    if (!byPlayer.InventoryManager.TryGiveItemstack(give, true))
                    {
                        Api.World.SpawnItemEntity(give, Pos.ToVec3d().Add(0.5, 0.5, 0.5));
                    }
                    Api.World.PlaySoundAt(new AssetLocation("game:sounds/player/collect1"), Pos.X + 0.5, Pos.Y + 0.5, Pos.Z + 0.5, null, true, 12f);
                    sp?.SendMessage(0, "[Fang & Forge] Retrieved trophy from Wall Plaque.", EnumChatType.Notification);
                }
                return true;
            }

            // Mount a Crown-stamped / trophy item onto an empty plaque
            if (!HasTrophy && held != null && held.StackSize > 0)
            {
                if (!BlockTrophyPlaque.IsMountableTrophy(Api, held))
                {
                    if (Api.Side == EnumAppSide.Server)
                    {
                        sp?.SendMessage(0, "[Fang & Forge] Only Crown-stamped hunt trophies or trophy materials can be mounted on a Wall Plaque.", EnumChatType.Notification);
                    }
                    return true;
                }

                if (Api.Side == EnumAppSide.Server)
                {
                    var single = held.Clone();
                    single.StackSize = 1;
                    MountStack(single, byPlayer.PlayerName ?? "Hunter");

                    if (byPlayer.WorldData?.CurrentGameMode != EnumGameMode.Creative)
                    {
                        slot.TakeOut(1);
                        slot.MarkDirty();
                    }

                    MarkDirty(true);
                    Api.World.PlaySoundAt(new AssetLocation("game:sounds/block/planks"), Pos.X + 0.5, Pos.Y + 0.5, Pos.Z + 0.5, null, true, 14f);
                    sp?.SendMessage(0, $"[Fang & Forge] Mounted {RecordItemName} on Trophy Plaque! ({FormatSummaryLine()})", EnumChatType.Notification);

                    if (Api is ICoreServerAPI sapi && !FangForgeSystem.IsVillagerLinkDisabled(sapi))
                    {
                        var ev = new TreeAttribute();
                        ev.SetString("species", RecordSpecies ?? "");
                        ev.SetString("crownTier", RecordCrown ?? "");
                        ev.SetFloat("scale", RecordScale);
                        ev.SetFloat("lengthBlocks", RecordLength);
                        ev.SetString("hunterName", RecordHunter ?? "");
                        ev.SetString("playerUid", byPlayer.PlayerUID ?? "");
                        ev.SetString("itemCode", single.Collectible?.Code?.ToString() ?? "");
                        ev.SetInt("x", Pos.X);
                        ev.SetInt("y", Pos.Y);
                        ev.SetInt("z", Pos.Z);
                        sapi.Event.PushEvent("fangforge:plaque-mounted", ev);
                    }
                }
                return true;
            }

            // Inspect mounted trophy (or empty hint)
            if (Api.Side == EnumAppSide.Server)
            {
                if (HasTrophy)
                {
                    sp?.SendMessage(0, $"[Trophy Plaque] {RecordItemName} — {FormatSummaryLine()} (Shift+RMB to retrieve)", EnumChatType.Notification);
                }
                else
                {
                    sp?.SendMessage(0, "[Trophy Plaque] Empty. Right-click with any Crown-stamped hunt material to mount your Hunt Record.", EnumChatType.Notification);
                }
            }
            return true;
        }

        public void MountStack(ItemStack singleStack, string fallbackHunter)
        {
            MountedStack = singleStack;
            RecordItemName = singleStack.GetName() ?? singleStack.Collectible?.Code?.ToString() ?? "Hunt Trophy";
            var attr = singleStack.Attributes;
            if (attr != null && attr.HasAttribute("fangforgeRecordSpecies"))
            {
                RecordSpecies = attr.GetString("fangforgeRecordSpecies", "");
                RecordCrown = attr.GetString("fangforgeRecordCrown", "standard");
                RecordScale = attr.GetFloat("fangforgeRecordScale", 1.0f);
                RecordLength = attr.GetFloat("fangforgeRecordLength", 1.5f);
                RecordHunter = attr.GetString("fangforgeRecordHunter", fallbackHunter);
            }
            else
            {
                RecordSpecies = singleStack.Collectible?.Code?.ToString() ?? "trophy";
                RecordCrown = "trophy";
                RecordScale = 1.0f;
                RecordLength = 0.0f;
                RecordHunter = fallbackHunter;
            }
        }

        public void ClearMount()
        {
            MountedStack = null;
            RecordSpecies = "";
            RecordCrown = "";
            RecordScale = 0f;
            RecordLength = 0f;
            RecordHunter = "";
            RecordItemName = "";
        }

        public void DropMountedTrophy(BlockPos pos)
        {
            if (!HasTrophy || Api?.World == null) return;
            var drop = MountedStack.Clone();
            ClearMount();
            Api.World.SpawnItemEntity(drop, pos.ToVec3d().Add(0.5, 0.5, 0.5));
        }

        public string FormatSummaryLine()
        {
            if (!HasTrophy) return "Empty";
            if (RecordLength > 0.01f)
            {
                return $"{RecordSpecies} · {RecordCrown.ToUpperInvariant()} ({RecordScale:0.00}× · ~{RecordLength:0.0} blocks) · Hunter: {RecordHunter}";
            }
            return $"{RecordItemName} · Mounted by {RecordHunter}";
        }

        public void AppendTrophyInfo(StringBuilder dsc)
        {
            if (dsc == null) return;
            if (!HasTrophy)
            {
                dsc.AppendLine("Empty Trophy Plaque (RMB with Crown-stamped hunt trophy to mount)");
                return;
            }
            dsc.AppendLine($"Mounted Trophy: {RecordItemName}");
            if (RecordLength > 0.01f)
            {
                dsc.AppendLine($"Hunt Record: {RecordSpecies} · {RecordCrown.ToUpperInvariant()} ({RecordScale:0.00}× · ~{RecordLength:0.0} blocks)");
            }
            dsc.AppendLine($"Hunter: {RecordHunter} (Shift+RMB to retrieve)");
        }

        public override void OnBlockBroken(IPlayer byPlayer = null)
        {
            if (Api?.Side == EnumAppSide.Server)
            {
                DropMountedTrophy(Pos);
            }
            base.OnBlockBroken(byPlayer);
        }

        public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc)
        {
            base.GetBlockInfo(forPlayer, dsc);
            AppendTrophyInfo(dsc);
        }

        public override bool OnTesselation(ITerrainMeshPool mesher, ITesselatorAPI tesselator)
        {
            if (HasTrophy && Api is ICoreClientAPI capi && tesselator != null && mesher != null)
            {
                string tier = (RecordCrown ?? "").ToLowerInvariant() switch
                {
                    "gold" or "ancient" or "mini" => "gold",
                    "silver" => "silver",
                    _ => "standard"
                };
                var shape = Shape.TryGet(capi, $"fangforge:shapes/block/trophycrest-{tier}.json");
                if (shape != null)
                {
                    tesselator.TesselateShape(Block, shape, out MeshData mesh);
                    if (mesh != null)
                    {
                        string side = Block?.Variant != null && Block.Variant.TryGetValue("side", out var s) ? s : "north";
                        float rotY = side switch
                        {
                            "east" => 270f * GameMath.DEG2RAD,
                            "south" => 180f * GameMath.DEG2RAD,
                            "west" => 90f * GameMath.DEG2RAD,
                            _ => 0f
                        };
                        if (Math.Abs(rotY) > 0.001f)
                        {
                            mesh.Rotate(new Vec3f(0.5f, 0.5f, 0.5f), 0f, rotY, 0f);
                        }
                        mesher.AddMeshData(mesh);
                    }
                }
            }
            return base.OnTesselation(mesher, tesselator);
        }

        public override void ToTreeAttributes(ITreeAttribute tree)
        {
            base.ToTreeAttributes(tree);
            if (HasTrophy)
            {
                tree.SetItemstack("mountedStack", MountedStack);
                tree.SetString("recSpecies", RecordSpecies ?? "");
                tree.SetString("recCrown", RecordCrown ?? "");
                tree.SetFloat("recScale", RecordScale);
                tree.SetFloat("recLength", RecordLength);
                tree.SetString("recHunter", RecordHunter ?? "");
                tree.SetString("recName", RecordItemName ?? "");
            }
            else
            {
                tree.RemoveAttribute("mountedStack");
                tree.RemoveAttribute("recSpecies");
                tree.RemoveAttribute("recCrown");
                tree.RemoveAttribute("recScale");
                tree.RemoveAttribute("recLength");
                tree.RemoveAttribute("recHunter");
                tree.RemoveAttribute("recName");
            }
        }

        public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldForResolving)
        {
            base.FromTreeAttributes(tree, worldForResolving);
            var st = tree.GetItemstack("mountedStack");
            if (st != null && worldForResolving != null && st.ResolveBlockOrItem(worldForResolving))
            {
                MountedStack = st;
                RecordSpecies = tree.GetString("recSpecies", "");
                RecordCrown = tree.GetString("recCrown", "standard");
                RecordScale = tree.GetFloat("recScale", 1.0f);
                RecordLength = tree.GetFloat("recLength", 0f);
                RecordHunter = tree.GetString("recHunter", "Hunter");
                RecordItemName = tree.GetString("recName", st.GetName() ?? "Hunt Trophy");
            }
            else
            {
                ClearMount();
            }
        }
    }

    /// <summary>
    /// FF-SPEC-13: Interactive Hunter's Forge Upgrade Anvil (`fangforge:upgradeanvil`).
    /// Hold a Fang &amp; Forge weapon or armor piece in your main hand and an Armor Sphere,
    /// Trophy Jewel, or Chisel in your off-hand, then right-click the anvil to forge Rank I-IV upgrades,
    /// Lv 1-5 armor upgrades, Trophy Jewel socketing, or non-destructive Jewel extraction with durability preservation.
    /// </summary>
    public sealed class BlockUpgradeAnvil : Block
    {
        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
        {
            if (blockSel?.Position == null || byPlayer == null)
                return base.OnBlockInteractStart(world, byPlayer, blockSel);

            if (world.BlockAccessor.GetBlockEntity(blockSel.Position) is not BlockEntityUpgradeAnvil be)
                return base.OnBlockInteractStart(world, byPlayer, blockSel);

            return be.OnForgeInteract(byPlayer);
        }
    }

    public sealed class BlockEntityUpgradeAnvil : BlockEntity
    {
        public int ForgingsCompleted { get; private set; }

        public bool OnForgeInteract(IPlayer byPlayer)
        {
            if (Api == null || byPlayer?.Entity == null) return false;
            var mainSlot = byPlayer.InventoryManager?.ActiveHotbarSlot;
            var offSlot = byPlayer.Entity.LeftHandItemSlot;
            var mainStack = mainSlot?.Itemstack;
            var offStack = offSlot?.Itemstack;
            var sp = byPlayer as IServerPlayer;

            if (Api.Side != EnumAppSide.Server) return true;
            if (FangForgeSystem.IsVillagerLinkDisabled(Api)) return true;

            if (mainStack?.Collectible == null)
            {
                sp?.SendMessage(0,
                    $"[Hunter's Anvil] Hold a Fang & Forge weapon or armor piece in your main hand and an Armor Sphere, Trophy Jewel, or Chisel in your off-hand, then right-click to forge. (Total forgings: {ForgingsCompleted})",
                    EnumChatType.Notification);
                return true;
            }

            bool isWeapon = mainStack.Collectible.HasBehavior<CollectibleBehaviorFangWeapon>();
            bool isArmor = mainStack.Collectible.HasBehavior<CollectibleBehaviorFangArmor>();
            if (!isWeapon && !isArmor)
            {
                sp?.SendMessage(0,
                    "[Hunter's Anvil] Only Fang & Forge weapons and armor can be upgraded or socketed on this anvil.",
                    EnumChatType.Notification);
                return true;
            }

            string offCode = offStack?.Collectible?.Code?.ToString() ?? "";
            bool isSphere = offCode.Contains("armorsphere-", StringComparison.OrdinalIgnoreCase);
            bool isJewel = offCode.Contains(":jewel-", StringComparison.OrdinalIgnoreCase);
            bool isChisel = offStack?.Collectible?.Tool == EnumTool.Chisel
                            || (!isSphere && !isJewel && offCode.Contains("chisel", StringComparison.OrdinalIgnoreCase));

            if (isWeapon)
            {
                int rank = CollectibleBehaviorFangWeapon.GetRank(mainStack);
                var sockets = CollectibleBehaviorFangWeapon.GetSockets(mainStack);
                int maxSockets = CollectibleBehaviorFangWeapon.GetMaxSocketsForRank(Api, mainStack, rank);
                int maxMajor = CollectibleBehaviorFangWeapon.GetMaxMajorSocketsForRank(Api, mainStack, rank);

                if (offStack == null)
                {
                    string majorTag = maxMajor > 0 ? $" · {maxMajor} Major" : "";
                    sp?.SendMessage(0,
                        $"[Hunter's Anvil] {mainStack.GetName()} — Rank {rank}/4 · Sockets {sockets.Length}/{maxSockets}{majorTag}. Hold an Armor Sphere, Trophy Jewel, or Chisel in your off-hand and right-click!",
                        EnumChatType.Notification);
                    return true;
                }

                if (isChisel)
                {
                    if (sockets.Length == 0)
                    {
                        sp?.SendMessage(0, $"[Hunter's Anvil] {mainStack.GetName()} has no socketed Trophy Jewels to extract.", EnumChatType.Notification);
                        return true;
                    }
                    string poppedCode = sockets[sockets.Length - 1];
                    var poppedItem = Api.World.GetItem(new AssetLocation(poppedCode));
                    if (poppedItem == null)
                    {
                        sp?.SendMessage(0, $"[Hunter's Anvil] Could not resolve socketed jewel item ({poppedCode}).", EnumChatType.Notification);
                        return true;
                    }

                    var remaining = new string[sockets.Length - 1];
                    Array.Copy(sockets, 0, remaining, 0, remaining.Length);
                    if (remaining.Length > 0)
                        mainStack.Attributes[CollectibleBehaviorFangWeapon.AttrSockets] = new StringArrayAttribute(remaining);
                    else
                        mainStack.Attributes.RemoveAttribute(CollectibleBehaviorFangWeapon.AttrSockets);
                    mainSlot.MarkDirty();

                    if (byPlayer.WorldData?.CurrentGameMode != EnumGameMode.Creative)
                    {
                        offStack.Collectible.DamageItem(Api.World, byPlayer.Entity, offSlot, 1);
                        offSlot.MarkDirty();
                    }

                    var extracted = new ItemStack(poppedItem, 1);
                    if (!byPlayer.InventoryManager.TryGiveItemstack(extracted, true))
                    {
                        Api.World.SpawnItemEntity(extracted, Pos.ToVec3d().Add(0.5, 1.05, 0.5));
                    }
                    FinishForgeFx(sp, $"Extracted {extracted.GetName()} cleanly from {mainStack.GetName()} ({remaining.Length}/{maxSockets} sockets remaining)!");
                    return true;
                }

                if (isSphere)
                {
                    if (rank >= 4)
                    {
                        sp?.SendMessage(0, "[Hunter's Anvil] This weapon is already at maximum Rank IV (Sovereign Masterwork)!", EnumChatType.Notification);
                        return true;
                    }
                    int oldMax = Math.Max(1, mainStack.Collectible.GetMaxDurability(mainStack));
                    int oldRem = mainStack.Collectible.GetRemainingDurability(mainStack);
                    double ratio = GameMath.Clamp((double)oldRem / oldMax, 0.01, 1.0);

                    mainStack.Attributes.SetInt(CollectibleBehaviorFangWeapon.AttrRank, rank + 1);
                    int newMax = Math.Max(1, mainStack.Collectible.GetMaxDurability(mainStack));
                    mainStack.Attributes.SetInt("durability", GameMath.Clamp((int)Math.Round(newMax * ratio), 1, newMax));
                    mainSlot.MarkDirty();

                    ConsumeOffhand(byPlayer, offSlot);
                    FinishForgeFx(sp, $"Forged {mainStack.GetName()} to Rank {rank + 1}!");
                    return true;
                }

                if (isJewel)
                {
                    if (!CollectibleBehaviorFangWeapon.CanSocketJewel(Api, mainStack, offCode, out string denyReason))
                    {
                        sp?.SendMessage(0, $"[Hunter's Anvil] {denyReason}", EnumChatType.Notification);
                        return true;
                    }
                    var updated = new List<string>(sockets) { offCode };
                    mainStack.Attributes[CollectibleBehaviorFangWeapon.AttrSockets] = new StringArrayAttribute(updated.ToArray());
                    mainSlot.MarkDirty();

                    ConsumeOffhand(byPlayer, offSlot);
                    FinishForgeFx(sp, $"Socketed {offStack.GetName()} into {mainStack.GetName()} ({updated.Count}/{maxSockets} sockets)!");
                    return true;
                }

                sp?.SendMessage(0, "[Hunter's Anvil] Off-hand item must be an Armor Sphere (Rank upgrade), Trophy Jewel (Socket), or Chisel (Extract jewel).", EnumChatType.Notification);
                return true;
            }

            // Armor Lv 1 -> 5 upgrade path
            int lv = CollectibleBehaviorFangArmor.GetLevel(mainStack);
            if (offStack == null)
            {
                sp?.SendMessage(0,
                    $"[Hunter's Anvil] {mainStack.GetName()} — Upgrade Lv {lv}/5. Hold an Armor Sphere in your off-hand and right-click to temper!",
                    EnumChatType.Notification);
                return true;
            }
            if (!isSphere)
            {
                sp?.SendMessage(0, "[Hunter's Anvil] Armor pieces accept Armor Spheres in your off-hand for Lv 1-5 tempering.", EnumChatType.Notification);
                return true;
            }
            if (lv >= 5)
            {
                sp?.SendMessage(0, "[Hunter's Anvil] This armor piece is already tempered to maximum Lv 5!", EnumChatType.Notification);
                return true;
            }

            int oldAMax = Math.Max(1, mainStack.Collectible.GetMaxDurability(mainStack));
            int oldARem = mainStack.Collectible.GetRemainingDurability(mainStack);
            double aRatio = GameMath.Clamp((double)oldARem / oldAMax, 0.01, 1.0);
            mainStack.Attributes.SetInt(CollectibleBehaviorFangArmor.AttrArmorLevel, lv + 1);
            int newAMax = Math.Max(1, mainStack.Collectible.GetMaxDurability(mainStack));
            mainStack.Attributes.SetInt("durability", GameMath.Clamp((int)Math.Round(newAMax * aRatio), 1, newAMax));
            mainSlot.MarkDirty();

            ConsumeOffhand(byPlayer, offSlot);
            FinishForgeFx(sp, $"Tempered {mainStack.GetName()} to Lv {lv + 1}/5!");
            return true;
        }

        static void ConsumeOffhand(IPlayer byPlayer, ItemSlot offSlot)
        {
            if (byPlayer?.WorldData?.CurrentGameMode != EnumGameMode.Creative && offSlot != null)
            {
                offSlot.TakeOut(1);
                offSlot.MarkDirty();
            }
        }

        void FinishForgeFx(IServerPlayer sp, string msg)
        {
            ForgingsCompleted++;
            MarkDirty(true);
            Api.World.PlaySoundAt(new AssetLocation("game:sounds/effect/anvilmergehit"), Pos.X + 0.5, Pos.Y + 0.9, Pos.Z + 0.5, null, true, 20f);
            var sparks = new SimpleParticleProperties(
                18, 26, ColorUtil.ToRgba(245, 255, 198, 72),
                Pos.ToVec3d().Add(0.2, 0.85, 0.2),
                Pos.ToVec3d().Add(0.8, 1.1, 0.8),
                new Vec3f(-1.2f, 0.8f, -1.2f),
                new Vec3f(1.2f, 2.2f, 1.2f),
                0.65f, 0.35f, 0.16f, 0.32f, EnumParticleModel.Quad
            );
            sparks.VertexFlags = 240;
            Api.World.SpawnParticles(sparks);
            sp?.SendMessage(0, $"[Hunter's Anvil] {msg}", EnumChatType.Notification);
        }

        public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc)
        {
            base.GetBlockInfo(forPlayer, dsc);
            dsc.AppendLine("Hunter's Forge Bench (Main hand: Weapon/Armor · Off-hand: Armor Sphere, Trophy Jewel, or Chisel · RMB to forge/extract)");
            if (ForgingsCompleted > 0)
            {
                dsc.AppendLine($"Masterwork Forgings Completed: {ForgingsCompleted}");
            }
        }

        public override void ToTreeAttributes(ITreeAttribute tree)
        {
            base.ToTreeAttributes(tree);
            tree.SetInt("forgings", ForgingsCompleted);
        }

        public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldForResolving)
        {
            base.FromTreeAttributes(tree, worldForResolving);
            ForgingsCompleted = tree.GetInt("forgings", 0);
        }
    }
}
