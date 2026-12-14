using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using static Aoqi.Data.StrictJson;

namespace Aoqi.Data
{
    public enum FrameKind { SuperCutin, Sfx, Hit }

    public sealed class FrameEvents
    {
        public int Fps { get; }
        public int FrameCount { get; }
        public int? SuperCutinFrame { get; }
        public int? SfxFrame { get; }
        public int? HitFrame { get; }
        public IReadOnlyList<int> ExtraHitFrames { get; }

        internal FrameEvents(int fps, int count, int? cutin, int? sfx, int? hit, List<int> extra)
        {
            Fps = fps;
            FrameCount = count;
            SuperCutinFrame = cutin;
            SfxFrame = sfx;
            HitFrame = hit;
            ExtraHitFrames = extra.AsReadOnly();
        }

        public IEnumerable<(int frame, FrameKind kind)> Between(int previousFrame, int currentFrame)
        {
            for (int frame = Math.Max(-1, Math.Min(previousFrame, FrameCount)) + 1; frame <= currentFrame && frame < FrameCount; frame++)
            {
                if (frame == SuperCutinFrame) yield return (frame, FrameKind.SuperCutin);
                if (frame == SfxFrame) yield return (frame, FrameKind.Sfx);
                if (frame == HitFrame || ExtraHitFrames.Contains(frame)) yield return (frame, FrameKind.Hit);
            }
        }
    }

    public static class FrameEventsReader
    {
        public static FrameEvents Parse(string json)
        {
            var root = Object(Read(json), "fps", "frameCount", "superCutinFrame", "sfxFrame", "hitFrame", "extraHitFrames");
            return ReadTiming(root);
        }

        internal static FrameEvents ReadTiming(JObject root)
        {
            int fps = Number(Field(root, "fps"), 1, 60);
            int count = Number(Field(root, "frameCount"), 1, 600);
            int? Frame(string name) => root[name] == null || root[name].Type == JTokenType.Null
                ? (int?)null : Number(root[name], 0, count - 1);
            int? hit = Frame("hitFrame");
            var extra = new List<int>();
            if (root["extraHitFrames"] != null)
            {
                int previous = hit ?? count;
                foreach (var token in List(root["extraHitFrames"], 0, count - 1))
                {
                    previous = Number(token, previous + 1, count - 1);
                    extra.Add(previous);
                }
            }
            return new FrameEvents(fps, count, Frame("superCutinFrame"), Frame("sfxFrame"), hit, extra);
        }

        public static FrameEvents ParseOrFallback(string json)
        {
            try { return Parse(json); }
            catch (FormatException) { return new FrameEvents(10, 4, null, null, 2, new List<int>()); }
        }
    }
}
