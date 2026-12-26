using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Newtonsoft.Json.Linq;
using static Aoqi.Data.StrictJson;

namespace Aoqi.Data
{
    public sealed class LoadOrder
    {
        public IReadOnlyList<string> Packs { get; }
        public IReadOnlyList<string> Mods { get; }

        internal LoadOrder(string[] packs, string[] mods)
        {
            Packs = Array.AsReadOnly(packs);
            Mods = Array.AsReadOnly(mods);
        }
    }

    public sealed class PackMeta
    {
        public string Id { get; }
        public string Name { get; }
        public string Version { get; }
        public string Kind { get; }

        internal PackMeta(string id, string name, string version, string kind) =>
            (Id, Name, Version, Kind) = (id, name, version, kind);
    }

    public readonly struct AtlasFrame
    {
        public readonly int X, Y, W, H;
        public readonly float PivotX, PivotY;

        internal AtlasFrame(int x, int y, int width, int height, float pivotX, float pivotY) =>
            (X, Y, W, H, PivotX, PivotY) = (x, y, width, height, pivotX, pivotY);
    }

    public sealed class AtlasClip
    {
        public FrameEvents Timing { get; }
        public int SourceWidth { get; }
        public int SourceHeight { get; }
        public int RefHeight { get; }
        public string MovieLayout { get; }
        public float PixelsPerUnit { get; }
        public IReadOnlyList<AtlasFrame> Frames { get; }

        internal AtlasClip(FrameEvents timing, int width, int height, int reference, AtlasFrame[] frames,
            string movieLayout = null, float pixelsPerUnit = 100f)
        {
            Timing = timing;
            SourceWidth = width;
            SourceHeight = height;
            RefHeight = reference;
            MovieLayout = movieLayout;
            PixelsPerUnit = pixelsPerUnit > 0 ? pixelsPerUnit : 100f;
            Frames = Array.AsReadOnly(frames);
        }
    }

    public sealed class SpriteAtlasData
    {
        public string Image { get; }
        public int Width { get; }
        public int Height { get; }
        public IReadOnlyDictionary<string, AtlasClip> Clips { get; }
        public IReadOnlyDictionary<string, AtlasFrame> Sprites { get; }

        internal SpriteAtlasData(string image, int width, int height,
            Dictionary<string, AtlasClip> clips, Dictionary<string, AtlasFrame> sprites)
        {
            Image = image;
            Width = width;
            Height = height;
            Clips = new ReadOnlyDictionary<string, AtlasClip>(clips);
            Sprites = new ReadOnlyDictionary<string, AtlasFrame>(sprites);
        }
    }

    public static class AtlasReader
    {
        static JObject Root(string json, params string[] fields)
        {
            var root = Object(Read(json), fields);
            Number(Field(root, "schemaVersion"), 2, 2);
            return root;
        }

        static string FileName(JToken token)
        {
            string value = Text(token);
            if (value == "." || value.Contains("..") || value.IndexOfAny(new[] { '/', (char)92, ':', (char)0 }) >= 0)
                throw Error(token, "expected a single path component");
            return value;
        }

        public static LoadOrder ParseLoadOrder(string json)
        {
            var root = Root(json, "schemaVersion", "packs", "mods");
            string[] Ids(string key) => List(Field(root, key), 0, int.MaxValue).Select(FileName).ToArray();
            return new LoadOrder(Ids("packs"), Ids("mods"));
        }

        public static PackMeta ParsePack(string json)
        {
            var root = Root(json, "schemaVersion", "id", "name", "version", "kind");
            return new PackMeta(FileName(Field(root, "id")), Text(Field(root, "name")),
                Text(Field(root, "version")), Text(Field(root, "kind")));
        }

        static float Pivot(JToken token)
        {
            if (token.Type != JTokenType.Integer && token.Type != JTokenType.Float)
                throw Error(token, "expected numeric pivot");
            float value = (float)token;
            if (float.IsNaN(value) || float.IsInfinity(value)) throw Error(token, "expected finite pivot");
            return value;
        }

        public static SpriteAtlasData ParseAtlas(string json)
        {
            var root = Root(json, "schemaVersion", "image", "width", "height", "clips", "sprites");
            int width = Number(Field(root, "width"), 1);
            int height = Number(Field(root, "height"), 1);
            AtlasFrame Frame(JToken token)
            {
                var frame = Object(token, "rect", "pivot");
                var rect = List(Field(frame, "rect"), 4, 4);
                var pivot = List(Field(frame, "pivot"), 2, 2);
                int left = Number(rect[0], 0, width - 1);
                int bottom = Number(rect[1], 0, height - 1);
                return new AtlasFrame(left, bottom, Number(rect[2], 1, width - left), Number(rect[3], 1, height - bottom),
                    Pivot(pivot[0]), Pivot(pivot[1]));
            }

            AtlasClip Clip(JToken token)
            {
                var clip = Object(token, "fps", "frameCount", "superCutinFrame", "sfxFrame", "hitFrame",
                    "extraHitFrames", "sourceSize", "refHeight", "frames", "movieLayout", "ppu");
                var timing = FrameEventsReader.ReadTiming(clip);
                var size = List(Field(clip, "sourceSize"), 2, 2);
                var frames = List(Field(clip, "frames"), timing.FrameCount, timing.FrameCount);
                string layout = null;
                if (clip["movieLayout"] is JToken layoutToken && layoutToken.Type != JTokenType.Null)
                    layout = Text(layoutToken);
                float ppu = 100f;
                if (clip["ppu"] is JToken ppuToken && ppuToken.Type != JTokenType.Null)
                {
                    ppu = Pivot(ppuToken);
                    if (ppu <= 0f) throw Error(ppuToken, "expected positive ppu");
                }
                return new AtlasClip(timing, Number(size[0], 1), Number(size[1], 1),
                    Number(Field(clip, "refHeight"), 1), frames.Select(Frame).ToArray(), layout, ppu);
            }

            Dictionary<string, T> Map<T>(string key, Func<JToken, T> parse)
            {
                if (!(Field(root, key) is JObject map)) throw Error(root[key], "expected object");
                return map.Properties().ToDictionary(property => property.Name, property => parse(property.Value));
            }
            return new SpriteAtlasData(FileName(Field(root, "image")), width, height,
                Map("clips", Clip), Map("sprites", Frame));
        }
    }
}
