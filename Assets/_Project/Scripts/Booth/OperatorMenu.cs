using System.Text;
using TMPro;
using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// The operator's side of the booth: three small pages and one status line.
    /// Opens with both grips + both thumbstick clicks held for 3 s (impossible to do while playing), or F1 on a PC.
    /// </summary>
    public class OperatorMenu : MonoBehaviour
    {
        public bool IsOpen { get; private set; }

        enum Page { Main, More, Board, Hide, Pin }
        Page page;
        Transform root, holdRing;
        TextMeshPro statusText;
        float gripHold, statusTimer;
        string note = "", pinBuffer = "";
        TextMeshPro pinField;

        static readonly Color Normal = new Color(0.18f, 0.22f, 0.32f, 0.97f), Good = new Color(0.12f, 0.5f, 0.26f, 0.97f), Danger = new Color(0.55f, 0.16f, 0.16f, 0.97f);

        void Awake()
        {
            root = new GameObject("OperatorUI").transform;
            root.SetParent(transform, false);
        }

        void Update()
        {
            bool combo = XRInputs.Grip(0) && XRInputs.Grip(1) && XRInputs.StickClick(0) && XRInputs.StickClick(1);
            gripHold = combo ? gripHold + Time.unscaledDeltaTime : 0f;
            ShowHoldProgress(combo && !IsOpen ? gripHold / 3f : -1f);
            if (gripHold >= 3f && !IsOpen) { gripHold = -999f; Open(); }
            if (DesktopInput.KeyDown(DKey.F1)) { if (IsOpen) Close(); else Open(); }
            if (!IsOpen) return;
            if (DesktopInput.KeyDown(DKey.Escape)) { Close(); return; }
            if (page == Page.Pin) foreach (char c in DesktopInput.TypedThisFrame) if (char.IsDigit(c)) PinDigit(c);

            statusTimer -= Time.unscaledDeltaTime;
            if (statusTimer <= 0f && statusText) { statusTimer = 0.5f; statusText.text = StatusLine(); }
        }

        void ShowHoldProgress(float k)
        {
            if (k < 0f) { if (holdRing) holdRing.gameObject.SetActive(false); return; }
            if (!holdRing)
            {
                holdRing = new GameObject("HoldRing").transform;
                holdRing.SetParent(transform, false);
                holdRing.gameObject.AddComponent<MeshFilter>().sharedMesh = UIKit.SharedQuad;
                holdRing.gameObject.AddComponent<MeshRenderer>().sharedMaterial = Assets.MakeAdditive("BS_HoldRing", Assets.Ring);
            }
            holdRing.gameObject.SetActive(true);
            var cam = Game.Rig.Cam.transform;
            holdRing.position = cam.position + cam.forward * 0.8f;
            holdRing.rotation = Quaternion.LookRotation(cam.forward);
            holdRing.localScale = Vector3.one * Mathf.Lerp(0.05f, 0.25f, k);
        }

        public void Open()
        {
            if (IsOpen || Game.Flow == null) return;
            IsOpen = true;
            note = "";
            Game.Flow.OnMenuOpened();
            Show(string.IsNullOrEmpty(Game.Brand.Active.operatorPin) || Game.Harness != null ? Page.Main : Page.Pin);
            Game.Harness?.LogNote("Operator menu opened");
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            statusText = null;
            UIKit.Clear(root);
            Game.Flow.OnMenuClosed();
        }

        void Say(string s) { note = s; Show(page); }

        // ------------------------------------------------------------------ pages

        void Show(Page p)
        {
            if (p != page) { if (p == Page.Main || p == Page.More || p == Page.Board) { if (note.Length > 0 && page != Page.Hide) note = ""; } page = p; }
            UIKit.Clear(root);
            statusText = null;
            pinField = null;
            switch (p)
            {
                case Page.Main: Main(); break;
                case Page.More: More(); break;
                case Page.Board: Board(); break;
                case Page.Hide: Hide(); break;
                case Page.Pin: Pin(); break;
            }
        }

        const float W = 1.15f, Row = 0.135f;

        Transform Panel(string title, int rows, out float y)
        {
            var r = new GameObject("Operator").transform;
            r.SetParent(root, false);
            UIKit.PlaceInFront(r, 1.35f, 0.25f);
            float h = 0.42f + rows * Row;
            var p = UIKit.Panel(r, new Vector2(W + 0.15f, h), new Color(0.03f, 0.03f, 0.05f, 0.97f));
            UIKit.Text(p, title, 0.06f, new Color(1f, 0.7f, 0.3f)).transform.localPosition = new Vector3(0, h / 2 - 0.07f, 0);
            y = h / 2 - 0.21f;
            float foot = -h / 2;
            if (note.Length > 0) UIKit.Wrap(UIKit.Text(p, note, 0.032f, new Color(1f, 0.85f, 0.4f)), W).transform.localPosition = new Vector3(0, foot + 0.14f, -0.01f);
            statusText = UIKit.Text(p, StatusLine(), 0.028f, new Color(1, 1, 1, 0.6f));
            UIKit.Fit(statusText, W + 0.05f);
            statusText.transform.localPosition = new Vector3(0, foot + 0.05f, -0.01f);
            return p;
        }

        static UIButton Btn(Transform p, ref float y, string label, System.Action a, Color? c = null)
        {
            var b = UIKit.Button(p, label, new Vector2(W, Row - 0.02f), new Vector3(0, y, -0.01f), a, c ?? Normal, 0.05f);
            y -= Row;
            return b;
        }

        void Main()
        {
            var flow = Game.Flow;
            bool run = flow.InRun, brands = Game.Brand.Packs.Count > 1 && Game.Brand.CanSwitch;
            var p = Panel("OPERATOR", 4 + (run ? 1 : 0) + (brands ? 1 : 0), out float y);
            var level = Btn(p, ref y, "LEVEL: " + Cfg.Difficulty.label, () => { flow.SetLevel(DifficultyProfile.Next(Cfg.Difficulty, Game.Mode)); Show(Page.Main); });
            if (run) { level.Interactable = false; level.Refresh(); }
            Btn(p, ref y, Game.Mode == BoothMode.Motion ? "MEASURE PLAYER AGAIN" : "RECENTER", () => Say(flow.Recenter()));
            if (run) Btn(p, ref y, "END RUN", () => { Close(); flow.EndRun(); }, Danger);
            if (brands) Btn(p, ref y, "BRAND: " + Game.Brand.Active.brandName, () => { Game.Brand.Cycle(1); Show(Page.Main); });
            Btn(p, ref y, "MORE", () => Show(Page.More));
            Btn(p, ref y, "CLOSE", Close, Good);
        }

        void More()
        {
            var flow = Game.Flow;
            bool dev = Application.isEditor || Debug.isDebugBuild, view = Game.Rig.PassthroughAvailable;
            var p = Panel("MORE", 4 + (view ? 1 : 0) + (dev ? 1 : 0), out float y);
            Btn(p, ref y, $"AUDIO SYNC ({Settings.AudioOffsetMs:+0;-0;0} ms)", () => { Close(); flow.StartAudioSync(); });
            if (view)
                Btn(p, ref y, Settings.Passthrough ? "VIEW: PASSTHROUGH" : "VIEW: ARENA", () =>
                {
                    Settings.Passthrough = !Settings.Passthrough;
                    Game.Rig.SetPassthrough(Settings.Passthrough);
                    Show(Page.More);
                });
            Btn(p, ref y, "LEADS & BOARD", () => Show(Page.Board));
            Btn(p, ref y, "HIDE A NAME", () => Show(Page.Hide));
            if (dev) Btn(p, ref y, "DEMO RUN (DEVELOPMENT)", () => { Close(); flow.DemoRun(); });
            Btn(p, ref y, "BACK", () => Show(Page.Main), Good);
        }

        void Board()
        {
            var p = Panel("LEADS & BOARD", 4, out float y);
            Btn(p, ref y, "EXPORT NOW", () =>
            {
                try
                {
                    string path = Game.Board.ExportCsv();
                    if (!Application.isMobilePlatform && Game.Harness == null) Application.OpenURL("file:///" + Game.Board.ExportDir.Replace('\\', '/'));
                    Say("Saved " + System.IO.Path.GetFileName(path) + (Application.isMobilePlatform ? ". Copy it with the Brand Wizard: Pull leads from Quest." : "."));
                }
                catch (System.Exception ex) { Say("Export failed: " + ex.Message); }
            });
            Btn(p, ref y, "NEW BOARD (HOLD)", () => { Game.Board.NewBoard(); Say("New empty board. The old one is kept, with its export."); }, Danger).HoldSeconds = 2f;
            Btn(p, ref y, "ERASE EMAILS (HOLD)", () => Say("Erased " + Game.Board.PurgeEmails() + " email address(es) from this board and its exports."), Danger).HoldSeconds = 2f;
            Btn(p, ref y, "BACK", () => Show(Page.More), Good);
        }

        void Hide()
        {
            // This board's best names, with the newest score first (that's usually the one to hide).
            var all = Game.Board.Local.All(Game.Board.BoardId).FindAll(e => !e.hidden);
            var list = Game.Board.Local.Top(Game.Board.BoardId, 7, null);
            if (all.Count > 0) { var last = all[all.Count - 1]; list.RemoveAll(e => e.id == last.id); list.Insert(0, last); }
            var p = Panel("HIDE A NAME", Mathf.Max(1, list.Count) + 1, out float y);
            foreach (var e in list)
            {
                UIKit.Text(p, $"{WordFilter.Display(e.name)}   {e.score:N0}", 0.045f, Color.white, TextAnchor.MiddleLeft).transform.localPosition = new Vector3(-W / 2, y, -0.01f);
                string id = e.id;
                UIKit.Button(p, "HIDE", new Vector2(0.25f, Row - 0.03f), new Vector3(W / 2 - 0.13f, y, -0.01f), () => { Game.Board.Hide(id); Show(Page.Hide); }, Danger, 0.04f);
                y -= Row;
            }
            if (list.Count == 0) { UIKit.Text(p, "No scores on this board.", 0.045f, Color.white).transform.localPosition = new Vector3(0, y, -0.01f); y -= Row; }
            Btn(p, ref y, "BACK", () => Show(Page.More), Good);
        }

        void Pin()
        {
            pinBuffer = "";
            var p = Panel("PIN", 6, out float y);
            pinField = UIKit.Text(p, "", 0.09f, Color.white);
            pinField.transform.localPosition = new Vector3(0, y, 0);
            for (int d = 0; d < 10; d++)
            {
                int digit = d, col = d == 0 ? 1 : (d - 1) % 3, r = d == 0 ? 3 : (d - 1) / 3;
                UIKit.Button(p, d.ToString(), new Vector2(0.2f, Row - 0.02f), new Vector3((col - 1) * 0.23f, y - (r + 1) * Row, -0.01f), () => PinDigit((char)('0' + digit)), Normal, 0.06f);
            }
            y -= 5 * Row;
            Btn(p, ref y, "CANCEL", Close);
        }

        void PinDigit(char c)
        {
            string pin = Game.Brand.Active.operatorPin;
            pinBuffer += c;
            if (pinBuffer == pin) { Show(Page.Main); return; }
            if (pinBuffer.Length >= pin.Length) { pinBuffer = ""; if (pinField) pinField.text = "WRONG"; return; }
            if (pinField) pinField.text = new string('*', pinBuffer.Length);
        }

        // ------------------------------------------------------------------ status

        static readonly StringBuilder sb = new StringBuilder();

        /// <summary>One line that answers "is everything OK?" before the doors open.</summary>
        static string StatusLine()
        {
            sb.Clear();
            if (Game.Mode == BoothMode.Motion) sb.Append(XRPlatformHooks.BodyTracker != null ? XRPlatformHooks.BodyTracker.Status : "camera tracking is missing from this build");
            else if (Game.Rig.IsXR)
            {
                float hz = XRPlatformHooks.Platform != null ? XRPlatformHooks.Platform.RefreshRate : 0f;
                if (hz > 0f) sb.Append(hz.ToString("0")).Append(" Hz · ");
                sb.Append("battery ").Append(Pct(SystemInfo.batteryLevel)).Append(" (L ").Append(Pct(XRInputs.Battery(0))).Append(" R ").Append(Pct(XRInputs.Battery(1))).Append(')');
            }
            else sb.Append("desktop test");
            Game.Board.Counts(out int scores, out int leads);
            sb.Append(" · sync ").Append(Settings.AudioOffsetMs.ToString("+0;-0;0")).Append(" ms · board ").Append(scores).Append(" · leads ").Append(leads);
            int bad = Game.Library.Errors.Count;
            sb.Append(bad == 0 ? " · songs OK" : " · " + bad + " song problem(s), see log");
            if (!string.IsNullOrEmpty(Game.Board.Local.RecoveryWarning)) sb.Append(" · board was restored from backup");
            return sb.ToString();
        }

        static string Pct(float v) => v < 0f ? "?" : (v * 100f).ToString("0") + "%";
    }
}
