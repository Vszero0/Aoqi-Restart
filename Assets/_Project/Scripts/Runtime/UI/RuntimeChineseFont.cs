using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace Aoqi.Runtime.UI
{
    internal static class RuntimeChineseFont
    {
        static TMP_FontAsset cachedFallback;
        static TMP_FontAsset cachedBoldUiFont;
        static TMP_FontAsset cachedMapBadgeFont;
        static TMP_FontAsset cachedSongFont;
        static bool osFallbackProbed;
        static bool osBoldProbed;
        static bool osBadgeProbed;
        static readonly Dictionary<string, Material> cachedCrispMaterials = new();

        /// <summary>
        /// High-resolution Bold SDF font (SSD shader) for headings, pills, and numbers.
        /// </summary>
        internal static TMP_FontAsset GetBoldUiFont()
        {
            if (cachedBoldUiFont != null) return cachedBoldUiFont;
            if (!osBoldProbed)
            {
                osBoldProbed = true;
                cachedBoldUiFont = TryCreateOsSdf(
                    new[] { "Microsoft YaHei Bold", "SimHei", "Microsoft YaHei", "PingFang SC Semibold", "Noto Sans CJK SC Bold" },
                    "RuntimeChineseBold64_SDF", 64, 7, 0.28f, 0.30f);
                if (cachedBoldUiFont != null)
                    Object.DontDestroyOnLoad(cachedBoldUiFont);
            }
            return cachedBoldUiFont ?? GetUiFont();
        }

        internal static TMP_FontAsset GetUiFont()
        {
            if (cachedFallback == null) RegisterFallback();
            return cachedFallback ?? FindExistingProjectFallback();
        }

        internal static TMP_FontAsset GetSongFont()
        {
            if (cachedSongFont != null) return cachedSongFont;
            cachedSongFont = TryCreateOsSdf(
                new[] { "SimSun", "宋体", "Songti SC", "STSong", "Noto Serif CJK SC", "PingFang SC", "Microsoft YaHei" },
                "RuntimeSong64_SDF", 64, 7, .28f, .35f);
            if (cachedSongFont != null) Object.DontDestroyOnLoad(cachedSongFont);
            else cachedSongFont = GetUiFont();
            return cachedSongFont;
        }

        // Flash outer glows sit behind the glyph. TMP's additive glow also brightens the face.
        // The owning panel shares this material within a style and destroys it on teardown.
        internal static Material CreateSoftHalo(TMP_Text label, Color32 color, float dilate, float softness)
        {
            var mat = new Material(label.fontSharedMaterial);
            mat.DisableKeyword("GLOW_ON");
            mat.EnableKeyword("UNDERLAY_ON");
            mat.SetColor(ShaderUtilities.ID_UnderlayColor, color);
            mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
            mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, 0f);
            mat.SetFloat(ShaderUtilities.ID_UnderlayDilate, dilate);
            mat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, softness);
            return mat;
        }

        /// <summary>
        /// Returns a distinct, high-clarity display Chinese font for headers and interactive badges
        /// so it visually stands apart from the surrounding sans-serif UI text.
        /// </summary>
        internal static TMP_FontAsset GetMapBadgeFont()
        {
            if (cachedMapBadgeFont != null) return cachedMapBadgeFont;
            if (!osBadgeProbed)
            {
                osBadgeProbed = true;
                cachedMapBadgeFont = TryCreateOsSdf(
                    new[] { "STXinwei", "华文新魏", "STHupo", "华文琥珀", "KaiTi", "SimHei" },
                    "RuntimeMapBadge64_SDF", 64, 8, 0.30f, 0.32f);
                if (cachedMapBadgeFont != null)
                    Object.DontDestroyOnLoad(cachedMapBadgeFont);
            }
            return cachedMapBadgeFont ?? GetBoldUiFont();
        }

        /// <summary>
        /// Upgrades a TMP label to razor-sharp Screen-Space-Derivative (SSD) rendering with
        /// optional crisp outline and drop shadow.
        /// </summary>
        internal static void ApplyCrispStyle(
            TextMeshProUGUI label,
            bool useBoldFace = true,
            bool withOutline = true,
            Color? outlineColor = null,
            float outlineWidth = 0.14f,
            bool withShadow = true,
            float sharpness = 0.34f)
        {
            if (label == null) return;
            var font = useBoldFace ? GetBoldUiFont() : GetUiFont();
            if (font != null) label.font = font;
            label.fontStyle = FontStyles.Normal;
            // Keep extraPadding off so glyph quads never bleed past the 6px SDF atlas padding into neighbor glyphs!
            label.extraPadding = false;

            if (font == null || font.material == null) return;
            float safeOutline = withOutline ? Mathf.Min(outlineWidth, 0.11f) : 0f;
            Color oc = outlineColor ?? new Color(0.04f, 0.08f, 0.20f, 0.96f);
            string key = $"{font.name}|{(withOutline ? 1 : 0)}|{ColorUtility.ToHtmlStringRGBA(oc)}|{safeOutline:F2}|{(withShadow ? 1 : 0)}|{sharpness:F2}";
            if (!cachedCrispMaterials.TryGetValue(key, out var mat) || mat == null)
            {
                mat = new Material(font.material);
                UpgradeToDesktopSsdShader(mat);
                if (mat.HasProperty("_Sharpness"))
                    mat.SetFloat("_Sharpness", sharpness);

                if (withOutline && safeOutline > 0.001f)
                {
                    mat.EnableKeyword("OUTLINE_ON");
                    mat.SetColor(ShaderUtilities.ID_OutlineColor, oc);
                    mat.SetFloat(ShaderUtilities.ID_OutlineWidth, safeOutline);
                    mat.SetFloat(ShaderUtilities.ID_OutlineSoftness, 0.03f);
                }
                else
                {
                    mat.DisableKeyword("OUTLINE_ON");
                    mat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0f);
                }

                if (withShadow)
                {
                    mat.EnableKeyword("UNDERLAY_ON");
                    mat.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0.02f, 0.08f, 0.72f));
                    mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
                    mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.28f);
                    mat.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.05f);
                    mat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.12f);
                }
                else
                {
                    mat.DisableKeyword("UNDERLAY_ON");
                }

                Object.DontDestroyOnLoad(mat);
                cachedCrispMaterials[key] = mat;
            }
            label.fontSharedMaterial = mat;
        }

        static TMP_FontAsset TryCreateOsSdf(string[] names, string assetName, int pt, int pad, float sharpness, float boldWeight)
        {
            var osFont = Font.CreateDynamicFontFromOSFont(names, pt);
            if (osFont == null) return null;
            var asset = TMP_FontAsset.CreateFontAsset(osFont, pt, pad, GlyphRenderMode.SDFAA_HINTED, 2048, 2048);
            if (asset == null)
                asset = TMP_FontAsset.CreateFontAsset(osFont);
            if (asset == null) return null;
            asset.name = assetName;
            ConfigureCrispFontAsset(asset, sharpness, boldWeight);
            return asset;
        }

        static TMP_FontAsset FindExistingProjectFallback()
        {
            var list = TMP_Settings.fallbackFontAssets;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] != null)
                    {
                        ConfigureCrispFontAsset(list[i], 0.28f, 0.35f);
                        return list[i];
                    }
                }
            }
            return TMP_Settings.defaultFontAsset;
        }

        static void ConfigureCrispFontAsset(TMP_FontAsset fontAsset, float sharpness, float boldWeight)
        {
            if (fontAsset == null) return;
            fontAsset.normalStyle = 0f;
            fontAsset.boldStyle = boldWeight;
            if (fontAsset.material != null)
            {
                UpgradeToDesktopSsdShader(fontAsset.material);
                fontAsset.material.SetFloat(ShaderUtilities.ID_WeightBold, boldWeight);
                if (fontAsset.material.HasProperty("_Sharpness"))
                    fontAsset.material.SetFloat("_Sharpness", sharpness);
            }
        }

        static void UpgradeToDesktopSsdShader(Material mat)
        {
            if (mat == null) return;
            var ssd = Shader.Find("TextMeshPro/Distance Field SSD")
                ?? Shader.Find("TextMeshPro/Distance Field");
            if (ssd != null && mat.shader != ssd)
                mat.shader = ssd;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void RegisterFallback()
        {
            if (cachedFallback != null || osFallbackProbed) return;
            osFallbackProbed = true;

            cachedFallback = TryCreateOsSdf(
                new[] { "Microsoft YaHei", "SimHei", "PingFang SC", "Noto Sans CJK SC" },
                "RuntimeChineseFallback64_SDF", 64, 7, 0.28f, 0.35f);

            if (cachedFallback == null)
            {
                cachedFallback = FindExistingProjectFallback();
                return;
            }

            Object.DontDestroyOnLoad(cachedFallback);

            var list = TMP_Settings.fallbackFontAssets;
            if (list != null && !list.Contains(cachedFallback))
                list.Add(cachedFallback);

            var def = TMP_Settings.defaultFontAsset;
            if (def != null)
            {
                if (def.fallbackFontAssetTable == null)
                    def.fallbackFontAssetTable = new List<TMP_FontAsset>();
                if (!def.fallbackFontAssetTable.Contains(cachedFallback))
                    def.fallbackFontAssetTable.Add(cachedFallback);
            }
        }
    }
}
