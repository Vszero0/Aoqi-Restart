using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Core;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.UI;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Object = UnityEngine.Object;

namespace Aoqi.Runtime.Collection
{
    [Serializable]
    public struct CollectionBoundSprite
    {
        public string Key;
        public Sprite Sprite;
    }

    public sealed class CollectionLayoutFile
    {
        [JsonProperty("width")] public int Width { get; set; } = 1920;
        [JsonProperty("height")] public int Height { get; set; } = 1120;
        [JsonProperty("catchPickupLayout")] public Dictionary<string, CollectionRect> Pickup { get; set; } = new();
        [JsonProperty("dictAnchors")] public Dictionary<string, CollectionRect> DictAnchors { get; set; } = new();
        [JsonProperty("portraitBounds")] public Dictionary<int, CollectionRect> PortraitBounds { get; set; } = new();
        [JsonProperty("bookSlots")] public List<CollectionRect> BookSlots { get; set; } = new();
        [JsonProperty("assets")] public List<CollectionAssetEntry> Assets { get; set; } = new();
    }

    public sealed class CollectionRect
    {
        [JsonProperty("dx")] public float DX { get; set; }
        [JsonProperty("dy")] public float DY { get; set; }
        [JsonProperty("x")] public float X { get; set; }
        [JsonProperty("y")] public float Y { get; set; }
        [JsonProperty("w")] public float W { get; set; }
        [JsonProperty("h")] public float H { get; set; }
    }

    public sealed class CollectionAssetEntry
    {
        public static Vector4 Border(string key) => key switch
        {
            "wild_pet_title" => new Vector4(17, 16, 17, 16),
            "official_tip_box" => new Vector4(18, 18, 18, 18),
            "catch_card" => new Vector4(64, 64, 64, 64),
            _ => Vector4.zero
        };

        [JsonProperty("key")] public string Key { get; set; } = "";
        [JsonProperty("path")] public string Path { get; set; } = "";
        [JsonProperty("x")] public float X { get; set; }
        [JsonProperty("y")] public float Y { get; set; }
        [JsonProperty("w")] public int W { get; set; }
        [JsonProperty("h")] public int H { get; set; }
    }

    internal sealed class CollectionAssetStore : IDisposable
    {
        public const float StageWidth = 1920f;
        public const float StageHeight = 1120f;

        public CollectionLayoutFile Layout { get; }
        public Font ChineseFont { get; }

        readonly Dictionary<string, CollectionAssetEntry> entries = new(StringComparer.Ordinal);
        readonly Dictionary<string, Sprite> sprites = new(StringComparer.Ordinal);
        readonly List<Object> owned = new();
        readonly string projectRoot;
        readonly PetAssetCache petCache;

        public CollectionAssetStore(CollectionLayoutFile layout, PetAssetCache cache, IEnumerable<CollectionBoundSprite> prebound = null)
        {
            Layout = layout ?? new CollectionLayoutFile();
            petCache = cache;
            projectRoot = Path.Combine(Application.dataPath, "_Project");
            ChineseFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft YaHei", "SimHei", "PingFang SC", "Noto Sans CJK SC" }, 28);

            if (prebound != null)
            {
                foreach (var pair in prebound)
                    if (!string.IsNullOrEmpty(pair.Key) && pair.Sprite != null)
                        sprites[pair.Key] = pair.Sprite;
            }

            if (Layout.Assets != null)
            {
                foreach (var a in Layout.Assets)
                    if (!string.IsNullOrEmpty(a.Key))
                        entries[a.Key] = a;
            }
        }

        public CollectionAssetEntry Entry(string key) => entries.TryGetValue(key, out var e) ? e : null;

        internal void Register(string key, Sprite sprite) => sprites[key] = sprite;

        internal void RegisterSliced(string key, Sprite source, Vector4 border)
        {
            if (!source) return;
            var slice = Sprite.Create(source.texture, source.rect, Vector2.one * .5f,
                source.pixelsPerUnit, 0, SpriteMeshType.FullRect, border);
            owned.Add(slice);
            Register(key, slice);
        }

        public Sprite GetSprite(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (sprites.TryGetValue(key, out var cached)) return cached;
            if (!entries.TryGetValue(key, out var entry)) return null;
            string fullPath = Path.Combine(projectRoot, entry.Path.Replace('/', Path.DirectorySeparatorChar));
            var sp = LoadSpriteFromFile(fullPath, CollectionAssetEntry.Border(key));
            sprites[key] = sp;
            return sp;
        }

        public Sprite GetPetAvatar(int unitId) => petCache != null ? petCache.GetAvatar(unitId) : null;
        public Sprite GetPetPortrait(int unitId) => petCache != null ? petCache.GetPortrait(unitId) : null;

