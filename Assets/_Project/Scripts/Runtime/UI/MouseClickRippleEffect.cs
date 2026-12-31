using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// High-contrast, snappy screen-space click feedback overlay for UI &amp; general clicks:
    ///   - Crisp glossy aqua-white ring with subtle cerulean contrast rim (reads clearly on white, yellow, and dark UI!)
    ///   - Staggered bright inner echo ring
    ///   - 6 crisp sparkling water/starlight droplets bursting radially outward and shrinking cleanly
    /// Suppressed automatically on frames where WorldPlayerController spawns WorldGroundMoveMarker.
    /// </summary>
    public sealed class MouseClickRippleEffect : MonoBehaviour
    {
        const int PoolCapacity = 64;
        const int RingTextureSize = 128;
        const int SparkTextureSize = 48;
        const int OverlaySortingOrder = 32000;

        static MouseClickRippleEffect instance;
        static int suppressedFrame = -1;

        enum SlotKind { Ring, Spark }

        struct RippleSlot
        {
            public Image Image;
            public RectTransform Rect;
            public bool Active;
            public float Elapsed;
            public float Delay;
            public float Duration;
            public float StartSize;
            public float EndSize;
            public Color BaseColor;
            public SlotKind Kind;
            public Vector2 Origin;
            public Vector2 VelocityDir;
            public float TravelStart;
            public float TravelEnd;
        }

        RectTransform canvasRect;
        Texture2D ringTexture, sparkTexture;
        Sprite ringSprite, sparkSprite;
        RippleSlot[] pool;
        int nextPoolIndex;
        bool pendingMouseDown;
        Vector3 pendingMousePos;
        int burstCounter;

        public static void SuppressFrame(int frameCount) => suppressedFrame = frameCount;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (instance != null) return;
            var go = new GameObject("MouseClickRippleOverlay");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MouseClickRippleEffect>();
        }

        void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
            DontDestroyOnLoad(gameObject);

            BuildOverlayCanvas();
            CreateProceduralSprites();
            BuildPool();
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
            if (ringSprite != null) Destroy(ringSprite);
            if (ringTexture != null) Destroy(ringTexture);
            if (sparkSprite != null) Destroy(sparkSprite);
            if (sparkTexture != null) Destroy(sparkTexture);
        }

        void Update()
        {
            if (Input.GetMouseButtonDown(0))
            {
                pendingMouseDown = true;
                pendingMousePos = Input.mousePosition;
            }

            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f || pool == null) return;

            for (int i = 0; i < pool.Length; i++)
            {
                if (!pool[i].Active) continue;

                ref var slot = ref pool[i];
                if (slot.Delay > 0f)
                {
                    slot.Delay -= dt;
                    if (slot.Delay > 0f) continue;
                    slot.Image.enabled = true;
                }

                slot.Elapsed += dt;
                float t = slot.Duration > 0.001f ? Mathf.Clamp01(slot.Elapsed / slot.Duration) : 1f;
                if (t >= 1f)
                {
                    slot.Active = false;
                    slot.Image.enabled = false;
                    continue;
                }

                float inv = 1f - t;
                float ease = 1f - inv * inv * inv;

                if (slot.Kind == SlotKind.Ring)
                {
                    float size = Mathf.Lerp(slot.StartSize, slot.EndSize, ease);
                    slot.Rect.sizeDelta = new Vector2(size, size);
                    float fadeIn = t < 0.09f ? (t / 0.09f) : 1f;
                    // Hold crisp visibility across the first half, then dissolve smoothly
                    float fadeOut = inv * inv;
                    Color c = slot.BaseColor;
                    c.a = slot.BaseColor.a * fadeIn * fadeOut;
                    slot.Image.color = c;
                }
                else
                {
                    // Snappy radial burst droplet shrinking smoothly to a pinpoint
                    float dist = Mathf.Lerp(slot.TravelStart, slot.TravelEnd, ease);
                    slot.Rect.anchoredPosition = slot.Origin + slot.VelocityDir * dist;
                    float size = Mathf.Lerp(slot.StartSize, slot.EndSize, t * t);
                    slot.Rect.sizeDelta = new Vector2(size, size);
                    Color c = slot.BaseColor;
                    c.a = slot.BaseColor.a * Mathf.Clamp01(inv * 1.4f);
                    slot.Image.color = c;
                }
            }
        }

        void LateUpdate()
        {
            if (!pendingMouseDown) return;
            pendingMouseDown = false;
            if (suppressedFrame == Time.frameCount) return;
            SpawnClickFeedback(pendingMousePos);
        }

        void SpawnClickFeedback(Vector3 screenPosition)
        {
            if (canvasRect == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPosition, null, out Vector2 localPos))
                return;

            // 1. Primary vivid crystal-blue shaded ring (high contrast on both bright & dark UI)
            EmitRing(localPos, Color.white, 20f, 88f, 0.34f, 0f);
            // 2. Crisp inner echo ring
            EmitRing(localPos, new Color(0.95f, 0.99f, 1.00f, 0.88f), 12f, 64f, 0.36f, 0.05f);

            // 3. 6 crisp luminous starlight droplets bursting radially outward
            float baseAngle = (++burstCounter * 23f) * Mathf.Deg2Rad;
            for (int k = 0; k < 6; k++)
            {
                float ang = baseAngle + k * (Mathf.PI * 2f / 6f) + ((k & 1) == 0 ? 0.09f : -0.07f);
                Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                bool big = (k & 1) == 0;
                Color tint = big
                    ? new Color(1.00f, 1.00f, 1.00f, 1.00f)
                    : new Color(0.84f, 0.97f, 1.00f, 0.96f);
                EmitSpark(localPos, dir, tint, big ? 16f : 12f, 2.5f, 8f, big ? 54f : 42f, big ? 0.30f : 0.25f);
            }
        }

        void EmitRing(Vector2 localPos, Color color, float startSize, float endSize, float duration, float delay)
        {
            if (pool == null || ringSprite == null) return;
            int idx = AcquireSlotIndex();
            ref var slot = ref pool[idx];
            slot.Active = true;
            slot.Elapsed = 0f;
            slot.Delay = delay;
            slot.Duration = duration;
            slot.StartSize = startSize;
            slot.EndSize = endSize;
            slot.BaseColor = color;
            slot.Kind = SlotKind.Ring;
            slot.Origin = localPos;
            slot.Rect.anchoredPosition = localPos;
            slot.Rect.sizeDelta = new Vector2(startSize, startSize);
            slot.Rect.localRotation = Quaternion.identity;
            slot.Image.sprite = ringSprite;
            Color init = color;
            init.a = 0f;
            slot.Image.color = init;
            slot.Image.enabled = delay <= 0f;
        }

        void EmitSpark(Vector2 origin, Vector2 dir, Color color, float startSize, float endSize,
            float travelStart, float travelEnd, float duration)
        {
            if (pool == null || sparkSprite == null) return;
            int idx = AcquireSlotIndex();
            ref var slot = ref pool[idx];
            slot.Active = true;
            slot.Elapsed = 0f;
            slot.Delay = 0f;
            slot.Duration = duration;
            slot.StartSize = startSize;
            slot.EndSize = endSize;
            slot.BaseColor = color;
            slot.Kind = SlotKind.Spark;
            slot.Origin = origin;
            slot.VelocityDir = dir;
            slot.TravelStart = travelStart;
            slot.TravelEnd = travelEnd;
            slot.Rect.anchoredPosition = origin + dir * travelStart;
            slot.Rect.sizeDelta = new Vector2(startSize, startSize);
            slot.Rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
            slot.Image.sprite = sparkSprite;
            slot.Image.color = color;
            slot.Image.enabled = true;
        }

        int AcquireSlotIndex()
        {
            for (int i = 0; i < pool.Length; i++)
            {
                int idx = (nextPoolIndex + i) % pool.Length;
                if (!pool[idx].Active)
                {
                    nextPoolIndex = (idx + 1) % pool.Length;
                    return idx;
                }
            }
            int fallback = nextPoolIndex;
            nextPoolIndex = (nextPoolIndex + 1) % pool.Length;
            return fallback;
        }

        void BuildOverlayCanvas()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = OverlaySortingOrder;
            canvas.pixelPerfect = false;

            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            canvasRect = GetComponent<RectTransform>();
        }

        void BuildPool()
        {
            pool = new RippleSlot[PoolCapacity];
            for (int i = 0; i < PoolCapacity; i++)
            {
                var item = new GameObject($"Ripple_{i:D2}", typeof(RectTransform), typeof(Image));
                item.transform.SetParent(transform, false);

                var rect = item.GetComponent<RectTransform>();
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);

                var img = item.GetComponent<Image>();
                img.raycastTarget = false;
                img.preserveAspect = true;
                img.enabled = false;

                pool[i] = new RippleSlot { Image = img, Rect = rect, Active = false };
            }
        }

        void CreateProceduralSprites()
        {
            ringTexture = GenerateContrastRingTexture(RingTextureSize);
            ringSprite = Sprite.Create(ringTexture, new Rect(0, 0, RingTextureSize, RingTextureSize), Vector2.one * 0.5f, 100f);

            sparkTexture = GenerateSparkDropletTexture(SparkTextureSize);
            sparkSprite = Sprite.Create(sparkTexture, new Rect(0, 0, SparkTextureSize, SparkTextureSize), Vector2.one * 0.5f, 100f);
        }

        /// <summary>
        /// High-contrast shaded crystal-blue ring: bright white-aqua crest hugged by a vivid sky-blue
        /// body and crisp deep cerulean outer edge so it pops cleanly on light AND dark surfaces.
        /// </summary>
        static Texture2D GenerateContrastRingTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[size * size];
            float half = (size - 1) * 0.5f;

            Color deepRim = new Color(0.04f, 0.34f, 0.68f, 1f);
            Color vividAqua = new Color(0.20f, 0.78f, 1.00f, 1f);
            Color brightCrest = new Color(0.95f, 0.99f, 1.00f, 1f);

            for (int y = 0; y < size; y++)
            {
                float dy = (y - half) / half;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float d = Mathf.Abs(r - 0.78f);

                    if (d > 0.22f)
                    {
                        px[row + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    // Crisp inner highlight crest (width 0.045), rich sky-blue body (0.11), deep contrast rim (0.17)
                    float crest = Mathf.Clamp01(1f - d / 0.048f);
                    float body = Mathf.Clamp01(1f - d / 0.115f);
                    float rim = Mathf.Clamp01(1f - d / 0.185f);
                    float alpha = Mathf.SmoothStep(0f, 1f, rim) * 0.96f;

                    Color col = Color.Lerp(deepRim, vividAqua, Mathf.SmoothStep(0f, 1f, body));
                    col = Color.Lerp(col, brightCrest, crest * crest);
                    col.a = alpha;
                    px[row + x] = (Color32)col;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>
        /// Crisp luminous crystal-star droplet with bright white core and cerulean contrast edge.
        /// </summary>
        static Texture2D GenerateSparkDropletTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[size * size];
            float half = (size - 1) * 0.5f;

            Color edgeCol = new Color(0.08f, 0.45f, 0.85f, 1f);
            Color midCol = new Color(0.45f, 0.88f, 1.00f, 1f);

            for (int y = 0; y < size; y++)
            {
                float dy = (y - half) / half;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    // Sleek stretched teardrop/diamond spark pointing along +X
                    float rx = dx * 0.85f;
                    float ry = dy * 1.25f;
                    float dist = Mathf.Sqrt(rx * rx + ry * ry);
                    if (dist >= 0.92f)
                    {
                        px[row + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }
                    float alpha = Mathf.SmoothStep(0.92f, 0.45f, dist);
                    float core = Mathf.Clamp01(1f - dist / 0.52f);
                    Color col = Color.Lerp(edgeCol, midCol, Mathf.Clamp01(1f - dist / 0.85f));
                    col = Color.Lerp(col, Color.white, core * core);
                    col.a = alpha;
                    px[row + x] = (Color32)col;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }
    }
}
