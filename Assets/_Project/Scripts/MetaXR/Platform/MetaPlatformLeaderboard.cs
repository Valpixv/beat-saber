#if META_PLATFORM_SDK
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Oculus.Platform;
using UnityEngine;

namespace BoothSaber.MetaXR
{
    /// <summary>
    /// Optional "all-events" board on the Meta Horizon platform (Engagement → Leaderboards in the developer dashboard).
    /// Entries are tied to the headset's Meta account, so the typed player name travels in extraData.
    /// The local JSON board remains the source of truth; failures here are logged and ignored.
    /// Requires the App ID in Oculus/OculusPlatformSettings and a board named <see cref="BoardName"/>.
    /// </summary>
    public class MetaPlatformLeaderboard : ILeaderboard
    {
        public const string BoardName = "booth_saber_all_events";
        bool ready, failed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            if (UnityEngine.Application.platform != RuntimePlatform.Android) return; // headset only
            XRPlatformHooks.OnlineLeaderboardFactory = () => new MetaPlatformLeaderboard();
        }

        public MetaPlatformLeaderboard()
        {
            try
            {
                Core.AsyncInitialize().OnComplete(m =>
                {
                    if (m.IsError) { failed = true; Debug.LogWarning("[MetaPlatform] Init failed: " + m.GetError().Message); }
                    else ready = true;
                });
            }
            catch (System.Exception ex)
            {
                failed = true;
                Debug.LogWarning("[MetaPlatform] Not configured (App ID?): " + ex.Message);
            }
        }

        public Task Submit(ScoreEntry e)
        {
            var tcs = new TaskCompletionSource<bool>();
            if (!ready || failed) { tcs.SetResult(false); return tcs.Task; }
            var extra = Encoding.UTF8.GetBytes(e.name ?? "");
            Leaderboards.WriteEntry(BoardName, e.score, extra).OnComplete(m =>
            {
                if (m.IsError) Debug.LogWarning("[MetaPlatform] WriteEntry: " + m.GetError().Message);
                tcs.TrySetResult(!m.IsError);
            });
            return tcs.Task;
        }

        public Task<List<ScoreEntry>> Top(string boardId, int count)
        {
            var tcs = new TaskCompletionSource<List<ScoreEntry>>();
            if (!ready || failed) { tcs.SetResult(new List<ScoreEntry>()); return tcs.Task; }
            Leaderboards.GetEntries(BoardName, count, LeaderboardFilterType.None, LeaderboardStartAt.Top).OnComplete(m =>
            {
                var list = new List<ScoreEntry>();
                if (!m.IsError && m.Data != null)
                    foreach (var en in m.Data)
                        list.Add(new ScoreEntry
                        {
                            id = en.ID.ToString(),
                            name = en.ExtraData != null && en.ExtraData.Length > 0 ? Encoding.UTF8.GetString(en.ExtraData) : "Player",
                            score = (int)en.Score,
                            boardId = boardId
                        });
                tcs.TrySetResult(list);
            });
            return tcs.Task;
        }
    }
}
#endif
