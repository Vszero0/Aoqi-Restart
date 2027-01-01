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
        public bool Matches(int id) => id > 0 && (LinkedUnitId == id || OfficialPetId == id);
    }

    public sealed class PaperdollQiqiDef
    {
        public int Id;
        public string SkinKey, Name, Desc;
    }

    public sealed class PaperdollFollowPetDef
    {
        public int SkinId, OfficialPetId, UnitId;
        public string SkinKey, Name;
    }

    public sealed class PaperdollShootCardDef
    {
        public int Id;
        public string Key, Name, Icon, Beam, Bump;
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
