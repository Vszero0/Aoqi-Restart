using System;

namespace Aoqi.Data
{
    /// <summary>
    /// Unified 4-layer depth sorting contract matching official Flash SceneBase + DepthManager.
    /// Uses pure Renderer.sortingOrder with a stride-80 band per ~0.035 world Y (ZERO SortingGroup
    /// components), eliminating all Unity 2D URP SortingGroup-vs-SpriteRenderer and TMP MeshRenderer
    /// desync bugs across the entire world scene.
    ///
    /// Band layout (all values strictly within short [-32768 .. 32767]):
    ///   - Background:        -300
    ///   - Background FX:     -200 .. -61
    ///   - Ground Move Ring:  -50
    ///   - Dynamic Y-Sort:    Band [0..320] * 80 -> [0 .. 25679]
    ///       +0..+65 inside each band:
    ///         +0 = Pos62 bg cloth, +1 = ground shadow, +2 = FootRing,
    ///         +3..+63 = paperdoll parts (Pos 60..0), +20 = WildPet/FollowPet/NPC/OverlapProp,
    ///         +25 = Qiqi, +64 = Player NameLabel, +65 = Mood bubble
    ///   - Foreground:        28000 (map foreground.png)
    ///   - Top Magic FX:      29000
    ///   - Top Labels:        29500 (wild pet hover nameplates)
    /// </summary>
    public static class WorldDepthSort
    {
        public const int BackgroundOrder = -300;
        public const int BackgroundFxBase = -200;
        public const int GroundMarkerOrder = -50;

        public const int BandCount = 320;
        public const int BandStride = 80;
        public const int EntityMinOrder = 0;
        public const int EntityMaxOrder = BandCount * BandStride + (BandStride - 1); // 25679

        public const int ShadowOffset = 1;
        public const int FootRingOffset = 2;
        public const int StandardVisualOffset = 20;
        public const int QiqiVisualOffset = 25;
        public const int NameLabelOffset = 64;
        public const int MoodOffset = 65;

        public const int ForegroundOrder = 28000;
        public const int TopMagicFxOrder = 29000;
        public const int TopLabelOrder = 29500;

        /// <summary>
        /// Quantized Y-band base order (multiples of 80 in [0 .. 25600]).
        /// Lower ground Y (closer to screen bottom) produces a strictly larger base order.
        /// </summary>
        public static int EntityBaseOrder(float groundWorldY)
        {
            float normalized = (WorldGridPathfinder.StageHalfH - groundWorldY) / (WorldGridPathfinder.StageHalfH * 2f);
            int band = (int)Math.Round(normalized * BandCount, MidpointRounding.AwayFromZero);
            if (band < 0) band = 0;
            else if (band > BandCount) band = BandCount;
            return band * BandStride;
        }

        /// <summary>Standard visual sortingOrder inside the ground Y band (WildPet, FollowPet, NPC, Overlap prop).</summary>
        public static int EntityOrder(float groundWorldY) => EntityBaseOrder(groundWorldY) + StandardVisualOffset;

        /// <summary>Ground shadow sortingOrder inside the ground Y band.</summary>
        public static int EntityShadowOrder(float groundWorldY) => EntityBaseOrder(groundWorldY) + ShadowOffset;

        /// <summary>Converts a 1920x1120 top-left Flash stage Y coordinate into Unity world Y ([-5.6 .. +5.6]).</summary>
        public static float StageYToWorldY(float stageY2x)
        {
            return (560f - stageY2x) * 0.01f;
        }
    }
}
