using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BoothSaber.EditorTools
{
    /// <summary>Where a company's files live, and how brands are created and listed.</summary>
    public static class BrandFolders
    {
        public const string Root = "Assets/_Project/Brands";
        public const string DefaultFolder = "_Default";
        public const string CatalogPath = "Assets/_Project/Resources/" + BrandCatalog.ResourceName + ".asset";

        [InitializeOnLoadMethod]
        static void EnsureOnLoad() => EditorApplication.delayCall += () => { if (!File.Exists(CatalogPath)) SyncCatalog(); };

        /// <summary>Every brand in the project, the default one first.</summary>
        public static List<BrandPack> All()
        {
            var list = new List<BrandPack>();
            foreach (var g in AssetDatabase.FindAssets("t:BrandPack", new[] { Root }))
            {
                var b = AssetDatabase.LoadAssetAtPath<BrandPack>(AssetDatabase.GUIDToAssetPath(g));
                if (b) list.Add(b);
            }
            list.Sort((a, b) => IsDefault(a) != IsDefault(b) ? (IsDefault(a) ? -1 : 1) : string.Compare(a.brandName, b.brandName, System.StringComparison.OrdinalIgnoreCase));
            return list;
        }

        public static string FolderOf(BrandPack b) => Path.GetDirectoryName(AssetDatabase.GetAssetPath(b)).Replace('\\', '/');
        /// <summary>Folder name, also used in build file names ("Acme").</summary>
        public static string Company(BrandPack b) => Path.GetFileName(FolderOf(b));
        public static bool IsDefault(BrandPack b) => Company(b) == DefaultFolder;

        public static BrandPack Find(string name)
        {
            foreach (var b in All())
                if (Same(Company(b), name) || Same(b.brandId, name) || Same(b.brandName, name)) return b;
            return null;
        }

        static bool Same(string a, string b) => string.Equals(a, b, System.StringComparison.OrdinalIgnoreCase);

        public static BrandCatalog Catalog()
        {
            var c = AssetDatabase.LoadAssetAtPath<BrandCatalog>(CatalogPath);
            if (c) return c;
            Directory.CreateDirectory(Path.GetDirectoryName(CatalogPath));
            c = ScriptableObject.CreateInstance<BrandCatalog>();
            AssetDatabase.CreateAsset(c, CatalogPath);
            return c;
        }

        public static void SetCatalog(IEnumerable<BrandPack> brands)
        {
            var c = Catalog();
            c.brands = new List<BrandPack>(brands);
            EditorUtility.SetDirty(c);
            AssetDatabase.SaveAssetIfDirty(c);
        }

        /// <summary>In the editor the catalog lists every brand, so any of them can be tested.</summary>
        public static void SyncCatalog() => SetCatalog(All());

        /// <summary>New company folder, copied from the default brand (which has no logo or models of its own).</summary>
        public static BrandPack Create(string companyName)
        {
            companyName = (companyName ?? "").Trim();
            string folder = SafeName(companyName);
            if (folder.Length == 0) throw new System.ArgumentException("Type the company's name first.");
            string dir = Root + "/" + folder;
            if (Directory.Exists(dir)) throw new System.ArgumentException($"There is already a brand folder called {folder}.");
            foreach (var sub in new[] { "models", "music", "sfx", "env" }) Directory.CreateDirectory(dir + "/" + sub);

            var template = AssetDatabase.LoadAssetAtPath<BrandPack>($"{Root}/{DefaultFolder}/{DefaultFolder}.asset");
            var b = template ? Object.Instantiate(template) : ScriptableObject.CreateInstance<BrandPack>();
            b.name = folder;
            b.brandName = companyName;
            b.brandId = BrandPack.CleanSuffix(companyName);
            if (b.brandId.Length == 0) b.brandId = "brand" + Mathf.Abs(companyName.GetHashCode() % 100000);
            b.displayName = "";
            b.packageSuffix = b.brandId;
            b.playlist = new BrandSong[0];
            AssetDatabase.CreateAsset(b, $"{dir}/{folder}.asset");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            SyncCatalog();
            return b;
        }

        public static string SafeName(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in s ?? "") if (char.IsLetterOrDigit(c) && c < 128 || c == '-') sb.Append(c);
            return sb.ToString();
        }

        /// <summary>Copy a file into the brand's folder (unless it is already there) and return its asset path.</summary>
        public static string Bring(BrandPack b, string sourcePath, string relativeName)
        {
            string dest = FolderOf(b) + "/" + relativeName;
            if (Path.GetFullPath(sourcePath) != Path.GetFullPath(dest))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Copy(sourcePath, dest, true);
            }
            AssetDatabase.ImportAsset(dest, ImportAssetOptions.ForceUpdate);
            return dest;
        }

        // ---------------------------------------------------------------- songs

        static List<string> SongDirs(string musicDir)
        {
            var list = new List<string>();
            if (!Directory.Exists(musicDir)) return list;
            foreach (var d in Directory.GetDirectories(musicDir))
                if (File.Exists(d + "/Info.dat") || File.Exists(d + "/info.dat")) list.Add(d.Replace('\\', '/'));
            list.Sort(System.StringComparer.OrdinalIgnoreCase);
            return list;
        }

        public static List<string> OwnSongs(BrandPack b) => SongDirs(FolderOf(b) + "/music");

        /// <summary>
        /// Folders of the songs that ship with a brand: its playlist (own songs or default ones), else all of its own
        /// songs, else the default tracks.
        /// </summary>
        public static List<string> SongsFor(BrandPack b)
        {
            var own = OwnSongs(b);
            var defaults = SongDirs($"{Root}/{DefaultFolder}/music");
            var list = new List<string>();
            if (b.playlist != null)
                foreach (var p in b.playlist)
                {
                    if (p == null || string.IsNullOrEmpty(p.songId)) continue;
                    var hit = own.Find(d => Same(Path.GetFileName(d), p.songId)) ?? defaults.Find(d => Same(Path.GetFileName(d), p.songId));
                    if (hit != null && !list.Contains(hit)) list.Add(hit);
                }
            if (list.Count > 0) return list;
            return own.Count > 0 ? own : defaults;
        }
    }
}
