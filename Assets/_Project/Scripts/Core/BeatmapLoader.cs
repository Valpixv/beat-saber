using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace BoothSaber
{
    // ---- JSON shapes (JsonUtility). Beat Saber Info.dat v2 / v4 and difficulty v3 (+ v2 fallback).

    [Serializable] public class InfoV2
    {
        public string _version;
        public string _songName, _songSubName, _songAuthorName, _levelAuthorName;
        public float _beatsPerMinute, _songTimeOffset;
        public string _songFilename, _coverImageFilename;
        public BeatmapSetV2[] _difficultyBeatmapSets;
    }
    [Serializable] public class BeatmapSetV2 { public string _beatmapCharacteristicName; public DiffInfoV2[] _difficultyBeatmaps; }
    [Serializable] public class DiffInfoV2 { public string _difficulty; public int _difficultyRank; public string _beatmapFilename; public float _noteJumpMovementSpeed; }

    [Serializable] public class InfoV4
    {
        public string version;
        public SongV4 song;
        public AudioV4 audio;
        public string coverImageFilename;
        public DiffInfoV4[] difficultyBeatmaps;
    }
    [Serializable] public class SongV4 { public string title, subTitle, author; }
    [Serializable] public class AudioV4 { public string songFilename; public float songDuration; public float bpm; }
    [Serializable] public class DiffInfoV4 { public string characteristic, difficulty, beatmapDataFilename; }

    [Serializable] public class DiffFile
    {
        public string version;
        public BpmEventV3[] bpmEvents;
        public ColorNoteV3[] colorNotes;
        public BombNoteV3[] bombNotes;
        public ObstacleV3[] obstacles;
        // v4: objects hold a beat + index into a shared data array
        public ColorNoteV3[] colorNotesData;
        public BombNoteV3[] bombNotesData;
        public ObstacleV3[] obstaclesData;
        // v2
        public string _version;
        public NoteV2[] _notes;
        public ObstacleV2[] _obstacles;
    }
    [Serializable] public class BpmEventV3 { public float b; public float m; }
    [Serializable] public class ColorNoteV3 { public float b; public int i, x, y, c, d, a; }
    [Serializable] public class BombNoteV3 { public float b; public int i, x, y; }
    [Serializable] public class ObstacleV3 { public float b, d; public int i, x, y, w, h; }
    [Serializable] public class ObstacleV2 { public float _time, _duration; public int _lineIndex, _type, _width; }
    [Serializable] public class NoteV2 { public float _time; public int _lineIndex, _lineLayer, _type, _cutDirection; }

    /// <summary>A song the menu can list. Audio + notes load on demand.</summary>
    public class SongEntry
    {
        public string id;
        public string folder;          // filesystem path or URI (jar:file:// on Android)
        public bool generated;
        public bool usb;               // copied onto the device by the operator, not part of a brand
        /// <summary>Every Standard map of the song: difficulty name → file.</summary>
        public readonly System.Collections.Generic.Dictionary<string, string> maps = new System.Collections.Generic.Dictionary<string, string>();
        public string title = "", artist = "", mapper = "";
        public float bpm = 120f;
        public float songTimeOffset;
        public string audioFile, difficultyFile, difficultyName = "";
        public int seed = 1234;
        public int noteCount;
        public int wallCount;
        public float seconds;
    }

    public static class BeatmapLoader
    {
        static readonly string[] PreferredDifficulties = { "ExpertPlus", "Expert", "Hard", "Normal", "Easy" };

        /// <summary>Fill title/bpm/difficulty from Info.dat JSON. Returns false if unusable.</summary>
        public static bool ParseInfo(string json, SongEntry e)
        {
            if (string.IsNullOrWhiteSpace(json)) return false;
            if (json.Contains("\"_songName\"") || json.Contains("\"_beatsPerMinute\""))
            {
                var info = JsonUtility.FromJson<InfoV2>(json);
                if (info == null) return false;
                e.title = string.IsNullOrEmpty(info._songName) ? e.id : info._songName;
                e.artist = info._songAuthorName ?? "";
                e.mapper = info._levelAuthorName ?? "";
                e.bpm = info._beatsPerMinute > 0 ? info._beatsPerMinute : 120f;
                e.songTimeOffset = info._songTimeOffset;
                e.audioFile = info._songFilename;
                DiffInfoV2 best = null; int bestRank = int.MaxValue;
                if (info._difficultyBeatmapSets != null)
                    foreach (var set in info._difficultyBeatmapSets)
                    {
                        if (set?._difficultyBeatmaps == null) continue;
                        if (!string.IsNullOrEmpty(set._beatmapCharacteristicName) && set._beatmapCharacteristicName != "Standard") continue;
                        foreach (var d in set._difficultyBeatmaps)
                        {
                            if (!string.IsNullOrEmpty(d._difficulty) && !string.IsNullOrEmpty(d._beatmapFilename)) e.maps[d._difficulty] = d._beatmapFilename;
                            int r = Array.IndexOf(PreferredDifficulties, d._difficulty);
                            if (r < 0) r = 99;
                            if (r < bestRank) { bestRank = r; best = d; }
                        }
                    }
                if (best == null) return false;
                e.difficultyFile = best._beatmapFilename;
                e.difficultyName = best._difficulty;
                return !string.IsNullOrEmpty(e.audioFile);
            }
            else
            {
                var info = JsonUtility.FromJson<InfoV4>(json);
                if (info?.audio == null || info.difficultyBeatmaps == null) return false;
                e.title = info.song?.title ?? e.id;
                e.artist = info.song?.author ?? "";
                e.bpm = info.audio.bpm > 0 ? info.audio.bpm : 120f;
                e.audioFile = info.audio.songFilename;
                DiffInfoV4 best = null; int bestRank = int.MaxValue;
                foreach (var d in info.difficultyBeatmaps)
                {
                    if (!string.IsNullOrEmpty(d.characteristic) && d.characteristic != "Standard") continue;
                    if (!string.IsNullOrEmpty(d.difficulty) && !string.IsNullOrEmpty(d.beatmapDataFilename)) e.maps[d.difficulty] = d.beatmapDataFilename;
                    int r = Array.IndexOf(PreferredDifficulties, d.difficulty);
                    if (r < 0) r = 99;
                    if (r < bestRank) { bestRank = r; best = d; }
                }
                if (best == null) return false;
                e.difficultyFile = best.beatmapDataFilename;
                e.difficultyName = best.difficulty;
                return !string.IsNullOrEmpty(e.audioFile);
            }
        }

        /// <summary>Parse a v3 (or v2) difficulty file into the map. Unknown fields are ignored.</summary>
        public static void ParseDifficulty(string json, Beatmap map)
        {
            var f = JsonUtility.FromJson<DiffFile>(json);
            if (f == null) throw new Exception("Difficulty file is not valid JSON");
            if (f.bpmEvents != null)
                foreach (var ev in f.bpmEvents)
                {
                    if (ev.m <= 0) continue;
                    if (ev.b <= 0.0001f) map.bpm = ev.m;
                    else map.bpmChanges.Add(new BpmChange { beat = ev.b, bpm = ev.m });
                }
            bool v4 = (f.version ?? "").StartsWith("4") && (f.colorNotesData != null || f.obstaclesData != null || f.bombNotesData != null);
            if (v4)
            {
                if (f.colorNotes != null && f.colorNotesData != null)
                    foreach (var n in f.colorNotes)
                    {
                        if (n.i < 0 || n.i >= f.colorNotesData.Length) continue;
                        var d = f.colorNotesData[n.i];
                        map.notes.Add(new NoteData { beat = n.b, x = d.x, y = d.y, kind = d.c == 0 ? NoteKind.Left : NoteKind.Right, dir = d.d, angle = d.a });
                    }
                if (f.bombNotes != null && f.bombNotesData != null)
                    foreach (var b in f.bombNotes)
                    {
                        if (b.i < 0 || b.i >= f.bombNotesData.Length) continue;
                        var d = f.bombNotesData[b.i];
                        map.notes.Add(new NoteData { beat = b.b, x = d.x, y = d.y, kind = NoteKind.Bomb, dir = 8 });
                    }
                if (f.obstacles != null && f.obstaclesData != null)
                    foreach (var o in f.obstacles)
                    {
                        if (o.i < 0 || o.i >= f.obstaclesData.Length) continue;
                        var d = f.obstaclesData[o.i];
                        map.obstacles.Add(new ObstacleData { beat = o.b, durationBeats = d.d, x = d.x, y = d.y, w = d.w, h = d.h });
                    }
                return;
            }
            if (f.colorNotes != null && f.colorNotes.Length > 0)
            {
                foreach (var n in f.colorNotes)
                    map.notes.Add(new NoteData { beat = n.b, x = n.x, y = n.y, kind = n.c == 0 ? NoteKind.Left : NoteKind.Right, dir = n.d, angle = n.a });
            }
            else if (f._notes != null)
            {
                foreach (var n in f._notes)
                {
                    if (n._type == 2) continue; // unused
                    var kind = n._type == 0 ? NoteKind.Left : n._type == 1 ? NoteKind.Right : NoteKind.Bomb;
                    map.notes.Add(new NoteData { beat = n._time, x = n._lineIndex, y = n._lineLayer, kind = kind, dir = kind == NoteKind.Bomb ? 8 : n._cutDirection });
                }
            }
            if (f.bombNotes != null)
                foreach (var b in f.bombNotes)
                    map.notes.Add(new NoteData { beat = b.b, x = b.x, y = b.y, kind = NoteKind.Bomb, dir = 8 });
            if (f.obstacles != null)
                foreach (var o in f.obstacles)
                    map.obstacles.Add(new ObstacleData { beat = o.b, durationBeats = o.d, x = o.x, y = o.y, w = o.w, h = o.h });
            if (f._obstacles != null)
                foreach (var o in f._obstacles)
                {
                    // v2 _type 0 = full-height wall, 1 = overhead (crouch) wall.
                    bool crouch = o._type == 1;
                    map.obstacles.Add(new ObstacleData { beat = o._time, durationBeats = o._duration, x = o._lineIndex, w = o._width, y = crouch ? 2 : 0, h = crouch ? 3 : 5 });
                }
        }

        /// <summary>The song's map for a level: the first of the level's preferred maps that exists.</summary>
        public static void PickMap(SongEntry e, DifficultyProfile d, out string name, out string file)
        {
            if (d != null && d.maps != null)
                foreach (var m in d.maps)
                    if (e.maps.TryGetValue(m, out file)) { name = m; return; }
            name = e.difficultyName;
            file = e.difficultyFile;
        }

        /// <summary>Load a song's map for the current level. Pass the clip if this song's audio is already decoded.</summary>
        public static IEnumerator Load(SongEntry e, Action<Beatmap, string> done, AudioClip decoded = null)
        {
            PickMap(e, Cfg.Difficulty, out string mapName, out string mapFile);
            if (e.generated)
            {
                Beatmap g = null;
                yield return RandomBeatGenerator.GenerateAsync(e.seed, e.bpm, 60f, 1f, m => g = m);
                done(g, g == null ? "generation failed" : null);
                yield break;
            }

            string diffJson = null, err = null;
            yield return ReadText(Combine(e.folder, mapFile), (t, er) => { diffJson = t; err = er; });
            if (err != null) { done(null, "Map file: " + err); yield break; }

            var map = new Beatmap
            {
                songId = e.id, title = e.title, artist = e.artist, mapper = e.mapper,
                difficulty = mapName, bpm = e.bpm, songTimeOffset = e.songTimeOffset
            };
            try { ParseDifficulty(diffJson, map); }
            catch (Exception ex) { done(null, ex.Message); yield break; }

            AudioClip clip = decoded;
            if (clip == null) yield return ReadAudio(Combine(e.folder, e.audioFile), (c, er) => { clip = c; err = er; });
            if (err != null) { done(null, "Audio: " + err); yield break; }
            map.clip = clip;
            map.Finish();
            done(map, null);
        }

        // ---------------------------------------------------------------- IO helpers (work for jar:file:// too)

        public static string Combine(string folder, string file)
        {
            if (folder.Contains("://")) return folder.TrimEnd('/') + "/" + Uri.EscapeDataString(file).Replace("%2F", "/");
            return Path.Combine(folder, file);
        }

        public static string ToUri(string path)
        {
            if (path.Contains("://")) return path;
            return new Uri(Path.GetFullPath(path)).AbsoluteUri;
        }

        public static IEnumerator ReadText(string path, Action<string, string> done)
        {
            using (var req = UnityWebRequest.Get(ToUri(path)))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) done(null, req.error + " (" + path + ")");
                else done(req.downloadHandler.text, null);
            }
        }

        public static AudioType AudioTypeFor(string file)
        {
            switch (Path.GetExtension(file).ToLowerInvariant())
            {
                case ".ogg":
                case ".egg": return AudioType.OGGVORBIS;
                case ".wav": return AudioType.WAV;
                case ".mp3": return AudioType.MPEG;
                default: return AudioType.UNKNOWN;
            }
        }

        public static IEnumerator ReadAudio(string path, Action<AudioClip, string> done)
        {
            using (var req = UnityWebRequestMultimedia.GetAudioClip(ToUri(path), AudioTypeFor(path)))
            {
                ((DownloadHandlerAudioClip)req.downloadHandler).streamAudio = false;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { done(null, req.error + " (" + path + ")"); yield break; }
                var clip = DownloadHandlerAudioClip.GetContent(req);
                if (clip == null) { done(null, "Unsupported audio"); yield break; }
                if (clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
                while (clip.loadState == AudioDataLoadState.Loading) yield return null;
                if (clip.loadState != AudioDataLoadState.Loaded) { done(null, "Audio failed to decode"); yield break; }
                done(clip, null);
            }
        }
    }
}
