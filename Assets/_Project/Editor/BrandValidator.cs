using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BoothSaber.EditorTools
{
    /// <summary>Checks a brand before it ships. Errors block the build; warnings are shown and built anyway.</summary>
    public static class BrandValidator
    {
        public struct Issue
        {
            public bool error;
            public string text;
        }

        public static bool HasErrors(List<Issue> l) => l.Exists(i => i.error);

        public static List<Issue> Check(BrandPack b)
        {
            var l = new List<Issue>();
            void Err(string t) => l.Add(new Issue { error = true, text = t });
            void Warn(string t) => l.Add(new Issue { error = false, text = t });
            bool client = !BrandFolders.IsDefault(b);

            // Identity
            if (string.IsNullOrWhiteSpace(b.brandName)) Err("The company name is empty.");
            if (b.PackageSuffix.Length == 0) Err("The package suffix has no usable letters or digits.");
            foreach (var o in BrandFolders.All())
            {
                if (o == b) continue;
                if (o.PackageSuffix == b.PackageSuffix) Err($"Package id {b.PackageId} is also used by {o.brandName}. The two apps would replace each other on a headset.");
                if (o.brandId == b.brandId) Err($"Brand id '{b.brandId}' is also used by {o.brandName}.");
            }

            // Art
            if (!b.logo) { if (client) Err("No logo."); else Warn("No logo (fine for the default brand)."); }
            else
            {
                SourceSize(b.logo, out int w, out int h);
                if (Mathf.Max(w, h) < 1024) Warn($"The logo is {w}x{h}. Use 1024 px or more so it stays sharp up close.");
                if (AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(b.logo)) is TextureImporter ti && !ti.DoesSourceTextureHaveAlpha())
                    Warn("The logo has no transparency, so it shows as a rectangle on the blocks. Use a transparent PNG.");
            }
            if (!b.appIcon) Warn("No app icon; the Unity icon is used.");
            CheckModel(b.leftNotePrefab, "Left block model", Warn);
            CheckModel(b.rightNotePrefab, "Right block model", Warn);
            CheckModel(b.bombPrefab, "Bomb model", Warn);
            CheckModel(b.saberPrefab, "Saber model", Warn);
            if (b.logoTintMode == LogoTintMode.None && (b.leftNotePrefab == b.rightNotePrefab))
                Err("Tint mode None with the same model for both hands: players can't tell which hand to use.");
            if (b.wallStyle == WallStyle.Custom && !b.wallMaterial) Warn("Wall style is Custom but there is no wall material; Glass is used.");

            // Colours
            if (Palette.Distance(b.leftColor, b.rightColor) < Palette.MinDistance) Err("The left and right colours are too similar.");
            else if (Palette.DistanceCvd(b.leftColor, b.rightColor) < Palette.MinDistanceCvd) Err("The left and right colours look the same to colour-blind players.");
            if (Palette.Contrast(b.leftColor, b.voidColor) < Palette.MinContrast) Warn("The left colour is hard to see on the background (contrast below 3:1).");
            if (Palette.Contrast(b.rightColor, b.voidColor) < Palette.MinContrast) Warn("The right colour is hard to see on the background (contrast below 3:1).");

            // Leads
            if (b.collectEmail && string.IsNullOrWhiteSpace(b.emailConsentText)) Err("Email collection is on but the consent text is empty.");
            foreach (char c in b.operatorPin ?? "") if (!char.IsDigit(c)) { Err("The operator PIN may only contain digits."); break; }

            CheckSongs(b, Err, Warn);
            return l;
        }

        public static void SourceSize(Texture2D t, out int w, out int h)
        {
            w = t.width; h = t.height;
            if (AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t)) is TextureImporter ti) ti.GetSourceTextureWidthAndHeight(out w, out h);
        }

        static void CheckModel(GameObject go, string what, System.Action<string> warn)
        {
            if (!go) return;
            int tris = 0, parts = 0;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh) continue;
                parts++;
                for (int i = 0; i < mf.sharedMesh.subMeshCount; i++) tris += (int)mf.sharedMesh.GetIndexCount(i) / 3;
                if (!mf.sharedMesh.isReadable) warn($"{what}: the mesh isn't readable, so it can't be sliced. Add it through the wizard.");
            }
            if (parts == 0) warn($"{what}: no mesh found. Add it through the wizard.");
            if (parts > 1) warn($"{what}: {parts} separate parts, only the largest is sliced. Add it through the wizard to merge them.");
            if (tris > BrandModelImporter.TriBudget) warn($"{what}: {tris} triangles (budget {BrandModelImporter.TriBudget}). It may slow the headset down.");
        }

        static void CheckSongs(BrandPack b, System.Action<string> err, System.Action<string> warn)
        {
            if (b.playlist != null)
                foreach (var p in b.playlist)
                {
                    if (p == null || string.IsNullOrWhiteSpace(p.songId)) { warn("The playlist has an empty entry."); continue; }
                    if (!BrandFolders.SongsFor(b).Exists(d => string.Equals(Path.GetFileName(d), p.songId, System.StringComparison.OrdinalIgnoreCase)))
                        err($"Playlist song '{p.songId}' isn't in this brand's music folder.");
                }

            int playable = 0;
            foreach (var dir in BrandFolders.SongsFor(b))
            {
                string id = Path.GetFileName(dir);
                try
                {
                    var e = new SongEntry { id = id, folder = dir };
                    string info = File.Exists(dir + "/Info.dat") ? dir + "/Info.dat" : dir + "/info.dat";
                    if (!BeatmapLoader.ParseInfo(File.ReadAllText(info), e)) { err($"Song {id}: Info.dat has no usable map or audio."); continue; }
                    if (!File.Exists(dir + "/" + e.audioFile)) { err($"Song {id}: audio file {e.audioFile} is missing."); continue; }
                    bool ok = true;
                    foreach (var m in e.maps)
                    {
                        var map = new Beatmap { bpm = e.bpm };
                        if (!File.Exists(dir + "/" + m.Value)) { err($"Song {id}: map file {m.Value} is missing."); ok = false; continue; }
                        BeatmapLoader.ParseDifficulty(File.ReadAllText(dir + "/" + m.Value), map);
                        map.Finish();
                        if (map.ColorNoteCount == 0) { err($"Song {id}: the {m.Key} map has no notes."); ok = false; }
                        else if (map.notes[map.notes.Count - 1].time > 150f) warn($"Song {id}: {m.Key} runs past 2:30, long for a booth queue.");
                    }
                    foreach (var level in new[] { "Easy", "Normal", "Hard" })
                        if (!e.maps.ContainsKey(level)) { warn($"Song {id}: no {level} map of its own; the closest one is used. The AutoMapper can add it."); break; }
                    if (ok) playable++;
                    var entry = b.playlist != null ? System.Array.Find(b.playlist, p => p != null && p.songId == id) : null;
                    bool own = dir.StartsWith(BrandFolders.FolderOf(b) + "/");
                    if (own && (entry == null || string.IsNullOrWhiteSpace(entry.licenceNote)) && !File.Exists(dir + "/LICENSE.txt"))
                        warn($"Song {id}: no licence note. Write down where it comes from and why we may use it.");
                }
                catch (System.Exception ex) { err($"Song {id}: {ex.Message}"); }
            }
            if (playable == 0) err("No playable song.");

            string shared = "Assets/StreamingAssets/Songs";
            if (Directory.Exists(shared) && Directory.GetDirectories(shared).Length > 0)
                err("There are songs in Assets/StreamingAssets/Songs. They would ship in every company's build; move them to a brand's music folder.");
        }
    }
}
