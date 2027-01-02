using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Core;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using UnityEngine;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Shared runtime sprite cache & catalog helper for WorldScene panels (Bag, Warehouse, Tactics, Reward Modal).
    /// Loads official pet avatars/portraits lazily from ExternalData/packs/base/units/{unitId}/ and disposes on destroy.
    /// </summary>
    public sealed class PetAssetCache : MonoBehaviour
    {
        readonly Dictionary<int, Sprite> avatarCache = new();
        readonly Dictionary<int, Sprite> grayAvatarCache = new();
        readonly Dictionary<int, Sprite> portraitCache = new();
        readonly Dictionary<string, Sprite> iconCache = new();
        readonly Dictionary<int, StarClip> starClips = new();
        readonly Dictionary<int, IdleAnimClip> idleCache = new();
        readonly List<UnityEngine.Object> runtimeOwned = new();

        static RuleSet cachedRules;
        public static RuleSet ClassicRules => cachedRules ??= RuleSetFactory.CreateFiveKingsV1();

        public sealed class PetDictionaryBio
        {
            public int UnitId, OfficialPetId;
            public string Name, Height, Weight, Favour, BirthPlace, Desc;
        }

        static PetDictionaryBio[] bios;

        public static PetDictionaryBio GetPetBio(int unitId, int officialPetId = 0)
        {
            if (bios == null)
            {
                const string file = "pet-dictionary-bio.json";
                // The standalone Mono test runner has no Unity native path bindings.
                string path = Path.Combine("Assets", "_Project", "Configs", file);
                if (!File.Exists(path)) path = UnityBioPath(file);
                bios = File.Exists(path)
                    ? Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(path))["entries"].ToObject<PetDictionaryBio[]>()
                    : Array.Empty<PetDictionaryBio>();
            }
            var match = Array.Find(bios, p => p.UnitId == unitId);
            return match ?? (officialPetId > 0 ? Array.Find(bios, p => p.OfficialPetId == officialPetId) : null);
        }

        // Isolate Unity native calls from the headless dictionary lookup.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static string UnityBioPath(string file)
        {
            string path = Path.Combine(Application.dataPath, "_Project", "Configs", file);
            return File.Exists(path) ? path : Path.Combine(Application.streamingAssetsPath, file);
        }

        void OnDestroy()
        {
            for (int i = runtimeOwned.Count - 1; i >= 0; i--)
                if (runtimeOwned[i] != null) Destroy(runtimeOwned[i]);
            runtimeOwned.Clear();
            avatarCache.Clear();
            grayAvatarCache.Clear();
            portraitCache.Clear();
            iconCache.Clear();
            idleCache.Clear();
            starClips.Clear();
        }

        // Flash file IDs differ from the serialized prefab enum indices.
        internal static int ElementCode(Element element) => element switch
        {
            Element.普 => 1, Element.草 => 2, Element.水 => 3, Element.火 => 4, Element.风 => 5,
            Element.电 => 6, Element.土 => 7, Element.暗 => 8, Element.龙 => 9, Element.冰 => 10,
            Element.光 => 11, Element.飞行 => 12, Element.机械 => 13, Element.武 => 14, Element.美食 => 15,
            Element.超能 => 16, Element.幻化 => 17, Element.恶魔 => 18, Element.萌 => 19, Element.战神 => 20,
            Element.神草 => 21, Element.神水 => 22, Element.神火 => 23, Element.神暗 => 24, Element.神光 => 25,
            _ => 0
        };

        internal static int RoleCode(Role role) => role switch
        {
            Role.利爪 => 1, Role.魔法 => 2, Role.射击 => 3, Role.治疗 => 4, Role.平衡 => 5,
            Role.肉盾 => 6, Role.英雄 => 7, Role.召唤师 => 9,
            _ => 0
        };

        public Sprite GetElementIcon(Element element) => GetIcon($"ui/icons/elements/elem_{ElementCode(element):D2}.png");
        public Sprite GetRoleIcon(Role role) => GetIcon($"ui/icons/roles/role_{RoleCode(role):D2}.png");

        internal Sprite GetIcon(string path)
        {
            if (iconCache.TryGetValue(path, out var cached)) return cached;
            return iconCache[path] = LoadExternalSprite(path);
        }

        public Sprite GetAvatar(int unitId)
        {
            if (unitId <= 0) return null;
            if (avatarCache.TryGetValue(unitId, out var cached)) return cached;
            var sp = LoadExternalSprite($"units/{unitId}/avatar.png") ?? LoadExternalSprite($"units/{unitId}/portrait.png");
            avatarCache[unitId] = sp;
            return sp;
        }

        public Sprite GetGrayAvatar(int unitId)
        {
            if (unitId <= 0) return null;
            if (grayAvatarCache.TryGetValue(unitId, out var cached)) return cached;
            var sp = LoadExternalGrayscaleSprite($"units/{unitId}/avatar.png")
                ?? LoadExternalGrayscaleSprite($"units/{unitId}/portrait.png")
                ?? GetAvatar(unitId);
            grayAvatarCache[unitId] = sp;
            return sp;
        }

        internal Sprite LoadExternalGrayscaleSprite(string relativePath)
        {
            string fullPath = Path.Combine(
                GameFlowManager.ResolveExternalBasePackDir(),
                relativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(fullPath)) return null;
            try
            {
                byte[] bytes = File.ReadAllBytes(fullPath);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(bytes, false))
                {
                    Destroy(tex);
                    return null;
                }
                runtimeOwned.Add(tex);
                var pixels = tex.GetPixels32();
                for (int i = 0; i < pixels.Length; i++)
                {
                    var c = pixels[i];
                    if (c.a == 0) continue;
                    byte g = (byte)Mathf.Clamp(Mathf.RoundToInt((0.299f * c.r + 0.587f * c.g + 0.114f * c.b) * 0.80f), 0, 255);
                    pixels[i] = new Color32(g, g, g, c.a);
                }
                tex.SetPixels32(pixels);
                tex.Apply(false, true);
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height),
                    new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                runtimeOwned.Add(sp);
                return sp;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[PetAssetCache] Failed to load grayscale '{fullPath}': {e.Message}");
                return null;
            }
        }

        public Sprite GetPortrait(int unitId)
        {
            if (unitId <= 0) return null;
            if (portraitCache.TryGetValue(unitId, out var cached)) return cached;
            var sp = LoadExternalSprite($"units/{unitId}/portrait.png") ?? GetAvatar(unitId);
            portraitCache[unitId] = sp;
            return sp;
        }

        public sealed class IdleAnimClip
        {
            public Sprite[] Frames;
            public Vector2[] Pivots;
            public float Fps;
            public float NativeScale = 2f;
            internal Vector2 MaxSize;
        }

        public IdleAnimClip GetIdleAnimation(int unitId)
        {
            if (unitId <= 0) return null;
            if (idleCache.TryGetValue(unitId, out var cached)) return cached;
            var dir = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "units", unitId.ToString());
            // Bag and warehouse use the Flash LARGE timeline, independent of battle actions.
            return idleCache[unitId] = LoadIdle(dir, "pet_large.json", 1f)
                ?? LoadIdle(dir, "idle_hd.json", 1f)
                ?? LoadIdle(dir, "actions_atlas.json", 2f);
        }

        IdleAnimClip LoadIdle(string dir, string file, float nativeScale)
        {
            var path = Path.Combine(dir, file);
            if (File.Exists(path))
            {
                try
                {
                    var atlas = AtlasReader.ParseAtlas(File.ReadAllText(path));
                    if (atlas.Clips.TryGetValue("idle", out var idle) && idle.Frames.Count > 1)
                        return SliceIdle(Path.Combine(dir, atlas.Image), atlas, idle, nativeScale);
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[PetAssetCache] Failed to load '{path}': {e.Message}");
                }
            }
            return null;
        }

        IdleAnimClip SliceIdle(string path, SpriteAtlasData atlas, AtlasClip idle, float nativeScale)
        {
            if (!File.Exists(path)) return null;
            var bytes = File.ReadAllBytes(path);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            runtimeOwned.Add(texture);
            if (!texture.LoadImage(bytes, true) || texture.width != atlas.Width || texture.height != atlas.Height)
                throw new InvalidDataException($"Invalid atlas image: {path}");
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            var clip = new IdleAnimClip
            {
                Frames = new Sprite[idle.Frames.Count],
                Pivots = new Vector2[idle.Frames.Count],
                NativeScale = nativeScale,
                Fps = idle.Timing.Fps
            };
            for (int i = 0; i < idle.Frames.Count; i++)
            {
                var f = idle.Frames[i];
                // Schema v2 already stores both rect and pivot in Unity bottom-left space.
                var rect = new Rect(f.X, f.Y, f.W, f.H);
                var pivot = new Vector2(f.PivotX, f.PivotY);
                clip.Pivots[i] = pivot;
                clip.MaxSize = Vector2.Max(clip.MaxSize, rect.size);
                clip.Frames[i] = Sprite.Create(texture, rect, pivot, 100f, 0, SpriteMeshType.FullRect);
                runtimeOwned.Add(clip.Frames[i]);
            }
            return clip;
        }

        internal sealed class StarClip
        {
            readonly string directory;
            readonly Sprite[] frames;
            readonly PetAssetCache cache;

            internal StarClip(PetAssetCache cache, string directory)
            {
                this.cache = cache;
                this.directory = directory;
                frames = new Sprite[Directory.GetFiles(directory, "*.png").Length];
            }

            // Decode only the current frame, once per star ID across all panels.
            internal Sprite Sample(int tick, Sprite fallback)
            {
                if (frames.Length == 0) return fallback;
                int frame = tick % frames.Length;
                return frames[frame] ??= cache.LoadSpriteFile(Path.Combine(directory, $"{frame + 1}.png")) ?? fallback;
            }
        }

        internal StarClip GetStarClip(int id)
        {
            if (starClips.TryGetValue(id, out var clip)) return clip;
            string pack = GameFlowManager.ResolveExternalBasePackDir();
            string folder = Path.Combine(pack, "ui", "stargods", $"sg_{id}");
            if (!Directory.Exists(folder))
            {
                // Existing local Flash exports live beside ExternalData in the source workspace.
                string source = Path.GetFullPath(Path.Combine(pack, "..", "..", "..", "LocalAssets",
                    "work", "cultivation_stage2a", "icon_exports_sp", $"sg_{id}"));
                if (!Directory.Exists(source)) return starClips[id] = null;
                var clips = Directory.GetDirectories(source, $"DefineSprite_*_mmo.stargodres.StarGod{id}");
                if (clips.Length == 0) return starClips[id] = null;
                folder = clips[0];
            }
            return starClips[id] = new StarClip(this, folder);
        }

        internal Sprite LoadExternalSprite(string relativePath, Rect? region = null, Vector4 border = default,
            Color32? maskColor = null, bool keepReadable = false)
        {
            string fullPath = Path.Combine(
                GameFlowManager.ResolveExternalBasePackDir(),
                relativePath.Replace('/', Path.DirectorySeparatorChar));
            return LoadSpriteFile(fullPath, region, border, maskColor, keepReadable);
        }

        Sprite LoadSpriteFile(string fullPath, Rect? region = null, Vector4 border = default,
            Color32? maskColor = null, bool keepReadable = false)
        {
            if (!File.Exists(fullPath)) return null;
            try
            {
                byte[] bytes = File.ReadAllBytes(fullPath);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(bytes, !maskColor.HasValue && !keepReadable))
                {
                    Destroy(tex);
                    return null;
                }
                runtimeOwned.Add(tex);
                if (maskColor.HasValue)
                {
                    // Preserve the alpha profile of monochrome Flash backplates.
                    var pixels = tex.GetPixels32();
                    var tint = maskColor.Value;
                    for (int i = 0; i < pixels.Length; i++)
                        pixels[i] = new Color32(tint.r, tint.g, tint.b, pixels[i].a);
                    tex.SetPixels32(pixels);
                    tex.Apply(false, !keepReadable);
                }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                var sp = Sprite.Create(tex, region ?? new Rect(0, 0, tex.width, tex.height),
                    new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
                runtimeOwned.Add(sp);
                return sp;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[PetAssetCache] Failed to load '{fullPath}': {e.Message}");
                return null;
            }
        }

        public static UnitTemplate GetTemplate(int unitId)
        {
            var cat = GameFlowManager.Instance?.FullUnitCatalog;
            if (cat != null && cat.TryGetValue(unitId, out var u)) return u;
            return null;
        }

        public static string GetPetName(OwnedPetInstance pet)
        {
            if (pet == null) return "";
            if (!string.IsNullOrWhiteSpace(pet.Nickname)) return pet.Nickname;
            var tpl = GetTemplate(pet.UnitId);
            return tpl != null ? tpl.Name : ClassicStarterIds.GetDisplayName(pet.UnitId);
        }

        public static ComputedPetSnapshot Snapshot(OwnedPetInstance pet)
        {
            var flow = GameFlowManager.Instance;
            if (pet == null || GetTemplate(pet.UnitId) == null) return new ComputedPetSnapshot();
            return PetStatCalculator.Compute(flow.ActiveSave, pet, flow.FullUnitCatalog, flow.ProgressionConfig, flow.Cultivation);
        }

        public static int ComputeCombatPower(OwnedPetInstance pet) => Snapshot(pet).TotalPower;
        public static int ComputeSpeed(OwnedPetInstance pet) => Snapshot(pet).FinalStats[(int)Stat.Speed];

        public static string GetFormationName(string formationId) => formationId switch
        {
            "P" => "物攻阵",
            "M" => "魔攻阵",
            "G" => "格挡阵",
            "C" => "暴击阵",
            "E" => "闪避阵",
            "H" => "命中阵",
            "D" => "物防阵",
            "S" => "超攻阵",
            "W" => "智慧阵",
            "Q" => "奇迹阵",
            _ => formationId
        };

        public static string GetFormationBonusDesc(string formationId) => formationId switch
        {
            "P" => "全阵物攻 +20%",
            "M" => "全阵魔攻 +20%",
            "G" => "全阵格挡 +10%",
            "C" => "全阵暴击 +20%",
            "E" => "全阵闪避 +15%",
            "H" => "全阵命中 +20%",
            "D" => "全阵物防 +20%",
            "S" => "全阵超攻 +10%",
            "W" => "暴击闪避 +10%",
            "Q" => "全属性 +5%",
            _ => ""
        };

        public static Color GetElementColor(Element element) => element switch
        {
            Element.火 => new Color(0.95f, 0.36f, 0.24f, 1f),
            Element.水 => new Color(0.24f, 0.65f, 0.98f, 1f),
            Element.草 => new Color(0.28f, 0.78f, 0.36f, 1f),
            Element.光 => new Color(0.98f, 0.84f, 0.30f, 1f),
            Element.暗 => new Color(0.58f, 0.34f, 0.84f, 1f),
            Element.武 => new Color(0.86f, 0.44f, 0.22f, 1f),
            Element.机械 => new Color(0.54f, 0.68f, 0.78f, 1f),
            Element.风 => new Color(0.32f, 0.86f, 0.72f, 1f),
            Element.电 => new Color(0.98f, 0.76f, 0.16f, 1f),
            Element.土 => new Color(0.76f, 0.56f, 0.32f, 1f),
            Element.龙 => new Color(0.88f, 0.52f, 0.18f, 1f),
            Element.普 => new Color(0.72f, 0.71f, 0.66f, 1f),
            Element.冰 => new Color(0.40f, 0.88f, 1f, 1f),
            Element.飞行 => new Color(0.51f, 0.73f, 0.98f, 1f),
            Element.美食 => new Color(1f, 0.61f, 0.35f, 1f),
            Element.超能 => new Color(0.77f, 0.43f, 0.96f, 1f),
            Element.幻化 => new Color(0.52f, 0.49f, 0.97f, 1f),
            Element.恶魔 => new Color(0.72f, 0.21f, 0.46f, 1f),
            Element.萌 => new Color(1f, 0.51f, 0.75f, 1f),
            Element.战神 => new Color(0.96f, 0.25f, 0.13f, 1f),
            _ => Color.white
        };
    }
}
