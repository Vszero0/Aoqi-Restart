using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;
using Object = UnityEngine.Object;

namespace Aoqi.Runtime
{
    internal sealed class ActionClip
    {
        internal readonly FrameEvents Timing;
        internal readonly Sprite[] Frames;
        internal readonly int RefHeight, SourceWidth, SourceHeight;
        internal readonly string MovieLayout;
        internal int SourceMaxSide => Math.Max(SourceWidth, SourceHeight);
        internal float Duration => (float)Timing.FrameCount / Timing.Fps;
        // addFrameScript(totalFrames - 1) completes on entry to the final frame.
        internal float LastFrameTime => (float)(Timing.FrameCount - 1) / Timing.Fps;

        internal ActionClip(AtlasClip clip, Sprite[] frames)
        {
            Timing = clip.Timing;
            Frames = frames;
            RefHeight = clip.RefHeight;
            SourceWidth = clip.SourceWidth;
            SourceHeight = clip.SourceHeight;
            MovieLayout = clip.MovieLayout;
        }

        internal ActionClip(Sprite placeholder)
        {
            Timing = FrameEventsReader.ParseOrFallback("{}");
            Frames = Enumerable.Repeat(placeholder, Timing.FrameCount).ToArray();
            RefHeight = SourceHeight = (int)placeholder.rect.height;
            SourceWidth = (int)placeholder.rect.width;
        }

        internal int FrameIndex(float time)
        {
            if (float.IsNaN(time) || float.IsInfinity(time) || time < 0) return 0;
            float frame = time * Timing.Fps + .0001f;
            if (frame >= int.MaxValue) return (int)((double)time * Timing.Fps % Frames.Length);
            return Mathf.FloorToInt(frame) % Frames.Length;
        }

        internal Sprite FrameAt(int index) => Frames[index];
        internal Sprite Frame(float time) => FrameAt(FrameIndex(time));
    }

    // Source action labels are one-based. Older atlases sample only part of the source frames.
    internal sealed class SkillTimeline
    {
        internal readonly int Jump, Effect, Hide, Show, AddFrom, AddUntil;
        internal readonly bool Composite;
        internal readonly string Front, Back;
        readonly int frames;

        internal SkillTimeline(JToken data)
        {
            frames = (int)data["frames"];
            Jump = (int)data["jump"];
            Effect = (int)data["effect"];
            Hide = (int?)data["hide"] ?? 0;
            Show = (int?)data["show"] ?? 0;
            Composite = (bool?)data["composite"] ?? false;
            Front = (string)data["front"];
            Back = (string)data["back"];
            AddFrom = (int?)data["addFrom"] ?? 0;
            AddUntil = (int?)data["addUntil"] ?? 0;
        }

        internal int Frame(int label, int count) =>
            Mathf.Clamp(Mathf.RoundToInt((label - 1f) * count / frames), 0, count - 1);
    }

    // SWF registration relative to idle feet, then both baked pivots relative to
    // registration. Offsets are converted from Flash Y-down to Unity Y-up here.
    internal sealed class SkillGeometry
    {
        internal readonly Vector2 Registration, CastPivot, EffectPivot;
        internal readonly Vector2 CastSize, EffectSize;
        internal readonly float IdleHeight;
        internal readonly Rect? Bounds;

        internal SkillGeometry(JToken data)
        {
            var idle = data["idle"];
            var cast = data["cast"];
            var effect = data["effect"];
            Registration = Offset(idle);
            IdleHeight = (float)idle[2];
            CastPivot = Offset(cast);
            EffectPivot = Offset(effect);
            CastSize = Size(cast);
            EffectSize = Size(effect);
            if (data["bounds"] is JToken b)
                Bounds = Rect.MinMaxRect((float)b[0] * .01f, -(float)b[3] * .01f,
                    (float)b[2] * .01f, -(float)b[1] * .01f);
        }

        static Vector2 Offset(JToken v) => new Vector2((float)v[0], -(float)v[1]) * .01f;
        static Vector2 Size(JToken v) => new Vector2((float)v[2], (float)v[3]);

        internal static Vector2 Scale(ActionClip clip, Vector2 pixels, float facing) =>
            new Vector2(facing * pixels.x / clip.SourceWidth, pixels.y / clip.SourceHeight);
    }

