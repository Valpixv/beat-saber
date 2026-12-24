using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace BoothSaber.EditorTools
{
    [Flags] public enum BrandTarget { Quest = 1, PC = 2, Both = 3 }

    /// <summary>Everything a build changes in the project, saved to disk so even an editor crash can't leave a client's name behind.</summary>
    [Serializable]
    class ProjectSnapshot
    {
        const string File_ = "Library/BrandBuilder_restore.json";
        const string Busy = "BoothSaber.BrandBuilder.busy";

        public string product, androidId, pcId, version;
        public int versionCode;
        public List<string> catalog = new List<string>(), androidIcons = new List<string>(), pcIcons = new List<string>();
        public bool customKeystore;

        [InitializeOnLoadMethod]
        static void RecoverAfterCrash()
        {
            // SessionState survives script reloads during a build but not an editor restart.
            if (!File.Exists(File_) || SessionState.GetBool(Busy, false)) return;
            EditorApplication.delayCall += () =>
            {
                Debug.LogWarning("[BrandBuilder] The last build was interrupted; restoring the project settings.");
                JsonUtility.FromJson<ProjectSnapshot>(File.ReadAllText(File_)).Restore();
            };
        }

        public static ProjectSnapshot Take()
        {
            var s = new ProjectSnapshot
            {
                product = PlayerSettings.productName,
                androidId = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android),
                pcId = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Standalone),
                version = PlayerSettings.bundleVersion,
                versionCode = PlayerSettings.Android.bundleVersionCode,
                customKeystore = PlayerSettings.Android.useCustomKeystore,
                androidIcons = Paths(PlayerSettings.GetIcons(NamedBuildTarget.Android, IconKind.Any)),
                pcIcons = Paths(PlayerSettings.GetIcons(NamedBuildTarget.Standalone, IconKind.Any))
            };
            foreach (var b in BrandFolders.Catalog().brands) if (b) s.catalog.Add(AssetDatabase.GetAssetPath(b));
            File.WriteAllText(File_, JsonUtility.ToJson(s, true));
            SessionState.SetBool(Busy, true);
            return s;
        }

        static List<string> Paths(Texture2D[] t)
        {
            var l = new List<string>();
            foreach (var x in t) l.Add(x ? AssetDatabase.GetAssetPath(x) : "");
            return l;
        }

        static Texture2D[] Textures(List<string> p) => p.ConvertAll(x => string.IsNullOrEmpty(x) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(x)).ToArray();

        public void Restore()
        {
            PlayerSettings.productName = product;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, androidId);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, pcId);
            PlayerSettings.bundleVersion = version;
            PlayerSettings.Android.bundleVersionCode = versionCode;
            PlayerSettings.Android.useCustomKeystore = customKeystore;
            PlayerSettings.SetIcons(NamedBuildTarget.Android, Textures(androidIcons), IconKind.Any);
            PlayerSettings.SetIcons(NamedBuildTarget.Standalone, Textures(pcIcons), IconKind.Any);
            BrandFolders.SetCatalog(catalog.ConvertAll(AssetDatabase.LoadAssetAtPath<BrandPack>).FindAll(b => b));
            AssetDatabase.SaveAssets();
            File.Delete(File_);
            SessionState.SetBool(Busy, false);
        }
    }

    /// <summary>
    /// One company, one click: applies its name, package id, icon and version, builds with only that company's files
    /// inside, writes build_info.json, and puts the project back as it was.
    /// </summary>
    public static class BrandBuilder
    {
        [Serializable]
        public class BuildInfo
        {
            public string company, app, packageId, target, version, builtAt, unity, signing;
            public int versionCode;
            public float sizeMB;
            public string[] songs, brandAssets, warnings;
        }

        /// <summary>
        /// Unity.exe -batchmode -quit -projectPath ... -executeMethod BoothSaber.EditorTools.BrandBuilder.BuildFromCommandLine
        /// -brand Acme -target quest|pc|both [-dev]. "-brand all" makes the sales showcase with every brand.
        /// </summary>
        public static void BuildFromCommandLine()
        {
            string name = Arg("-brand"), t = (Arg("-target") ?? "quest").ToLowerInvariant();
            var target = t == "both" ? BrandTarget.Both : t == "pc" ? BrandTarget.PC : BrandTarget.Quest;
            bool ok;
            if (name == "all") ok = BuildShowcase(target);
            else
            {
                var b = BrandFolders.Find(name ?? BrandFolders.DefaultFolder);
                if (!b) { Debug.LogError($"[BrandBuilder] No brand called '{name}'."); EditorApplication.Exit(1); return; }
                ok = Build(new List<BrandPack> { b }, b, target, HasArg("-dev"));
            }
            if (!ok) EditorApplication.Exit(1);
        }

        static string Arg(string key)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, key);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        static bool HasArg(string key) => Array.IndexOf(Environment.GetCommandLineArgs(), key) >= 0;

        public static bool BuildShowcase(BrandTarget target)
        {
            var all = BrandFolders.All();
            return Build(all, all[0], target, false, "Showcase");
        }

        /// <summary>Builds one app holding the given brands, named after 'lead'. Returns false if anything failed.</summary>
        public static bool Build(List<BrandPack> brands, BrandPack lead, BrandTarget targets, bool dev = false, string label = null)
        {
            var warnings = new List<string>();
            foreach (var b in brands)
                foreach (var i in BrandValidator.Check(b))
                {
                    // Placeholder brands may sit in the internal showcase, but never in a client's build.
                    if (i.error && label == null) { Debug.LogError($"[BrandBuilder] {b.brandName}: {i.text}"); warnings.Add("ERROR " + i.text); }
                    else warnings.Add(i.text);
                }
            if (warnings.Exists(w => w.StartsWith("ERROR "))) { Debug.LogError("[BrandBuilder] Not built. Fix the errors above first."); return false; }

            // Opening the scene unloads assets nothing in it uses, which kills our brand references: keep the paths and reload.
            var paths = brands.ConvertAll(AssetDatabase.GetAssetPath);
            string leadPath = AssetDatabase.GetAssetPath(lead);
            var folders = brands.ConvertAll(b => BrandFolders.FolderOf(b) + "/");
            ProjectSetup.Run();
            brands = paths.ConvertAll(AssetDatabase.LoadAssetAtPath<BrandPack>);
            lead = AssetDatabase.LoadAssetAtPath<BrandPack>(leadPath);
            var before = ProjectSnapshot.Take();
            bool ok = true;
            try
            {
                string company = label ?? BrandFolders.Company(lead).TrimStart('_');
                string app = label != null ? "Booth Saber Showcase" : lead.DisplayName;
                string id = label != null ? "com.boothsaber.showcase" : lead.PackageId;
                var now = DateTime.Now;
                PlayerSettings.productName = app;
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, id);
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, id);
                PlayerSettings.bundleVersion = "3.0." + now.ToString("yyMMdd");
                PlayerSettings.Android.bundleVersionCode = (int)(DateTime.UtcNow - new DateTime(2025, 1, 1)).TotalMinutes; // always goes up
                if (lead.appIcon)
                    foreach (var nt in new[] { NamedBuildTarget.Android, NamedBuildTarget.Standalone })
                    {
                        var icons = new Texture2D[PlayerSettings.GetIconSizes(nt, IconKind.Any).Length];
                        for (int i = 0; i < icons.Length; i++) icons[i] = lead.appIcon;
                        PlayerSettings.SetIcons(nt, icons, IconKind.Any);
                    }
                BrandFolders.SetCatalog(brands);
                StagedSongs.Set(brands);

                // PC first: it doesn't need a platform switch from the usual editor state.
                if ((targets & BrandTarget.PC) != 0) ok &= One(folders, company, app, id, BuildTarget.StandaloneWindows64, now, dev, warnings);
                if (ok && (targets & BrandTarget.Quest) != 0) ok &= One(folders, company, app, id, BuildTarget.Android, now, dev, warnings);
            }
            catch (Exception ex) { Debug.LogException(ex); ok = false; }
            finally
            {
                StagedSongs.Set(null);
                before.Restore();
            }
            return ok;
        }

        static bool One(List<string> folders, string company, string app, string id, BuildTarget target, DateTime now, bool dev, List<string> warnings)
        {
            bool quest = target == BuildTarget.Android;
            string dir = "Builds/" + company, stem = $"BoothSaber_{company}_{now:yyyyMMdd}_" + (quest ? "Quest" : "PC");
            string outPath = quest ? $"{dir}/{stem}.apk" : $"{dir}/{stem}/{BrandFolders.SafeName(app)}.exe";
            Directory.CreateDirectory(Path.GetDirectoryName(outPath));

            // Proof that no other company's files are inside: everything the scene and Resources can reach.
            var assets = new List<string>();
            foreach (var p in AssetDatabase.GetDependencies(new[] { ProjectSetup.ScenePath, BrandFolders.CatalogPath }, true))
                if (p.StartsWith(BrandFolders.Root + "/")) assets.Add(p);
            foreach (var s in StagedSongs.Folders) assets.Add(s + "/");
            assets.Sort();
            foreach (var p in assets)
            {
                bool mine = p.StartsWith($"{BrandFolders.Root}/{BrandFolders.DefaultFolder}/") || folders.Exists(p.StartsWith);
                if (!mine) { Debug.LogError($"[BrandBuilder] {p} belongs to another company. Copy the file into this brand's own folder. Not built."); return false; }
            }

            string signing = quest ? Sign() : "none";
            if (quest) EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ProjectSetup.ScenePath },
                locationPathName = outPath,
                target = target,
                options = dev ? BuildOptions.Development : BuildOptions.None,
                extraScriptingDefines = quest ? new string[0] : new[] { "BOOTH_MOTION" }
            });
            var sum = report.summary;
            if (sum.result != BuildResult.Succeeded) { Debug.LogError($"[BrandBuilder] {stem}: {sum.result}, {sum.totalErrors} errors."); return false; }

            float mb = (quest ? new FileInfo(outPath).Length : FolderSize(Path.GetDirectoryName(outPath))) / 1048576f;
            var info = new BuildInfo
            {
                company = company, app = app, packageId = id, target = quest ? "Quest" : "PC", version = PlayerSettings.bundleVersion,
                versionCode = PlayerSettings.Android.bundleVersionCode, builtAt = now.ToString("yyyy-MM-dd HH:mm"), unity = Application.unityVersion,
                signing = signing, sizeMB = Mathf.Round(mb * 10f) / 10f,
                songs = StagedSongs.Folders.ConvertAll(Path.GetFileName).ToArray(), brandAssets = assets.ToArray(), warnings = warnings.ToArray()
            };
            File.WriteAllText($"{dir}/{stem}_build_info.json", JsonUtility.ToJson(info, true));
            Debug.Log($"[BrandBuilder] Built {outPath} ({info.sizeMB} MB)");
            return true;
        }

        static long FolderSize(string dir)
        {
            long n = 0;
            foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) n += new FileInfo(f).Length;
            return n;
        }

        /// <summary>
        /// Release key from environment variables, so it never sits in the project: BOOTHSABER_KEYSTORE (path),
        /// BOOTHSABER_KEYSTORE_PASS, BOOTHSABER_KEY_ALIAS, BOOTHSABER_KEY_PASS. Without them Unity's debug key is used.
        /// </summary>
        static string Sign()
        {
            string ks = Environment.GetEnvironmentVariable("BOOTHSABER_KEYSTORE");
            bool use = !string.IsNullOrEmpty(ks) && File.Exists(ks);
            PlayerSettings.Android.useCustomKeystore = use;
            if (!use) return "debug key (fine for sideloading; updates must be built on this PC)";
            PlayerSettings.Android.keystoreName = ks;
            PlayerSettings.Android.keystorePass = Environment.GetEnvironmentVariable("BOOTHSABER_KEYSTORE_PASS");
            PlayerSettings.Android.keyaliasName = Environment.GetEnvironmentVariable("BOOTHSABER_KEY_ALIAS");
            PlayerSettings.Android.keyaliasPass = Environment.GetEnvironmentVariable("BOOTHSABER_KEY_PASS");
            return "release key";
        }
    }

    /// <summary>
    /// Adds the included brands' songs to the build's StreamingAssets/Songs without copying anything into the project,
    /// plus the index.json the game needs because files inside an APK can't be listed.
    /// </summary>
    public class StagedSongs : BuildPlayerProcessor
    {
        const string Key = "BoothSaber.StagedSongs"; // SessionState: survives the script reload of a platform switch

        public static List<string> Folders
        {
            get
            {
                var s = SessionState.GetString(Key, "");
                return s.Length == 0 ? new List<string>() : new List<string>(s.Split('|'));
            }
        }

        public static void Set(List<BrandPack> brands)
        {
            var list = new List<string>();
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (brands != null)
                foreach (var b in brands)
                    foreach (var d in BrandFolders.SongsFor(b))
                    {
                        if (list.Contains(d)) continue;
                        if (!ids.Add(Path.GetFileName(d))) throw new Exception($"Two brands have a song folder called {Path.GetFileName(d)}. Rename one of them.");
                        list.Add(d);
                    }
            SessionState.SetString(Key, string.Join("|", list));
        }

        public override void PrepareForBuild(BuildPlayerContext ctx)
        {
            var folders = Folders;
            if (folders.Count == 0) // built from Unity's own Build window: ship what the catalog lists
            {
                Set(BrandFolders.Catalog().brands.FindAll(b => b));
                folders = Folders;
                Set(null);
            }
            foreach (var d in folders)
                foreach (var f in Directory.GetFiles(d))
                    if (!f.EndsWith(".meta")) ctx.AddAdditionalPathToStreamingAssets(Path.GetFullPath(f), $"Songs/{Path.GetFileName(d)}/{Path.GetFileName(f)}");
            string index = Path.GetFullPath("Library/BoothSaber_song_index.json");
            File.WriteAllText(index, JsonUtility.ToJson(new SongIndex { folders = folders.ConvertAll(Path.GetFileName).ToArray() }, true));
            ctx.AddAdditionalPathToStreamingAssets(index, "Songs/index.json");
            Debug.Log("[BrandBuilder] Songs in this build: " + string.Join(", ", folders.ConvertAll(Path.GetFileName)));
        }
    }
}
