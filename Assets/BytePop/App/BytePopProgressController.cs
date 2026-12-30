using System;
using System.Collections;
using AccelByte.Core;
using BytePop.AGS;
using BytePop.AGS.Monetization;
using UnityEngine;
using BytePop.AGS.Engagement;
using BytePop.AGS.Storage;

namespace BytePop
{
    public sealed class BytePopProgressController : IDisposable
    {
        private readonly MonoBehaviour host;
        private readonly GameSession session;
        private readonly BytePopCommerce commerce;
        private readonly CloudSaveWrapper cloud;
        private readonly StatisticsWrapper stats;
        private readonly ChallengeWrapper challenge;
        private readonly CoinWallet wallet;
        private readonly LevelRewardWrapper levelReward;
        private readonly string playerId;
        private Coroutine sync;
        private bool cloudReady, cloudCheckRequested, disposed, refreshRequested, syncRequested;
        private float lastSprintRead;
        private int sprintRead;
        private int levelPublished;
        private bool publishingLevel;
        private Action<bool> levelWaiters;


        public SprintStatus Sprint { get; private set; }
        public bool LoadingSprint { get; private set; }
        private readonly SprintClaim claim = new SprintClaim();
        public bool Claiming => claim.Busy;
        public string SprintMessage { get; private set; }
        public int RewardLevel { get; private set; }
        public int RewardAmount { get; private set; }
        public bool IsLevelRewardPending(int level)
        {
            if (RewardLevel == level) return false;
            var state = session.Game.State;
            return state.rewardCheckLevel == level || state.winsToReport.Exists(win => win.level == level);
        }
        public event Action Changed;
        /// <summary>The board was replaced by the one saved from another device.</summary>
        public event Action BoardReplaced;
        public event Action ClaimConfirmed;
        /// <summary>Says whether the board may be replaced now, with no animation, popup or purchase in progress.</summary>
        public Func<bool> CanReplaceBoard { private get; set; }
        /// <summary>False while this device has progress that Cloud Save does not have yet.</summary>
        public bool CloudUpToDate => !session.Game.State.cloudWritePending;

        public BytePopProgressController(MonoBehaviour host, GameSession session, BytePopCommerce commerce,
            ApiClient api, string playerId)
        {
            this.host = host;
            this.session = session;
            this.commerce = commerce;
            this.playerId = playerId;
            cloud = new CloudSaveWrapper(api);
            stats = new StatisticsWrapper(api);
            challenge = new ChallengeWrapper(api, () => !disposed);
            wallet = new CoinWallet(api);
            levelReward = new LevelRewardWrapper(api, () => !disposed);
            session.ProgressSaved += RequestSync;
        }

        public void Restore(Action ready)
        {
            cloud.Read((success, progress) =>
            {
                if (disposed) return;
                cloudReady = success;
                session.RestorePlayer(playerId, success, progress);
                ready();
                PublishCurrentLevel();
                RefreshSprint();
                RequestSync();
            });
        }

        public void PublishCurrentLevel(Action<bool> completed = null)
        {
            if (disposed) { completed?.Invoke(false); return; }
            int level = session.Game.State.level;
            if (level <= levelPublished) { completed?.Invoke(true); return; }
            levelWaiters += completed;
            if (publishingLevel) return;
            publishingLevel = true;
            stats.PublishLevel(level, ok =>
            {
                if (disposed) return;
                publishingLevel = false;
                if (ok)
                {
                    levelPublished = level;
                    if (session.Game.State.level > level) { PublishCurrentLevel(); return; }
                }
                var notify = levelWaiters;
                levelWaiters = null;
                notify?.Invoke(ok);
            });
        }

        /// <summary>Looks for progress saved from another device.</summary>
        public void CheckCloud()
        {
            cloudCheckRequested = true;
            RequestSync();
        }

        /// <summary>Uploads and reports now instead of at the next interval.</summary>
        public void RequestSync()
        {
            if (disposed) return;
            syncRequested = true;
            if (sync == null) sync = host.StartCoroutine(Sync());
        }