    internal readonly struct BattleVisualEntry
    {
        internal readonly SkillTimeline NormalTimeline, SuperTimeline;
        internal readonly SkillGeometry NormalGeometry, SuperGeometry;
        internal readonly int NormalPos, SuperPos;
        internal readonly bool NormalShock, SuperShock, SuperBlackScreen, SuperHideOther;
        internal readonly string SuperMovie, SuperMovieTiming;
        internal readonly float[] NormalHits, SuperHits;
        internal readonly float VisualScale;
        readonly Dictionary<string, float> motionHeights;

        // The first frame can include projectiles or a crouched pose. Use the idle body
        // height at this clip's packing density, independent of its visible bounds.
        internal float MotionHeight(string action, int fallback) =>
            motionHeights != null && motionHeights.TryGetValue(action, out float h) && h > 0 ? h : fallback;

        internal BattleVisualEntry(JToken unit)
        {
            NormalGeometry = unit?["normalGeometry"] is JToken basic ? new SkillGeometry(basic) : null;
            SuperGeometry = unit?["superGeometry"] is JToken specialGeo ? new SkillGeometry(specialGeo) : null;
            NormalTimeline = unit?["normalTimeline"] is JToken normal ? new SkillTimeline(normal) : null;
            SuperTimeline = unit?["superTimeline"] is JToken special ? new SkillTimeline(special) : null;
            NormalPos = (int?)unit?["normalPos"] ?? 5;
            SuperPos = (int?)unit?["superPos"] ?? 5;
            NormalShock = (bool?)unit?["normalShock"] ?? false;
            SuperShock = (bool?)unit?["superShock"] ?? false;
            SuperBlackScreen = (bool?)unit?["superBlackScreen"] ?? false;
            SuperHideOther = (bool?)unit?["superHideOther"] ?? false;
            SuperMovie = (string)unit?["superMovie"];
            SuperMovieTiming = (string)unit?["superMovieTiming"];
            NormalHits = unit?["normalHits"]?.ToObject<float[]>() ?? Array.Empty<float>();
            SuperHits = unit?["superHits"]?.ToObject<float[]>() ?? Array.Empty<float>();
            float vs = (float?)unit?["visualScale"] ?? 1f;
            motionHeights = unit?["motionHeights"]?.ToObject<Dictionary<string, float>>();
            VisualScale = vs > 0.25f ? vs : 1f;
        }
    }

    internal sealed class ExternalAssetProvider : IDisposable
    {
        // === SECTION MAP ===
        // Bundle ownership | Pack discovery | Texture and atlas decoding | Battle preload and eviction | Lookups and disposal
        sealed class Bundle : IDisposable
        {
            internal readonly Dictionary<string, ActionClip> Actions = new();
            internal Dictionary<string, ActionClip> BossClips;
            internal readonly Dictionary<string, ActionClip> Effects = new();
            internal readonly Dictionary<string, Sprite> Sprites = new();
            internal readonly List<Object> Owned = new();
            internal long Bytes;

            internal Sprite Slice(Texture2D texture, Rect rect, Vector2 pivot, float ppu = 100, Vector4 border = default)
            {
                var sprite = Sprite.Create(texture, rect, pivot, ppu, 0, SpriteMeshType.FullRect, border);
                Owned.Add(sprite);
                return sprite;
            }

            public void Dispose()
            {
                for (int index = Owned.Count - 1; index >= 0; index--) Object.Destroy(Owned[index]);
                Owned.Clear();
                Actions.Clear();
                Effects.Clear();
                Sprites.Clear();
                Bytes = 0;
            }
        }

