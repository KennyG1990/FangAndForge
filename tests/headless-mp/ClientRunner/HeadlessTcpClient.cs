using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using FangAndForge;
using Newtonsoft.Json.Linq;
using ProtoBuf;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.Client;
using Vintagestory.Common;

namespace FangForgeMpClient
{
    /// <summary>
    /// Real external TCP headless multiplayer client for Vintage Story 1.22.8.
    /// Connects over 127.0.0.1 TCP sockets using Vintage Story's native TcpNetClient
    /// and Packet_Client / Packet_Server protobuf wire protocol.
    /// </summary>
    public sealed class HeadlessTcpClient : IDisposable
    {
        readonly TcpNetClient tcp = new();
        readonly object sendLock = new();
        readonly Dictionary<int, string> idToChannel = new();
        readonly Dictionary<string, int> channelToId = new(StringComparer.OrdinalIgnoreCase);
        readonly ConcurrentDictionary<string, JObject> probeReplies = new();

        public readonly ConcurrentQueue<string> ChatMessages = new();
        public readonly ConcurrentQueue<CombatFeedbackPacket> CombatFeedbacks = new();
        public readonly ConcurrentQueue<string> SoundsReceived = new();

        public string PlayerName { get; }
        public string PlayerUid { get; }
        public ModConfigPacksPacket ReceivedPacksPacket { get; private set; }
        public CombatConfigSyncPacket ReceivedCombatConfig { get; private set; }
        public int ParticlePacketsReceived { get; private set; }
        public int CustomPacketsReceived { get; private set; }
        public string DisconnectReason { get; private set; }
        public bool IsPlaying => playing;

        volatile bool running;
        volatile bool playing;
        Thread pumpThread;
        int probeSeq;

        public HeadlessTcpClient(string playerName, string playerUid)
        {
            PlayerName = playerName;
            PlayerUid = playerUid;
        }

        public bool HasChannel(string name) => channelToId.ContainsKey(name);

        public void ConnectAndJoin(string host, int port, int timeoutMs = 20000)
        {
            bool connected = false;
            Exception connErr = null;
            tcp.Connect(host, port,
                res => { connected = res.connected; if (!res.connected) connErr = new Exception(res.errorMessage ?? "connect failed"); },
                ex => { connErr = ex; });

            var sw = Stopwatch.StartNew();
            while (!connected && connErr == null && sw.ElapsedMilliseconds < 6000)
                Thread.Sleep(15);

            if (!connected)
                throw new InvalidOperationException($"TCP connect to {host}:{port} failed: {connErr?.Message}");

            running = true;
            SendPacket(new Packet_Client { Id = Packet_ClientIdEnum.LoginTokenQuery });

            pumpThread = new Thread(PumpLoop) { IsBackground = true, Name = $"vs-mp-{PlayerName}" };
            pumpThread.Start();

            while (!playing && DisconnectReason == null && sw.ElapsedMilliseconds < timeoutMs)
                Thread.Sleep(20);

            if (!playing)
                throw new InvalidOperationException($"Client {PlayerName} failed to enter Playing state (disconnect={DisconnectReason ?? "timeout"})");

            // Allow initial OnPlayerPlaying custom packets (fangforge:packs & fangforge:combat config) to arrive
            Thread.Sleep(350);
        }