        private IEnumerator Sync()
        {
            // Defer the first operation so the coroutine handle is set even for synchronous callbacks.
            yield return null;
            while (!disposed)
            {
                syncRequested = false;
                yield return SyncCloud();
                var state = session.Game.State;
                if (state.winsToReport.Count > 0)
                {
                    while (state.winsToReport.Count > 0)
                    {
                        var win = state.winsToReport[0];
                        if (!win.submitted && !win.rewardResolved)
                        {
                            int? expected = null;
                            levelReward.Read(amount => expected = amount);
                            yield return new WaitUntil(() => expected.HasValue);
                            win.expectedReward = expected.Value;
                            if (win.expectedReward > 0)
                            {
                                bool balanceRead = false;
                                wallet.Read(value => { win.walletBefore = value ?? -1; balanceRead = true; });
                                yield return new WaitUntil(() => balanceRead);
                            }
                            win.rewardResolved = true;
                        }
                        bool reported = false;
                        yield return ProgressReport.Submit(stats, session.Save, BytePopDeployment.Current.wins, win, success => reported = success);
                        if (!reported) break;
                        state.winsToReport.RemoveAt(0);
                        if (win.expectedReward > 0 && win.walletBefore >= 0)
                        {
                            state.rewardBalanceBefore = win.walletBefore;
                            state.rewardCheckLevel = win.level;
                            state.expectedLevelCredit = state.rewardAmountForLevel = win.expectedReward;
                        }
                        else commerce.RefreshAssets();
                        if (Sprint == null || Sprint.Metric == ChallengeMetric.LevelsCompleted)
                            RefreshSprint();
                        if (!session.Save()) break;
                    }
                }
                if (state.rewardCheckLevel > 0)
                {
                    bool read = false;
                    int? balance = null;
                    wallet.Read(value => { balance = value; read = true; });
                    yield return new WaitUntil(() => read);
                    commerce.RefreshAssets();
                    if (state.rewardBalanceBefore >= 0 && balance.HasValue && balance.Value == (long)state.rewardBalanceBefore + state.expectedLevelCredit)
                    {
                        RewardLevel = state.rewardCheckLevel;
                        RewardAmount = state.rewardAmountForLevel;
                        state.rewardCheckLevel = 0;
                        state.expectedLevelCredit = state.rewardAmountForLevel = 0;
                        session.Save();
                    }
                }
                Changed?.Invoke();
                // Tile reporting must not hold up a confirmed level reward.
                if (GameSession.HasUnsentCounters(state))
                    foreach (var counter in Counters)
                        yield return ReportCounter(state, counter);
                float nextPoll = Time.realtimeSinceStartup + 5;
                yield return new WaitUntil(() => syncRequested || Time.realtimeSinceStartup >= nextPoll);
            }
        }

        /// <summary>A client statistic counted on the board and sent in batches, each with its own update id.</summary>
        private sealed class Counter
        {
            public Func<BytePopDeployment, string> Code;
            public ChallengeMetric Metric;
            public Func<BytePopState, int> Unsent;
            public Action<BytePopState, int> SetUnsent;
            public Func<BytePopState, PendingStatistic> Batch;
            public Action<BytePopState, PendingStatistic> SetBatch;
        }

        private static readonly Counter[] Counters =
        {
            new Counter { Code = d => d.tiles, Metric = ChallengeMetric.TilesPopped,
                Unsent = s => s.tilesToReport, SetUnsent = (s, v) => s.tilesToReport = v,
                Batch = s => s.tileBatch, SetBatch = (s, b) => s.tileBatch = b },
            new Counter { Code = d => d.yellowPopped, Metric = ChallengeMetric.YellowPopped,
                Unsent = s => s.yellowToReport, SetUnsent = (s, v) => s.yellowToReport = v,
                Batch = s => s.yellowBatch, SetBatch = (s, b) => s.yellowBatch = b },
            new Counter { Code = d => d.goldPopped, Metric = ChallengeMetric.GoldPopped,
                Unsent = s => s.goldToReport, SetUnsent = (s, v) => s.goldToReport = v,
                Batch = s => s.goldBatch, SetBatch = (s, b) => s.goldBatch = b },
        };

        // Moves the unsent count into a batch with a fresh id, then sends it once. A lost response is checked
        // through the id on the next pass instead of being sent again.
        private IEnumerator ReportCounter(BytePopState state, Counter counter)
        {
            string code = counter.Code(BytePopDeployment.Current);
            // An older deployment file without this statistic keeps the count until one is generated.
            if (string.IsNullOrEmpty(code)) yield break;
            if (!PendingStatistic.IsPending(counter.Batch(state)) && counter.Unsent(state) > 0)
            {
                counter.SetBatch(state, new PendingStatistic { id = Guid.NewGuid().ToString("N"), amount = counter.Unsent(state) });
                counter.SetUnsent(state, 0);
            }
            var batch = counter.Batch(state);
            if (!PendingStatistic.IsPending(batch)) yield break;
            bool reported = false;
            yield return ProgressReport.Submit(stats, session.Save, code, batch, success => reported = success);
            if (!reported || disposed) yield break;
            counter.SetBatch(state, null);
            session.Save();
            if (Sprint?.Metric == counter.Metric) RefreshSprint();
        }

