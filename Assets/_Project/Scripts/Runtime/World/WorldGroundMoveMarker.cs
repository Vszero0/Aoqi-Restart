using Aoqi.Data;
using UnityEngine;

namespace Aoqi.Runtime.World
{
    /// <summary>
    /// High-semantics world-space destination indicator shown when clicking a walkable/flyable spot:
    ///   1. Official Aoqi Flash `mmo.play_res_scene.ClickedSymbol` (2x MSAA 15-frame golden double-arc ground ripple)
    ///      backed by a subtle contrast shadow pad so it reads cleanly even on pale yellow/white floors.
    ///   2. Crisp faceted downward-pointing destination pin with dark outline that drops in with elastic
    ///      bounce on click, gently bobs over the exact foot target while walking, and dismisses cleanly on arrival.
    /// </summary>
    public sealed class WorldGroundMoveMarker : MonoBehaviour
    {
        const int TexSize = 128;
        const float FadeDuration = 0.16f;
        const float DropDuration = 0.22f;
        const int OfficialCycleFrames = 15; // play_res_scene ClickedSymbol has two identical 15f cycles (0..14)

        PaperdollAssetStore store;
        PaperdollAssetStore.Strip clickedStrip;

        Texture2D walkPinTex, flyPinTex, anchorPadTex;
        Sprite walkPinSprite, flyPinSprite, anchorPadSprite;

        SpriteRenderer padSr, rippleSr, pinSr;

        bool active;
        bool fadingOut;
        bool flyMode;
        float elapsed;
        float fadeElapsed;

        public void Initialize(PaperdollAssetStore assetStore)
        {
            store = assetStore;
            if (store != null)
                clickedStrip = store.Frames("ui/world/clicked_symbol");
        }

        void Awake()
        {
            BuildSprites();
            BuildRenderers();
            SetRenderersEnabled(false);
        }

        void OnDestroy()
        {
            if (walkPinSprite) Destroy(walkPinSprite);
            if (flyPinSprite) Destroy(flyPinSprite);
            if (anchorPadSprite) Destroy(anchorPadSprite);
            if (walkPinTex) Destroy(walkPinTex);
            if (flyPinTex) Destroy(flyPinTex);
            if (anchorPadTex) Destroy(anchorPadTex);
        }

        public void ShowTarget(Vector2 groundWorldPos, bool isFlying)
        {
            if (clickedStrip == null && store != null)
                clickedStrip = store.Frames("ui/world/clicked_symbol");

            active = true;
            fadingOut = false;
            flyMode = isFlying;
            elapsed = 0f;
            fadeElapsed = 0f;

            transform.position = new Vector3(groundWorldPos.x, groundWorldPos.y, 0f);
            pinSr.sprite = flyMode ? flyPinSprite : walkPinSprite;

            // Ground ripple & pad sit cleanly on the floor below feet; pin floats at the target's Y-depth
            padSr.sortingOrder = WorldDepthSort.GroundMarkerOrder;
            rippleSr.sortingOrder = WorldDepthSort.GroundMarkerOrder + 1;
            pinSr.sortingOrder = WorldDepthSort.EntityBaseOrder(groundWorldPos.y) + WorldDepthSort.MoodOffset + 4;

            SetRenderersEnabled(true);
            ApplyFrame();
        }

        public void Dismiss(bool immediate = false)
        {
            if (!active) return;
            if (immediate)
            {
                active = false;
                fadingOut = false;
                SetRenderersEnabled(false);
                return;
            }
            if (!fadingOut)
            {
                fadingOut = true;
                fadeElapsed = 0f;
            }
        }

        void Update()
        {
            if (!active) return;
            float dt = Time.deltaTime;
            elapsed += dt;
            if (fadingOut)
            {
                fadeElapsed += dt;
                if (fadeElapsed >= FadeDuration)
                {
                    active = false;
                    fadingOut = false;
                    SetRenderersEnabled(false);
                    return;
                }
            }
            ApplyFrame();
        }

