using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;

namespace BoothSaber
{
    [Serializable]
    public class ScoreEntry
    {
        public string id;
        public string name;
        public string email;          // only stored with explicit opt-in
        public bool emailConsent;
        public string consentAt;      // ISO 8601 UTC when the player ticked the box
        public string consentText;    // exact wording they agreed to
        public int score;
        public float accuracy;        // 0-1, percent of max possible score
        public float hitRatio;        // 0-1, blocks sliced
        public int maxCombo;
        public string rank;
        public string songId;
        public string songTitle;
        public string brandId;        // the brand (files written before v3 stored the board id here)
        public string boardId;        // which board file: brand + event
        public string eventId;
        public string difficulty;
        public string timestamp;      // ISO 8601 UTC
        public bool hidden;
    }

    [Serializable] class ScoreFile { public List<ScoreEntry> entries = new List<ScoreEntry>(); }

    /// <summary>Interface so backends can be swapped (plan: LocalJsonLeaderboard / MetaPlatformLeaderboard).</summary>
    public interface ILeaderboard
    {
        Task Submit(ScoreEntry e);
        Task<List<ScoreEntry>> Top(string boardId, int count);
    }

    /// <summary>
    /// One JSON file per brand per event in persistentDataPath: leaderboard_&lt;brandId&gt;[_&lt;eventId&gt;].json.
    /// Saves are atomic with a rolling ".prev" backup; corrupt files are kept aside and recovered from ".prev".
    /// </summary>
    public class LocalJsonLeaderboard : ILeaderboard
    {
        readonly string dir;
        readonly Dictionary<string, ScoreFile> cache = new Dictionary<string, ScoreFile>();

        /// <summary>Set when a board had to be recovered; shown in the operator menu.</summary>
        public string RecoveryWarning { get; private set; }

        public LocalJsonLeaderboard(string directory) { dir = directory; Directory.CreateDirectory(dir); }

        public string PathFor(string boardId) => Path.Combine(dir, "leaderboard_" + Sanitize(boardId) + ".json");

        public static string Sanitize(string s)
        {
            var sb = new StringBuilder();
            foreach (var c in string.IsNullOrEmpty(s) ? "default" : s) sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            return sb.ToString();
        }

        static readonly Regex EmptyEntries = new Regex("\"entries\"\\s*:\\s*\\[\\s*\\]", RegexOptions.Compiled);

        static bool TryParse(string text, out ScoreFile f)
        {
            f = null;
            if (string.IsNullOrWhiteSpace(text)) { f = new ScoreFile(); return true; }
            try { f = JsonUtility.FromJson<ScoreFile>(text); }
            catch { return false; }
            if (f == null) return false;
            f.entries ??= new List<ScoreEntry>();
            // JsonUtility silently returns an empty list for a wrong-shaped file: treat that as corrupt.
            if (f.entries.Count == 0 && !EmptyEntries.IsMatch(text)) return false;
            f.entries.RemoveAll(e => e == null);
            return true;
        }

        /// <summary>A backup file that parses and isn't blank (a zero-byte .tmp from a crash must never win).</summary>
        static bool TryRecover(string path, out ScoreFile f)
        {
            f = null;
            if (!File.Exists(path)) return false;
            string text;
            try { text = File.ReadAllText(path); } catch { return false; }
            return !string.IsNullOrWhiteSpace(text) && TryParse(text, out f);
        }

