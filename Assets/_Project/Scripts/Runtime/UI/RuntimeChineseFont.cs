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

        /// <summary>
        /// High-resolution 72px Bold SDF font (2048x2048 atlas, 8px SDF spread) so TMP outlines
        /// and drop shadows stay razor-sharp and bold at any screen resolution.
        /// </summary>
        internal static TMP_FontAsset GetBoldUiFont()
        {
            if (cachedBoldUiFont != null) return cachedBoldUiFont;

            var osFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft YaHei Bold", "微软雅黑 Bold", "Microsoft YaHei", "SimHei", "PingFang SC Semibold", "Noto Sans CJK SC Bold" },
                72);
            if (osFont == null) return GetUiFont();

            cachedBoldUiFont = TMP_FontAsset.CreateFontAsset(osFont, 72, 8, GlyphRenderMode.SDFAA, 2048, 2048);
            if (cachedBoldUiFont == null) return GetUiFont();

            cachedBoldUiFont.name = "RuntimeChineseBold72_SDF";
            Object.DontDestroyOnLoad(cachedBoldUiFont);
            return cachedBoldUiFont;
        }

        internal static TMP_FontAsset GetUiFont()
        {
            if (cachedFallback == null) RegisterFallback();
            return cachedFallback;
        }

        /// <summary>
        /// Returns a distinct, high-clarity display Chinese font for the ControlBar current-map badge
        /// so it visually stands apart from the surrounding sans-serif UI text.
        /// </summary>
        internal static TMP_FontAsset GetMapBadgeFont()
        {
            if (cachedMapBadgeFont != null) return cachedMapBadgeFont;

            var osFont = Font.CreateDynamicFontFromOSFont(
                new[] { "STXinwei", "华文新魏", "STHupo", "华文琥珀", "Source Han Serif SC Heavy", "STZhongsong", "KaiTi", "STKaiti", "YouYuan", "Microsoft YaHei" },
                64);
            if (osFont == null) return cachedFallback;

            cachedMapBadgeFont = TMP_FontAsset.CreateFontAsset(osFont);
            if (cachedMapBadgeFont == null) return cachedFallback;

            cachedMapBadgeFont.name = "RuntimeMapBadge_SDF";
            Object.DontDestroyOnLoad(cachedMapBadgeFont);
            return cachedMapBadgeFont;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void RegisterFallback()
        {
            if (cachedFallback != null) return;
            var osFont = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "SimHei", "PingFang SC", "Noto Sans CJK SC" }, 36);
            if (osFont == null) return;

            cachedFallback = TMP_FontAsset.CreateFontAsset(osFont);
            if (cachedFallback == null) return;
            cachedFallback.name = "RuntimeChineseFallback_SDF";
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
