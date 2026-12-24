using System.Collections.Generic;
using UnityEngine;

namespace BoothSaber
{
    /// <summary>Pulls walls from a pool and moves them with the song clock (sibling of NoteSpawner).</summary>
    [DefaultExecutionOrder(-290)]
    public class WallSpawner : MonoBehaviour
    {
        public readonly List<Wall> Active = new List<Wall>();
        public bool Running { get; private set; }
        public int Spawned { get; private set; }
        public int Total => map != null ? map.obstacles.Count : 0;
        public int Overflows { get; private set; }

        readonly Stack<Wall> pool = new Stack<Wall>();
        Transform poolRoot;
        Beatmap map;
        int next;

        /// <summary>Called when a wall's back passes the player (for "walls dodged").</summary>
        public event System.Action<Wall> WallPassed;

        void Awake()
        {
            poolRoot = new GameObject("WallPool").transform;
            poolRoot.SetParent(transform, false);
            for (int i = 0; i < 4; i++) pool.Push(Wall.Create(poolRoot));
        }

        public void Begin(Beatmap m)
        {
            Clear();
            map = m;
            next = 0;
            Spawned = 0;
            // Prewarm to this map's peak so nothing is instantiated mid-song.
            int peak = m.obstacles.Count > 0 ? m.PeakWalls(Cfg.TravelTime + 1f) + 1 : 0;
            while (pool.Count < peak) pool.Push(Wall.Create(poolRoot));
            Running = m.obstacles.Count > 0;
        }

        public void Clear()
        {
            for (int i = Active.Count - 1; i >= 0; i--) Release(Active[i]);
            Active.Clear();
            Running = false;
        }

        public bool AllDone => map == null || (next >= map.obstacles.Count && Active.Count == 0);

        void Release(Wall w)
        {
            w.gameObject.SetActive(false);
            pool.Push(w);
        }

        void Update()
        {
            if (!Running || map == null) return;
            var c = Game.Conductor;
            if (c.IsPaused) return;
            float t = c.SongTime;
            var brand = Game.Brand.Active;

            while (next < map.obstacles.Count && map.obstacles[next].time - t <= Cfg.TravelTime)
            {
                var d = map.obstacles[next++];
                Wall w;
                if (pool.Count > 0) w = pool.Pop(); else { Overflows++; w = Wall.Create(poolRoot); }
                w.Setup(d, brand);
                w.UpdatePose(t);
                w.gameObject.SetActive(true);
                Active.Add(w);
                Spawned++;
            }

            for (int i = Active.Count - 1; i >= 0; i--)
            {
                var w = Active[i];
                w.UpdatePose(t);
                if (!w.Counted && w.Back < -0.3f)
                {
                    w.Counted = true;
                    WallPassed?.Invoke(w);
                }
                if (w.Back < Cfg.DespawnZ)
                {
                    Active.RemoveAt(i);
                    Release(w);
                }
            }
        }
    }
}