        ScoreFile Load(string boardId)
        {
            if (cache.TryGetValue(boardId, out var f)) return f;
            var p = PathFor(boardId);
            f = new ScoreFile();
            if (File.Exists(p))
            {
                string text = "";
                try { text = File.ReadAllText(p); } catch (Exception ex) { Debug.LogError("[Leaderboard] Read failed: " + ex.Message); }
                if (!TryParse(text, out f))
                {
                    string bad = p + ".corrupt_" + DateTime.UtcNow.ToString("yyyyMMddHHmmss");
                    try { File.Copy(p, bad, true); } catch { }
                    f = new ScoreFile();
                    if (TryRecover(p + ".prev", out var recovered) || TryRecover(p + ".tmp", out recovered))
                    {
                        f = recovered;
                        RecoveryWarning = $"Board '{boardId}' was damaged; restored {f.entries.Count} scores from the last good save. Damaged copy kept.";
                    }
                    else
                    {
                        RecoveryWarning = $"Board '{boardId}' was damaged and no backup existed; started empty. Damaged copy: {Path.GetFileName(bad)}";
                    }
                    Debug.LogWarning("[Leaderboard] " + RecoveryWarning);
                    WriteFile(p, f, keepPrev: false);
                }
            }
            else if (TryRecover(p + ".tmp", out var newest) || TryRecover(p + ".prev", out newest))
            {
                // The board file is gone but a save was in progress (power loss / crash mid-save): bring it back.
                f = newest;
                RecoveryWarning = $"Board '{boardId}' was interrupted mid-save; restored {f.entries.Count} scores.";
                Debug.LogWarning("[Leaderboard] " + RecoveryWarning);
                WriteFile(p, f, keepPrev: false);
            }
            foreach (var e in f.entries) if (string.IsNullOrEmpty(e.boardId)) e.boardId = boardId; // pre-v3 entries
            cache[boardId] = f;
            return f;
        }

        /// <summary>
        /// Crash-safe save: write the full new board to .tmp, then swap it in with one replace (the old board becomes
        /// .prev). At no point is the board file missing without a complete copy beside it.
        /// </summary>
        static void WriteFile(string p, ScoreFile f, bool keepPrev = true)
        {
            var tmp = p + ".tmp";
            var prev = p + ".prev";
            File.WriteAllText(tmp, JsonUtility.ToJson(f, true));
            if (!File.Exists(p)) { File.Move(tmp, p); return; }
            try
            {
                File.Replace(tmp, p, keepPrev ? prev : null);
            }
            catch (Exception ex)
            {
                // File systems without an atomic replace: copy over (never delete the board before the copy exists).
                Debug.Log("[Leaderboard] Replace unavailable (" + ex.GetType().Name + "); using copy-over save.");
                if (keepPrev && File.Exists(p)) File.Copy(p, prev, true);
                File.Copy(tmp, p, true);
                File.Delete(tmp);
            }
        }

        void Save(string boardId) => WriteFile(PathFor(boardId), Load(boardId));

        static string BoardOf(ScoreEntry e) => string.IsNullOrEmpty(e.boardId) ? e.brandId : e.boardId;

        public Task Submit(ScoreEntry e)
        {
            string board = BoardOf(e);
            if (string.IsNullOrEmpty(e.boardId)) e.boardId = board;
            Load(board).entries.Add(e);
            Save(board);
            return Task.CompletedTask;
        }

        public Task<List<ScoreEntry>> Top(string boardId, int count) => Task.FromResult(Top(boardId, count, null));

        /// <summary>Visible entries for one song (null = all), best score per player name, highest first.</summary>
        public List<ScoreEntry> Top(string boardId, int count, string songId, string level = null) => Ranked(boardId, songId, level).Take(count).ToList();

        /// <summary>Scores from different levels aren't comparable, so the boards visitors see are per level (null = all).</summary>
        IEnumerable<ScoreEntry> Ranked(string boardId, string songId, string level = null)
        {
            return Load(boardId).entries
                .Where(x => !x.hidden && (songId == null || x.songId == songId) && (level == null || DifficultyProfile.CurrentId(x.difficulty) == level))
                .GroupBy(x => (x.name ?? "").Trim().ToUpperInvariant())
                .Select(g => g.OrderByDescending(x => x.score).ThenBy(x => x.timestamp, StringComparer.Ordinal).First())
                .OrderByDescending(x => x.score).ThenBy(x => x.timestamp, StringComparer.Ordinal);
        }

        public List<ScoreEntry> All(string boardId) => new List<ScoreEntry>(Load(boardId).entries);

