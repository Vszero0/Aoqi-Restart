using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Global screen-space water-ripple click feedback overlay.
    /// Auto-bootstraps across all scenes with zero scene modifications and zero raycast blocking.
    /// </summary>
    public sealed class MouseClickRippleEffect : MonoBehaviour
    {
        const int PoolCapacity = 24;
        const int RingTextureSize = 128;
        const int GlowTextureSize = 64;
        const int OverlaySortingOrder = 32000;

        static MouseClickRippleEffect instance;

        [Header("Primary Ring")]
        [SerializeField] Color primaryColor = new Color(0.44f, 0.91f, 1.00f, 0.90f);
        [SerializeField] float primaryStartSize = 18f;
        [SerializeField] float primaryEndSize = 108f;
        [SerializeField] float primaryDuration = 0.46f;

        [Header("Secondary Ring")]
        [SerializeField] Color secondaryColor = new Color(0.92f, 0.98f, 1.00f, 0.72f);
        [SerializeField] float secondaryStartSize = 12f;
        [SerializeField] float secondaryEndSize = 86f;
        [SerializeField] float secondaryDuration = 0.54f;
        [SerializeField] float secondaryDelay = 0.075f;

        [Header("Center Droplet Flash")]
        [SerializeField] Color dropletColor = new Color(0.84f, 0.97f, 1.00f, 0.62f);
        [SerializeField] float dropletStartSize = 12f;
        [SerializeField] float dropletEndSize = 42f;
        [SerializeField] float dropletDuration = 0.18f;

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
            public bool IsDroplet;
        }

        RectTransform canvasRect;
        Texture2D ringTexture;
        Sprite ringSprite;
        Texture2D glowTexture;
        Sprite glowSprite;
        RippleSlot[] pool;
        int nextPoolIndex;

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
            if (instance == this)
                instance = null;

            if (ringSprite != null) Destroy(ringSprite);
            if (ringTexture != null) Destroy(ringTexture);
            if (glowSprite != null) Destroy(glowSprite);
            if (glowTexture != null) Destroy(glowTexture);
        }

        void Update()
        {
            if (Input.GetMouseButtonDown(0))
                SpawnClickRipple(Input.mousePosition);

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

                // EaseOutCubic for natural water-ripple deceleration
                float inv = 1f - t;
                float ease = 1f - inv * inv * inv;
                float size = Mathf.Lerp(slot.StartSize, slot.EndSize, ease);
                slot.Rect.sizeDelta = new Vector2(size, size);

                // Smooth fade-out (slight initial pop-in on rings, rapid fade on center droplet)
                float alpha;
                if (slot.IsDroplet)
                {
                    alpha = slot.BaseColor.a * inv * inv;
                }
                else
                {
                    float fadeIn = t < 0.12f ? (t / 0.12f) : 1f;
                    float fadeOut = inv * inv;
                    alpha = slot.BaseColor.a * fadeIn * fadeOut;
                }

                Color c = slot.BaseColor;
                c.a = alpha;
                slot.Image.color = c;
            }
        }

        void SpawnClickRipple(Vector3 screenPosition)
        {
            if (canvasRect == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPosition, null, out Vector2 localPos))
                return;

            // 1. Center water droplet flash
            Emit(localPos, glowSprite, dropletColor, dropletStartSize, dropletEndSize, dropletDuration, 0f, isDroplet: true);
            // 2. Primary expanding ring
            Emit(localPos, ringSprite, primaryColor, primaryStartSize, primaryEndSize, primaryDuration, 0f, isDroplet: false);
            // 3. Secondary staggered trailing ring
            Emit(localPos, ringSprite, secondaryColor, secondaryStartSize, secondaryEndSize, secondaryDuration, secondaryDelay, isDroplet: false);
        }

        void Emit(Vector2 localPos, Sprite sprite, Color color, float startSize, float endSize, float duration, float delay, bool isDroplet)
        {
            if (pool == null || sprite == null) return;

            int index = AcquireSlotIndex();
            ref var slot = ref pool[index];
            slot.Active = true;
            slot.Elapsed = 0f;
            slot.Delay = delay;
            slot.Duration = duration;
            slot.StartSize = startSize;
            slot.EndSize = endSize;
            slot.BaseColor = color;
            slot.IsDroplet = isDroplet;

            slot.Rect.anchoredPosition = localPos;
            slot.Rect.sizeDelta = new Vector2(startSize, startSize);
            slot.Image.sprite = sprite;

            Color initial = color;
            initial.a = isDroplet ? color.a : 0f;
            slot.Image.color = initial;
            slot.Image.enabled = delay <= 0f;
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
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);

                var img = item.GetComponent<Image>();
                img.raycastTarget = false;
                img.preserveAspect = true;
                img.enabled = false;

                pool[i] = new RippleSlot
                {
                    Image = img,
                    Rect = rect,
                    Active = false
                };
            }
        }

        void CreateProceduralSprites()
        {
            ringTexture = GenerateRingTexture(RingTextureSize);
            ringSprite = Sprite.Create(
                ringTexture,
                new Rect(0, 0, RingTextureSize, RingTextureSize),
                new Vector2(0.5f, 0.5f),
                100f);

            glowTexture = GenerateGlowTexture(GlowTextureSize);
            glowSprite = Sprite.Create(
                glowTexture,
                new Rect(0, 0, GlowTextureSize, GlowTextureSize),
                new Vector2(0.5f, 0.5f),
                100f);
        }

        static Texture2D GenerateRingTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            const float ringRadius = 0.80f;
            const float outerWidth = 0.10f;
            const float innerTail = 0.26f;

            for (int y = 0; y < size; y++)
            {
                float dy = (y - half) / half;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);

                    float alpha;
                    if (dist >= ringRadius)
                    {
                        // Crisp anti-aliased outer edge of the wave crest
                        float d = (dist - ringRadius) / outerWidth;
                        alpha = d >= 1f ? 0f : Mathf.SmoothStep(1f, 0f, d);
                    }
                    else
                    {
                        // Softer trailing inner gradient like a real water wave
                        float d = (ringRadius - dist) / innerTail;
                        alpha = d >= 1f ? 0f : Mathf.Pow(1f - d, 2.2f);
                    }

                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255);
                    pixels[row + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        static Texture2D GenerateGlowTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                float dy = (y - half) / half;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = dist >= 1f ? 0f : Mathf.Pow(1f - dist, 2.4f);
                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255);
                    pixels[row + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }
    }
}
