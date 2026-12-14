using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Aoqi.Core;
using Aoqi.Data;
using UnityEngine;
using UnityEngine.Networking;
using Object = UnityEngine.Object;

namespace Aoqi.Runtime
{
    internal sealed class ActionClip
    {
        internal readonly FrameEvents Timing;
        internal readonly Sprite[] Frames;
        internal float Duration => (float)Timing.FrameCount / Timing.Fps;

        internal ActionClip(FrameEvents timing, Sprite[] frames)
        {
            Timing = timing;
            Frames = frames;
        }
    }

    internal sealed class ExternalAssetProvider : IDisposable
    {
        readonly string root = Path.Combine(Application.streamingAssetsPath, "External", "base");
        readonly Dictionary<string, ManifestFile> files = new Dictionary<string, ManifestFile>();
        readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        readonly Dictionary<string, ActionClip> clips = new Dictionary<string, ActionClip>();
        readonly Dictionary<string, AudioClip> sounds = new Dictionary<string, AudioClip>();

        internal ExternalAssetProvider()
        {
            try
            {
                var pack = ManifestReader.Parse(File.ReadAllText(Path.Combine(root, "manifest.json")));
                if (pack.Pack == "base") files = pack.Files.ToDictionary(file => file.Path);
            }
            catch (Exception) { }
        }

        internal static UnitCatalog ReadCatalog() => CatalogReader.Parse(File.ReadAllText(
            Path.Combine(Application.dataPath, "..", "docs", "design", "mvp-roster.json")));

        byte[] Read(string key)
        {
            if (!files.TryGetValue(key, out var entry)) return null;
            try
            {
                string path = Path.Combine(root, key);
                if (new FileInfo(path).Length != entry.Bytes) return null;
                var bytes = File.ReadAllBytes(path);
                using var sha = SHA256.Create();
                string hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
                return hash.Equals(entry.Sha256, StringComparison.OrdinalIgnoreCase) ? bytes : null;
            }
            catch (Exception) { return null; }
        }

        static Sprite MakeSprite(Texture2D texture)
        {
            texture.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                new Vector2(.5f, 0), 100, 0, SpriteMeshType.FullRect);
        }

        Sprite Load(string key)
        {
            if (sprites.TryGetValue(key, out var sprite)) return sprite;
            var bytes = Read(key);
            if (bytes != null && bytes.Length >= 24)
            {
                uint Dimension(int start) => (uint)(bytes[start] << 24 | bytes[start + 1] << 16 |
                    bytes[start + 2] << 8 | bytes[start + 3]);
                if (Dimension(0) == 0x89504e47 && Dimension(16) <= ManifestReader.MaxImageSide &&
                    Dimension(20) <= ManifestReader.MaxImageSide)
                {
                    var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    try { if (texture.LoadImage(bytes, true)) sprite = MakeSprite(texture); }
                    catch (Exception) { }
                    if (!sprite) Object.Destroy(texture);
                }
            }
            return sprites[key] = sprite;
        }

        Sprite ArtPlaceholder(Side side)
        {
            string key = "placeholder" + side;
            if (sprites.TryGetValue(key, out var sprite)) return sprite;
            var texture = new Texture2D(48, 48, TextureFormat.RGBA32, false);
            Color border = BattleStageView.TeamColor(side);
            for (int row = 0; row < 48; row++)
                for (int col = 0; col < 48; col++)
                    texture.SetPixel(col, row, row < 2 || col < 2 || row >= 46 || col >= 46
                        ? border : Color.Lerp(border, Color.black, .64f));
            texture.Apply(false, true);
            return sprites[key] = MakeSprite(texture);
        }

        internal Sprite Background => Load("ui/battle/bg_default.png");
        internal Sprite Portrait(int id, Side side) => Load($"units/{id}/portrait/still.png") ?? ArtPlaceholder(side);
        internal Sprite Avatar(int id, Side side) => Load($"units/{id}/avatar.png") ?? Portrait(id, side);

        internal ActionClip Action(int id, Side side, string action)
        {
            string folder = $"units/{id}/battle/{action}";
            string key = folder + side;
            if (clips.TryGetValue(key, out var clip)) return clip;
            var json = Read(folder + "/events.json");
            var timing = FrameEventsReader.ParseOrFallback(json == null ? "{}" : Encoding.UTF8.GetString(json));
            var frames = new Sprite[timing.FrameCount];
            for (int index = 0; index < frames.Length; index++)
                frames[index] = Load($"{folder}/frames/{index:D4}.png") ?? Portrait(id, side);
            return clips[key] = new ActionClip(timing, frames);
        }

        internal AudioClip Sound(string key) => sounds.TryGetValue(key, out var clip) ? clip : null;

        internal IEnumerator LoadSound(string key)
        {
            bool music = key == "battle";
            string relative = music ? "audio/bgm/battle.mp3" : key == "confirm" ? "sfx/ui/confirm.wav" : $"sfx/battle/{key}.wav";
            if (sounds.ContainsKey(key) || Read(relative) == null) yield break;
            string path = Path.Combine(root, relative);
            using var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri,
                music ? AudioType.MPEG : AudioType.WAV);
            yield return request.SendWebRequest();
            if (request.result == UnityWebRequest.Result.Success)
                sounds[key] = DownloadHandlerAudioClip.GetContent(request);
        }

        public void Dispose()
        {
            clips.Clear();
            foreach (var sprite in sprites.Values)
            {
                if (!sprite) continue;
                Object.Destroy(sprite.texture);
                Object.Destroy(sprite);
            }
            foreach (var sound in sounds.Values) if (sound) Object.Destroy(sound);
            sprites.Clear();
            sounds.Clear();
        }
    }
}
