using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Collection;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.World;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public sealed class QiqiAssistantController : MonoBehaviour
    {
        sealed class AnimClip
        {
            public float Fps;
            public Sprite[] Frames;
        }

        [Header("References")]
        [SerializeField] Image qiqiImage;
        [SerializeField] Button qiqiButton;
        [SerializeField] GameObject bubbleRoot;
        [SerializeField] TMP_Text bubbleText;
        [SerializeField] Button bubbleDismissButton;
        [SerializeField] WorldMapController worldMapController;

        readonly Dictionary<string, AnimClip> clips = new();
        readonly List<UnityEngine.Object> ownedAssets = new();

        string currentClipName = "idle";
        bool loopCurrent = true;
        float animTimer;
        int currentFrameIdx;

        float bubbleHideTimer;
        float nextIdleChatterTimer = 16f;
        float bounceTimer;
        Vector2 baseAnchoredPos;
        int clickLineIndex;

        static readonly Dictionary<string, string> MapGreetings = new()
        {
            { "aoqi_square",       "欢迎来到奥奇广场！点底栏中央【地图】就能畅游七大主城哦～" },
            { "commercial_street", "这里是商业街！以后道具商店和装扮工坊都会开在这里呢！" },
            { "stargod_hall",      "哇，星神馆！以后花金币猎星、唤醒强力星神就在这里啦！" },
            { "pet_hospital",      "精灵医院到啦～以后精灵受伤或进化都可以来这里找医护哦！" },
            { "ares_hall",         "好霸气的战神圣殿！等战斗系统接好就能在这里挑战五王啦！" },
            { "summon_sanctuary",  "这里是神秘的召唤圣地，先四处逛逛熟悉一下地形吧！" },
            { "starlight_avenue",  "星光大道好闪亮呀！听说这里是通往星神馆的必经之路～" },
        };

        static readonly string[] ClickLines =
        {
            "【奥奇城学业】去奥奇广场找叮叮接首条主线，或去奥奇学院战术教室研习九宫格阵型吧！",
            "【户外实践】去清涧森林探索捕捉野怪，把主宠和小土猪练到 20 级迎接首次进化吧！",
            "小提示：在主城随时按 ESC 键，可以保存进度或返回登录切换存档哦！",
            "点底栏正中间的【地图】球，可以在主城和已开放外域之间一键穿梭～",
            "精灵医院的魔术之泉永久免费回血，背包里的一键回血会消耗金币哦！",
            "点击地面或者用方向键 / WASD，就可以控制小奥奇在地图里自由走动啦！"
        };

        internal Func<string> PrologueHintProvider;

        static readonly string[] ReactionClips = { "happy", "wink" };

        public void Configure(
            Image img,
            Button btn,
            GameObject bubble,
            TMP_Text bText,
            Button bDismiss,
            WorldMapController mapCtrl)
        {
            qiqiImage = img;
            qiqiButton = btn;
            bubbleRoot = bubble;
            bubbleText = bText;
            bubbleDismissButton = bDismiss;
            worldMapController = mapCtrl;
        }

        void Start()
        {
            if (qiqiImage != null)
                baseAnchoredPos = qiqiImage.rectTransform.anchoredPosition;

            LoadQiqiAtlas();

            if (qiqiButton != null)
                qiqiButton.onClick.AddListener(OnQiqiClicked);
            if (bubbleDismissButton != null)
                bubbleDismissButton.onClick.AddListener(HideBubble);

            if (bubbleRoot != null)
                bubbleRoot.SetActive(false);

            SetupAssistantNameLabel();

            if (worldMapController != null)
            {
                worldMapController.OnMapChanged += OnMapChanged;
                if (worldMapController.CurrentMap != null)
                    OnMapChanged(worldMapController.CurrentMap);
            }
            else
            {
                Say(ClickLines[0], "happy", 5.5f);
            }
        }

        void OnDestroy()
        {
            if (worldMapController != null)
                worldMapController.OnMapChanged -= OnMapChanged;

            for (int i = ownedAssets.Count - 1; i >= 0; i--)
                if (ownedAssets[i] != null) Destroy(ownedAssets[i]);
            ownedAssets.Clear();
            clips.Clear();
        }

        void LoadQiqiAtlas()
        {
            string baseDir = GameFlowManager.ResolveExternalBasePackDir();
            string jsonPath = Path.Combine(baseDir, "ui", "qiqi", "qiqi_anim_atlas.json");
            if (!File.Exists(jsonPath)) return;

            try
            {
                var meta = JObject.Parse(File.ReadAllText(jsonPath));
                string imgName = meta.Value<string>("image");
                string pngPath = Path.Combine(Path.GetDirectoryName(jsonPath) ?? "", imgName ?? "qiqi_anim_atlas.png");
                if (!File.Exists(pngPath)) return;

                byte[] bytes = File.ReadAllBytes(pngPath);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(bytes, true))
                {
                    Destroy(tex);
                    return;
                }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                ownedAssets.Add(tex);

                int cellW = meta.Value<int>("cellWidth");
                int cellH = meta.Value<int>("cellHeight");
                int cols = meta.Value<int>("cols");
                int total = meta.Value<int>("totalFrames");

                var allSprites = new Sprite[total];
                for (int i = 0; i < total; i++)
                {
                    int col = i % cols;
                    int row = i / cols;
                    // Unity Texture2D Y=0 is bottom, PNG row 0 is top
                    int px = col * cellW;
                    int py = tex.height - (row + 1) * cellH;
                    var sp = Sprite.Create(tex, new Rect(px, py, cellW, cellH), new Vector2(0.5f, 0f), 100f);
                    ownedAssets.Add(sp);
                    allSprites[i] = sp;
                }

                var clipsObj = (JObject)meta["clips"];
                foreach (var prop in clipsObj.Properties())
                {
                    var c = (JObject)prop.Value;
                    int start = c.Value<int>("start");
                    int count = c.Value<int>("count");
                    float fps = Mathf.Max(1f, c.Value<float>("fps"));
                    var frames = new Sprite[count];
                    for (int k = 0; k < count && start + k < total; k++)
                        frames[k] = allSprites[start + k];
                    clips[prop.Name] = new AnimClip { Fps = fps, Frames = frames };
                }

                PlayClip("idle", true);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[QiqiAssistant] Failed to load animated atlas: {e.Message}");
            }
        }

        void OnMapChanged(WorldMapDef map)
        {
            if (map == null) return;
            // Maps with an official SceneNameBroadcast banner announce themselves without Qiqi popup clutter.
            string broadcastMeta = Path.Combine(
                GameFlowManager.ResolveExternalBasePackDir(),
                "ui", "scene_name_movies", map.Id + ".json");
            if (File.Exists(broadcastMeta))
            {
                HideBubble();
                return;
            }
            string line = MapGreetings.TryGetValue(map.Id, out var msg)
                ? msg
                : $"我们来到【{map.Name}】啦，快四处探索一下吧！";
            Say(line, "happy", 5.5f);
        }

        void OnQiqiClicked()
        {
            string prologueHint = PrologueHintProvider?.Invoke();
            if (!string.IsNullOrEmpty(prologueHint))
            {
                Say(prologueHint, "wink", 7.0f);
                return;
            }
            string line = ClickLines[clickLineIndex % ClickLines.Length];
            string clip = ReactionClips[clickLineIndex % ReactionClips.Length];
            if (line.Contains("眼镜")) clip = "glasses";
            clickLineIndex++;
            Say(line, clip, 6.0f);
        }

        // Replaces the legacy official VIP slot with a static Qiqi name label (official sign plate + baked text).
        // Purely decorative: no Button / hover / click, Qiqi herself stays the only interactive target.
        void SetupAssistantNameLabel()
        {
            if (qiqiButton == null) return;
            var parent = qiqiButton.transform.parent as RectTransform;
            if (parent == null) return;

            Transform legacyVip = parent.Find("CB_btn_vip");
            if (legacyVip != null)
            {
                legacyVip.gameObject.SetActive(false);
                Destroy(legacyVip.gameObject);
            }

            if (parent.Find("QiqiNameLabel") != null) return;

            // Fixed under Qiqi: centered on her 188px slot, sitting on the dock strip below her body.
            var labelRt = CollectionAssetStore.Node(parent, "QiqiNameLabel", 19f, 1073f, 146f, 42f);
            labelRt.SetSiblingIndex(qiqiButton.transform.GetSiblingIndex() + 1);

            var img = labelRt.gameObject.AddComponent<Image>();
            img.sprite = LoadHudSprite("ui/world_hud/qiqi_nameplate.png");
            img.preserveAspect = true;
            img.raycastTarget = false;
            if (img.sprite == null)
            {
                var fallback = CollectionAssetStore.Node(labelRt, "Label", 0f, 0f, 146f, 42f);
                fallback.anchorMin = Vector2.zero;
                fallback.anchorMax = Vector2.one;
                fallback.offsetMin = Vector2.zero;
                fallback.offsetMax = Vector2.zero;
                var label = fallback.gameObject.AddComponent<TextMeshProUGUI>();
                label.font = bubbleText != null ? bubbleText.font : null;
                label.text = "奇奇助手";
                label.fontSize = 22;
                label.alignment = TextAlignmentOptions.Center;
                label.color = new Color(1f, 1f, 1f, 1f);
                label.outlineWidth = 0.25f;
                label.outlineColor = new Color32(10, 42, 102, 255);
                label.raycastTarget = false;
            }
        }

        Sprite LoadHudSprite(string relativePath)
        {
            string path = Path.Combine(
                GameFlowManager.ResolveExternalBasePackDir(),
                relativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path)) return null;
            try
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(File.ReadAllBytes(path), true))
                {
                    Destroy(tex);
                    return null;
                }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                ownedAssets.Add(tex);
                var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height),
                    new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                ownedAssets.Add(sp);
                return sp;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[QiqiAssistant] Failed to load '{path}': {e.Message}");
                return null;
            }
        }

        public void Say(string message, string clipName = "happy", float duration = 5.5f)
        {
            if (bubbleText != null) bubbleText.text = $"<color=#FFD966>奇奇：</color>{message}";
            if (bubbleRoot != null) bubbleRoot.SetActive(true);
            bubbleHideTimer = duration;
            bounceTimer = 0.35f;
            nextIdleChatterTimer = UnityEngine.Random.Range(18f, 28f);

            if (clips.ContainsKey(clipName))
                PlayClip(clipName, false);
        }

        void HideBubble()
        {
            if (bubbleRoot != null) bubbleRoot.SetActive(false);
            bubbleHideTimer = 0f;
        }

        void PlayClip(string clipName, bool loop)
        {
            if (!clips.ContainsKey(clipName)) return;
            currentClipName = clipName;
            loopCurrent = loop;
            animTimer = 0f;
            currentFrameIdx = 0;
            ApplyFrame();
        }

        void Update()
        {
            float dt = Time.deltaTime;

            // Advance sprite animation
            if (clips.TryGetValue(currentClipName, out var clip) && clip.Frames != null && clip.Frames.Length > 0)
            {
                animTimer += dt;
                float frameDur = 1f / clip.Fps;
                while (animTimer >= frameDur)
                {
                    animTimer -= frameDur;
                    currentFrameIdx++;
                    if (currentFrameIdx >= clip.Frames.Length)
                    {
                        if (loopCurrent)
                        {
                            currentFrameIdx = 0;
                        }
                        else
                        {
                            PlayClip("idle", true);
                            break;
                        }
                    }
                    ApplyFrame();
                }
            }

            // Gentle floating bob + click bounce
            if (qiqiImage != null)
            {
                float floatY = Mathf.Sin(Time.time * 3.0f) * 4.5f;
                float bounceY = 0f;
                if (bounceTimer > 0f)
                {
                    bounceTimer = Mathf.Max(0f, bounceTimer - dt);
                    float t = bounceTimer / 0.35f;
                    bounceY = Mathf.Sin(t * Mathf.PI) * 14f;
                }
                qiqiImage.rectTransform.anchoredPosition = baseAnchoredPos + new Vector2(0f, floatY + bounceY);
            }

            // Auto-hide speech bubble
            if (bubbleHideTimer > 0f)
            {
                bubbleHideTimer -= dt;
                if (bubbleHideTimer <= 0f)
                    HideBubble();
            }

            // Occasional cute idle animation fidget
            if (currentClipName == "idle" && (bubbleRoot == null || !bubbleRoot.activeSelf))
            {
                nextIdleChatterTimer -= dt;
                if (nextIdleChatterTimer <= 0f)
                {
                    nextIdleChatterTimer = UnityEngine.Random.Range(16f, 26f);
                    string pick = ReactionClips[UnityEngine.Random.Range(0, ReactionClips.Length)];
                    PlayClip(pick, false);
                }
            }
        }

        void ApplyFrame()
        {
            if (qiqiImage == null) return;
            if (clips.TryGetValue(currentClipName, out var clip) && currentFrameIdx < clip.Frames.Length)
                qiqiImage.sprite = clip.Frames[currentFrameIdx];
        }
    }
}
