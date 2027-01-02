using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;

namespace FangAndForge
{
    public sealed class FangForgePack
    {
        public string PackId { get; set; } = "unknown";
        public int? Priority { get; set; }
        public string[] RequiredMods { get; set; } = Array.Empty<string>();
        public List<DropProfile> DropProfiles { get; set; } = new();
        public List<ArmorSetDef> ArmorSets { get; set; } = new();
        public List<WeaponLineDef> WeaponLines { get; set; } = new();
        public List<JewelDef> Jewels { get; set; } = new();
        public List<TrophyDef> Trophies { get; set; } = new();
    }

    public sealed class DropProfile
    {
        public string[] EntityPatterns { get; set; } = Array.Empty<string>();
        public string Family { get; set; } = "";
        public int CarvePulls { get; set; } = 1;
        public bool SuppressCrownOnBonded { get; set; } = true;
        public bool DropOnDeathIfNotHarvestable { get; set; } = true;
        public ScaleConfig ScaleConfig { get; set; } = new();
        public List<DropEntry> Drops { get; set; } = new();
        public List<DropEntry> PartBreakDrops { get; set; } = new();
        public CombatProfile CombatProfile { get; set; }

        [JsonIgnore]
        public Regex[] CompiledPatterns { get; set; } = Array.Empty<Regex>();
    }

    public sealed class CombatProfile
    {
        public string[] BreakableZones { get; set; } = Array.Empty<string>();
        public string[] Weaknesses { get; set; } = Array.Empty<string>();
        public Dictionary<string, List<DropEntry>> ZoneBreakDrops { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public List<ElderBreakBonusDef> ElderBreakBonuses { get; set; } = new();
        public List<DropEntry> CaptureDrops { get; set; } = new();
    }

    public sealed class ElderBreakBonusDef
    {
        public float MinScale { get; set; } = 1.8f;
        public int MinBreaks { get; set; } = 2;
        public List<DropEntry> Drops { get; set; } = new();
    }

    public sealed class ScaleConfig
    {
        public string ScaleAttr { get; set; } = "fangforgeScale";
        public float MinSpawnScale { get; set; } = 0.86f;
        public float MaxSpawnScale { get; set; } = 1.24f;
        public float MaxScale { get; set; } = 1.32f;
        public float BaseLengthBlocks { get; set; } = 1.6f;
        public bool Indeterminate { get; set; }
        public float SilverThreshold { get; set; } = 1.15f;
        public float GoldThreshold { get; set; } = 1.21f;
        public float MiniThreshold { get; set; } = 0.89f;
    }

    public sealed class DropEntry
    {
        public string Code { get; set; } = "";
        public string Rarity { get; set; } = "common"; // common | uncommon | rare | mantle | ancient
        public int QtyMin { get; set; } = 1;
        public int QtyMax { get; set; } = 1;
        public float Chance { get; set; } = 1.0f;
        public string MinCrown { get; set; } = "none"; // none | prime | silver | gold | ancient
        public float MinScale { get; set; }
        public bool StampTrophyRecord { get; set; }
    }

