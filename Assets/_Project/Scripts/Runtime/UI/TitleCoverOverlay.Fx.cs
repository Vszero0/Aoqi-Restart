using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public sealed partial class TitleCoverOverlay
    {
        struct GodRayEntry
        {
            public RectTransform Rt;
            public Image Img;
            public Vector2 BasePos;
            public float BaseAngle;
            public float Phase;
            public float Speed;
            public float MinAlpha;
            public float MaxAlpha;
            public float ParallaxScale;
        }

        struct SeaGlintEntry
        {
            public RectTransform Rt;
            public Image Img;
            public Vector2 BasePos;
            public float Phase;
            public float Speed;
            public float BaseScale;
        }

        struct LeafParticle
        {
            public RectTransform Rt;
            public Image Img;
            public Vector2 Pos;
            public Vector2 Vel;
            public float Rot;
            public float RotSpeed;
            public float FlutterPhase;
            public float FlutterSpeed;
            public float SwayAmp;
            public float BaseScale;
            public float Depth;
        }

        struct DustMote
        {
            public RectTransform Rt;
            public Image Img;
            public Vector2 Pos;
            public Vector2 Vel;
            public float Phase;
            public float TwinkleSpeed;
            public float BaseAlpha;
            public float BaseScale;
            public float Depth;
            public Color Tint;
        }

        struct BurstSpark
        {
            public RectTransform Rt;
            public Image Img;
            public Vector2 Pos;
            public Vector2 Vel;
            public float Age;
            public float Life;
            public float BaseScale;
        }

        Sprite softGlowSprite;
        Sprite starGlintSprite;
        Sprite godRaySprite;
        Sprite leafSprite;
        Sprite sheenBandSprite;
        Sprite glassPillSprite;

        RectTransform sunCoronaRt;
        RectTransform sunStarRaysRt;
        Image sunCoronaImg;

        readonly List<GodRayEntry> godRays = new List<GodRayEntry>(6);
        readonly List<SeaGlintEntry> seaGlints = new List<SeaGlintEntry>(16);
        readonly List<LeafParticle> leaves = new List<LeafParticle>(24);
        readonly List<DustMote> dustMotes = new List<DustMote>(50);
        readonly List<BurstSpark> burstSparks = new List<BurstSpark>(20);
        RectTransform burstRootRt;

        void EnsureProceduralFxSprites()
        {
            if (softGlowSprite != null) return;

            softGlowSprite = CreateOwnedSprite(BuildRadialGlowTexture(96, 2.2f));
            starGlintSprite = CreateOwnedSprite(BuildFourPointStarTexture(64));
            godRaySprite = CreateOwnedSprite(BuildGodRayTexture(128, 256));
            leafSprite = CreateOwnedSprite(BuildSummerLeafTexture(64, 36));
            sheenBandSprite = CreateOwnedSprite(BuildHorizontalSheenTexture(96, 16));
            glassPillSprite = CreateOwnedSprite(BuildRoundedPillTexture(96, 44, 21f,
                new Color32(255, 255, 255, 255),
                new Color32(228, 240, 255, 255),
                new Color32(195, 224, 255, 240), 2f), new Vector4(22f, 12f, 22f, 12f));
        }

        void BuildFarSunAndSeaFx(RectTransform parent)
        {
            EnsureProceduralFxSprites();

            // Warm summer sun glow perched in upper-left open sky
            var coronaGo = new GameObject("SunCorona", typeof(RectTransform), typeof(Image));
            coronaGo.transform.SetParent(parent, false);
            sunCoronaRt = coronaGo.GetComponent<RectTransform>();
            sunCoronaRt.anchorMin = new Vector2(0f, 1f);
            sunCoronaRt.anchorMax = new Vector2(0f, 1f);
            sunCoronaRt.pivot = new Vector2(0.5f, 0.5f);
            sunCoronaRt.anchoredPosition = new Vector2(180f, -80f);
            sunCoronaRt.sizeDelta = new Vector2(720f, 720f);
            sunCoronaImg = coronaGo.GetComponent<Image>();
            sunCoronaImg.sprite = softGlowSprite;
            sunCoronaImg.color = new Color(1f, 0.95f, 0.72f, 0.30f);
            sunCoronaImg.raycastTarget = false;

            var starGo = new GameObject("SunStarGlare", typeof(RectTransform), typeof(Image));
            starGo.transform.SetParent(sunCoronaRt, false);
            sunStarRaysRt = starGo.GetComponent<RectTransform>();
            sunStarRaysRt.anchorMin = new Vector2(0.5f, 0.5f);
            sunStarRaysRt.anchorMax = new Vector2(0.5f, 0.5f);
            sunStarRaysRt.sizeDelta = new Vector2(460f, 460f);
            var starImg = starGo.GetComponent<Image>();
            starImg.sprite = starGlintSprite;
            starImg.color = new Color(1f, 0.98f, 0.85f, 0.28f);
            starImg.raycastTarget = false;

            // 14 twinkling summer sunlight glints across the turquoise coastal bay on the left
            var rng = new System.Random(20150731);
            for (int i = 0; i < 14; i++)
            {
                var gGo = new GameObject("SeaGlint_" + i.ToString("D2"), typeof(RectTransform), typeof(Image));
                gGo.transform.SetParent(parent, false);
                var rt = gGo.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0.5f, 0.5f);

                float x = Mathf.Lerp(28f, 430f, (float)rng.NextDouble());
                float y = -Mathf.Lerp(400f, 545f, (float)rng.NextDouble());
                float sc = Mathf.Lerp(0.45f, 1.05f, (float)rng.NextDouble());
                rt.anchoredPosition = new Vector2(x, y);
                rt.sizeDelta = new Vector2(34f, 18f);

                var img = gGo.GetComponent<Image>();
                img.sprite = starGlintSprite;
                img.color = new Color(0.96f, 1f, 1f, 0.5f);
                img.raycastTarget = false;

                seaGlints.Add(new SeaGlintEntry
                {
                    Rt = rt,
                    Img = img,
                    BasePos = new Vector2(x, y),
                    Phase = (float)(rng.NextDouble() * Mathf.PI * 2.0),
                    Speed = Mathf.Lerp(1.6f, 3.4f, (float)rng.NextDouble()),
                    BaseScale = sc
                });
            }
        }

        void BuildForegroundAtmosphericFx(RectTransform parent)
        {
            EnsureProceduralFxSprites();

            // 5 diagonal volumetric golden God Rays filtering from upper-left sky through the tree canopy onto XiaoNuo
            float[] rayX = { -640f, -380f, -120f, 155f, 440f };
            float[] rayW = { 260f, 340f, 310f, 270f, 240f };
            float[] rayAngle = { -30f, -33f, -35f, -37f, -39f };
            float[] rayMaxA = { 0.14f, 0.17f, 0.16f, 0.13f, 0.11f };

            for (int i = 0; i < rayX.Length; i++)
            {
                var rGo = new GameObject("GodRay_" + i.ToString("D2"), typeof(RectTransform), typeof(Image));
                rGo.transform.SetParent(parent, false);
                var rt = rGo.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 1f);
                rt.anchorMax = new Vector2(0.5f, 1f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.anchoredPosition = new Vector2(rayX[i], 140f);
                rt.sizeDelta = new Vector2(rayW[i], 1380f);
                rt.localRotation = Quaternion.Euler(0f, 0f, rayAngle[i]);

                var img = rGo.GetComponent<Image>();
                img.sprite = godRaySprite;
                img.color = new Color(1f, 0.96f, 0.78f, rayMaxA[i] * 0.65f);
                img.raycastTarget = false;

                godRays.Add(new GodRayEntry
                {
                    Rt = rt,
                    Img = img,
                    BasePos = new Vector2(rayX[i], 140f),
                    BaseAngle = rayAngle[i],
                    Phase = i * 1.25f,
                    Speed = 0.42f + i * 0.08f,
                    MinAlpha = rayMaxA[i] * 0.35f,
                    MaxAlpha = rayMaxA[i],
                    ParallaxScale = 34f + i * 6f
                });
            }

            // 22 drifting summer tree leaves tumbling gracefully on a diagonal breeze
            var rng = new System.Random(20120427);
            Color[] leafPalette =
            {
                new Color(0.56f, 0.88f, 0.28f, 0.88f),
                new Color(0.74f, 0.94f, 0.34f, 0.85f),
                new Color(0.32f, 0.76f, 0.32f, 0.82f),
                new Color(0.95f, 0.90f, 0.36f, 0.80f),
            };

            for (int i = 0; i < 22; i++)
            {
                var lGo = new GameObject("Leaf_" + i.ToString("D2"), typeof(RectTransform), typeof(Image));
                lGo.transform.SetParent(parent, false);
                var rt = lGo.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(30f, 17f);

                float depth = Mathf.Lerp(0.55f, 1.55f, (float)rng.NextDouble());
                float scale = Mathf.Lerp(0.58f, 1.25f, (depth - 0.55f) / 1.0f);
                var img = lGo.GetComponent<Image>();
                img.sprite = leafSprite;
                img.color = leafPalette[i % leafPalette.Length];
                img.raycastTarget = false;

                leaves.Add(new LeafParticle
                {
                    Rt = rt,
                    Img = img,
                    Pos = new Vector2(Mathf.Lerp(-1050f, 1050f, (float)rng.NextDouble()), Mathf.Lerp(-600f, 620f, (float)rng.NextDouble())),
                    Vel = new Vector2(-Mathf.Lerp(32f, 78f, (float)rng.NextDouble()) * depth, -Mathf.Lerp(18f, 44f, (float)rng.NextDouble()) * depth),
                    Rot = (float)(rng.NextDouble() * 360.0),
                    RotSpeed = Mathf.Lerp(-55f, 55f, (float)rng.NextDouble()),
                    FlutterPhase = (float)(rng.NextDouble() * Mathf.PI * 2.0),
                    FlutterSpeed = Mathf.Lerp(2.2f, 4.4f, (float)rng.NextDouble()),
                    SwayAmp = Mathf.Lerp(12f, 28f, (float)rng.NextDouble()),
                    BaseScale = scale,
                    Depth = depth
                });
            }

            // 48 floating sunlit pollen / starlight dust motes drifting softly upward
            Color[] motePalette =
            {
                new Color(1f, 0.97f, 0.74f, 1f),
                new Color(1f, 0.92f, 0.56f, 1f),
                new Color(0.84f, 0.97f, 1f, 1f),
                new Color(0.95f, 1f, 0.80f, 1f),
            };

            for (int i = 0; i < 48; i++)
            {
                var mGo = new GameObject("SunMote_" + i.ToString("D2"), typeof(RectTransform), typeof(Image));
                mGo.transform.SetParent(parent, false);
                var rt = mGo.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);

                float depth = Mathf.Lerp(0.45f, 1.65f, (float)rng.NextDouble());
                float size = Mathf.Lerp(10f, 30f, (depth - 0.45f) / 1.2f);
                rt.sizeDelta = new Vector2(size, size);

                var img = mGo.GetComponent<Image>();
                img.sprite = (i % 7 == 0) ? starGlintSprite : softGlowSprite;
                img.raycastTarget = false;

                Color tint = motePalette[i % motePalette.Length];
                dustMotes.Add(new DustMote
                {
                    Rt = rt,
                    Img = img,
                    Pos = new Vector2(Mathf.Lerp(-1040f, 1040f, (float)rng.NextDouble()), Mathf.Lerp(-580f, 580f, (float)rng.NextDouble())),
                    Vel = new Vector2(Mathf.Lerp(-14f, 22f, (float)rng.NextDouble()), Mathf.Lerp(10f, 30f, (float)rng.NextDouble()) * depth),
                    Phase = (float)(rng.NextDouble() * Mathf.PI * 2.0),
                    TwinkleSpeed = Mathf.Lerp(1.1f, 2.8f, (float)rng.NextDouble()),
                    BaseAlpha = Mathf.Lerp(0.28f, 0.78f, (float)rng.NextDouble()),
                    BaseScale = Mathf.Lerp(0.7f, 1.25f, (float)rng.NextDouble()),
                    Depth = depth,
                    Tint = tint
                });
            }

            burstRootRt = CreateRect("CtaBurstRoot", parent);
            StretchFull(burstRootRt);
        }

        void SpawnCtaBurstSparks()
        {
            if (burstRootRt == null) return;
            var rng = new System.Random((int)(elapsed * 1000f) + 77);
            Vector2 origin = new Vector2(0f, -430f);

            for (int i = 0; i < 18; i++)
            {
                var go = new GameObject("BurstSpark_" + i.ToString("D2"), typeof(RectTransform), typeof(Image));
                go.transform.SetParent(burstRootRt, false);
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = origin + new Vector2(Mathf.Lerp(-160f, 160f, (float)rng.NextDouble()), Mathf.Lerp(-22f, 22f, (float)rng.NextDouble()));
                float sz = Mathf.Lerp(24f, 54f, (float)rng.NextDouble());
                rt.sizeDelta = new Vector2(sz, sz);

                var img = go.GetComponent<Image>();
                img.sprite = (i % 2 == 0) ? starGlintSprite : softGlowSprite;
                img.color = new Color(1f, 0.94f, 0.60f, 1f);
                img.raycastTarget = false;

                float angle = Mathf.Lerp(0.15f, Mathf.PI - 0.15f, (float)rng.NextDouble());
                float speed = Mathf.Lerp(220f, 540f, (float)rng.NextDouble());
                burstSparks.Add(new BurstSpark
                {
                    Rt = rt,
                    Img = img,
                    Pos = rt.anchoredPosition,
                    Vel = new Vector2(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed * 0.72f),
                    Age = 0f,
                    Life = Mathf.Lerp(0.35f, 0.55f, (float)rng.NextDouble()),
                    BaseScale = 1f
                });
            }
        }

        void UpdateAtmosphericFx(float dt, Vector2 ptr)
        {
            // Sun corona gentle breathing & slow star-glare rotation
            if (sunCoronaRt != null)
            {
                sunCoronaRt.anchoredPosition = new Vector2(180f - ptr.x * 20f, -80f - ptr.y * 10f);
                float pulse = 0.24f + 0.08f * Mathf.Sin(elapsed * 0.85f);
                if (sunCoronaImg != null)
                    sunCoronaImg.color = new Color(1f, 0.95f, 0.72f, pulse);
            }
            if (sunStarRaysRt != null)
            {
                sunStarRaysRt.localRotation = Quaternion.Euler(0f, 0f, elapsed * 4.5f);
            }

            // Twinkling turquoise bay glints
            for (int i = 0; i < seaGlints.Count; i++)
            {
                var g = seaGlints[i];
                float tw = 0.5f + 0.5f * Mathf.Sin(elapsed * g.Speed + g.Phase);
                float sharpTw = tw * tw * tw;
                g.Rt.anchoredPosition = g.BasePos + new Vector2(-ptr.x * 16f, -ptr.y * 7f);
                float s = g.BaseScale * (0.55f + 0.65f * sharpTw);
                g.Rt.localScale = new Vector3(s, s, 1f);
                g.Img.color = new Color(0.95f, 1f, 1f, 0.12f + 0.72f * sharpTw);
            }

            // Volumetric God Rays pulsing & softly swaying through tree canopy
            for (int i = 0; i < godRays.Count; i++)
            {
                var r = godRays[i];
                float w = 0.5f + 0.5f * Mathf.Sin(elapsed * r.Speed + r.Phase);
                float alpha = Mathf.Lerp(r.MinAlpha, r.MaxAlpha, w);
                float swayAngle = r.BaseAngle + Mathf.Sin(elapsed * 0.35f + r.Phase) * 1.4f;
                r.Rt.anchoredPosition = r.BasePos + new Vector2(-ptr.x * r.ParallaxScale, -ptr.y * 10f);
                r.Rt.localRotation = Quaternion.Euler(0f, 0f, swayAngle);
                r.Img.color = new Color(1f, 0.96f, 0.78f, alpha);
            }

            // Tumbling summer leaves with horizontal breeze & 3D flutter
            for (int i = 0; i < leaves.Count; i++)
            {
                var lf = leaves[i];
                float gust = 1f + 0.32f * Mathf.Sin(elapsed * 0.55f + lf.FlutterPhase * 0.4f);
                lf.Pos.x += lf.Vel.x * gust * dt;
                lf.Pos.y += (lf.Vel.y + Mathf.Sin(elapsed * lf.FlutterSpeed + lf.FlutterPhase) * lf.SwayAmp) * dt;
                lf.Rot += lf.RotSpeed * dt;

                if (lf.Pos.x < -1120f || lf.Pos.y < -640f)
                {
                    if ((i & 1) == 0)
                    {
                        lf.Pos.x = Mathf.Lerp(-320f, 1120f, (i * 0.137f + elapsed * 0.09f) % 1f);
                        lf.Pos.y = 630f;
                    }
                    else
                    {
                        lf.Pos.x = 1120f;
                        lf.Pos.y = Mathf.Lerp(-120f, 620f, (i * 0.193f + elapsed * 0.07f) % 1f);
                    }
                }

                float flutterY = 0.28f + 0.72f * Mathf.Abs(Mathf.Cos(elapsed * lf.FlutterSpeed + lf.FlutterPhase));
                lf.Rt.anchoredPosition = lf.Pos + new Vector2(-ptr.x * 54f * lf.Depth, -ptr.y * 22f * lf.Depth);
                lf.Rt.localRotation = Quaternion.Euler(0f, 0f, lf.Rot);
                lf.Rt.localScale = new Vector3(lf.BaseScale, lf.BaseScale * flutterY, 1f);
                leaves[i] = lf;
            }

            // Sunlit golden dust motes rising & twinkling
            for (int i = 0; i < dustMotes.Count; i++)
            {
                var m = dustMotes[i];
                m.Pos.x += (m.Vel.x + Mathf.Sin(elapsed * 0.75f + m.Phase) * 10f) * dt;
                m.Pos.y += m.Vel.y * dt;

                if (m.Pos.y > 620f) { m.Pos.y = -610f; }
                if (m.Pos.x < -1100f) { m.Pos.x = 1090f; }
                else if (m.Pos.x > 1100f) { m.Pos.x = -1090f; }

                float tw = 0.45f + 0.55f * Mathf.Sin(elapsed * m.TwinkleSpeed + m.Phase);
                m.Rt.anchoredPosition = m.Pos + new Vector2(-ptr.x * 42f * m.Depth, -ptr.y * 18f * m.Depth);
                float sc = m.BaseScale * (0.82f + 0.30f * tw);
                m.Rt.localScale = new Vector3(sc, sc, 1f);
                Color c = m.Tint;
                c.a = m.BaseAlpha * tw;
                m.Img.color = c;
                dustMotes[i] = m;
            }

            // Active CTA click burst sparks
            for (int i = burstSparks.Count - 1; i >= 0; i--)
            {
                var sp = burstSparks[i];
                sp.Age += dt;
                if (sp.Age >= sp.Life)
                {
                    if (sp.Rt != null) Destroy(sp.Rt.gameObject);
                    burstSparks.RemoveAt(i);
                    continue;
                }
                sp.Pos += sp.Vel * dt;
                sp.Vel *= Mathf.Exp(-3.5f * dt);
                float u = sp.Age / sp.Life;
                sp.Rt.anchoredPosition = sp.Pos;
                float s = sp.BaseScale * (1f - u * 0.55f);
                sp.Rt.localScale = new Vector3(s, s, 1f);
                sp.Img.color = new Color(1f, 0.96f, 0.65f, 1f - u);
                burstSparks[i] = sp;
            }
        }

        // === Procedural High-Resolution Soft FX & UI Textures (100% Crisp, Zero Pixelation) ===

        static Texture2D BuildRadialGlowTexture(int size, float power)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Pow(Mathf.Clamp01(1f - r), power);
                    cols[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            return tex;
        }

        static Texture2D BuildFourPointStarTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs((x - half) / half);
                    float dy = Mathf.Abs((y - half) / half);
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float core = Mathf.Pow(Mathf.Clamp01(1f - r * 1.9f), 2.5f);
                    float hRay = Mathf.Pow(Mathf.Clamp01(1f - dx), 1.8f) * Mathf.Exp(-dy * 11f);
                    float vRay = Mathf.Pow(Mathf.Clamp01(1f - dy), 1.8f) * Mathf.Exp(-dx * 11f);
                    float a = Mathf.Clamp01(core + (hRay + vRay) * 0.9f);
                    cols[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            return tex;
        }

        static Texture2D BuildGodRayTexture(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = (float)y / (h - 1); // 0 = bottom tip, 1 = top sun origin
                float vertFade = Mathf.Sin(v * Mathf.PI * 0.92f) * Mathf.Pow(v, 0.45f);
                for (int x = 0; x < w; x++)
                {
                    float u = ((float)x / (w - 1)) * 2f - 1f; // -1..1
                    // Subtle multi-filament beam structure inside each shaft
                    float env = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(u)), 1.9f);
                    float sub = 0.78f + 0.22f * Mathf.Cos(u * Mathf.PI * 2.5f);
                    float a = Mathf.Clamp01(env * sub * vertFade);
                    cols[y * w + x] = new Color32(255, 252, 230, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            return tex;
        }

        static Texture2D BuildSummerLeafTexture(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = ((float)y / (h - 1)) * 2f - 1f; // -1..1
                for (int x = 0; x < w; x++)
                {
                    float u = ((float)x / (w - 1)) * 2f - 1f; // -1..1
                    // Pointed organic leaf silhouette with subtle gentle curve
                    float curve = 0.14f * (1f - u * u);
                    float halfThick = Mathf.Pow(Mathf.Clamp01(1f - u * u), 0.72f) * 0.84f;
                    float dist = Mathf.Abs(v - curve) - halfThick;
                    float a = Mathf.Clamp01(-dist * 9.5f);
                    // Bright central vein + top sunlit highlight
                    float vein = Mathf.Exp(-Mathf.Abs(v - curve) * 14f) * 0.22f;
                    float topLit = Mathf.Clamp01((v - curve) * 0.6f + 0.65f);
                    float lum = Mathf.Clamp01(0.76f + topLit * 0.20f + vein);
                    byte c = (byte)(lum * 255f);
                    cols[y * w + x] = new Color32(c, (byte)Mathf.Min(255, c + 10), (byte)(c * 0.92f), (byte)(a * 255f));
                }
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            return tex;
        }

        static Texture2D BuildHorizontalSheenTexture(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[w * h];
            for (int x = 0; x < w; x++)
            {
                float u = ((float)x / (w - 1)) * 2f - 1f;
                float mainBar = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(u)), 2.2f);
                float crispStrip = Mathf.Exp(-Mathf.Pow((u - 0.18f) * 8f, 2f)) * 0.55f;
                byte a = (byte)(Mathf.Clamp01(mainBar * 0.85f + crispStrip) * 255f);
                for (int y = 0; y < h; y++)
                    cols[y * w + x] = new Color32(255, 255, 245, a);
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            return tex;
        }

        static Texture2D BuildVerticalGradientTexture(Color32 bottom, Color32 mid, Color32 top)
        {
            const int h = 128;
            var tex = new Texture2D(4, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[4 * h];
            for (int y = 0; y < h; y++)
            {
                float t = (float)y / (h - 1);
                Color32 c = t < 0.45f
                    ? Color32.Lerp(bottom, mid, t / 0.45f)
                    : Color32.Lerp(mid, top, (t - 0.45f) / 0.55f);
                for (int x = 0; x < 4; x++) cols[y * 4 + x] = c;
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            return tex;
        }

        static Texture2D BuildRoundedPillTexture(int w, int h, float radius, Color32 topFill, Color32 botFill, Color32 borderCol, float borderPx)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[w * h];
            float r = Mathf.Min(radius, Mathf.Min(w, h) * 0.5f - 1f);
            float cx = (w - 1) * 0.5f;
            float cy = (h - 1) * 0.5f;
            float bx = cx - r;
            float by = cy - r;

            for (int y = 0; y < h; y++)
            {
                float ty = (float)y / (h - 1);
                Color32 fill = Color32.Lerp(botFill, topFill, ty);
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Max(Mathf.Abs(x - cx) - bx, 0f);
                    float dy = Mathf.Max(Mathf.Abs(y - cy) - by, 0f);
                    float sdf = Mathf.Sqrt(dx * dx + dy * dy) - r;
                    float alpha = Mathf.Clamp01(0.5f - sdf);
                    float borderT = Mathf.Clamp01(1f - Mathf.Abs(sdf + borderPx * 0.5f) / (borderPx * 0.7f));
                    Color32 c = Color32.Lerp(fill, borderCol, borderT * 0.85f);
                    c.a = (byte)(alpha * c.a);
                    cols[y * w + x] = c;
                }
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            return tex;
        }

        static Texture2D BuildHeroCtaButtonTexture(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[w * h];
            float r = h * 0.5f - 2f;
            float cx = (w - 1) * 0.5f;
            float cy = (h - 1) * 0.5f;
            float bx = cx - r;
            float by = cy - r;

            var deepGold = new Color32(228, 120, 14, 255);
            var warmGold = new Color32(255, 186, 36, 255);
            var brightSun = new Color32(255, 232, 108, 255);
            var ivoryRim = new Color32(255, 252, 224, 255);
            var bronzeEdge = new Color32(158, 66, 6, 255);

            for (int y = 0; y < h; y++)
            {
                float ty = (float)y / (h - 1); // 0 bottom, 1 top
                Color32 body = ty < 0.52f
                    ? Color32.Lerp(deepGold, warmGold, ty / 0.52f)
                    : Color32.Lerp(warmGold, brightSun, (ty - 0.52f) / 0.48f);

                // Glossy top specular capsule highlight
                float gloss = ty > 0.56f ? Mathf.Pow((ty - 0.56f) / 0.44f, 1.4f) * 0.32f : 0f;

                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Max(Mathf.Abs(x - cx) - bx, 0f);
                    float dy = Mathf.Max(Mathf.Abs(y - cy) - by, 0f);
                    float sdf = Mathf.Sqrt(dx * dx + dy * dy) - r;

                    float alpha = Mathf.Clamp01(0.5f - sdf);
                    if (alpha <= 0.001f)
                    {
                        cols[y * w + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    Color32 c = Color32.Lerp(body, ivoryRim, gloss);

                    // Crisp inner ivory-gold highlight rim (3px..6px inside)
                    if (sdf > -6.5f && sdf < -2.4f)
                    {
                        float rimT = 1f - Mathf.Abs(sdf + 4.4f) / 2.1f;
                        c = Color32.Lerp(c, ivoryRim, Mathf.Clamp01(rimT) * 0.82f);
                    }
                    // Outer warm bronze stroke (0..2.5px)
                    else if (sdf >= -2.4f)
                    {
                        float edgeT = Mathf.Clamp01((sdf + 2.4f) / 1.8f);
                        c = Color32.Lerp(c, bronzeEdge, edgeT * 0.90f);
                    }

                    c.a = (byte)(alpha * 255f);
                    cols[y * w + x] = c;
                }
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            return tex;
        }

        static Texture2D BuildPulseRingTexture(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[w * h];
            float r = h * 0.5f - 4f;
            float cx = (w - 1) * 0.5f;
            float cy = (h - 1) * 0.5f;
            float bx = cx - r;
            float by = cy - r;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Max(Mathf.Abs(x - cx) - bx, 0f);
                    float dy = Mathf.Max(Mathf.Abs(y - cy) - by, 0f);
                    float sdf = Mathf.Sqrt(dx * dx + dy * dy) - r;
                    float ring = Mathf.Exp(-Mathf.Pow(sdf / 2.6f, 2f));
                    cols[y * w + x] = new Color32(255, 255, 255, (byte)(ring * 255f));
                }
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            return tex;
        }
    }
}
