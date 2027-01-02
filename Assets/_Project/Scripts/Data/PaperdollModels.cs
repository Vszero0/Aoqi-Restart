using System;
using System.Collections.Generic;
using System.Linq;

namespace Aoqi.Data
{
    public sealed class PaperdollCatalog
    {
        public int SchemaVersion, ModelType, RideVersion;
        public Dictionary<string, float> SpeedMultipliers = new();
        public List<string> NoFlyMaps = new();
        public Dictionary<string, int> BaseClassic = new();
        public int[] DefaultMaleItems, DefaultFemaleItems;
        public List<PaperdollItemDef> Items = new();
        public List<PaperdollSuitDef> Suits = new();
        public List<PaperdollMountDef> V1Mounts = new();
        public List<PaperdollQiqiDef> QiqiForms = new();
        public List<PaperdollFollowPetDef> FollowPets = new();
        public List<PaperdollShootCardDef> ShootCards = new();
        public List<PaperdollMoodDef> Moods = new();
        public Dictionary<string, BlindBoxRarity> BlindBoxRarities = new();
        // Populated from installed manifests. Never serialized into a save.
        [Newtonsoft.Json.JsonIgnore] public readonly List<BlindBoxDecorDef> Decorations = new();
    }

    public sealed class PaperdollItemDef
    {
        public int Id, AvatarType, SuitId, FlyForm;
        public string SkinKey, Name, Desc, Cat, AvatarTypeName, Year;
        public bool CanFly, IsBase;
    }

    public sealed class PaperdollSuitDef
    {
        public int SuitId;
        public string Name;
        public int[] ItemIds;
        public bool CanFly;
    }

    public sealed class PaperdollMountDef
    {
        public int SkinId, OfficialPetId, LinkedUnitId;
        public string SkinKey, Name;
        public bool AutoUnlockByPet;
        // V1 ride IDs present in both the official pet dictionary and pet data.
        // Classification is independent of which pets the offline roster implements.
        public bool IsPetMount => UnlockUnitId > 0 || OfficialPetId is
            24 or 166 or 396 or 419 or 420 or 421 or 422 or 551 or 607 or 614 or 636 or 786 or 860 or
            880 or 895 or 913 or 927 or 970 or 990 or 991 or 1019 or 1039 or 1100 or 1102 or 1388 or 1416;

        // Official art IDs can collide with unrelated unit IDs in a local roster.
        public int UnlockUnitId => AutoUnlockByPet ? (LinkedUnitId > 0 ? LinkedUnitId : OfficialPetId) : 0;
        public bool Matches(int id) => id > 0 && UnlockUnitId == id;
    }

    public sealed class PaperdollQiqiDef
    {
        public int Id;
        public string SkinKey, Name, Desc;

        // The original catalog names include online membership tiers.
        public string DisplayName => Id switch
        {
            30001 => "经典奇奇",
            30002 => "蓝翼奇奇",
            30003 => "金翼奇奇",
            30004 => "皇冠奇奇",
            _ => Name
        };
    }

    public sealed class PaperdollFollowPetDef
    {
        public int SkinId, OfficialPetId, UnitId;
        public string SkinKey, Name;
    }

    public sealed class PaperdollShootCardDef
    {
        public int Id;
        public string Key, Name, Icon, Beam, Bump, HitMovie, EffectKind;
    }

    public sealed class PaperdollMoodDef
    {
        public int Id;
        public string Name, Asset;
    }

    public sealed class PaperdollSkinMeta
    {
        public int Id, SheetWidth, SheetHeight;
        public int Scale = 1;
        public string Image;
        public PaperdollSkinPart[] Parts;
    }

    public sealed class PaperdollSkinPart
    {
        public string No;
        public int Pos;
        public float[][][] Rows;
    }

    public sealed class PaperdollSkinViewMeta
    {
        public int Id, SheetWidth, SheetHeight;
        public int Scale = 2;
        public string Image;
        public PaperdollSkinViewPart[] Parts;
    }

    public sealed class PaperdollSkinViewPart
    {
        public int No, Pos;
        public float[] Rect;
        public float Ox, Oy;
    }

    // ClothesFilterSetter and ClothAvatarTypes use the same order, except for
    // the hem (32) which belongs to the parent but has no submenu entry.
    public sealed class WardrobeFilter
    {
        public readonly string Name;
        public readonly int Type;
        public readonly WardrobeFilter[] Children;
        WardrobeFilter(string name, int type, params WardrobeFilter[] children)
        {
            Name = name;
            Type = type;
            Children = children;
        }

