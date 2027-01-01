using System.Collections.Generic;
using Aoqi.Runtime.World;
using Newtonsoft.Json;
using UnityEngine;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Multi-skin abstraction for the single-player UserCard panel (supports official skin_1..skin_7).
    /// Every skin pack lives at `ui/usercard/skins/skin_{id}/` with identical native chrome tokens +
    /// `skin_manifest.json` (Stage-Space coordinates + theme palette), allowing 1-click hot-swapping
    /// of our adapted single-player panel with zero C# layout changes.
    /// </summary>
    internal sealed class UserCardSkinPack
    {
        internal sealed class RegistryEntry
        {
            [JsonProperty("id")] public int Id = 1;
            [JsonProperty("name")] public string Name = "经典形象";
            [JsonProperty("desc")] public string Desc = "";
            [JsonProperty("dir")] public string Dir = "skins/skin_1";
        }

        sealed class RegistryFile
        {
            [JsonProperty("defaultSkinId")] public int DefaultSkinId = 1;
            [JsonProperty("skins")] public List<RegistryEntry> Skins = new();
        }

        internal sealed class TabRect
        {
            [JsonProperty("x")] public float X = 1818f;
            [JsonProperty("y0")] public float Y0 = 125f;
            [JsonProperty("pitchY")] public float PitchY = 132f;
            [JsonProperty("w")] public float W = 53f;
            [JsonProperty("h")] public float H = 128f;
        }

        internal sealed class LayoutData
        {
            [JsonProperty("avatarAnchor")] public float[] AvatarAnchor = { 634f, 756f };
            [JsonProperty("stageTitleHeader")] public float[] StageTitleHeader = { 0f, 0f, 560f, 86f };
            [JsonProperty("stageFrame")] public float[] StageFrame = { 32f, 911f, 1827f, 210f };
            [JsonProperty("nameplateRect")] public float[] NameplateRect = { 348f, 912f, 504f, 44f };
            [JsonProperty("currencyBar")] public float[] CurrencyBar = { 793f, 16f, 555f, 59f };
            [JsonProperty("goldTextRect")] public float[] GoldTextRect = { 854f, 26f, 152f, 48f };
            [JsonProperty("diamondTextRect")] public float[] DiamondTextRect = { 1142f, 26f, 152f, 48f };
            [JsonProperty("goldAddBtn")] public float[] GoldAddBtn = { 1011f, 26f, 48f, 48f };
            [JsonProperty("diamondAddBtn")] public float[] DiamondAddBtn = { 1298f, 26f, 48f, 48f };
            [JsonProperty("btnClose")] public float[] BtnClose = { 1821f, 15f, 81f, 71f };
            [JsonProperty("btnTakeOff")] public float[] BtnTakeOff = { 1047f, 886f, 68f, 68f };
            [JsonProperty("btnSkinSwitch")] public float[] BtnSkinSwitch = { 18f, 343f, 100f, 120f };
            [JsonProperty("drawer")] public float[] Drawer = { 1138f, 116f, 659f, 985f };
            [JsonProperty("filterBar")] public float[] FilterBar = { 1173f, 235f, 252f, 39f };
            [JsonProperty("tabs")] public TabRect Tabs = new();
            [JsonProperty("slotOffSize")] public float[] SlotOffSize = { 161f, 159f };
            [JsonProperty("slotOnSize")] public float[] SlotOnSize = { 173f, 174f };
            [JsonProperty("gridSlots")] public List<float[]> GridSlots = new();
            [JsonProperty("pageBtnL")] public float[] PageBtnL = { 1334f, 992f, 35f, 35f };
            [JsonProperty("pageBtnR")] public float[] PageBtnR = { 1546f, 992f, 34f, 35f };
        }

        internal sealed class ThemeJson
        {
            [JsonProperty("inkPrimary")] public string InkPrimary = "#1A2538FF";
            [JsonProperty("inkSecondary")] public string InkSecondary = "#52627AFF";
            [JsonProperty("inkOnTabOff")] public string InkOnTabOff = "#FFFFFFFF";
            [JsonProperty("inkOnTabOn")] public string InkOnTabOn = "#FFFFFFFF";
            [JsonProperty("inkOnNameplate")] public string InkOnNameplate = "#FFFFFFFF";
            [JsonProperty("nameplateOutline")] public string NameplateOutline = "#0A2A5CE6";
            [JsonProperty("accentPrimary")] public string AccentPrimary = "#0051C0FF";
            [JsonProperty("accentHighlight")] public string AccentHighlight = "#28D2F6FF";
            [JsonProperty("sectionAccent")] public string SectionAccent = "#F29618FF";
            [JsonProperty("powerNumber")] public string PowerNumber = "#2FA8FFFF";
            [JsonProperty("cardSurface")] public string CardSurface = "#FFFFFFC8";
            [JsonProperty("cardDarkSurface")] public string CardDarkSurface = "#232832D8";
            [JsonProperty("divider")] public string Divider = "#C8D4E2CC";
        }

        sealed class ManifestJson
        {
            [JsonProperty("skinId")] public int SkinId = 1;
            [JsonProperty("name")] public string Name = "经典形象";
            [JsonProperty("desc")] public string Desc = "";
            [JsonProperty("theme")] public ThemeJson Theme = new();
            [JsonProperty("layout")] public LayoutData Layout = new();
        }

        internal sealed class ThemeColors
        {
            public Color InkPrimary, InkSecondary, InkOnTabOff, InkOnTabOn, InkOnNameplate, NameplateOutline;
            public Color AccentPrimary, AccentHighlight, SectionAccent, PowerNumber;
            public Color CardSurface, CardDarkSurface, Divider;

            internal static ThemeColors Parse(ThemeJson src)
            {
                static Color Hex(string h, Color fallback) =>
                    !string.IsNullOrEmpty(h) && ColorUtility.TryParseHtmlString(h, out var c) ? c : fallback;
                return new ThemeColors
                {
                    InkPrimary = Hex(src?.InkPrimary, new Color32(26, 37, 56, 255)),
                    InkSecondary = Hex(src?.InkSecondary, new Color32(82, 98, 122, 255)),
                    InkOnTabOff = Hex(src?.InkOnTabOff, Color.white),
                    InkOnTabOn = Hex(src?.InkOnTabOn, Color.white),
                    InkOnNameplate = Hex(src?.InkOnNameplate, Color.white),
                    NameplateOutline = Hex(src?.NameplateOutline, new Color32(10, 42, 92, 230)),
                    AccentPrimary = Hex(src?.AccentPrimary, new Color32(0, 81, 192, 255)),
                    AccentHighlight = Hex(src?.AccentHighlight, new Color32(40, 210, 246, 255)),
                    SectionAccent = Hex(src?.SectionAccent, new Color32(242, 150, 24, 255)),
                    PowerNumber = Hex(src?.PowerNumber, new Color32(47, 168, 255, 255)),
                    CardSurface = Hex(src?.CardSurface, new Color32(255, 255, 255, 200)),
                    CardDarkSurface = Hex(src?.CardDarkSurface, new Color32(35, 40, 50, 216)),
                    Divider = Hex(src?.Divider, new Color32(200, 212, 226, 204)),
                };
            }
        }

        readonly PaperdollAssetStore store;
        readonly string skinDir;
        internal int SkinId { get; }
        internal string Name { get; }
        internal string Desc { get; }
        internal ThemeColors Theme { get; }
        internal LayoutData Layout { get; }

        UserCardSkinPack(PaperdollAssetStore store, int id, string dir, ManifestJson m)
        {
            this.store = store;
            SkinId = id;
            skinDir = dir;
            Name = string.IsNullOrEmpty(m.Name) ? $"主题 #{id}" : m.Name;
            Desc = m.Desc ?? "";
            Theme = ThemeColors.Parse(m.Theme);
            Layout = m.Layout ?? new LayoutData();
            if (Layout.GridSlots == null || Layout.GridSlots.Count < 12)
            {
                Layout.GridSlots = new List<float[]>(12);
                for (int r = 0; r < 4; r++)
                    for (int c = 0; c < 3; c++)
                        Layout.GridSlots.Add(new[] { 1180f + c * 193.5f, 297f + r * 171.3f, 161f, 159f });
            }
        }

        internal static List<RegistryEntry> LoadRegistry(PaperdollAssetStore store)
        {
            string raw = store?.ReadText("ui/usercard/skin_registry.json");
            if (!string.IsNullOrEmpty(raw))
            {
                try
                {
                    var rf = JsonConvert.DeserializeObject<RegistryFile>(raw);
                    if (rf?.Skins != null && rf.Skins.Count > 0) return rf.Skins;
                }
                catch { }
            }
            return new List<RegistryEntry>
            {
                new() { Id = 1, Name = "经典形象", Desc = "天蓝清透舞台 · 极简黑白电光蓝", Dir = "skins/skin_1" },
                new() { Id = 2, Name = "星之时",   Desc = "璀璨星空时钟主题",             Dir = "skins/skin_2" },
                new() { Id = 3, Name = "玄澜幽意", Desc = "典雅青澜国风山水",             Dir = "skins/skin_3" },
                new() { Id = 4, Name = "美食萌主", Desc = "暖甜蜂蜜美食主题",             Dir = "skins/skin_4" },
                new() { Id = 5, Name = "夏浪星砂", Desc = "夏日海滩星砂清爽主题",         Dir = "skins/skin_5" },
                new() { Id = 6, Name = "勇士传奇", Desc = "鎏金圣殿史诗旗舰版",           Dir = "skins/skin_6" },
                new() { Id = 7, Name = "果宝战神", Desc = "联动战神主题",                 Dir = "skins/skin_7" },
            };
        }

        internal static bool IsInstalled(PaperdollAssetStore store, int skinId) =>
            store != null && !string.IsNullOrEmpty(store.ReadText($"ui/usercard/skins/skin_{skinId}/skin_manifest.json"));

        internal static UserCardSkinPack Load(PaperdollAssetStore store, int requestedSkinId)
        {
            int effectiveId = IsInstalled(store, requestedSkinId) ? requestedSkinId : 1;
            string dir = $"ui/usercard/skins/skin_{effectiveId}";
            ManifestJson manifest = null;
            string raw = store?.ReadText($"{dir}/skin_manifest.json");
            if (!string.IsNullOrEmpty(raw))
            {
                try { manifest = JsonConvert.DeserializeObject<ManifestJson>(raw); }
                catch { }
            }
            return new UserCardSkinPack(store, effectiveId, dir, manifest ?? new ManifestJson { SkinId = effectiveId });
        }

        internal Sprite Token(string key, Vector4? border = null)
        {
            var sp = store.Slice($"{skinDir}/{key}.png", border: border);
            if (sp != null) return sp;
            if (SkinId != 1)
                sp = store.Slice($"ui/usercard/skins/skin_1/{key}.png", border: border);
            return sp ?? store.Slice($"ui/usercard/{key}.png", border: border);
        }
    }
}
