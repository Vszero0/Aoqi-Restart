using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using static Aoqi.Data.StrictJson;

namespace Aoqi.Data
{
    public sealed class ManifestFile
    {
        public string Path { get; }
        public int Bytes { get; }
        public string Sha256 { get; }
        internal ManifestFile(string path, int bytes, string hash) => (Path, Bytes, Sha256) = (path, bytes, hash);
    }

    public sealed class Manifest
    {
        public int Schema => 1;
        public string Pack { get; }
        public IReadOnlyList<ManifestFile> Files { get; }
        internal Manifest(string pack, List<ManifestFile> files) => (Pack, Files) = (pack, files.AsReadOnly());
    }

    public static class ManifestReader
    {
        public const int MaxFileBytes = 32 * 1024 * 1024;
        public const int MaxImageSide = 4096;

        private static bool ValidSegment(string segment) => segment.Length != 0 && !segment.EndsWith(".", StringComparison.Ordinal)
            && !segment.EndsWith(" ", StringComparison.Ordinal) && !segment.Any(char.IsControl)
            && segment.IndexOfAny("\\/:*?\"<>|".ToCharArray()) < 0
            && !Regex.IsMatch(segment, @"^(?:con|prn|aux|nul|com[1-9]|lpt[1-9]) *(?:\.|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static Manifest Parse(string json)
        {
            var root = Object(Read(json), "schema", "pack", "files");
            Number(Field(root, "schema"), 1, 1);
            string pack = Text(Field(root, "pack"));
            if (!ValidSegment(pack)) throw Error(root["pack"], "unsafe pack id");
            var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var files = new List<ManifestFile>();
            foreach (var entry in List(Field(root, "files"), 0, int.MaxValue))
            {
                var file = Object(entry, "path", "bytes", "sha256");
                string path = Text(Field(file, "path"));
                string prefix = "";
                foreach (string part in path.Split('/'))
                {
                    if (!ValidSegment(part)) throw Error(file["path"], "unsafe relative path");
                    prefix = prefix == "" ? part : prefix + "/" + part;
                    bool leaf = prefix == path;
                    if (paths.TryGetValue(prefix, out string directory) && (leaf || directory != prefix))
                        throw Error(file["path"], "duplicate or conflicting path");
                    paths[prefix] = leaf ? null : prefix;
                }
                string hash = Text(Field(file, "sha256"));
                if (!Regex.IsMatch(hash, @"\A[0-9a-fA-F]{64}\z")) throw Error(file["sha256"], "invalid SHA-256");
                files.Add(new ManifestFile(path, Number(Field(file, "bytes"), 0, MaxFileBytes), hash));
            }
            return new Manifest(pack, files);
        }

        public static IReadOnlyList<Manifest> Candidates(Manifest basePack, IEnumerable<Manifest> mods)
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "base" };
            if (basePack != null && basePack.Pack != "base") throw new ArgumentException(nameof(basePack));
            var ordered = new List<Manifest>();
            if (basePack != null) ordered.Add(basePack);
            foreach (var mod in mods)
            {
                if (mod == null || !ids.Add(mod.Pack)) throw new ArgumentException("Duplicate or missing mod");
                ordered.Add(mod);
            }
            ordered.Reverse();
            return ordered.AsReadOnly();
        }
    }
}
