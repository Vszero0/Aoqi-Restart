using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Aoqi.Runtime.Quest
{
    [Serializable]
    public struct QuestBoundSprite
    {
        public string Key;
        public Sprite Sprite;
    }

    internal sealed class QuestAssetStore : IDisposable
    {
        public const float StageWidth = 1920f;
        public const float StageHeight = 1120f;

        public QuestLayoutCatalog Layout { get; }
        public Font ChineseFont { get; }

        readonly Dictionary<string, QuestAssetEntry> entries = new(StringComparer.Ordinal);
        readonly Dictionary<string, Sprite> sprites = new(StringComparer.Ordinal);
        readonly Dictionary<string, QuestAssetEntry[]> movies = new(StringComparer.Ordinal);
        readonly List<Object> owned = new();
        readonly string questExternalDir;
        readonly string projectRoot;

        public QuestAssetStore(QuestLayoutCatalog layout, IEnumerable<QuestBoundSprite> prebound = null)
        {
            Layout = layout;
            questExternalDir = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "quest");
            projectRoot = Path.Combine(Application.dataPath, "_Project");
            ChineseFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft YaHei", "SimHei", "PingFang SC", "Noto Sans CJK SC" }, 28);

            if (prebound != null)
            {
                foreach (var pair in prebound)
                    if (!string.IsNullOrEmpty(pair.Key) && pair.Sprite != null)
                        sprites[pair.Key] = pair.Sprite;
            }

            foreach (var asset in layout.Assets)
                entries[asset.Key] = asset;

            var posters = Path.Combine(questExternalDir, "stories", "posters.json");
            if (File.Exists(posters))
            {
                try
                {
                    var extra = QuestService.ParseLayout(File.ReadAllText(posters));
                    foreach (var item in extra.Assets)
                        if (item.External && !entries.ContainsKey(item.Key)) entries.Add(item.Key, item);
                }
                catch (Exception e) { Debug.LogWarning($"Cannot read quest posters: {e.Message}"); }
            }

            foreach (string prefix in new[] { "taskpanel_mv_head", "taskpanel_mv_headdone", "task1080_cm1", "taskfinish" })
            {
                string tag = prefix + "_";
                var frames = layout.Assets
                    .Where(a => a.Key.StartsWith(tag, StringComparison.Ordinal) && int.TryParse(a.Key.Substring(tag.Length), out _))
                    .OrderBy(a => int.Parse(a.Key.Substring(tag.Length)))
                    .ToArray();
                if (frames.Length > 0) movies[prefix] = frames;
            }
        }

        public bool Has(string key) => !string.IsNullOrEmpty(key) && entries.ContainsKey(key);
        public QuestAssetEntry Entry(string key) => entries.TryGetValue(key, out var e) ? e : null;
        public QuestAssetEntry[] MovieFrames(string movieName) => movies.TryGetValue(movieName, out var f) ? f : Array.Empty<QuestAssetEntry>();

        public string MovieVideoPath(string movieName)
        {
            if (movieName.StartsWith("story_", StringComparison.Ordinal)
                && movieName.All(c => char.IsLetterOrDigit(c) || c == '_'))
            {
                string local = Path.Combine(questExternalDir, "movies", movieName + ".mp4");
                return File.Exists(local) ? local : null;
            }
            var src = Layout.MovieSources.Find(m => m.Source == movieName);
            if (src == null || string.IsNullOrEmpty(src.VideoPath)) return null;
            string fullPath = Path.Combine(questExternalDir, src.VideoPath.Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(fullPath) ? fullPath : null;
        }

        public bool HasMovie(string movieName) =>
            MovieVideoPath(movieName) != null || MovieFrames(movieName).Length > 0;

        public float MovieFps(string movieName)
        {
            var src = Layout.MovieSources.Find(m => m.Source == movieName);
            return src != null && src.Fps > 0 ? src.Fps : 24f;
        }

        public Sprite GetSprite(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (sprites.TryGetValue(key, out var cached)) return cached;
            if (!entries.TryGetValue(key, out var entry)) return null;

            string fullPath = entry.External
                ? Path.Combine(questExternalDir, entry.Path.Replace('/', Path.DirectorySeparatorChar))
                : Path.Combine(projectRoot, entry.Path.Replace('/', Path.DirectorySeparatorChar));

            var sp = LoadSpriteFromFile(fullPath, ResolveBorder(key));
            sprites[key] = sp;
            return sp;
        }

        public Sprite LoadExternalMapSprite(string mapId)
        {
            string cacheKey = "__map_" + mapId;
            if (sprites.TryGetValue(cacheKey, out var cached)) return cached;
            string path = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "maps", mapId + ".png");
            var sp = LoadSpriteFromFile(path, Vector4.zero);
            sprites[cacheKey] = sp;
            return sp;
        }

        readonly Queue<string> castCache = new();

        public Sprite StoryBackdrop(string scene)
        {
            if (scene != "lostland" && scene != "secretforest") return null;
            if (!sprites.TryGetValue(scene, out var sp))
                sprites[scene] = sp = LoadSpriteFromFile(Path.Combine(questExternalDir, scene + ".png"), Vector4.zero);
            return sp;
        }

        public Sprite Portrait(int npc, int icon)
        {
            if (npc <= 0) return null;
            string key = $"npc{npc}_{icon}_0";
            if (!sprites.TryGetValue(key, out var sp))
            {
                sp = LoadSpriteFromFile(Path.Combine(questExternalDir, "portraits", key + ".png"), Vector4.zero);
                if (sp == null) return icon == 1 ? null : Portrait(npc, 1);
                sprites[key] = sp;
                castCache.Enqueue(key);
                // A full set of expression textures would exhaust GPU memory.
                if (castCache.Count > 8)
                {
                    var oldest = castCache.Dequeue();
                    var old = sprites[oldest];
                    sprites.Remove(oldest);
                    var texture = old.texture;
                    owned.Remove(old);
                    owned.Remove(texture);
                    Object.Destroy(old);
                    Object.Destroy(texture);
                }
            }
            return sp;
        }

        static Vector4 ResolveBorder(string key) => key switch
        {
            "tooltip" => new Vector4(18, 18, 18, 18),
            "menu" => new Vector4(0, 42, 0, 42),
            "menu_thumb" => new Vector4(6, 14, 6, 14),
            "map_phase_badge" => new Vector4(36, 16, 36, 16),
            "row_1" => new Vector4(16, 10, 16, 10),
            "row_2" => new Vector4(16, 10, 16, 10),
            "ui_npc_name" => new Vector4(28, 10, 28, 10),
            "ui_btn_blue_hex" => new Vector4(44, 14, 44, 14),
            _ => Vector4.zero
        };

        Sprite LoadSpriteFromFile(string path, Vector4 border)
        {
            if (!File.Exists(path)) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            if (!tex.LoadImage(File.ReadAllBytes(path), true))
            {
                Object.Destroy(tex);
                return null;
            }
            var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), Vector2.one * 0.5f,
                100f, 0, SpriteMeshType.FullRect, border);
            owned.Add(tex);
            owned.Add(sp);
            return sp;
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

        public static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        public Image PlaceSprite(Transform parent, string key, float dx = 0f, float dy = 0f, bool raycast = false, bool sliced = false)
        {
            var entry = Entry(key);
            if (entry == null) return null;
            var sp = GetSprite(key);
            if (sp == null) return null;
            var rt = Node(parent, key, entry.X + dx, entry.Y + dy, entry.W, entry.H);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sp;
            img.raycastTarget = raycast;
            if (sliced && sp.border != Vector4.zero) img.type = Image.Type.Sliced;
            return img;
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

        public Image PlaceDimmer(Transform parent, string name, Color color, bool blockRaycast = true)
        {
            var rt = Node(parent, name, 0, 0, StageWidth, StageHeight);
            Stretch(rt);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = blockRaycast;
            return img;
        }

        public Button BindClick(Image target, Action onClick, bool colorTint = true)
        {
            target.raycastTarget = true;
            var btn = target.gameObject.AddComponent<Button>();
            btn.targetGraphic = target;
            btn.transition = colorTint ? Selectable.Transition.ColorTint : Selectable.Transition.None;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(() => onClick?.Invoke());
            return btn;
        }

        public Button PlaceHitbox(Transform parent, string name, float x, float y, float w, float h, Action onClick)
        {
            var rt = Node(parent, name, x, y, w, h);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = Color.clear;
            return BindClick(img, onClick, false);
        }

        public static void BindHover(Component target, Action<bool> onHover)
        {
            if (target == null || onHover == null) return;
            var trigger = target.gameObject.GetComponent<EventTrigger>();
            if (trigger == null) trigger = target.gameObject.AddComponent<EventTrigger>();

            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => onHover(true));
            trigger.triggers.Add(enter);

            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => onHover(false));
            trigger.triggers.Add(exit);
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
            lbl.verticalOverflow = VerticalWrapMode.Truncate;
            lbl.text = text;
            if (outlineColor.HasValue)
            {
                var ol = lbl.gameObject.AddComponent<Outline>();
                ol.effectColor = outlineColor.Value;
                ol.effectDistance = new Vector2(1.6f, -1.6f);
            }
            return lbl;
        }

        public void RenderBitmapNumber(Transform parent, string digits, float centerX, float topY, float spacing = 0f)
        {
            var list = new List<QuestAssetEntry>(digits.Length);
            float totalW = 0f;
            for (int i = 0; i < digits.Length; i++)
            {
                var e = Entry("digit_" + digits[i]);
                if (e == null) continue;
                list.Add(e);
                totalW += e.W + (list.Count > 1 ? spacing : 0f);
            }
            float cursor = centerX - totalW * 0.5f;
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                PlaceSprite(parent, e.Key, cursor - e.X, topY - e.Y);
                cursor += e.W + spacing;
            }
        }

        public void RenderRegionRate(Transform parent, int percent, float dx, float dy)
        {
            percent = Math.Max(0, Math.Min(100, percent));
            if (percent == 100)
            {
                PlaceSprite(parent, "rate_3_1", dx, dy);
                PlaceSprite(parent, "rate_3_0", dx, dy);
            }
            else if (percent >= 10)
            {
                PlaceSprite(parent, "tens_" + (percent / 10), dx, dy);
                PlaceSprite(parent, "rate_2_" + (percent % 10), dx, dy);
            }
            else
            {
                PlaceSprite(parent, "rate_1_" + percent, dx, dy);
            }
        }

        public static Color Hex(int rgb, byte alpha = 255) =>
            new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, alpha);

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