        void ApplyFrame()
        {
            float fade = fadingOut ? Mathf.Clamp01(1f - fadeElapsed / FadeDuration) : 1f;
            float fadeEase = fade * fade;

            // 1. Ground anchor pad (subtle contrast ring & shadow directly at target foot point)
            float padBreath = 1f + 0.06f * Mathf.Sin(elapsed * 6.0f);
            padSr.transform.localPosition = Vector3.zero;
            padSr.transform.localScale = new Vector3(0.76f * padBreath * Mathf.Lerp(0.6f, 1f, fade), 0.38f * padBreath * Mathf.Lerp(0.6f, 1f, fade), 1f);
            padSr.color = flyMode
                ? new Color(0.55f, 0.90f, 1.00f, 0.86f * fadeEase)
                : new Color(1.00f, 0.92f, 0.68f, 0.88f * fadeEase);

            // 2. Official Flash `mmo.play_res_scene.ClickedSymbol` 15-frame golden double-arc ripple
            // Plays one crisp cycle immediately on click, then softly pulses again every 0.85s while walking!
            if (clickedStrip != null && clickedStrip.Frames != null && clickedStrip.Frames.Length > 0)
            {
                float cyclePeriod = 0.85f;
                float cycleTime = elapsed % cyclePeriod;
                int maxFrames = Mathf.Min(OfficialCycleFrames - 1, clickedStrip.Frames.Length); // exclude blank trailing frame 14
                int frameIdx = Mathf.FloorToInt(cycleTime * 22f);
                if (frameIdx < maxFrames)
                {
                    rippleSr.enabled = true;
                    rippleSr.sprite = clickedStrip.Frames[frameIdx];
                    // ClickedSymbol is 2x MSAA (98x41); scale 1.15f makes it crisp & unmistakable on 1920x1120
                    rippleSr.transform.localPosition = Vector3.zero;
                    rippleSr.transform.localScale = new Vector3(1.15f, 1.15f, 1f);
                    float repeatDim = elapsed < cyclePeriod ? 1.0f : 0.72f;
                    rippleSr.color = flyMode
                        ? new Color(0.62f, 0.94f, 1.00f, repeatDim * fadeEase)
                        : new Color(1.00f, 1.00f, 1.00f, repeatDim * fadeEase);
                }
                else
                {
                    rippleSr.enabled = false;
                }
            }
            else
            {
                rippleSr.enabled = false;
            }

            // 3. Faceted downward-pointing destination pin with snappy elastic drop-in & gentle idle bob
            float yOffset;
            float scaleX = 0.44f;
            float scaleY = 0.44f;
            if (elapsed < DropDuration)
            {
                float t = elapsed / DropDuration;
                // Smooth elastic drop from +0.72 down to +0.16 with subtle squash on landing
                float inv = 1f - t;
                float dropCurve = 1f - inv * inv * inv;
                yOffset = Mathf.Lerp(0.76f, 0.16f, dropCurve);
                if (t > 0.72f)
                {
                    float s = Mathf.Sin((t - 0.72f) / 0.28f * Mathf.PI);
                    scaleX *= 1f + 0.12f * s;
                    scaleY *= 1f - 0.10f * s;
                }
            }
            else
            {
                // Gentle vertical bob pointing directly at the foot target
                float bob = Mathf.Abs(Mathf.Sin((elapsed - DropDuration) * 4.2f));
                yOffset = 0.16f + 0.18f * bob;
            }

            if (fadingOut)
            {
                yOffset += (1f - fade) * 0.26f;
                float s = Mathf.Lerp(0.55f, 1f, fade);
                scaleX *= s;
                scaleY *= s;
            }

            pinSr.transform.localPosition = new Vector3(0f, yOffset, 0f);
            pinSr.transform.localScale = new Vector3(scaleX, scaleY, 1f);
            pinSr.color = new Color(1f, 1f, 1f, Mathf.Clamp01(elapsed / 0.06f) * fadeEase);
        }

        void SetRenderersEnabled(bool enabled)
        {
            if (padSr) padSr.enabled = enabled;
            if (rippleSr) rippleSr.enabled = enabled;
            if (pinSr) pinSr.enabled = enabled;
        }

        void BuildRenderers()
        {
            padSr = CreateSr("AnchorPad", anchorPadSprite, WorldDepthSort.GroundMarkerOrder);
            rippleSr = CreateSr("OfficialClickedRipple", null, WorldDepthSort.GroundMarkerOrder + 1);
            pinSr = CreateSr("DestinationPin", walkPinSprite, WorldDepthSort.GroundMarkerOrder + 2);
        }

        SpriteRenderer CreateSr(string objName, Sprite sprite, int order)
        {
            var sr = new GameObject(objName).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(transform, false);
            sr.sprite = sprite;
            sr.sortingOrder = order;
            return sr;
        }

        void BuildSprites()
        {
            walkPinTex = GenerateFacetedPinTexture(TexSize, isFly: false);
            // Pivot at exact bottom tip of arrow (0.5, 0.08) so localPosition.y is exact gap above target foot point!
            walkPinSprite = Sprite.Create(walkPinTex, new Rect(0, 0, TexSize, TexSize), new Vector2(0.5f, 0.08f), 100f);

            flyPinTex = GenerateFacetedPinTexture(TexSize, isFly: true);
            flyPinSprite = Sprite.Create(flyPinTex, new Rect(0, 0, TexSize, TexSize), new Vector2(0.5f, 0.08f), 100f);

            anchorPadTex = GenerateAnchorPadTexture(TexSize);
            anchorPadSprite = Sprite.Create(anchorPadTex, new Rect(0, 0, TexSize, TexSize), Vector2.one * 0.5f, 100f);
        }

        /// <summary>
        /// Renders a crisp faceted RPG waypoint arrow pointing straight down:
        /// dark outer outline (for high contrast on any light/dark floor) + 2-tone lit crystal facets + bright top rim.
        /// </summary>
        static Texture2D GenerateFacetedPinTexture(int size, bool isFly)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[size * size];