    public sealed class ArmorSetDef
    {
        public string SetId { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public Dictionary<string, string> Pieces { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> UpgradeParts { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public ArmorBonusDef Bonus2pc { get; set; }
        public ArmorBonusDef Bonus3pc { get; set; }
    }

    public sealed class ArmorBonusDef
    {
        public string Name { get; set; } = "";
        public string Summary { get; set; } = "";
        public Dictionary<string, float> Stats { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, object> Flags { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public string CustomHook { get; set; }
    }

    public sealed class WeaponLineDef
    {
        public string Code { get; set; } = "";
        public string WeaponClass { get; set; } = "falx";
        public List<WeaponRankDef> Ranks { get; set; } = new();
        public List<TraitDef> InnateTraits { get; set; } = new();
    }

    public sealed class WeaponRankDef
    {
        public int Rank { get; set; } = 1;
        public float Damage { get; set; } = 4.0f;
        public int Tier { get; set; } = 2;
        public int Durability { get; set; } = 400;
        public int Sockets { get; set; } = 1;
        public int? MajorSockets { get; set; }
    }

    public sealed class TraitDef
    {
        public string Type { get; set; } = "";
        public string[] Tags { get; set; } = Array.Empty<string>();
        public float Multiplier { get; set; } = 1.0f;
        public string HookId { get; set; }
        public double Value { get; set; }
    }

    public sealed class JewelDef
    {
        public string Code { get; set; } = "";
        public string SlotSize { get; set; } = "minor";
        public string DisplayLabel { get; set; } = "";
        public List<TraitDef> Traits { get; set; } = new();
    }

    public sealed class TrophyDef
    {
        public string ItemCode { get; set; } = "";
        public string MountShape { get; set; } = "";
        public float MountScale { get; set; } = 1.0f;
        public float OffsetY { get; set; }
    }

    /// <summary>
    /// Discovers and merges all `assets/*/config/fangforge/packs/*.json` packs across every loaded mod
    /// plus server/user `ModConfig/fangforge/packs/*.json` overrides (synced to multiplayer clients)
    /// with zero compile-time DLL coupling.
    /// </summary>
    public sealed class FangForgeRegistry
    {
        public readonly List<FangForgePack> Packs = new();
        public readonly List<DropProfile> DropProfiles = new();
        public readonly Dictionary<string, ArmorSetDef> ArmorSets = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, WeaponLineDef> WeaponLines = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, JewelDef> Jewels = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, TrophyDef> Trophies = new(StringComparer.OrdinalIgnoreCase);

        readonly List<FangForgePack> assetPacks = new();
        readonly List<string> serverModConfigRawJson = new();

        public IReadOnlyList<string> ServerModConfigRawJson => serverModConfigRawJson;

        public void LoadAll(ICoreAPI api)
        {
            assetPacks.Clear();
            serverModConfigRawJson.Clear();

            var locations = api.Assets.GetLocations("config/fangforge/packs/");
            foreach (var loc in locations)
            {
                if (!loc.Path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
                var asset = api.Assets.TryGet(loc);
                if (asset == null) continue;
                try
                {
                    var pack = JsonConvert.DeserializeObject<FangForgePack>(asset.ToText());
                    if (pack == null) continue;
                    if (pack.RequiredMods != null && pack.RequiredMods.Any(m => !api.ModLoader.IsModEnabled(m)))
                    {
                        api.Logger.Notification("[fangforge] Skipping pack {0} (missing optional mod).", pack.PackId);
                        continue;
                    }
                    pack.Priority ??= 100;
                    assetPacks.Add(pack);
                }
                catch (Exception ex)
                {
                    api.Logger.Warning("[fangforge] Failed to parse pack {0}: {1}", loc, ex.Message);
                }
            }

            var modConfigPacks = new List<FangForgePack>();
            // Layer 2: User / Server / Modpack editable ModConfig/fangforge/packs/*.json!
            // Server is authoritative and syncs these to multiplayer clients via INetworkChannel.
            LoadModConfigPacks(api, modConfigPacks, captureRawJson: api.Side == EnumAppSide.Server);

            RebuildMerged(api, modConfigPacks);
        }

        /// <summary>Client-side multiplayer sync hook: replaces local ModConfig layer with server-authoritative packs.</summary>
        public void ApplySyncedModConfigPacks(ICoreAPI api, string[] rawPackJsons)
        {
            var synced = new List<FangForgePack>();
            if (rawPackJsons != null)
            {
                foreach (string raw in rawPackJsons)
                {
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    try
                    {
                        var pack = JsonConvert.DeserializeObject<FangForgePack>(raw);
                        if (pack == null) continue;
                        if (pack.RequiredMods != null && pack.RequiredMods.Any(m => !api.ModLoader.IsModEnabled(m))) continue;
                        pack.Priority ??= 150;
                        synced.Add(pack);
                    }
                    catch (Exception ex)
                    {
                        api.Logger.Warning("[fangforge] Failed to parse server-synced pack: {0}", ex.Message);
                    }
                }
            }
            RebuildMerged(api, synced);
        }

        void RebuildMerged(ICoreAPI api, List<FangForgePack> extraPacks)
        {
            Packs.Clear();
            DropProfiles.Clear();
            ArmorSets.Clear();
            WeaponLines.Clear();
            Jewels.Clear();
            Trophies.Clear();

            var combined = new List<FangForgePack>(assetPacks.Count + extraPacks.Count);
            combined.AddRange(assetPacks);
            combined.AddRange(extraPacks);

            // Higher priority packs merge last and match first for entity drop profiles
            foreach (var pack in combined.OrderBy(p => p.Priority ?? 100))
            {
                Packs.Add(pack);
                if (pack.DropProfiles != null)
                {
                    foreach (var prof in pack.DropProfiles)
                    {
                        prof.CompiledPatterns = (prof.EntityPatterns ?? Array.Empty<string>())
                            .Where(p => !string.IsNullOrWhiteSpace(p))
                            .Select(WildcardToRegex)
                            .ToArray();
                        DropProfiles.Add(prof);
                    }
                }
                if (pack.ArmorSets != null)
                {
                    foreach (var s in pack.ArmorSets)
                    {
                        if (!string.IsNullOrWhiteSpace(s.SetId)) ArmorSets[s.SetId] = s;
                    }
                }
                if (pack.WeaponLines != null)
                {
                    foreach (var w in pack.WeaponLines)
                    {
                        if (!string.IsNullOrWhiteSpace(w.Code)) WeaponLines[w.Code] = w;
                    }
                }
                if (pack.Jewels != null)
                {
                    foreach (var j in pack.Jewels)
                    {
                        if (!string.IsNullOrWhiteSpace(j.Code)) Jewels[j.Code] = j;
                    }
                }
                if (pack.Trophies != null)
                {
                    foreach (var t in pack.Trophies)
                    {
                        if (!string.IsNullOrWhiteSpace(t.ItemCode)) Trophies[t.ItemCode] = t;
                    }
                }
            }

            // Reverse drop profiles so higher priority packs match first
            DropProfiles.Reverse();

            // Publish read-only introspection summary to ObjectCache["fangforge.packs"]
            var summary = new Dictionary<string, ITreeAttribute>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Packs)
            {
                var t = new TreeAttribute();
                t.SetString("packId", p.PackId);
                t.SetInt("priority", p.Priority ?? 100);
                t.SetInt("dropProfiles", p.DropProfiles?.Count ?? 0);
                t.SetInt("armorSets", p.ArmorSets?.Count ?? 0);
                t.SetInt("weaponLines", p.WeaponLines?.Count ?? 0);
                t.SetInt("jewels", p.Jewels?.Count ?? 0);
                t.SetInt("trophies", p.Trophies?.Count ?? 0);
                summary[p.PackId] = t;
            }
            api.ObjectCache["fangforge.packs"] = summary;

            api.Logger.Notification(
                "[fangforge] Loaded {0} pack(s) on {1}: {2} drop profiles, {3} armor sets, {4} weapon lines, {5} jewels, {6} trophies.",
                Packs.Count, api.Side, DropProfiles.Count, ArmorSets.Count, WeaponLines.Count, Jewels.Count, Trophies.Count
            );
        }

        public DropProfile FindDropProfile(string entityCode)
        {
            if (string.IsNullOrEmpty(entityCode)) return null;
            for (int i = 0; i < DropProfiles.Count; i++)
            {
                var prof = DropProfiles[i];
                for (int j = 0; j < prof.CompiledPatterns.Length; j++)
                {
                    if (prof.CompiledPatterns[j].IsMatch(entityCode)) return prof;
                }
            }
            return null;
        }

        public ArmorSetDef FindArmorSetForPiece(string itemCode, out string slotName)
        {
            slotName = null;
            if (string.IsNullOrEmpty(itemCode)) return null;
            foreach (var kv in ArmorSets)
            {
                if (kv.Value.Pieces == null) continue;
                foreach (var pk in kv.Value.Pieces)
                {
                    if (string.Equals(pk.Value, itemCode, StringComparison.OrdinalIgnoreCase))
                    {
                        slotName = pk.Key;
                        return kv.Value;
                    }
                }
            }
            return null;
        }

        void LoadModConfigPacks(ICoreAPI api, List<FangForgePack> loaded, bool captureRawJson)
        {
            try
            {
                string packsDir = Path.Combine(GamePaths.ModConfig, "fangforge", "packs");
                if (!Directory.Exists(packsDir))
                {
                    Directory.CreateDirectory(packsDir);
                    File.WriteAllText(Path.Combine(packsDir, "README.txt"),
                        "Drop any *.json Fang & Forge compatibility pack here to hook up ANY 3rd-party creature mod\n" +
                        "(e.g. Fauna of the Stone Age, Feverstone Wilds, Primitive Survival, etc.) without editing their mod!\n" +
                        "See docs/MODDER_COMPAT_GUIDE.md in Fang & Forge for the 1-file JSON schema.\n");
                }

                foreach (string file in Directory.GetFiles(packsDir, "*.json"))
                {
                    try
                    {
                        string raw = File.ReadAllText(file);
                        var pack = JsonConvert.DeserializeObject<FangForgePack>(raw);
                        if (pack == null) continue;
                        if (pack.RequiredMods != null && pack.RequiredMods.Any(m => !api.ModLoader.IsModEnabled(m))) continue;
                        pack.Priority ??= 150; // Preserve explicit priority (even 0); default omitted overrides to 150
                        loaded.Add(pack);
                        if (captureRawJson) serverModConfigRawJson.Add(raw);
                        api.Logger.Notification("[fangforge] Loaded ModConfig compat pack: {0} ({1})", pack.PackId, Path.GetFileName(file));
                    }
                    catch (Exception ex)
                    {
                        api.Logger.Warning("[fangforge] Failed to parse ModConfig pack {0}: {1}", Path.GetFileName(file), ex.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                api.Logger.Warning("[fangforge] Could not scan ModConfig/fangforge/packs: {0}", ex.Message);
            }
        }

        static Regex WildcardToRegex(string pattern)
        {
            string escaped = "^" + Regex.Escape(pattern).Replace("\\*", ".*") + "$";
            return new Regex(escaped, RegexOptions.IgnoreCase | RegexOptions.Compiled);
        }
    }
}
