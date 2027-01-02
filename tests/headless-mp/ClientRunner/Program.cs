using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using FangAndForge;
using Newtonsoft.Json.Linq;
using Vintagestory.API.MathTools;

namespace FangForgeMpClient
{
    internal static class Program
    {
        static int passed;
        static int failed;
        static readonly List<string> Failures = new();

        static void Check(bool cond, string label, string detail = "")
        {
            if (cond)
            {
                passed++;
                Console.WriteLine($"  [PASS] {label}{(string.IsNullOrEmpty(detail) ? "" : " — " + detail)}");
            }
            else
            {
                failed++;
                string msg = $"{label}{(string.IsNullOrEmpty(detail) ? "" : " — " + detail)}";
                Failures.Add(msg);
                Console.WriteLine($"  [FAIL] {msg}");
            }
        }

        static void Section(string title) => Console.WriteLine($"\n=== {title} ===");

        static int Main(string[] args)
        {
            string host = "127.0.0.1";
            int port = 47820;
            string phase = "standalone-part1";
            string stateFile = "/tmp/ff-mp-state.json";

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--host" && i + 1 < args.Length) host = args[++i];
                else if (args[i] == "--port" && i + 1 < args.Length) port = int.Parse(args[++i]);
                else if (args[i] == "--phase" && i + 1 < args.Length) phase = args[++i];
                else if (args[i] == "--state" && i + 1 < args.Length) stateFile = args[++i];
            }

            Console.WriteLine($"FangForgeMpClient starting: host={host}:{port} phase={phase}");

            try
            {
                switch (phase)
                {
                    case "standalone-part1":
                        RunStandalonePart1(host, port, stateFile);
                        break;
                    case "standalone-part2-reopen":
                        RunStandalonePart2Reopen(host, port, stateFile);
                        break;
                    case "coenabled":
                        RunCoenabledSuite(host, port);
                        break;
                    case "resting":
                        RunRestingSuite(host, port);
                        break;
                    default:
                        throw new ArgumentException($"Unknown phase: {phase}");
                }
            }
            catch (Exception ex)
            {
                failed++;
                Failures.Add($"UNHANDLED EXCEPTION: {ex}");
                Console.WriteLine($"  [FAIL] UNHANDLED EXCEPTION: {ex}");
            }

            Console.WriteLine($"\n========================================");
            Console.WriteLine($"PHASE {phase} SUMMARY: {passed} PASSED, {failed} FAILED");
            if (Failures.Count > 0)
            {
                Console.WriteLine("Failures:");
                foreach (var f in Failures) Console.WriteLine("  - " + f);
            }
            Console.WriteLine($"========================================");
            return failed == 0 ? 0 : 1;
        }