        public Sprite GetElementIcon(string elementName)
        {
            if (!Enum.TryParse<Element>(elementName, out var element)) return null;
            int code = PetAssetCache.ElementCode(element);
            return LoadProjectIcon($"__elem_{code:D2}", Path.Combine(projectRoot, "ArtUI", "Icons", "Elements", $"elem_{code:D2}.png"))
                ?? petCache?.GetElementIcon(element);
        }

        public Sprite GetRoleIcon(string roleName)
        {
            if (!Enum.TryParse<Role>(roleName, out var role)) return null;
            int code = PetAssetCache.RoleCode(role);
            return LoadProjectIcon($"__role_{code:D2}", Path.Combine(projectRoot, "ArtUI", "Icons", "Roles", $"role_{code:D2}.png"))
                ?? petCache?.GetRoleIcon(role);
        }

        public Sprite LoadExternalMapBg(string relAssetPath)
        {
            if (string.IsNullOrEmpty(relAssetPath)) return null;
            string cacheKey = "__ext_" + relAssetPath;
            if (sprites.TryGetValue(cacheKey, out var cached)) return cached;
            string full = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), relAssetPath.Replace('/', Path.DirectorySeparatorChar));
            var sp = LoadSpriteFromFile(full, readable: relAssetPath.EndsWith("_obs.png", StringComparison.Ordinal));
            sprites[cacheKey] = sp;
            return sp;
        }

        Sprite LoadProjectIcon(string cacheKey, string fullPath)
        {
            if (sprites.TryGetValue(cacheKey, out var cached)) return cached;
            var sp = LoadSpriteFromFile(fullPath);
            sprites[cacheKey] = sp;
            return sp;
        }

        Sprite LoadSpriteFromFile(string path, Vector4 border = default, bool readable = false)
        {
            if (!File.Exists(path)) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            if (!tex.LoadImage(File.ReadAllBytes(path), !readable))
            {
                Object.Destroy(tex);
                return null;
            }
            var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), Vector2.one * 0.5f, 100f, 0, SpriteMeshType.FullRect, border);
            owned.Add(tex);
            owned.Add(sp);
            return sp;
        }

        internal sealed class Clip
        {
            [JsonProperty("x")] public int X { get; set; }
            [JsonProperty("y")] public int Y { get; set; }
            [JsonProperty("w")] public int Width { get; set; }
            [JsonProperty("h")] public int Height { get; set; }
            [JsonProperty("count")] public int Count { get; set; }
            [JsonProperty("reveal")] public int Reveal { get; set; }
            public Sprite[] Frames;
        }

        readonly Dictionary<string, Clip> clips = new();

        internal Clip LoadClip(string group, string name)
        {
            string path = $"collection/{group}";
            string key = $"{path}/{name}";
            if (clips.TryGetValue(key, out var cached)) return cached;
            var json = File.ReadAllText(Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), path, "manifest.json"));
            var clip = JsonConvert.DeserializeObject<Dictionary<string, Clip>>(json)[name];
            clip.Frames = new Sprite[clip.Count];
            for (int i = 0; i < clip.Count; i++)
            {
                string file = $"{key}/f{i + 1:D2}.png";
                clip.Frames[i] = LoadExternalMapBg(file) ?? throw new FileNotFoundException(file);
            }
            clips.Add(key, clip);
            return clip;
        }

        internal Image Movie(Transform parent, Clip clip, float x, float y)
        {
            var image = Node(parent, "Movie", x + clip.X, y + clip.Y, clip.Width, clip.Height)
                .gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.sprite = clip.Frames[0];
            return image;
        }

        public static RectTransform Node(Transform parent, string name, float x, float y, float w, float h)
        {
            var rt = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.up;
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        public Image PlaceSprite(Transform parent, string key, bool raycast = false)
        {
            var e = Entry(key);
            if (e == null) return null;
            return PlaceSpriteAt(parent, key, e.X, e.Y, e.W, e.H, false, raycast);
        }

        public Image PlaceSpriteAt(Transform parent, string key, float x, float y, float w, float h, bool preserveAspect = true, bool raycast = false)
        {
            var sp = GetSprite(key);
            if (sp == null) return null;
            var rt = Node(parent, key, x, y, w, h);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sp;
            img.preserveAspect = preserveAspect;
            img.raycastTarget = raycast;
            return img;
        }

        public Image PlaceExternalSpriteAt(Transform parent, string name, string relAssetPath, float x, float y, float w, float h,
            bool preserveAspect = false, bool raycast = false)
        {
            var sp = LoadExternalMapBg(relAssetPath);
            if (sp == null) return null;
            var rt = Node(parent, name, x, y, w, h);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sp;
            img.preserveAspect = preserveAspect;
            img.raycastTarget = raycast;
            return img;
        }

        public Image PlaceSlicedSpriteAt(Transform parent, string key, float x, float y, float w, float h, bool raycast = false)
        {
            var image = PlaceSpriteAt(parent, key, x, y, w, h, false, raycast);
            image.type = Image.Type.Sliced;
            return image;
        }

        public Image Tip(Transform parent, string caption, float x, float y, float w, float h,
            int size = 23, Action click = null, bool gold = false)
        {
            var box = PlaceSlicedSpriteAt(parent, "official_tip_box", x, y, w, h);
            if (click != null) BindClick(box, click);
            if (!string.IsNullOrEmpty(caption))
            {
                var label = Label(box.transform, caption, 10, 0, w - 20, h, size, gold ? Hex(0xffdf78) : Color.white,
                    bold: true);
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 16;
                label.resizeTextMaxSize = size;
                label.verticalOverflow = VerticalWrapMode.Truncate;
            }
            return box;
        }

        public RawImage PlacePortraitFit(Transform parent, int unitId, float x, float y, float w, float h, bool ground = false)
        {
            var portrait = GetPetPortrait(unitId);
            var sprite = portrait ?? GetPetAvatar(unitId);
            if (sprite == null) return null;
            var tex = sprite.texture;
            if (portrait == null || !Layout.PortraitBounds.TryGetValue(unitId, out var b) || b.W <= 0 || b.H <= 0)
                b = new CollectionRect { W = tex.width, H = tex.height };
            float scale = Mathf.Min(w / b.W, h / b.H);
            float pw = b.W * scale, ph = b.H * scale;
            var rt = Node(parent, "Portrait", x + (w - pw) / 2, y + (h - ph) * (ground ? 1 : 0.5f), pw, ph);
            var image = rt.gameObject.AddComponent<RawImage>();
            image.texture = tex;
            image.uvRect = new Rect(b.X / tex.width, 1 - (b.Y + b.H) / tex.height, b.W / tex.width, b.H / tex.height);
            image.raycastTarget = false;
            return image;
        }

        public void BindHover(Component target, Action<bool> onHover)
        {
            var trigger = target.gameObject.AddComponent<EventTrigger>();
            void Add(EventTriggerType type, bool entered)
            {
                var entry = new EventTrigger.Entry { eventID = type };
                entry.callback.AddListener(_ => onHover(entered));
                trigger.triggers.Add(entry);
            }
            Add(EventTriggerType.PointerEnter, true);
            Add(EventTriggerType.PointerExit, false);
        }

        public Image PlaceBox(Transform parent, string name, float x, float y, float w, float h, Color color, bool raycast = false)
        {
            var rt = Node(parent, name, x, y, w, h);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        public Button BindClick(Image target, Action onClick, bool tint = true)
        {
            target.raycastTarget = true;
            var btn = target.gameObject.AddComponent<Button>();
            btn.targetGraphic = target;
            btn.transition = tint ? Selectable.Transition.ColorTint : Selectable.Transition.None;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(() => onClick?.Invoke());
            return btn;
        }

        public Text Label(Transform parent, string text, float x, float y, float w, float h, int fontSize,
            Color color, TextAnchor align = TextAnchor.MiddleCenter, bool bold = false, Color? outlineColor = null)
        {
            var rt = Node(parent, "Label", x, y, w, h);
            var lbl = rt.gameObject.AddComponent<Text>();
            lbl.font = ChineseFont;
            lbl.fontSize = fontSize;
            lbl.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            lbl.alignment = align;
            lbl.color = color;
            lbl.raycastTarget = false;
            lbl.horizontalOverflow = HorizontalWrapMode.Wrap;
            lbl.verticalOverflow = VerticalWrapMode.Overflow;
            lbl.text = text;
            if (outlineColor.HasValue)
            {
                var ol = lbl.gameObject.AddComponent<Outline>();
                ol.effectColor = outlineColor.Value;
                ol.effectDistance = new Vector2(1.4f, -1.4f);
            }
            return lbl;
        }

        public static Color Hex(int rgb, byte alpha = 255) =>
            new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, alpha);

        public static void ClearChildren(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
                Object.Destroy(t.GetChild(i).gameObject);
        }

        public void Dispose()
        {
            for (int i = owned.Count - 1; i >= 0; i--)
                if (owned[i] != null) Object.Destroy(owned[i]);
            owned.Clear();
            sprites.Clear();
            if (ChineseFont != null) Object.Destroy(ChineseFont);
        }
    }
}