        // Reads before every write, so another device's newer save is noticed instead of overwritten.
        private IEnumerator SyncCloud()
        {
            if (cloudReady && !cloudCheckRequested && !session.Game.State.cloudWritePending) yield break;
            bool read = false;
            CloudProgress remote = null;
            cloud.Read((ok, progress) => { cloudReady = ok; remote = progress; read = true; });
            yield return new WaitUntil(() => read);
            if (disposed || !cloudReady) yield break;
            if (remote?.Replaces(session.Game.State) == true && CanReplaceBoard?.Invoke() == false)
            {
                // Try again on the next pass.
                cloudCheckRequested = true;
                yield break;
            }
            cloudCheckRequested = false;
            if (session.ResolveCloudRead(remote))
            {
                PublishCurrentLevel();
                BoardReplaced?.Invoke();
            }
            if (!session.Game.State.cloudWritePending) yield break;

            int revision = session.Game.State.cloudRevision + 1, changes = session.Changes;
            bool finished = false;
            cloud.Write(session.Game.State, revision, ok =>
            {
                if (!disposed && ok) session.CloudSaved(revision, changes);
                finished = true;
            });
            yield return new WaitUntil(() => finished);
        }

        public void RefreshExpiredSprint()
        {
            bool needsRefresh = Sprint == null || Sprint.EndsAt <= DateTimeOffset.UtcNow;
            if (needsRefresh && !Claiming && !LoadingSprint &&
                Time.realtimeSinceStartup - lastSprintRead >= 15f) RefreshSprint();
        }

        /// <summary>Re-reads the Sprint. The current one stays on screen meanwhile, and if the read fails.</summary>
        public void RefreshSprint()
        {
            if (disposed) return;
            if (LoadingSprint || Claiming) { refreshRequested = true; return; }
            LoadingSprint = true;
            lastSprintRead = Time.realtimeSinceStartup;
            SprintMessage = null;
            Changed?.Invoke();
            int read = ++sprintRead;
            challenge.Read(value => FinishSprintRead(read, value));
        }

        private void FinishSprintRead(int read, SprintStatus value)
        {
            if (disposed || read != sprintRead) return;
            if (value != null) Sprint = value;
            else if (Sprint?.EndsAt <= DateTimeOffset.UtcNow || NoLongerFeatured(Sprint, challenge.Featured)) Sprint = null;
            SprintMessage = Sprint == null ? "Weekly challenge unavailable. Try again." : null;
            LoadingSprint = false;
            Changed?.Invoke();
            if (refreshRequested) { refreshRequested = false; RefreshSprint(); }
        }

        /// <summary>True when AGS now features another challenge, so the one on screen must not stay.</summary>
        public static bool NoLongerFeatured(SprintStatus shown, string featured) =>
            shown?.Challenge != null && featured != null && shown.Challenge != featured;

        public void ClaimSprint()
        {
            if (disposed || !claim.TryStart(Sprint)) return;
            // Drop a refresh that is still running: its answer predates this claim.
            sprintRead++;
            LoadingSprint = false;
            SprintMessage = null;
            Changed?.Invoke();
            // Confirm against the claimed challenge, even if another event is featured meanwhile.
            string claimed = Sprint.Challenge;
            challenge.Claim(Sprint.RewardIds, succeeded =>
            {
                if (disposed) return;
                // Read back before enabling another claim, including after an uncertain response.
                Sprint = null;
                commerce.RefreshAssets();
                challenge.Read(claimed, value =>
                {
                    if (disposed) return;
                    SprintMessage = claim.Finish(value, succeeded);
                    if (value?.Claimed == true) ClaimConfirmed?.Invoke();
                    Sprint = value;
                    commerce.RefreshAssets();
                    Changed?.Invoke();
                    if (refreshRequested) { refreshRequested = false; RefreshSprint(); }
                });
            });
        }

        public void Dispose()
        {
            disposed = true;
            session.ProgressSaved -= RequestSync;
            if (sync != null) host.StopCoroutine(sync);
        }
    }
}
