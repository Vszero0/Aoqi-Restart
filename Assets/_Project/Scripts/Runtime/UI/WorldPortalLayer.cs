using System.Collections;
using System.Collections.Generic;
using Aoqi.Data;
using Aoqi.Runtime.World;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Renders Scheme A in-scene doorway portals (sleek translucent pill + animated glowing chevron)
    /// and drives walk-to-door + smooth fade transition between connected Aoqi City maps.
    /// </summary>
    public sealed class WorldPortalLayer : MonoBehaviour
    {
        static readonly Color PillIdleBg = new Color(0.05f, 0.11f, 0.22f, 0.76f);
        static readonly Color PillHoverBg = new Color(0.08f, 0.18f, 0.34f, 0.92f);
        static readonly Color RimIdleColor = new Color(0.55f, 0.92f, 1.00f, 0.62f);
        static readonly Color RimHoverColor = new Color(1.00f, 0.88f, 0.48f, 0.96f);
        static readonly Color ArrowIdleColor = new Color(0.52f, 0.94f, 1.00f, 0.92f);
        static readonly Color ArrowHoverColor = new Color(1.00f, 0.90f, 0.50f, 1.00f);
        static readonly Color TextIdleColor = new Color(0.95f, 0.98f, 1.00f, 1.00f);
        static readonly Color TextHoverColor = new Color(1.00f, 0.93f, 0.68f, 1.00f);

        WorldMapController mapController;
        WorldPlayerController playerController;
        RectTransform portalContainer;
        Image fadeOverlay;

        Texture2D pillFillTex;
        Sprite pillFillSprite;
        Texture2D pillRimTex;
        Sprite pillRimSprite;
        Texture2D chevronTex;
        Sprite chevronSprite;

        readonly List<PortalBadge> activeBadges = new();
        Coroutine transitionRoutine;
        bool isTransitioning;

        public static WorldPortalLayer Create(RectTransform stageRt, WorldMapController mapCtrl, WorldPlayerController playerCtrl)
        {
            if (stageRt == null || mapCtrl == null) return null;

            var existing = stageRt.Find("WorldPortalLayer");
            if (existing != null)
            {
                var found = existing.GetComponent<WorldPortalLayer>();
                if (found != null)
                {
                    found.Bind(mapCtrl, playerCtrl);
                    return found;
                }
            }

            var go = new GameObject("WorldPortalLayer", typeof(RectTransform));
            go.transform.SetParent(stageRt, false);
            // Sit at sibling index 0 inside FlashStage_1920x1120 so ControlBar & all panels render cleanly above portals
            go.transform.SetSiblingIndex(0);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var layer = go.AddComponent<WorldPortalLayer>();
            layer.Initialize(stageRt, mapCtrl, playerCtrl);
            return layer;
        }

        void Initialize(RectTransform stageRt, WorldMapController mapCtrl, WorldPlayerController playerCtrl)
        {
            portalContainer = GetComponent<RectTransform>();
            CreateProceduralSprites();
            BuildFadeOverlay(stageRt);
            Bind(mapCtrl, playerCtrl);
        }

        void Bind(WorldMapController mapCtrl, WorldPlayerController playerCtrl)
        {
            if (mapController != null)
                mapController.OnMapChanged -= RebuildForMap;

            mapController = mapCtrl;
            playerController = playerCtrl != null ? playerCtrl : mapCtrl?.Player;

            if (mapController != null)
            {
                mapController.OnMapChanged += RebuildForMap;
                if (mapController.CurrentMap != null)
                    RebuildForMap(mapController.CurrentMap);
            }
        }

        void OnDestroy()
        {
            if (mapController != null)
                mapController.OnMapChanged -= RebuildForMap;

            if (fadeOverlay != null)
                Destroy(fadeOverlay.gameObject);

            if (pillFillSprite != null) Destroy(pillFillSprite);
            if (pillFillTex != null) Destroy(pillFillTex);
            if (pillRimSprite != null) Destroy(pillRimSprite);
            if (pillRimTex != null) Destroy(pillRimTex);
            if (chevronSprite != null) Destroy(chevronSprite);
            if (chevronTex != null) Destroy(chevronTex);
        }

        void RebuildForMap(WorldMapDef map)
        {
            ClearBadges();
            if (map == null || map.Portals == null || map.Portals.Count == 0) return;

            var badgeFont = RuntimeChineseFont.GetMapBadgeFont();
            for (int i = 0; i < map.Portals.Count; i++)
            {
                var p = map.Portals[i];
                if (p == null || string.IsNullOrEmpty(p.TargetMapId)) continue;
                CreateBadge(p, badgeFont);
            }
        }

        void ClearBadges()
        {
            for (int i = 0; i < activeBadges.Count; i++)
            {
                if (activeBadges[i] != null)
                    Destroy(activeBadges[i].gameObject);
            }
            activeBadges.Clear();
        }

        void CreateBadge(WorldMapPortalDef portal, TMP_FontAsset font)
        {
            string label = string.IsNullOrWhiteSpace(portal.Label) ? portal.TargetMapId : portal.Label;
            float width = Mathf.Clamp(72f + label.Length * 24f, 128f, 224f);
            const float height = 42f;

            var rootGo = new GameObject($"Portal_{portal.TargetMapId}", typeof(RectTransform), typeof(Image));
            rootGo.transform.SetParent(portalContainer, false);

            var rt = rootGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(portal.X * 100f, portal.Y * 100f);
            rt.sizeDelta = new Vector2(width, height);

            var bgImg = rootGo.GetComponent<Image>();
            bgImg.sprite = pillFillSprite;
            bgImg.type = Image.Type.Sliced;
            bgImg.pixelsPerUnitMultiplier = 2f;
            bgImg.color = PillIdleBg;
            bgImg.raycastTarget = true;

            // Luminous subtle border rim
            var rimGo = new GameObject("Rim", typeof(RectTransform), typeof(Image));
            rimGo.transform.SetParent(rt, false);
            var rimRt = rimGo.GetComponent<RectTransform>();
            rimRt.anchorMin = Vector2.zero;
            rimRt.anchorMax = Vector2.one;
            rimRt.offsetMin = Vector2.zero;
            rimRt.offsetMax = Vector2.zero;
            var rimImg = rimGo.GetComponent<Image>();
            rimImg.sprite = pillRimSprite;
            rimImg.type = Image.Type.Sliced;
            rimImg.pixelsPerUnitMultiplier = 2f;
            rimImg.color = RimIdleColor;
            rimImg.raycastTarget = false;

            string dir = (portal.Direction ?? "up").ToLowerInvariant();
            bool arrowOnLeft = dir == "left";

            // Animated glowing chevron arrow
            var arrowGo = new GameObject("Chevron", typeof(RectTransform), typeof(Image));
            arrowGo.transform.SetParent(rt, false);
            var arrowRt = arrowGo.GetComponent<RectTransform>();
            arrowRt.anchorMin = new Vector2(arrowOnLeft ? 0f : 1f, 0.5f);
            arrowRt.anchorMax = new Vector2(arrowOnLeft ? 0f : 1f, 0.5f);
            arrowRt.pivot = new Vector2(0.5f, 0.5f);
            Vector2 baseArrowPos = new Vector2(arrowOnLeft ? 22f : -22f, 0f);
            arrowRt.anchoredPosition = baseArrowPos;
            arrowRt.sizeDelta = new Vector2(22f, 22f);

            float angleZ = dir switch
            {
                "left" => 180f,
                "up" => 90f,
                "down" => -90f,
                _ => 0f
            };
            arrowRt.localRotation = Quaternion.Euler(0f, 0f, angleZ);

            var arrowImg = arrowGo.GetComponent<Image>();
            arrowImg.sprite = chevronSprite;
            arrowImg.color = ArrowIdleColor;
            arrowImg.raycastTarget = false;

            // Destination label
            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(rt, false);
            var txtRt = txtGo.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = new Vector2(arrowOnLeft ? 34f : 14f, 0f);
            txtRt.offsetMax = new Vector2(arrowOnLeft ? -14f : -34f, 0f);

            var tmp = txtGo.GetComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = label;
            tmp.fontSize = 23f;
            tmp.fontStyle = FontStyles.Normal;
            tmp.characterSpacing = 1f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableWordWrapping = false;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.color = TextIdleColor;
            tmp.raycastTarget = false;

            Vector2 nudgeAxis = dir switch
            {
                "left" => Vector2.left,
                "up" => Vector2.up,
                "down" => Vector2.down,
                _ => Vector2.right
            };

            var badge = rootGo.AddComponent<PortalBadge>();
            badge.Setup(portal, rt, bgImg, rimImg, arrowRt, arrowImg, tmp, baseArrowPos, nudgeAxis, OnPortalClicked);
            activeBadges.Add(badge);
        }

        void OnPortalClicked(WorldMapPortalDef portal)
        {
            if (isTransitioning || mapController == null || portal == null) return;

            if (playerController == null)
                playerController = mapController.Player;

            if (playerController != null)
            {
                Vector2 doorWorld = new Vector2(portal.X, portal.Y);
                playerController.MoveToAndArrive(doorWorld, () => BeginMapTransition(portal));
            }
            else
            {
                BeginMapTransition(portal);
            }
        }

        void BeginMapTransition(WorldMapPortalDef portal)
        {
            if (isTransitioning || mapController == null || portal == null) return;
            if (transitionRoutine != null) StopCoroutine(transitionRoutine);
            transitionRoutine = StartCoroutine(TransitionRoutine(portal));
        }

        IEnumerator TransitionRoutine(WorldMapPortalDef portal)
        {
            isTransitioning = true;
            if (playerController != null)
                playerController.SetMovementLocked(true);

            // Fade out to dark
            yield return FadeOverlay(0f, 1f, 0.16f);

            Vector2? spawnOverride = portal.HasTargetSpawn
                ? new Vector2(portal.TargetSpawnX, portal.TargetSpawnY)
                : (Vector2?)null;
            mapController.LoadMap(portal.TargetMapId, spawnOverride);

            // Brief beat for texture upload, then fade back in
            yield return null;
            yield return FadeOverlay(1f, 0f, 0.20f);

            if (playerController != null)
                playerController.SetMovementLocked(false);

            isTransitioning = false;
            transitionRoutine = null;
        }

        IEnumerator FadeOverlay(float from, float to, float duration)
        {
            if (fadeOverlay == null) yield break;
            fadeOverlay.enabled = true;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = duration > 0.001f ? Mathf.Clamp01(elapsed / duration) : 1f;
                fadeOverlay.color = new Color(0.03f, 0.05f, 0.10f, Mathf.Lerp(from, to, t));
                yield return null;
            }
            fadeOverlay.color = new Color(0.03f, 0.05f, 0.10f, to);
            if (to <= 0.001f)
                fadeOverlay.enabled = false;
        }

        void BuildFadeOverlay(RectTransform stageRt)
        {
            var go = new GameObject("WorldPortalFadeOverlay", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(stageRt, false);
            go.transform.SetAsLastSibling();

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            fadeOverlay = go.GetComponent<Image>();
            fadeOverlay.color = new Color(0.03f, 0.05f, 0.10f, 0f);
            fadeOverlay.raycastTarget = false;
            fadeOverlay.enabled = false;
        }

        void CreateProceduralSprites()
        {
            // 84x84 (2x supersampled for height=42) with 41px border -> 20.5px semicircle caps at PPU multiplier 2x
            const int pillSize = 84;
            var border = new Vector4(41, 41, 41, 41);

            pillFillTex = GeneratePillTexture(pillSize, rimOnly: false);
            pillFillSprite = Sprite.Create(pillFillTex, new Rect(0, 0, pillSize, pillSize), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);

            pillRimTex = GeneratePillTexture(pillSize, rimOnly: true);
            pillRimSprite = Sprite.Create(pillRimTex, new Rect(0, 0, pillSize, pillSize), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);

            chevronTex = GenerateChevronTexture(64);
            chevronSprite = Sprite.Create(chevronTex, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 100f);
        }

        static Texture2D GeneratePillTexture(int size, bool rimOnly)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            float radius = half - 1.5f;
            const float rimThickness = 3.4f;

            for (int y = 0; y < size; y++)
            {
                float dy = y - half;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);

                    float alpha;
                    if (!rimOnly)
                    {
                        alpha = Mathf.Clamp01(radius - dist + 0.75f);
                    }
                    else
                    {
                        float outer = Mathf.Clamp01(radius - dist + 0.75f);
                        float inner = Mathf.Clamp01(dist - (radius - rimThickness) + 0.75f);
                        alpha = outer * inner;
                    }

                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255);
                    pixels[row + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        static Texture2D GenerateChevronTexture(int size)
        {
            // Smooth anti-aliased double chevron ">>" pointing right
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                float ny = (y / (float)(size - 1)) * 2f - 1f; // -1..1
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (float)(size - 1)) * 2f - 1f; // -1..1
                    float a1 = SampleSingleChevron(nx, ny, tipX: 0.52f, halfHeight: 0.62f, thickness: 0.14f);
                    float a2 = SampleSingleChevron(nx, ny, tipX: -0.08f, halfHeight: 0.56f, thickness: 0.12f) * 0.68f;
                    float alpha = Mathf.Clamp01(Mathf.Max(a1, a2));
                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255);
                    pixels[row + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        static float SampleSingleChevron(float x, float y, float tipX, float halfHeight, float thickness)
        {
            float ay = Mathf.Abs(y);
            if (ay > halfHeight + thickness) return 0f;
            // Line segment from (tipX - halfHeight*0.72, halfHeight) to (tipX, 0)
            float idealX = tipX - ay * 0.72f;
            float dist = Mathf.Abs(x - idealX);
            float endFade = ay > halfHeight ? Mathf.Clamp01(1f - (ay - halfHeight) / thickness) : 1f;
            float stroke = Mathf.Clamp01((thickness - dist) / 0.08f);
            return stroke * endFade;
        }

        sealed class PortalBadge : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
        {
            WorldMapPortalDef portal;
            RectTransform rootRt;
            Image bgImg;
            Image rimImg;
            RectTransform arrowRt;
            Image arrowImg;
            TMP_Text labelTmp;
            Vector2 baseArrowPos;
            Vector2 nudgeAxis;
            System.Action<WorldMapPortalDef> onClick;

            bool hovered;
            float hoverBlend;
            float phaseOffset;

            public void Setup(
                WorldMapPortalDef p,
                RectTransform rt,
                Image bg,
                Image rim,
                RectTransform arrow,
                Image arrowImage,
                TMP_Text label,
                Vector2 arrowPos,
                Vector2 axis,
                System.Action<WorldMapPortalDef> clickCallback)
            {
                portal = p;
                rootRt = rt;
                bgImg = bg;
                rimImg = rim;
                arrowRt = arrow;
                arrowImg = arrowImage;
                labelTmp = label;
                baseArrowPos = arrowPos;
                nudgeAxis = axis;
                onClick = clickCallback;
                phaseOffset = (p.X * 0.7f + p.Y * 1.1f);
            }

            public void OnPointerEnter(PointerEventData eventData) => hovered = true;
            public void OnPointerExit(PointerEventData eventData) => hovered = false;

            public void OnPointerClick(PointerEventData eventData)
            {
                if (eventData.button == PointerEventData.InputButton.Left)
                    onClick?.Invoke(portal);
            }

            void Update()
            {
                float dt = Time.unscaledDeltaTime;
                hoverBlend = Mathf.MoveTowards(hoverBlend, hovered ? 1f : 0f, dt * 7f);

                float scale = Mathf.Lerp(1f, 1.09f, hoverBlend);
                rootRt.localScale = new Vector3(scale, scale, 1f);

                bgImg.color = Color.Lerp(PillIdleBg, PillHoverBg, hoverBlend);
                rimImg.color = Color.Lerp(RimIdleColor, RimHoverColor, hoverBlend);
                labelTmp.color = Color.Lerp(TextIdleColor, TextHoverColor, hoverBlend);

                float speed = Mathf.Lerp(3.2f, 5.5f, hoverBlend);
                float wave = Mathf.Sin(Time.unscaledTime * speed + phaseOffset);
                float nudge = wave * Mathf.Lerp(3.2f, 5.0f, hoverBlend);
                arrowRt.anchoredPosition = baseArrowPos + nudgeAxis * nudge;

                Color ac = Color.Lerp(ArrowIdleColor, ArrowHoverColor, hoverBlend);
                ac.a *= Mathf.Lerp(0.76f, 1.0f, (wave + 1f) * 0.5f);
                arrowImg.color = ac;
            }
        }
    }
}