        static void RunStandalonePart1(string host, int port, string stateFile)
        {
            using var alpha = new HeadlessTcpClient("HunterAlpha", "ff-mp-alpha-001");
            using var bravo = new HeadlessTcpClient("HunterBravo", "ff-mp-bravo-002");

            alpha.ConnectAndJoin(host, port);
            bravo.ConnectAndJoin(host, port);

            // Base arena coordinates on superflat world (Y=3 is surface above ground Y=2)
            const int AX = 512040, AY = 3, AZ = 512040;
            alpha.Probe($"setmode HunterAlpha survival");
            bravo.Probe($"setmode HunterBravo survival");
            alpha.Probe($"tp HunterAlpha {AX + 0.5} {AY} {AZ + 0.5} 0 {GameMath.PI}");
            bravo.Probe($"tp HunterBravo {AX + 20.5} {AY} {AZ + 0.5} 0 {GameMath.PI}");
            alpha.Probe("clear_inv HunterAlpha");
            bravo.Probe("clear_inv HunterBravo");

            // =========================================================================
            // T01: Multiplayer Handshake, Channel Sync & ModConfig Layer-2 Pack Sync
            // =========================================================================
            Section("T01 — Multiplayer Handshake, Network Channels & ModConfig Pack Sync");
            var ping = alpha.Probe("ping");
            Check(alpha.IsPlaying && bravo.IsPlaying, "Two simultaneous headless TCP clients joined dedicated server");
            Check(alpha.HasChannel(FangForgeSystem.PacksChannelName), "fangforge:packs network channel registered");
            Check(alpha.HasChannel(FangForgeCombatManager.CombatChannelName), "fangforge:combat network channel registered");
            Check(alpha.ReceivedPacksPacket != null, "Client received ModConfigPacksPacket over TCP",
                $"rawJsonCount={alpha.ReceivedPacksPacket?.RawPackJsons?.Length ?? 0}");
            Check((alpha.ReceivedPacksPacket?.RawPackJsons?.Length ?? 0) >= 1,
                "Layer-2 ModConfig custom compat pack synced from server to joining client");
            Check(alpha.ReceivedCombatConfig?.Config != null && alpha.ReceivedCombatConfig.Config.ParryWindowMs == 180,
                "Client received CombatConfigSyncPacket over TCP",
                $"ParryWindowMs={alpha.ReceivedCombatConfig?.Config?.ParryWindowMs}, LagCompMs={alpha.ReceivedCombatConfig?.Config?.LagCompensationMs}");
            Check((ping["dropProfiles"]?.Value<int>() ?? 0) >= 9 && (ping["trophies"]?.Value<int>() ?? 0) >= 7,
                "Server loaded >= 9 drop profiles and >= 7 vanilla Trophy Plaque definitions",
                $"packs={ping["packs"]}, profiles={ping["dropProfiles"]}, armorSets={ping["armorSets"]}, weapons={ping["weaponLines"]}, jewels={ping["jewels"]}, trophies={ping["trophies"]}");
            Check((ping["fangforgeRecipes"]?.Value<int>() ?? 0) >= 81, "All 81 Fang & Forge grid recipes enabled",
                $"enabledRecipes={ping["fangforgeRecipes"]}");

            var tooltips = alpha.Probe("tooltips_check HunterAlpha");
            Check(tooltips["allNonEmpty"]?.Value<bool>() == true,
                "All 14 sampled weapon/armor/ordnance/harpoon/medicine tooltips render cleanly",
                $"checked={tooltips["checkedCount"]}");

            // =========================================================================
            // T02: Vanilla VS 1.22.8 Entity Wildcard Matching (Positive & Negative)
            // =========================================================================
            Section("T02 — Entity Wildcard Matching (Positive & Negative)");
            var positiveCodes = new[]
            {
                ("game:bear-brown-adult-male", "fangforge:ursidae"),
                ("game:wolf-eurasian-adult-male", "fangforge:canidae"),
                ("game:hyena-spotted-adult-male", "fangforge:canidae"),
                ("game:deer-moose-adult-male", "fangforge:cervidae"),
                ("game:sheep-bighorn-adult-male", "fangforge:caprinae"),
                ("game:pig-eurasian-adult-male", "fangforge:suidae"),
                ("game:drifter-normal", "fangforge:rust-fiends"),
                ("game:shiver-surface", "fangforge:rust-fiends"),
                ("game:bowtorn-surface", "fangforge:bowtorns"),
                ("game:locust-bronze", "fangforge:locusts"),
                ("game:bell-normal", "fangforge:bells")
            };
            int matchedPos = 0;
            foreach (var (code, expectedFam) in positiveCodes)
            {
                var sp = alpha.Probe($"spawn {code} {AX + 30} {AY} {AZ + 30}");
                bool ok = sp["hasHarvest"]?.Value<bool>() == true
                          && sp["hasCombat"]?.Value<bool>() == true
                          && string.Equals(sp["family"]?.Value<string>(), expectedFam, StringComparison.OrdinalIgnoreCase);
                if (ok) matchedPos++;
                else Console.WriteLine($"    Mismatch on {code}: {sp}");
                // Clean up test entity
                long eid = sp["entityId"].Value<long>();
                alpha.Probe($"damage {eid} 0 Crushing 999 0 0.5 0");
            }
            Check(matchedPos == positiveCodes.Length,
                $"All {positiveCodes.Length} vanilla adult/horror families matched expected profiles",
                $"{matchedPos}/{positiveCodes.Length}");

            var negativeCodes = new[] { "game:wolf-eurasian-baby-male", "game:locust-bronze-hacked", "game:trader-male-survivalgoods-temperate" };
            int negExcluded = 0;
            foreach (var code in negativeCodes)
            {
                var sp = alpha.Probe($"spawn {code} {AX + 35} {AY} {AZ + 35}");
                if (sp["hasHarvest"]?.Value<bool>() == false && sp["hasCombat"]?.Value<bool>() == false)
                    negExcluded++;
                else
                    Console.WriteLine($"    Unexpected match on excluded {code}: {sp}");
                long eid = sp["entityId"].Value<long>();
                alpha.Probe($"damage {eid} 0 Crushing 999 0 0.5 0");
            }
            Check(negExcluded == negativeCodes.Length,
                "Negative entity checks: baby pup, hacked locust, and trader excluded cleanly",
                $"{negExcluded}/{negativeCodes.Length}");

            // =========================================================================
            // T03: 6-Zone Targeted Monster Combat, Slash-only Tail Sever, Head/Carapace Break & Tempo
            // =========================================================================
            Section("T03 — 6-Zone Combat, Tail Sever, Head/Carapace Break & Tempo States");
            // 1. Wolf Tail Sever: negative Blunt check -> positive Slash sever spawns mid-fight drop!
            var wolf = alpha.Probe($"spawn game:wolf-eurasian-adult-male {AX + 2.0} {AY} {AZ + 2.0} 1.0 - - 0");
            long wolfId = wolf["entityId"].Value<long>();
            // Aim dynamically at the wolf's live local tail (-Forward) so turning AI never races the hit-zone check
            var bluntTail = alpha.Probe($"damage {wolfId} {alpha.Probe("player HunterAlpha")["entityId"]} BluntAttack 7 local_tail");
            var wolfMid = alpha.Probe($"entity {wolfId}");
            bool tailNotSeveredByBlunt = !(wolfMid["brokenParts"]?.ToObject<string[]>()?.Contains("tail") ?? false);
            Check(bluntTail["zone"]?.Value<string>() == "tail" && bluntTail["alive"]?.Value<bool>() == true && tailNotSeveredByBlunt,
                "Negative: Blunt hit to Wolf tail resolves 'tail' zone but refuses Tail Sever");

            alpha.Probe($"set_hp {wolfId} 15");
            alpha.Probe($"give HunterAlpha item:fangforge:falx-ursine 1 0");
            var slashTail = alpha.Probe($"damage {wolfId} {alpha.Probe("player HunterAlpha")["entityId"]} SlashingAttack 6 local_tail");
            var wolfAfterSlash = alpha.Probe($"entity {wolfId}");
            bool tailSevered = wolfAfterSlash["brokenParts"]?.ToObject<string[]>()?.Contains("tail") ?? false;
            var dropsNearWolf = alpha.Probe($"count_drops {AX + 2.0} {AY} {AZ + 2.0} 5");
            bool severedDropOnGround = dropsNearWolf["items"]?.Any(i => i["code"]?.Value<string>() == "fangforge:canid-pelt") ?? false;
            Check(tailSevered && severedDropOnGround,
                "Positive: Slash hit to Wolf tail triggers TAIL SEVER and spawns mid-fight drop on ground",
                $"zone={slashTail["zone"]}, alive={slashTail["alive"]}, broken={string.Join(",", wolfAfterSlash["brokenParts"]?.ToObject<string[]>() ?? Array.Empty<string>())}, drops={dropsNearWolf["count"]}");

            // 2. Bear Head Break, Topple, Enraged -> Limping Tempo States
            var bear = alpha.Probe($"spawn game:bear-brown-adult-male {AX + 4.0} {AY} {AZ + 4.0} 1.24 - - 0");
            long bearId = bear["entityId"].Value<long>();
            long alphaEid = alpha.Probe("player HunterAlpha")["entityId"].Value<long>();
            alpha.Probe("give HunterAlpha item:fangforge:maul-ursine 1 0");
            // Aim dynamically at the bear's live local head (+Forward) so turning AI never races the hit-zone check
            var headHit = alpha.Probe($"damage {bearId} {alphaEid} BluntAttack 15 local_head");
            Thread.Sleep(650); // Allow 0.5s combat tick to update tempo state
            var bearAfterHead = alpha.Probe($"entity {bearId}");
            bool headBroken = bearAfterHead["brokenParts"]?.ToObject<string[]>()?.Contains("head") ?? false;
            Check(headHit["zone"]?.Value<string>() == "head" && headBroken && bearAfterHead["toppled"]?.Value<bool>() == true,
                "Blunt Maul overhead to Bear head triggers HEAD BREAK + Topple window",
                $"zone={headHit["zone"]}, state={bearAfterHead["state"]}, toppled={bearAfterHead["toppled"]}");
            Check(bearAfterHead["state"]?.Value<string>() == "enraged",
                "Heavy burst damage shifts sturdy Bear into ENRAGED tempo state",
                $"state={bearAfterHead["state"]}");

            // Reduce Bear HP <= 25% -> Limping state + fangforgeCaptureReady
            alpha.Probe($"set_hp {bearId} 4");
            Thread.Sleep(650);
            var bearLimp = alpha.Probe($"entity {bearId}");
            Check(bearLimp["state"]?.Value<string>() == "limping" && bearLimp["captureReady"]?.Value<bool>() == true,
                "Bear at <=25% HP transitions cleanly to LIMPING and sets fangforgeCaptureReady=true",
                $"state={bearLimp["state"]}, captureReady={bearLimp["captureReady"]}");

            // =========================================================================
            // T04: Capture vs. Slay (Positive & Negative via Real Multiplayer EntityInteraction!)
            // =========================================================================
            Section("T04 — Capture vs. Slay (Positive & Negative via Multiplayer Packets)");
            alpha.DrainChat();
            alpha.Probe($"tp HunterAlpha {AX + 4.0} {AY} {AZ + 2.2} 0 {GameMath.PI}");
            alpha.Probe("give HunterAlpha item:fangforge:snare-rope 3 0");
            alpha.SelectHotbarSlot(0);

            // Negative 1: Mechanical construct refuses capture & keeps fangforgeCaptureReady=false
            var loc = alpha.Probe($"spawn game:locust-bronze {AX + 4.0} {AY} {AZ + 3.2}");
            long locId = loc["entityId"].Value<long>();
            alpha.Probe($"set_hp {locId} 2");
            Thread.Sleep(600);
            var locWeak = alpha.Probe($"entity {locId}");
            alpha.SendEntityInteract(locId);
            string mechMsg = alpha.WaitForChatContaining("mechanical construct", 2500);
            Check(mechMsg != null && locWeak["captureReady"]?.Value<bool>() == false && alpha.Probe($"entity {locId}")["alive"]?.Value<bool>() == true,
                "Negative: Mechanical Locust keeps captureReady=false and refuses Capture Snare cleanly");

            // Negative 2: Temporal Horror refuses Sedative Bait
            alpha.Probe("give HunterAlpha item:fangforge:bait-sedative 3 1");
            alpha.SelectHotbarSlot(1);
            var drifter = alpha.Probe($"spawn game:drifter-normal {AX + 5.0} {AY} {AZ + 3.2}");
            long drifterId = drifter["entityId"].Value<long>();
            alpha.Probe($"set_hp {drifterId} 2");
            alpha.SendEntityInteract(drifterId);
            string horrorBaitMsg = alpha.WaitForChatContaining("does not affect temporal horrors", 2500);
            Check(horrorBaitMsg != null, "Negative: Temporal Horror refuses Sedative Hunt Bait cleanly");

            // Negative 3: Healthy Bear (>28% HP) refuses Capture Snare
            var healthyBear = alpha.Probe($"spawn game:bear-brown-adult-male {AX + 4.5} {AY} {AZ + 3.5}");
            long healthyBearId = healthyBear["entityId"].Value<long>();
            alpha.SelectHotbarSlot(0);
            alpha.SendEntityInteract(healthyBearId);
            string tooStrongMsg = alpha.WaitForChatContaining("too strong", 2500);
            Check(tooStrongMsg != null && alpha.Probe($"entity {healthyBearId}")["alive"]?.Value<bool>() == true,
                "Negative: Healthy Bear (>28% HP) refuses Capture Snare without dying");

            // Positive: Capture the Limping Bear (bearId) via real multiplayer EntityInteraction packet!
            alpha.Probe($"tp HunterAlpha {AX + 4.0} {AY} {AZ + 4.0}");
            alpha.SelectHotbarSlot(0);
            alpha.SendEntityInteract(bearId);
            string capMsg = alpha.WaitForChatContaining("CAPTURED", 3000);
            Thread.Sleep(150);
            bool capturedGone = alpha.Probe($"entity {bearId}")["exists"]?.Value<bool>() == false
                                || alpha.Probe($"entity {bearId}")["alive"]?.Value<bool>() == false;
            var capEv = alpha.Probe("capture_events");
            var capBreaks = capEv["breaks"]?.ToObject<string[]>() ?? Array.Empty<string>();
            var capDropped = capEv["dropped"]?.ToObject<string[]>() ?? Array.Empty<string>();
            bool noSkullOnCapture = !capDropped.Any(c => c.Contains("skull", StringComparison.OrdinalIgnoreCase));
            Check(capMsg != null && capturedGone,
                "Positive: Limping Bear captured over real multiplayer EntityInteraction packet",
                capMsg ?? "no chat");
            Check((capEv["count"]?.Value<int>() ?? 0) >= 1
                  && capEv["crown"]?.Value<string>() == "gold"
                  && capEv["tool"]?.Value<string>() == "fangforge:snare-rope"
                  && capBreaks.Contains("head")
                  && capEv["grade"]?.Value<string>() == "S"
                  && (capEv["score"]?.Value<int>() ?? 0) == 115
                  && noSkullOnCapture
                  && capDropped.Contains("fangforge:armorsphere-marrow"),
                "fangforge:crown-capture emits full contract (Gold, Head break, Grade S / 115, Marrow Sphere) and excludes skull trophies",
                $"grade={capEv["grade"]}, score={capEv["score"]}, tool={capEv["tool"]}, breaks=[{string.Join(",", capBreaks)}], dropped=[{string.Join(",", capDropped)}]");

            // Clean up all T03/T04 helper mobs (including T03 wolf & T04 locust) and heal player
            alpha.Probe($"clear_mobs {AX} {AY} {AZ} 35");
            alpha.Probe("heal_player HunterAlpha");
            bravo.Probe("heal_player HunterBravo");

            // =========================================================================
            // T05: Dynamic Crown-Size Carving & Non-Harvestable Death Drops
            // =========================================================================
            Section("T05 — Dynamic Crown-Size Carving & Non-Harvestable Death Drops");
            // Gold Crown Bear carving
            var goldBear = alpha.Probe($"spawn game:bear-brown-adult-male {AX + 10} {AY} {AZ + 10} 1.24");
            long goldBearId = goldBear["entityId"].Value<long>();
            Check(goldBear["crown"]?.Value<string>() == "gold",
                "Gold Crown Bear (1.24x) evaluates to Gold Crown tier", $"crown={goldBear["crown"]}");
            alpha.Probe($"damage {goldBearId} {alphaEid} SlashingAttack 999 0 0.5 0");
            alpha.Probe("give HunterAlpha item:game:knife-generic-steel 1 0");
            var carveRes = alpha.Probe($"carve HunterAlpha {goldBearId}");
            var carveEv = alpha.Probe("carve_events");
            var carveDropped = carveEv["dropped"]?.ToObject<string[]>() ?? Array.Empty<string>();
            Check((carveRes["count"]?.Value<int>() ?? 0) >= 3,
                "Steel-knife IHarvestableDrops carving yields rich merged Gold Crown bear materials",
                $"stacks={carveRes["count"]}");
            var carveBreaks = carveEv["breaks"]?.ToObject<string[]>() ?? Array.Empty<string>();
            Check(carveEv["grade"]?.Value<string>() == "S"
                  && (carveEv["score"]?.Value<int>() ?? 0) == 115
                  && carveEv["quality"]?.Value<string>() == "clean"
                  && carveBreaks.Length == 1
                  && carveDropped.Contains("fangforge:armorsphere-marrow"),
                "fangforge:crown-carve emits full contract (Gold + 1 break + Clean + 0 deaths = Grade S / 115 -> Marrow Armor Sphere)",
                $"grade={carveEv["grade"]}, score={carveEv["score"]}, quality={carveEv["quality"]}, breaks=[{string.Join(",", carveBreaks)}]");

            // Non-harvestable Locust death drop
            var locDropX = AX + 14.0;
            var loc2 = alpha.Probe($"spawn game:locust-bronze {locDropX} {AY} {AZ + 10}");
            long loc2Id = loc2["entityId"].Value<long>();
            alpha.Probe($"damage {loc2Id} {alphaEid} BluntAttack 999 0 0.5 0");
            Thread.Sleep(150);
            var locDrops = alpha.Probe($"count_drops {locDropX} {AY} {AZ + 10} 4");
            bool hasHorrorDrop = locDrops["items"]?.Any(i => (i["code"]?.Value<string>() ?? "").StartsWith("fangforge:horror-")) ?? false;
            Check(hasHorrorDrop, "Non-harvestable Locust drops Fang & Forge horror materials on death",
                $"drops={locDrops["count"]}");

            // =========================================================================
            // T06: Weapon Rank I->IV, Trophy Jewels, Bow Rank Scaling & Armor Lv 1->5 (+ Negative Guards)
            // =========================================================================
            Section("T06 — Weapon Upgrades, Trophy Jewels, Durability Ratio & Max-Tier Guards");
            alpha.Probe("clear_inv HunterAlpha");
            alpha.Probe("give HunterAlpha item:fangforge:falx-ursine 1 0");
            alpha.Probe("give HunterAlpha item:fangforge:armorsphere-bone 6 1");
            alpha.Probe("give HunterAlpha item:fangforge:jewel-partbreaker 4 2");
            // Damage falx to 50% durability to prove durability-ratio preservation (no free repair exploit!)
            var initP = alpha.Probe("player HunterAlpha");
            int halfDur = initP["mainMaxDur"].Value<int>() / 2;
            float r1Power = initP["mainPower"].Value<float>();
            alpha.Probe($"set_dur HunterAlpha 0 {halfDur}");

            var up2 = alpha.Probe("craft_upgrade HunterAlpha 0 1");
            double ratio2 = (double)up2["dur"].Value<int>() / Math.Max(1, up2["maxDur"].Value<int>());
            Check(up2["refused"]?.Value<bool>() == false && up2["rank"]?.Value<int>() == 2
                  && up2["power"]?.Value<float>() > r1Power && Math.Abs(ratio2 - 0.5) < 0.06,
                "Weapon Rank I -> II scales power & preserves 50% durability ratio",
                $"power={r1Power:0.0}->{up2["power"]:0.0}, dur={up2["dur"]}/{up2["maxDur"]} ({ratio2:P0})");

            alpha.Probe("craft_upgrade HunterAlpha 0 1"); // Rank III
            var up4 = alpha.Probe("craft_upgrade HunterAlpha 0 1"); // Rank IV
            int spheresBeforeRefuse = up4["bQtyRemaining"].Value<int>();
            var up5 = alpha.Probe("craft_upgrade HunterAlpha 0 1"); // Negative: past Rank IV!
            Check(up4["rank"]?.Value<int>() == 4 && up5["refused"]?.Value<bool>() == true && up5["bQtyRemaining"]?.Value<int>() == spheresBeforeRefuse,
                "Negative: Weapon at max Rank IV refuses further Armor Sphere upgrade without wasting sphere");

            // Socket jewels up to max, then verify full-socket refusal!
            var sock1 = alpha.Probe("craft_upgrade HunterAlpha 0 2");
            var sock2 = alpha.Probe("craft_upgrade HunterAlpha 0 2");
            var sock3 = alpha.Probe("craft_upgrade HunterAlpha 0 2");
            int jBeforeFull = sock3["bQtyRemaining"].Value<int>();
            var sockFull = alpha.Probe("craft_upgrade HunterAlpha 0 2");
            Check(sockFull["refused"]?.Value<bool>() == true && sockFull["bQtyRemaining"]?.Value<int>() == jBeforeFull,
                "Negative: Full Trophy Jewel sockets refuse extra jewel cleanly without destroying existing jewels");

            // Armor Lv 1 -> 5 + Lv 5 refusal
            alpha.Probe("give HunterAlpha item:fangforge:armor-body-ursine 1 3");
            alpha.Probe("give HunterAlpha item:fangforge:armorsphere-marrow 6 4");
            for (int lv = 2; lv <= 5; lv++) alpha.Probe("craft_upgrade HunterAlpha 3 4");
            var armorRefuse = alpha.Probe("craft_upgrade HunterAlpha 3 4");
            Check(armorRefuse["refused"]?.Value<bool>() == true && armorRefuse["armorLv"]?.Value<int>() == 5,
                "Armor Lv 1 -> 5 upgrades cleanly and refuses wasted spheres past Lv 5");

            // Hunter Bow Rank III arrow damage scaling
            alpha.Probe("give HunterAlpha item:fangforge:bow-monarch 1 0");
            var bowMob = alpha.Probe($"spawn game:bear-brown-adult-male {AX + 18} {AY} {AZ + 10}");
            long bowMobId = bowMob["entityId"].Value<long>();
            var bowR1 = alpha.Probe($"bow_damage_test HunterAlpha {bowMobId}");
            alpha.Probe($"set_hp {bowMobId} 40");
            alpha.Probe("give HunterAlpha item:fangforge:armorsphere-crown 3 1");
            alpha.Probe("craft_upgrade HunterAlpha 0 1"); // Rank II
            alpha.Probe("craft_upgrade HunterAlpha 0 1"); // Rank III
            var bowR3 = alpha.Probe($"bow_damage_test HunterAlpha {bowMobId}");
            Check(bowR3["delta"].Value<float>() > bowR1["delta"].Value<float>() * 1.15f,
                "Hunter Bow Rank III projectile damage scales cleanly above Rank I",
                $"R1={bowR1["delta"]:0.00} -> R3={bowR3["delta"]:0.00}");
            alpha.Probe($"damage {bowMobId} 0 Crushing 999 0 0.5 0");

            // =========================================================================
            // T07: Armor Sets & 2pc/3pc Live Set Bonuses
            // =========================================================================
            Section("T07 — Armor Sets & 2pc / 3pc Live Set Bonuses");
            alpha.Probe("clear_inv HunterAlpha");
            Thread.Sleep(1150);
            float baseMaxHpExtra = alpha.Probe("player HunterAlpha")["maxHpExtra"].Value<float>();
            alpha.Probe("give HunterAlpha item:fangforge:armor-head-ursine 1 armorhead");
            alpha.Probe("give HunterAlpha item:fangforge:armor-body-ursine 1 armorbody");
            alpha.Probe("give HunterAlpha item:fangforge:armor-legs-ursine 1 armorlegs");
            Thread.Sleep(1200); // Allow 1.0s EntityBehaviorFangArmorSets tick
            float ursineMaxHpExtra = alpha.Probe("player HunterAlpha")["maxHpExtra"].Value<float>();
            Check(ursineMaxHpExtra > baseMaxHpExtra + 0.5f,
                "Equipping Ursine Warplate 3pc applies live Set Bonus stats",
                $"maxhealthExtraPoints: {baseMaxHpExtra:0.00} -> {ursineMaxHpExtra:0.00}");

            alpha.Probe("clear_inv HunterAlpha");
            Thread.Sleep(1200);
            float clearedMaxHpExtra = alpha.Probe("player HunterAlpha")["maxHpExtra"].Value<float>();
            Check(Math.Abs(clearedMaxHpExtra - baseMaxHpExtra) < 0.05f,
                "Unequipping armor set cleanly removes all set bonus stat modifiers",
                $"restored={clearedMaxHpExtra:0.00}");

            // =========================================================================
            // T08: Explosive & Mechanical Ordnance (Blast Barrel, Flash-Charge, Snare Trap, Iron Bola)
            // =========================================================================
            Section("T08 — Hunter Ordnance (Blast Barrel, Flash-Charge, Snare Trap & Iron Bola)");
            alpha.Probe($"tp HunterAlpha {AX + 0.5} {AY} {AZ + 0.5} 0 {GameMath.PI}");
            // Spawn wild bear + protected trader right beside blast zone
            var blastBear = alpha.Probe($"spawn game:bear-brown-adult-male {AX + 0.5} {AY} {AZ + 3.0}");
            long blastBearId = blastBear["entityId"].Value<long>();
            var safeTrader = alpha.Probe($"spawn game:trader-male-survivalgoods-temperate {AX + 1.5} {AY} {AZ + 3.0}");
            long safeTraderId = safeTrader["entityId"].Value<long>();
            float traderHpBefore = safeTrader["hp"].Value<float>();
            float bearHpBefore = blastBear["hp"].Value<float>();

            alpha.DrainChat();
            alpha.Probe("give HunterAlpha item:fangforge:bomb-barrel 2 0");
            alpha.SelectHotbarSlot(0);
            alpha.SendHeldInteract(AX, AY, AZ + 3, blastBearId);
            string blastMsg = alpha.WaitForChatContaining("Blast Barrel detonated", 3000);
            Thread.Sleep(150);
            var bearAfterBlast = alpha.Probe($"entity {blastBearId}");
            var traderAfterBlast = alpha.Probe($"entity {safeTraderId}");
            Check(blastMsg != null && bearAfterBlast["hp"].Value<float>() < bearHpBefore && bearAfterBlast["toppled"]?.Value<bool>() == true,
                "Blast Barrel damages & staggers wild Bear over multiplayer HandInteraction",
                $"HP {bearHpBefore:0.0}->{bearAfterBlast["hp"]:0.0}");
            Check(Math.Abs(traderAfterBlast["hp"].Value<float>() - traderHpBefore) < 0.01f,
                "Negative: Blast Barrel strictly spares nearby protected Trader");

            // Concussive Flash-Charge
            alpha.Probe("give HunterAlpha item:fangforge:bomb-concussive 2 0");
            alpha.SendHeldInteract(AX, AY, AZ + 3, blastBearId);
            string concMsg = alpha.WaitForChatContaining("Concussive Flash-Charge", 3000);
            Check(concMsg != null, "Concussive Flash-Charge fires & stuns wild beasts cleanly");

            // Weighted Iron Bola (positive on wolf + negative on bonded companion)
            var bolaWolf = alpha.Probe($"spawn game:wolf-eurasian-adult-male {AX + 0.5} {AY} {AZ + 5.0}");
            long bolaWolfId = bolaWolf["entityId"].Value<long>();
            alpha.Probe("give HunterAlpha item:fangforge:bola-iron 3 0");
            alpha.SendHeldInteract(0, 0, 0, bolaWolfId);
            string bolaMsg = alpha.WaitForChatContaining("Weighted Bola entangled", 3000);
            Check(bolaMsg != null && alpha.Probe($"entity {bolaWolfId}")["toppled"]?.Value<bool>() == true,
                "Weighted Iron Bola entangles & topples wild Wolf (5.5s)");

            var bondedWolf = alpha.Probe($"spawn game:wolf-eurasian-adult-male {AX + 0.5} {AY} {AZ + 4.0} 1.0 - ff-mp-alpha-001");
            long bondedWolfId = bondedWolf["entityId"].Value<long>();
            alpha.SendHeldInteract(0, 0, 0, bondedWolfId);
            string bolaRefuse = alpha.WaitForChatContaining("Bola withheld", 3000);
            Check(bolaRefuse != null && alpha.Probe($"entity {bondedWolfId}")["toppled"]?.Value<bool>() == false,
                "Negative: Weighted Iron Bola strictly refuses bonded companion");

            // Clear previous T08 ordnance mobs before testing Snare Trap so stray beasts don't pre-spring it
            alpha.Probe($"clear_mobs {AX} {AY} {AZ} 35");
            alpha.Probe("heal_player HunterAlpha");

            // Mechanical Spring-Jaw Snare Trap (place, ignore trader/bonded, snap on wild wolf, re-arm via TCP!)
            int tx = AX + 6, ty = AY, tz = AZ;
            alpha.Probe($"setblock {tx} {ty} {tz} fangforge:snaretrap");
            var trapArmed = alpha.Probe($"blockinfo {tx} {ty} {tz}");
            Check(trapArmed["armed"]?.Value<bool>() == true, "Snare Trap placed in ARMED state");
            // Spawn bonded wolf right on trap -> MUST NOT spring!
            var trapBonded = alpha.Probe($"spawn game:wolf-eurasian-adult-male {tx + 0.5} {ty} {tz + 0.5} 1.0 - ff-mp-alpha-001");
            var noSpring = alpha.Probe($"spring_trap {tx} {ty} {tz}");
            Check(noSpring["sprung"]?.Value<bool>() == false && noSpring["armed"]?.Value<bool>() == true,
                "Negative: Snare Trap ignores bonded companion");
            alpha.Probe($"damage {trapBonded["entityId"]} 0 Crushing 999 0 0.5 0");

            // Spawn wild wolf on trap -> MUST spring (either automatically via OnTrapTick or on spring_trap)!
            var trapWolf = alpha.Probe($"spawn game:wolf-eurasian-adult-male {tx + 0.5} {ty} {tz + 0.5}");
            long trapWolfId = trapWolf["entityId"].Value<long>();
            var didSpring = alpha.Probe($"spring_trap {tx} {ty} {tz}");
            Check((didSpring["sprungCount"]?.Value<int>() ?? 0) >= 1 && didSpring["armed"]?.Value<bool>() == false
                  && alpha.Probe($"entity {trapWolfId}")["toppled"]?.Value<bool>() == true,
                "Positive: Snare Trap snaps shut on wild Wolf (6.0s topple) and transitions to SPRUNG");

            // Re-arm via real multiplayer BlockInteract TCP packet!
            alpha.Probe($"tp HunterAlpha {tx - 1.0} {ty} {tz + 0.5}");
            alpha.DrainChat();
            alpha.SendBlockInteract(tx, ty, tz);
            string rearmMsg = alpha.WaitForChatContaining("re-armed", 3000);
            Check(rearmMsg != null && alpha.Probe($"blockinfo {tx} {ty} {tz}")["armed"]?.Value<bool>() == true,
                "Re-arming Snare Trap via real multiplayer BlockInteract packet succeeds");

            // Spring it once more so we leave it SPRUNG for Save/Reopen Persistence (T15)!
            alpha.Probe($"spring_trap {tx} {ty} {tz}");
            alpha.Probe($"clear_mobs {AX} {AY} {AZ} 35");
            alpha.Probe("heal_player HunterAlpha");

            // =========================================================================
            // T09: Heavy Harpoon Gun & Barbed Bolts (Fire, Explosive Payload, Reel, Release, Protection)
            // =========================================================================
            Section("T09 — Heavy Harpoon Gun & Barbed Bolts");
            alpha.Probe($"tp HunterAlpha {AX + 0.5} {AY} {AZ + 0.5} 0 {GameMath.PI}");
            alpha.Probe("clear_inv HunterAlpha");
            alpha.Probe("give HunterAlpha item:fangforge:harpoongun-steel 1 0");
            alpha.Probe("give HunterAlpha item:fangforge:harpoonbolt-explosive 2 1");
            alpha.Probe("give HunterAlpha item:fangforge:harpoonbolt-elder 2 2");

            var harpBear = alpha.Probe($"spawn game:bear-brown-adult-male {AX + 0.5} {AY} {AZ + 10.5}");
            long harpBearId = harpBear["entityId"].Value<long>();
            float harpHpBefore = harpBear["hp"].Value<float>();
            int gunDurBefore = alpha.Probe("player HunterAlpha")["mainDur"].Value<int>();
            var fireExp = alpha.Probe("fire_harpoon HunterAlpha 0 0 1 explosive");
            Thread.Sleep(150);
            var harpBearAfter = alpha.Probe($"entity {harpBearId}");
            int gunDurAfterSurv = alpha.Probe("player HunterAlpha")["mainDur"].Value<int>();
            Check(fireExp["hit"]?.Value<bool>() == true && fireExp["hasTether"]?.Value<bool>() == true
                  && harpBearAfter["tethered"]?.Value<bool>() == true && harpBearAfter["toppled"]?.Value<bool>() == true
                  && harpBearAfter["hp"].Value<float>() < harpHpBefore - 12f
                  && gunDurAfterSurv == gunDurBefore - 1,
                "Steel Harpoon Gun + Explosive Blast-Cap Bolt pierces, detonates secondary blast, staggers, tethers Bear & wears 1 durability in Survival",
                $"zone={fireExp["zone"]}, HP {harpHpBefore:0.0}->{harpBearAfter["hp"]:0.0}, gunDur={gunDurBefore}->{gunDurAfterSurv}");

            // Pull tethered Bear further along +Z while HunterAlpha stands unbraced -> MUST receive server-authorized 'harpoon_tug' impulse packet over TCP!
            alpha.DrainFeedback();
            alpha.Probe($"tp_entity {harpBearId} {AX + 0.5} {AY} {AZ + 16.0}");
            var tugFb = alpha.WaitForFeedback("harpoon_tug", 2500);
            Check(tugFb != null && tugFb.ImpulseZ > 0.005f,
                "Multiplayer Harpoon Tug: Stretching tether on unbraced standing hunter delivers server-authorized 'harpoon_tug' client impulse toward Bear",
                $"tugImpulse=({tugFb?.ImpulseX:0.000},{tugFb?.ImpulseY:0.000},{tugFb?.ImpulseZ:0.000})");

            // Reel via real multiplayer HandInteraction packet, then Shift+RMB quick-release!
            alpha.DrainChat();
            alpha.SelectHotbarSlot(0);
            alpha.SendHeldInteract();
            string reelMsg = alpha.WaitForChatContaining("Reeling harpoon line", 3000);
            Check(reelMsg != null, "Right-clicking Harpoon Gun over TCP reels active tether");

            alpha.SetSneak(true);
            Thread.Sleep(100);
            alpha.SendHeldInteract();
            string relMsg = alpha.WaitForChatContaining("Harpoon tether released", 3000);
            alpha.SetSneak(false);
            Thread.Sleep(120);
            Check(relMsg != null && alpha.Probe($"entity {harpBearId}")["tethered"]?.Value<bool>() == false,
                "Shift+Right-clicking Harpoon Gun over TCP releases tether cleanly");

            // Creative mode harpoon firing MUST NOT damage gun durability!
            Thread.Sleep(950);
            alpha.Probe("setmode HunterAlpha creative");
            int gunDurBeforeCreative = alpha.Probe("player HunterAlpha")["mainDur"].Value<int>();
            alpha.Probe($"tp_entity {harpBearId} {AX + 0.5} {AY} {AZ + 10.5}");
            var fireCre = alpha.Probe("fire_harpoon HunterAlpha 0 0 1 elder");
            int gunDurAfterCreative = alpha.Probe("player HunterAlpha")["mainDur"].Value<int>();
            alpha.SetSneak(true);
            Thread.Sleep(80);
            alpha.SendHeldInteract();
            alpha.SetSneak(false);
            alpha.Probe("setmode HunterAlpha survival");
            Check(fireCre["fired"]?.Value<bool>() == true && gunDurAfterCreative == gunDurBeforeCreative,
                "Creative Mode Harpoon Gun firing preserves gun durability (0 wear)",
                $"dur={gunDurBeforeCreative}->{gunDurAfterCreative}");
            alpha.Probe($"damage {harpBearId} 0 Crushing 999 0 0.5 0");

            // =========================================================================
            // T10: Hunter's Forge Upgrade Anvil & 3D Crown Wall Trophy Plaque (Over Real TCP!)
            // =========================================================================
            Section("T10 — Upgrade Anvil & Wall Trophy Plaque (Over Real TCP Packets)");
            int anvilX = AX + 2, anvilY = AY, anvilZ = AZ - 2;
            int plaqueX = AX + 4, plaqueY = AY, plaqueZ = AZ - 2;
            alpha.Probe($"setblock {anvilX} {anvilY} {anvilZ} fangforge:upgradeanvil");
            alpha.Probe($"setblock {plaqueX} {plaqueY} {plaqueZ} fangforge:trophyplaque-north");
            alpha.Probe($"tp HunterAlpha {anvilX + 0.5} {AY} {anvilZ + 1.5}");

            alpha.Probe("clear_inv HunterAlpha");
            alpha.Probe("give HunterAlpha item:fangforge:maul-ursine 1 0");
            alpha.Probe("give HunterAlpha item:fangforge:armorsphere-crown 2 left");
            alpha.SelectHotbarSlot(0);
            alpha.DrainChat();
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            string anvilMsg = alpha.WaitForChatContaining("Forged", 3000);
            var afterAnvilP = alpha.Probe("player HunterAlpha");
            var anvilInfo = alpha.Probe($"blockinfo {anvilX} {anvilY} {anvilZ}");
            Check(anvilMsg != null && afterAnvilP["mainRank"]?.Value<int>() == 2 && anvilInfo["forgings"]?.Value<int>() == 1,
                "Upgrade Anvil forged Ursine Maul to Rank II via real TCP BlockInteract packet",
                $"forgings={anvilInfo["forgings"]}, power={afterAnvilP["mainPower"]:0.0}");

            // Socket Jewel on Anvil
            alpha.Probe("give HunterAlpha item:fangforge:jewel-slugger 1 left");
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            string sockAnvilMsg = alpha.WaitForChatContaining("Socketed", 3000);
            var afterSockAnvil = alpha.Probe("player HunterAlpha");
            Check(sockAnvilMsg != null && (afterSockAnvil["mainSockets"]?.ToObject<string[]>()?.Contains("fangforge:jewel-slugger") ?? false),
                "Upgrade Anvil socketed Slugger Jewel onto Rank II Maul via real TCP BlockInteract");

            // Trophy Plaque: Negative non-trophy refusal -> Positive Gold Crown mount -> Inspect -> Retrieve -> Re-mount for persistence!
            alpha.Probe($"tp HunterAlpha {plaqueX + 0.5} {AY} {plaqueZ + 1.5}");
            alpha.Probe("give HunterAlpha item:game:stick 1 1");
            alpha.SelectHotbarSlot(1);
            alpha.DrainChat();
            alpha.SendBlockInteract(plaqueX, plaqueY, plaqueZ);
            string plaqueRefuse = alpha.WaitForChatContaining("Only Crown-stamped", 3000);
            Check(plaqueRefuse != null && alpha.Probe($"blockinfo {plaqueX} {plaqueY} {plaqueZ}")["hasTrophy"]?.Value<bool>() == false,
                "Negative: Wall Trophy Plaque refuses non-trophy item cleanly");

            alpha.Probe("give HunterAlpha item:fangforge:bear-skullplate 2 2");
            alpha.Probe("stamp_trophy HunterAlpha 2 game:bear-brown-adult-male gold 1.24 2.6");
            alpha.SelectHotbarSlot(2);
            alpha.DrainChat();
            alpha.SendBlockInteract(plaqueX, plaqueY, plaqueZ);
            string mountMsg = alpha.WaitForChatContaining("Mounted", 3000);
            var plaqueMounted = alpha.Probe($"blockinfo {plaqueX} {plaqueY} {plaqueZ}");
            Check(mountMsg != null && plaqueMounted["hasTrophy"]?.Value<bool>() == true && plaqueMounted["crown"]?.Value<string>() == "gold",
                "Positive: Wall Trophy Plaque mounted Gold Crown Bear Skull-Plate over TCP",
                $"species={plaqueMounted["species"]}, crown={plaqueMounted["crown"]}");

            // Shift+RMB retrieve, then re-mount for Save/Reopen persistence test!
            alpha.SetSneak(true);
            Thread.Sleep(100);
            alpha.SendBlockInteract(plaqueX, plaqueY, plaqueZ);
            string retMsg = alpha.WaitForChatContaining("Retrieved trophy", 3000);
            alpha.SetSneak(false);
            Thread.Sleep(100);
            Check(retMsg != null && alpha.Probe($"blockinfo {plaqueX} {plaqueY} {plaqueZ}")["hasTrophy"]?.Value<bool>() == false,
                "Shift+RMB over TCP retrieves mounted trophy cleanly");

            // Re-mount Gold Crown trophy for T15 Save/Reopen Persistence!
            alpha.SelectHotbarSlot(2);
            alpha.SendBlockInteract(plaqueX, plaqueY, plaqueZ);
            alpha.WaitForChatContaining("Mounted", 3000);

            // Verify zero-DLL plaque-mounted event bus fired cleanly!
            var plaqueEv = alpha.Probe("plaque_events");
            Check((plaqueEv["count"]?.Value<int>() ?? 0) >= 2
                  && plaqueEv["crown"]?.Value<string>() == "gold"
                  && plaqueEv["species"]?.Value<string>() == "game:bear-brown-adult-male",
                "Zero-DLL Event Bus: BlockEntityTrophyPlaque published fangforge:plaque-mounted event on mount",
                $"events={plaqueEv["count"]}, crown={plaqueEv["crown"]}, species={plaqueEv["species"]}");

            // =========================================================================
            // T10b: Major Jewel Sockets, Chisel Extraction, Warmth, Weaknesses & Livestock Suppression
            // =========================================================================
            Section("T10b — Major Jewel Sockets, Chisel Extraction, Warmth, Weaknesses & Livestock Rules");
            alpha.Probe($"tp HunterAlpha {anvilX + 0.5} {AY} {anvilZ + 1.5}");
            alpha.Probe("clear_inv HunterAlpha");

            // 1. Negative (Grid Crafting): Rank I Falx (majorSockets: 0) MUST refuse Major jewel (jewel-horrorsbane) without consuming it
            alpha.Probe("give HunterAlpha item:fangforge:falx-ursine 1 0");
            alpha.Probe("give HunterAlpha item:fangforge:jewel-horrorsbane 1 1");
            var gridMajorRefuse = alpha.Probe("craft_upgrade HunterAlpha 0 1");
            Check(gridMajorRefuse["refused"]?.Value<bool>() == true
                  && gridMajorRefuse["consumeBlocked"]?.Value<bool>() == true
                  && (gridMajorRefuse["sockets"]?.ToObject<string[]>()?.Length ?? -1) == 0
                  && gridMajorRefuse["bQtyRemaining"]?.Value<int>() == 1,
                "Negative (Grid): Rank I Falx (0 Major sockets) refuses Major Jewel (both OnCreatedByCrafting & ConsumeCraftingIngredients)");

            // 2. Negative (Real TCP Anvil): Rank I Falx MUST refuse Major jewel on Upgrade Anvil without consuming it
            alpha.Probe("give HunterAlpha item:fangforge:jewel-horrorsbane 1 left");
            alpha.SelectHotbarSlot(0);
            alpha.DrainChat();
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            string majorAnvilDeny = alpha.WaitForChatContaining("Major Socket", 3000);
            var pAfterMajorDeny = alpha.Probe("player HunterAlpha");
            Check(majorAnvilDeny != null
                  && (pAfterMajorDeny["mainSockets"]?.ToObject<string[]>()?.Length ?? -1) == 0
                  && pAfterMajorDeny["offQty"]?.Value<int>() == 1,
                "Negative (Anvil TCP): Rank I Falx refuses Major Trophy Jewel & preserves off-hand jewel");

            // 3. Positive (Real TCP Anvil): Upgrade Falx to Rank III (majorSockets: 1) -> Major Jewel sockets cleanly!
            alpha.Probe("give HunterAlpha item:fangforge:armorsphere-crown 2 left");
            alpha.DrainChat();
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ); // Rank I -> II
            alpha.WaitForChatContaining("Forged", 3000);
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ); // Rank II -> III
            alpha.WaitForChatContaining("Forged", 3000);
            alpha.Probe("give HunterAlpha item:fangforge:jewel-horrorsbane 1 left");
            alpha.DrainChat();
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            string majorOkMsg = alpha.WaitForChatContaining("Socketed", 3000);
            var pRank3Major = alpha.Probe("player HunterAlpha");
            Check(majorOkMsg != null && pRank3Major["mainRank"]?.Value<int>() == 3
                  && (pRank3Major["mainSockets"]?.ToObject<string[]>()?.Contains("fangforge:jewel-horrorsbane") ?? false),
                "Positive (Anvil TCP): Rank III Falx unlocks 1 Major Socket and accepts Horror's Bane Jewel");

            // 4. Negative (Major Cap at Rank III = 1): Second Major Jewel MUST be refused even though 1 total socket remains!
            alpha.Probe("give HunterAlpha item:fangforge:jewel-wyrmslayer 1 left");
            alpha.DrainChat();
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            string secondMajorDeny = alpha.WaitForChatContaining("Major Socket", 3000);
            var pAfter2ndMajor = alpha.Probe("player HunterAlpha");
            Check(secondMajorDeny != null
                  && (pAfter2ndMajor["mainSockets"]?.ToObject<string[]>()?.Length ?? 0) == 1
                  && pAfter2ndMajor["offQty"]?.Value<int>() == 1,
                "Negative (Anvil TCP): Rank III Falx (max 1 Major) refuses 2nd Major Jewel while keeping total slot free");

            // 5. Non-Destructive Chisel Jewel Extraction on Upgrade Anvil (Positive + Negative!)
            alpha.Probe("clear_inv HunterAlpha");
            alpha.Probe("give HunterAlpha item:fangforge:falx-ursine 1 0");
            alpha.Probe("give HunterAlpha item:fangforge:armorsphere-crown 2 left");
            alpha.SelectHotbarSlot(0);
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            alpha.WaitForChatContaining("Forged", 3000);
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            alpha.WaitForChatContaining("Forged", 3000);
            alpha.Probe("give HunterAlpha item:fangforge:jewel-horrorsbane 1 left");
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            alpha.WaitForChatContaining("Socketed", 3000);
            alpha.Probe("set_dur HunterAlpha 0 222");
            alpha.Probe("give HunterAlpha item:game:chisel-iron 1 left");
            int chiselDurBefore = alpha.Probe("player HunterAlpha")["offDur"].Value<int>();
            alpha.DrainChat();
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            string extractMsg = alpha.WaitForChatContaining("Extracted", 3000);
            var pAfterExtract = alpha.Probe("player HunterAlpha");
            int jewelInvCount = alpha.Probe("count_inv HunterAlpha fangforge:jewel-horrorsbane")["total"].Value<int>();
            Check(extractMsg != null
                  && pAfterExtract["mainRank"]?.Value<int>() == 3
                  && pAfterExtract["mainDur"]?.Value<int>() == 222
                  && (pAfterExtract["mainSockets"]?.ToObject<string[]>()?.Length ?? -1) == 0
                  && jewelInvCount >= 1
                  && pAfterExtract["offDur"]?.Value<int>() == chiselDurBefore - 1,
                "Positive (Anvil TCP): Chisel cleanly extracts Horror's Bane Jewel, preserves Rank III & durability 222, costs 1 chisel durability",
                $"dur={pAfterExtract["mainDur"]}, jewelInInv={jewelInvCount}, chiselDur={chiselDurBefore}->{pAfterExtract["offDur"]}");

            // Negative Chisel extraction on 0 sockets -> refuses cleanly with 0 chisel durability cost!
            int chiselDurEmptyBefore = pAfterExtract["offDur"].Value<int>();
            alpha.DrainChat();
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            string extractEmptyMsg = alpha.WaitForChatContaining("no socketed Trophy Jewels", 3000);
            int chiselDurEmptyAfter = alpha.Probe("player HunterAlpha")["offDur"].Value<int>();
            Check(extractEmptyMsg != null && chiselDurEmptyAfter == chiselDurEmptyBefore,
                "Negative (Anvil TCP): Chisel on weapon with 0 sockets refuses cleanly with 0 chisel durability damage");

            // 6. Passive Warmth: Frostguard Jewel (+2.0) & Polar Bearskin Hearth Rug (+4.0) vs simultaneous HunterBravo control at 34.0°C
            int rugX = AX - 4, rugY = AY, rugZ = AZ - 2;
            alpha.Probe($"setblock {rugX} {rugY} {rugZ} fangforge:hearthrug-polar");
            alpha.Probe("clear_inv HunterAlpha");
            bravo.Probe("clear_inv HunterBravo");
            bravo.Probe($"tp HunterBravo {AX + 2.5} {AY} {AZ + 0.5}");

            // Equip weapon socketed with Frostguard Jewel (`warmth: 2.0`) on HunterAlpha while HunterBravo stays unarmed
            alpha.Probe($"tp HunterAlpha {anvilX + 0.5} {AY} {anvilZ + 1.5}");
            alpha.Probe("give HunterAlpha item:fangforge:falx-ursine 1 0");
            alpha.Probe("give HunterAlpha item:fangforge:jewel-frostguard 1 left");
            alpha.SelectHotbarSlot(0);
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            alpha.WaitForChatContaining("Socketed", 3000);
            alpha.Probe($"tp HunterAlpha {AX + 0.5} {AY} {AZ + 0.5}");
            alpha.Probe("body_temp HunterAlpha 34.0");
            bravo.Probe("body_temp HunterBravo 34.0");
            Thread.Sleep(2400);
            float frostguardTemp = alpha.Probe("body_temp HunterAlpha")["bodyTemp"].Value<float>();
            float controlTemp1 = bravo.Probe("body_temp HunterBravo")["bodyTemp"].Value<float>();
            float frostGain = frostguardTemp - controlTemp1;
            Check(frostGain >= 0.08f,
                "Positive: Socketed Frostguard Jewel (warmth) boosts native EntityBehaviorBodyTemperature above simultaneous control",
                $"frostguard={frostguardTemp:0.000}°C vs control={controlTemp1:0.000}°C (gain=+{frostGain:0.000}°C)");

            // Stand on Polar Bearskin Hearth Rug with empty hands (`+4.0` floor insulation warmth) vs simultaneous HunterBravo control
            alpha.Probe("clear_inv HunterAlpha");
            alpha.Probe($"tp HunterAlpha {rugX + 0.5} {rugY} {rugZ + 0.5}");
            alpha.Probe("body_temp HunterAlpha 34.0");
            bravo.Probe("body_temp HunterBravo 34.0");
            Thread.Sleep(2400);
            float rugTemp = alpha.Probe("body_temp HunterAlpha")["bodyTemp"].Value<float>();
            float controlTemp2 = bravo.Probe("body_temp HunterBravo")["bodyTemp"].Value<float>();
            float rugGain = rugTemp - controlTemp2;
            Check(rugGain >= 0.16f && rugGain > frostGain,
                "Positive: Standing on Polar Bearskin Hearth Rug boosts native body temperature insulation above control & Frostguard",
                $"polarRug={rugTemp:0.000}°C vs control={controlTemp2:0.000}°C (gain=+{rugGain:0.000}°C > frostGain=+{frostGain:0.000}°C)");
            alpha.Probe("body_temp HunterAlpha 37.0");
            bravo.Probe("body_temp HunterBravo 37.0");
            alpha.Probe($"setblock {rugX} {rugY} {rugZ} air");

            // 7. CombatProfile.Weaknesses (+12% Tactical Weakness Damage on Wolf: weaknesses = ["slash"])
            alpha.Probe("clear_inv HunterAlpha");
            alpha.Probe($"tp HunterAlpha {AX + 0.5} {AY} {AZ + 0.5}");
            var weakWolfA = alpha.Probe($"spawn game:wolf-eurasian-adult-male {AX + 0.5} {AY} {AZ + 3.0} 1.0 25");
            var weakWolfB = alpha.Probe($"spawn game:wolf-eurasian-adult-male {AX + 2.5} {AY} {AZ + 3.0} 1.0 25");
            long wwAId = weakWolfA["entityId"].Value<long>();
            long wwBId = weakWolfB["entityId"].Value<long>();
            var slashHit = alpha.Probe($"damage {wwAId} {alphaEid} SlashingAttack 5.0 0 0.5 0");
            var bluntHit = alpha.Probe($"damage {wwBId} {alphaEid} BluntAttack 5.0 0 0.5 0");
            var wwAInfo = alpha.Probe($"entity {wwAId}");
            var wwBInfo = alpha.Probe($"entity {wwBId}");
            float slashDelta = slashHit["delta"].Value<float>();
            float bluntDelta = bluntHit["delta"].Value<float>();
            Check(wwAInfo["lastWeakness"]?.Value<string>() == "slash"
                  && string.IsNullOrEmpty(wwBInfo["lastWeakness"]?.Value<string>())
                  && slashDelta > bluntDelta * 1.08f,
                "CombatProfile.Weaknesses: Wolf (weak to slash) takes +12% tactical weakness damage vs non-weakness blunt",
                $"slash={slashDelta:0.00} (weak={wwAInfo["lastWeakness"]}) vs blunt={bluntDelta:0.00} (weak='{wwBInfo["lastWeakness"]}')");
            alpha.Probe($"damage {wwAId} 0 Crushing 999 0 0.5 0");
            alpha.Probe($"damage {wwBId} 0 Crushing 999 0 0.5 0");

            // 8. Domesticated Livestock (generation >= 3) Crown Suppression vs Wild (generation 0)
            var wildRam = alpha.Probe($"spawn game:sheep-bighorn-adult-male {AX + 4.5} {AY} {AZ + 3.0} 1.24 25");
            long wildRamId = wildRam["entityId"].Value<long>();
            var wildRamInfo = alpha.Probe($"entity {wildRamId}");
            Check(wildRamInfo["suppressCrown"]?.Value<bool>() == false
                  && (wildRamInfo["infoText"]?.Value<string>()?.Contains("Hunt Crown: Gold Crown") ?? false),
                "Positive (Wild Gen 0): Wild Gold Crown Bighorn Ram displays Hunt Crown & allows Crown drops");
            alpha.Probe($"damage {wildRamId} 0 Crushing 999 0 0.5 0");

            var farmRam = alpha.Probe($"spawn game:sheep-bighorn-adult-male {AX + 6.5} {AY} {AZ + 3.0} 1.24 25");
            long farmRamId = farmRam["entityId"].Value<long>();
            var farmGenRes = alpha.Probe($"set_gen {farmRamId} 3");
            var farmRamInfo = alpha.Probe($"entity {farmRamId}");
            // Break head on gen-3 farm ram -> mid-fight ramhorn drop MUST be suppressed!
            alpha.Probe($"damage {farmRamId} {alphaEid} BluntAttack 14.0 local_head");
            var farmMidDrops = alpha.Probe($"count_drops {AX + 6.5} {AY} {AZ + 3.0} 4");
            bool farmDroppedHorn = farmMidDrops["items"]?.Any(i => i["code"]?.Value<string>() == "fangforge:ungulate-ramhorn") ?? false;
            // Kill & carve gen-3 farm ram -> MUST yield zero Crown-stamped/ancient trophies, NO [Gold Crown chat, and crownTier='none' on carve event!
            alpha.DrainChat();
            alpha.Probe($"damage {farmRamId} {alphaEid} BluntAttack 999 0 0.5 0");
            var farmCarve = alpha.Probe($"carve HunterAlpha {farmRamId}");
            var farmCarveEv = alpha.Probe("carve_events");
            string goldCrownChat = alpha.WaitForChatContaining("Gold Crown", 250);
            bool anyFarmCrownOrAncient = farmCarve["items"]?.Any(i =>
                !string.IsNullOrEmpty(i["crown"]?.Value<string>())
                || i["code"]?.Value<string>() == "fangforge:ungulate-monarchheart"
                || i["code"]?.Value<string>() == "fangforge:ungulate-ramhorn") ?? false;
            Check(farmGenRes["suppressCrown"]?.Value<bool>() == true
                  && !(farmRamInfo["infoText"]?.Value<string>()?.Contains("Hunt Crown:") ?? true)
                  && !farmDroppedHorn
                  && !anyFarmCrownOrAncient
                  && goldCrownChat == null
                  && farmCarveEv["crown"]?.Value<string>() == "none",
                "Negative (Farm Gen 3 Livestock): Generation 3 Bighorn Ram zeroes CrownTier, suppresses Hunt Crown HUD, mid-fight horn drops, Gold Crown chat/events & Crown/Ancient carves",
                $"gen={farmGenRes["generation"]}, midHorn={farmDroppedHorn}, carveEvCrown={farmCarveEv["crown"]}, goldChat={(goldCrownChat != null)}");

            // 9. Newly Covered VS 1.22.8 Wild Ungulates: Wild Muskox (caprinae) & Thomson's Gazelle (cervidae)
            var wildMuskox = alpha.Probe($"spawn game:goat-muskox-adult-male {AX + 4.5} {AY} {AZ + 5.0}");
            var wildGazelle = alpha.Probe($"spawn game:gazelle-thomson-adult-male {AX + 6.5} {AY} {AZ + 5.0}");
            Check(wildMuskox["hasHarvest"]?.Value<bool>() == true && wildMuskox["hasCombat"]?.Value<bool>() == true
                  && wildMuskox["family"]?.Value<string>() == "fangforge:caprinae"
                  && wildGazelle["hasHarvest"]?.Value<bool>() == true && wildGazelle["hasCombat"]?.Value<bool>() == true
                  && wildGazelle["family"]?.Value<string>() == "fangforge:cervidae",
                "VS 1.22.8 Wild Ungulate Coverage: Muskox (goat-*) -> caprinae & Thomson's Gazelle (gazelle-*) -> cervidae",
                $"muskox={wildMuskox["family"]}, gazelle={wildGazelle["family"]}");

            alpha.Probe($"clear_mobs {AX} {AY} {AZ} 35");

            // =========================================================================
            // T11: P06 Spike 0.1 — 50-Cycle Attack/Guard/Offhand-Swap & Lag-Tolerant Timed Parry (100ms Latency)
            // =========================================================================
            Section("T11 — P06 Spike 0.1: 50-Cycle Swap/Parry Stability & 100ms Lag-Tolerant Parry");
            alpha.Probe($"tp HunterAlpha {AX + 0.5} {AY} {AZ + 0.5} 0 {GameMath.PI}");
            alpha.Probe("heal_player HunterAlpha");
            alpha.Probe("give HunterAlpha item:fangforge:falx-ursine 1 0");
            alpha.Probe("give HunterAlpha block:game:torch-basic-lit-up 1 left");
            alpha.Probe("give HunterAlpha item:game:pickaxe-iron 1 1");

            // 1. Non-combat utility check: Pickaxe mining consumes ZERO combat stamina!
            float stamBeforeMining = alpha.Probe("player HunterAlpha")["stamina"].Value<float>();
            alpha.Probe($"setblock {AX} {AY} {AZ + 2} game:soil-medium-none");
            alpha.SelectHotbarSlot(1);
            alpha.SendBreakBlock(AX, AY, AZ + 2);
            Thread.Sleep(150);
            float stamAfterMining = alpha.Probe("player HunterAlpha")["stamina"].Value<float>();
            Check(Math.Abs(stamAfterMining - stamBeforeMining) < 0.01f,
                "Non-combat block breaking/mining consumes ZERO combat stamina",
                $"stamina={stamBeforeMining:0.0}->{stamAfterMining:0.0}");

            // 2. 50 alternating attacks, guards, and hotbar swaps with offhand torch held!
            bool anyStickyLock = false;
            for (int c = 0; c < 50; c++)
            {
                alpha.SelectHotbarSlot(0);
                alpha.SendCombatGuard(true, false, 100);
                alpha.SendCombatSwing((SwingDirection)(c % 4), 0f, GameMath.PI, 0);
                alpha.SelectHotbarSlot(1); // Hotbar swap MUST cleanly clear guard!
                alpha.SendCombatGuard(false, false, 0);
            }
            Thread.Sleep(250);
            var after50 = alpha.Probe("player HunterAlpha");
            if (after50["guarding"]?.Value<bool>() == true || after50["bracing"]?.Value<bool>() == true) anyStickyLock = true;
            Check(!anyStickyLock && (after50["offCode"]?.Value<string>() ?? "").Contains("torch"),
                "Spike 0.1: 50 alternating attacks, guards & hotbar swaps leave 0 sticky locks and preserve offhand torch",
                $"guarding={after50["guarding"]}, offhand={after50["offCode"]}");

            // 3a. Anti-Spoof Lag Comp Check: client claiming 9999ms latency over TCP MUST be ignored (server uses IServerPlayer.Ping ~1ms on loopback!)
            alpha.Probe("heal_player HunterAlpha");
            alpha.SelectHotbarSlot(0);
            var sparWolf = alpha.Probe($"spawn game:wolf-eurasian-adult-male {AX + 0.5} {AY} {AZ + 2.0}");
            long sparWolfId = sparWolf["entityId"].Value<long>();
            alpha.DrainFeedback();
            alpha.SendCombatGuard(true, false, 9999); // Spoofed latency MUST be ignored by server!
            Thread.Sleep(240); // Past raw 180ms window (+ ~1ms real loopback ping) -> MUST block, NOT parry!
            var spoofHit = alpha.Probe($"damage {alphaEid} {sparWolfId} SlashingAttack 5 0 1.0 0");
            alpha.SendCombatGuard(false, false, 0);
            var postSpoofP = alpha.Probe("player HunterAlpha");
            Check(postSpoofP["lastHitParried"]?.Value<bool>() == false && postSpoofP["lastHitBlocked"]?.Value<bool>() == true,
                "Anti-Spoof Lag Comp: Server ignores client-reported 9999ms latency and uses server-measured Ping",
                $"parried={postSpoofP["lastHitParried"]}, blocked={postSpoofP["lastHitBlocked"]}, dmg={spoofHit["delta"]:0.00}");

            // 3b. Lag-tolerant Timed Parry at 120ms server-measured RTT (window=300ms; hit arrives at ~215-260ms, strictly >180ms raw window!)
            alpha.Probe("heal_player HunterAlpha");
            alpha.DrainFeedback();
            alpha.DrainChat();
            int particlesBefore = alpha.ParticlePacketsReceived;
            alpha.Probe("guard_rtt HunterAlpha true false 120"); // 120ms server-measured RTT (<= 150ms cap -> 300ms window)
            Thread.Sleep(195); // Strictly past 180ms raw window, safely inside 180+120=300ms lag-tolerant window!
            var parryHit = alpha.Probe($"damage {alphaEid} {sparWolfId} SlashingAttack 6 0 1.0 0");
            var parryFb = alpha.WaitForFeedback("parry", 2500);
            var postParryP = alpha.Probe("player HunterAlpha");
            var postParryWolf = alpha.Probe($"entity {sparWolfId}");
            alpha.SendCombatGuard(false, false, 0);
            Check(parryHit["delta"].Value<float>() <= 0.01f && parryFb != null && parryFb.ParryDeltaMs > 180
                  && postParryP["counterReady"]?.Value<bool>() == true
                  && postParryWolf["toppled"]?.Value<bool>() == true,
                "Lag-Tolerant Timed Parry (120ms server RTT, delta > 180ms) negates damage, opens Counterstrike & staggers attacker!",
                $"deltaMs={parryFb?.ParryDeltaMs}, hitStopMs={parryFb?.HitStopMs}, particles+={alpha.ParticlePacketsReceived - particlesBefore}");

            // 4. Active Guard Block (outside parry window -> 420ms) with Offhand Shield reduces damage by ~80%!
            alpha.Probe("heal_player HunterAlpha");
            alpha.Probe("give HunterAlpha item:game:shield-blackguard 1 left");
            alpha.DrainFeedback();
            alpha.SendCombatGuard(true, false, 0);
            Thread.Sleep(420); // Well past 180ms parry window -> Active Guard Block!
            var blockHit = alpha.Probe($"damage {alphaEid} {sparWolfId} SlashingAttack 5 0 1.0 0");
            var guardFb = alpha.WaitForFeedback("guard", 2500);
            alpha.SendCombatGuard(false, false, 0);
            Check(guardFb != null && blockHit["delta"].Value<float>() > 0.1f && blockHit["delta"].Value<float>() <= 1.5f,
                "Active Shield Guard outside 180ms window absorbs ~80% damage and sends 'guard' feedback",
                $"raw=5.0 -> applied={blockHit["delta"]:0.00}");
            alpha.Probe($"damage {sparWolfId} 0 Crushing 999 0 0.5 0");

            // =========================================================================
            // T12: P06 Spike 0.2 — Sweep Capsule Wall-Clank, Rate-Limit, AI LOS/Guards, 25 Interrupts & Boss Poise
            // =========================================================================
            Section("T12 — P06 Spike 0.2: Tunnel Wall-Clank, Swing Rate-Limit, AI Wall-LOS, 25 Interrupts & Boss Poise");
            // Build narrow 1-block-wide stone tunnel around HunterAlpha facing +Z
            int tunX = AX - 10, tunY = AY, tunZ = AZ;
            for (int dz = 0; dz <= 3; dz++)
            {
                alpha.Probe($"setblock {tunX - 1} {tunY} {tunZ + dz} game:rock-granite");
                alpha.Probe($"setblock {tunX - 1} {tunY + 1} {tunZ + dz} game:rock-granite");
                alpha.Probe($"setblock {tunX + 1} {tunY} {tunZ + dz} game:rock-granite");
                alpha.Probe($"setblock {tunX + 1} {tunY + 1} {tunZ + dz} game:rock-granite");
                alpha.Probe($"setblock {tunX} {tunY + 2} {tunZ + dz} game:rock-granite");
            }
            alpha.Probe($"setblock {tunX} {tunY} {tunZ + 3} game:rock-granite");
            alpha.Probe($"setblock {tunX} {tunY + 1} {tunZ + 3} game:rock-granite");
            alpha.Probe($"setblock {tunX} {tunY} {tunZ - 1} game:rock-granite");
            alpha.Probe($"setblock {tunX} {tunY + 1} {tunZ - 1} game:rock-granite");
            alpha.Probe($"tp HunterAlpha {tunX + 0.5} {tunY} {tunZ + 0.5} 0 {GameMath.PI}");
            alpha.Probe("give HunterAlpha item:fangforge:spear-canid 1 0");
            alpha.SelectHotbarSlot(0);
            var tunDrifter = alpha.Probe($"spawn game:drifter-normal {tunX + 0.5} {tunY} {tunZ + 2.2}");
            long tunDrifterId = tunDrifter["entityId"].Value<long>();
            float tunHp0 = tunDrifter["hp"].Value<float>();

            // Wide LEFT sweep with long Spear inside narrow stone tunnel MUST CLANK & deal 0 damage!
            Thread.Sleep(420);
            alpha.DrainFeedback();
            alpha.SendCombatSwing(SwingDirection.Left, 0f, GameMath.PI, 0);
            var clankFb = alpha.WaitForFeedback("wall_clank", 2500);
            float tunHpAfterClank = alpha.Probe($"entity {tunDrifterId}")["hp"].Value<float>();
            Check(clankFb != null && Math.Abs(tunHpAfterClank - tunHp0) < 0.01f,
                "Spike 0.2 Wall-Clank: Wide Spear sweep inside 1-block stone tunnel clanks off stone with 0 ghost damage");

            // Narrow THRUST + immediate back-to-back spam packet (0ms apart): 1st MUST hit cleanly, 2nd MUST be rejected by server cooldown!
            Thread.Sleep(450);
            alpha.Probe("heal_player HunterAlpha");
            alpha.Probe($"tp HunterAlpha {tunX + 0.5} {tunY} {tunZ + 0.5} 0 {GameMath.PI}");
            alpha.Probe($"tp_entity {tunDrifterId} {tunX + 0.5} {tunY} {tunZ + 2.2}");
            alpha.DrainFeedback();
            alpha.SendCombatSwing(SwingDirection.Thrust, 0f, GameMath.PI, 0);
            alpha.SendCombatSwing(SwingDirection.Thrust, 0f, GameMath.PI, 0); // Rapid spam packet inside 360ms cooldown!
            var thrustFb = alpha.WaitForFeedback("swing_hit", 2500);
            var spamFb = alpha.WaitForFeedback("swing_hit", 300);
            float tunHpAfterThrust = alpha.Probe($"entity {tunDrifterId}")["hp"].Value<float>();
            Check(thrustFb != null && tunHpAfterThrust < tunHp0,
                "Spike 0.2 Tunnel Thrust: Precision Spear Thrust fits down narrow tunnel and hits target",
                $"HP {tunHp0:0.0}->{tunHpAfterThrust:0.0}");
            Check(spamFb == null && tunHp0 - tunHpAfterThrust < 6.0f,
                "Anti-Spam Rate-Limit: Server rejects back-to-back TCP swing packet within weapon cooldown (0 extra damage)",
                $"totalDmg={tunHp0 - tunHpAfterThrust:0.0}, secondFeedback={(spamFb == null ? "none" : spamFb.EventKind)}");

            // Regression: Level Spear Thrust (pitch=PI) MUST reliably hit short/low-hitbox enemies (Locust 0.60m / crawling drifter 0.60m) on the same floor!
            alpha.Probe($"tp_entity {tunDrifterId} {AX + 12} {AY} {AZ + 12}");
            Thread.Sleep(450);
            var lowLocust = alpha.Probe($"spawn game:locust-bronze {tunX + 0.5} {tunY} {tunZ + 1.8}");
            long lowLocustId = lowLocust["entityId"].Value<long>();
            float lowLocHp0 = lowLocust["hp"].Value<float>();
            alpha.Probe($"tp HunterAlpha {tunX + 0.5} {tunY} {tunZ + 0.5} 0 {GameMath.PI}");
            alpha.Probe($"tp_entity {lowLocustId} {tunX + 0.5} {tunY} {tunZ + 1.8}");
            alpha.DrainFeedback();
            alpha.SendCombatSwing(SwingDirection.Thrust, 0f, GameMath.PI, 0);
            var lowHitFb = alpha.WaitForFeedback("swing_hit", 2500);
            float lowLocHp1 = alpha.Probe($"entity {lowLocustId}")["hp"].Value<float>();
            Check(lowHitFb != null && lowLocHp1 < lowLocHp0,
                "Low-Hitbox Sweep Envelope: Level Spear Thrust hits short-profile Bronze Locust (0.60m) cleanly on same floor",
                $"HP {lowLocHp0:0.0}->{lowLocHp1:0.0}");
            alpha.Probe($"damage {lowLocustId} 0 Crushing 999 0 0.5 0");

            // AI Wall-LOS check: solid wall blocks AiTaskTelegraphStrike LOS; peaceful farm pig does NOT flank!
            alpha.Probe($"tp_entity {tunDrifterId} {tunX + 0.5} {tunY} {tunZ + 2.2}");
            var losOpen = alpha.Probe($"los_check {tunDrifterId} HunterAlpha");
            alpha.Probe($"setblock {tunX} {tunY} {tunZ + 1} game:rock-granite");
            alpha.Probe($"setblock {tunX} {tunY + 1} {tunZ + 1} game:rock-granite");
            var losBlocked = alpha.Probe($"los_check {tunDrifterId} HunterAlpha");
            alpha.Probe($"setblock {tunX} {tunY} {tunZ + 1} air");
            alpha.Probe($"setblock {tunX} {tunY + 1} {tunZ + 1} air");
            Check(losOpen["clear"]?.Value<bool>() == true && losBlocked["clear"]?.Value<bool>() == false,
                "Tactical AI Wall-LOS: AiTaskTelegraphStrike sees through open tunnel but never strikes through solid stone walls");

            var farmPig = alpha.Probe($"spawn game:pig-eurasian-adult-male {AX + 6} {AY} {AZ + 6}");
            long farmPigId = farmPig["entityId"].Value<long>();
            var pigCalm = alpha.Probe($"pig_guard_check {farmPigId}");
            Check(pigCalm["allowedToFlank"]?.Value<bool>() == false,
                "Tactical AI Emotion Guard: Peaceful/unprovoked pigs never flank players");
            alpha.Probe($"damage {farmPigId} 0 Crushing 999 0 0.5 0");

            // Check tactical AI patches attached to Wolf & Drifter + 25 consecutive AI windup interrupts!
            var tunInfo = alpha.Probe($"entity {tunDrifterId}");
            var aiWolf = alpha.Probe($"spawn game:wolf-eurasian-adult-male {AX + 0.5} {AY} {AZ + 8.0}");
            long aiWolfId = aiWolf["entityId"].Value<long>();
            var aiWolfInfo = alpha.Probe($"entity {aiWolfId}");
            Check(aiWolfInfo["hasFlankTask"]?.Value<bool>() == true && aiWolfInfo["hasTelegraphTask"]?.Value<bool>() == true
                  && tunInfo["hasTelegraphTask"]?.Value<bool>() == true,
                "Tactical AI JSON patches (AiTaskFlankPlayer & AiTaskTelegraphStrike) loaded cleanly on Wolf & Drifter");

            int cleanInterrupts = 0;
            for (int i = 0; i < 25; i++)
            {
                var ir = alpha.Probe($"interrupt_ai {aiWolfId}");
                if (ir["interrupted"]?.Value<bool>() == true && ir["telegraphCleared"]?.Value<bool>() == true && ir["aiIntact"]?.Value<bool>() == true)
                    cleanInterrupts++;
            }
            Check(cleanInterrupts == 25,
                "Spike 0.2: 25 consecutive AI windup interrupts clear telegraph & preserve AI responsiveness",
                $"{cleanInterrupts}/25");

            // Boss Anti-Stunlock Poise Immunity (Issue #28): sturdy Bear (>=30 HP) resists 3rd rapid stagger!
            var poiseBear = alpha.Probe($"spawn game:bear-brown-adult-male {AX + 5} {AY} {AZ + 12}");
            long poiseBearId = poiseBear["entityId"].Value<long>();
            var pi1 = alpha.Probe($"interrupt_ai {poiseBearId}");
            var pi2 = alpha.Probe($"interrupt_ai {poiseBearId}");
            var pi3 = alpha.Probe($"interrupt_ai {poiseBearId}");
            Check(pi1["interrupted"]?.Value<bool>() == true && pi2["interrupted"]?.Value<bool>() == true
                  && pi2["poiseImmune"]?.Value<bool>() == true && pi3["interrupted"]?.Value<bool>() == false,
                "Balance #28 Anti-Stunlock: Sturdy Bear enters poise immunity after 2 staggers & resists 3rd rapid stagger");

            alpha.Probe($"damage {tunDrifterId} 0 Crushing 999 0 0.5 0");
            alpha.Probe($"damage {aiWolfId} 0 Crushing 999 0 0.5 0");
            alpha.Probe($"damage {poiseBearId} 0 Crushing 999 0 0.5 0");

            // =========================================================================
            // T13: P06 Core 1.1 — Directional Hit-Zone Feed, Spear Brace, Armor Matrix, PvP & Co-op Clamp
            // =========================================================================
            Section("T13 — P06 Core 1.1: Directional Hit-Zones, Spear Brace, Plate vs Blunt/Slash, PvP & Co-op Clamp");
            alpha.Probe($"tp HunterAlpha {AX + 0.5} {AY} {AZ + 0.5} 0 {GameMath.PI}");
            alpha.Probe("heal_player HunterAlpha");

            // 1. Directional Overhead Maul sweep feeds MonsterCombat 'head' zone directly!
            var dirBear = alpha.Probe($"spawn game:bear-brown-adult-male {AX + 0.5} {AY} {AZ + 2.3} 1.0 - - {GameMath.PI}");
            long dirBearId = dirBear["entityId"].Value<long>();
            alpha.Probe("give HunterAlpha item:fangforge:maul-ursine 1 0");
            alpha.SelectHotbarSlot(0);
            Thread.Sleep(500);
            alpha.Probe($"tp_entity {dirBearId} {AX + 0.5} {AY} {AZ + 2.3}");
            alpha.Probe($"set_yaw {dirBearId} {GameMath.PI}");
            alpha.DrainFeedback();
            alpha.SendCombatSwing(SwingDirection.Overhead, 0f, GameMath.PI, 0, dirBearId);
            var dirFb = alpha.WaitForFeedback("swing_hit", 2500);
            Check(dirFb != null && dirFb.HitZone == "head",
                "Directional Overhead Maul sweep feeds exact HitPosition -> Bear 'head' hit-zone",
                $"zone={dirFb?.HitZone}, dmg={dirFb?.DamageApplied:0.0}");
            alpha.Probe($"damage {dirBearId} 0 Crushing 999 0 0.5 0");

            // 2. Spear Brace vs Charging Wolf! (Negative wall-LOS check first, then open-ground interception!)
            alpha.Probe("give HunterAlpha item:fangforge:spear-canid 1 0");
            alpha.SelectHotbarSlot(0);
            var chargeWolf = alpha.Probe($"spawn game:wolf-eurasian-adult-male {AX + 0.5} {AY} {AZ + 2.6}");
            long chargeWolfId = chargeWolf["entityId"].Value<long>();
            float cwHp0 = chargeWolf["hp"].Value<float>();

            // Negative case: solid wall between braced spearman and charging wolf MUST block Spear Brace interception!
            alpha.Probe($"setblock {AX} {AY} {AZ + 1} game:rock-granite");
            alpha.Probe($"setblock {AX} {AY + 1} {AZ + 1} game:rock-granite");
            alpha.DrainFeedback();
            alpha.SendCombatGuard(true, spearBrace: true, latencyMs: 0);
            Thread.Sleep(100);
            alpha.Probe($"set_charge {chargeWolfId} 0 0 -0.25");
            var wallBraceFb = alpha.WaitForFeedback("spear_brace", 450);
            alpha.SendCombatGuard(false, spearBrace: false, latencyMs: 0);
            var cwWallAfter = alpha.Probe($"entity {chargeWolfId}");
            alpha.Probe($"setblock {AX} {AY} {AZ + 1} air");
            alpha.Probe($"setblock {AX} {AY + 1} {AZ + 1} air");
            Check(wallBraceFb == null && Math.Abs(cwWallAfter["hp"].Value<float>() - cwHp0) < 0.01f
                  && cwWallAfter["toppled"]?.Value<bool>() != true,
                "Spear Brace Wall-LOS Guard: solid wall blocks brace interception (0 damage, 0 stagger through walls)");

            // Positive case: open-ground charging wolf gets impaled & staggered!
            alpha.Probe($"tp_entity {chargeWolfId} {AX + 0.5} {AY} {AZ + 2.6}");
            alpha.DrainFeedback();
            alpha.SendCombatGuard(true, spearBrace: true, latencyMs: 0);
            Thread.Sleep(100);
            alpha.Probe($"set_charge {chargeWolfId} 0 0 -0.25");
            var braceFb = alpha.WaitForFeedback("spear_brace", 2500);
            alpha.SendCombatGuard(false, spearBrace: false, latencyMs: 0);
            var cwAfter = alpha.Probe($"entity {chargeWolfId}");
            Check(braceFb != null && cwAfter["hp"].Value<float>() < cwHp0 && cwAfter["toppled"]?.Value<bool>() == true,
                "Spear Brace intercepts charging Wolf with Pierce damage & 2.2s stagger!",
                $"HP {cwHp0:0.0}->{cwAfter["hp"]:0.0}");
            alpha.Probe($"damage {chargeWolfId} 0 Crushing 999 0 0.5 0");

            // 3. Blunt vs Slash Armor Matrix on Plate-Armored Second Headless Client (HunterBravo)!
            bravo.Probe($"tp HunterBravo {AX + 0.5} {AY} {AZ + 2.0} {GameMath.PI} {GameMath.PI}");
            bravo.Probe("clear_inv HunterBravo");
            bravo.Probe("heal_player HunterBravo");
            bravo.Probe("give HunterBravo item:fangforge:armor-head-clockwork 1 armorhead");
            bravo.Probe("give HunterBravo item:fangforge:armor-body-clockwork 1 armorbody");
            bravo.Probe("give HunterBravo item:fangforge:armor-legs-clockwork 1 armorlegs");
            var bravoInfo = bravo.Probe("player HunterBravo");
            long bravoEid = bravoInfo["entityId"].Value<long>();
            Check(bravoInfo["armorClass"]?.Value<string>() == "RigidPlate",
                "Clockwork Plate armor classifies as RigidPlate via VS 1.22.8 IWearableStatsSupplier",
                $"armorClass={bravoInfo["armorClass"]}");

            // Direct Falx Slash vs RigidPlate -> DEFLECTED! (0.58x + armor_deflect packet on defender!)
            bravo.DrainFeedback();
            var slashPlate = alpha.Probe($"damage {bravoEid} {alphaEid} SlashingAttack 5 0 1.0 0");
            var deflectFb = bravo.WaitForFeedback("armor_deflect", 2500);
            bravo.Probe("heal_player HunterBravo");
            // Direct Maul Blunt vs RigidPlate -> BRUISES THROUGH! (1.22x!)
            var bluntPlate = alpha.Probe($"damage {bravoEid} {alphaEid} BluntAttack 5 0 1.0 0");
            Check(deflectFb != null && bluntPlate["delta"].Value<float>() > slashPlate["delta"].Value<float>() * 1.5f,
                "Armor Matrix: Rigid Plate deflects Falx Slash with sparks while Blunt Maul bruises straight through!",
                $"SlashDmg={slashPlate["delta"]:0.00} vs BluntDmg={bluntPlate["delta"]:0.00}");

            // 4a. Co-op Friendly-Fire Sweep Clamping: wide Left Falx sweep next to HunterBravo deals 0 damage!
            bravo.Probe("heal_player HunterBravo");
            float bravoHpClean = bravo.Probe("player HunterBravo")["hp"].Value<float>();
            alpha.Probe("give HunterAlpha item:fangforge:falx-ursine 1 0");
            alpha.SelectHotbarSlot(0);
            Thread.Sleep(420);
            alpha.SendCombatSwing(SwingDirection.Left, 0f, GameMath.PI, 0, hintTargetId: 0);
            Thread.Sleep(200);
            float bravoHpAfterSweep = bravo.Probe("player HunterBravo")["hp"].Value<float>();
            Check(Math.Abs(bravoHpAfterSweep - bravoHpClean) < 0.01f,
                "Ecosystem #29 Friendly-Fire Sweep Clamp: wide Falx sweep protects nearby co-op teammate HunterBravo");

            // 4b. Positive PvP Direct Thrust & Counterstrike Rigid Plate Bypass over TCP!
            alpha.Probe("heal_player HunterAlpha");
            bravo.Probe("heal_player HunterBravo");
            // Alpha parries a hit from Bravo to open Counterstrike window, then delivers a direct Falx Thrust!
            alpha.SendCombatGuard(true, false, 0);
            Thread.Sleep(40);
            alpha.Probe($"damage {alphaEid} {bravoEid} SlashingAttack 4 0 1.0 0");
            alpha.SendCombatGuard(false, false, 0);
            float bravoHpPreCounter = bravo.Probe("player HunterBravo")["hp"].Value<float>();
            Thread.Sleep(420);
            alpha.DrainFeedback();
            alpha.SendCombatSwing(SwingDirection.Thrust, 0f, GameMath.PI, 0, hintTargetId: bravoEid);
            var pvpCounterFb = alpha.WaitForFeedback("swing_hit", 2500);
            var bravoPostCounter = bravo.Probe("player HunterBravo");
            Check(pvpCounterFb != null
                  && bravoPostCounter["hp"].Value<float>() < bravoHpPreCounter
                  && bravoPostCounter["lastDeflected"]?.Value<bool>() == false
                  && (bravoPostCounter["lastMatchupMult"]?.Value<float>() ?? 0f) >= 1.30f,
                "PvP Direct Thrust & Timed-Parry Counterstrike hit HunterBravo and bypass Rigid Plate deflection!",
                $"HP {bravoHpPreCounter:0.0}->{bravoPostCounter["hp"]:0.0}, deflected={bravoPostCounter["lastDeflected"]}, mult={bravoPostCounter["lastMatchupMult"]:0.00}");

            // 5. Third-party modded weapon heuristics, smithing hammer exclusion & iron chainmail classification!
            var heur = alpha.Probe("heuristics_check");
            Check(heur["pickNonCombat"]?.Value<bool>() == true
                  && heur["hammerNonCombat"]?.Value<bool>() == true
                  && heur["moddedHalberd"]?.Value<string>() == "SpearPolearm"
                  && heur["moddedHammer"]?.Value<string>() == "MaulHammer"
                  && heur["moddedKatana"]?.Value<string>() == "FalxBlade"
                  && heur["chainArmorClass"]?.Value<string>() == "ChainLamellar"
                  && heur["plateArmorClass"]?.Value<string>() == "RigidPlate",
                "Balance #28 Heuristics & Armor Matrix: utility hammer excluded, iron chainmail=ChainLamellar, steel plate=RigidPlate, 3rd-party weapons classified",
                $"chain={heur["chainArmorClass"]}, plate={heur["plateArmorClass"]}, hammerUtil={heur["hammerNonCombat"]}");

            var telem = alpha.Probe("telemetry_check");
            Check(telem["hasSweep"]?.Value<bool>() == true && telem["hasParry"]?.Value<bool>() == true && (telem["parrySamples"]?.Value<int>() ?? 0) >= 1,
                "Issue #26 Boundary Telemetry: Zero-DLL ObjectCache exposes lastSweep & parryHistory cleanly for ModWerks",
                $"lastSweepDir={telem["sweepDir"]}, parrySamples={telem["parrySamples"]}");

            // =========================================================================
            // T13b: P06 Sidestep / Evade, Ranged Penetration Curves, AiTaskShieldGuard & Death Reset
            // =========================================================================
            Section("T13b — P06 Armor-Weighted Sidestep, Ranged Curves, AiTaskShieldGuard & Death Reset");
            alpha.Probe("clear_inv HunterAlpha");
            alpha.Probe("set_trauma HunterAlpha clear");
            alpha.Probe("heal_player HunterAlpha");
            alpha.Probe($"tp HunterAlpha {AX + 0.5} {AY} {AZ + 0.5} 0 {GameMath.PI}");
            Thread.Sleep(150);

            // 1a. Unarmored Sidestep over real TCP (CombatDodgePacket ID 4) + cooldown anti-spam rejection!
            int dodgesBefore = alpha.Probe("player HunterAlpha")["dodgeCount"].Value<int>();
            alpha.DrainFeedback();
            alpha.SendCombatDodge(1f, 0f, 0f);
            alpha.SendCombatDodge(1f, 0f, 0f); // Immediate spam inside 650ms cooldown MUST be rejected!
            var unarmDodgeFb = alpha.WaitForFeedback("sidestep", 2500);
            var spamDodgeFb = alpha.WaitForFeedback("sidestep", 250);
            var pUnarmDodge = alpha.Probe("player HunterAlpha");
            float unarmImpulse = pUnarmDodge["lastDodgeImpulse"].Value<float>();
            Check(unarmDodgeFb != null && spamDodgeFb == null
                  && pUnarmDodge["dodgeCount"].Value<int>() == dodgesBefore + 1
                  && unarmImpulse >= 0.40f
                  && Math.Abs(unarmDodgeFb.ImpulseX - 0.42f) < 0.03f
                  && unarmDodgeFb.ImpulseY >= 0.12f
                  && pUnarmDodge["stamina"].Value<float>() < 95f,
                "Unarmored Sidestep fires over TCP with server-authorized client impulse (~0.42, hopY=0.13), spends stamina & rejects spam",
                $"impulse=({unarmDodgeFb?.ImpulseX:0.00},{unarmDodgeFb?.ImpulseY:0.00},{unarmDodgeFb?.ImpulseZ:0.00}), stamina={pUnarmDodge["stamina"]:0.0}");

            // 1b. Light/Unarmored Sidestep Graze Evade vs Rigid Plate 0ms Evade (no roll spam!)
            Thread.Sleep(720);
            alpha.Probe("heal_player HunterAlpha");
            alpha.Probe($"tp HunterAlpha {AX + 0.5} {AY} {AZ + 0.5} 0 {GameMath.PI}");
            Thread.Sleep(120);
            var dodgeWolf = alpha.Probe($"spawn game:wolf-eurasian-adult-male {AX + 0.5} {AY} {AZ + 2.2}");
            long dodgeWolfId = dodgeWolf["entityId"].Value<long>();
            alpha.DrainFeedback();
            alpha.SendCombatDodge(-1f, 0f, 0f);
            var evadeDodgeFb = alpha.WaitForFeedback("sidestep", 2500);
            var evadedHit = alpha.Probe($"damage {alphaEid} {dodgeWolfId} SlashingAttack 5 0 1.0 0");
            var evadeFb = alpha.WaitForFeedback("evade", 2000);
            Check(evadeDodgeFb != null && evadeFb != null && evadedHit["delta"].Value<float>() <= 0.01f,
                "Unarmored timed Sidestep graze-evades an incoming physical strike cleanly (0 damage)");

            // Equip Clockwork Plate (RigidPlate): shorter heavy step (~0.16) AND 0ms evade window!
            Thread.Sleep(720);
            alpha.Probe("heal_player HunterAlpha");
            alpha.Probe("give HunterAlpha item:fangforge:armor-head-clockwork 1 armorhead");
            alpha.Probe("give HunterAlpha item:fangforge:armor-body-clockwork 1 armorbody");
            alpha.Probe("give HunterAlpha item:fangforge:armor-legs-clockwork 1 armorlegs");
            alpha.Probe($"tp HunterAlpha {AX + 0.5} {AY} {AZ + 0.5} 0 {GameMath.PI}");
            Thread.Sleep(120);
            alpha.DrainFeedback();
            alpha.SendCombatDodge(1f, 0f, 0f);
            var plateDodgeFb = alpha.WaitForFeedback("sidestep", 2500);
            var plateHitAfterDodge = alpha.Probe($"damage {alphaEid} {dodgeWolfId} BluntAttack 5 0 1.0 0");
            var pPlateDodge = alpha.Probe("player HunterAlpha");
            float plateImpulse = pPlateDodge["lastDodgeImpulse"].Value<float>();
            Check(plateDodgeFb != null && plateImpulse < unarmImpulse * 0.50f
                  && Math.Abs(plateDodgeFb.ImpulseX - 0.16f) < 0.03f && plateDodgeFb.ImpulseY <= 0.04f
                  && pPlateDodge["lastHitEvaded"]?.Value<bool>() == false && plateHitAfterDodge["delta"].Value<float>() > 0.05f,
                "Rigid Plate Sidestep is armor-weighted (0.16 vs 0.42 client impulse) with 0ms evade window (no anime roll spam)",
                $"plateImpulse=({plateDodgeFb?.ImpulseX:0.00},{plateDodgeFb?.ImpulseY:0.00}) vs unarmImpulse={unarmImpulse:0.00}, dmgTaken={plateHitAfterDodge["delta"]:0.00}");
            alpha.Probe($"damage {dodgeWolfId} 0 Crushing 999 0 0.5 0");
            alpha.Probe("clear_inv HunterAlpha");
            alpha.Probe("set_trauma HunterAlpha clear");

            // 2. Ranged Synergy: Bodkin/Steel vs Broadhead/Flint vs Sling Armor Curves + Bow Draw-Hold Stamina Drain!
            bravo.Probe($"tp HunterBravo {AX + 0.5} {AY} {AZ + 2.5} {GameMath.PI} {GameMath.PI}");
            bravo.Probe("clear_inv HunterBravo");
            bravo.Probe("heal_player HunterBravo");
            bravo.Probe("give HunterBravo item:fangforge:armor-head-clockwork 1 armorhead");
            bravo.Probe("give HunterBravo item:fangforge:armor-body-clockwork 1 armorbody");
            bravo.Probe("give HunterBravo item:fangforge:armor-legs-clockwork 1 armorlegs");
            alpha.Probe("give HunterAlpha item:fangforge:bow-monarch 1 0");
            alpha.SelectHotbarSlot(0);

            var flintPlate = alpha.Probe($"proj_damage_test HunterAlpha {bravoEid} game:arrow-flint 6");
            bravo.Probe("heal_player HunterBravo");
            var steelPlate = alpha.Probe($"proj_damage_test HunterAlpha {bravoEid} game:arrow-steel 6");
            Check(flintPlate["deflected"]?.Value<bool>() == true
                  && steelPlate["deflected"]?.Value<bool>() == false
                  && steelPlate["delta"].Value<float>() > flintPlate["delta"].Value<float>() * 1.6f,
                "Ranged Penetration (Rigid Plate): Flint broadhead deflects with sparks while Steel bodkin punches cleanly through!",
                $"Flint={flintPlate["delta"]:0.00} (deflected={flintPlate["deflected"]}) vs Steel={steelPlate["delta"]:0.00}");

            // Negative case: Spear Brace MUST NOT impale a ranged archer across projectile hits!
            bravo.Probe("give HunterBravo item:fangforge:spear-canid 1 0");
            bravo.SelectHotbarSlot(0);
            alpha.Probe("heal_player HunterAlpha");
            float alphaHpBeforeProj = alpha.Probe("player HunterAlpha")["hp"].Value<float>();
            bravo.DrainFeedback();
            bravo.SendCombatGuard(true, spearBrace: true, latencyMs: 0);
            Thread.Sleep(240); // Past timed-parry window so brace check is isolated
            bravo.Probe("heal_player HunterBravo");
            alpha.Probe($"proj_damage_test HunterAlpha {bravoEid} game:arrow-steel 6");
            var rangedBraceFb = bravo.WaitForFeedback("spear_brace", 350);
            bravo.SendCombatGuard(false, spearBrace: false, latencyMs: 0);
            float alphaHpAfterProj = alpha.Probe("player HunterAlpha")["hp"].Value<float>();
            Check(rangedBraceFb == null && Math.Abs(alphaHpAfterProj - alphaHpBeforeProj) < 0.01f,
                "Spear Brace Ranged Guard: projectile hit does not trigger melee Spear Brace counter-impale on shooter");

            // Sling stone bullet stays BluntAttack (even while holding a sling!) & deals shock through Rigid Plate
            alpha.Probe("give HunterAlpha item:game:sling 1 0");
            alpha.SelectHotbarSlot(0);
            bravo.Probe("heal_player HunterBravo");
            var slingPlate = alpha.Probe($"proj_damage_test HunterAlpha {bravoEid} game:stone-granite 6");
            Check(slingPlate["kind"]?.Value<string>() == "sling"
                  && slingPlate["resolvedDmgType"]?.Value<string>() == "BluntAttack"
                  && slingPlate["deflected"]?.Value<bool>() == false,
                "Ranged Synergy (Sling): Stone bullet resolves BluntAttack (Concussion/Fracture path) and is not deflected as broadhead",
                $"kind={slingPlate["kind"]}, dmgType={slingPlate["resolvedDmgType"]}, mult={slingPlate["mult"]:0.00}");

            // Negative case (B1): Vanilla EntityThrownStone (non-EntityProjectile, SourceEntity != CauseEntity)
            // MUST NOT trigger Spear Brace counter-impale OR Timed Parry stagger even at close range (2.5m <= 5.5m)!
            var stoneDrifter = alpha.Probe($"spawn game:drifter-normal {AX + 0.5} {AY} {AZ + 3.0}");
            long stoneDrifterId = stoneDrifter["entityId"].Value<long>();
            alpha.Probe($"tp HunterAlpha {AX + 0.5} {AY} {AZ + 0.5} 0 {GameMath.PI}");
            alpha.Probe("give HunterAlpha item:fangforge:spear-canid 1 0");
            alpha.SelectHotbarSlot(0);
            alpha.Probe("heal_player HunterAlpha");
            alpha.DrainFeedback();
            alpha.SendCombatGuard(true, spearBrace: true, latencyMs: 0);
            Thread.Sleep(240); // Past timed-parry window: isolate Spear Brace against thrown stone
            var stoneBraceRes = alpha.Probe($"thrown_stone_test {stoneDrifterId} {alphaEid} 4");
            var stoneBraceFb = alpha.WaitForFeedback("spear_brace", 300);
            alpha.SendCombatGuard(false, spearBrace: false, latencyMs: 0);
            Check(stoneBraceRes["isEntityProjectile"]?.Value<bool>() == false
                  && stoneBraceFb == null
                  && Math.Abs(stoneBraceRes["causeDelta"].Value<float>()) < 0.01f
                  && stoneBraceRes["causeToppled"]?.Value<bool>() == false,
                "Indirect Thrown Stone (Spear Brace): EntityThrownStone never triggers melee Spear Brace impale on thrower",
                $"isProj={stoneBraceRes["isEntityProjectile"]}, causeDelta={stoneBraceRes["causeDelta"]}, toppled={stoneBraceRes["causeToppled"]}");

            // Timed Parry against EntityThrownStone at close range (2.5m) negates damage & opens Counterstrike, without staggering thrower!
            alpha.Probe("heal_player HunterAlpha");
            alpha.DrainFeedback();
            alpha.SendCombatGuard(true, spearBrace: false, latencyMs: 0);
            Thread.Sleep(35); // Inside timed-parry window
            var stoneParryRes = alpha.Probe($"thrown_stone_test {stoneDrifterId} {alphaEid} 4");
            alpha.SendCombatGuard(false, spearBrace: false, latencyMs: 0);
            Check(stoneParryRes["parried"]?.Value<bool>() == true
                  && stoneParryRes["counterReady"]?.Value<bool>() == true
                  && Math.Abs(stoneParryRes["targetDelta"].Value<float>()) < 0.01f
                  && stoneParryRes["causeToppled"]?.Value<bool>() == false,
                "Indirect Thrown Stone (Timed Parry): parrying EntityThrownStone at 2.5m negates damage without staggering thrower");

            // Remote direct hit (>5.5m away) during Timed Parry also MUST NOT tele-stagger the distant attacker!
            alpha.Probe($"tp_entity {stoneDrifterId} {AX + 0.5} {AY} {AZ + 10.0}");
            alpha.Probe("heal_player HunterAlpha");
            alpha.SendCombatGuard(true, spearBrace: false, latencyMs: 0);
            Thread.Sleep(35);
            alpha.Probe($"damage {alphaEid} {stoneDrifterId} BluntAttack 4 0 1.0 0");
            alpha.SendCombatGuard(false, spearBrace: false, latencyMs: 0);
            var remoteDrifterAfter = alpha.Probe($"entity {stoneDrifterId}");
            Check(remoteDrifterAfter["toppled"]?.Value<bool>() == false,
                "Remote Timed Parry Reach Guard: parrying an attacker >5.5m away does not stagger distant attacker");
            alpha.Probe($"damage {stoneDrifterId} 0 Crushing 999 0 0.5 0");

            // Post-parry projectile strike consumes the attacker's counterstrike window!
            alpha.Probe("give HunterAlpha item:fangforge:bow-monarch 1 0");
            alpha.SelectHotbarSlot(0);
            alpha.SendCombatGuard(true, false, 0);
            Thread.Sleep(40);
            alpha.Probe($"damage {alphaEid} {bravoEid} SlashingAttack 4 0 1.0 0");
            alpha.SendCombatGuard(false, false, 0);
            bravo.Probe("heal_player HunterBravo");
            var counterProj = alpha.Probe($"proj_damage_test HunterAlpha {bravoEid} game:arrow-flint 6");
            Check(counterProj["deflected"]?.Value<bool>() == false
                  && (counterProj["mult"]?.Value<float>() ?? 0f) >= 1.30f
                  && counterProj["attackerCounterReady"]?.Value<bool>() == false,
                "Post-Parry Projectile Counterstrike bypasses Plate deflection once and consumes the counterstrike window",
                $"mult={counterProj["mult"]:0.00}, counterRemaining={counterProj["attackerCounterReady"]}");

            // Unarmored Bravo: Broadhead flint arrow out-damages Bodkin steel arrow on flesh!
            bravo.Probe("clear_inv HunterBravo");
            bravo.Probe("heal_player HunterBravo");
            var flintFlesh = alpha.Probe($"proj_damage_test HunterAlpha {bravoEid} game:arrow-flint 6");
            bravo.Probe("heal_player HunterBravo");
            var steelFlesh = alpha.Probe($"proj_damage_test HunterAlpha {bravoEid} game:arrow-steel 6");
            Check(flintFlesh["delta"].Value<float>() > steelFlesh["delta"].Value<float>() * 1.12f,
                "Ranged Penetration (Unarmored Flesh): Broadhead flint arrow lacerates unarmored flesh harder than bodkin steel",
                $"Flint={flintFlesh["delta"]:0.00} vs Steel={steelFlesh["delta"]:0.00}");
            bravo.Probe("set_trauma HunterBravo clear");
            bravo.Probe("heal_player HunterBravo");

            // Heavy Bow Draw-Hold Stamina Drain (positive on Bow, negative on Iron Pickaxe!)
            alpha.Probe("heal_player HunterAlpha");
            float stamPreBow = alpha.Probe("player HunterAlpha")["stamina"].Value<float>();
            alpha.Probe("set_aiming HunterAlpha 1");
            Thread.Sleep(700);
            alpha.Probe("set_aiming HunterAlpha 0");
            float stamPostBow = alpha.Probe("player HunterAlpha")["stamina"].Value<float>();
            alpha.Probe("give HunterAlpha item:game:pickaxe-iron 1 0");
            alpha.Probe("heal_player HunterAlpha");
            float stamPrePick = alpha.Probe("player HunterAlpha")["stamina"].Value<float>();
            alpha.Probe("set_aiming HunterAlpha 1");
            Thread.Sleep(650);
            alpha.Probe("set_aiming HunterAlpha 0");
            float stamPostPick = alpha.Probe("player HunterAlpha")["stamina"].Value<float>();
            Check(stamPostBow < stamPreBow - 1.5f && Math.Abs(stamPostPick - stamPrePick) < 0.05f,
                "Bow Draw-Hold drains combat stamina strictly while aiming a bow (0 drain on pickaxe)",
                $"Bow {stamPreBow:0.0}->{stamPostBow:0.0}, Pickaxe {stamPrePick:0.0}->{stamPostPick:0.0}");

            // 3. Tactical AI Patches (Sawblade Locust, Corrupt Drifter, Shiver) + AiTaskShieldGuard Slash-Deflect vs Blunt Guard-Break!
            var sawLoc = alpha.Probe($"spawn game:locust-corrupt-sawblade {AX + 22} {AY} {AZ + 2}");
            long sawLocId = sawLoc["entityId"].Value<long>();
            var sawInfo = alpha.Probe($"entity {sawLocId}");
            var shivMob = alpha.Probe($"spawn game:shiver-surface {AX + 26} {AY} {AZ + 2}");
            long shivId = shivMob["entityId"].Value<long>();
            var shivInfo = alpha.Probe($"entity {shivId}");

            // Mechanical Sawblade Locust (RigidPlate): Steel bodkin arrow beats Flint broadhead!
            var locFlint = alpha.Probe($"proj_damage_test HunterAlpha {sawLocId} game:arrow-flint 6");
            alpha.Probe($"set_hp {sawLocId} 40");
            var locSteel = alpha.Probe($"proj_damage_test HunterAlpha {sawLocId} game:arrow-steel 6");
            Check(locSteel["delta"].Value<float>() > locFlint["delta"].Value<float>() * 1.6f,
                "Ranged Penetration (Mechanical Locust RigidPlate): Steel bodkin punches through carapace while Flint deflects",
                $"Flint={locFlint["delta"]:0.00} vs Steel={locSteel["delta"]:0.00}");
            alpha.Probe($"damage {sawLocId} 0 Crushing 999 0 0.5 0");
            alpha.Probe($"damage {shivId} 0 Crushing 999 0 0.5 0");

            // Guarding Corrupt Drifter: Falx Slash sweep deflects (guard stays up, 1 single armor_deflect packet); Maul Blunt SHATTERS guard!
            alpha.Probe("heal_player HunterAlpha");
            alpha.Probe($"tp HunterAlpha {AX + 0.5} {AY} {AZ + 0.5} 0 {GameMath.PI}");
            var guardDrifter = alpha.Probe($"spawn game:drifter-corrupt {AX + 0.5} {AY} {AZ + 2.1}");
            long guardDrifterId = guardDrifter["entityId"].Value<long>();
            var gdInfo = alpha.Probe($"entity {guardDrifterId}");
            Check(sawInfo["hasGuardTask"]?.Value<bool>() == true && sawInfo["hasTelegraphTask"]?.Value<bool>() == true
                  && gdInfo["hasGuardTask"]?.Value<bool>() == true && shivInfo["hasFlankTask"]?.Value<bool>() == true,
                "Verified VS 1.22.8 Tactical AI patches loaded on Sawblade Locust, Corrupt Drifter, and Shiver");

            alpha.Probe($"set_hp {guardDrifterId} 30");
            alpha.Probe($"set_ai_guard {guardDrifterId} 5.0");
            alpha.Probe("give HunterAlpha item:fangforge:falx-ursine 1 0");
            alpha.SelectHotbarSlot(0);
            Thread.Sleep(420);
            alpha.Probe("heal_player HunterAlpha");
            alpha.Probe($"tp_entity {guardDrifterId} {AX + 0.5} {AY} {AZ + 2.1}");
            alpha.DrainFeedback();
            alpha.SendCombatSwing(SwingDirection.Left, 0f, GameMath.PI, 0, guardDrifterId);
            var guardDeflFb = alpha.WaitForFeedback("armor_deflect", 2500);
            var dupDeflFb = alpha.WaitForFeedback("armor_deflect", 200);
            var gdAfterSlash = alpha.Probe($"entity {guardDrifterId}");
            float slashVsGuardDmg = 30f - gdAfterSlash["hp"].Value<float>();
            Check(guardDeflFb != null && dupDeflFb == null && gdAfterSlash["aiGuarding"]?.Value<bool>() == true && slashVsGuardDmg < 4.5f,
                "AiTaskShieldGuard (Slash Deflect): Corrupt Drifter guard deflects Falx Slash with single feedback packet & keeps guard active",
                $"dmg={slashVsGuardDmg:0.00}, guarding={gdAfterSlash["aiGuarding"]}, dupPacket={(dupDeflFb != null)}");

            alpha.Probe("heal_player HunterAlpha");
            alpha.Probe($"set_hp {guardDrifterId} 30");
            alpha.Probe($"set_ai_guard {guardDrifterId} 5.0");
            alpha.Probe("give HunterAlpha item:fangforge:maul-ursine 1 0");
            alpha.SelectHotbarSlot(0);
            Thread.Sleep(520);
            alpha.Probe("heal_player HunterAlpha");
            alpha.Probe($"tp_entity {guardDrifterId} {AX + 0.5} {AY} {AZ + 2.0}");
            alpha.DrainFeedback();
            alpha.SendCombatSwing(SwingDirection.Overhead, 0f, GameMath.PI, 0, guardDrifterId);
            var guardBreakFb = alpha.WaitForFeedback("guard_break", 2500);
            var gdAfterMaul = alpha.Probe($"entity {guardDrifterId}");
            float bluntVsGuardDmg = 30f - gdAfterMaul["hp"].Value<float>();
            Check(guardBreakFb != null && gdAfterMaul["aiGuarding"]?.Value<bool>() == false
                  && gdAfterMaul["toppled"]?.Value<bool>() == true && bluntVsGuardDmg > slashVsGuardDmg * 2.5f,
                "AiTaskShieldGuard (Blunt Guard-Break): Ursine Maul shatters Corrupt Drifter guard & triggers 1.8s stagger!",
                $"SlashDmg={slashVsGuardDmg:0.00} vs GuardBreakDmg={bluntVsGuardDmg:0.00}, toppled={gdAfterMaul["toppled"]}");

            alpha.Probe($"clear_mobs {AX} {AY} {AZ} 35");

            // 4. OnEntityDeath Clean Reset (Combat State + Trauma)
            alpha.Probe("heal_player HunterAlpha");
            alpha.Probe("set_trauma HunterAlpha clear");
            alpha.SendCombatGuard(true, false, 0);
            alpha.Probe("set_trauma HunterAlpha bleed 2");
            alpha.Probe("set_trauma HunterAlpha fracture 60");
            Thread.Sleep(100);
            var afterDeath = alpha.Probe("kill_and_revive HunterAlpha");
            Check(afterDeath["alive"]?.Value<bool>() == true
                  && afterDeath["guarding"]?.Value<bool>() == false
                  && afterDeath["bracing"]?.Value<bool>() == false
                  && afterDeath["counterReady"]?.Value<bool>() == false
                  && afterDeath["bleedSev"]?.Value<int>() == 0
                  && afterDeath["fractureSec"]?.Value<float>() <= 0.01f
                  && Math.Abs(afterDeath["walkSpeed"].Value<float>() - 1.0f) < 0.02f,
                "OnEntityDeath cleanly resets guard, stamina, counterstrike & trauma modifiers upon respawn",
                $"alive={afterDeath["alive"]}, guard={afterDeath["guarding"]}, bleed={afterDeath["bleedSev"]}, frac={afterDeath["fractureSec"]}, ws={afterDeath["walkSpeed"]:0.00}");
            alpha.Probe($"tp HunterAlpha {AX + 0.5} {AY} {AZ + 0.5} 0 {GameMath.PI}");

            // =========================================================================
            // T14: P06 Core 2.1 — 4-State Trauma Lifecycle, Cancel-Safe Medicine, Co-op Medic & Clinic Hook
            // =========================================================================
            Section("T14 — P06 Core 2.1: 4-State Trauma, Cancel-Safe Field Medicine & Co-op Medic");
            alpha.Probe("set_trauma HunterAlpha clear");
            alpha.Probe("heal_player HunterAlpha");
            bravo.Probe("set_trauma HunterBravo clear");
            bravo.Probe("heal_player HunterBravo");

            // 1. Bleed -> Cancel-safety (sprint/external hit/early release/firstEvent=false repeat/late stop = 0 consumed!)
            alpha.Probe("set_trauma HunterAlpha bleed 2");
            alpha.Probe("give HunterAlpha item:fangforge:med-bandage 3 0");
            var cancelEarly = alpha.Probe("use_med HunterAlpha HunterAlpha 0.8 none");
            var cancelSprint = alpha.Probe("use_med HunterAlpha HunterAlpha 3.0 cancel_sprint");
            var cancelHit = alpha.Probe("use_med HunterAlpha HunterAlpha 3.0 cancel_hit");
            var cancelHitRep = alpha.Probe("use_med HunterAlpha HunterAlpha 3.0 cancel_hit_repeat");
            var cancelHitStop = alpha.Probe("use_med HunterAlpha HunterAlpha 3.0 cancel_hit_on_stop");
            var cancelSprintStop = alpha.Probe("use_med HunterAlpha HunterAlpha 3.0 cancel_sprint_on_stop");
            Check(cancelEarly["consumed"]?.Value<int>() == 0
                  && cancelSprint["consumed"]?.Value<int>() == 0
                  && cancelHit["consumed"]?.Value<int>() == 0
                  && cancelHitRep["consumed"]?.Value<int>() == 0
                  && cancelHitStop["consumed"]?.Value<int>() == 0
                  && cancelHitStop["bleedSev"]?.Value<int>() == 2
                  && cancelSprintStop["consumed"]?.Value<int>() == 0
                  && cancelSprintStop["bleedSev"]?.Value<int>() == 2,
                "Cancel-Safety: early release, sprinting, external damage, repeat-start & late on-stop interrupts preserve Bandages (0 consumed)");

            // 2. Primitive Torn Wrap MUST complete cleanly even if an INTERNAL Bleed tick fires mid-wrap!
            alpha.Probe("give HunterAlpha item:fangforge:med-tornwrap 2 0");
            var wrapRes = alpha.Probe("use_med HunterAlpha HunterAlpha 3.6 bleed_tick");
            Check(wrapRes["consumed"]?.Value<int>() == 1 && wrapRes["bleedSev"]?.Value<int>() == 0,
                "Primitive Torn Wrap completes cleanly during live internal Bleed tick without self-cancelling!");

            // Ember Cautery emergency seal (rapid 1.4s apply)
            alpha.Probe("set_trauma HunterAlpha bleed 3");
            alpha.Probe("give HunterAlpha item:fangforge:med-cautery 2 0");
            var cautRes = alpha.Probe("use_med HunterAlpha HunterAlpha 1.5 none");
            Check(cautRes["consumed"]?.Value<int>() == 1 && cautRes["bleedSev"]?.Value<int>() == 0,
                "Ember-Heated Cautery seals Bleed Lv 3 rapidly (1.4s)");

            // Fracture -> WalkSpeed -28% -> Splint -> WalkSpeed -8% -> Hearthside recovery!
            var fracOn = alpha.Probe("set_trauma HunterAlpha fracture 40");
            float wsUnsplinted = fracOn["walkSpeed"].Value<float>();
            alpha.Probe("give HunterAlpha item:fangforge:med-splint 2 0");
            var splintRes = alpha.Probe("use_med HunterAlpha HunterAlpha 3.1 none");
            float wsSplinted = alpha.Probe("player HunterAlpha")["walkSpeed"].Value<float>();
            Check(wsUnsplinted < 0.78f && splintRes["splinted"]?.Value<bool>() == true && wsSplinted > wsUnsplinted + 0.14f,
                "Fracture applies -28% limp; Split-Stick Splint stabilizes to -8% limp",
                $"walkSpeed: {wsUnsplinted:0.00} -> {wsSplinted:0.00}");

            // Sepsis -> HealingEffectiveness -35% -> Aqua Vitae clears cleanly
            var sepOn = alpha.Probe("set_trauma HunterAlpha sepsis 60");
            float healSeptic = sepOn["healEff"].Value<float>();
            alpha.Probe("give HunterAlpha item:fangforge:med-aquavitae 2 0");
            var avRes = alpha.Probe("use_med HunterAlpha HunterAlpha 2.1 none");
            float healClean = alpha.Probe("player HunterAlpha")["healEff"].Value<float>();
            Check(healSeptic < 0.72f && avRes["sepsisSec"]?.Value<float>() <= 0.01f && healClean > healSeptic + 0.25f,
                "Sepsis impairs healing (-35%); Distilled Aqua Vitae clears Sepsis & restores healing stat",
                $"healEff: {healSeptic:0.00} -> {healClean:0.00}");

            // Concussion -> Stitch Salve clears cleanly
            alpha.Probe("set_trauma HunterAlpha concussion 30");
            alpha.Probe("give HunterAlpha item:fangforge:med-salve 2 0");
            var salveRes = alpha.Probe("use_med HunterAlpha HunterAlpha 2.5 none");
            Check(salveRes["concussionSec"]?.Value<float>() <= 0.01f,
                "Horsetail-Comfrey Stitch Salve clears Concussion cleanly");

            // Co-op Medic: fleeing out of reach cancels cleanly; standing close heals bleeding HunterBravo!
            bravo.Probe($"tp HunterBravo {AX + 0.5} {AY} {AZ + 2.0} {GameMath.PI} {GameMath.PI}");
            bravo.Probe("set_trauma HunterBravo bleed 2");
            alpha.Probe("give HunterAlpha item:fangforge:med-bandage 2 0");
            var coopFlee = alpha.Probe("use_med HunterAlpha HunterBravo 2.6 ally_flee");
            Check(coopFlee["consumed"]?.Value<int>() == 0 && coopFlee["bleedSev"]?.Value<int>() == 2,
                "Co-op Medic Cancel-Safety: ally moving >3.8m away cancels cleanly without consuming bandage");
            bravo.Probe($"tp HunterBravo {AX + 0.5} {AY} {AZ + 2.0} {GameMath.PI} {GameMath.PI}");
            var coopMed = alpha.Probe("use_med HunterAlpha HunterBravo 2.6 none");
            Check(coopMed["consumed"]?.Value<int>() == 1 && coopMed["bleedSev"]?.Value<int>() == 0,
                "Co-op Medic: HunterAlpha heals bleeding HunterBravo with Linen Field Bandage");

            // Kin & Craft Clinic Event Bus Hook (`fangforge:clinic-treat`)
            bravo.Probe("set_trauma HunterBravo bleed 2");
            bravo.Probe("set_trauma HunterBravo sepsis 50");
            var clinicRes = bravo.Probe("clinic_treat HunterBravo all");
            Check(clinicRes["hasAny"]?.Value<bool>() == false,
                "Kin & Craft Clinic Event Bus (fangforge:clinic-treat) clears active trauma with zero DLL coupling");

            // =========================================================================
            // T14b: Batch 4 — Lv 3+ Armor Jewel Sockets, Hearth Rug Aura, Horror Ward,
            //       Hunt Grade Hunter-Death Penalty & Vanilla Trophy Plaque Registry
            // =========================================================================
            Section("T14b — Batch 4: Armor Jewel Sockets, Hearth Rug Aura, Horror Ward & Hunt Grade");
            alpha.Probe("clear_inv HunterAlpha");
            bravo.Probe("clear_inv HunterBravo");
            alpha.Probe("setmode HunterAlpha survival");
            alpha.Probe($"tp HunterAlpha {anvilX + 0.5} {AY} {anvilZ + 1.5}");

            // 1. Negative: Lv 1-2 Armor refuses Trophy Jewel socketing on BOTH crafting grid AND Hunter's Anvil!
            alpha.Probe("give HunterAlpha item:fangforge:armor-body-ursine 1 0");
            alpha.Probe("give HunterAlpha item:fangforge:jewel-frostguard 2 1");
            var gridLv1Deny = alpha.Probe("craft_upgrade HunterAlpha 0 1");
            Check(gridLv1Deny["refused"]?.Value<bool>() == true
                  && gridLv1Deny["consumeBlocked"]?.Value<bool>() == true
                  && (gridLv1Deny["bQtyRemaining"]?.Value<int>() ?? 0) == 2
                  && string.IsNullOrEmpty(gridLv1Deny["armorSocket"]?.Value<string>()),
                "Negative (Grid): Lv 1 armor refuses Trophy Jewel socketing without consuming jewel");

            alpha.Probe("give HunterAlpha item:fangforge:jewel-frostguard 1 left");
            alpha.SelectHotbarSlot(0);
            alpha.DrainChat();
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            string anvilLv1Deny = alpha.WaitForChatContaining("unlocks at Lv 3", 3000);
            Check(anvilLv1Deny != null
                  && alpha.Probe("player HunterAlpha")["offQty"]?.Value<int>() == 1
                  && string.IsNullOrEmpty(alpha.Probe("player HunterAlpha")["mainArmorSocket"]?.Value<string>()),
                "Negative (Anvil): Lv 1 armor refuses Trophy Jewel socketing and preserves off-hand jewel");

            // 2. Positive: Temper armor Lv 1 -> Lv 3 on Anvil, socket Frostguard on Anvil, then upgrade Lv 3 -> Lv 4 in Grid (preserves socket!)
            alpha.Probe("give HunterAlpha item:fangforge:armorsphere-bone 2 left");
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            alpha.WaitForChatContaining("Tempered", 3000);
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            alpha.WaitForChatContaining("Tempered", 3000);
            alpha.Probe("give HunterAlpha item:fangforge:jewel-frostguard 1 left");
            alpha.DrainChat();
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            string anvilArmorSockOk = alpha.WaitForChatContaining("Armor Socket 1/1", 3000);
            var pArmorLv3 = alpha.Probe("player HunterAlpha");
            Check(anvilArmorSockOk != null
                  && pArmorLv3["mainArmorLv"]?.Value<int>() == 3
                  && pArmorLv3["mainArmorSocket"]?.Value<string>() == "fangforge:jewel-frostguard",
                "Positive (Anvil): Lv 3 Ursine chestpiece sockets Frostguard Jewel cleanly over TCP");

            // Upgrading Lv 3 -> Lv 4 in crafting grid preserves fangforgeArmorSocket!
            alpha.Probe("give HunterAlpha item:fangforge:armorsphere-marrow 1 1");
            var gridLv4Keep = alpha.Probe("craft_upgrade HunterAlpha 0 1");
            Check(gridLv4Keep["refused"]?.Value<bool>() == false
                  && gridLv4Keep["armorLv"]?.Value<int>() == 4
                  && gridLv4Keep["armorSocket"]?.Value<string>() == "fangforge:jewel-frostguard",
                "Armor Sphere Lv 3 -> Lv 4 grid upgrade preserves socketed Trophy Jewel!");

            // Negative: 2nd jewel refused on already-occupied Lv 4 armor (both Grid & Anvil)
            alpha.Probe("give HunterAlpha item:fangforge:jewel-horrorsbane 1 1");
            var gridArmorFull = alpha.Probe("craft_upgrade HunterAlpha 0 1");
            alpha.Probe("give HunterAlpha item:fangforge:jewel-horrorsbane 1 left");
            alpha.DrainChat();
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            string anvilArmorFull = alpha.WaitForChatContaining("already occupied", 3000);
            Check(gridArmorFull["refused"]?.Value<bool>() == true
                  && gridArmorFull["consumeBlocked"]?.Value<bool>() == true
                  && anvilArmorFull != null
                  && alpha.Probe("player HunterAlpha")["mainArmorSocket"]?.Value<string>() == "fangforge:jewel-frostguard",
                "Negative: Occupied Lv 4 armor socket refuses 2nd jewel on both Grid and Anvil without overwriting");

            // 3. Live Controlled Warmth A/B: Worn Lv 4 armor with Frostguard Jewel warms Alpha vs plain Lv 1 control Bravo
            alpha.Probe("equip_armor HunterAlpha 0 armorbody");
            bravo.Probe("give HunterBravo item:fangforge:armor-body-ursine 1 armorbody");
            alpha.Probe($"tp HunterAlpha {AX + 0.5} {AY} {AZ + 0.5}");
            bravo.Probe($"tp HunterBravo {AX + 4.5} {AY} {AZ + 0.5}");
            alpha.Probe("body_temp HunterAlpha 34.0");
            bravo.Probe("body_temp HunterBravo 34.0");
            Thread.Sleep(2400);
            float tAlphaArmorWarm = alpha.Probe("player HunterAlpha")["bodyTemp"].Value<float>();
            float tBravoArmorCtrl = bravo.Probe("player HunterBravo")["bodyTemp"].Value<float>();
            Check(tAlphaArmorWarm > tBravoArmorCtrl + 0.08f,
                "Worn Lv 4 Armor with socketed Frostguard Jewel warms player passively vs plain armor control",
                $"alpha={tAlphaArmorWarm:0.000}°C vs ctrl={tBravoArmorCtrl:0.000}°C");

            // 4. Non-Destructive Chisel Extraction on Armor (Anvil): recovers Frostguard, preserves Lv 4 & durability, costs 1 chisel wear!
            alpha.Probe($"tp HunterAlpha {anvilX + 0.5} {AY} {anvilZ + 1.5}");
            alpha.Probe("give HunterAlpha item:game:chisel-iron 1 left");
            int armorDurPre = alpha.Probe("player HunterAlpha")["mainDur"].Value<int>();
            int chiselDurPre = alpha.Probe("player HunterAlpha")["offDur"].Value<int>();
            alpha.DrainChat();
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            string armorExtMsg = alpha.WaitForChatContaining("Extracted", 3000);
            var pAfterArmorExt = alpha.Probe("player HunterAlpha");
            int frostInvCount = alpha.Probe("count_inv HunterAlpha fangforge:jewel-frostguard")["total"].Value<int>();
            Check(armorExtMsg != null
                  && pAfterArmorExt["mainArmorLv"]?.Value<int>() == 4
                  && pAfterArmorExt["mainDur"]?.Value<int>() == armorDurPre
                  && string.IsNullOrEmpty(pAfterArmorExt["mainArmorSocket"]?.Value<string>())
                  && pAfterArmorExt["offDur"]?.Value<int>() == chiselDurPre - 1
                  && frostInvCount >= 1,
                "Non-destructive Chisel extraction removes Armor Jewel cleanly (preserves Lv 4 & durability, costs 1 chisel wear)",
                $"lv={pAfterArmorExt["mainArmorLv"]}, dur={pAfterArmorExt["mainDur"]}/{armorDurPre}, chiselDur={pAfterArmorExt["offDur"]}/{chiselDurPre}");

            // 5. Live Combat: Worn Lv 4 Armor with Horror's Bane Jewel boosts damage vs Drifter EVEN with plain vanilla knife!
            alpha.Probe("give HunterAlpha item:fangforge:jewel-horrorsbane 1 left");
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            alpha.WaitForChatContaining("Armor Socket 1/1", 3000);
            alpha.Probe("equip_armor HunterAlpha 0 armorbody");
            alpha.Probe("give HunterAlpha item:game:knife-generic-steel 1 2");
            alpha.SelectHotbarSlot(2);
            var drfA = alpha.Probe($"spawn game:drifter-normal {AX + 6} {AY} {AZ + 6} 1.0 - - 0");
            var drfB = alpha.Probe($"spawn game:drifter-normal {AX + 8} {AY} {AZ + 6} 1.0 - - 0");
            long drfAId = drfA["entityId"].Value<long>(), drfBId = drfB["entityId"].Value<long>();
            alpha.Probe($"set_hp {drfAId} 12");
            alpha.Probe($"set_hp {drfBId} 12");
            var hitWornJewel = alpha.Probe($"damage {drfAId} {alphaEid} SlashingAttack 6 local_head");
            // Swap to plain unsocketed Ursine chestpiece on the SAME grounded player for exact A/B control!
            alpha.Probe("give HunterAlpha item:fangforge:armor-body-ursine 1 armorbody");
            var hitPlainCtrl = alpha.Probe($"damage {drfBId} {alphaEid} SlashingAttack 6 local_head");
            float dmgWorn = hitWornJewel["delta"].Value<float>();
            float dmgPlain = hitPlainCtrl["delta"].Value<float>();
            Check(dmgWorn > dmgPlain + 1.0f && Math.Abs((dmgWorn / Math.Max(0.1f, dmgPlain)) - 1.25f) < 0.05f,
                "Worn Lv 4 Armor with Horror's Bane Jewel boosts damage vs Drifter by 1.25x even with vanilla steel knife!",
                $"wornArmorJewelDmg={dmgWorn:0.00} vs plainCtrlDmg={dmgPlain:0.00}");
            alpha.Probe($"clear_mobs {AX} {AY} {AZ} 35");

            // Swap back to Frostguard on our Lv 4 Ursine chestpiece and wear it so T15 verifies persistence across restart!
            alpha.SelectHotbarSlot(0);
            alpha.Probe("give HunterAlpha item:game:chisel-iron 1 left");
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            alpha.WaitForChatContaining("Extracted", 3000);
            alpha.Probe("give HunterAlpha item:fangforge:jewel-frostguard 1 left");
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            alpha.WaitForChatContaining("Armor Socket 1/1", 3000);
            alpha.Probe("equip_armor HunterAlpha 0 armorbody");

            // 6. Hearth Rug Cozy Indoor Hunger Slowdown (Positive on rug -> Negative off rug)
            int cozyRugX = AX + 16, cozyRugY = AY, cozyRugZ = AZ - 6;
            alpha.Probe($"setblock {cozyRugX} {cozyRugY} {cozyRugZ} fangforge:hearthrug-polar");
            alpha.Probe($"tp HunterAlpha {cozyRugX + 0.5} {cozyRugY} {cozyRugZ + 0.5}");
            Thread.Sleep(1300);
            float hrOnRug = alpha.Probe("player HunterAlpha")["hungerRate"].Value<float>();
            alpha.Probe($"tp HunterAlpha {AX + 0.5} {AY} {AZ + 0.5}");
            Thread.Sleep(1300);
            float hrOffRug = alpha.Probe("player HunterAlpha")["hungerRate"].Value<float>();
            Check(hrOnRug < hrOffRug - 0.14f && Math.Abs((hrOffRug - hrOnRug) - 0.18f) < 0.02f,
                "Polar Hearth Rug slows hunger drain (-18% hungerrate) while standing on rug and clears cleanly on step-off",
                $"onRug={hrOnRug:0.00}, offRug={hrOffRug:0.00}");

            // 7. Horror-Brass Ward Lantern (`fangforge:trophyblock-horrorward`): -30% Temporal Ward, Break Cleanup & 3h Storm Chime!
            int wardX = AX + 18, wardY = AY, wardZ = AZ + 14;
            alpha.Probe($"setblock {wardX} {wardY} {wardZ} fangforge:trophyblock-horrorward");
            var wardInfo = alpha.Probe($"blockinfo {wardX} {wardY} {wardZ}");
            var wardNear = alpha.Probe($"ward_check {wardX + 5.5} {wardY + 0.5} {wardZ + 0.5} 0.50");
            var wardFar = alpha.Probe($"ward_check {wardX + 12.5} {wardY + 0.5} {wardZ + 0.5} 0.50");
            Check(wardInfo["kind"]?.Value<string>() == "horrorward"
                  && (wardNear["activeWards"]?.Value<int>() ?? 0) >= 1
                  && wardNear["nearWard"]?.Value<bool>() == true
                  && Math.Abs(wardNear["warded"].Value<float>() - 0.65f) < 0.01f
                  && wardFar["nearWard"]?.Value<bool>() == false
                  && Math.Abs(wardFar["warded"].Value<float>() - 0.50f) < 0.01f,
                "Horror-Brass Ward Lantern reduces temporal stability deficit by 30% within 10 blocks (0.50 -> 0.65) and 0% beyond 10 blocks",
                $"near={wardNear["warded"]:0.00}, far={wardFar["warded"]:0.00}");

            // Negative: breaking the ward lantern unregisters it cleanly — also capture exact unwarded live VS stability at (wardX+2.5)
            alpha.Probe($"setblock {wardX} {wardY} {wardZ} game:air");
            var wardBroken = alpha.Probe($"ward_check {wardX + 5.5} {wardY + 0.5} {wardZ + 0.5} 0.50");
            float liveStabUnwarded = alpha.Probe($"ward_live_stability {wardX + 2.5} {wardY + 0.5} {wardZ + 0.5}")["stab"].Value<float>();
            Check(wardBroken["nearWard"]?.Value<bool>() == false
                  && (wardBroken["activeWards"]?.Value<int>() ?? -1) == 0
                  && Math.Abs(wardBroken["warded"].Value<float>() - 0.50f) < 0.01f,
                "Negative: Breaking Horror-Brass Ward Lantern immediately removes stability protection & unregisters active ward");

            // Re-place ward lantern and verify exact 30% deficit reduction at the EXACT SAME coordinate through VS's live SystemTemporalStability event!
            alpha.Probe($"setblock {wardX} {wardY} {wardZ} fangforge:trophyblock-horrorward");
            float liveStabWarded = alpha.Probe($"ward_live_stability {wardX + 2.5} {wardY + 0.5} {wardZ + 0.5}")["stab"].Value<float>();
            float expectedWarded = liveStabUnwarded + (1.0f - liveStabUnwarded) * 0.30f;
            Check(liveStabUnwarded < 0.99f && Math.Abs(liveStabWarded - expectedWarded) < 0.01f,
                "Live VS SystemTemporalStability.GetTemporalStability event hook reduces deficit by exact 30% at identical coordinate",
                $"unwarded={liveStabUnwarded:0.000} -> warded={liveStabWarded:0.000} (expected={expectedWarded:0.000})");

            alpha.Probe($"tp HunterAlpha {wardX + 0.5} {AY} {wardZ + 1.5}");
            alpha.Probe("ward_storm_setup 2.0");
            alpha.DrainChat();
            alpha.SendBlockInteract(wardX, wardY, wardZ);
            string wardChimeMsg = alpha.WaitForChatContaining("chimes", 3000);
            var wardEv1 = alpha.Probe("ward_events");
            alpha.SendBlockInteract(wardX, wardY, wardZ);
            Thread.Sleep(150);
            var wardEv2 = alpha.Probe("ward_events");
            Check(wardChimeMsg != null
                  && (wardEv1["count"]?.Value<int>() ?? 0) == 1
                  && (wardEv1["hoursUntil"]?.Value<double>() ?? 99.0) <= 3.0
                  && (wardEv2["count"]?.Value<int>() ?? 0) == 1,
                "Horror-Brass Ward chimes & emits fangforge:ward-storm-warning inside 3h storm window without double-chiming",
                $"count1={wardEv1["count"]}, count2={wardEv2["count"]}, hoursUntil={wardEv1["hoursUntil"]:0.00}");

            // 8. Real Mob-Kills-Player OnEntityDeath -> Hunt Grade -15 Penalty + Slain Corpse captureReady Cleanup!
            var deathBear = alpha.Probe($"spawn game:bear-brown-adult-male {AX + 12} {AY} {AZ + 12} 1.24");
            long deathBearId = deathBear["entityId"].Value<long>();
            // Lower bear HP <= 25% so it enters captureReady=true first, then verify slaying clears captureReady & combatInfo!
            alpha.Probe($"set_hp {deathBearId} 4");
            Thread.Sleep(650);
            var bearPreDeath = alpha.Probe($"entity {deathBearId}");
            bravo.Probe($"kill_and_revive HunterBravo {deathBearId}");
            var bearAfterHunterDeath = alpha.Probe($"entity {deathBearId}");
            alpha.Probe($"damage {deathBearId} {alphaEid} SlashingAttack 999 0 0.5 0");
            var bearCorpseState = alpha.Probe($"entity {deathBearId}");
            Check(bearPreDeath["captureReady"]?.Value<bool>() == true
                  && bearCorpseState["alive"]?.Value<bool>() == false
                  && bearCorpseState["captureReady"]?.Value<bool>() == false
                  && bearCorpseState["state"]?.Value<string>() == "dead"
                  && string.IsNullOrWhiteSpace(bearCorpseState["combatInfo"]?.Value<string>()),
                "Slaying a limping creature clears fangforgeCaptureReady=false, sets state='dead', and hides capture-ready hover text",
                $"preCap={bearPreDeath["captureReady"]}, postCap={bearCorpseState["captureReady"]}, postState={bearCorpseState["state"]}");

            alpha.Probe("give HunterAlpha item:game:knife-generic-steel 1 0");
            alpha.Probe($"carve HunterAlpha {deathBearId}");
            var deathCarveEv = alpha.Probe("carve_events");
            Check(bearAfterHunterDeath["hunterDied"]?.Value<bool>() == true
                  && (deathCarveEv["score"]?.Value<int>() ?? 0) == 100
                  && deathCarveEv["grade"]?.Value<string>() == "S",
                "Real FangForgeSystem.OnEntityDeath (mob kills HunterBravo) sets hunterDied=true & removes +15 Hunt Grade bonus (115 -> 100)",
                $"hunterDied={bearAfterHunterDeath["hunterDied"]}, grade={deathCarveEv["grade"]}, score={deathCarveEv["score"]}");

            // 9. Zero-DLL fangforge.weaponTraits "hit" customHook dispatch (`bonusDamage` output + re-entrancy guard)
            alpha.Probe("give HunterAlpha item:fangforge:falx-rustbane 1 2");
            alpha.SelectHotbarSlot(2);
            var hookDrifterA = alpha.Probe($"spawn game:drifter-normal {AX + 10} {AY} {AZ + 12} 1.0 - - 0");
            var hookDrifterB = alpha.Probe($"spawn game:drifter-normal {AX + 12} {AY} {AZ + 12} 1.0 - - 0");
            long hookDrifterAId = hookDrifterA["entityId"].Value<long>();
            long hookDrifterBId = hookDrifterB["entityId"].Value<long>();
            var hitHookRes = alpha.Probe($"hit_hook_test HunterAlpha {hookDrifterAId} {hookDrifterBId}");
            Check((hitHookRes["hitInvocations"]?.Value<int>() ?? 0) == 1
                  && hitHookRes["seenWeapon"]?.Value<string>() == "fangforge:falx-rustbane"
                  && Math.Abs(hitHookRes["extra"].Value<float>() - 3.5f) < 0.05f
                  && (hitHookRes["recursiveCalls"]?.Value<int>() ?? -1) == 1,
                "Zero-DLL fangforge.weaponTraits 'hit' customHook applies bonusDamage cleanly and blocks recursive ReceiveDamage loops",
                $"base={hitHookRes["baseDelta"]:0.00}, withHook={hitHookRes["hookDelta"]:0.00}, extra={hitHookRes["extra"]:0.00}, recCalls={hitHookRes["recursiveCalls"]}");
            alpha.Probe($"clear_mobs {AX} {AY} {AZ} 35");

            // 10. Vanilla Trophy Plaque Registry (`vanilla.json` trophies[]) + TrophyDef MountShape Normalization
            var shapeNorm = alpha.Probe("shape_norm_check");
            Check(shapeNorm["aether"]?.Value<string>() == "aetherkin:shapes/block/wave3trophy-strigidlantern.json"
                  && shapeNorm["vanilla"]?.Value<string>() == "fangforge:shapes/block/trophycrest-gold.json"
                  && shapeNorm["bare"]?.Value<string>() == "fangforge:shapes/block/trophyplaque.json"
                  && shapeNorm["leadingColon"]?.Value<string>() == "fangforge:shapes/block/foo.json",
                "BlockEntityTrophyPlaque.NormalizeShapePath normalizes shorthand Aetherkin, vanilla, and leading-colon mountShape paths cleanly");

            int tuskPlaqueX = AX + 14, tuskPlaqueY = AY, tuskPlaqueZ = AZ - 4;
            alpha.Probe($"setblock {tuskPlaqueX} {tuskPlaqueY} {tuskPlaqueZ} fangforge:trophyplaque-north");
            alpha.Probe($"tp HunterAlpha {tuskPlaqueX + 0.5} {AY} {tuskPlaqueZ + 1.5}");
            alpha.Probe("give HunterAlpha item:fangforge:ungulate-boartusk 1 0");
            alpha.SelectHotbarSlot(0);
            alpha.DrainChat();
            alpha.SendBlockInteract(tuskPlaqueX, tuskPlaqueY, tuskPlaqueZ);
            string tuskMountMsg = alpha.WaitForChatContaining("Mounted", 3000);
            var tuskPlaqueInfo = alpha.Probe($"blockinfo {tuskPlaqueX} {tuskPlaqueY} {tuskPlaqueZ}");
            Check(tuskMountMsg != null && tuskPlaqueInfo["hasTrophy"]?.Value<bool>() == true,
                "Vanilla Trophy Registry: unstamped fangforge:ungulate-boartusk mounts cleanly on Wall Plaque",
                $"species={tuskPlaqueInfo["species"]}, day={tuskPlaqueInfo["day"]}");
            alpha.Probe($"setblock {tuskPlaqueX} {tuskPlaqueY} {tuskPlaqueZ} game:air");

            // 11. Four New Standalone Trophy Jewels (Pack-Stride, Alpha Howl, Monarch Crown, Butcher's Edge)
            alpha.Probe($"tp HunterAlpha {anvilX + 0.5} {AY} {anvilZ + 1.5}");
            // 11a. Pack-Stride Jewel (+8% walk speed while held, cleans up cleanly when unequipped!)
            alpha.SelectHotbarSlot(5);
            Thread.Sleep(1300);
            float wsBaseStride = alpha.Probe("player HunterAlpha")["walkSpeed"].Value<float>();
            alpha.Probe("give HunterAlpha item:fangforge:falx-ursine 1 4");
            alpha.Probe("give HunterAlpha item:fangforge:jewel-packstride 1 left");
            alpha.SelectHotbarSlot(4);
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            alpha.WaitForChatContaining("Socketed", 3000);
            Thread.Sleep(1300);
            float wsWithStride = alpha.Probe("player HunterAlpha")["walkSpeed"].Value<float>();
            alpha.SelectHotbarSlot(5);
            Thread.Sleep(1300);
            float wsAfterStride = alpha.Probe("player HunterAlpha")["walkSpeed"].Value<float>();
            Check(Math.Abs((wsWithStride - wsBaseStride) - 0.08f) < 0.02f
                  && Math.Abs(wsAfterStride - wsBaseStride) < 0.02f,
                "Pack-Stride Trophy Jewel grants +8% passive walkSpeed while equipped and removes cleanly on unequip",
                $"base={wsBaseStride:0.00} -> stride={wsWithStride:0.00} -> off={wsAfterStride:0.00}");

            // 11b. Alpha Howl Jewel (+20% opening-strike Ambush damage on undamaged target vs 0% on wounded target!)
            alpha.Probe("give HunterAlpha item:fangforge:falx-ursine 1 4");
            alpha.Probe("give HunterAlpha item:fangforge:jewel-howlrally 1 left");
            alpha.SelectHotbarSlot(4);
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            alpha.WaitForChatContaining("Socketed", 3000);
            var ambFull = alpha.Probe($"spawn game:drifter-normal {AX + 6} {AY} {AZ + 8} 1.0 - - 0");
            var ambHurt = alpha.Probe($"spawn game:drifter-normal {AX + 8} {AY} {AZ + 8} 1.0 - - 0");
            long ambFullId = ambFull["entityId"].Value<long>(), ambHurtId = ambHurt["entityId"].Value<long>();
            alpha.Probe($"set_hp {ambHurtId} 10");
            float dmgAmbFull = alpha.Probe($"damage {ambFullId} {alphaEid} SlashingAttack 4 local_head")["delta"].Value<float>();
            float dmgAmbHurt = alpha.Probe($"damage {ambHurtId} {alphaEid} SlashingAttack 4 local_head")["delta"].Value<float>();
            Check(dmgAmbFull > dmgAmbHurt + 0.5f && Math.Abs((dmgAmbFull / Math.Max(0.1f, dmgAmbHurt)) - 1.20f) < 0.05f,
                "Alpha Howl Trophy Jewel deals +20% Ambush damage on opening strike against undamaged target (0% when already wounded)",
                $"undamaged={dmgAmbFull:0.00} vs wounded={dmgAmbHurt:0.00}");

            // 11c. Monarch Crown Grand Jewel (Major Socket refused on Rank I, accepted on Rank III -> exact +14% all-damage!)
            alpha.Probe("give HunterAlpha item:fangforge:falx-ursine 1 4");
            alpha.Probe("give HunterAlpha item:fangforge:jewel-monarch 1 left");
            alpha.SelectHotbarSlot(4);
            alpha.DrainChat();
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            string monarchDenyR1 = alpha.WaitForChatContaining("Major Socket", 3000);
            // Upgrade both slot 4 (Monarch) and slot 5 (plain Rank III control) to Rank III
            alpha.Probe("give HunterAlpha item:fangforge:armorsphere-crown 2 left");
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            alpha.WaitForChatContaining("Forged", 3000);
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            alpha.WaitForChatContaining("Forged", 3000);
            alpha.Probe("give HunterAlpha item:fangforge:jewel-monarch 1 left");
            alpha.DrainChat();
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            string monarchOkR3 = alpha.WaitForChatContaining("Socketed", 3000);
            alpha.Probe("give HunterAlpha item:fangforge:falx-ursine 1 5");
            alpha.SelectHotbarSlot(5);
            alpha.Probe("give HunterAlpha item:fangforge:armorsphere-crown 2 left");
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            alpha.WaitForChatContaining("Forged", 3000);
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            alpha.WaitForChatContaining("Forged", 3000);
            var monDrfA = alpha.Probe($"spawn game:drifter-normal {AX + 10} {AY} {AZ + 8} 1.0 - - 0");
            var monDrfB = alpha.Probe($"spawn game:drifter-normal {AX + 12} {AY} {AZ + 8} 1.0 - - 0");
            long monDrfAId = monDrfA["entityId"].Value<long>(), monDrfBId = monDrfB["entityId"].Value<long>();
            alpha.SelectHotbarSlot(4);
            float dmgMonarch = alpha.Probe($"damage {monDrfAId} {alphaEid} SlashingAttack 4 local_head")["delta"].Value<float>();
            alpha.SelectHotbarSlot(5);
            float dmgPlainR3 = alpha.Probe($"damage {monDrfBId} {alphaEid} SlashingAttack 4 local_head")["delta"].Value<float>();
            Check(monarchDenyR1 != null && monarchOkR3 != null
                  && Math.Abs((dmgMonarch / Math.Max(0.1f, dmgPlainR3)) - 1.14f) < 0.05f,
                "Monarch Crown Grand Jewel enforces Major Socket (refused R1, accepted R3) and adds +14% all-damage",
                $"monarchR3={dmgMonarch:0.00} vs plainR3={dmgPlainR3:0.00}");

            // 11d. Butcher's Edge Trophy Jewel (+1 bonus carve pull when held in offhand/weapon while carving!)
            alpha.Probe("give HunterAlpha item:fangforge:falx-ursine 1 4");
            alpha.Probe("give HunterAlpha item:fangforge:jewel-carver 1 left");
            alpha.SelectHotbarSlot(4);
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            alpha.WaitForChatContaining("Socketed", 3000);
            int peltsPlain = 0, peltsCarver = 0;
            alpha.Probe("give HunterAlpha item:game:knife-generic-steel 1 5");
            alpha.SelectHotbarSlot(5);
            for (int w = 0; w < 6; w++)
            {
                var wf = alpha.Probe($"spawn game:wolf-eurasian-adult-male {AX + 4 + w} {AY} {AZ + 10} 1.0");
                long wfId = wf["entityId"].Value<long>();
                alpha.Probe($"damage {wfId} {alphaEid} SlashingAttack 999 0 0.5 0");
                var cr = alpha.Probe($"carve HunterAlpha {wfId}");
                foreach (var it in cr["items"] ?? new JArray())
                    if (it["code"]?.Value<string>() == "fangforge:canid-pelt") peltsPlain += it["qty"]?.Value<int>() ?? 0;
            }
            // Hold our Butcher's Edge-socketed falx in slot 4 during carve (via Probe carve while slot 4 active)
            alpha.SelectHotbarSlot(4);
            for (int w = 0; w < 6; w++)
            {
                var wf = alpha.Probe($"spawn game:wolf-eurasian-adult-male {AX + 4 + w} {AY} {AZ + 12} 1.0");
                long wfId = wf["entityId"].Value<long>();
                alpha.Probe($"damage {wfId} {alphaEid} SlashingAttack 999 0 0.5 0");
                var cr = alpha.Probe($"carve HunterAlpha {wfId}");
                foreach (var it in cr["items"] ?? new JArray())
                    if (it["code"]?.Value<string>() == "fangforge:canid-pelt") peltsCarver += it["qty"]?.Value<int>() ?? 0;
            }
            Check(peltsCarver > peltsPlain && peltsCarver >= 12,
                "Butcher's Edge Trophy Jewel grants +1 bonus carve pull on hunts (verified across 6+6 wolf carves)",
                $"6-wolf canid-pelt yield: plain={peltsPlain} vs carver={peltsCarver}");
            alpha.Probe($"clear_mobs {AX} {AY} {AZ} 35");
            alpha.SelectHotbarSlot(0);

            // =========================================================================
            // Seed Exact World & Player State for T15 Save/Reopen Persistence Check!
            // =========================================================================
            Section("Seeding Persistent State for Server Stop/Restart Verification (T15)");
            alpha.Probe("set_trauma HunterAlpha clear");
            alpha.Probe("set_trauma HunterAlpha bleed 2");
            alpha.Probe("set_trauma HunterAlpha fracture 180");
            alpha.Probe("give HunterAlpha item:fangforge:med-splint 1 3");
            alpha.SelectHotbarSlot(3);
            alpha.Probe("use_med HunterAlpha HunterAlpha 3.1 none");
            // Keep our Rank II Socketed Maul in hotbar slot 0!
            alpha.Probe("give HunterAlpha item:fangforge:maul-ursine 1 0");
            alpha.Probe("give HunterAlpha item:fangforge:armorsphere-crown 1 left");
            alpha.SelectHotbarSlot(0);
            alpha.Probe($"tp HunterAlpha {anvilX + 0.5} {AY} {anvilZ + 1.5}");
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            alpha.WaitForChatContaining("Forged", 3000);
            alpha.Probe("give HunterAlpha item:fangforge:jewel-partbreaker 1 left");
            alpha.SendBlockInteract(anvilX, anvilY, anvilZ);
            alpha.WaitForChatContaining("Socketed", 3000);

            // Spawn & kill an uncarved Gold Crown Bear corpse so we verify corpse carving survives save/reopen!
            var persistBear = alpha.Probe($"spawn game:bear-brown-adult-male {AX + 8} {AY} {AZ + 8} 1.24");
            long persistBearId = persistBear["entityId"].Value<long>();
            alpha.Probe($"damage {persistBearId} {alphaEid} SlashingAttack 999 0 0.5 0");

            var persistState = new JObject
            {
                ["anvilX"] = anvilX, ["anvilY"] = anvilY, ["anvilZ"] = anvilZ,
                ["plaqueX"] = plaqueX, ["plaqueY"] = plaqueY, ["plaqueZ"] = plaqueZ,
                ["trapX"] = tx, ["trapY"] = ty, ["trapZ"] = tz,
                ["wardX"] = wardX, ["wardY"] = wardY, ["wardZ"] = wardZ,
                ["corpseBearId"] = persistBearId
            };
            File.WriteAllText(stateFile, persistState.ToString());
            alpha.Probe("save_now");
            Thread.Sleep(300);
            Console.WriteLine("  Persistent world & player state seeded and saved for server restart.");
        }

        static void RunStandalonePart2Reopen(string host, int port, string stateFile)
        {
            var st = JObject.Parse(File.ReadAllText(stateFile));
            int anvilX = st["anvilX"].Value<int>(), anvilY = st["anvilY"].Value<int>(), anvilZ = st["anvilZ"].Value<int>();
            int plaqueX = st["plaqueX"].Value<int>(), plaqueY = st["plaqueY"].Value<int>(), plaqueZ = st["plaqueZ"].Value<int>();
            int trapX = st["trapX"].Value<int>(), trapY = st["trapY"].Value<int>(), trapZ = st["trapZ"].Value<int>();
            int wardX = st["wardX"].Value<int>(), wardY = st["wardY"].Value<int>(), wardZ = st["wardZ"].Value<int>();
            long corpseBearId = st["corpseBearId"].Value<long>();

            using var alpha = new HeadlessTcpClient("HunterAlpha", "ff-mp-alpha-001");
            alpha.ConnectAndJoin(host, port);

            // =========================================================================
            // T15: Save / Reopen Persistence & Clean Uninstall Stat Reset
            // =========================================================================
            Section("T15 — Save / Reopen Persistence & Clean Uninstall Stat Reset");
            var p = alpha.Probe("player HunterAlpha");
            Check(p["bleedSev"]?.Value<int>() == 2 && p["fractureSec"]?.Value<float>() > 20f && p["fractureSplinted"]?.Value<bool>() == true,
                "Active Trauma (Bleed Lv 2 + Splinted Fracture) persisted across full dedicated server restart!",
                $"bleed={p["bleedSev"]}, fracSec={p["fractureSec"]:0.0}, splinted={p["fractureSplinted"]}");
            Check(p["mainRank"]?.Value<int>() == 2 && (p["mainSockets"]?.ToObject<string[]>()?.Contains("fangforge:jewel-partbreaker") ?? false),
                "Forged Rank II Maul + Socketed Part-Breaker Jewel persisted across server restart!");
            Check(p["wornBodyArmorLv"]?.Value<int>() == 4 && p["wornBodyArmorSocket"]?.Value<string>() == "fangforge:jewel-frostguard",
                "Worn Lv 4 Ursine Chestpiece + Socketed Frostguard Armor Jewel persisted across server restart!",
                $"lv={p["wornBodyArmorLv"]}, socket={p["wornBodyArmorSocket"]}");

            var plaque = alpha.Probe($"blockinfo {plaqueX} {plaqueY} {plaqueZ}");
            Check(plaque["hasTrophy"]?.Value<bool>() == true
                  && plaque["crown"]?.Value<string>() == "gold"
                  && plaque["species"]?.Value<string>() == "game:bear-brown-adult-male"
                  && (plaque["day"]?.Value<double>() ?? -1.0) >= 0.0,
                "Wall Trophy Plaque Gold Crown Hunt Record (+ RecordDay) persisted across server restart!",
                $"species={plaque["species"]}, crown={plaque["crown"]}, hunter={plaque["hunter"]}, day={plaque["day"]:0.00}");

            var wardAfter = alpha.Probe($"blockinfo {wardX} {wardY} {wardZ}");
            var wardCheckAfter = alpha.Probe($"ward_check {wardX + 4.5} {wardY + 0.5} {wardZ + 0.5} 0.50");
            Check(wardAfter["kind"]?.Value<string>() == "horrorward"
                  && (wardAfter["lastWarnedStormDay"]?.Value<double>() ?? -1.0) > 0.0
                  && wardCheckAfter["nearWard"]?.Value<bool>() == true
                  && Math.Abs(wardCheckAfter["warded"].Value<float>() - 0.65f) < 0.01f,
                "Horror-Brass Ward Lantern active ward & storm-warning dedup state persisted across server restart!",
                $"lastWarnedDay={wardAfter["lastWarnedStormDay"]:0.00}, warded={wardCheckAfter["warded"]:0.00}");

            var trap = alpha.Probe($"blockinfo {trapX} {trapY} {trapZ}");
            Check(trap["armed"]?.Value<bool>() == false && (trap["sprungCount"]?.Value<int>() ?? 0) >= 2,
                "Mechanical Snare Trap SPRUNG state & count persisted across server restart!",
                $"armed={trap["armed"]}, sprungCount={trap["sprungCount"]}");

            var anvil = alpha.Probe($"blockinfo {anvilX} {anvilY} {anvilZ}");
            Check((anvil["forgings"]?.Value<int>() ?? 0) >= 4,
                "Upgrade Anvil ForgingsCompleted persisted across server restart!",
                $"forgings={anvil["forgings"]}");

            // Dead Bear Corpse survives reload and remains carvable with exact Gold Crown scale!
            var corpse = alpha.Probe($"entity {corpseBearId}");
            var corpseCarve = alpha.Probe($"carve HunterAlpha {corpseBearId}");
            Check(corpse["exists"]?.Value<bool>() == true && corpse["alive"]?.Value<bool>() == false
                  && corpse["crown"]?.Value<string>() == "gold" && (corpseCarve["count"]?.Value<int>() ?? 0) >= 3,
                "Uncarved Gold Crown Bear corpse persisted across server restart and carved full Crown loot!",
                $"crown={corpse["crown"]}, stacks={corpseCarve["count"]}");

            // Clean Uninstall Stat Reset Check (Issue #30) — unequip persisted Ursine chestpiece first so armor weight (-2% ws / -5% heal) doesn't offset unarmored 1.00 baseline
            alpha.Probe("clear_inv HunterAlpha");
            var uninstallSim = alpha.Probe("set_trauma HunterAlpha uninstall_sim");
            Check(Math.Abs(uninstallSim["walkSpeed"].Value<float>() - 1.0f) < 0.02f
                  && Math.Abs(uninstallSim["healEff"].Value<float>() - 1.0f) < 0.02f,
                "Clean Uninstall Safety: detaching trauma modifiers restores walkspeed & healingeffectivness cleanly to 1.00",
                $"walkSpeed={uninstallSim["walkSpeed"]:0.00}, healEff={uninstallSim["healEff"]:0.00}");
            alpha.Probe("set_trauma HunterAlpha clear");

            // =========================================================================
            // T16: 500-Bout Arena Combat Soak (Issue #30)
            // =========================================================================
            Section("T16 — P06 Verification #30: 500-Bout Arena Combat, Parry & Trauma Soak");
            alpha.Probe("heal_player HunterAlpha");
            alpha.Probe("give HunterAlpha item:fangforge:maul-ursine 1 0");
            alpha.SelectHotbarSlot(0);
            var soak = alpha.Probe("soak HunterAlpha 500", timeoutMs: 30000);
            Check(soak["bouts"]?.Value<int>() == 500
                  && soak["parries"]?.Value<int>() == 500
                  && soak["hits"]?.Value<int>() >= 450
                  && soak["traumasHealed"]?.Value<int>() == 100
                  && soak["guardStuck"]?.Value<bool>() == false
                  && Math.Abs(soak["walkSpeed"].Value<float>() - 1.0f) < 0.02f,
                "500-bout arena combat soak passed with 500/500 parries, 0 stuck states, 0 leaks",
                $"parries={soak["parries"]}, hits={soak["hits"]}, healed={soak["traumasHealed"]}, memDeltaKb={soak["memDeltaKb"]}");
        }

        static void RunCoenabledSuite(string host, int port)
        {
            using var alpha = new HeadlessTcpClient("HunterAlpha", "ff-mp-coenable-001");
            alpha.ConnectAndJoin(host, port);

            Section("T17 — Co-Enabled Verification with Real Kin & Craft (kinandcraft) + Aetherkin (aetherkin)");
            const int AX = 512040, AY = 3, AZ = 512040;
            alpha.Probe("setmode HunterAlpha survival");
            alpha.Probe($"tp HunterAlpha {AX + 0.5} {AY} {AZ + 0.5} 0 {GameMath.PI}");

            var ping = alpha.Probe("ping");
            Check(ping["kinandcraft"]?.Value<bool>() == true, "Issue #34: Kin & Craft detected via mod ID 'kinandcraft'");
            Check(ping["aetherkin"]?.Value<bool>() == true, "Aetherkin detected alongside Fang & Forge");
            Check(ping["resting"]?.Value<bool>() == false, "Fang & Forge active (not resting)");
            Check((ping["packs"]?.Value<int>() ?? 0) >= 5 && (ping["dropProfiles"]?.Value<int>() ?? 0) >= 35,
                "All Aetherkin JSON packs merged automatically with zero DLL coupling",
                $"packs={ping["packs"]}, profiles={ping["dropProfiles"]}, armorSets={ping["armorSets"]}, weapons={ping["weaponLines"]}");

            // Issue #34: Kin & Craft Resident & Tamewolf MUST NEVER be matched as huntable creatures!
            var res = alpha.Probe($"spawn kinandcraft:resident-orin {AX + 0.5} {AY} {AZ + 2.5}");
            long resId = res["entityId"].Value<long>();
            float resHp0 = res["hp"].Value<float>();
            Check(res["hasHarvest"]?.Value<bool>() == false && res["hasCombat"]?.Value<bool>() == false,
                "Issue #34: kinandcraft:resident-orin is NEVER matched by FangForgeAutoMatcher");

            var tw = alpha.Probe($"spawn kinandcraft:tamewolf-adult-male {AX + 1.5} {AY} {AZ + 2.5}");
            long twId = tw["entityId"].Value<long>();
            float twHp0 = tw["hp"].Value<float>();
            Check(tw["hasHarvest"]?.Value<bool>() == false && tw["hasCombat"]?.Value<bool>() == false,
                "Issue #34: kinandcraft:tamewolf-adult-male is NEVER matched by FangForgeAutoMatcher");

            // Ordnance & Directional Sweep Protection against Kin & Craft entities!
            alpha.Probe("give HunterAlpha item:fangforge:bomb-barrel 2 0");
            alpha.SelectHotbarSlot(0);
            alpha.SendHeldInteract(AX, AY, AZ + 2, 0);
            Thread.Sleep(250);
            Check(Math.Abs(alpha.Probe($"entity {resId}")["hp"].Value<float>() - resHp0) < 0.01f
                  && Math.Abs(alpha.Probe($"entity {twId}")["hp"].Value<float>() - twHp0) < 0.01f,
                "Protection: Blast Barrel strictly spares kinandcraft:resident-orin and kinandcraft:tamewolf-adult-male");

            alpha.Probe("give HunterAlpha item:fangforge:falx-ursine 1 0");
            alpha.SelectHotbarSlot(0);
            alpha.SendCombatSwing(SwingDirection.Left, 0f, GameMath.PI, 0);
            Thread.Sleep(200);
            Check(Math.Abs(alpha.Probe($"entity {resId}")["hp"].Value<float>() - resHp0) < 0.01f
                  && Math.Abs(alpha.Probe($"entity {twId}")["hp"].Value<float>() - twHp0) < 0.01f,
                "Protection: Directional Falx Sweep strictly clamps friendly fire on Kin & Craft residents & tamewolves");

            // Snare Trap protection against Kin & Craft tamewolf
            int tx = AX + 5, ty = AY, tz = AZ + 2;
            alpha.Probe($"setblock {tx} {ty} {tz} fangforge:snaretrap");
            var tw2 = alpha.Probe($"spawn kinandcraft:tamewolf-adult-male {tx + 0.5} {ty} {tz + 0.5}");
            var trapCheck = alpha.Probe($"spring_trap {tx} {ty} {tz}");
            Check(trapCheck["sprung"]?.Value<bool>() == false,
                "Protection: Snare Trap strictly ignores kinandcraft:tamewolf-adult-male");

            // Harpoon protection against Kin & Craft resident
            alpha.Probe("give HunterAlpha item:fangforge:harpoongun-steel 1 0");
            alpha.Probe("give HunterAlpha item:fangforge:harpoonbolt-iron 2 1");
            var harpRes = alpha.Probe("fire_harpoon HunterAlpha 0 0 1 iron");
            Check(harpRes["hit"]?.Value<bool>() == false && harpRes["fail"]?.Value<string>() == "protected-target",
                "Protection: Harpoon Gun deflects off kinandcraft:resident-orin cleanly",
                $"fail={harpRes["fail"]}");

            // Aetherkin creature co-enabled combat + carving check!
            var aetherMob = alpha.Probe($"spawn aetherkin:aurelung {AX + 10} {AY + 2} {AZ + 10}");
            Check(aetherMob["hasHarvest"]?.Value<bool>() == true && aetherMob["hasCombat"]?.Value<bool>() == true,
                "Co-enabled Aetherkin Aurelung receives Fang & Forge CrownHarvest + MonsterCombat cleanly",
                $"family={aetherMob["family"]}, scale={aetherMob["scale"]:0.00}");

            // Co-enabled Aetherkin Major Jewel socket enforcement (Rank I refused, Rank III accepted over real TCP Anvil!)
            int coAnvilX = AX + 2, coAnvilY = AY, coAnvilZ = AZ - 2;
            alpha.Probe($"setblock {coAnvilX} {coAnvilY} {coAnvilZ} fangforge:upgradeanvil");
            alpha.Probe($"tp HunterAlpha {coAnvilX + 0.5} {AY} {coAnvilZ + 1.5}");
            alpha.Probe("clear_inv HunterAlpha");
            alpha.Probe("give HunterAlpha item:fangforge:falx-ursine 1 0");
            alpha.Probe("give HunterAlpha item:aetherkin:jewel-calderabreak 1 left");
            alpha.SelectHotbarSlot(0);
            alpha.DrainChat();
            alpha.SendBlockInteract(coAnvilX, coAnvilY, coAnvilZ);
            string aetherMajorDeny = alpha.WaitForChatContaining("Major Socket", 3000);
            alpha.Probe("give HunterAlpha item:fangforge:armorsphere-crown 2 left");
            alpha.SendBlockInteract(coAnvilX, coAnvilY, coAnvilZ);
            alpha.WaitForChatContaining("Forged", 3000);
            alpha.SendBlockInteract(coAnvilX, coAnvilY, coAnvilZ);
            alpha.WaitForChatContaining("Forged", 3000);
            alpha.Probe("give HunterAlpha item:aetherkin:jewel-calderabreak 1 left");
            alpha.DrainChat();
            alpha.SendBlockInteract(coAnvilX, coAnvilY, coAnvilZ);
            string aetherMajorOk = alpha.WaitForChatContaining("Socketed", 3000);
            var coAfter = alpha.Probe("player HunterAlpha");
            Check(aetherMajorDeny != null && aetherMajorOk != null
                  && (coAfter["mainSockets"]?.ToObject<string[]>()?.Contains("aetherkin:jewel-calderabreak") ?? false),
                "Co-enabled Aetherkin Major Jewel (jewel-calderabreak): refused on Rank I, socketed cleanly on Rank III via TCP Anvil");

            // Co-enabled Aetherkin Resonance Jewel socketing into Lv 3 Fang & Forge Armor via TCP Anvil!
            alpha.Probe("give HunterAlpha item:fangforge:armor-body-ursine 1 0");
            alpha.Probe("give HunterAlpha item:fangforge:armorsphere-bone 2 left");
            alpha.SendBlockInteract(coAnvilX, coAnvilY, coAnvilZ);
            alpha.WaitForChatContaining("Tempered", 3000);
            alpha.SendBlockInteract(coAnvilX, coAnvilY, coAnvilZ);
            alpha.WaitForChatContaining("Tempered", 3000);
            alpha.Probe("give HunterAlpha item:aetherkin:jewel-calderabreak 1 left");
            alpha.DrainChat();
            alpha.SendBlockInteract(coAnvilX, coAnvilY, coAnvilZ);
            string coArmorSockOk = alpha.WaitForChatContaining("Armor Socket 1/1", 3000);
            Check(coArmorSockOk != null && alpha.Probe("player HunterAlpha")["mainArmorSocket"]?.Value<string>() == "aetherkin:jewel-calderabreak",
                "Co-enabled cross-mod mix-and-match: Aetherkin Resonance Jewel sockets cleanly into Lv 3 Fang & Forge armor!");
        }

        static void RunRestingSuite(string host, int port)
        {
            using var alpha = new HeadlessTcpClient("HunterAlpha", "ff-mp-rest-001");
            alpha.ConnectAndJoin(host, port);

            Section("T17b — Kin & Craft villagers.off Resting Mode Verification (Issue #34)");
            var ping = alpha.Probe("ping");
            Check(ping["kinandcraft"]?.Value<bool>() == true && ping["resting"]?.Value<bool>() == true,
                "Fang & Forge honors Kin & Craft villagers.off switch cleanly",
                $"kinandcraft={ping["kinandcraft"]}, resting={ping["resting"]}");
            Check((ping["fangforgeOwnRecipes"]?.Value<int>() ?? -1) == 0,
                "Issue #34: rest.json (dependsOn kinandcraft) disabled all 85 Fang & Forge recipes when switched off",
                $"ownEnabled={ping["fangforgeOwnRecipes"]}, thirdPartyOutputs={ping["fangforgeRecipes"]}, origins={string.Join(",", ping["remainingRecipeOrigins"]?.ToObject<string[]>() ?? Array.Empty<string>())}");

            var bear = alpha.Probe("spawn game:bear-brown-adult-male 512050 3 512050");
            Check(bear["hasHarvest"]?.Value<bool>() == false && bear["hasCombat"]?.Value<bool>() == false,
                "When resting, Fang & Forge attaches zero combat/harvest behaviors to spawned beasts");

            // Verify Upgrade Anvil interaction is cleanly suppressed while resting
            alpha.Probe("setblock 512042 3 512038 fangforge:upgradeanvil");
            alpha.Probe("tp HunterAlpha 512042.5 3 512039.5");
            alpha.Probe("give HunterAlpha item:fangforge:falx-ursine 1 0");
            alpha.Probe("give HunterAlpha item:fangforge:armorsphere-crown 1 left");
            alpha.SelectHotbarSlot(0);
            alpha.SendBlockInteract(512042, 3, 512038);
            Thread.Sleep(200);
            var restAnvil = alpha.Probe("blockinfo 512042 3 512038");
            Check(restAnvil["forgings"]?.Value<int>() == 0
                  && alpha.Probe("player HunterAlpha")["mainRank"]?.Value<int>() == 1
                  && !(restAnvil["info"]?.Value<string>() ?? "").Contains("Hunter's Forge Bench"),
                "When resting, Upgrade Anvil performs 0 forgings, leaves weapon untouched, and suppresses active hover text");

            // Verify Snare Trap stays inactive and suppresses active tooltip while resting
            alpha.Probe("setblock 512044 3 512038 fangforge:snaretrap");
            var restTrapInfo = alpha.Probe("blockinfo 512044 3 512038");
            var restTrapSpring = alpha.Probe("spring_trap 512044 3 512038");
            Check(restTrapSpring["sprung"]?.Value<bool>() == false
                  && !(restTrapInfo["info"]?.Value<string>() ?? "").Contains("Status:"),
                "When resting, Snare Trap does not spring and suppresses active hover text");

            // Verify Horror-Brass Ward Lantern stays inactive while resting
            alpha.Probe("setblock 512046 3 512038 fangforge:trophyblock-horrorward");
            var restWard = alpha.Probe("ward_check 512046.5 3.5 512038.5 0.50");
            var restWardInfo = alpha.Probe("blockinfo 512046 3 512038");
            Check((restWard["activeWards"]?.Value<int>() ?? -1) == 0
                  && Math.Abs(restWard["warded"].Value<float>() - 0.50f) < 0.01f
                  && !(restWardInfo["info"]?.Value<string>() ?? "").Contains("Temporal Ward:"),
                "When resting, Horror-Brass Ward Lantern registers 0 active wards, applies 0% stability shift, and suppresses active hover text");

            // Verify Harpoon Gun is cleanly suppressed while resting (0 ammo consumed, 0 tethers)
            alpha.Probe("setmode HunterAlpha survival");
            alpha.Probe("give HunterAlpha item:fangforge:harpoongun-steel 1 0");
            alpha.Probe("give HunterAlpha item:fangforge:harpoonbolt-iron 2 1");
            alpha.SelectHotbarSlot(0);
            alpha.SendHeldInteract();
            Thread.Sleep(150);
            int boltsAfterRest = alpha.Probe("count_inv HunterAlpha fangforge:harpoonbolt-iron")["total"].Value<int>();
            Check(boltsAfterRest == 2,
                "When resting, ItemHarpoonGun consumes 0 bolts and fires 0 tethers");
        }
    }
}
