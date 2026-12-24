using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.LowLevel;

namespace BoothSaber
{
    /// <summary>
    /// Records the picture frame by frame at an exact 60 fps, however slow the PC is: for trailers and for judging effects
    /// one frame at a time. The bot plays.
    ///   -record &lt;folder&gt; -from &lt;song seconds&gt; -to &lt;song seconds&gt; [-song id] [-view motion] [-recordsize 960x540]
    /// Instead of -from and -to: -last = the last block of the song, -part countdown, or -part result (after -from seconds of play).
    /// </summary>
    public class FrameRecorder : MonoBehaviour
    {
        /// <summary>The recording is finished (read by the editor tool that started it).</summary>
        public static bool Done;

        const float Fps = 60f;
        string dir;
        float from, to;
        int width = 960, height = 540, frame;
        bool live, always;
        string part;
        RenderTexture rt;
        Texture2D copy;
        readonly StringBuilder hits = new StringBuilder();

        void Awake()
        {
            Done = false;
            dir = CommandLine.Get("-record");
            from = CommandLine.GetFloat("-from", 5f);
            to = CommandLine.GetFloat("-to", 7f);
            var size = (CommandLine.Get("-recordsize") ?? "").Split('x');
            if (size.Length == 2 && int.TryParse(size[0], out int w) && int.TryParse(size[1], out int h)) { width = w; height = h; }
            Directory.CreateDirectory(dir);
            SongConductor.FrameClock = true;
            Time.captureDeltaTime = 1f / Fps;
        }

        IEnumerator Start()
        {
            while (Game.Flow == null || Game.Flow.State != BoothState.Attract || Game.Impact == null) yield return null;
            var cam = Game.Rig.Cam;
            rt = new RenderTexture(width, height, 24);
            copy = new Texture2D(width, height, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            cam.enabled = false; // only drawn when a frame is recorded, so everything before it runs fast
            yield return null;
            var flow = Game.Flow;
            flow.BotForPlay = true;
            flow.PressStart();
            yield return null;
            if (flow.State == BoothState.NameEntry) flow.QuickName();
            yield return null;
            string id = CommandLine.Get("-song");
            var song = flow.Songs[0];
            foreach (var s in flow.Songs) if (s.id == id) song = s;
            if (flow.State == BoothState.SongSelect) flow.ChooseSong(song);
            float limit = Time.time + 60f;
            part = CommandLine.Get("-part");
            if (part == "countdown")
            {
                while (!Object.FindAnyObjectByType<StampIn>() && Time.time < limit) yield return null;
                live = always = true;
                Hook(true);
                yield return new WaitForSeconds(3.2f);
                Finish();
                yield break;
            }
            while (flow.State != BoothState.Playing && Time.time < limit) yield return null;
            if (CommandLine.Has("-last"))
            {
                var notes = Game.Conductor.Map.notes;
                for (int i = notes.Count - 1; i >= 0; i--) if (notes[i].kind != NoteKind.Bomb) { from = notes[i].time - 0.35f; to = from + 2.2f; break; }
            }
            if (CommandLine.Get("-view") == "motion") Game.Rig.LookFromMotion();
            Game.Cutter.NoteCut += (n, c) => hits.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0} t={1:0.000} {2} {3} acc={4:0.0} pre={5} speed={6:0.0}",
                frame, Game.Conductor.SongTime, n.Kind, c.verdict, c.accuracyPts, c.preSwingPts, c.speed));
            if (part == "result")
            {
                while (Game.Conductor.SongTime < from) yield return null;
                flow.Go(BoothState.Results);
                live = always = true;
                Hook(true);
                yield return new WaitForSeconds(3.2f);
                Finish();
                yield break;
            }
            live = true;
            Hook(true);
            while (flow.State == BoothState.Playing && Game.Conductor.SongTime < to) yield return null;
            Finish();
        }

        void Finish()
        {
            Hook(false);
            File.WriteAllText(Path.Combine(dir, "hits.txt"), hits.ToString());
            Debug.Log("[Recorder] " + frame + " frames in " + dir);
            Time.captureDeltaTime = 0f;
            SongConductor.FrameClock = false;
            Done = true;
            if (!Application.isEditor) Application.Quit();
        }

        /// <summary>Draw after everything else in the frame, when the particles have moved too.</summary>
        void Hook(bool on)
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            var last = loop.subSystemList[loop.subSystemList.Length - 1];
            var list = new System.Collections.Generic.List<PlayerLoopSystem>(last.subSystemList ?? new PlayerLoopSystem[0]);
            list.RemoveAll(s => s.type == typeof(FrameRecorder));
            if (on) list.Add(new PlayerLoopSystem { type = typeof(FrameRecorder), updateDelegate = Shoot });
            last.subSystemList = list.ToArray();
            loop.subSystemList[loop.subSystemList.Length - 1] = last;
            PlayerLoop.SetPlayerLoop(loop);
        }

        void Shoot()
        {
            if (!live || !this || !always && Game.Conductor.SongTime < from) return;
            Game.Rig.Cam.Render();
            var before = RenderTexture.active;
            RenderTexture.active = rt;
            copy.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            RenderTexture.active = before;
            File.WriteAllBytes(Path.Combine(dir, frame.ToString("0000") + ".jpg"), copy.EncodeToJPG(92));
            frame++;
        }

        void OnDestroy() { if (live) Hook(false); }
    }
}