        readonly List<string> roots = new();
        readonly Dictionary<string, Bundle> battleMovies = new(StringComparer.Ordinal);
        readonly Bundle shared = new();
        readonly Bundle resultMovie = new();
        const string ResultFolder = "ui/battle/settlement/flash/";
        readonly Dictionary<int, Bundle> units = new();
        readonly Dictionary<string, AudioClip> sounds = new();
        readonly Dictionary<Side, ActionClip> placeholders = new();
        static readonly Vector2 Center = new(.5f, .5f);
        bool commonReady;
        internal bool HasBasePack { get; private set; }
        internal string LoadedPacks { get; }
        internal PetProgressionConfig Progression { get; }
        internal string Error { get; private set; }
        internal long TotalVramBytes => shared.Bytes + resultMovie.Bytes + units.Values.Sum(bundle => bundle.Bytes)
            + battleMovies.Values.Sum(bundle => bundle.Bytes);
        internal Material SpriteMaterial { get; }
        internal Material AdditiveMaterial { get; }
        internal Material ComboBlurMaterial { get; }
        internal Sprite Pixel { get; }
        internal Sprite LeftPixel { get; }
        internal Sprite Ring { get; }
        internal Sprite Background { get; private set; }
        internal string TrialBackground { get; set; }

        static string ExternalRoot()
        {
            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string config = Path.Combine(directory, "external_root.txt");
            if (File.Exists(config))
            {
                string path = File.ReadAllText(config).Trim();
                if (path.Length > 0 && path.IndexOfAny(Path.GetInvalidPathChars()) < 0 && Directory.Exists(Path.Combine(directory, path)))
                    return Path.GetFullPath(Path.Combine(directory, path));
            }
            return Path.Combine(directory, "ExternalData");
        }

        readonly Dictionary<int, BattleVisualEntry> visuals = LoadVisuals();

        static Dictionary<int, BattleVisualEntry> LoadVisuals()
        {
            const string file = "battle-visual-config.json";
            string path = Path.Combine(Application.dataPath, "_Project", "Configs", file);
            if (!File.Exists(path)) path = Path.Combine(Application.streamingAssetsPath, file);
            var entries = new Dictionary<int, BattleVisualEntry>();
            if (File.Exists(path))
                foreach (var unit in JObject.Parse(File.ReadAllText(path))["units"])
                    entries[(int)unit["unitId"]] = new BattleVisualEntry(unit);
            return entries;
        }

        internal BattleVisualEntry VisualConfig(int unitId) =>
            visuals.TryGetValue(unitId, out var entry) ? entry : new BattleVisualEntry(null);

        internal ExternalAssetProvider()
        {
            Progression = Flow.GameFlowManager.Instance?.ProgressionConfig ?? Flow.GameFlowManager.LoadProgression();
            string root = ExternalRoot();
            string path = Path.Combine(root, "load_order.json");
            LoadOrder order = null;
            try { if (File.Exists(path)) order = AtlasReader.ParseLoadOrder(File.ReadAllText(path)); }
            catch (Exception error) { Report(error); }
            var names = new List<string>();
            void Mount(string folder, IEnumerable<string> ids)
            {
                foreach (string id in ids.Reverse().Distinct())
                {
                    string directory = Path.Combine(root, folder, id);
                    string metadata = Path.Combine(directory, "pack.json");
                    if (!File.Exists(metadata) && folder == "packs" && id == "base") continue;
                    try
                    {
                        var pack = AtlasReader.ParsePack(File.ReadAllText(metadata));
                        if (pack.Id != id) throw new InvalidDataException("资源包 ID 不匹配: " + directory);
                        roots.Add(directory);
                        names.Add(id);
                        if (folder == "packs" && id == "base") HasBasePack = true;
                    }
                    catch (Exception error) { Report(error); }
                }
            }
            Mount("mods", order?.Mods ?? Array.Empty<string>());
            Mount("packs", order?.Packs ?? new[] { "base" });
            LoadedPacks = string.Join(" > ", names);
            SpriteMaterial = new Material(Shader.Find("Sprites/Default"));
            shared.Owned.Add(SpriteMaterial);
            var comboBlur = Resources.Load<Shader>("Shaders/BattleComboBlur");
            if (comboBlur && comboBlur.isSupported)
            {
                ComboBlurMaterial = new Material(comboBlur);
                shared.Owned.Add(ComboBlurMaterial);
            }
            var additive = Resources.Load<Shader>("Shaders/SpriteAdditive");
            if (additive && additive.isSupported)
            {
                AdditiveMaterial = new Material(additive);
                shared.Owned.Add(AdditiveMaterial);
            }
            var pixel = Generate(1, 1, (_, _) => Color.white);
            Pixel = shared.Slice(pixel, new Rect(0, 0, 1, 1), Center, 1);
            LeftPixel = shared.Slice(pixel, new Rect(0, 0, 1, 1), new Vector2(0, .5f), 1);
            var ring = Generate(192, 64, (horizontal, vertical) =>
            {
                float distance = Mathf.Abs(Mathf.Sqrt(horizontal * horizontal + vertical * vertical) - .78f);
                return new Color(1, 1, 1, Mathf.Exp(-distance * 18) + .25f * Mathf.Clamp01(1 - distance * 4));
            });
            Ring = shared.Slice(ring, new Rect(0, 0, 192, 64), Center);
        }