        void PumpLoop()
        {
            bool sentId = false, sentJoin = false;
            while (running)
            {
                NetIncomingMessage msg = null;
                try { msg = tcp.ReadMessage(); }
                catch { break; }

                if (msg == null)
                {
                    Thread.Sleep(8);
                    continue;
                }

                var sp = new Packet_Server();
                try { Packet_ServerSerializer.DeserializeBuffer(msg.message, msg.messageLength, sp); }
                catch { continue; }

                if (sp.Id == Packet_ServerIdEnum.TokenAnswer && !sentId)
                {
                    sentId = true;
                    SendPacket(new Packet_Client
                    {
                        Id = Packet_ClientIdEnum.PlayerIdentification,
                        Identification = new Packet_ClientIdentification
                        {
                            Playername = PlayerName,
                            PlayerUID = PlayerUid,
                            ViewDistance = 128,
                            NetworkVersion = GameVersion.NetworkVersion,
                            ShortGameVersion = GameVersion.ShortGameVersion,
                            MpToken = "",
                            ServerPassword = ""
                        }
                    });
                }
                else if (sp.Id == Packet_ServerIdEnum.Ping)
                {
                    SendPacket(new Packet_Client { Id = Packet_ClientIdEnum.PingReply, PingReply = new Packet_ClientPingReply() });
                }
                else if (sp.Id == Packet_ServerIdEnum.NetworkChannels && sp.NetworkChannels != null)
                {
                    for (int i = 0; i < sp.NetworkChannels.ChannelIdsCount; i++)
                    {
                        int cid = sp.NetworkChannels.ChannelIds[i];
                        string cname = sp.NetworkChannels.ChannelNames[i];
                        idToChannel[cid] = cname;
                        channelToId[cname] = cid;
                    }
                }
                else if (sp.Id == Packet_ServerIdEnum.ServerReady && !sentJoin)
                {
                    sentJoin = true;
                    SendPacket(new Packet_Client
                    {
                        Id = Packet_ClientIdEnum.RequestJoin,
                        RequestJoin = new Packet_ClientRequestJoin { Language = "en" }
                    });
                }
                else if (sp.Id == Packet_ServerIdEnum.LevelFinalize && !playing)
                {
                    SendPacket(new Packet_Client { Id = Packet_ClientIdEnum.ClientLoaded });
                    SendPacket(new Packet_Client { Id = Packet_ClientIdEnum.ClientPlaying, ClientPlaying = new Packet_ClientPlaying() });
                    playing = true;
                }
                else if (sp.Id == Packet_ServerIdEnum.DisconnectPlayer && sp.DisconnectPlayer != null)
                {
                    DisconnectReason = sp.DisconnectPlayer.DisconnectReason ?? "disconnected";
                    break;
                }
                else if (sp.Id == Packet_ServerIdEnum.ChatLine && sp.Chatline != null)
                {
                    string m = sp.Chatline.Message ?? "";
                    if (m.StartsWith("FFPROBE|", StringComparison.Ordinal))
                    {
                        int p1 = m.IndexOf('|', 8);
                        if (p1 > 8)
                        {
                            string seq = m.Substring(8, p1 - 8);
                            string payload = m.Substring(p1 + 1);
                            try { probeReplies[seq] = JObject.Parse(payload); } catch { }
                        }
                    }
                    else
                    {
                        ChatMessages.Enqueue(m);
                    }
                }
                else if (sp.Id == Packet_ServerIdEnum.CustomPacket && sp.CustomPacket != null)
                {
                    CustomPacketsReceived++;
                    if (idToChannel.TryGetValue(sp.CustomPacket.ChannelId, out var cname))
                    {
                        HandleCustomPacket(cname, sp.CustomPacket.MessageId, sp.CustomPacket.Data ?? Array.Empty<byte>());
                    }
                }
                else if (sp.Id == Packet_ServerIdEnum.SpawnParticles)
                {
                    ParticlePacketsReceived++;
                }
                else if (sp.Id == Packet_ServerIdEnum.Sound && sp.Sound != null)
                {
                    if (!string.IsNullOrEmpty(sp.Sound.Name)) SoundsReceived.Enqueue(sp.Sound.Name);
                }
            }
        }

        void HandleCustomPacket(string channel, int messageId, byte[] data)
        {
            try
            {
                using var ms = new MemoryStream(data);
                if (channel == FangForgeSystem.PacksChannelName && messageId == 0)
                {
                    ReceivedPacksPacket = Serializer.Deserialize<ModConfigPacksPacket>(ms);
                }
                else if (channel == FangForgeCombatManager.CombatChannelName)
                {
                    if (messageId == 2)
                    {
                        var fb = Serializer.Deserialize<CombatFeedbackPacket>(ms);
                        if (fb != null) CombatFeedbacks.Enqueue(fb);
                    }
                    else if (messageId == 3)
                    {
                        ReceivedCombatConfig = Serializer.Deserialize<CombatConfigSyncPacket>(ms);
                    }
                }
            }
            catch { /* ignore malformed custom test payload */ }
        }

