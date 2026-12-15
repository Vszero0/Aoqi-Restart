using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Aoqi.Runtime.UI
{
    internal static class RuntimeChineseFont
    {
        static TMP_FontAsset cachedFallback;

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
