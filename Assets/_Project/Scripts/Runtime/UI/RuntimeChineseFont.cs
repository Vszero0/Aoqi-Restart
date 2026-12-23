using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Aoqi.Runtime.UI
{
    internal static class RuntimeChineseFont
    {
        static TMP_FontAsset cachedFallback;
        static TMP_FontAsset cachedMapBadgeFont;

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