        public void SendPacket(Packet_Client pkt)
        {
            lock (sendLock)
            {
                var ms = new CitoMemoryStream();
                Packet_ClientSerializer.Serialize(ms, pkt);
                int len = ms.Position();
                var exact = new byte[len];
                Array.Copy(ms.ToArray(), 0, exact, 0, len);
                tcp.Send(exact);
            }
        }

        public void SendCustomPacket<T>(string channelName, int messageId, T payload)
        {
            if (!channelToId.TryGetValue(channelName, out int cid))
                throw new InvalidOperationException($"Channel not registered on server: {channelName}");
            using var ms = new MemoryStream();
            Serializer.Serialize(ms, payload);
            SendPacket(new Packet_Client
            {
                Id = Packet_ClientIdEnum.CustomPacket,
                CustomPacket = new Packet_CustomPacket
                {
                    ChannelId = cid,
                    MessageId = messageId,
                    Data = ms.ToArray()
                }
            });
        }

        public void SendChat(string text)
        {
            SendPacket(new Packet_Client
            {
                Id = Packet_ClientIdEnum.ChatLine,
                Chatline = new Packet_ChatLine { Message = text, Groupid = GlobalConstants.GeneralChatGroup }
            });
        }

        public void SelectHotbarSlot(int slot)
        {
            SendPacket(new Packet_Client
            {
                Id = Packet_ClientIdEnum.SelectedHotbarSlot,
                SelectedHotbarSlot = new Packet_SelectedHotbarSlot { SlotNumber = slot }
            });
        }

        public void SetSneak(bool down)
        {
            SendPacket(new Packet_Client
            {
                Id = Packet_ClientIdEnum.MoveKeyChange,
                MoveKeyChange = new Packet_MoveKeyChange { Key = (int)EnumEntityAction.Sneak, Down = down ? 1 : 0 }
            });
        }

        static readonly long HalfPrecise = CollectibleNet.SerializeDoublePrecise(0.5);
        static readonly long HalfDouble = CollectibleNet.SerializeDouble(0.5);

        public void SendBlockInteract(int x, int y, int z)
        {
            SendPacket(new Packet_Client
            {
                Id = Packet_ClientIdEnum.HandInteraction,
                HandInteraction = new Packet_ClientHandInteraction
                {
                    UseType = (int)EnumHandInteract.BlockInteract,
                    MouseButton = 2,
                    X = x,
                    Y = y,
                    Z = z,
                    OnBlockFace = 0,
                    HitX = HalfPrecise,
                    HitY = HalfPrecise,
                    HitZ = HalfPrecise,
                    EnumHandInteract = (int)EnumHandInteractNw.StartBlockUse,
                    FirstEvent = 1
                }
            });
        }

        public void SendHeldInteract(int x = 0, int y = 0, int z = 0, long entityId = 0)
        {
            SendPacket(new Packet_Client
            {
                Id = Packet_ClientIdEnum.HandInteraction,
                HandInteraction = new Packet_ClientHandInteraction
                {
                    UseType = (int)EnumHandInteract.HeldItemInteract,
                    MouseButton = 2,
                    X = x,
                    Y = y,
                    Z = z,
                    OnEntityId = entityId,
                    OnBlockFace = 0,
                    HitX = HalfPrecise,
                    HitY = HalfPrecise,
                    HitZ = HalfPrecise,
                    EnumHandInteract = (int)EnumHandInteractNw.StartHeldItemUse,
                    FirstEvent = 1
                }
            });
        }

