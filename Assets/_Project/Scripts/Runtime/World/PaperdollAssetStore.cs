using Aoqi.Data;
using UnityEngine;
using System.Collections.Generic;
using System.IO;
using Aoqi.Runtime.Flow;

namespace Aoqi.Runtime.World
{
    public sealed class PaperdollAssetStore : MonoBehaviour
    {
        public sealed class Strip
        {
            public Sprite[] Frames;
            public int Fps;
            public Sprite At(float seconds) => Frames[(int)(seconds * Fps) % Frames.Length];
        }

        [System.Serializable]
        sealed class StripInfo
        {
            public int frames = 1, frameWidth = 0, frameHeight = 0, fps = 12;
        }

        readonly Dictionary<int, PaperdollSkinMeta> skins = new();
        readonly Dictionary<int, PaperdollSkinViewMeta> skinViews = new();
        readonly Dictionary<PaperdollSkinViewPart, PaperdollMotion> motions = new();
        readonly Dictionary<float[], Sprite> cells = new();
        readonly Dictionary<PaperdollSkinViewPart, Sprite> svCells = new();
        readonly Dictionary<string, Texture2D> textures = new();
        readonly Dictionary<(Texture2D, Rect, Vector2, float, Vector4), Sprite> sprites = new();
        readonly Dictionary<string, Strip> strips = new();
        string root;
        PaperdollCatalog catalog;

        public PaperdollCatalog Catalog
        {
            get
            {
                if (root != null) return catalog;
                root = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "paperdoll");
                string path = Path.Combine(root, "paperdoll_catalog.json");
                if (File.Exists(path)) catalog = PaperdollCatalogReader.Parse(File.ReadAllText(path));
                return catalog;
            }
        }

        public string ReadText(string relativePath)
        {
            if (Catalog == null || string.IsNullOrEmpty(relativePath)) return null;
            string full = Path.Combine(root, relativePath);
            return File.Exists(full) ? File.ReadAllText(full) : null;
        }

        public PaperdollSkinMeta Skin(int id)
        {
            if (skins.TryGetValue(id, out var skin)) return skin;
            if (Catalog == null) return null;
            var file = Path.Combine(root, "skins", $"a{id:D6}.json");
            return skins[id] = File.Exists(file) ? PaperdollCatalogReader.ParseSkinMeta(File.ReadAllText(file)) : null;
        }

        public PaperdollSkinViewMeta SkinView(int id)
        {
            if (skinViews.TryGetValue(id, out var sv)) return sv;
            if (Catalog == null) return null;
            var file = Path.Combine(root, "skinviews", $"a{id:D6}.json");
            return skinViews[id] = File.Exists(file) ? PaperdollCatalogReader.ParseSkinViewMeta(File.ReadAllText(file)) : null;
        }

        internal string MotionPath(PaperdollSkinViewMeta sv, PaperdollSkinViewPart part) =>
            Path.Combine(root, "skinmotion", $"a{sv.Id:D6}_{part.No}");

        internal PaperdollMotion MotionFor(PaperdollSkinViewMeta sv, PaperdollSkinViewPart part)
        {
            if (motions.TryGetValue(part, out var clip)) return clip;
            string file = MotionPath(sv, part) + ".json";
            if (!File.Exists(file)) return motions[part] = null;
            clip = PaperdollMotion.Parse(File.ReadAllText(file));
            if (clip.Poster != null && !File.Exists(MotionPath(sv, part) + "_pose.png")) clip.Poster = null;
            return motions[part] = clip;
        }

        public Sprite SkinViewPart(PaperdollSkinViewMeta sv, PaperdollSkinViewPart part, out Vector2 flashOffset)
        {
            var pose = MotionFor(sv, part)?.Poster;
            flashOffset = pose == null ? new Vector2(part.Ox, -part.Oy) : new Vector2(pose[0], -pose[1]) * .5f;
            if (!svCells.TryGetValue(part, out var sprite))
            {
                var r = part.Rect;
                // Keep 100 ppu so sprite.rect.size equals exact 2x HD canvas pixels (zero blur!)
                svCells[part] = sprite = pose == null
                    ? Slice("skinviews/" + sv.Image, new Rect(r[0], r[1], r[2], r[3]), Vector2.up, 100f)
                    : Slice($"skinmotion/a{sv.Id:D6}_{part.No}_pose.png", pivot: Vector2.up);
            }
            return sprite;
        }

        Texture2D Texture(string path)
        {
            if (textures.TryGetValue(path, out var tex)) return tex;
            if (Catalog == null || !File.Exists(Path.Combine(root, path))) return null;
            tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            textures[path] = tex;
            tex.LoadImage(File.ReadAllBytes(Path.Combine(root, path)), true);
            return tex;
        }

        // Rect uses top-left PNG coordinates. Pivot uses Unity normalized coordinates.
        public Sprite Slice(string path, Rect? rect = null, Vector2? pivot = null, float ppu = 100f, Vector4? border = null)
        {
            var tex = Texture(path);
            if (!tex) return null;
            Rect r = rect ?? new Rect(0, 0, tex.width, tex.height);
            r.y = tex.height - r.y - r.height;
            var anchor = pivot ?? Vector2.one * .5f;
            var pad = border ?? Vector4.zero;
            var key = (tex, r, anchor, ppu, pad);
            if (!sprites.TryGetValue(key, out var sprite))
                sprites[key] = sprite = Sprite.Create(tex, r, anchor, ppu, 0, SpriteMeshType.FullRect, pad);
            return sprite;
        }

        public Sprite Cell(PaperdollSkinMeta skin, PaperdollSkinPart part, int row, int col, out Vector3 offset)
        {
            offset = Vector3.zero;
            if (row >= part.Rows.Length) row = part.Rows.Length == 1 ? 0 : row % 2;
            var frames = part.Rows[row];
            var c = frames[col % frames.Length];
            if (c == null) return null;
            offset = new Vector3(c[4], -c[5]) * .01f;
            if (!cells.TryGetValue(c, out var sprite))
            {
                float ppu = 100f * Mathf.Max(1, skin.Scale);
                cells[c] = sprite = Slice("skins/" + skin.Image, new Rect(c[0], c[1], c[2], c[3]), Vector2.up, ppu);
            }
            return sprite;
        }

        public Strip Frames(string path)
        {
            if (strips.TryGetValue(path, out var strip)) return strip;
            if (Catalog == null) return null;
            string file = Path.Combine(root, path + ".json");
            if (!File.Exists(file)) return null;
            var info = JsonUtility.FromJson<StripInfo>(File.ReadAllText(file));
            strip = new Strip { Frames = new Sprite[info.frames], Fps = info.fps };
            for (int i = 0; i < info.frames; i++)
                strip.Frames[i] = Slice(path + ".png", new Rect(i * info.frameWidth, 0, info.frameWidth, info.frameHeight));
            return strips[path] = strip;
        }

        void OnDestroy()
        {
            foreach (var sprite in sprites.Values) Destroy(sprite);
            foreach (var texture in textures.Values) Destroy(texture);
        }
    }
}