        void Report(Exception error)
        {
            Error = error.GetType().Name + ": " + error.Message;
            Debug.LogException(error);
        }

        internal string ResolveFile(string relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath) || relativePath.Contains("..") || relativePath.Contains(":") ||
                relativePath.StartsWith("/") || relativePath[0] == (char)92 || Path.IsPathRooted(relativePath)) return null;
            foreach (string root in roots)
            {
                string path = Path.Combine(root, relativePath);
                if (File.Exists(path)) return path;
            }
            return null;
        }

        internal UnitCatalog LoadCatalog()
        {
            var catalog = Flow.GameFlowManager.LoadProjectCatalog();
            for (int index = roots.Count - 1; index >= 0; index--)
            {
                string overlay = Path.Combine(roots[index], "data", "roster.json");
                if (!File.Exists(overlay)) continue;
                try { catalog = CatalogReader.Merge(catalog, File.ReadAllText(overlay)); }
                catch (Exception error) { Report(error); }
            }
            return catalog;
        }

        Texture2D Generate(int width, int height, Func<float, float, Color> draw)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            shared.Owned.Add(texture);
            var pixels = new Color32[width * height];
            for (int row = 0; row < height; row++)
                for (int column = 0; column < width; column++)
                    pixels[row * width + column] = draw((2f * column + 1) / width - 1, (2f * row + 1) / height - 1);
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            shared.Bytes += 4L * width * height;
            return texture;
        }

        internal Sprite ArtPlaceholder(Side side)
        {
            if (placeholders.TryGetValue(side, out var clip)) return clip.FrameAt(0);
            Color tint = BattleStageView.TeamColor(side);
            var texture = Generate(96, 128, (horizontal, vertical) =>
            {
                float radius = horizontal * horizontal + vertical * vertical;
                if (radius > 1) return Color.clear;
                if (Mathf.Abs(Mathf.Abs(horizontal) - .32f) < .08f && Mathf.Abs(vertical - .22f) < .13f) return Color.white;
                return Color.Lerp(tint, Color.black, radius * .55f);
            });
            var sprite = shared.Slice(texture, new Rect(0, 0, 96, 128), new Vector2(.5f, 0));
            placeholders.Add(side, new ActionClip(sprite));
            return sprite;
        }

        static Texture2D Decode(Bundle owner, string path, SpriteAtlasData atlas = null, bool compress = true)
        {
            var bytes = File.ReadAllBytes(path);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!texture.LoadImage(bytes, false) || atlas != null && (texture.width != atlas.Width || texture.height != atlas.Height))
                    throw new InvalidDataException("无效图片或合图尺寸不匹配: " + path);
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Bilinear;
                if (compress && texture.width % 4 == 0 && texture.height % 4 == 0) texture.Compress(false);
                texture.Apply(false, true);
                long pixels = (long)texture.width * texture.height;
                bool compressed = texture.format == TextureFormat.DXT5;
                owner.Bytes += compressed ? pixels : 4L * pixels;
                owner.Owned.Add(texture);
                return texture;
            }
            catch { Object.Destroy(texture); throw; }
        }

        Sprite Loose(Bundle owner, string key)
        {
            if (owner.Sprites.TryGetValue(key, out var sprite)) return sprite;
            string path = ResolveFile(key);
            if (path == null) return owner.Sprites[key] = null;
            try
            {
                var texture = Decode(owner, path);
                sprite = owner.Slice(texture, new Rect(0, 0, texture.width, texture.height), Center);
            }
            catch (Exception error) { Report(error); }
            return owner.Sprites[key] = sprite;
        }

        internal Sprite LoadUiSprite(string relativePath) => Loose(shared, "ui/" + relativePath);

        // Only load the result actually shown. The victory timeline spans four <=4096px pages.
        internal ActionClip[] LoadResultMovie(string name)
        {
            resultMovie.Dispose();
            var pages = new ActionClip[name == "win" ? 4 : 1];
            for (int i = 0; i < pages.Length; i++)
            {
                LoadAtlas(resultMovie, ResultFolder + name + i, resultMovie.Effects, compress: name != "exp");
                if (resultMovie.Effects.Remove("play", out pages[i])) continue;
                // An incomplete pack must not leave the banner frozen midway through the entrance.
                resultMovie.Dispose();
                return Array.Empty<ActionClip>();
            }
            return pages;
        }

        void LoadAtlas(Bundle owner, string key, Dictionary<string, ActionClip> clips, bool compress = true)
        {
            try { SliceAtlas(owner, key, clips, compress); }
            catch (Exception error) { Report(new InvalidDataException(key + ": " + error.Message, error)); }
        }

        void SliceAtlas(Bundle owner, string key, Dictionary<string, ActionClip> clips, bool compress = true)
        {
            string path = ResolveFile(key + ".json");
            if (path == null) return;
            var data = AtlasReader.ParseAtlas(File.ReadAllText(path));
            string dir = key.Contains("/") ? key.Substring(0, key.LastIndexOf('/') + 1) : "";
            string image = ResolveFile(dir + data.Image);
            if (image == null) throw new FileNotFoundException("缺少合图: " + key);
            var texture = Decode(owner, image, data, compress);
            // Held frames share a sprite only when their pivot and density also match.
            var frames = new Dictionary<(AtlasFrame, float), Sprite>();
            Sprite Frame(AtlasFrame frame, float ppu)
            {
                if (!frames.TryGetValue((frame, ppu), out var sprite))
                    frames.Add((frame, ppu), sprite = Slice(frame, ppu));
                return sprite;
            }
            Sprite Slice(AtlasFrame frame, float pixelsPerUnit = 100f, Vector4 border = default) => owner.Slice(texture, new Rect(frame.X, frame.Y, frame.W, frame.H),
                new Vector2(frame.PivotX, frame.PivotY), pixelsPerUnit, border);
            foreach (var pair in data.Clips)
            {
                var clipData = pair.Value;
                clips[pair.Key] = new ActionClip(clipData,
                    clipData.Frames.Select(f => Frame(f, clipData.PixelsPerUnit)).ToArray());
            }
            foreach (var pair in data.Sprites) owner.Sprites[pair.Key] = Slice(pair.Value, 100f, UiBorder(pair.Key));
        }

        static Vector4 UiBorder(string name) => name switch
        {
            "tooltip_bg" => new Vector4(24, 24, 24, 24),
            "panel_card_bg" => new Vector4(24, 24, 24, 24),
            "pill_btn_orange" or "pill_btn_blue" => new Vector4(36, 18, 36, 18),
            "top_plaque" => new Vector4(20, 14, 20, 14),
            "flash_log_box" => new Vector4(18, 12, 18, 12),
            _ => Vector4.zero
        };

        // Match UnitActorView's template ID even when the action atlas uses fallback art.
        IEnumerable<string> MovieNames(IEnumerable<int> ids) => ids
            .Select(VisualConfig)
            .SelectMany(v => new[] { v.SuperMovie, v.NormalTimeline?.Front, v.NormalTimeline?.Back,
                                     v.SuperTimeline?.Front, v.SuperTimeline?.Back })
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.Ordinal);

        internal bool Ready(IEnumerable<int> ids) => commonReady && ids.All(units.ContainsKey)
            && MovieNames(ids).All(battleMovies.ContainsKey);

        internal IEnumerator PreloadBattle(IEnumerable<int> unitIds, Action<float, string> onProgress)
        {
            string customBgRel = UI.PreBattleLoadoutService.ResolveActiveBattleBackgroundRelativePath();
            Background = (TrialBackground == null ? null : Loose(shared, TrialBackground))
                ?? (customBgRel == null ? null : Loose(shared, customBgRel))
                ?? LoadUiSprite("battle/bg_default.png");

            if (!commonReady)
            {
                LoadAtlas(shared, "ui/battle/hud_atlas", shared.Effects, compress: false);
                LoadAtlas(shared, ResultFolder + "panels", shared.Effects, compress: false);
                LoadAtlas(shared, "vfx/common/common_vfx_atlas", shared.Effects);
                LoadAtlas(shared, "vfx/common/battle_status_up", shared.Effects);
                LoadAtlas(shared, "vfx/common/battle_status_down", shared.Effects);
                foreach (string key in new[] { "confirm", "hit", "hit_physical", "hit_magic", "crit", "block", "super", "heal", "super_heal", "victory", "defeat", "battle" })
                {
                    using var sound = LoadSound(key);
                    if (sound == null) continue;
                    yield return sound.SendWebRequest();
                    if (sound.result != UnityWebRequest.Result.Success) Report(new IOException(sound.error));
                    else
                    {
                        var clip = DownloadHandlerAudioClip.GetContent(sound);
                        sounds[key] = clip;
                        shared.Owned.Add(clip);
                    }
                }
                commonReady = true;
            }
            var ids = unitIds.Distinct().ToArray();
            var movies = MovieNames(ids).Where(name => !battleMovies.ContainsKey(name)).ToArray();
            int total = ids.Length + movies.Length;
            for (int index = 0; index < ids.Length; index++)
            {
                int id = ids[index];
                if (!units.ContainsKey(id))
                {
                    var bundle = new Bundle();
                    string folder = $"units/{id}/";
                    if (PetProgressionService.GetFallbackVisualUnitId(Progression, id) is int fallback
                        && ResolveFile(folder + "actions_atlas.json") == null)
                        folder = $"units/{fallback}/";
                    LoadAtlas(bundle, folder + "actions_atlas", bundle.Actions);
                    LoadAtlas(bundle, folder + "vfx_atlas", bundle.Effects);
                    bundle.Sprites["portrait"] = Loose(bundle, folder + "portrait.png");
                    bundle.Sprites["avatar"] = Loose(bundle, folder + "avatar.png");
                    bundle.Sprites["super_name"] = Loose(bundle, folder + "super_name.png");
                    units.Add(id, bundle);
                }
                onProgress?.Invoke((index + 1f) / total, $"正在预载精灵合图 {index + 1}/{ids.Length}...");
                yield return null;
            }
            // Decode one fullscreen atlas per loading frame. Never read files on the cast path.
            for (int index = 0; index < movies.Length; index++)
            {
                string name = movies[index];
                var movie = new Bundle();
                LoadAtlas(movie, "vfx/battlemovies/" + name, movie.Effects, compress: false);
                // An unavailable optional movie is a resolved miss until its last user leaves.
                if (!movie.Effects.ContainsKey("play")) movie.Dispose();
                battleMovies.Add(name, movie);
                onProgress?.Invoke((ids.Length + index + 1f) / total, $"正在预载超杀演出 {index + 1}/{movies.Length}...");
                yield return null;
            }
        }

        internal void UnloadUnusedUnits(HashSet<int> keepUnitIds)
        {
            resultMovie.Dispose();
            ReleaseUnused(units, keepUnitIds);
            ReleaseUnused(battleMovies, MovieNames(keepUnitIds).ToHashSet(StringComparer.Ordinal));
        }

        static void ReleaseUnused<TKey>(Dictionary<TKey, Bundle> cache, HashSet<TKey> keep)
        {
            foreach (var key in cache.Keys.Where(key => !keep.Contains(key)).ToArray())
            {
                cache[key].Dispose();
                cache.Remove(key);
            }
        }

        Sprite LoadUnitLooseSprite(int id, string fileName)
        {
            string primary = $"units/{id}/{fileName}";
            var sprite = Loose(shared, primary);
            if (sprite != null) return sprite;
            if (PetProgressionService.GetFallbackVisualUnitId(Progression, id) is int fallback)
                return Loose(shared, $"units/{fallback}/{fileName}");
            return null;
        }

        internal ActionClip Action(int id, Side side, string key)
        {
            if (units.TryGetValue(id, out var bundle)
                && (bundle.Actions.TryGetValue(key, out var clip) || bundle.Actions.TryGetValue("idle", out clip)))
                return clip;
            ArtPlaceholder(side);
            return placeholders[side];
        }

        // The optional HD idle has its own pixel density. Never replace the regular combat clips:
        // an owned pet and the enemy boss can have the same template in the same fight.
        internal ActionClip BossIdle(int id)
        {
            if (!units.TryGetValue(id, out var bundle)) return null;
            if (bundle.BossClips == null)
            {
                bundle.BossClips = new Dictionary<string, ActionClip>();
                LoadAtlas(bundle, $"units/{id}/idle_hd", bundle.BossClips, compress: false);
            }
            return bundle.BossClips.GetValueOrDefault("idle");
        }

        internal ActionClip BattleMovie(string movieName) =>
            movieName != null && battleMovies.TryGetValue(movieName, out var movie)
                ? movie.Effects.GetValueOrDefault("play") : null;

        internal ActionClip Skill(int id, string key) =>
            units.TryGetValue(id, out var bundle) ? bundle.Effects.GetValueOrDefault(key) : null;
        internal ActionClip Effect(string key) => shared.Effects.GetValueOrDefault(key);
        internal Sprite Hud(string key)
        {
            var sprite = shared.Sprites.GetValueOrDefault(key);
            if (sprite == null && key.StartsWith("elem_", StringComparison.Ordinal) &&
                int.TryParse(key.Substring(5), out int idx) && Enum.IsDefined(typeof(Element), idx))
                return Loose(shared, $"ui/icons/elements/elem_{UI.PetAssetCache.ElementCode((Element)idx):D2}.png");
            return sprite;
        }
        internal Sprite Word(string key) => Hud("callout_" + (key == "dodge" ? "miss" : key));
        internal Sprite Portrait(int id, Side side)
        {
            if (units.TryGetValue(id, out var bundle) && bundle.Sprites.GetValueOrDefault("portrait") is Sprite loaded)
                return loaded;
            return LoadUnitLooseSprite(id, "portrait.png") ?? Action(id, side, "idle").FrameAt(0);
        }
        internal Sprite Avatar(int id, Side side)
        {
            if (units.TryGetValue(id, out var bundle) && bundle.Sprites.GetValueOrDefault("avatar") is Sprite loaded)
                return loaded;
            return LoadUnitLooseSprite(id, "avatar.png") ?? Portrait(id, side);
        }
        internal Sprite SuperName(int id) =>
            units.TryGetValue(id, out var bundle)
                ? bundle.Sprites.GetValueOrDefault("super_name")
                : LoadUnitLooseSprite(id, "super_name.png");
        internal AudioClip Sound(string key) => sounds.GetValueOrDefault(key) ?? (key switch
        {
            "hit_physical" or "hit_magic" => sounds.GetValueOrDefault("hit"),
            "super_heal" => sounds.GetValueOrDefault("heal"),
            _ => null
        });

        UnityWebRequest LoadSound(string key)
        {
            if (key == "battle")
            {
                string bgm = ResolveFile("audio/bgm/battle.mp3") ?? ResolveFile("audio/bgm/battle.ogg") ?? ResolveFile("audio/bgm/battle.wav");
                if (bgm == null) return null;
                AudioType type = bgm.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) ? AudioType.OGGVORBIS
                    : bgm.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ? AudioType.WAV : AudioType.MPEG;
                return UnityWebRequestMultimedia.GetAudioClip(new Uri(bgm).AbsoluteUri, type);
            }
            string stem = key == "confirm" ? "sfx/ui/confirm" : $"sfx/battle/{key}";
            foreach (var (ext, type) in new[] { (".wav", AudioType.WAV), (".mp3", AudioType.MPEG), (".ogg", AudioType.OGGVORBIS) })
            {
                string path = ResolveFile("audio/" + stem + ext) ?? ResolveFile(stem + ext);
                if (path != null) return UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, type);
            }
            return null;
        }

        public void Dispose()
        {
            foreach (var bundle in units.Values) bundle.Dispose();
            units.Clear();
            foreach (var movie in battleMovies.Values) movie.Dispose();
            battleMovies.Clear();
            resultMovie.Dispose();
            shared.Dispose();
            placeholders.Clear();
            sounds.Clear();
        }
    }
}