        public void SendEntityInteract(long entityId, int mouseButton = 2)
        {
            SendPacket(new Packet_Client
            {
                Id = Packet_ClientIdEnum.EntityInteraction,
                EntityInteraction = new Packet_EntityInteraction
                {
                    MouseButton = mouseButton,
                    EntityId = entityId,
                    OnBlockFace = 0,
                    HitX = HalfPrecise,
                    HitY = HalfPrecise,
                    HitZ = HalfPrecise
                }
            });
        }

        public void SendBreakBlock(int x, int y, int z)
        {
            SendPacket(new Packet_Client
            {
                Id = Packet_ClientIdEnum.BlockPlaceOrBreak,
                BlockPlaceOrBreak = new Packet_ClientBlockPlaceOrBreak
                {
                    Mode = 0,
                    X = x,
                    Y = y,
                    Z = z,
                    OnBlockFace = 4,
                    DidOffset = 0,
                    HitX = HalfDouble,
                    HitY = HalfDouble,
                    HitZ = HalfDouble,
                    BlockType = 0
                }
            });
        }

        public void SendCombatSwing(SwingDirection dir, float yaw, float pitch, int slot = 0, long hintTargetId = 0)
        {
            SendCustomPacket(FangForgeCombatManager.CombatChannelName, 0, new CombatSwingPacket
            {
                Direction = (int)dir,
                ClientTimeMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                Yaw = yaw,
                Pitch = pitch,
                HotbarSlot = slot,
                HintTargetId = hintTargetId
            });
        }

        public void SendCombatGuard(bool active, bool spearBrace = false, int latencyMs = 0)
        {
            SendCustomPacket(FangForgeCombatManager.CombatChannelName, 1, new CombatGuardPacket
            {
                GuardActive = active,
                SpearBrace = spearBrace,
                ClientTimeMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                ClientLatencyMs = latencyMs
            });
        }

        public void SendCombatDodge(float moveX, float moveZ, float yaw = 0f)
        {
            SendCustomPacket(FangForgeCombatManager.CombatChannelName, 4, new CombatDodgePacket
            {
                MoveX = moveX,
                MoveZ = moveZ,
                Yaw = yaw,
                ClientTimeMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            });
        }

        public List<string> DrainChat()
        {
            var list = new List<string>();
            while (ChatMessages.TryDequeue(out var m)) list.Add(m);
            return list;
        }

        public List<CombatFeedbackPacket> DrainFeedback()
        {
            var list = new List<CombatFeedbackPacket>();
            while (CombatFeedbacks.TryDequeue(out var f)) list.Add(f);
            return list;
        }

        public CombatFeedbackPacket WaitForFeedback(string eventKind, int timeoutMs = 3000)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                while (CombatFeedbacks.TryDequeue(out var f))
                {
                    if (string.Equals(f.EventKind, eventKind, StringComparison.OrdinalIgnoreCase)) return f;
                }
                Thread.Sleep(20);
            }
            return null;
        }

        public string WaitForChatContaining(string substring, int timeoutMs = 3000)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                while (ChatMessages.TryDequeue(out var m))
                {
                    if (m.Contains(substring, StringComparison.OrdinalIgnoreCase)) return m;
                }
                Thread.Sleep(20);
            }
            return null;
        }

        public JToken Probe(string cmd, int timeoutMs = 10000)
        {
            string seq = (++probeSeq).ToString();
            SendChat($"/ffprobe {seq} {cmd}");
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                if (probeReplies.TryRemove(seq, out var obj))
                {
                    if (!(obj["ok"]?.Value<bool>() ?? false))
                        throw new InvalidOperationException($"Probe '{cmd}' failed: {obj["data"]}");
                    return obj["data"];
                }
                Thread.Sleep(15);
            }
            throw new TimeoutException($"Timed out waiting for probe reply '{cmd}' (seq={seq})");
        }

        public void Dispose()
        {
            if (running)
            {
                running = false;
                try { SendPacket(new Packet_Client { Id = Packet_ClientIdEnum.Leave, Leave = new Packet_ClientLeave { Reason = 0 } }); } catch { }
                Thread.Sleep(100);
            }
            try { tcp.Dispose(); } catch { }
        }
    }
}
