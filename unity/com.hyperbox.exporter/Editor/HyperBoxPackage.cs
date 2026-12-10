using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace HyperBox.Export
{
    /// <summary>
    /// A .hyperbox package: one file holding a film and everything it uses, for HyperBox Web
    /// (drag it onto the browser window, or File → Open). A zip with:
    ///   hyperbox.json   {"format": "hyperbox-package/1", "film": "film.json"}
    ///   film.json       the film document; its relative paths are relative to the package root
    ///   models/…        the GLB models, textures and sky images the film refers to
    /// Pure C# (no UnityEngine), so the .NET tests can check it.
    /// </summary>
    public static class HyperBoxPackage
    {
        public const string Format = "hyperbox-package/1";
        public const string Extension = ".hyperbox";

        /// <summary>Writes a package of a film exported into a folder: the film file plus the files
        /// it was written with (paths relative to the folder). Returns the package path.</summary>
        public static string Write(string filmPath, IEnumerable<string> relativeFiles, string packagePath = null)
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(filmPath));
            packagePath ??= Path.Combine(folder, Path.GetFileName(filmPath).Replace(".film.json", "") + Extension);
            if (File.Exists(packagePath)) File.Delete(packagePath);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var zip = ZipFile.Open(packagePath, ZipArchiveMode.Create))
            {
                AddText(zip, "hyperbox.json", "{\"format\": \"" + Format + "\", \"film\": \"film.json\"}\n");
                zip.CreateEntryFromFile(filmPath, "film.json", CompressionLevel.Optimal);
                foreach (var rel in relativeFiles)
                {
                    if (string.IsNullOrEmpty(rel)) continue;
                    var entry = rel.Replace('\\', '/').TrimStart('/');
                    if (entry.Contains("..") || !seen.Add(entry)) continue;
                    var full = Path.Combine(folder, entry);
                    if (!File.Exists(full)) continue;
                    // Models and images are already compressed: store them, which is much faster.
                    var ext = Path.GetExtension(entry).ToLowerInvariant();
                    var level = ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".webp" ? CompressionLevel.NoCompression : CompressionLevel.Fastest;
                    zip.CreateEntryFromFile(full, entry, level);
                }
            }
            return packagePath;
        }

        static void AddText(ZipArchive zip, string name, string text)
        {
            var e = zip.CreateEntry(name, CompressionLevel.Optimal);
            using (var s = e.Open())
            {
                var bytes = Encoding.UTF8.GetBytes(text);
                s.Write(bytes, 0, bytes.Length);
            }
        }
    }
}
