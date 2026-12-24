using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace BoothSaber
{
    [Serializable] public class SongIndex { public string[] folders; }

    /// <summary>
    /// Lists every song folder at startup. In a build: StreamingAssets/Songs, filled by BrandBuilder with the included
    /// brands' songs and listed by index.json (StreamingAssets can't be listed inside an APK). In the editor: the brand
    /// folders themselves (Brands/&lt;Company&gt;/music). Both: persistentDataPath/Songs, for songs copied over USB.
    /// </summary>
    public class SongLibrary : MonoBehaviour
    {
        public readonly List<SongEntry> Songs = new List<SongEntry>();
        public bool Ready { get; private set; }
        public readonly List<string> Errors = new List<string>();

        public static string StreamingSongs => Path.Combine(Application.streamingAssetsPath, "Songs");
        public static string PersistentSongs => Path.Combine(Application.persistentDataPath, "Songs");

        public IEnumerator Scan()
        {
            Ready = false;
            Songs.Clear();
            Errors.Clear();

            var folders = new List<string>();
            var seen = new HashSet<string>();

            // StreamingAssets: index.json (always written at build), plus a direct scan where the filesystem allows it.
            string indexJson = null;
            yield return BeatmapLoader.ReadText(Path.Combine(StreamingSongs, "index.json"), (t, e) => indexJson = t);
            if (!string.IsNullOrEmpty(indexJson))
            {
                var idx = JsonUtility.FromJson<SongIndex>(indexJson);
                if (idx?.folders != null)
                    foreach (var f in idx.folders)
                        if (seen.Add(f)) folders.Add(Path.Combine(StreamingSongs, f));
            }
            if (!Application.streamingAssetsPath.Contains("://") && Directory.Exists(StreamingSongs))
                foreach (var d in Directory.GetDirectories(StreamingSongs))
                    if (seen.Add(Path.GetFileName(d))) folders.Add(d);

#if UNITY_EDITOR
            string brandRoot = Path.Combine(Application.dataPath, "_Project/Brands");
            if (Directory.Exists(brandRoot))
                foreach (var b in Directory.GetDirectories(brandRoot))
                {
                    string music = Path.Combine(b, "music");
                    if (!Directory.Exists(music)) continue;
                    foreach (var d in Directory.GetDirectories(music))
                        if (seen.Add(Path.GetFileName(d))) folders.Add(d);
                }
#endif
            int firstUsb = folders.Count;
            try
            {
                Directory.CreateDirectory(PersistentSongs);
                foreach (var d in Directory.GetDirectories(PersistentSongs))
                    if (seen.Add(Path.GetFileName(d))) folders.Add(d);
            }
            catch (Exception ex) { Errors.Add("Persistent songs: " + ex.Message); }

            for (int fi = 0; fi < folders.Count; fi++)
            {
                string folder = folders[fi];
                var e = new SongEntry { id = Path.GetFileName(folder.TrimEnd('/', '\\')), folder = folder, usb = fi >= firstUsb };
                string json = null, err = null;
                yield return BeatmapLoader.ReadText(BeatmapLoader.Combine(folder, "Info.dat"), (t, er) => { json = t; err = er; });
                if (json == null)
                    yield return BeatmapLoader.ReadText(BeatmapLoader.Combine(folder, "info.dat"), (t, er) => { json = t; err = er; });
                if (json == null) { Errors.Add(e.id + ": no Info.dat"); continue; }
                bool ok;
                try { ok = BeatmapLoader.ParseInfo(json, e); }
                catch (Exception ex) { Errors.Add(e.id + ": Info.dat is not valid JSON (" + ex.Message + ")"); continue; }
                if (!ok) { Errors.Add(e.id + ": Info.dat has no usable Standard difficulty/audio"); continue; }

                // Validate the map now so visitors never pick a song that fails to load.
                string diff = null, derr = null;
                yield return BeatmapLoader.ReadText(BeatmapLoader.Combine(folder, e.difficultyFile), (t, er) => { diff = t; derr = er; });
                if (diff == null) { Errors.Add($"{e.id}: map file '{e.difficultyFile}' missing"); continue; }
                var probe = new Beatmap { bpm = e.bpm };
                try { BeatmapLoader.ParseDifficulty(diff, probe); probe.Finish(); }
                catch (Exception ex) { Errors.Add($"{e.id}: map file '{e.difficultyFile}' is not valid ({ex.Message})"); continue; }
                if (probe.ColorNoteCount == 0) { Errors.Add($"{e.id}: map has no notes"); continue; }
                e.noteCount = probe.ColorNoteCount;
                e.wallCount = probe.obstacles.Count;
                if (probe.RejectedWalls > 0) Errors.Add($"{e.id}: {probe.RejectedWalls} malformed wall(s) skipped (song still plays)");
                e.seconds = probe.notes[probe.notes.Count - 1].time + 2f;

                string audioErr = CheckAudio(BeatmapLoader.Combine(folder, e.audioFile));
                if (audioErr != null) { Errors.Add($"{e.id}: {audioErr}"); continue; }
                Songs.Add(e);
            }

            // The procedural test song is for development (and the last resort when no song folder loads at all),
            // so visitors never see "Random Beat" in a client's song list.
            if (IncludeTestSong || Songs.Count == 0) Songs.Add(TestSong());

            foreach (var er in Errors) Debug.LogWarning("[SongLibrary] " + er);
            Debug.Log($"[SongLibrary] {Songs.Count} songs");
            Ready = true;
        }

        public static bool IncludeTestSong => Application.isEditor || Debug.isDebugBuild || CommandLine.Has("-devsongs");

        public static SongEntry TestSong() => new SongEntry
        {
            id = "RandomTest", generated = true, title = "Random Beat", artist = "Procedural", bpm = 120f, seed = 1234, difficultyName = "Easy", seconds = 60f
        };

        /// <summary>Audio exists, has a supported extension and (on the filesystem) a header that matches it.</summary>
        static string CheckAudio(string path)
        {
            var type = BeatmapLoader.AudioTypeFor(path);
            if (type == AudioType.UNKNOWN) return $"audio '{Path.GetFileName(path)}' has an unsupported format (use .ogg, .wav or .mp3)";
            if (path.Contains("://")) return null; // inside the APK: can't stat; load-time check remains
            if (!File.Exists(path)) return $"audio file '{Path.GetFileName(path)}' missing";
            try
            {
                var head = new byte[4];
                using (var fs = File.OpenRead(path)) if (fs.Read(head, 0, 4) < 4) return "audio file is empty";
                string magic = System.Text.Encoding.ASCII.GetString(head);
                bool ok = type == AudioType.OGGVORBIS ? magic == "OggS"
                        : type == AudioType.WAV ? magic == "RIFF"
                        : magic.StartsWith("ID3") || (head[0] == 0xFF && (head[1] & 0xE0) == 0xE0);
                if (!ok) return $"audio '{Path.GetFileName(path)}' content doesn't match its extension";
            }
            catch (Exception ex) { return "audio unreadable: " + ex.Message; }
            return null;
        }

        /// <summary>
        /// The songs visitors can pick for a brand: its playlist in order (else every song no other brand claims),
        /// then songs added over USB, then the test song in development.
        /// </summary>
        public List<SongEntry> ForBrand(BrandPack pack, List<BrandPack> all = null)
        {
            var list = new List<SongEntry>();
            if (pack != null && pack.playlist != null)
                foreach (var p in pack.playlist)
                {
                    var s = p != null ? Find(p.songId) : null;
                    if (s != null && !list.Contains(s)) list.Add(s);
                }
            if (list.Count == 0)
            {
                var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (all != null)
                    foreach (var b in all)
                        if (b && b != pack && b.playlist != null)
                            foreach (var p in b.playlist) if (p != null) claimed.Add(p.songId ?? "");
                foreach (var s in Songs) if (!s.generated && !s.usb && !claimed.Contains(s.id)) list.Add(s);
                if (list.Count == 0) foreach (var s in Songs) if (!s.generated && !s.usb) list.Add(s);
            }
            foreach (var s in Songs) if (s.usb && !list.Contains(s)) list.Add(s);
            foreach (var s in Songs) if (s.generated) list.Add(s);
            return list;
        }

        public SongEntry Find(string id)
        {
            foreach (var s in Songs) if (string.Equals(s.id, id, StringComparison.OrdinalIgnoreCase)) return s;
            return null;
        }
    }
}