        /// <summary>1-based rank among best-per-name entries for the entry's song (0 if the same name has a better score).</summary>
        public int RankOf(string boardId, ScoreEntry e, string level = null) => Ranked(boardId, e.songId, level).ToList().FindIndex(x => x.id == e.id) + 1;

        public void SetHidden(string boardId, string entryId, bool hidden)
        {
            foreach (var e in Load(boardId).entries) if (e.id == entryId) e.hidden = hidden;
            Save(boardId);
        }

        public int PurgeEmails(string boardId)
        {
            int n = 0;
            foreach (var e in Load(boardId).entries)
                if (!string.IsNullOrEmpty(e.email)) { e.email = null; e.emailConsent = false; e.consentAt = null; n++; }
            WriteFile(PathFor(boardId), Load(boardId), keepPrev: false);
            foreach (var old in new[] { ".prev", ".tmp" }) // these copies still had the addresses
                if (File.Exists(PathFor(boardId) + old)) File.Delete(PathFor(boardId) + old);
            return n;
        }

        /// <summary>Lead list for the client. Emails only for players who opted in.</summary>
        public string ExportCsv(string boardId, string outDir)
        {
            Directory.CreateDirectory(outDir);
            var path = Path.Combine(outDir, $"leads_{Sanitize(boardId)}.csv");
            var sb = new StringBuilder();
            sb.AppendLine("rank,name,email,consent_at,consent_text,score,blocks_sliced_pct,score_pct,max_combo,grade,song,difficulty,brand,event,timestamp,hidden");
            var ordered = Load(boardId).entries.OrderByDescending(x => x.score).ToList();
            for (int i = 0; i < ordered.Count; i++)
            {
                var e = ordered[i];
                bool consent = e.emailConsent && !string.IsNullOrEmpty(e.email);
                sb.Append(i + 1).Append(',')
                  .Append(Csv(e.name)).Append(',')
                  .Append(Csv(consent ? e.email : "")).Append(',')
                  .Append(Csv(consent ? e.consentAt : "")).Append(',')
                  .Append(Csv(consent ? e.consentText : "")).Append(',')
                  .Append(e.score).Append(',')
                  .Append((e.hitRatio * 100f).ToString("0.0", CultureInfo.InvariantCulture)).Append(',')
                  .Append((e.accuracy * 100f).ToString("0.0", CultureInfo.InvariantCulture)).Append(',')
                  .Append(e.maxCombo).Append(',')
                  .Append(Csv(e.rank)).Append(',')
                  .Append(Csv(string.IsNullOrEmpty(e.songTitle) ? e.songId : e.songTitle)).Append(',')
                  .Append(Csv(e.difficulty)).Append(',')
                  .Append(Csv(e.brandId)).Append(',')
                  .Append(Csv(e.eventId)).Append(',')
                  .Append(Csv(e.timestamp)).Append(',')
                  .Append(e.hidden ? "yes" : "no").AppendLine();
            }
            // Same crash-safe swap as the board. If the file is open in Excel, save beside it instead of losing the export.
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(true));
            try { File.Copy(tmp, path, true); }
            catch (IOException)
            {
                path = Path.Combine(outDir, $"leads_{Sanitize(boardId)}_new.csv");
                File.Copy(tmp, path, true);
            }
            File.Delete(tmp);
            return path;
        }

        /// <summary>
        /// Exports from older versions carried a date in the name and still hold email addresses: remove this board's
        /// (leads_board_yyyyMMdd_HHmmss.csv) when emails are erased. Returns how many were removed.
        /// </summary>
        public int DeleteDatedExports(string boardId, string outDir)
        {
            if (!Directory.Exists(outDir)) return 0;
            int n = 0;
            var pattern = new Regex("^leads_" + Regex.Escape(Sanitize(boardId)) + @"_(\d{8}_\d{6}|new)\.csv$");
            foreach (var f in Directory.GetFiles(outDir, "leads_*.csv"))
                if (pattern.IsMatch(Path.GetFileName(f))) { File.Delete(f); n++; }
            return n;
        }

