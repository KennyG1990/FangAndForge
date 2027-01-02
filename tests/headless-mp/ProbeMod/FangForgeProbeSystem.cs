using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using FangAndForge;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace FangForgeProbe
{
    /// <summary>
    /// Test-only server probe mod activated strictly when FANGFORGE_MP_TEST=1.
    /// Allows external TCP headless multiplayer clients to seed test arenas and assert
    /// ground-truth server state over real chat-command packets without touching FangAndForge.dll.
    /// </summary>
    public sealed class FangForgeProbeSystem : ModSystem
    {
        ICoreServerAPI sapi;
        int plaqueEventCount;
        string lastPlaqueCrown = "";
        string lastPlaqueSpecies = "";
        double lastPlaqueDay;
        int carveEventCount;
        string lastCarveCrown = "";
        string lastCarveSpecies = "";
        string lastCarveGrade = "";
        int lastCarveScore;
        string lastCarveQuality = "";
        string[] lastCarveBreaks = Array.Empty<string>();
        string[] lastCarveDropped = Array.Empty<string>();
        int captureEventCount;
        string lastCaptureCrown = "";
        string lastCaptureSpecies = "";
        string lastCaptureTool = "";
        string lastCaptureGrade = "";
        int lastCaptureScore;
        string[] lastCaptureBreaks = Array.Empty<string>();
        string[] lastCaptureDropped = Array.Empty<string>();
        int wardEventCount;
        double lastWardHoursUntil;
        double lastWardNextStormDay;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Server;

        public override void StartServerSide(ICoreServerAPI api)
        {
            if (Environment.GetEnvironmentVariable("FANGFORGE_MP_TEST") != "1") return;
            sapi = api;

            api.Event.RegisterEventBusListener((string evName, ref EnumHandling handling, IAttribute data) =>
            {
                if (data is ITreeAttribute tree)
                {
                    plaqueEventCount++;
                    lastPlaqueCrown = tree.GetString("crownTier", "");
                    lastPlaqueSpecies = tree.GetString("species", "");
                    lastPlaqueDay = tree.GetDouble("day", 0.0);
                }
            }, 0.5, "fangforge:plaque-mounted");

            api.Event.RegisterEventBusListener((string evName, ref EnumHandling handling, IAttribute data) =>
            {
                if (data is ITreeAttribute tree)
                {
                    carveEventCount++;
                    lastCarveCrown = tree.GetString("crownTier", "");
                    lastCarveSpecies = tree.GetString("species", "");
                    lastCarveGrade = tree.GetString("huntGrade", "");
                    lastCarveScore = tree.GetInt("huntScore", 0);
                    lastCarveQuality = tree.GetString("killQuality", "");
                    lastCarveBreaks = (tree["breaks"] as StringArrayAttribute)?.value ?? Array.Empty<string>();
                    lastCarveDropped = (tree["droppedCodes"] as StringArrayAttribute)?.value ?? Array.Empty<string>();
                }
            }, 0.5, "fangforge:crown-carve");

            api.Event.RegisterEventBusListener((string evName, ref EnumHandling handling, IAttribute data) =>
            {
                if (data is ITreeAttribute tree)
                {
                    captureEventCount++;
                    lastCaptureCrown = tree.GetString("crownTier", "");
                    lastCaptureSpecies = tree.GetString("species", "");
                    lastCaptureTool = tree.GetString("captureTool", "");
                    lastCaptureGrade = tree.GetString("huntGrade", "");
                    lastCaptureScore = tree.GetInt("huntScore", 0);
                    lastCaptureBreaks = (tree["breaks"] as StringArrayAttribute)?.value ?? Array.Empty<string>();
                    lastCaptureDropped = (tree["droppedCodes"] as StringArrayAttribute)?.value ?? Array.Empty<string>();
                }
            }, 0.5, "fangforge:crown-capture");

            api.Event.RegisterEventBusListener((string evName, ref EnumHandling handling, IAttribute data) =>
            {
                if (data is ITreeAttribute tree)
                {
                    wardEventCount++;
                    lastWardHoursUntil = tree.GetDouble("hoursUntilStorm", -1.0);
                    lastWardNextStormDay = tree.GetDouble("nextStormTotalDays", -1.0);
                }
            }, 0.5, "fangforge:ward-storm-warning");

            api.ChatCommands.Create("ffprobe")
                .WithDescription("Fang & Forge headless multiplayer test probe")
                .RequiresPrivilege(Privilege.chat)
                .WithArgs(api.ChatCommands.Parsers.Word("seq"), api.ChatCommands.Parsers.All("cmd"))
                .HandleWith(OnProbeCommand);

            api.Logger.Notification("[ffprobe] Headless multiplayer test probe active.");
        }

        TextCommandResult OnProbeCommand(TextCommandCallingArgs args)
        {
            string seq = (string)args[0];
            string raw = ((string)args[1] ?? "").Trim();
            var caller = args.Caller.Player as IServerPlayer;
            try
            {
                object data = Dispatch(raw, caller);
                Reply(caller, seq, true, data);
            }
            catch (Exception ex)
            {
                Reply(caller, seq, false, new { error = ex.GetType().Name + ": " + ex.Message, stack = ex.StackTrace });
            }
            return TextCommandResult.Success();
        }

        void Reply(IServerPlayer caller, string seq, bool ok, object data)
        {
            string json = JsonConvert.SerializeObject(new { ok, data });
            string line = $"FFPROBE|{seq}|{json}";
            caller?.SendMessage(GlobalConstants.GeneralChatGroup, line, EnumChatType.CommandSuccess);
        }

        static double ParseD(string s) => double.Parse(s, CultureInfo.InvariantCulture);
        static float ParseF(string s) => float.Parse(s, CultureInfo.InvariantCulture);
        static int ParseI(string s) => int.Parse(s, CultureInfo.InvariantCulture);
        static long ParseL(string s) => long.Parse(s, CultureInfo.InvariantCulture);

        IServerPlayer FindPlayer(string name)
        {
            foreach (var p in sapi.World.AllOnlinePlayers)
            {
                if (p is IServerPlayer sp && string.Equals(sp.PlayerName, name, StringComparison.OrdinalIgnoreCase))
                    return sp;
            }
            throw new InvalidOperationException($"Player not online: {name}");
        }

        object Dispatch(string raw, IServerPlayer caller)
        {
            var parts = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) throw new ArgumentException("empty command");
            string op = parts[0].ToLowerInvariant();

            switch (op)
            {
                case "ping":
                {
                    var reg = FangForgeSystem.GetRegistry(sapi);
                    var cfg = FangForgeCombatManager.GetConfig(sapi);
                    return new
                    {
                        packs = reg?.Packs.Count ?? 0,
                        packIds = reg?.Packs.Select(p => p.PackId).ToArray() ?? Array.Empty<string>(),
                        dropProfiles = reg?.DropProfiles.Count ?? 0,
                        armorSets = reg?.ArmorSets.Count ?? 0,
                        weaponLines = reg?.WeaponLines.Count ?? 0,
                        jewels = reg?.Jewels.Count ?? 0,
                        trophies = reg?.Trophies.Count ?? 0,
                        activeWards = BlockEntityHorrorWard.GetActiveWardCount(EnumAppSide.Server),
                        kinandcraft = sapi.ModLoader.IsModEnabled("kinandcraft"),
                        aetherkin = sapi.ModLoader.IsModEnabled("aetherkin"),
                        resting = FangForgeSystem.IsVillagerLinkDisabled(sapi),
                        parryWindowMs = cfg.ParryWindowMs,
                        lagCompMs = cfg.LagCompensationMs,
                        fangforgeRecipes = sapi.World.GridRecipes.Count(r => r.Output?.Code?.Domain == "fangforge" && r.Enabled),
                        fangforgeOwnRecipes = sapi.World.GridRecipes.Count(r => r.Name?.Domain == "fangforge" && r.Enabled),
                        remainingRecipeOrigins = sapi.World.GridRecipes
                            .Where(r => r.Output?.Code?.Domain == "fangforge" && r.Enabled)
                            .Select(r => r.Name?.Domain ?? "unknown")
                            .Distinct()
                            .ToArray()
                    };
                }

                case "setmode":
                {
                    var pl = FindPlayer(parts[1]);
                    var mode = parts[2].Equals("creative", StringComparison.OrdinalIgnoreCase)
                        ? EnumGameMode.Creative
                        : EnumGameMode.Survival;
                    pl.WorldData.CurrentGameMode = mode;
                    pl.BroadcastPlayerData();
                    return new { player = pl.PlayerName, mode = mode.ToString() };
                }

                case "tp":
                {
                    var pl = FindPlayer(parts[1]);
                    double x = ParseD(parts[2]), y = ParseD(parts[3]), z = ParseD(parts[4]);
                    pl.Entity.TeleportToDouble(x, y, z);
                    if (parts.Length >= 7)
                    {
                        pl.Entity.Pos.Yaw = ParseF(parts[5]);
                        pl.Entity.Pos.Pitch = ParseF(parts[6]);
                    }
                    pl.Entity.Pos.Motion.Set(0, 0, 0);
                    return new { x = pl.Entity.Pos.X, y = pl.Entity.Pos.Y, z = pl.Entity.Pos.Z, yaw = pl.Entity.Pos.Yaw, pitch = pl.Entity.Pos.Pitch };
                }

                case "tp_entity":
                {
                    var ent = sapi.World.GetEntityById(ParseL(parts[1])) ?? throw new InvalidOperationException("entity missing");
                    ent.TeleportToDouble(ParseD(parts[2]), ParseD(parts[3]), ParseD(parts[4]));
                    ent.Pos.Motion.Set(0, 0, 0);
                    return new { x = ent.Pos.X, y = ent.Pos.Y, z = ent.Pos.Z };
                }

                case "setblock":
                {
                    int x = ParseI(parts[1]), y = ParseI(parts[2]), z = ParseI(parts[3]);
                    string code = parts[4];
                    var blk = code == "air" ? sapi.World.GetBlock(0) : sapi.World.GetBlock(new AssetLocation(code));
                    if (blk == null) throw new InvalidOperationException($"Unknown block: {code}");
                    var pos = new BlockPos(x, y, z, 0);
                    sapi.World.BlockAccessor.SetBlock(blk.BlockId, pos);
                    return new { x, y, z, blockId = blk.BlockId, code = blk.Code?.ToString() };
                }

                case "clear_inv":
                {
                    var pl = FindPlayer(parts[1]);
                    var hotbar = pl.InventoryManager.GetHotbarInventory();
                    if (hotbar != null) foreach (var s in hotbar) { s.Itemstack = null; s.MarkDirty(); }
                    var left = pl.Entity.LeftHandItemSlot;
                    if (left != null) { left.Itemstack = null; left.MarkDirty(); }
                    var charInv = pl.InventoryManager.GetOwnInventory(GlobalConstants.characterInvClassName);
                    if (charInv != null)
                    {
                        for (int i = 12; i <= 14 && i < charInv.Count; i++)
                        {
                            charInv[i].Itemstack = null;
                            charInv[i].MarkDirty();
                        }
                    }
                    return new { cleared = true };
                }

                case "give":
                {
                    // give <player> <item:code|block:code> <qty> <slotSpec: 0..9|left|armorhead|armorbody|armorlegs>
                    var pl = FindPlayer(parts[1]);
                    string spec = parts[2];
                    int qty = parts.Length > 3 ? ParseI(parts[3]) : 1;
                    string slotSpec = parts.Length > 4 ? parts[4] : "0";

                    CollectibleObject coll;
                    if (spec.StartsWith("block:", StringComparison.OrdinalIgnoreCase))
                        coll = sapi.World.GetBlock(new AssetLocation(spec.Substring(6)));
                    else if (spec.StartsWith("item:", StringComparison.OrdinalIgnoreCase))
                        coll = sapi.World.GetItem(new AssetLocation(spec.Substring(5)));
                    else
                        coll = (CollectibleObject)sapi.World.GetItem(new AssetLocation(spec)) ?? sapi.World.GetBlock(new AssetLocation(spec));

                    if (coll == null) throw new InvalidOperationException($"Unknown collectible: {spec}");
                    var stack = new ItemStack(coll, qty);

                    if (slotSpec.Equals("left", StringComparison.OrdinalIgnoreCase))
                    {
                        pl.Entity.LeftHandItemSlot.Itemstack = stack;
                        pl.Entity.LeftHandItemSlot.MarkDirty();
                    }
                    else if (slotSpec.StartsWith("armor", StringComparison.OrdinalIgnoreCase))
                    {
                        var charInv = pl.InventoryManager.GetOwnInventory(GlobalConstants.characterInvClassName);
                        int idx = slotSpec.Equals("armorhead", StringComparison.OrdinalIgnoreCase) ? 12
                            : slotSpec.Equals("armorbody", StringComparison.OrdinalIgnoreCase) ? 13 : 14;
                        charInv[idx].Itemstack = stack;
                        charInv[idx].MarkDirty();
                    }
                    else
                    {
                        int slotIdx = ParseI(slotSpec);
                        var hotbar = pl.InventoryManager.GetHotbarInventory();
                        hotbar[slotIdx].Itemstack = stack;
                        hotbar[slotIdx].MarkDirty();
                        if (slotIdx == 0) pl.InventoryManager.ActiveHotbarSlotNumber = 0;
                    }
                    return new { given = coll.Code.ToString(), qty, slot = slotSpec };
                }

                case "set_dur":
                {
                    var pl = FindPlayer(parts[1]);
                    int slotIdx = ParseI(parts[2]);
                    int dur = ParseI(parts[3]);
                    var slot = pl.InventoryManager.GetHotbarInventory()[slotIdx];
                    if (slot?.Itemstack == null) throw new InvalidOperationException("Empty slot");
                    slot.Itemstack.Attributes.SetInt("durability", dur);
                    slot.MarkDirty();
                    return new
                    {
                        code = slot.Itemstack.Collectible.Code.ToString(),
                        dur = slot.Itemstack.Collectible.GetRemainingDurability(slot.Itemstack),
                        maxDur = slot.Itemstack.Collectible.GetMaxDurability(slot.Itemstack)
                    };
                }

                case "stamp_trophy":
                {
                    var pl = FindPlayer(parts[1]);
                    int slotIdx = ParseI(parts[2]);
                    var slot = pl.InventoryManager.GetHotbarInventory()[slotIdx];
                    var st = slot?.Itemstack ?? throw new InvalidOperationException("Empty slot");
                    st.Attributes.SetString("fangforgeRecordSpecies", parts[3]);
                    st.Attributes.SetString("fangforgeRecordCrown", parts[4]);
                    st.Attributes.SetFloat("fangforgeRecordScale", ParseF(parts[5]));
                    st.Attributes.SetFloat("fangforgeRecordLength", ParseF(parts[6]));
                    st.Attributes.SetString("fangforgeRecordHunter", pl.PlayerName);
                    slot.MarkDirty();
                    return new { stamped = true, crown = parts[4] };
                }

                case "spawn":
                {
                    // spawn <entitycode> <x> <y> <z> [scale] [hp] [bondedOwner] [yaw]
                    string code = parts[1];
                    double x = ParseD(parts[2]), y = ParseD(parts[3]), z = ParseD(parts[4]);
                    var etype = sapi.World.GetEntityType(new AssetLocation(code));
                    if (etype == null) throw new InvalidOperationException($"Unknown entity type: {code}");
                    var ent = sapi.World.ClassRegistry.CreateEntity(etype);
                    ent.Pos.SetPos(x, y, z);
                    if (parts.Length > 8) ent.Pos.Yaw = ParseF(parts[8]);
                    if (parts.Length > 7 && parts[7] != "-")
                    {
                        ent.WatchedAttributes.SetString("aetherOwnerUid", parts[7]);
                        ent.WatchedAttributes.SetBool("aetherTamed", true);
                    }
                    sapi.World.SpawnEntity(ent);

                    if (parts.Length > 5 && parts[5] != "-")
                    {
                        float sc = ParseF(parts[5]);
                        ent.WatchedAttributes.SetFloat(EntityBehaviorCrownHarvest.AttrScale, sc);
                        ent.WatchedAttributes.MarkPathDirty(EntityBehaviorCrownHarvest.AttrScale);
                    }
                    var hp = ent.GetBehavior<EntityBehaviorHealth>();
                    if (parts.Length > 6 && parts[6] != "-" && hp != null)
                    {
                        float wantHp = ParseF(parts[6]);
                        hp.Health = Math.Min(hp.MaxHealth, wantHp);
                    }

                    var harv = ent.GetBehavior<EntityBehaviorCrownHarvest>();
                    var comb = ent.GetBehavior<EntityBehaviorMonsterCombat>();
                    return new
                    {
                        entityId = ent.EntityId,
                        code = ent.Code.ToString(),
                        hasHarvest = harv != null,
                        hasCombat = comb != null,
                        family = harv?.Profile?.Family ?? "",
                        scale = harv?.ResolveScale() ?? 1f,
                        crown = harv != null ? EntityBehaviorCrownHarvest.CrownLabel(harv.EvaluateCrown(harv.ResolveScale())) : "none",
                        hp = hp?.Health ?? 0f,
                        maxHp = hp?.MaxHealth ?? 0f
                    };
                }

                case "entity":
                {
                    long eid = ParseL(parts[1]);
                    var ent = sapi.World.GetEntityById(eid);
                    if (ent == null) return new { exists = false };
                    var hp = ent.GetBehavior<EntityBehaviorHealth>();
                    var harv = ent.GetBehavior<EntityBehaviorCrownHarvest>();
                    var comb = ent.GetBehavior<EntityBehaviorMonsterCombat>();
                    var taskAi = ent.GetBehavior<EntityBehaviorTaskAI>();
                    double nowH = sapi.World.Calendar?.TotalHours ?? 0.0;
                    double toppledUntil = ent.WatchedAttributes.GetDouble(EntityBehaviorMonsterCombat.AttrToppledUntil, 0.0);
                    double groundedUntil = ent.WatchedAttributes.GetDouble(EntityBehaviorMonsterCombat.AttrGroundedUntil, 0.0);
                    double telegraphUntil = ent.WatchedAttributes.GetDouble(AiTaskTelegraphStrike.AttrTelegraphUntil, 0.0);
                    double poiseImmUntil = ent.WatchedAttributes.GetDouble(PlayerWeaponSweepSystem.AttrPoiseImmuneUntil, 0.0);
                    int activeTasks = 0;
                    if (taskAi?.TaskManager?.ActiveTasksBySlot != null)
                        activeTasks = taskAi.TaskManager.ActiveTasksBySlot.Count(t => t != null);

                    var infoSb = new StringBuilder();
                    harv?.GetInfoText(infoSb);
                    var combatSb = new StringBuilder();
                    comb?.GetInfoText(combatSb);

                    return new
                    {
                        exists = true,
                        entityId = ent.EntityId,
                        code = ent.Code?.ToString(),
                        alive = ent.Alive,
                        hp = hp?.Health ?? 0f,
                        maxHp = hp?.MaxHealth ?? 0f,
                        x = ent.Pos.X,
                        y = ent.Pos.Y,
                        z = ent.Pos.Z,
                        state = comb?.State ?? "",
                        brokenParts = comb?.BrokenParts.ToArray() ?? Array.Empty<string>(),
                        killQuality = ent.WatchedAttributes.GetString(EntityBehaviorMonsterCombat.AttrKillQuality, ""),
                        lastWeakness = ent.WatchedAttributes.GetString("fangforgeLastWeakness", ""),
                        captureReady = ent.WatchedAttributes.GetBool(EntityBehaviorMonsterCombat.AttrCaptureReady, false),
                        hunterDied = ent.WatchedAttributes.GetBool(EntityBehaviorMonsterCombat.AttrHunterDied, false),
                        generation = ent.WatchedAttributes.GetInt("generation", 0),
                        suppressCrown = harv?.ShouldSuppressCrownDrops() ?? false,
                        infoText = infoSb.ToString(),
                        combatInfo = combatSb.ToString(),
                        toppled = toppledUntil > nowH,
                        grounded = groundedUntil > nowH,
                        telegraphing = telegraphUntil > nowH,
                        poiseImmune = poiseImmUntil > nowH,
                        poiseCount = ent.WatchedAttributes.GetInt(PlayerWeaponSweepSystem.AttrPoiseCount, 0),
                        tethered = FangForgeHarpoonManager.IsEntityTethered(ent),
                        scale = harv?.ResolveScale() ?? 1f,
                        crown = harv != null ? EntityBehaviorCrownHarvest.CrownLabel(harv.EvaluateCrown(harv.ResolveScale())) : "none",
                        hasHarvest = harv != null,
                        hasCombat = comb != null,
                        activeTasks,
                        totalAiTasks = taskAi?.TaskManager?.AllTasks?.Count ?? 0,
                        hasFlankTask = taskAi?.TaskManager?.AllTasks?.Any(t => t is AiTaskFlankPlayer) ?? false,
                        hasTelegraphTask = taskAi?.TaskManager?.AllTasks?.Any(t => t is AiTaskTelegraphStrike) ?? false,
                        hasGuardTask = taskAi?.TaskManager?.AllTasks?.Any(t => t is AiTaskShieldGuard) ?? false,
                        aiGuarding = AiTaskShieldGuard.IsEntityGuarding(ent)
                    };
                }

                case "player":
                {
                    var pl = FindPlayer(parts[1]);
                    var pe = pl.Entity;
                    var hp = pe.GetBehavior<EntityBehaviorHealth>();
                    var cs = pe.GetBehavior<EntityBehaviorCombatState>();
                    var tr = pe.GetBehavior<EntityBehaviorTrauma>();
                    var bt = pe.GetBehavior<EntityBehaviorBodyTemperature>();
                    var main = pe.RightHandItemSlot?.Itemstack;
                    var off = pe.LeftHandItemSlot?.Itemstack;
                    var charInv = pl.InventoryManager?.GetOwnInventory(GlobalConstants.characterInvClassName);
                    var wornBody = charInv != null && charInv.Count > 13 ? charInv[13]?.Itemstack : null;
                    return new
                    {
                        name = pl.PlayerName,
                        entityId = pe.EntityId,
                        alive = pe.Alive,
                        hp = hp?.Health ?? 0f,
                        maxHp = hp?.MaxHealth ?? 0f,
                        bodyTemp = bt?.CurBodyTemperature ?? 37f,
                        stamina = cs?.Stamina ?? -1f,
                        maxStamina = cs?.MaxStamina ?? -1f,
                        posture = cs?.Posture ?? -1f,
                        guarding = cs?.GuardActive ?? false,
                        bracing = cs?.SpearBraceActive ?? false,
                        exhausted = cs?.IsExhausted ?? false,
                        counterReady = cs?.HasCounterWindow() ?? false,
                        parryCount = pe.WatchedAttributes.GetInt(EntityBehaviorCombatState.AttrParryCount, 0),
                        lastParryDeltaMs = pe.WatchedAttributes.GetInt(EntityBehaviorCombatState.AttrLastParryDeltaMs, -1),
                        wallClankCount = pe.WatchedAttributes.GetInt(EntityBehaviorCombatState.AttrWallClankCount, 0),
                        interruptCount = pe.WatchedAttributes.GetInt(EntityBehaviorCombatState.AttrInterruptCount, 0),
                        dodgeCount = pe.WatchedAttributes.GetInt(EntityBehaviorCombatState.AttrDodgeCount, 0),
                        lastDodgeImpulse = pe.WatchedAttributes.GetFloat(EntityBehaviorCombatState.AttrLastDodgeImpulse, 0f),
                        lastHitParried = cs?.LastHitParried ?? false,
                        lastHitBlocked = cs?.LastHitBlocked ?? false,
                        lastHitEvaded = cs?.LastHitEvaded ?? false,
                        lastDeflected = cs?.LastIncomingMatchup.Deflected ?? false,
                        lastMatchupMult = cs?.LastIncomingMatchup.DamageMultiplier ?? 1f,
                        bleedSev = tr?.BleedSeverity ?? 0,
                        bleedSec = tr?.BleedSeconds ?? 0f,
                        fractureSec = tr?.FractureSeconds ?? 0f,
                        fractureSplinted = tr?.FractureSplinted ?? false,
                        concussionSec = tr?.ConcussionSeconds ?? 0f,
                        sepsisSec = tr?.SepsisSeconds ?? 0f,
                        woundDirty = tr?.WoundDirty ?? false,
                        walkSpeed = pe.Stats.GetBlended("walkspeed"),
                        healEff = pe.Stats.GetBlended("healingeffectivness"),
                        hungerRate = pe.Stats.GetBlended("hungerrate"),
                        maxHpExtra = pe.Stats.GetBlended("maxhealthExtraPoints"),
                        armorClass = FangForgeArmorMatrix.ClassifyDefenderArmor(pe).ToString(),
                        mainCode = main?.Collectible?.Code?.ToString() ?? "",
                        mainQty = main?.StackSize ?? 0,
                        mainRank = main != null ? CollectibleBehaviorFangWeapon.GetRank(main) : 0,
                        mainSockets = main != null ? CollectibleBehaviorFangWeapon.GetSockets(main) : Array.Empty<string>(),
                        mainArmorLv = main != null ? CollectibleBehaviorFangArmor.GetLevel(main) : 0,
                        mainArmorSocket = main != null ? CollectibleBehaviorFangArmor.GetSocket(main) : "",
                        wornBodyArmorLv = wornBody != null ? CollectibleBehaviorFangArmor.GetLevel(wornBody) : 0,
                        wornBodyArmorSocket = wornBody != null ? CollectibleBehaviorFangArmor.GetSocket(wornBody) : "",
                        mainDur = main?.Collectible?.GetRemainingDurability(main) ?? 0,
                        mainMaxDur = main?.Collectible?.GetMaxDurability(main) ?? 0,
                        mainPower = main?.Collectible?.GetAttackPower(main) ?? 0f,
                        offCode = off?.Collectible?.Code?.ToString() ?? "",
                        offQty = off?.StackSize ?? 0,
                        offDur = off?.Collectible?.GetRemainingDurability(off) ?? 0
                    };
                }

                case "heal_player":
                {
                    var pl = FindPlayer(parts[1]);
                    if (!pl.Entity.Alive) pl.Entity.Revive();
                    var hp = pl.Entity.GetBehavior<EntityBehaviorHealth>();
                    if (hp != null) hp.Health = hp.MaxHealth;
                    pl.Entity.GetBehavior<EntityBehaviorCombatState>()?.RestoreStamina(100f);
                    return new { alive = pl.Entity.Alive, hp = hp?.Health ?? 0f };
                }

                case "clear_mobs":
                {
                    var origin = new Vec3d(ParseD(parts[1]), ParseD(parts[2]), ParseD(parts[3]));
                    float rad = ParseF(parts[4]);
                    var mobs = sapi.World.GetEntitiesAround(origin, rad, rad, e => e is EntityAgent && e is not EntityPlayer && e.Alive);
                    int removed = 0;
                    foreach (var m in mobs)
                    {
                        m.Die(EnumDespawnReason.Removed, null);
                        removed++;
                    }
                    return new { removed };
                }

                case "set_hp":
                {
                    long eid = ParseL(parts[1]);
                    var ent = sapi.World.GetEntityById(eid) ?? throw new InvalidOperationException("entity missing");
                    var hp = ent.GetBehavior<EntityBehaviorHealth>() ?? throw new InvalidOperationException("no health");
                    hp.Health = Math.Min(hp.MaxHealth, ParseF(parts[2]));
                    return new { hp = hp.Health, maxHp = hp.MaxHealth };
                }

                case "damage":
                {
                    // damage <targetId> <sourceId> <dmgType> <amount> <relX> <relY> <relZ>
                    var target = sapi.World.GetEntityById(ParseL(parts[1])) ?? throw new InvalidOperationException("target missing");
                    long srcId = ParseL(parts[2]);
                    var srcEnt = srcId > 0 ? sapi.World.GetEntityById(srcId) : null;
                    var dtype = Enum.Parse<EnumDamageType>(parts[3], ignoreCase: true);
                    float amt = ParseF(parts[4]);
                    Vec3d rel;
                    if (parts[5].Equals("local_tail", StringComparison.OrdinalIgnoreCase))
                        rel = new Vec3d(-Math.Sin(target.Pos.Yaw) * 0.9, 0.5, -Math.Cos(target.Pos.Yaw) * 0.9);
                    else if (parts[5].Equals("local_head", StringComparison.OrdinalIgnoreCase))
                        rel = new Vec3d(Math.Sin(target.Pos.Yaw) * 0.9, 0.9, Math.Cos(target.Pos.Yaw) * 0.9);
                    else
                        rel = new Vec3d(ParseD(parts[5]), ParseD(parts[6]), ParseD(parts[7]));
                    var hp = target.GetBehavior<EntityBehaviorHealth>();
                    float before = hp?.Health ?? 0f;
                    var dsrc = new DamageSource
                    {
                        Source = srcEnt is EntityPlayer ? EnumDamageSource.Player : EnumDamageSource.Entity,
                        Type = dtype,
                        SourceEntity = srcEnt,
                        CauseEntity = srcEnt,
                        HitPosition = rel,
                        IgnoreInvFrames = true
                    };
                    string zone = target.GetBehavior<EntityBehaviorMonsterCombat>()?.ResolveHitZone(dsrc, srcEnt as EntityAgent) ?? "";
                    target.ReceiveDamage(dsrc, amt);
                    float after = hp?.Health ?? 0f;
                    return new { before, after, delta = before - after, alive = target.Alive, zone };
                }

                case "carve":
                {
                    var pl = FindPlayer(parts[1]);
                    var ent = sapi.World.GetEntityById(ParseL(parts[2])) ?? throw new InvalidOperationException("corpse missing");
                    var harv = ent.GetBehavior<EntityBehaviorCrownHarvest>() ?? throw new InvalidOperationException("no crown harvest");
                    var drops = harv.GetHarvestableDrops(sapi.World, ent.Pos.AsBlockPos, pl);
                    return new
                    {
                        count = drops.Length,
                        items = drops.Select(d => new
                        {
                            code = d.Collectible?.Code?.ToString(),
                            qty = d.StackSize,
                            crown = d.Attributes?.GetString("fangforgeRecordCrown", "") ?? "",
                            species = d.Attributes?.GetString("fangforgeRecordSpecies", "") ?? ""
                        }).ToArray()
                    };
                }

                case "craft_upgrade":
                {
                    // Exercises CollectibleBehaviorFangWeapon / FangArmor OnCreatedByCrafting + ConsumeCraftingIngredients cleanly
                    var pl = FindPlayer(parts[1]);
                    int slotA = ParseI(parts[2]), slotB = ParseI(parts[3]);
                    var hotbar = pl.InventoryManager.GetHotbarInventory();
                    var sa = hotbar[slotA];
                    var sb = hotbar[slotB];
                    if (sa?.Itemstack == null || sb?.Itemstack == null) throw new InvalidOperationException("Missing craft inputs");

                    var dummyInv = new InventoryGeneric(3, "fftest-craft", sapi);
                    dummyInv[0].Itemstack = sa.Itemstack.Clone();
                    dummyInv[1].Itemstack = sb.Itemstack.Clone();
                    dummyInv[2].Itemstack = new ItemStack(sa.Itemstack.Collectible, 1);

                    var bhW = sa.Itemstack.Collectible.GetBehavior<CollectibleBehaviorFangWeapon>();
                    var bhA = sa.Itemstack.Collectible.GetBehavior<CollectibleBehaviorFangArmor>();
                    var handling = EnumHandling.PassThrough;
                    var consumeHandling = EnumHandling.PassThrough;
                    var inputs = new ItemSlot[] { dummyInv[0], dummyInv[1] };

                    if (bhW != null)
                    {
                        bhW.OnCreatedByCrafting(inputs, dummyInv[2], null, ref handling);
                        bhW.ConsumeCraftingIngredients(inputs, dummyInv[2], null, ref consumeHandling);
                    }
                    else if (bhA != null)
                    {
                        bhA.OnCreatedByCrafting(inputs, dummyInv[2], null, ref handling);
                        bhA.ConsumeCraftingIngredients(inputs, dummyInv[2], null, ref consumeHandling);
                    }

                    var outStack = dummyInv[2].Itemstack;
                    bool refused = outStack == null;
                    bool consumeBlocked = consumeHandling == EnumHandling.PreventDefault;
                    if (!refused && !consumeBlocked)
                    {
                        sa.Itemstack = outStack;
                        sa.MarkDirty();
                        sb.TakeOut(1);
                        sb.MarkDirty();
                    }

                    return new
                    {
                        refused,
                        consumeBlocked,
                        rank = outStack != null ? CollectibleBehaviorFangWeapon.GetRank(outStack) : CollectibleBehaviorFangWeapon.GetRank(sa.Itemstack),
                        sockets = outStack != null ? CollectibleBehaviorFangWeapon.GetSockets(outStack) : CollectibleBehaviorFangWeapon.GetSockets(sa.Itemstack),
                        armorLv = outStack != null ? CollectibleBehaviorFangArmor.GetLevel(outStack) : CollectibleBehaviorFangArmor.GetLevel(sa.Itemstack),
                        armorSocket = outStack != null ? CollectibleBehaviorFangArmor.GetSocket(outStack) : CollectibleBehaviorFangArmor.GetSocket(sa.Itemstack),
                        dur = outStack?.Collectible?.GetRemainingDurability(outStack) ?? sa.Itemstack.Collectible.GetRemainingDurability(sa.Itemstack),
                        maxDur = outStack?.Collectible?.GetMaxDurability(outStack) ?? sa.Itemstack.Collectible.GetMaxDurability(sa.Itemstack),
                        power = outStack?.Collectible?.GetAttackPower(outStack) ?? sa.Itemstack.Collectible.GetAttackPower(sa.Itemstack),
                        bQtyRemaining = sb.Itemstack?.StackSize ?? 0
                    };
                }

                case "blockinfo":
                {
                    var pos = new BlockPos(ParseI(parts[1]), ParseI(parts[2]), ParseI(parts[3]), 0);
                    var blk = sapi.World.BlockAccessor.GetBlock(pos);
                    var be = sapi.World.BlockAccessor.GetBlockEntity(pos);
                    var sb = new StringBuilder();
                    be?.GetBlockInfo(caller, sb);
                    if (be is BlockEntityTrophyPlaque tp)
                    {
                        return new
                        {
                            block = blk.Code?.ToString(),
                            kind = "plaque",
                            hasTrophy = tp.HasTrophy,
                            species = tp.RecordSpecies,
                            crown = tp.RecordCrown,
                            scale = tp.RecordScale,
                            hunter = tp.RecordHunter,
                            day = tp.RecordDay,
                            info = sb.ToString()
                        };
                    }
                    if (be is BlockEntityUpgradeAnvil ua)
                    {
                        return new { block = blk.Code?.ToString(), kind = "anvil", forgings = ua.ForgingsCompleted, info = sb.ToString() };
                    }
                    if (be is BlockEntityHorrorWard hw)
                    {
                        return new
                        {
                            block = blk.Code?.ToString(),
                            kind = "horrorward",
                            activeWards = BlockEntityHorrorWard.GetActiveWardCount(EnumAppSide.Server),
                            lastWarnedStormDay = hw.LastWarnedStormDay,
                            info = sb.ToString()
                        };
                    }
                    if (be is BlockEntitySnareTrap st)
                    {
                        return new { block = blk.Code?.ToString(), kind = "snaretrap", armed = st.Armed, sprungCount = st.SprungCount, info = sb.ToString() };
                    }
                    return new { block = blk.Code?.ToString(), kind = be?.GetType().Name ?? "none", info = sb.ToString() };
                }

                case "spring_trap":
                {
                    var pos = new BlockPos(ParseI(parts[1]), ParseI(parts[2]), ParseI(parts[3]), 0);
                    var be = sapi.World.BlockAccessor.GetBlockEntity(pos) as BlockEntitySnareTrap
                             ?? throw new InvalidOperationException("No snaretrap at pos");
                    bool sprung = be.TrySpringNow();
                    return new { sprung, armed = be.Armed, sprungCount = be.SprungCount };
                }

                case "fire_harpoon":
                {
                    var pl = FindPlayer(parts[1]);
                    var slot = pl.Entity.RightHandItemSlot;
                    var dir = new Vec3d(ParseD(parts[2]), ParseD(parts[3]), ParseD(parts[4]));
                    string tier = parts.Length > 5 ? parts[5] : null;
                    var res = FangForgeHarpoonManager.TryFireHarpoon(pl.Entity, slot.Itemstack, slot, null, dir, requireAmmoInSurvival: true, preferredBoltTier: tier);
                    return new
                    {
                        fired = res.Fired,
                        hit = res.Hit,
                        kind = res.TargetKind.ToString(),
                        targetId = res.TargetEntityId,
                        zone = res.HitZone,
                        fail = res.FailureReason,
                        hasTether = FangForgeHarpoonManager.HasActiveTether(pl.Entity.EntityId)
                    };
                }

                case "set_trauma":
                {
                    var pl = FindPlayer(parts[1]);
                    var tr = pl.Entity.GetBehavior<EntityBehaviorTrauma>() ?? throw new InvalidOperationException("no trauma behavior");
                    string cond = parts[2].ToLowerInvariant();
                    float val = parts.Length > 3 ? ParseF(parts[3]) : 60f;
                    switch (cond)
                    {
                        case "bleed": tr.ApplyBleed((int)Math.Clamp(val, 1, 3), 45f, true); break;
                        case "fracture": tr.ApplyFracture(val); break;
                        case "concussion": tr.ApplyConcussion(val); break;
                        case "sepsis": tr.ApplySepsis(val); break;
                        case "clear": tr.ClearAllTrauma(false); break;
                        case "uninstall_sim": tr.ClearStatModifiers(); break;
                    }
                    return new
                    {
                        bleedSev = tr.BleedSeverity,
                        fractureSec = tr.FractureSeconds,
                        splinted = tr.FractureSplinted,
                        concussionSec = tr.ConcussionSeconds,
                        sepsisSec = tr.SepsisSeconds,
                        walkSpeed = pl.Entity.Stats.GetBlended("walkspeed"),
                        healEff = pl.Entity.Stats.GetBlended("healingeffectivness")
                    };
                }

                case "use_med":
                {
                    // use_med <user> <targetName> <heldSec> [cancel_sprint|cancel_hit|none]
                    var user = FindPlayer(parts[1]);
                    var target = FindPlayer(parts[2]);
                    float heldSec = ParseF(parts[3]);
                    string cancelMode = parts.Length > 4 ? parts[4].ToLowerInvariant() : "none";
                    var slot = user.Entity.RightHandItemSlot;
                    var med = slot?.Itemstack?.Collectible as ItemFieldMedicine
                              ?? throw new InvalidOperationException("Not holding ItemFieldMedicine");

                    var esel = target.Entity.EntityId != user.Entity.EntityId
                        ? new EntitySelection { Entity = target.Entity, Position = target.Entity.Pos.XYZ.Clone() }
                        : null;
                    int qtyBefore = slot.Itemstack.StackSize;
                    var h = EnumHandHandling.NotHandled;
                    med.OnHeldInteractStart(slot, user.Entity, null, esel, true, ref h);

                    bool wasSprint = user.Entity.Controls.Sprint;
                    if (cancelMode == "cancel_sprint") user.Entity.Controls.Sprint = true;
                    if (cancelMode == "cancel_hit" || cancelMode == "cancel_hit_repeat")
                    {
                        user.Entity.ReceiveDamage(new DamageSource
                        {
                            Source = EnumDamageSource.Fall,
                            Type = EnumDamageType.BluntAttack,
                            IgnoreInvFrames = true
                        }, 2.0f);
                        if (cancelMode == "cancel_hit_repeat")
                        {
                            var h2 = EnumHandHandling.NotHandled;
                            med.OnHeldInteractStart(slot, user.Entity, null, esel, false, ref h2);
                        }
                    }
                    if (cancelMode == "bleed_tick")
                    {
                        user.Entity.ReceiveDamage(new DamageSource
                        {
                            Source = EnumDamageSource.Internal,
                            Type = EnumDamageType.Injury,
                            IgnoreInvFrames = true
                        }, 0.5f);
                    }
                    if (cancelMode == "ally_flee")
                    {
                        target.Entity.TeleportToDouble(user.Entity.Pos.X + 6.0, user.Entity.Pos.Y, user.Entity.Pos.Z + 6.0);
                    }

                    if (cancelMode == "cancel_hit_on_stop" || cancelMode == "cancel_sprint_on_stop")
                    {
                        // Simulate a clean partial step followed by late external damage/sprint right before OnHeldInteractStop!
                        med.OnHeldInteractStep(0.5f, slot, user.Entity, null, esel);
                        if (cancelMode == "cancel_sprint_on_stop")
                        {
                            user.Entity.Controls.Sprint = true;
                        }
                        else
                        {
                            user.Entity.ReceiveDamage(new DamageSource
                            {
                                Source = EnumDamageSource.Fall,
                                Type = EnumDamageType.BluntAttack,
                                IgnoreInvFrames = true
                            }, 2.0f);
                        }
                        med.OnHeldInteractStop(heldSec, slot, user.Entity, null, esel);
                    }
                    else
                    {
                        bool stepCont = med.OnHeldInteractStep(heldSec, slot, user.Entity, null, esel);
                        if (stepCont)
                        {
                            med.OnHeldInteractStop(heldSec, slot, user.Entity, null, esel);
                        }
                    }
                    user.Entity.Controls.Sprint = wasSprint;

                    int qtyAfter = slot.Itemstack?.StackSize ?? 0;
                    var tr = target.Entity.GetBehavior<EntityBehaviorTrauma>();
                    return new
                    {
                        qtyBefore,
                        qtyAfter,
                        consumed = qtyBefore - qtyAfter,
                        bleedSev = tr?.BleedSeverity ?? 0,
                        fractureSec = tr?.FractureSeconds ?? 0f,
                        splinted = tr?.FractureSplinted ?? false,
                        concussionSec = tr?.ConcussionSeconds ?? 0f,
                        sepsisSec = tr?.SepsisSeconds ?? 0f
                    };
                }

                case "guard_rtt":
                {
                    var pl = FindPlayer(parts[1]);
                    bool active = bool.Parse(parts[2]);
                    bool brace = bool.Parse(parts[3]);
                    int rttMs = ParseI(parts[4]);
                    pl.Entity.GetBehavior<EntityBehaviorCombatState>()?.SetGuardState(active, brace, rttMs);
                    return new { active, brace, rttMs };
                }

                case "los_check":
                {
                    var ent = sapi.World.GetEntityById(ParseL(parts[1])) ?? throw new InvalidOperationException("entity missing");
                    var pl = FindPlayer(parts[2]);
                    return new { clear = AiTaskTelegraphStrike.HasClearLineOfSight(ent, pl.Entity) };
                }

                case "pig_guard_check":
                {
                    var ent = sapi.World.GetEntityById(ParseL(parts[1])) ?? throw new InvalidOperationException("entity missing");
                    return new { allowedToFlank = AiTaskTelegraphStrike.PassesEmotionAndGenGuards(ent, "aggressiveondamage", null, 2) };
                }

                case "telemetry_check":
                {
                    bool hasSweep = sapi.ObjectCache.TryGetValue(FangForgeCombatManager.TelemetrySweepCacheKey, out var swObj)
                                    && swObj is Dictionary<string, object>;
                    var swDict = swObj as Dictionary<string, object>;
                    bool hasParry = sapi.ObjectCache.TryGetValue(FangForgeCombatManager.TelemetryParryCacheKey, out var pObj)
                                    && pObj is int[] pArr && pArr.Length > 0;
                    int parryCount = pObj is int[] arr ? arr.Length : 0;
                    return new
                    {
                        hasSweep,
                        sweepDir = swDict != null && swDict.TryGetValue("direction", out var d) ? d?.ToString() : "",
                        hasParry,
                        parrySamples = parryCount
                    };
                }

                case "clinic_treat":
                {
                    var pl = FindPlayer(parts[1]);
                    string cond = parts.Length > 2 ? parts[2] : "all";
                    var ev = new TreeAttribute();
                    ev.SetString("playerUid", pl.PlayerUID);
                    ev.SetString("condition", cond);
                    sapi.Event.PushEvent("fangforge:clinic-treat", ev);
                    var tr = pl.Entity.GetBehavior<EntityBehaviorTrauma>();
                    return new
                    {
                        hasAny = tr?.HasAnyTrauma ?? false,
                        bleedSev = tr?.BleedSeverity ?? 0,
                        splinted = tr?.FractureSplinted ?? false,
                        sepsisSec = tr?.SepsisSeconds ?? 0f
                    };
                }

                case "set_charge":
                {
                    var ent = sapi.World.GetEntityById(ParseL(parts[1])) ?? throw new InvalidOperationException("entity missing");
                    ent.Pos.Motion.Set(ParseD(parts[2]), ParseD(parts[3]), ParseD(parts[4]));
                    return new { mx = ent.Pos.Motion.X, my = ent.Pos.Motion.Y, mz = ent.Pos.Motion.Z };
                }

                case "interrupt_ai":
                {
                    var ent = sapi.World.GetEntityById(ParseL(parts[1])) ?? throw new InvalidOperationException("entity missing");
                    var cfg = FangForgeCombatManager.GetConfig(sapi);
                    var taskAi = ent.GetBehavior<EntityBehaviorTaskAI>();
                    // Trigger a melee attack task if available, then interrupt it cleanly!
                    var atkTask = taskAi?.TaskManager?.GetTask<AiTaskTelegraphStrike>() as IAiTask
                                  ?? taskAi?.TaskManager?.GetTask<AiTaskMeleeAttack>();
                    if (atkTask != null)
                    {
                        AiTaskTelegraphStrike.EmitTelegraphCue(ent, cfg.TelegraphMinWindupMs);
                    }
                    bool okInt = PlayerWeaponSweepSystem.TryInterruptAndStagger(ent, 1.2, cfg);
                    bool telegraphCleared = ent.WatchedAttributes.GetDouble(AiTaskTelegraphStrike.AttrTelegraphUntil, 0.0) <= (sapi.World.Calendar?.TotalHours ?? 0.0);
                    return new
                    {
                        interrupted = okInt,
                        telegraphCleared,
                        aiIntact = taskAi?.TaskManager?.AllTasks?.Count > 0,
                        poiseCount = ent.WatchedAttributes.GetInt(PlayerWeaponSweepSystem.AttrPoiseCount, 0),
                        poiseImmune = ent.WatchedAttributes.GetDouble(PlayerWeaponSweepSystem.AttrPoiseImmuneUntil, 0.0) > (sapi.World.Calendar?.TotalHours ?? 0.0)
                    };
                }

                case "set_yaw":
                {
                    var ent = sapi.World.GetEntityById(ParseL(parts[1])) ?? throw new InvalidOperationException("entity missing");
                    ent.Pos.Yaw = ParseF(parts[2]);
                    return new { yaw = ent.Pos.Yaw };
                }

                case "bow_damage_test":
                {
                    // Tests Rank III bow projectile multiplier through ResolveAttackWeaponStack & ComputeFangWeaponMultiplier!
                    var pl = FindPlayer(parts[1]);
                    var target = sapi.World.GetEntityById(ParseL(parts[2])) ?? throw new InvalidOperationException("target missing");
                    var bowStack = pl.Entity.RightHandItemSlot?.Itemstack ?? throw new InvalidOperationException("no bow");
                    pl.Entity.OnGround = true;
                    var arrowItem = sapi.World.GetItem(new AssetLocation("game:arrow-iron"));
                    var projType = sapi.World.GetEntityType(new AssetLocation("game:arrow-iron"));
                    var proj = sapi.World.ClassRegistry.CreateEntity(projType) as EntityProjectile;
                    proj.WeaponStack = bowStack;
                    proj.ProjectileStack = new ItemStack(arrowItem, 1);
                    proj.FiredBy = pl.Entity;
                    var hp = target.GetBehavior<EntityBehaviorHealth>();
                    float before = hp.Health;
                    target.ReceiveDamage(new DamageSource
                    {
                        Source = EnumDamageSource.Player,
                        Type = EnumDamageType.PiercingAttack,
                        SourceEntity = proj,
                        CauseEntity = pl.Entity,
                        HitPosition = new Vec3d(0, 0.25, 0),
                        IgnoreInvFrames = true
                    }, 5.0f);
                    return new { rank = CollectibleBehaviorFangWeapon.GetRank(bowStack), delta = before - hp.Health };
                }

                case "count_drops":
                {
                    var origin = new Vec3d(ParseD(parts[1]), ParseD(parts[2]), ParseD(parts[3]));
                    float rad = ParseF(parts[4]);
                    var items = sapi.World.GetEntitiesAround(origin, rad, rad, e => e is EntityItem && e.Alive)
                        .OfType<EntityItem>()
                        .Where(ei => ei.Itemstack?.Collectible?.Code != null)
                        .Select(ei => new { code = ei.Itemstack.Collectible.Code.ToString(), qty = ei.Itemstack.StackSize })
                        .ToArray();
                    return new { count = items.Length, items };
                }

                case "heuristics_check":
                {
                    // Verify FangForgeWeaponHeuristics & ArmorMatrix on Fang & Forge, vanilla, and 3rd-party items
                    var falx = FangForgeWeaponHeuristics.Classify(new ItemStack(sapi.World.GetItem(new AssetLocation("fangforge:falx-ursine"))), sapi);
                    var spear = FangForgeWeaponHeuristics.Classify(new ItemStack(sapi.World.GetItem(new AssetLocation("fangforge:spear-canid"))), sapi);
                    var maul = FangForgeWeaponHeuristics.Classify(new ItemStack(sapi.World.GetItem(new AssetLocation("fangforge:maul-ursine"))), sapi);
                    var pick = sapi.World.GetItem(new AssetLocation("game:pickaxe-iron"));
                    var hammer = sapi.World.GetItem(new AssetLocation("game:hammer-copper"));
                    var axe = sapi.World.GetItem(new AssetLocation("game:axe-felling-iron"));
                    var pickNonCombat = FangForgeWeaponHeuristics.IsNonCombatUtilityTool(new ItemStack(pick));
                    var hammerNonCombat = FangForgeWeaponHeuristics.IsNonCombatUtilityTool(new ItemStack(hammer));
                    var axeProf = FangForgeWeaponHeuristics.Classify(new ItemStack(axe), sapi);
                    // Unpatched 3rd-party modded weapon item stub check via Item.Code
                    var thirdPartyHalberd = new Item { Code = new AssetLocation("somemod:steel-halberd"), AttackPower = 5.5f, AttackRange = 3.8f };
                    var thirdPartyHammer = new Item { Code = new AssetLocation("somemod:bronze-warhammer"), AttackPower = 6.0f, AttackRange = 2.6f };
                    var thirdPartyKatana = new Item { Code = new AssetLocation("somemod:iron-katana"), AttackPower = 4.8f, AttackRange = 2.8f };
                    var hProf = FangForgeWeaponHeuristics.Classify(new ItemStack(thirdPartyHalberd), sapi);
                    var wProf = FangForgeWeaponHeuristics.Classify(new ItemStack(thirdPartyHammer), sapi);
                    var kProf = FangForgeWeaponHeuristics.Classify(new ItemStack(thirdPartyKatana), sapi);

                    // Verify iron chainmail vs steel plate armor classification on caller cleanly (restoring slot afterwards)
                    string chainArmorClass = "Unknown", plateArmorClass = "Unknown";
                    var charInv = caller.InventoryManager.GetOwnInventory(GlobalConstants.characterInvClassName);
                    if (charInv != null && charInv.Count > 14)
                    {
                        var saved = new[] { charInv[12].Itemstack?.Clone(), charInv[13].Itemstack?.Clone(), charInv[14].Itemstack?.Clone() };
                        charInv[12].Itemstack = null; charInv[13].Itemstack = null; charInv[14].Itemstack = null;
                        var chainIt = sapi.World.GetItem(new AssetLocation("game:armor-body-chain-iron"));
                        if (chainIt != null)
                        {
                            charInv[13].Itemstack = new ItemStack(chainIt, 1);
                            chainArmorClass = FangForgeArmorMatrix.ClassifyDefenderArmor(caller.Entity).ToString();
                        }
                        var plateIt = sapi.World.GetItem(new AssetLocation("game:armor-body-plate-steel"));
                        if (plateIt != null)
                        {
                            charInv[13].Itemstack = new ItemStack(plateIt, 1);
                            plateArmorClass = FangForgeArmorMatrix.ClassifyDefenderArmor(caller.Entity).ToString();
                        }
                        charInv[12].Itemstack = saved[0]; charInv[13].Itemstack = saved[1]; charInv[14].Itemstack = saved[2];
                    }

                    return new
                    {
                        falx = falx.Archetype.ToString(),
                        spear = spear.Archetype.ToString(),
                        spearBrace = spear.CanSpearBrace,
                        maul = maul.Archetype.ToString(),
                        pickNonCombat,
                        hammerNonCombat,
                        axe = axeProf.Archetype.ToString(),
                        moddedHalberd = hProf.Archetype.ToString(),
                        moddedHalberdBrace = hProf.CanSpearBrace,
                        moddedHammer = wProf.Archetype.ToString(),
                        moddedHammerDmg = wProf.DamageType.ToString(),
                        moddedKatana = kProf.Archetype.ToString(),
                        moddedKatanaDmg = kProf.DamageType.ToString(),
                        chainArmorClass,
                        plateArmorClass
                    };
                }

                case "soak":
                {
                    // P06 Verification #30: N-bout combat + parry + trauma soak!
                    var pl = FindPlayer(parts[1]);
                    int bouts = ParseI(parts[2]);
                    var bearType = sapi.World.GetEntityType(new AssetLocation("game:bear-brown-adult-male"));
                    var dummy = sapi.World.ClassRegistry.CreateEntity(bearType);
                    dummy.Pos.SetPos(pl.Entity.Pos.X, pl.Entity.Pos.Y, pl.Entity.Pos.Z + 2.2);
                    sapi.World.SpawnEntity(dummy);

                    var cs = pl.Entity.GetBehavior<EntityBehaviorCombatState>();
                    var tr = pl.Entity.GetBehavior<EntityBehaviorTrauma>();
                    var dHp = dummy.GetBehavior<EntityBehaviorHealth>();
                    var pHp = pl.Entity.GetBehavior<EntityBehaviorHealth>();

                    int parries = 0, hits = 0, traumasHealed = 0;
                    long memBefore = GC.GetTotalMemory(false);

                    for (int i = 0; i < bouts; i++)
                    {
                        if (dHp != null) dHp.Health = dHp.MaxHealth;
                        if (pHp != null) pHp.Health = pHp.MaxHealth;
                        cs?.RestoreStamina(100f);

                        // Alternate parry + counter-sweep + trauma cycle
                        cs?.SetGuardState(true, false, 60);
                        pl.Entity.ReceiveDamage(new DamageSource
                        {
                            Source = EnumDamageSource.Entity,
                            Type = EnumDamageType.SlashingAttack,
                            SourceEntity = dummy,
                            CauseEntity = dummy,
                            IgnoreInvFrames = true
                        }, 4.0f);
                        if (cs?.LastHitParried == true) parries++;
                        cs?.SetGuardState(false, false, 0);

                        var swRes = PlayerWeaponSweepSystem.ExecuteDirectionalSweep(
                            sapi, pl, (SwingDirection)(i % 4), 0f, GameMath.PI, dummy.EntityId, enforceCooldown: false);
                        if (swRes.TargetsHit > 0) hits++;

                        if (i % 5 == 0 && tr != null)
                        {
                            tr.ApplyBleed(1, 20f, false);
                            tr.TreatBleed(1, true, 0f);
                            traumasHealed++;
                        }
                    }

                    dummy.Die(EnumDespawnReason.Removed, null);
                    tr?.ClearAllTrauma(false);
                    long memAfter = GC.GetTotalMemory(false);
                    return new
                    {
                        bouts,
                        parries,
                        hits,
                        traumasHealed,
                        memDeltaKb = (memAfter - memBefore) / 1024,
                        guardStuck = cs?.GuardActive ?? false,
                        walkSpeed = pl.Entity.Stats.GetBlended("walkspeed")
                    };
                }

                case "tooltips_check":
                {
                    // Verifies GetHeldItemInfo & GetInfoText on weapons, armor, field medicine, ordnance, harpoons, trophy
                    var pl = FindPlayer(parts[1]);
                    var items = new[]
                    {
                        "fangforge:falx-ursine", "fangforge:maul-ursine", "fangforge:bow-monarch",
                        "fangforge:harpoongun-steel", "fangforge:harpoonbolt-explosive",
                        "fangforge:armor-body-clockwork", "fangforge:bomb-barrel", "fangforge:bola-iron",
                        "fangforge:med-tornwrap", "fangforge:med-bandage", "fangforge:med-splint",
                        "fangforge:med-aquavitae", "fangforge:med-cautery", "fangforge:med-salve"
                    };
                    var dummyInv = new InventoryGeneric(1, "fftooltip-0", sapi);
                    var lengths = new Dictionary<string, int>();
                    foreach (var code in items)
                    {
                        var it = sapi.World.GetItem(new AssetLocation(code)) ?? throw new InvalidOperationException($"Missing item {code}");
                        dummyInv[0].Itemstack = new ItemStack(it, 1);
                        var sb = new StringBuilder();
                        it.GetHeldItemInfo(dummyInv[0], sb, sapi.World, false);
                        lengths[code] = sb.Length;
                    }
                    return new { checkedCount = lengths.Count, allNonEmpty = lengths.Values.All(v => v > 20) };
                }

                case "set_ai_guard":
                {
                    var ent = sapi.World.GetEntityById(ParseL(parts[1])) ?? throw new InvalidOperationException("entity missing");
                    double sec = parts.Length > 2 ? ParseD(parts[2]) : 3.0;
                    AiTaskShieldGuard.SetGuardState(ent, sec);
                    return new { aiGuarding = AiTaskShieldGuard.IsEntityGuarding(ent) };
                }

                case "proj_damage_test":
                {
                    // proj_damage_test <attackerName> <targetEntityId> <arrowCode> <baseDmg>
                    var pl = FindPlayer(parts[1]);
                    var target = sapi.World.GetEntityById(ParseL(parts[2])) ?? throw new InvalidOperationException("target missing");
                    string arrowCode = parts[3];
                    float baseDmg = ParseF(parts[4]);
                    pl.Entity.OnGround = true;

                    var arrowItem = sapi.World.GetItem(new AssetLocation(arrowCode))
                                    ?? throw new InvalidOperationException($"Unknown arrow item: {arrowCode}");
                    var projType = sapi.World.GetEntityType(new AssetLocation(arrowCode))
                                   ?? sapi.World.GetEntityType(new AssetLocation("game:arrow-iron"));
                    var proj = sapi.World.ClassRegistry.CreateEntity(projType) as EntityProjectile
                               ?? throw new InvalidOperationException("Could not create EntityProjectile");
                    proj.WeaponStack = pl.Entity.RightHandItemSlot?.Itemstack;
                    proj.ProjectileStack = new ItemStack(arrowItem, 1);
                    proj.FiredBy = pl.Entity;

                    var dmgSrc = new DamageSource
                    {
                        Source = EnumDamageSource.Player,
                        Type = FangForgeArmorMatrix.ClassifyProjectileKind(proj) == "sling"
                            ? EnumDamageType.BluntAttack
                            : EnumDamageType.PiercingAttack,
                        SourceEntity = proj,
                        CauseEntity = pl.Entity,
                        HitPosition = new Vec3d(0, 0.55, 0),
                        IgnoreInvFrames = true
                    };
                    var resolvedDmgType = EntityBehaviorCombatState.ResolveIncomingDamageType(dmgSrc, pl.Entity, sapi);
                    var hp = target.GetBehavior<EntityBehaviorHealth>() ?? throw new InvalidOperationException("no health");
                    float before = hp.Health;
                    target.ReceiveDamage(dmgSrc, baseDmg);
                    var cs = target.GetBehavior<EntityBehaviorCombatState>();
                    var atkCs = pl.Entity.GetBehavior<EntityBehaviorCombatState>();
                    return new
                    {
                        kind = FangForgeArmorMatrix.ClassifyProjectileKind(proj),
                        resolvedDmgType = resolvedDmgType.ToString(),
                        delta = before - hp.Health,
                        deflected = cs?.LastIncomingMatchup.Deflected ?? false,
                        mult = cs?.LastIncomingMatchup.DamageMultiplier ?? 1f,
                        attackerCounterReady = atkCs?.HasCounterWindow() ?? false
                    };
                }

                case "thrown_stone_test":
                {
                    // thrown_stone_test <causeEntityId> <targetEntityId> <baseDmg>
                    // Exercises a vanilla non-EntityProjectile indirect source (EntityThrownStone: SourceEntity != CauseEntity)
                    var cause = sapi.World.GetEntityById(ParseL(parts[1])) ?? throw new InvalidOperationException("cause missing");
                    var target = sapi.World.GetEntityById(ParseL(parts[2])) ?? throw new InvalidOperationException("target missing");
                    float baseDmg = ParseF(parts[3]);

                    var stoneType = sapi.World.GetEntityType(new AssetLocation("game:thrownstone-granite"))
                                    ?? throw new InvalidOperationException("Unknown entity game:thrownstone-granite");
                    var stone = sapi.World.ClassRegistry.CreateEntity(stoneType);
                    stone.Pos.SetPos(cause.Pos.X, cause.Pos.Y + 1.0, cause.Pos.Z);
                    stone.Pos.Dimension = cause.Pos.Dimension;
                    sapi.World.SpawnEntity(stone);
                    try
                    {
                        var hp = target.GetBehavior<EntityBehaviorHealth>() ?? throw new InvalidOperationException("no health");
                        var causeHp = cause.GetBehavior<EntityBehaviorHealth>();
                        float targetBefore = hp.Health;
                        float causeBefore = causeHp?.Health ?? 0f;
                        target.ReceiveDamage(new DamageSource
                        {
                            Source = EnumDamageSource.Entity,
                            Type = EnumDamageType.BluntAttack,
                            SourceEntity = stone,
                            CauseEntity = cause,
                            HitPosition = new Vec3d(0, 1.0, 0),
                            IgnoreInvFrames = true
                        }, baseDmg);

                        var cs = target.GetBehavior<EntityBehaviorCombatState>();
                        double nowH = sapi.World.Calendar?.TotalHours ?? 0.0;
                        double toppledUntil = cause.WatchedAttributes.GetDouble(EntityBehaviorMonsterCombat.AttrToppledUntil, 0.0);
                        return new
                        {
                            isEntityProjectile = stone is EntityProjectile,
                            sourceEntityId = stone.EntityId,
                            causeEntityId = cause.EntityId,
                            targetDelta = targetBefore - hp.Health,
                            causeDelta = causeBefore - (causeHp?.Health ?? 0f),
                            causeToppled = toppledUntil > nowH && toppledUntil <= nowH + 1.0,
                            parried = cs?.LastHitParried ?? false,
                            counterReady = cs?.HasCounterWindow() ?? false
                        };
                    }
                    finally
                    {
                        stone.Die(EnumDespawnReason.Removed);
                    }
                }

                case "set_aiming":
                {
                    var pl = FindPlayer(parts[1]);
                    int val = ParseI(parts[2]);
                    pl.Entity.Attributes.SetInt("aiming", val);
                    return new { aiming = pl.Entity.Attributes.GetInt("aiming", 0) };
                }

                case "kill_and_revive":
                {
                    var pl = FindPlayer(parts[1]);
                    Entity killer = parts.Length > 2 ? sapi.World.GetEntityById(ParseL(parts[2])) : null;
                    pl.Entity.Die(EnumDespawnReason.Death, new DamageSource
                    {
                        Source = killer != null ? EnumDamageSource.Entity : EnumDamageSource.Fall,
                        Type = EnumDamageType.BluntAttack,
                        SourceEntity = killer,
                        CauseEntity = killer
                    });
                    pl.Entity.Revive();
                    var cs = pl.Entity.GetBehavior<EntityBehaviorCombatState>();
                    var tr = pl.Entity.GetBehavior<EntityBehaviorTrauma>();
                    return new
                    {
                        alive = pl.Entity.Alive,
                        stamina = cs?.Stamina ?? -1f,
                        maxStamina = cs?.MaxStamina ?? -1f,
                        guarding = cs?.GuardActive ?? false,
                        bracing = cs?.SpearBraceActive ?? false,
                        counterReady = cs?.HasCounterWindow() ?? false,
                        bleedSev = tr?.BleedSeverity ?? 0,
                        fractureSec = tr?.FractureSeconds ?? 0f,
                        walkSpeed = pl.Entity.Stats.GetBlended("walkspeed")
                    };
                }

                case "set_gen":
                {
                    var ent = sapi.World.GetEntityById(ParseL(parts[1])) ?? throw new InvalidOperationException("entity missing");
                    int gen = ParseI(parts[2]);
                    ent.WatchedAttributes.SetInt("generation", gen);
                    ent.WatchedAttributes.MarkPathDirty("generation");
                    var harv = ent.GetBehavior<EntityBehaviorCrownHarvest>();
                    return new
                    {
                        generation = ent.WatchedAttributes.GetInt("generation", 0),
                        suppressCrown = harv?.ShouldSuppressCrownDrops() ?? false
                    };
                }

                case "body_temp":
                {
                    var pl = FindPlayer(parts[1]);
                    var bt = pl.Entity.GetBehavior<EntityBehaviorBodyTemperature>()
                             ?? throw new InvalidOperationException("no body temperature behavior");
                    if (parts.Length > 2)
                    {
                        bt.CurBodyTemperature = ParseF(parts[2]);
                    }
                    return new { bodyTemp = bt.CurBodyTemperature };
                }

                case "count_inv":
                {
                    var pl = FindPlayer(parts[1]);
                    string needle = parts[2];
                    int total = 0;
                    void CountInv(IInventory inv)
                    {
                        if (inv == null) return;
                        foreach (var s in inv)
                        {
                            var code = s?.Itemstack?.Collectible?.Code?.ToString();
                            if (!string.IsNullOrEmpty(code) && code.Contains(needle, StringComparison.OrdinalIgnoreCase))
                                total += s.Itemstack.StackSize;
                        }
                    }
                    CountInv(pl.InventoryManager.GetHotbarInventory());
                    CountInv(pl.InventoryManager.GetOwnInventory(GlobalConstants.backpackInvClassName));
                    var off = pl.Entity.LeftHandItemSlot?.Itemstack;
                    if (off?.Collectible?.Code?.ToString()?.Contains(needle, StringComparison.OrdinalIgnoreCase) == true)
                        total += off.StackSize;
                    return new { total };
                }

                case "plaque_events":
                {
                    return new
                    {
                        count = plaqueEventCount,
                        crown = lastPlaqueCrown,
                        species = lastPlaqueSpecies,
                        day = lastPlaqueDay
                    };
                }

                case "carve_events":
                {
                    return new
                    {
                        count = carveEventCount,
                        crown = lastCarveCrown,
                        species = lastCarveSpecies,
                        grade = lastCarveGrade,
                        score = lastCarveScore,
                        quality = lastCarveQuality,
                        breaks = lastCarveBreaks,
                        dropped = lastCarveDropped
                    };
                }

                case "capture_events":
                {
                    return new
                    {
                        count = captureEventCount,
                        crown = lastCaptureCrown,
                        species = lastCaptureSpecies,
                        tool = lastCaptureTool,
                        grade = lastCaptureGrade,
                        score = lastCaptureScore,
                        breaks = lastCaptureBreaks,
                        dropped = lastCaptureDropped
                    };
                }

                case "ward_events":
                {
                    return new
                    {
                        count = wardEventCount,
                        hoursUntil = lastWardHoursUntil,
                        nextStormDay = lastWardNextStormDay
                    };
                }

                case "equip_armor":
                {
                    // equip_armor <player> <hotbarSlot> <armorhead|armorbody|armorlegs>
                    var pl = FindPlayer(parts[1]);
                    int slotIdx = ParseI(parts[2]);
                    string target = parts[3];
                    var hotbar = pl.InventoryManager.GetHotbarInventory();
                    var st = hotbar[slotIdx]?.Itemstack?.Clone();
                    if (st == null) throw new InvalidOperationException("Hotbar slot empty");
                    var charInv = pl.InventoryManager.GetOwnInventory(GlobalConstants.characterInvClassName);
                    int idx = target.Equals("armorhead", StringComparison.OrdinalIgnoreCase) ? 12
                        : target.Equals("armorbody", StringComparison.OrdinalIgnoreCase) ? 13 : 14;
                    charInv[idx].Itemstack = st;
                    charInv[idx].MarkDirty();
                    return new
                    {
                        equipped = st.Collectible?.Code?.ToString() ?? "",
                        armorLv = CollectibleBehaviorFangArmor.GetLevel(st),
                        armorSocket = CollectibleBehaviorFangArmor.GetSocket(st)
                    };
                }

                case "ward_check":
                {
                    // ward_check <x> <y> <z> <baseStab>
                    double wx = ParseD(parts[1]), wy = ParseD(parts[2]), wz = ParseD(parts[3]);
                    float baseStab = ParseF(parts[4]);
                    float warded = BlockEntityHorrorWard.ApplyTemporalWard(sapi, baseStab, wx, wy, wz);
                    var tempSys = sapi.ModLoader.GetModSystem<SystemTemporalStability>();
                    float worldStab = tempSys != null ? tempSys.GetTemporalStability(wx, wy, wz) : -1f;
                    return new
                    {
                        baseStab,
                        warded,
                        worldStab,
                        nearWard = BlockEntityHorrorWard.IsNearActiveWard(EnumAppSide.Server, wx, wy, wz),
                        activeWards = BlockEntityHorrorWard.GetActiveWardCount(EnumAppSide.Server)
                    };
                }

                case "ward_storm_setup":
                {
                    // ward_storm_setup <hoursAhead>
                    double hoursAhead = ParseD(parts[1]);
                    var tempSys = sapi.ModLoader.GetModSystem<SystemTemporalStability>()
                        ?? throw new InvalidOperationException("SystemTemporalStability not loaded");
                    var sd = tempSys.StormData ?? throw new InvalidOperationException("StormData null");
                    double nowDays = sapi.World.Calendar.TotalDays;
                    double hpd = Math.Max(1.0, sapi.World.Calendar.HoursPerDay);
                    sd.nowStormActive = false;
                    sd.nextStormTotalDays = nowDays + (hoursAhead / hpd);
                    return new { nowDays, nextStormTotalDays = sd.nextStormTotalDays, hoursAhead };
                }

                case "record_hunter_death":
                {
                    long eid = ParseL(parts[1]);
                    var ent = sapi.World.GetEntityById(eid) ?? throw new InvalidOperationException($"Entity {eid} not found");
                    var comb = ent.GetBehavior<EntityBehaviorMonsterCombat>() ?? throw new InvalidOperationException("No monster combat behavior");
                    comb.RecordHunterDeath();
                    return new { entityId = eid, hunterDied = comb.HadHunterDeath };
                }

                case "hit_hook_test":
                {
                    // hit_hook_test <playerName> <baseTargetId> <hookTargetId> — verifies zero-DLL fangforge.weaponTraits "hit" bonusDamage dispatch
                    var pl = FindPlayer(parts[1]);
                    var baseTarget = sapi.World.GetEntityById(ParseL(parts[2])) ?? throw new InvalidOperationException("baseTarget missing");
                    var hookTarget = parts.Length > 3
                        ? (sapi.World.GetEntityById(ParseL(parts[3])) ?? throw new InvalidOperationException("hookTarget missing"))
                        : baseTarget;
                    var traits = sapi.ObjectCache[FangForgeSystem.WeaponTraitsCacheKey] as Dictionary<string, Action<ITreeAttribute>>
                                 ?? throw new InvalidOperationException("weaponTraits cache missing");
                    traits.TryGetValue("fangforge:rustbane_stability", out var orig);
                    int hitInvocations = 0;
                    string seenWeapon = "";
                    try
                    {
                        var hpBase = baseTarget.GetBehavior<EntityBehaviorHealth>();
                        float beforeBase = hpBase.Health;
                        var dsrc1 = new DamageSource
                        {
                            Source = EnumDamageSource.Player,
                            Type = EnumDamageType.SlashingAttack,
                            SourceEntity = pl.Entity,
                            CauseEntity = pl.Entity,
                            HitPosition = new Vec3d(0, 0.8, 0.4),
                            IgnoreInvFrames = true
                        };
                        baseTarget.ReceiveDamage(dsrc1, 4.0f);
                        float baseDelta = beforeBase - hpBase.Health;

                        traits["fangforge:rustbane_stability"] = ctx =>
                        {
                            if (ctx.GetString("trigger") == "hit")
                            {
                                hitInvocations++;
                                seenWeapon = ctx.GetString("weaponCode", "");
                                ctx.SetDouble("bonusDamage", 3.5);
                            }
                            else
                            {
                                orig?.Invoke(ctx);
                            }
                        };

                        var hpHook = hookTarget.GetBehavior<EntityBehaviorHealth>();
                        if (ReferenceEquals(baseTarget, hookTarget)) hpHook.Health = hpHook.MaxHealth;
                        float beforeHook = hpHook.Health;
                        hookTarget.ReceiveDamage(dsrc1, 4.0f);
                        float hookDelta = beforeHook - hpHook.Health;

                        // Also verify re-entrancy guard: a hook dealing secondary ReceiveDamage must NOT infinite-loop!
                        int recursiveCalls = 0;
                        traits["fangforge:rustbane_stability"] = ctx =>
                        {
                            if (ctx.GetString("trigger") == "hit")
                            {
                                recursiveCalls++;
                                hookTarget.ReceiveDamage(new DamageSource
                                {
                                    Source = EnumDamageSource.Player,
                                    Type = EnumDamageType.PiercingAttack,
                                    SourceEntity = pl.Entity,
                                    CauseEntity = pl.Entity,
                                    IgnoreInvFrames = true
                                }, 1.0f);
                            }
                        };
                        hpHook.Health = hpHook.MaxHealth;
                        hookTarget.ReceiveDamage(dsrc1, 2.0f);

                        return new { baseDelta, hookDelta, extra = hookDelta - baseDelta, hitInvocations, seenWeapon, recursiveCalls };
                    }
                    finally
                    {
                        if (orig != null) traits["fangforge:rustbane_stability"] = orig;
                        else traits.Remove("fangforge:rustbane_stability");
                    }
                }

                case "ward_live_stability":
                {
                    // Queries VS's live SystemTemporalStability.GetTemporalStability at a single exact coordinate (zero spatial noise)
                    double qx = ParseD(parts[1]), qy = ParseD(parts[2]), qz = ParseD(parts[3]);
                    var tempSys = sapi.ModLoader.GetModSystem<SystemTemporalStability>()
                                  ?? throw new InvalidOperationException("SystemTemporalStability missing");
                    float stab = tempSys.GetTemporalStability(qx, qy, qz);
                    return new { stab };
                }

                case "shape_norm_check":
                {
                    return new
                    {
                        aether = BlockEntityTrophyPlaque.NormalizeShapePath("aetherkin:block/wave3trophy-strigidlantern"),
                        vanilla = BlockEntityTrophyPlaque.NormalizeShapePath("fangforge:shapes/block/trophycrest-gold.json"),
                        bare = BlockEntityTrophyPlaque.NormalizeShapePath("block/trophyplaque"),
                        leadingColon = BlockEntityTrophyPlaque.NormalizeShapePath(":block/foo")
                    };
                }

                case "save_now":
                {
                    sapi.WorldManager.SaveGame.StoreData("ffprobe_save_marker", Encoding.UTF8.GetBytes("saved"));
                    return new { saved = true };
                }

                default:
                    throw new ArgumentException($"Unknown probe command: {op}");
            }
        }
    }
}
