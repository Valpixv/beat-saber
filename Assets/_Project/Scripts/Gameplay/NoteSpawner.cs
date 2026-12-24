using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoothSaber
{
    /// <summary>Pulls notes from pools and places each so it arrives exactly on its beat.</summary>
    [DefaultExecutionOrder(-300)]
    public class NoteSpawner : MonoBehaviour
    {
        public readonly List<Note> Active = new List<Note>();
        public bool Running { get; private set; }
        public int Spawned { get; private set; }
        public Beatmap Map => map;

        public event Action<Note> NoteMissed;

        readonly Dictionary<NoteKind, Stack<Note>> pools = new Dictionary<NoteKind, Stack<Note>>();
        readonly Dictionary<NoteKind, Note> prototypes = new Dictionary<NoteKind, Note>();
        Transform poolRoot;
        Beatmap map;
        int next;
        int serial;
        public int Overflows { get; private set; }

        void Awake()
        {
            poolRoot = new GameObject("NotePool").transform;
            poolRoot.SetParent(transform, false);
        }

        /// <summary>Rebuild pools from the active BrandPack prototypes. Never during a run.</summary>
        public void Rebuild(Note left, Note right, Note bomb, int prewarm = 24)
        {
            Clear();
            foreach (var st in pools.Values)
                while (st.Count > 0) { var n = st.Pop(); if (n) Destroy(n.gameObject); }
            pools.Clear();
            prototypes[NoteKind.Left] = left;
            prototypes[NoteKind.Right] = right;
            prototypes[NoteKind.Bomb] = bomb;
            foreach (var kv in prototypes)
            {
                var st = new Stack<Note>();
                pools[kv.Key] = st;
                int count = kv.Key == NoteKind.Bomb ? prewarm / 2 : prewarm;
                for (int i = 0; i < count; i++) st.Push(Make(kv.Key));
            }
        }

        Note Make(NoteKind kind)
        {
            var n = Instantiate(prototypes[kind], poolRoot);
            n.gameObject.SetActive(false);
            return n;
        }

        Note Get(NoteKind kind)
        {
            var st = pools[kind];
            if (st.Count > 0) return st.Pop();
            Overflows++;
            return Make(kind);
        }

        void Release(Note n)
        {
            n.gameObject.SetActive(false);
            pools[n.Kind].Push(n);
        }

        public void Begin(Beatmap m)
        {
            Clear();
            // Prewarm pools to this map's peak so nothing is instantiated mid-song.
            int peak = m.PeakConcurrent(Cfg.TravelTime + 0.5f) + 4;
            foreach (var kind in new[] { NoteKind.Left, NoteKind.Right, NoteKind.Bomb })
            {
                if (!pools.ContainsKey(kind)) continue;
                int alive = 0;
                while (pools[kind].Count + alive < peak) { pools[kind].Push(Make(kind)); }
            }
            map = m;
            next = 0;
            Spawned = 0;
            Running = true;
        }

        public void Clear()
        {
            for (int i = Active.Count - 1; i >= 0; i--) Release(Active[i]);
            Active.Clear();
            Running = false;
        }

        public bool AllDone => map == null || (next >= map.notes.Count && Active.Count == 0);

        /// <summary>Nothing left to cut after this block: the song's final hit.</summary>
        public bool IsLast(Note n)
        {
            if (map == null) return false;
            for (int i = next; i < map.notes.Count; i++) if (map.notes[i].kind != NoteKind.Bomb) return false;
            foreach (var a in Active) if (a != n && !a.Resolved && !a.IsBomb) return false;
            return true;
        }

        void Update()
        {
            if (!Running || map == null) return;
            var c = Game.Conductor;
            if (c.IsPaused) return;
            float t = c.SongTime;
            var brand = Game.Brand.Active;

            while (next < map.notes.Count && map.notes[next].time - t <= Cfg.TravelTime)
            {
                var d = map.notes[next++];
                var n = Get(d.kind);
                Color col = d.kind == NoteKind.Left ? brand.leftColor : d.kind == NoteKind.Right ? brand.rightColor : brand.bombColor;
                n.Setup(d, col, serial++);
                n.UpdatePose(t);
                n.gameObject.SetActive(true);
                Active.Add(n);
                Spawned++;
            }

            for (int i = Active.Count - 1; i >= 0; i--)
            {
                var n = Active[i];
                n.UpdatePose(t);
                if (!n.Resolved && n.Z < Cfg.HitZ - Cfg.WindowBack)
                {
                    n.Resolved = true;
                    if (!n.IsBomb)
                    {
                        n.ShowMissed(brand.missColor);
                        NoteMissed?.Invoke(n);
                    }
                }
                if (n.Z < Cfg.DespawnZ)
                {
                    Active.RemoveAt(i);
                    Release(n);
                }
            }
        }

        /// <summary>Called by CutDetector: the note is replaced by debris immediately.</summary>
        public void ResolveCut(Note n)
        {
            n.Resolved = true;
            int i = Active.IndexOf(n);
            if (i >= 0) Active.RemoveAt(i);
            Release(n);
        }
    }
}