        /// <summary>Add an email to a saved score (visitors are asked after the results, not before the song).</summary>
        public void AttachEmail(string boardId, ScoreEntry e, string email, string consentText)
        {
            e.email = email;
            e.emailConsent = true;
            e.consentAt = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            e.consentText = consentText;
            Save(boardId);
        }

        static string Csv(string s)
        {
            s ??= "";
            // Guard against spreadsheet formula injection from typed names.
            if (s.Length > 0 && "=+-@".IndexOf(s[0]) >= 0) s = "'" + s;
            return s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }
    }

    /// <summary>Front door used by the game: local board is the real one; the online board is a bonus.</summary>
    public class LeaderboardService
    {
        public LocalJsonLeaderboard Local { get; }
        public ILeaderboard Online { get; set; }

        /// <summary>File key: brand + event (operator can start a new event board, e.g. each day).</summary>
        public string BoardId
        {
            get
            {
                string brand = Game.Brand != null && Game.Brand.Active != null ? Game.Brand.Active.brandId : "default";
                string ev = Settings.EventId;
                return ev == "main" ? brand : brand + "_" + ev;
            }
        }

        public LeaderboardService(string dir) { Local = new LocalJsonLeaderboard(dir); }

        public ScoreEntry Submit(string name, string email, bool consent, string consentText, ScoreManager s, Beatmap map)
        {
            bool hasEmail = consent && !string.IsNullOrEmpty(email);
            var now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            var e = new ScoreEntry
            {
                id = Guid.NewGuid().ToString("N"),
                name = name,
                email = hasEmail ? email : null,
                emailConsent = hasEmail,
                consentAt = hasEmail ? now : null,
                consentText = hasEmail ? consentText : null,
                score = s.Score,
                accuracy = s.Percent,
                hitRatio = s.HitRatio,
                maxCombo = s.MaxCombo,
                rank = s.Rank,
                songId = map != null ? map.songId : "",
                songTitle = map != null ? map.title : "",
                brandId = Game.Brand != null && Game.Brand.Active != null ? Game.Brand.Active.brandId : "default",
                boardId = BoardId,
                eventId = Settings.EventId,
                difficulty = Cfg.Difficulty.id,
                timestamp = now
            };
            Local.Submit(e);
            AutoExport();
            if (Online != null)
            {
                var copy = JsonUtility.FromJson<ScoreEntry>(JsonUtility.ToJson(e));
                copy.email = null; // never send lead emails to the platform board
                Online.Submit(copy).ContinueWith(t => { if (t.Exception != null) Debug.LogWarning("[Leaderboard] Online submit failed: " + t.Exception.GetBaseException().Message); });
            }
            return e;
        }

        public string ExportDir => Path.Combine(Application.persistentDataPath, "exports");

        /// <summary>Best scores for a song on the current level.</summary>
        public List<ScoreEntry> Top(int n, string songId) => Local.Top(BoardId, n, songId, Cfg.Difficulty.id);
        public int RankOf(ScoreEntry e) => Local.RankOf(BoardId, e, DifficultyProfile.CurrentId(e.difficulty));
        public void Hide(string id) { Local.SetHidden(BoardId, id, true); AutoExport(); }
        public string ExportCsv() => Local.ExportCsv(BoardId, ExportDir);

        public void AttachEmail(ScoreEntry e, string email, string consentText)
        {
            Local.AttachEmail(string.IsNullOrEmpty(e.boardId) ? BoardId : e.boardId, e, email, consentText);
            AutoExport();
        }

        /// <summary>Removes every address on this board: the board file, its backup and all its exports.</summary>
        public int PurgeEmails()
        {
            int n = Local.PurgeEmails(BoardId);
            Local.DeleteDatedExports(BoardId, ExportDir);
            Local.ExportCsv(BoardId, ExportDir);
            return n;
        }

        /// <summary>Archive this board (it stays on disk with its export) and start an empty one.</summary>
        public void NewBoard()
        {
            AutoExport();
            Settings.EventId = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        }

        public void Counts(out int scores, out int leads)
        {
            scores = leads = 0;
            foreach (var e in Local.All(BoardId)) { scores++; if (e.emailConsent && !string.IsNullOrEmpty(e.email)) leads++; }
        }

        /// <summary>The CSV is rewritten after every score, so nobody has to remember to export at closing time.</summary>
        public void AutoExport()
        {
            try { ExportCsv(); }
            catch (Exception ex) { Debug.LogWarning("[Leaderboard] Automatic export failed: " + ex.Message); }
        }
    }

    /// <summary>Name filter: 12 chars, printable, no profanity, without blocking real names (Nazir, Hancock, Dickson…).</summary>
    public static class WordFilter
    {
        public const int MaxName = 12;

        // Blocked anywhere inside the name (no common names contain these).
        static readonly string[] Strong =
        {
            "fuck", "shit", "cunt", "bitch", "nigg", "whore", "slut", "porn", "penis", "vagina", "wank", "twat", "retard", "pussy"
        };

        // Blocked only as a whole word (they occur inside real names / words).
        static readonly string[] WholeWord =
        {
            "nazi", "nazis", "hitler", "fag", "fags", "dick", "dicks", "cock", "cocks", "kys", "rape", "anal", "bastard", "cum", "sex", "tit", "tits", "ass"
        };

        public static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder();
            foreach (var c in s.Trim())
            {
                if (char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' || c == '.') sb.Append(c);
                if (sb.Length >= MaxName) break;
            }
            return sb.ToString().Trim();
        }

        /// <summary>Safe string to render a stored name (re-validated; files can be edited by hand).</summary>
        public static string Display(string s)
        {
            var c = Clean(s);
            return c.Length == 0 ? "PLAYER" : c;
        }

        static readonly string[] NameA = { "Neon", "Turbo", "Hyper", "Solar", "Cyber", "Laser", "Rapid", "Sonic", "Magma", "Pixel", "Astro", "Swift", "Royal", "Lucky", "Ninja", "Blaze" };
        static readonly string[] NameB = { "Fox", "Wolf", "Hawk", "Lynx", "Orca", "Bear", "Puma", "Owl", "Crow", "Cat", "Ray", "Yak" };

        /// <summary>A fun name like "NeonFox 27" that isn't on the board yet (scores are kept per name).</summary>
        public static string AutoName(Func<string, bool> taken = null)
        {
            string n = "";
            for (int i = 0; i < 40; i++)
            {
                n = NameA[UnityEngine.Random.Range(0, NameA.Length)] + NameB[UnityEngine.Random.Range(0, NameB.Length)] + " " + UnityEngine.Random.Range(10, 100);
                if (taken == null || !taken(n)) break;
            }
            return n;
        }

        static char Leet(char c) => c switch { '0' => 'o', '1' => 'i', '3' => 'e', '4' => 'a', '5' => 's', '7' => 't', '@' => 'a', '$' => 's', _ => c };

        public static bool IsAllowed(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;
            string lower = s.ToLowerInvariant();

            var squashed = new StringBuilder();
            foreach (var c in lower) { char m = Leet(c); if (char.IsLetter(m)) squashed.Append(m); }
            var all = squashed.ToString();
            foreach (var b in Strong) if (all.Contains(b)) return false;

            // Whole words: split on anything that isn't a letter (after leet mapping).
            var words = new List<string> { all }; // "D I C K" / "d.i.c.k" as a whole
            var word = new StringBuilder();
            foreach (var c in lower)
            {
                char m = Leet(c);
                if (char.IsLetter(m)) word.Append(m);
                else { if (word.Length > 0) words.Add(word.ToString()); word.Clear(); }
            }
            if (word.Length > 0) words.Add(word.ToString());
            foreach (var w in words)
                foreach (var b in WholeWord)
                    if (w == b) return false;
            return true;
        }

        public static bool LooksLikeEmail(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 80) return false;
            int at = s.IndexOf('@');
            return at > 0 && at == s.LastIndexOf('@') && s.IndexOf('.', at) > at + 1 && !s.EndsWith(".") && s.IndexOf(' ') < 0;
        }
    }
}
