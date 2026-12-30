using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using BytePop.AGS.Engagement;
using BytePop.AGS.Storage;

namespace BytePop.Tests
{
    public sealed class ProgressionTests
    {
        private string directory;
        private GameObject host;
        private LocalSave save;
        private GameSession session;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N"));
            save = new LocalSave(Path.Combine(directory, "test.json"));
            host = new GameObject("Test game session");
            session = host.AddComponent<GameSession>();
            // No Gold Bytes, so taps on fixed cells always reach the tile underneath.
            session.Initialize(save, 42, new BytePopRuleValues { initialGoldBytes = 0, goldSpawnChance = 0 });
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(host);
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        [Test]
        public void RestoresAttemptOnlyForSamePlayerAndLevel()
        {
            session.RestorePlayer("first", true, new CloudProgress { Level = 16 });
            session.Game.State.moves = 9;
            session.Game.State.tilesToReport = 2;
            Assert.That(session.Save(), Is.True);

            session.RestorePlayer("second", false, null);
            Assert.That(session.Game.State.level, Is.EqualTo(1));
            Assert.That(session.Game.State.tilesToReport, Is.Zero);
            session.RestorePlayer("first", true, new CloudProgress { Level = 16 });
            Assert.That(session.Game.State.moves, Is.EqualTo(9));
            Assert.That(session.Game.State.tilesToReport, Is.EqualTo(2));
            session.RestorePlayer("first", true, new CloudProgress { Level = 17 });
            Assert.That(session.Game.State.level, Is.EqualTo(17));
            Assert.That(session.Game.State.moves, Is.EqualTo(20));
        }

        [Test]
        public void PersistedWinIsQueuedOnceAcrossRestoration()
        {
            session.RestorePlayer("test", true, new CloudProgress { Level = 14 });
            var state = session.Game.State;
            state.yellow = 7;
            state.pink = 5;
            state.grid[0] = state.grid[1] = 1;
            Assert.That(session.Tap(0, false).Won, Is.True);
            var id = state.winsToReport[0].id;

            session.RestorePlayer("test", false, null);
            Assert.That(session.Game.State.completed, Is.True);
            Assert.That(session.Game.State.winsToReport.Count, Is.EqualTo(1));
            Assert.That(session.Game.State.winsToReport[0].id, Is.EqualTo(id));
            Assert.That(session.Tap(0, false).Won, Is.False);
            Assert.That(session.Game.State.winsToReport.Count, Is.EqualTo(1));
        }

        [Test]
        public void LateMissingRecordImportsOriginalLevelOnce()
        {
            var legacy = new BytePopGame(seed: 10).State;
            legacy.level = 18;
            Assert.That(save.Write(legacy), Is.True);

            session.RestorePlayer("first", false, null);
            Assert.That(session.Game.State.level, Is.EqualTo(1));
            session.ResolveCloudRead(null);
            Assert.That(session.Game.State.level, Is.EqualTo(18));
            Assert.That(session.Game.State.cloudWritePending, Is.True);

            session.RestorePlayer("second", true, null);
            Assert.That(session.Game.State.level, Is.EqualTo(1));
            session.RestorePlayer("first", true, new CloudProgress { Level = 18 });
            Assert.That(session.Game.State.level, Is.EqualTo(18));
        }

        [Test]
        public void LoadingOverlayFillsCanvasAndBlocksInputAroundCenteredSpinner()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/BytePop/Prefabs/Containers/LoadingOverlay.prefab");
            var instance = UnityEngine.Object.Instantiate(prefab, host.transform);
            var overlay = instance.GetComponent<LoadingOverlayView>();
            var rect = (RectTransform)instance.transform;
            var backdrop = instance.GetComponent<UnityEngine.UI.Image>();
            var spinner = instance.GetComponentInChildren<LoadingSpinner>();
            overlay.Show();
            Assert.That(overlay.IsVisible, Is.True);
            Assert.That(rect.anchorMin, Is.EqualTo(Vector2.zero));
            Assert.That(rect.anchorMax, Is.EqualTo(Vector2.one));
            Assert.That(backdrop.raycastTarget, Is.True);
            Assert.That(spinner.rectTransform.anchoredPosition, Is.EqualTo(Vector2.zero));
            Assert.That(spinner.GetComponent<CanvasRenderer>(), Is.Not.Null);
            Assert.That(spinner.raycastTarget, Is.False);
            overlay.Hide();
            Assert.That(overlay.IsVisible, Is.False);
        }

