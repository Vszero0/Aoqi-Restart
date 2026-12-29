using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace Aoqi.Runtime.UI
{
    [Serializable]
    public sealed class DisplaySettingsData
    {
        [JsonProperty("width")] public int Width = DisplaySettingsService.DefaultWidth;
        [JsonProperty("height")] public int Height = DisplaySettingsService.DefaultHeight;
        [JsonProperty("fullscreen")] public bool Fullscreen = false;
    }

    public readonly struct ResolutionPreset
    {
        public readonly int Width;
        public readonly int Height;
        public readonly string Title;
        public readonly string Subtitle;

        public ResolutionPreset(int width, int height, string title, string subtitle)
        {
            Width = width;
            Height = height;
            Title = title;
            Subtitle = subtitle;
        }
    }

    /// <summary>
    /// Deterministic global display settings (4 pure 16:9 windowed tiers capped at 1920x1080 + Borderless Fullscreen).
    /// Persisted independently of player save slots so resolution preferences survive slot switches and rebuilds.
    /// </summary>
    public static class DisplaySettingsService
    {
        public const int DefaultWidth = 1280;
        public const int DefaultHeight = 720;
        public const int WindowVerticalMarginPx = 36;
        const string FileName = "display_settings.json";

        // 4 arithmetic 16:9 steps (+320 x +180), capped at 1920x1080 (1:1 2x Flash texture native ceiling).
        public static readonly ResolutionPreset[] Presets =
        {
            new(960, 540, "960 × 540", "怀旧小窗"),
            new(1280, 720, "1280 × 720", "默认推荐"),
            new(1600, 900, "1600 × 900", "舒适大窗"),
            new(1920, 1080, "1920 × 1080", "1:1 最高清"),
        };

        public static event Action<DisplaySettingsData> OnSettingsChanged;
        static DisplaySettingsData current;

        public static DisplaySettingsData Current => current ??= LoadOrDefault(GetDefaultConfigPath());

        public static string GetDefaultConfigPath() =>
            Path.Combine(Application.persistentDataPath, FileName);

        public static bool IsWindowPresetSupported(int presetWidth, int presetHeight, int desktopWidth, int desktopHeight)
        {
            if (presetWidth <= 0 || presetHeight <= 0) return false;
            if (desktopWidth <= 0 || desktopHeight <= 0) return true;
            // Always keep the smallest 960x540 fallback clickable even on tiny displays.
            if (presetWidth == Presets[0].Width && presetHeight == Presets[0].Height) return true;
            return presetWidth <= desktopWidth && presetHeight <= desktopHeight - WindowVerticalMarginPx;
        }

        public static DisplaySettingsData ClampForDesktop(DisplaySettingsData raw, int desktopWidth, int desktopHeight)
        {
            var result = new DisplaySettingsData
            {
                Width = raw?.Width ?? DefaultWidth,
                Height = raw?.Height ?? DefaultHeight,
                Fullscreen = raw != null && raw.Fullscreen
            };

            int match = FindPresetIndex(result.Width, result.Height);
            if (match < 0)
            {
                result.Width = DefaultWidth;
                result.Height = DefaultHeight;
            }

            if (!result.Fullscreen && !IsWindowPresetSupported(result.Width, result.Height, desktopWidth, desktopHeight))
            {
                // Step down deterministically to the largest preset that fits the current desktop.
                var fallback = Presets[0];
                for (int i = Presets.Length - 1; i >= 0; i--)
                {
                    if (IsWindowPresetSupported(Presets[i].Width, Presets[i].Height, desktopWidth, desktopHeight))
                    {
                        fallback = Presets[i];
                        break;
                    }
                }
                result.Width = fallback.Width;
                result.Height = fallback.Height;
            }

            return result;
        }

        public static int FindPresetIndex(int width, int height)
        {
            for (int i = 0; i < Presets.Length; i++)
                if (Presets[i].Width == width && Presets[i].Height == height)
                    return i;
            return -1;
        }

        public static (int Width, int Height) GetDesktopResolution()
        {
            int dw = Display.main != null ? Display.main.systemWidth : 0;
            int dh = Display.main != null ? Display.main.systemHeight : 0;
            if (dw <= 0 || dh <= 0)
            {
                var res = Screen.currentResolution;
                dw = res.width > 0 ? res.width : 1920;
                dh = res.height > 0 ? res.height : 1080;
            }
            return (dw, dh);
        }

        public static DisplaySettingsData LoadOrDefault(string path)
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                try
                {
                    var loaded = JsonConvert.DeserializeObject<DisplaySettingsData>(File.ReadAllText(path));
                    if (loaded != null)
                    {
                        if (FindPresetIndex(loaded.Width, loaded.Height) < 0)
                        {
                            loaded.Width = DefaultWidth;
                            loaded.Height = DefaultHeight;
                        }
                        return loaded;
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[DisplaySettings] Failed to parse '{path}': {e.Message}");
                }
            }
            return new DisplaySettingsData { Width = DefaultWidth, Height = DefaultHeight, Fullscreen = false };
        }

        public static void SaveToFile(DisplaySettingsData data, string path)
        {
            if (data == null || string.IsNullOrEmpty(path)) return;
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, JsonConvert.SerializeObject(data, Formatting.Indented));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[DisplaySettings] Failed to save '{path}': {e.Message}");
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ApplySavedOnBoot()
        {
            string path = GetDefaultConfigPath();
            bool hasSavedFile = File.Exists(path);
            current = LoadOrDefault(path);
            var (dw, dh) = GetDesktopResolution();
            current = ClampForDesktop(current, dw, dh);
            if (!hasSavedFile)
                SaveToFile(current, path);

            if (!Application.isEditor)
                ApplyToScreen(current, dw, dh);
        }

        public static void SetWindowedPreset(int presetIndex)
        {
            if (presetIndex < 0 || presetIndex >= Presets.Length) return;
            var preset = Presets[presetIndex];
            var (dw, dh) = GetDesktopResolution();
            if (!Application.isEditor && !IsWindowPresetSupported(preset.Width, preset.Height, dw, dh))
                return;

            var next = new DisplaySettingsData
            {
                Width = preset.Width,
                Height = preset.Height,
                Fullscreen = false
            };
            CommitAndApply(next, dw, dh);
        }

        public static void SetFullscreen(bool fullscreen)
        {
            var cur = Current;
            var (dw, dh) = GetDesktopResolution();
            var next = ClampForDesktop(new DisplaySettingsData
            {
                Width = cur.Width,
                Height = cur.Height,
                Fullscreen = fullscreen
            }, dw, dh);
            CommitAndApply(next, dw, dh);
        }

        public static void ToggleFullscreen() => SetFullscreen(!Current.Fullscreen);

        static void CommitAndApply(DisplaySettingsData next, int desktopW, int desktopH)
        {
            current = next;
            SaveToFile(current, GetDefaultConfigPath());
            if (!Application.isEditor)
                ApplyToScreen(current, desktopW, desktopH);
            StageAspectLock.ForceRefresh();
            OnSettingsChanged?.Invoke(current);
        }

        static void ApplyToScreen(DisplaySettingsData settings, int desktopW, int desktopH)
        {
            if (settings.Fullscreen)
            {
                int fw = desktopW > 0 ? desktopW : 1920;
                int fh = desktopH > 0 ? desktopH : 1080;
                Screen.SetResolution(fw, fh, FullScreenMode.FullScreenWindow);
            }
            else
            {
                Screen.SetResolution(settings.Width, settings.Height, FullScreenMode.Windowed);
            }
        }
    }
}
