using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BoothSaber.EditorTools
{
    /// <summary>
    /// Booth Saber ▸ Brand Wizard: everything needed to turn a company's logo into an app, top to bottom on one page.
    /// </summary>
    public class BrandWizard : EditorWindow
    {
        List<BrandPack> brands = new List<BrandPack>();
        BrandPack brand;
        SerializedObject so;
        string newName = "";
        Vector2 scroll;
        List<BrandValidator.Issue> issues;
        readonly List<string> notes = new List<string>();
        BrandTarget target = BrandTarget.Quest;
        bool more;
        System.Action pending;

        [MenuItem("Booth Saber/Brand Wizard", priority = 0)]
        public static void Open()
        {
            var w = GetWindow<BrandWizard>("Brand Wizard");
            w.minSize = new Vector2(440, 560);
        }

        void OnEnable() => Reload(brand);
        void OnFocus() { if (!brand) Reload(null); }

        void Reload(BrandPack select)
        {
            brands = BrandFolders.All();
            Select(select ? select : brands.Count > 0 ? brands[0] : null);
        }

        void Select(BrandPack b)
        {
            brand = b;
            so = b ? new SerializedObject(b) : null;
            issues = null;
            notes.Clear();
        }

        void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUIUtility.labelWidth = 150;

            Title("Company");
            using (new EditorGUILayout.HorizontalScope())
            {
                int i = brands.IndexOf(brand);
                int n = EditorGUILayout.Popup("Working on", i, brands.ConvertAll(b => b ? b.brandName : "?").ToArray());
                if (n != i && n >= 0) Select(brands[n]);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                newName = EditorGUILayout.TextField("New company", newName);
                using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(newName)))
                    if (GUILayout.Button("Create", GUILayout.Width(80)))
                        pending = () => { var b = BrandFolders.Create(newName); newName = ""; Reload(b); GUI.FocusControl(null); };
            }

            if (so != null && brand)
            {
                so.Update();
                Look();
                Models();
                World();
                Music();
                Booth();
                if (so.ApplyModifiedProperties()) issues = null;
                Ship();
            }
            EditorGUILayout.EndScrollView();

            if (pending != null && Event.current.type == EventType.Repaint)
            {
                // Run after the layout pass: imports and builds reload assets under the window.
                var p = pending;
                pending = null;
                EditorApplication.delayCall += () =>
                {
                    try { p(); }
                    catch (System.Exception ex) { EditorUtility.DisplayDialog("Brand Wizard", ex.Message, "OK"); Debug.LogException(ex); }
                    Repaint();
                };
            }
        }

        static void Title(string t)
        {
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField(t, EditorStyles.boldLabel);
        }

        void P(string field, string label = null) =>
            EditorGUILayout.PropertyField(so.FindProperty(field), label == null ? null : new GUIContent(label), true);

        // ---------------------------------------------------------------- sections

        void Look()
        {
            Title("Name, logo and colours");
            P("brandName", "Company name");
            P("tagline");
            using (new EditorGUILayout.HorizontalScope())
            {
                P("logo");
                if (GUILayout.Button("Choose file…", GUILayout.Width(100)))
                    pending = () => PickImage("logo", "logo", true);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                P("appIcon", "App icon");
                if (GUILayout.Button("Choose file…", GUILayout.Width(100))) pending = () => PickImage("appIcon", "icon", false);
            }
            P("logoTintMode", "Logo / model colouring");
            using (new EditorGUI.DisabledScope(!brand.logo))
                if (GUILayout.Button("Suggest colours from the logo")) pending = SuggestColours;
            using (new EditorGUILayout.HorizontalScope()) { P("leftColor", "Left / right"); EditorGUILayout.PropertyField(so.FindProperty("rightColor"), GUIContent.none); }
            P("accentColor", "Accent");
            P("voidColor", "Background");

            float d = Palette.Distance(brand.leftColor, brand.rightColor), c = Palette.DistanceCvd(brand.leftColor, brand.rightColor);
            bool ok = Palette.Distinct(brand.leftColor, brand.rightColor);
            EditorGUILayout.HelpBox(ok ? "Left and right are easy to tell apart, also for colour-blind players."
                                       : $"Left and right are too close (difference {d:0}, need {Palette.MinDistance:0}; colour-blind {c:0}, need {Palette.MinDistanceCvd:0}).",
                                    ok ? MessageType.Info : MessageType.Warning);
        }

        void Models()
        {
            Title("Models (optional)");
            EditorGUILayout.LabelField("Drop any model; it is centred, scaled, merged and saved in this brand's folder.", EditorStyles.miniLabel);
            ModelSlot("Both blocks", null, BrandModelImporter.Kind.Block, "leftNotePrefab", "rightNotePrefab");
            ModelSlot("Left block", brand.leftNotePrefab, BrandModelImporter.Kind.Block, "leftNotePrefab");
            ModelSlot("Right block", brand.rightNotePrefab, BrandModelImporter.Kind.Block, "rightNotePrefab");
            ModelSlot("Bomb", brand.bombPrefab, BrandModelImporter.Kind.Bomb, "bombPrefab");
            ModelSlot("Saber", brand.saberPrefab, BrandModelImporter.Kind.Saber, "saberPrefab");
            foreach (var n in notes) EditorGUILayout.HelpBox(n, MessageType.Warning);
        }

        void ModelSlot(string label, GameObject current, BrandModelImporter.Kind kind, params string[] fields)
        {
            var picked = (GameObject)EditorGUILayout.ObjectField(label, current, typeof(GameObject), false);
            if (picked == current) return;
            pending = () =>
            {
                notes.Clear();
                GameObject result = null;
                if (picked)
                {
                    string path = AssetDatabase.GetAssetPath(picked);
                    // Prefabs the importer already made are used as they are.
                    result = path.StartsWith(BrandFolders.FolderOf(brand) + "/models/") && path.EndsWith("_" + kind + ".prefab")
                        ? picked : BrandModelImporter.Import(picked, BrandFolders.FolderOf(brand) + "/models", kind, notes);
                    if (!result) return;
                }
                Change(o => { foreach (var f in fields) o.FindProperty(f).objectReferenceValue = result; });
            };
        }

        void World()
        {
            Title("Hits, environment and walls");
            P("impactStrength", "Hit impact");
            P("environment");
            P("environmentPrefab", "Own environment");
            P("wallStyle", "Walls");
            if (brand.wallStyle == WallStyle.Custom) P("wallMaterial", "Wall material");
            P("wallLogo", "Logo on walls");
        }

        void Music()
        {
            Title("Music");
            var songs = BrandFolders.SongsFor(brand);
            bool own = BrandFolders.OwnSongs(brand).Count > 0;
            EditorGUILayout.LabelField(own ? "Songs in this build:" : "No songs of its own yet; the default track is used:", EditorStyles.miniLabel);
            foreach (var s in songs) EditorGUILayout.LabelField("   •  " + Path.GetFileName(s));
            using (new EditorGUILayout.HorizontalScope())
            {
                // The game makes its own block maps (Motion, Easy, Normal, Hard) from the audio.
                if (GUILayout.Button("Add a song… (makes the maps too)"))
                {
                    string file = EditorUtility.OpenFilePanel("Song file (.ogg, .mp3 or .wav)", "", "ogg,mp3,wav");
                    if (!string.IsNullOrEmpty(file)) pending = () => AddSong(file);
                }
                EditorGUILayout.LabelField(new GUIContent("BPM", "Only if you know it; 0 = find it"), GUILayout.Width(30));
                songBpm = EditorGUILayout.FloatField(songBpm, GUILayout.Width(50));
            }
            songLicence = EditorGUILayout.TextField(new GUIContent("Licence note", "e.g. Suno Pro, date, song link. Kept with the playlist."), songLicence);
            if (!string.IsNullOrEmpty(songResult)) EditorGUILayout.HelpBox(songResult, MessageType.Info);
            if (GUILayout.Button("Open the music folder"))
            {
                Directory.CreateDirectory(BrandFolders.FolderOf(brand) + "/music");
                EditorUtility.RevealInFinder(BrandFolders.FolderOf(brand) + "/music");
            }
            P("playlist", "Playlist (optional order)");
        }

        float songBpm;
        string songLicence = "", songResult;

        void AddSong(string file)
        {
            try
            {
                EditorUtility.DisplayProgressBar("Booth Saber", "Listening to the song and placing blocks…", 0.5f);
                songResult = AutoMapper.AddSong(brand, file, songBpm);
                string id = BrandFolders.SafeName(Path.GetFileNameWithoutExtension(file));
                var list = new List<BrandSong>(brand.playlist ?? new BrandSong[0]);
                var entry = list.Find(p => p != null && p.songId == id);
                if (entry == null) list.Add(entry = new BrandSong { songId = id });
                entry.licenceNote = songLicence;
                Undo.RecordObject(brand, "Add song");
                brand.playlist = list.ToArray();
                EditorUtility.SetDirty(brand);
                AssetDatabase.SaveAssetIfDirty(brand);
                so = new SerializedObject(brand);
                songBpm = 0f;
            }
            catch (System.Exception ex) { songResult = ex.Message; }
            finally { EditorUtility.ClearProgressBar(); }
        }

        void Booth()
        {
            Title("Booth");
            P("leaderboardTitle", "Leaderboard title");
            P("prizeText", "Prize line");
            P("collectEmail", "Collect emails");
            if (brand.collectEmail) P("emailConsentText", "Consent text");
            more = EditorGUILayout.Foldout(more, "More", true);
            if (!more) return;
            foreach (var f in new[] { "displayName", "packageSuffix", "defaultLevel", "defaultView", "operatorPin", "saberAngle", "font", "bombColor", "missColor", "wallColor", "panelColor",
                                      "sliceMaterial", "hitVfx", "missVfx", "comboVfx", "hitSounds", "missSound", "bombSound", "comboSound", "wallHitSound", "bgLoop", "environmentProps",
                                      "hapticHitClip", "hapticBombClip", "hapticWallClip", "hapticSaberWallClip" }) P(f);
        }

        void Ship()
        {
            Title("Check and ship");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Check")) issues = BrandValidator.Check(brand);
                if (GUILayout.Button("Play this brand")) pending = PlayBrand;
            }
            if (issues != null)
            {
                if (issues.Count == 0) EditorGUILayout.HelpBox("Ready to ship.", MessageType.Info);
                foreach (var i in issues) EditorGUILayout.HelpBox(i.text, i.error ? MessageType.Error : MessageType.Warning);
            }
            target = (BrandTarget)EditorGUILayout.EnumPopup("Build for", target);
            string where = "Builds/" + BrandFolders.Company(brand).TrimStart('_');
            if (GUILayout.Button($"Build {brand.DisplayName}", GUILayout.Height(34)))
                pending = () =>
                {
                    AssetDatabase.SaveAssets();
                    issues = BrandValidator.Check(brand);
                    if (BrandValidator.HasErrors(issues)) return;
                    bool ok = BrandBuilder.Build(new List<BrandPack> { brand }, brand, target);
                    if (ok) EditorUtility.RevealInFinder(where);
                    else EditorUtility.DisplayDialog("Brand Wizard", "The build failed. The Console says why.", "OK");
                };
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Install on Quest (USB)")) pending = () => Install(where);
                if (GUILayout.Button("Pull leads from Quest (USB)")) pending = () => PullLeads(where);
            }
            EditorGUILayout.Space(12);
        }

        // ---------------------------------------------------------------- actions

        void Change(System.Action<SerializedObject> edit)
        {
            so.Update();
            edit(so);
            so.ApplyModifiedProperties();
            AssetDatabase.SaveAssetIfDirty(brand);
            issues = null;
        }

        void PickImage(string field, string fileName, bool isLogo)
        {
            string src = EditorUtility.OpenFilePanelWithFilters("Choose an image", "", new[] { "Images", "png,jpg,jpeg,psd,tga" });
            if (string.IsNullOrEmpty(src)) return;
            string path = BrandFolders.Bring(brand, src, fileName + Path.GetExtension(src).ToLowerInvariant());
            ApplyLogoImport(path, isLogo);
            Change(o => o.FindProperty(field).objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            if (isLogo && !BrandFolders.IsDefault(brand)) SuggestColours();
        }

        /// <summary>Sharp from any angle and distance: full size, mipmaps, anisotropic filtering, high-quality compression.</summary>
        public static void ApplyLogoImport(string path, bool isLogo)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) return;
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = true;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = true;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.mipmapEnabled = true;
            ti.mipMapsPreserveCoverage = false;
            ti.anisoLevel = 8;
            ti.filterMode = FilterMode.Trilinear;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.maxTextureSize = isLogo ? 2048 : 1024;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SaveAndReimport();
        }

        void SuggestColours()
        {
            var s = SuggestFor(brand.logo);
            Change(o =>
            {
                o.FindProperty("leftColor").colorValue = s.left;
                o.FindProperty("rightColor").colorValue = s.right;
                o.FindProperty("accentColor").colorValue = s.accent;
                o.FindProperty("voidColor").colorValue = s.background;
                o.FindProperty("panelColor").colorValue = s.panel;
            });
        }

        public static Palette.Suggestion SuggestFor(Texture2D logo)
        {
            const int n = 96;
            var rt = RenderTexture.GetTemporary(n, n, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            Graphics.Blit(logo, rt);
            RenderTexture.active = rt;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, n, n), 0, 0);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            var px = t.GetPixels();
            DestroyImmediate(t);
            return Palette.FromPixels(px);
        }

        void PlayBrand()
        {
            AssetDatabase.SaveAssets();
            BrandFolders.SyncCatalog();
            Settings.BrandId = brand.brandId;
            if (UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(ProjectSetup.ScenePath);
                EditorApplication.EnterPlaymode();
            }
        }

        void Install(string where)
        {
            string newest = null;
            if (Directory.Exists(where))
                foreach (var f in Directory.GetFiles(where, "*_Quest.apk"))
                    if (newest == null || File.GetLastWriteTime(f) > File.GetLastWriteTime(newest)) newest = f;
            if (newest == null) { EditorUtility.DisplayDialog("Brand Wizard", "Build the Quest version first.", "OK"); return; }
            string o = Adb($"install -r \"{Path.GetFullPath(newest)}\"");
            EditorUtility.DisplayDialog("Brand Wizard", o.Contains("Success") ? "Installed " + Path.GetFileName(newest) : "Not installed. Is the headset connected with USB debugging allowed?\n\n" + o, "OK");
        }

        void PullLeads(string where)
        {
            string dest = Path.GetFullPath($"{where}/leads_{System.DateTime.Now:yyyyMMdd_HHmm}");
            Directory.CreateDirectory(dest);
            string o = Adb($"pull /sdcard/Android/data/{brand.PackageId}/files/exports \"{dest}\"");
            if (o.Contains("pulled")) EditorUtility.RevealInFinder(dest);
            else EditorUtility.DisplayDialog("Brand Wizard", "Nothing copied. Is the headset connected, and has a score been saved?\n\n" + o, "OK");
        }

        static string Adb(string args)
        {
            string adb = Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe");
            if (!File.Exists(adb)) return "adb not found. Install Unity's Android module.";
            var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(adb, args)
            { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true });
            var err = p.StandardError.ReadToEndAsync();
            string o = p.StandardOutput.ReadToEnd() + err.Result;
            p.WaitForExit();
            return o;
        }
    }
}
