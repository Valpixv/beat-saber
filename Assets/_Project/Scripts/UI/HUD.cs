using System.Text;
using TMPro;
using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// In-run HUD on both sides of the note lanes, sized to read on the TV cast as well as in the headset:
    /// score + multiplier (left), combo + blocks sliced % + live rank (right), song title/progress (top),
    /// and a live top-5 for this song (far left) so spectators see the race.
    /// </summary>
    public class HUD : MonoBehaviour
    {
        TextMeshPro score, mult, combo, comboLabel, pct, pctLabel, rank, title, board;
        Transform left, right, top, side;
        Transform progressFill;
        readonly Renderer[] multPips = new Renderer[8];
        Renderer flash;
        float multPunch, comboPunch, scorePunch, rankPunch, flashT, rolling;
        Color hitColor = Color.white;
        int lastCombo, lastMult = 1, seenScore;
        float boardRefresh;
        System.Collections.Generic.List<ScoreEntry> boardCache;
        string boardSong;

        public void Build()
        {
            left = Group("HUD_Left");
            right = Group("HUD_Right");
            top = Group("HUD_Top");
            side = Group("HUD_Board");

            score = UIKit.Text(left, "0", 0.22f, Color.white);
            score.transform.localPosition = new Vector3(0, 0.3f, 0);
            mult = UIKit.Text(left, "x1", 0.26f, Color.white);
            mult.transform.localPosition = new Vector3(0, -0.02f, 0);
            for (int i = 0; i < 8; i++)
            {
                var pip = new GameObject("Pip" + i);
                pip.transform.SetParent(left, false);
                pip.transform.localPosition = new Vector3(-0.35f + i * 0.1f, -0.3f, 0);
                pip.transform.localScale = new Vector3(0.075f, 0.045f, 1f);
                pip.AddComponent<MeshFilter>().sharedMesh = UIKit.SharedQuad;
                var r = pip.AddComponent<MeshRenderer>();
                r.sharedMaterial = UIKit.ButtonMat;
                multPips[i] = r;
            }

            combo = UIKit.Text(right, "0", 0.28f, Color.white);
            combo.transform.localPosition = new Vector3(0, 0.32f, 0);
            comboLabel = UIKit.Text(right, "COMBO", 0.09f, new Color(1, 1, 1, 0.75f));
            comboLabel.transform.localPosition = new Vector3(0, 0.1f, 0);
            pct = UIKit.Text(right, "100%", 0.13f, Color.white);
            pct.transform.localPosition = new Vector3(0, -0.08f, 0);
            pctLabel = UIKit.Text(right, "BLOCKS SLICED", 0.075f, new Color(1, 1, 1, 0.65f));
            pctLabel.transform.localPosition = new Vector3(0, -0.2f, 0);
            rank = UIKit.Text(right, "SS", 0.2f, new Color(1f, 0.85f, 0.3f));
            rank.transform.localPosition = new Vector3(0, -0.38f, 0);
            rank.fontStyle = FontStyles.Bold;

            title = UIKit.Text(top, "", 0.13f, new Color(1, 1, 1, 0.85f));
            title.transform.localPosition = new Vector3(0, 0.14f, 0);
            var bg = new GameObject("ProgressBg");
            bg.transform.SetParent(top, false);
            bg.transform.localScale = new Vector3(2f, 0.04f, 1);
            bg.AddComponent<MeshFilter>().sharedMesh = UIKit.SharedQuad;
            var bgr = bg.AddComponent<MeshRenderer>();
            bgr.sharedMaterial = UIKit.PanelMat;
            BrandColor.Apply(bgr, new Color(1, 1, 1, 0.15f));
            var fill = new GameObject("ProgressFill");
            fill.transform.SetParent(top, false);
            fill.AddComponent<MeshFilter>().sharedMesh = UIKit.SharedQuad;
            var fr = fill.AddComponent<MeshRenderer>();
            fr.sharedMaterial = UIKit.ButtonMat;
            BrandColor.Apply(fr, new Color(1, 1, 1, 0.8f));
            progressFill = fill.transform;
            progressFill.localPosition = new Vector3(0, 0, -0.002f);

            board = UIKit.Text(side, "", 0.13f, Color.white, TextAnchor.UpperLeft);

            // Combo-break flash: a red bar under the lanes (no full-screen vignette: that's uncomfortable in VR).
            var fl = new GameObject("BreakFlash");
            fl.transform.SetParent(transform, false);
            fl.AddComponent<MeshFilter>().sharedMesh = UIKit.SharedQuad;
            flash = fl.AddComponent<MeshRenderer>();
            flash.sharedMaterial = Assets.MakeAdditive("BS_Flash", Assets.SoftDot);
            // Lies flat on the floor across the hit zone.
            fl.transform.SetPositionAndRotation(new Vector3(0, 0.02f, Cfg.HitZ + 1.5f), Quaternion.Euler(90, 0, 0));
            fl.transform.localScale = new Vector3(3.5f, 3.5f, 1f);
            flash.enabled = false;

            Show(false);
        }

        Transform Group(string n)
        {
            var t = new GameObject(n).transform;
            t.SetParent(transform, false);
            return t;
        }

        public void Layout()
        {
            float y = Cfg.ChestY + 0.15f;
            left.SetPositionAndRotation(new Vector3(-2.2f, y, 4.2f), Quaternion.Euler(0, -18f, 0));
            right.SetPositionAndRotation(new Vector3(2.2f, y, 4.2f), Quaternion.Euler(0, 18f, 0));
            top.SetPositionAndRotation(new Vector3(0, Cfg.ChestY + 2.3f, 6f), Quaternion.identity);
            side.SetPositionAndRotation(new Vector3(-3.9f, Cfg.ChestY + 2.05f, 5.2f), Quaternion.Euler(0, -28f, 0)); // above the score block
        }

        public void Show(bool on)
        {
            if (on && !gameObject.activeSelf)
            {
                // New run: force every text to refresh once.
                shownScore = shownMult = shownCombo = shownPct = shownTarget = shownProgress = -1;
                shownRank = null;
                boardShownScore = -1;
                boardCache = null;
            }
            gameObject.SetActive(on);
        }

        public void SetTitle(string t)
        {
            if (!title) return;
            if (t.Length > 40) t = t.Substring(0, 38) + "…";
            title.text = t;
        }

        public void FlashBreak() { flashT = 1f; }

        // Last values written to each text: strings are only rebuilt when the number behind them changes,
        // so the HUD makes no garbage on a normal frame (it used to allocate several strings every frame).
        int shownScore = -1, shownMult = -1, shownCombo = -1, shownPct = -1, shownTarget = -1, shownProgress = -1;
        string shownRank;

        void Update()
        {
            var s = Game.Score;
            if (s == null) return;
            var brand = Game.Brand.Active;
            // Every hit makes the numbers jump in the colour of the hand.
            float dt = Time.deltaTime;
            if (s.Score != shownScore)
            {
                if (s.Score < shownScore || shownScore < 0) rolling = shownScore = s.Score;
                else
                {
                    if (s.Score != seenScore) scorePunch = 1f;
                    rolling = Mathf.MoveTowards(rolling, s.Score, Mathf.Max(8f, (s.Score - rolling) * 14f + 60f) * dt); // the score runs up instead of jumping
                    shownScore = s.Score - rolling < 1f ? s.Score : Mathf.Max(shownScore, (int)rolling);
                }
                score.text = shownScore.ToString("N0");
            }
            seenScore = s.Score;
            if (s.Multiplier != lastMult) { multPunch = 1f; lastMult = s.Multiplier; }
            if (s.Combo != lastCombo) { if (s.Combo > lastCombo) { comboPunch = 1f; hitColor = Game.Impact ? Game.Impact.LastColor : Color.white; } lastCombo = s.Combo; }
            if (s.Multiplier != shownMult) { shownMult = s.Multiplier; mult.text = "x" + s.Multiplier; shownTarget = -1; }
            Punch(mult, ref multPunch, 0.8f, dt * 2.6f, s.Multiplier >= 8 ? new Color(1f, 0.85f, 0.25f) : Color.white, brand.accentColor);
            Punch(score, ref scorePunch, 0.22f, dt * 5f, Color.white, hitColor);
            int target = s.MultTarget;
            if (target != shownTarget || s.MultProgress != shownProgress)
            {
                shownTarget = target;
                shownProgress = s.MultProgress;
                for (int i = 0; i < multPips.Length; i++)
                {
                    bool visible = s.Multiplier < 8 && i < target;
                    multPips[i].enabled = visible;
                    if (visible) BrandColor.Apply(multPips[i], i < s.MultProgress ? brand.accentColor : new Color(1, 1, 1, 0.15f));
                }
            }
            if (s.Combo != shownCombo) { shownCombo = s.Combo; combo.text = s.Combo.ToString(); }
            Punch(combo, ref comboPunch, 0.55f, dt * 4.5f, Color.white, hitColor);
            int p100 = Mathf.RoundToInt(s.LiveHitRatio * 100f);
            if (p100 != shownPct) { shownPct = p100; pct.text = p100 + "%"; }
            string lr = s.LiveRank;
            if (lr != shownRank) { shownRank = lr; rank.text = lr; rankPunch = 1f; }
            Punch(rank, ref rankPunch, 0.7f, dt * 3f, RankColor(lr), Color.white);

            float p = Game.Conductor.Progress;
            progressFill.localScale = new Vector3(2f * p, 0.04f, 1f);
            progressFill.localPosition = new Vector3(-1f + p, 0, -0.002f);

            if (flashT > 0f)
            {
                flash.enabled = true;
                BrandColor.Apply(flash, new Color(1f, 0.15f, 0.1f, 0.5f * flashT));
                flashT = Mathf.MoveTowards(flashT, 0f, Time.deltaTime * 3f);
            }
            else if (flash.enabled) flash.enabled = false;

            UpdateBoard(s);
        }

        /// <summary>A number jumps up in a colour and settles again, a little below its size first.</summary>
        static void Punch(TextMeshPro t, ref float k, float size, float step, Color rest, Color hit)
        {
            if (k <= 0f && t.color == rest) return;
            k = Mathf.Max(0f, k - step);
            t.transform.localScale = Vector3.one * (1f + size * k * k - 0.12f * size * Mathf.Sin(Mathf.PI * k));
            t.color = Color.Lerp(rest, Color.Lerp(hit, Color.white, 0.35f), k);
        }

        int boardShownScore = -1;
        readonly StringBuilder boardSb = new StringBuilder(256);

        void UpdateBoard(ScoreManager s)
        {
            var map = Game.Conductor.Map;
            if (map == null || Game.Flow == null || Game.Flow.State != BoothState.Playing)
            {
                if (boardShownScore != -2) { board.text = ""; boardShownScore = -2; }
                return;
            }
            boardRefresh -= Time.deltaTime;
            bool refreshed = false;
            if (boardCache == null || boardSong != map.songId || boardRefresh <= 0f)
            {
                boardCache = Game.Board.Top(5, map.songId);
                boardSong = map.songId;
                boardRefresh = 5f;
                refreshed = true;
            }
            if (!refreshed && s.Score == boardShownScore) return; // nothing changed: keep the text as it is
            boardShownScore = s.Score;
            var sb = boardSb;
            sb.Clear().Append("TOP 5 · THIS SONG\n");
            bool placed = false;
            int shown = 0;
            for (int i = 0; i < boardCache.Count && shown < 5; i++)
            {
                if (!placed && s.Score > boardCache[i].score)
                {
                    sb.Append("► ").Append(WordFilter.Display(Game.Flow.PlayerName)).Append("  ").Append(s.Score.ToString("N0")).Append('\n');
                    placed = true; shown++;
                    if (shown >= 5) break;
                }
                sb.Append(i + 1).Append(". ").Append(WordFilter.Display(boardCache[i].name)).Append("  ").Append(boardCache[i].score.ToString("N0")).Append('\n');
                shown++;
            }
            if (!placed && shown < 5) sb.Append("► ").Append(WordFilter.Display(Game.Flow.PlayerName)).Append("  ").Append(s.Score.ToString("N0"));
            board.text = sb.ToString();
        }

        public static Color RankColor(string r)
        {
            switch (r)
            {
                case "SS": return new Color(1f, 0.85f, 0.25f);
                case "S": return new Color(1f, 0.95f, 0.6f);
                case "A": return new Color(0.5f, 1f, 0.6f);
                case "B": return new Color(0.5f, 0.8f, 1f);
                default: return new Color(0.85f, 0.85f, 0.85f);
            }
        }
    }
}
