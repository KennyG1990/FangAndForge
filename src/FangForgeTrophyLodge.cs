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
        public double RecordDay { get; private set; }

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
                        ev.SetDouble("day", RecordDay);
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
                RecordDay = attr.GetDouble("fangforgeRecordDay", Api?.World?.Calendar?.TotalDays ?? 0.0);
            }
            else
            {
                RecordSpecies = singleStack.Collectible?.Code?.ToString() ?? "trophy";
                RecordCrown = "trophy";
                RecordScale = 1.0f;
                RecordLength = 0.0f;
                RecordHunter = fallbackHunter;
                RecordDay = Api?.World?.Calendar?.TotalDays ?? 0.0;
            }
        }

        sealed class MountedMeshCache
        {
            public readonly string Key;
            public readonly MeshData Mesh;
            public MountedMeshCache(string key, MeshData mesh)
            {
                Key = key;
                Mesh = mesh;
            }
        }

        volatile MountedMeshCache mountedMeshCache;
        volatile bool meshRebuildQueued;
        volatile bool isUnloaded;

        public override void Initialize(ICoreAPI api)
        {
            base.Initialize(api);
            isUnloaded = false;
            meshRebuildQueued = false;
            if (api is ICoreClientAPI capi && HasTrophy)
            {
                RebuildMountedMesh(capi);
            }
        }

        public override void OnBlockUnloaded()
        {
            isUnloaded = true;
            mountedMeshCache = null;
            base.OnBlockUnloaded();
        }

        public override void OnBlockRemoved()
        {
            isUnloaded = true;
            mountedMeshCache = null;
            base.OnBlockRemoved();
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
            RecordDay = 0.0;
            mountedMeshCache = null;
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
            string dayTag = RecordDay > 0.01 ? $" · Day {(int)Math.Floor(RecordDay) + 1}" : "";
            if (RecordLength > 0.01f)
            {
                return $"{RecordSpecies} · {RecordCrown.ToUpperInvariant()} ({RecordScale:0.00}× · ~{RecordLength:0.0} blocks) · Hunter: {RecordHunter}{dayTag}";
            }
            return $"{RecordItemName} · Mounted by {RecordHunter}{dayTag}";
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
            string dayTag = RecordDay > 0.01 ? $" · Day {(int)Math.Floor(RecordDay) + 1}" : "";
            dsc.AppendLine($"Hunter: {RecordHunter}{dayTag} (Shift+RMB to retrieve)");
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

        public static string NormalizeShapePath(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath)) return null;
            string trimmed = rawPath.Trim();
            int colon = trimmed.IndexOf(':');
            string domain = colon > 0 ? trimmed.Substring(0, colon) : "fangforge";
            string path = colon > 0 ? trimmed.Substring(colon + 1) : trimmed;
            path = path.TrimStart(':', '/');
            if (string.IsNullOrWhiteSpace(path)) return null;
            if (!path.StartsWith("shapes/", StringComparison.OrdinalIgnoreCase))
                path = "shapes/" + path;
            if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                path += ".json";
            return domain + ":" + path;
        }

        string BuildMeshKey()
        {
            string side = Block?.Variant != null && Block.Variant.TryGetValue("side", out var s) ? s : "north";
            string itemCode = MountedStack?.Collectible?.Code?.ToString() ?? "";
            return $"{itemCode}|{RecordCrown ?? ""}|{side}";
        }

        void RebuildMountedMesh(ICoreClientAPI capi)
        {
            meshRebuildQueued = false;
            if (capi == null || isUnloaded || !HasTrophy || Block == null)
            {
                mountedMeshCache = null;
                return;
            }

            string key = BuildMeshKey();
            var existing = mountedMeshCache;
            if (existing != null && existing.Key == key && existing.Mesh != null)
                return;

            string side = Block.Variant != null && Block.Variant.TryGetValue("side", out var s) ? s : "north";
            float rotY = side switch
            {
                "east" => 270f * GameMath.DEG2RAD,
                "south" => 180f * GameMath.DEG2RAD,
                "west" => 90f * GameMath.DEG2RAD,
                _ => 0f
            };

            string itemCode = MountedStack?.Collectible?.Code?.ToString() ?? "";
            var reg = FangForgeSystem.GetRegistry(capi);
            TrophyDef tdef = (!string.IsNullOrEmpty(itemCode) && reg != null && reg.Trophies.TryGetValue(itemCode, out var found))
                ? found
                : null;

            string crownLower = (RecordCrown ?? "").ToLowerInvariant();
            bool hasStampedCrown = crownLower is "gold" or "ancient" or "mini" or "silver";
            string customShapePath = tdef != null ? NormalizeShapePath(tdef.MountShape) : null;
            bool isRedundantBasePlaque = customShapePath != null
                && customShapePath.EndsWith("shapes/block/trophyplaque.json", StringComparison.OrdinalIgnoreCase);
            bool isVanillaCrestShape = customShapePath != null
                && customShapePath.Contains("shapes/block/trophycrest-", StringComparison.OrdinalIgnoreCase);

            // Prefer custom 3D TrophyDef mountShape for modded/registered trophies (and unstamped vanilla trophies),
            // while stamped Crown records still display their exact Gold/Silver Crown crest!
            Shape chosenShape = null;
            string chosenPath = null;
            bool useShapeTexSource = false;
            float scale = 1.0f;
            float offsetY = 0.0f;
            if (customShapePath != null && !isRedundantBasePlaque && (!isVanillaCrestShape || !hasStampedCrown))
            {
                chosenShape = Shape.TryGet(capi, customShapePath);
                if (chosenShape != null)
                {
                    chosenPath = customShapePath;
                    useShapeTexSource = !isVanillaCrestShape;
                    if (tdef != null)
                    {
                        scale = tdef.MountScale > 0.05f ? tdef.MountScale : 1.0f;
                        offsetY = tdef.OffsetY;
                    }
                }
            }

            if (chosenShape == null)
            {
                string tier = crownLower switch
                {
                    "gold" or "ancient" or "mini" => "gold",
                    "silver" => "silver",
                    _ => "standard"
                };
                chosenPath = $"fangforge:shapes/block/trophycrest-{tier}.json";
                chosenShape = Shape.TryGet(capi, chosenPath);
                useShapeTexSource = false;
            }

            if (chosenShape == null)
            {
                mountedMeshCache = new MountedMeshCache(key, null);
                return;
            }

            MeshData mesh;
            if (useShapeTexSource)
            {
                var texSource = new ShapeTextureSource(capi, chosenShape, chosenPath);
                bool ShapeDefinesKey(string texKey) =>
                    chosenShape.Textures != null && chosenShape.Textures.ContainsKey(texKey);

                IDictionary<string, CompositeTexture> itemTex = MountedStack?.Collectible is Block mb
                    ? mb.Textures
                    : (MountedStack?.Collectible as Item)?.Textures;
                if (itemTex != null)
                {
                    foreach (var kv in itemTex)
                    {
                        if (kv.Value != null && !ShapeDefinesKey(kv.Key) && !texSource.textures.ContainsKey(kv.Key))
                            texSource.textures[kv.Key] = kv.Value;
                    }
                }
                if (Block.Textures != null)
                {
                    foreach (var kv in Block.Textures)
                    {
                        if (kv.Value != null && !ShapeDefinesKey(kv.Key) && !texSource.textures.ContainsKey(kv.Key))
                            texSource.textures[kv.Key] = kv.Value;
                    }
                }
                capi.Tesselator.TesselateShape("fangforge-trophy", chosenShape, out mesh, texSource);
            }
            else
            {
                capi.Tesselator.TesselateShape(Block, chosenShape, out mesh);
            }

            if (mesh != null)
            {
                if (Math.Abs(scale - 1.0f) > 0.001f)
                {
                    mesh.Scale(new Vec3f(0.5f, 0.5f, 0.5f), scale, scale, scale);
                }
                if (Math.Abs(offsetY) > 0.001f)
                {
                    mesh.Translate(0f, offsetY, 0f);
                }
                if (Math.Abs(rotY) > 0.001f)
                {
                    mesh.Rotate(new Vec3f(0.5f, 0.5f, 0.5f), 0f, rotY, 0f);
                }
            }

            mountedMeshCache = new MountedMeshCache(key, mesh);
        }

        public override bool OnTesselation(ITerrainMeshPool mesher, ITesselatorAPI tesselator)
        {
            if (HasTrophy && Api is ICoreClientAPI capi && mesher != null)
            {
                string wantKey = BuildMeshKey();
                var cache = mountedMeshCache;
                if (cache != null && cache.Key == wantKey)
                {
                    if (cache.Mesh != null)
                    {
                        mesher.AddMeshData(cache.Mesh);
                    }
                }
                else if (!meshRebuildQueued && !isUnloaded)
                {
                    // Never invoke ShapeTextureSource / BlockTextureAtlas mutation on the background chunk-tesselation thread!
                    meshRebuildQueued = true;
                    capi.Event.EnqueueMainThreadTask(() =>
                    {
                        meshRebuildQueued = false;
                        if (isUnloaded || Api is not ICoreClientAPI liveApi) return;
                        RebuildMountedMesh(liveApi);
                        MarkDirty(true);
                    }, "fangforge-trophy-mesh");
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
                tree.SetDouble("recDay", RecordDay);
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
                tree.RemoveAttribute("recDay");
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
                RecordDay = tree.GetDouble("recDay", 0.0);
                if (Api is ICoreClientAPI capi)
                {
                    RebuildMountedMesh(capi);
                }
                else
                {
                    mountedMeshCache = null;
                }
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
    /// Lv 1-5 armor upgrades, Trophy Jewel socketing (weapons &amp; Lv 3+ armor), or non-destructive
    /// Jewel extraction with durability preservation.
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

            // Armor Lv 1 -> 5 upgrade, Lv 3+ Trophy Jewel socketing, and Chisel jewel extraction
            int lv = CollectibleBehaviorFangArmor.GetLevel(mainStack);
            string armorSocket = CollectibleBehaviorFangArmor.GetSocket(mainStack);
            if (offStack == null)
            {
                string sockLabel = lv < 3
                    ? "Socket Locked (Lv 3+)"
                    : (string.IsNullOrEmpty(armorSocket) ? "Socket 0/1" : $"Socket 1/1 ({CollectibleBehaviorFangWeapon.FormatJewelName(armorSocket, FangForgeSystem.GetRegistry(Api))})");
                sp?.SendMessage(0,
                    $"[Hunter's Anvil] {mainStack.GetName()} — Upgrade Lv {lv}/5 · {sockLabel}. Hold an Armor Sphere, Trophy Jewel, or Chisel in your off-hand and right-click!",
                    EnumChatType.Notification);
                return true;
            }

            if (isChisel)
            {
                if (string.IsNullOrEmpty(armorSocket))
                {
                    sp?.SendMessage(0, $"[Hunter's Anvil] {mainStack.GetName()} has no socketed Trophy Jewel to extract.", EnumChatType.Notification);
                    return true;
                }
                var poppedItem = Api.World.GetItem(new AssetLocation(armorSocket));
                if (poppedItem == null)
                {
                    sp?.SendMessage(0, $"[Hunter's Anvil] Could not resolve socketed armor jewel item ({armorSocket}).", EnumChatType.Notification);
                    return true;
                }
                mainStack.Attributes.RemoveAttribute(CollectibleBehaviorFangArmor.AttrArmorSocket);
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
                FinishForgeFx(sp, $"Extracted {extracted.GetName()} cleanly from {mainStack.GetName()}!");
                return true;
            }

            if (isJewel)
            {
                if (!CollectibleBehaviorFangArmor.CanSocketJewel(Api, mainStack, offCode, out string denyReason))
                {
                    sp?.SendMessage(0, $"[Hunter's Anvil] {denyReason}", EnumChatType.Notification);
                    return true;
                }
                mainStack.Attributes.SetString(CollectibleBehaviorFangArmor.AttrArmorSocket, offCode);
                mainSlot.MarkDirty();

                ConsumeOffhand(byPlayer, offSlot);
                FinishForgeFx(sp, $"Socketed {offStack.GetName()} into {mainStack.GetName()} (Armor Socket 1/1)!");
                return true;
            }

            if (!isSphere)
            {
                sp?.SendMessage(0, "[Hunter's Anvil] Armor pieces accept Armor Spheres (Lv 1-5), Trophy Jewels (Lv 3+ socket), or a Chisel (Extract jewel).", EnumChatType.Notification);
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
            if (FangForgeSystem.IsVillagerLinkDisabled(Api)) return;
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

    /// <summary>
    /// Horror-Brass Ward Lantern (`fangforge:trophyblock-horrorward`):
    ///   - Reduces temporal stability drain/deficit by 30% within a 10-block radius via VS's native
    ///     `SystemTemporalStability.OnGetTemporalStability` hook (zero Harmony).
    ///   - Chimes softly and warns nearby hunters 3 in-game hours before a Temporal Storm arrives!
    /// </summary>
    public sealed class BlockHorrorWard : Block
    {
        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
        {
            if (blockSel?.Position == null || byPlayer == null)
                return base.OnBlockInteractStart(world, byPlayer, blockSel);

            if (world.BlockAccessor.GetBlockEntity(blockSel.Position) is not BlockEntityHorrorWard be)
                return base.OnBlockInteractStart(world, byPlayer, blockSel);

            return be.OnWardInteract(byPlayer);
        }
    }

    public sealed class BlockEntityHorrorWard : BlockEntity
    {
        public const double WardRadius = 10.0;
        public const double WardRadiusSq = WardRadius * WardRadius;
        public const double StormWarnHours = 3.0;
        public const float StabilityDrainReduction = 0.30f;

        static readonly object WardLock = new();
        static readonly HashSet<BlockPos> ServerWards = new();
        static readonly HashSet<BlockPos> ClientWards = new();

        double lastWarnedStormDay = -1.0;
        long tickListenerId;
        bool registered;
        EnumAppSide registeredSide;

        public double LastWarnedStormDay => lastWarnedStormDay;

        static HashSet<BlockPos> GetWardSet(EnumAppSide side) =>
            side == EnumAppSide.Client ? ClientWards : ServerWards;

        public static int GetActiveWardCount(EnumAppSide side = EnumAppSide.Server)
        {
            lock (WardLock) { return GetWardSet(side).Count; }
        }

        public static void ClearWards(EnumAppSide side)
        {
            lock (WardLock) { GetWardSet(side).Clear(); }
        }

        public static bool IsNearActiveWard(EnumAppSide side, double x, double y, double z)
        {
            // VS 1.22 encodes non-zero dimensions in Y as dim * 32768 + localY
            int queryDim = y >= 32768.0 ? (int)(y / 32768.0) : 0;
            double localY = y - queryDim * 32768.0;
            lock (WardLock)
            {
                var set = GetWardSet(side);
                if (set.Count == 0) return false;
                foreach (var p in set)
                {
                    if (p.dimension != queryDim) continue;
                    double dx = (p.X + 0.5) - x;
                    double dy = (p.Y + 0.5) - localY;
                    double dz = (p.Z + 0.5) - z;
                    if (dx * dx + dy * dy + dz * dz <= WardRadiusSq)
                        return true;
                }
            }
            return false;
        }

        public static float ApplyTemporalWard(ICoreAPI api, float stability, double x, double y, double z)
        {
            if (api == null || stability >= 1.0f || FangForgeSystem.IsVillagerLinkDisabled(api)) return stability;
            if (!IsNearActiveWard(api.Side, x, y, z)) return stability;
            return Math.Min(1.0f, stability + (1.0f - stability) * StabilityDrainReduction);
        }

        public override void Initialize(ICoreAPI api)
        {
            base.Initialize(api);
            if (api != null && !FangForgeSystem.IsVillagerLinkDisabled(api))
            {
                registeredSide = api.Side;
                lock (WardLock) { GetWardSet(registeredSide).Add(Pos.Copy()); }
                registered = true;
                if (api.Side == EnumAppSide.Server)
                {
                    tickListenerId = RegisterGameTickListener(OnWardTick, 4000);
                }
            }
        }

        void Unregister()
        {
            if (tickListenerId != 0)
            {
                UnregisterGameTickListener(tickListenerId);
                tickListenerId = 0;
            }
            if (registered)
            {
                lock (WardLock) { GetWardSet(registeredSide).Remove(Pos); }
                registered = false;
            }
        }

        public override void OnBlockRemoved()
        {
            Unregister();
            base.OnBlockRemoved();
        }

        public override void OnBlockUnloaded()
        {
            Unregister();
            base.OnBlockUnloaded();
        }

        void OnWardTick(float dt)
        {
            if (Api?.Side != EnumAppSide.Server || FangForgeSystem.IsVillagerLinkDisabled(Api)) return;
            EvaluateStormWarning(out _, out _, emitChime: true);
        }

        public bool EvaluateStormWarning(out double hoursUntilStorm, out bool stormActive, bool emitChime = true)
        {
            hoursUntilStorm = -1.0;
            stormActive = false;
            var tempSys = Api?.ModLoader?.GetModSystem<Vintagestory.GameContent.SystemTemporalStability>();
            var sd = tempSys?.StormData;
            if (sd == null) return false;

            stormActive = sd.nowStormActive;
            if (stormActive) return false;

            double nowDays = Api?.World?.Calendar?.TotalDays ?? 0.0;
            double hoursPerDay = Math.Max(1.0, Api?.World?.Calendar?.HoursPerDay ?? 24.0);
            if (sd.nextStormTotalDays <= nowDays) return false;

            hoursUntilStorm = (sd.nextStormTotalDays - nowDays) * hoursPerDay;
            if (hoursUntilStorm > StormWarnHours) return false;

            if (emitChime && Api is ICoreServerAPI sapi && Math.Abs(lastWarnedStormDay - sd.nextStormTotalDays) > 0.01)
            {
                lastWarnedStormDay = sd.nextStormTotalDays;
                MarkDirty(true);

                sapi.World.PlaySoundAt(
                    new AssetLocation("game:sounds/effect/receptionbell"),
                    Pos.X + 0.5, Pos.Y + 0.5, Pos.Z + 0.5, null, true, 24f);

                var pulse = new SimpleParticleProperties(
                    16, 24, ColorUtil.ToRgba(235, 196, 134, 255),
                    Pos.ToVec3d().Add(0.15, 0.2, 0.15),
                    Pos.ToVec3d().Add(0.85, 0.95, 0.85),
                    new Vec3f(-0.35f, 0.25f, -0.35f),
                    new Vec3f(0.35f, 0.85f, 0.35f),
                    0.95f, -0.02f, 0.18f, 0.35f, EnumParticleModel.Quad
                );
                pulse.VertexFlags = 240;
                sapi.World.SpawnParticles(pulse);

                double warnRadiusSq = 16.0 * 16.0;
                foreach (var pl in sapi.World.AllOnlinePlayers)
                {
                    if (pl is not IServerPlayer sp || sp.Entity == null || sp.Entity.Pos.Dimension != Pos.dimension) continue;
                    double dx = sp.Entity.Pos.X - (Pos.X + 0.5);
                    double dy = sp.Entity.Pos.Y - (Pos.Y + 0.5);
                    double dz = sp.Entity.Pos.Z - (Pos.Z + 0.5);
                    if (dx * dx + dy * dy + dz * dz <= warnRadiusSq)
                    {
                        sp.SendMessage(0,
                            $"[Horror-Brass Ward] The ward lantern chimes — a Temporal Storm approaches in ~{hoursUntilStorm:0.0} hour(s)!",
                            EnumChatType.Notification);
                    }
                }

                var ev = new TreeAttribute();
                ev.SetInt("x", Pos.X);
                ev.SetInt("y", Pos.Y);
                ev.SetInt("z", Pos.Z);
                ev.SetDouble("hoursUntilStorm", hoursUntilStorm);
                ev.SetDouble("nextStormTotalDays", sd.nextStormTotalDays);
                sapi.Event.PushEvent("fangforge:ward-storm-warning", ev);
                return true;
            }
            return false;
        }

        public bool OnWardInteract(IPlayer byPlayer)
        {
            if (Api == null || byPlayer == null) return false;
            if (Api.Side != EnumAppSide.Server) return true;
            if (FangForgeSystem.IsVillagerLinkDisabled(Api)) return true;

            EvaluateStormWarning(out double hoursUntil, out bool stormActive, emitChime: true);
            var sp = byPlayer as IServerPlayer;
            string status;
            if (stormActive)
                status = "TEMPORAL STORM ACTIVE — Ward holding (-30% stability drain within 10 blocks)!";
            else if (hoursUntil > 0.0 && hoursUntil <= StormWarnHours)
                status = $"WARNING: Temporal Storm approaching in ~{hoursUntil:0.0} hour(s)!";
            else if (hoursUntil > 0.0)
                status = $"Skies calm — next Temporal Storm in ~{hoursUntil / Math.Max(1.0, Api.World?.Calendar?.HoursPerDay ?? 24.0):0.0} day(s).";
            else
                status = "Skies calm — no approaching Temporal Storm detected.";

            sp?.SendMessage(0, $"[Horror-Brass Ward] Active (-30% stability drain within 10 blocks). {status}", EnumChatType.Notification);
            return true;
        }

        public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc)
        {
            base.GetBlockInfo(forPlayer, dsc);
            if (FangForgeSystem.IsVillagerLinkDisabled(Api)) return;
            dsc.AppendLine("Temporal Ward: -30% temporal stability drain within 10 blocks (chimes 3h before Temporal Storms)");
            var tempSys = Api?.ModLoader?.GetModSystem<Vintagestory.GameContent.SystemTemporalStability>();
            var sd = tempSys?.StormData;
            if (sd != null)
            {
                if (sd.nowStormActive)
                {
                    dsc.AppendLine("Ward Status: TEMPORAL STORM ACTIVE");
                }
                else
                {
                    double nowDays = Api?.World?.Calendar?.TotalDays ?? 0.0;
                    double hoursPerDay = Math.Max(1.0, Api?.World?.Calendar?.HoursPerDay ?? 24.0);
                    double hoursUntil = (sd.nextStormTotalDays - nowDays) * hoursPerDay;
                    if (hoursUntil > 0.0 && hoursUntil <= StormWarnHours)
                        dsc.AppendLine($"Ward Status: STORM APPROACHING (~{hoursUntil:0.0}h)");
                    else if (hoursUntil > 0.0)
                        dsc.AppendLine($"Ward Status: Calm (~{hoursUntil / hoursPerDay:0.0}d to next storm)");
                }
            }
        }

        public override void ToTreeAttributes(ITreeAttribute tree)
        {
            base.ToTreeAttributes(tree);
            tree.SetDouble("lastWarnedStormDay", lastWarnedStormDay);
        }

        public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldForResolving)
        {
            base.FromTreeAttributes(tree, worldForResolving);
            lastWarnedStormDay = tree.GetDouble("lastWarnedStormDay", -1.0);
        }
    }
}