        public static readonly WardrobeFilter[] Menu =
        {
            new("全部", 0),
            new("头部", -1, new("头发", 1), new("帽子", 2), new("头饰", 3)),
            new("服装", 32, new("全身", 4), new("上装", 30), new("下装", 31)),
            new("足部", 5),
            new("手部", -1, new("右手手部", 6), new("左手手部", 7), new("左手腕部", 8),
                new("左手手型", 33), new("右手手型", 34)),
            new("背部", -1, new("翅膀", 9), new("豪车", 10), new("背饰", 11), new("装饰", 12), new("披风", 13)),
            new("配饰", -1, new("法阵", 14), new("标签", 15), new("脸部饰品", 16), new("跟随饰品", 17),
                new("浮空饰品", 18), new("上身饰品", 19), new("遛遛宠", 20)),
            new("脸妆", 21), new("背景", 22),
            new("前景", -1, new("封面", 23), new("卡签", 24), new("徽章", 25), new("特殊光效", 28),
                new("前景装饰", 26), new("前景饰品", 27), new("插画", 36)),
            new("当前穿戴", -2)
        };

        public bool Matches(PaperdollItemDef item, bool worn)
        {
            if (item.IsBase || item.AvatarType is 0 or 29 or 35 || item.Id is 2 or 5 or 6 or 7 or 9
                or (>= 3211 and <= 3217)) return false;
            if (Type == -2) return worn;
            return Type == 0 || Type == item.AvatarType || Children.Any(c => c.Type == item.AvatarType);
        }
    }

    public sealed class PaperdollMotion
    {
        // Local MovieClips inherit DocPlay's clock, regardless of the authoring SWF's FPS.
        public const int Fps = 25;
        public int Intro;
        public Track[] Tracks;
        public int[] Poster;

        public sealed class Track
        {
            // Atlas index, x, y, w, h, signed x/y relative to the actor (2x pixels).
            public int[][] Frames;
        }

        public int[] FrameAt(int track, int tick)
        {
            var frames = Tracks[track].Frames;
            if (Intro > 0 && track == 0) return tick < Intro ? frames[tick] : null;
            return tick < Intro ? null : frames[(tick - Intro) % frames.Length];
        }

        public static PaperdollMotion Parse(string json)
        {
            var clip = StrictJson.Read(json).ToObject<PaperdollMotion>();
            if (clip?.Tracks == null || clip.Tracks.Length == 0 || clip.Intro < 0 ||
                (clip.Poster != null && clip.Poster.Length != 4) ||
                clip.Tracks.Any(t => t?.Frames == null || t.Frames.Length == 0 ||
                    t.Frames.Any(f => f != null && (f.Length != 7 || f[0] < 0 || f[3] < 1 || f[4] < 1))) ||
                (clip.Intro > 0 && (clip.Tracks.Length < 2 || clip.Tracks[0].Frames.Length != clip.Intro)))
                throw new FormatException("无效的高清装扮动画");
            return clip;
        }
    }

    public static class PaperdollCatalogReader
    {
        public static PaperdollCatalog Parse(string json)
        {
            var c = StrictJson.Read(json).ToObject<PaperdollCatalog>();
            if (c == null || c.ModelType != 0 || c.RideVersion != 1 || c.BaseClassic.Count == 0)
                throw new FormatException("无效的经典纸片人目录");
            // Some legacy packs mark a body placeholder (e.g. #9, pos 39) as collectible.
            foreach (var item in c.Items)
                if (item.AvatarType == 0) item.IsBase = true;
            return c;
        }

        public static PaperdollSkinMeta ParseSkinMeta(string json)
        {
            var skin = StrictJson.Read(json).ToObject<PaperdollSkinMeta>();
            if (skin?.Parts == null || skin.Parts.Any(p => p.Pos < 0 || p.Pos > 62 ||
                p.Rows == null || p.Rows.Any(row => row == null || row.Any(cell => cell != null && cell.Length != 6))))
                throw new FormatException("无效的纸片人图层");
            if (skin.Scale < 1) skin.Scale = 1;
            return skin;
        }

        public static PaperdollSkinViewMeta ParseSkinViewMeta(string json)
        {
            var sv = StrictJson.Read(json).ToObject<PaperdollSkinViewMeta>();
            if (sv?.Parts == null || sv.Parts.Any(p => p.Pos < 0 || p.Pos > 62 || p.Rect == null || p.Rect.Length != 4))
                throw new FormatException("无效的高清形象图鉴图层");
            if (sv.Scale < 1) sv.Scale = 2;
            return sv;
        }
    }
}
