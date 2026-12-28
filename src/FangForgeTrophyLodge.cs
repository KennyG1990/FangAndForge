using System;
using System.Text;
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
                    Api.World.PlaySoundAt(new AssetLocation("game:sounds/player/collect"), Pos.X + 0.5, Pos.Y + 0.5, Pos.Z + 0.5, null, true, 12f);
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
}