            Color outlineCol = isFly ? new Color(0.05f, 0.22f, 0.46f, 1f) : new Color(0.42f, 0.16f, 0.03f, 1f);
            Color leftFacet = isFly ? new Color(0.68f, 0.96f, 1.00f, 1f) : new Color(1.00f, 0.95f, 0.58f, 1f);
            Color rightFacet = isFly ? new Color(0.18f, 0.72f, 1.00f, 1f) : new Color(1.00f, 0.66f, 0.12f, 1f);
            Color topRim = isFly ? new Color(0.94f, 0.99f, 1.00f, 1f) : new Color(1.00f, 0.99f, 0.86f, 1f);

            // Downward chevron-arrow polygon in normalized coords [-1..1]:
            // Bottom tip: (0, -0.84)
            // Left shoulder: (-0.64, 0.10), Left notch: (-0.28, 0.10), Left top: (-0.28, 0.72)
            // Right top: (0.28, 0.72), Right notch: (0.28, 0.10), Right shoulder: (0.64, 0.10)
            // Plus a subtle concave V-notch at the very top (0, 0.54) for sleek RPG arrow elegance!
            Vector2[] poly =
            {
                new Vector2(0.00f, -0.84f),
                new Vector2(0.64f,  0.10f),
                new Vector2(0.26f,  0.10f),
                new Vector2(0.26f,  0.72f),
                new Vector2(0.00f,  0.54f),
                new Vector2(-0.26f, 0.72f),
                new Vector2(-0.26f, 0.10f),
                new Vector2(-0.64f, 0.10f),
            };

            float half = (size - 1) * 0.5f;
            const float outlineW = 0.085f;
            const float aa = 0.028f;

            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float sd = SignedDistancePolygon(new Vector2(nx, ny), poly);

                    if (sd > outlineW + aa)
                    {
                        px[row + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    float outerAlpha = 1f - Mathf.SmoothStep(outlineW - aa, outlineW + aa, sd);
                    float fillMask = 1f - Mathf.SmoothStep(-aa, aa, sd);

                    // Crisp 2-facet left/right lighting + bright glossy highlight near top-center
                    Color fill = nx <= 0f ? leftFacet : rightFacet;
                    float sheen = Mathf.Clamp01((ny + 0.35f) * 0.75f) * (nx <= 0f ? 0.55f : 0.25f);
                    fill = Color.Lerp(fill, topRim, sheen);

                    // Subtle inner bright specular stroke along left upper bevel
                    if (sd > -0.10f && sd < 0f && nx < 0.12f && ny > -0.55f)
                        fill = Color.Lerp(fill, Color.white, 0.38f);

                    Color col = Color.Lerp(outlineCol, fill, fillMask);
                    col.a = outerAlpha;
                    px[row + x] = (Color32)col;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        static float SignedDistancePolygon(Vector2 p, Vector2[] v)
        {
            float d = Vector2.Dot(p - v[0], p - v[0]);
            float s = 1f;
            int n = v.Length;
            for (int i = 0, j = n - 1; i < n; j = i, i++)
            {
                Vector2 e = v[j] - v[i];
                Vector2 w = p - v[i];
                Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
                d = Mathf.Min(d, Vector2.Dot(b, b));
                bool c1 = p.y >= v[i].y;
                bool c2 = p.y < v[j].y;
                bool c3 = e.x * w.y > e.y * w.x;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
            }
            return s * Mathf.Sqrt(d);
        }

        /// <summary>
        /// High-contrast subtle ground ring with warm dark outer shadow rim + bright inner ring
        /// so the landing spot reads crisply on bright yellow sand and white marble alike.
        /// </summary>
        static Texture2D GenerateAnchorPadTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                float dy = (y - half) / half;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r > 0.96f)
                    {
                        px[row + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    // Soft dark contrast shadow pad in center + crisp bright target ring at r=0.68
                    float shadowAlpha = r < 0.88f ? Mathf.Pow(1f - r / 0.88f, 1.8f) * 0.36f : 0f;
                    float ring = Mathf.Clamp01(1f - Mathf.Abs(r - 0.66f) / 0.085f);
                    ring = ring * ring * (3f - 2f * ring);
                    float dot = r < 0.22f ? Mathf.Clamp01(1f - r / 0.22f) : 0f;
                    float brightMask = Mathf.Clamp01(Mathf.Max(ring, dot * 0.9f));

                    // Dark contrast outline directly hugging the bright ring
                    float darkRim = Mathf.Clamp01(1f - Mathf.Abs(r - 0.66f) / 0.16f) * 0.58f;
                    float darkAlpha = Mathf.Max(shadowAlpha, darkRim);

                    Color darkCol = new Color(0.26f, 0.14f, 0.04f, 1f);
                    Color brightCol = Color.white;
                    float finalA = Mathf.Clamp01(Mathf.Max(darkAlpha, brightMask));
                    Color col = Color.Lerp(darkCol, brightCol, brightMask / Mathf.Max(0.001f, finalA));
                    col.a = finalA;
                    px[row + x] = (Color32)col;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }
    }
}