        [Test]
        public void LevelCompleteShowsOnlyTheCoinRewardWhenAvailable()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/BytePop/Prefabs/Modals/LevelCompleteModal.prefab");
            var instance = UnityEngine.Object.Instantiate(prefab, host.transform);
            var modal = instance.GetComponent<LevelCompleteModalController>();
            modal.Display(0);
            Assert.That(instance.activeSelf, Is.True);
            Assert.That(modal.rewards.gameObject.activeSelf, Is.False);
            modal.Display(91);
            Assert.That(modal.rewards.gameObject.activeSelf, Is.True);
            Assert.That(modal.rewards.left.text, Is.EqualTo("+91 coins"));
            Assert.That(modal.rewards.right.gameObject.activeSelf, Is.False);
            Assert.That(modal.rewards.rightIcon.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void ConfirmedLevelRewardDoesNotWaitForSprintRefresh()
        {
            using var progress = new BytePopProgressController(session, session, null, null, "test");
            var state = session.Game.State;
            int level = state.level;
            state.rewardCheckLevel = level;
            typeof(BytePopProgressController).GetProperty(nameof(BytePopProgressController.LoadingSprint)).SetValue(progress, true);
            Assert.That(progress.IsLevelRewardPending(level), Is.True);

            state.rewardCheckLevel = 0;
            typeof(BytePopProgressController).GetProperty(nameof(BytePopProgressController.RewardLevel)).SetValue(progress, level);
            Assert.That(progress.IsLevelRewardPending(level), Is.False);
        }

        [Test]
        public void RuleChangesApplyToNextAttemptAndKeepLegacyTargets()
        {
            var legacy = new BytePopState();
            legacy.moves = 11;
            legacy.pink = 3;
            var rules = new BytePopRuleValues { startingLevel = 4, moves = 27, pinkTarget = 9,
                yellowTarget = 6 };
            var game = new BytePopGame(legacy, seed: 42, rules: rules);
            Assert.That(game.State.moves, Is.EqualTo(11));
            Assert.That(game.PinkTarget, Is.EqualTo(7));
            Assert.That(game.State.pink, Is.EqualTo(3));
            game.NextLevel();
            Assert.That(game.State.moves, Is.EqualTo(27));
            Assert.That(game.PinkTarget, Is.EqualTo(9));
            Assert.That(game.YellowTarget, Is.EqualTo(6));
            Assert.That(BytePopGame.IsValid(game.State), Is.True);
            Assert.That(new BytePopGame(rules: rules).State.level, Is.EqualTo(4));
        }

        [Test]
        public void AssignedTileGoalUsesAgsProgressWithoutCallingItStars()
        {
            var goal = new AccelByte.Models.GoalProgressionInfo
            {
                Goal = new AccelByte.Models.ChallengeGoalMeta
                {
                    RequirementGroups = new[] { new AccelByte.Models.ChallengeRequirement
                    {
                        Predicates = new[] { new AccelByte.Models.ChallengePredicate
                        {
                            ParameterType = "STATISTIC_CYCLE", ParameterName = "tiles",
                            StatCycleId = "weekly", Matcher = "GREATER_THAN_EQUAL", TargetValue = 25
                        }}
                    }}
                },
                RequirementProgressions = new[] { new AccelByte.Models.ChallengeRequirementProgressionResponse
                {
                    ParameterName = "tiles", StatCycleId = "weekly", CurrentValue = 18, TargetValue = 25
                }}
            };
            var state = new SprintStatus();
            ChallengeWrapper.ApplyProgress(state, goal, "wins", "tiles");
            Assert.That(state.Target, Is.EqualTo(25));
            Assert.That(state.Progress, Is.EqualTo(18));
            Assert.That(state.ShowsStars, Is.False);
        }

        [Test]
        public void LostResponseOnlyReadsBackAndNeverRepeatsIncrement()
        {
            var stats = new FakeStats();
            var entry = new PendingStatistic { id = "win", amount = 1 };
            bool result = true;
            Drain(ProgressReport.Submit(stats, () => true, "wins", entry, ok => result = ok));
            Assert.That(result, Is.False);
            Assert.That(entry.submitted, Is.True);

            Drain(ProgressReport.Submit(stats, () => true, "wins", entry, ok => result = ok));
            Assert.That(result, Is.False);
            stats.AcceptedId = "win";
            Drain(ProgressReport.Submit(stats, () => true, "wins", entry, ok => result = ok));
            Assert.That(result, Is.True);
            Assert.That(stats.Writes, Is.EqualTo(1));
        }

        [Test]
        public void AmbiguousClaimWaitsForStatusAndBlocksRepeatWhenClaimed()
        {
            var claim = new SprintClaim();
            var eligible = new SprintStatus { RewardIds = new[] { "reward" } };
            Assert.That(claim.TryStart(eligible), Is.True);
            Assert.That(claim.TryStart(eligible), Is.False);
            var readBack = new SprintStatus { Claimed = true };
            Assert.That(claim.Finish(readBack, false), Is.Null);
            Assert.That(claim.TryStart(readBack), Is.False);
        }

        private static void Drain(IEnumerator routine)
        {
            while (routine.MoveNext()) { }
        }

        private sealed class FakeStats : IProgressStatistics
        {
            public int Writes;
            public string AcceptedId;
            public void Increment(string code, int count, string id, Action<StatSubmission> done)
            { Writes++; done(StatSubmission.Unknown); }
            public void HasUpdate(string code, string id, Action<bool> done) => done(id == AcceptedId);
        }
    }
}
