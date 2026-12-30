using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AccelByte.Models;
using NUnit.Framework;
using BytePop.AGS;
using BytePop.AGS.Engagement;
using UnityEngine;

namespace BytePop.Tests
{
    /// <summary>Gold Bytes on the board, the yellow/gold counters, and reading the assigned weekly goal.</summary>
    public sealed class ByteChallengeTests
    {
        private static BytePopRuleValues NoGold(int moves = 20) =>
            new BytePopRuleValues { initialGoldBytes = 0, goldSpawnChance = 0, moves = moves };

        private static void Fill(BytePopGame game, int color)
        {
            for (int i = 0; i < BytePopGame.CellCount; i++) { game.State.grid[i] = color; game.State.goldBytes[i] = false; }
        }

        private static void PlaceGold(BytePopGame game, int count) =>
            typeof(BytePopGame).GetMethod("PlaceGold", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(game, new object[] { count, null });

        // ---- Gold Bytes on the board ----

        [Test]
        public void NewBoardStartsWithConfiguredGoldAwayFromStarterMatches()
        {
            for (int seed = 0; seed < 20; seed++)
            {
                var game = new BytePopGame(seed: seed);
                Assert.That(game.GoldCount, Is.EqualTo(2));
                foreach (int i in new[] { 8, 9, 10, 30, 31, 32 }) Assert.That(game.IsGold(i), Is.False);
                Assert.That(game.HasMatch(), Is.True);
            }
            var capped = new BytePopGame(seed: 1, rules: new BytePopRuleValues { initialGoldBytes = 5, maxGoldBytes = 3 });
            Assert.That(capped.GoldCount, Is.EqualTo(3));
        }

        [Test]
        public void GoldIsCollectedOnAnyColourWithoutMoveOrGoalCredit()
        {
            var game = new BytePopGame(seed: 3, rules: NoGold());
            Fill(game, 0);
            game.State.grid[5] = 2;
            game.State.yellow = game.YellowTarget; // yellow is complete, so the colour itself is not eligible
            game.State.goldBytes[5] = true;
            game.State.goldBytes[20] = true;
            int moves = game.State.moves;

            var onYellow = game.Tap(5, false);
            var onOther = game.Tap(20, true); // the hammer flag is ignored on gold
            foreach (var r in new[] { onYellow, onOther })
            {
                Assert.That(r.Accepted, Is.True);
                Assert.That(r.GoldCollected, Is.EqualTo(1));
                Assert.That(r.YellowCollected, Is.Zero);
                Assert.That(r.UsedHammer, Is.False);
                Assert.That(r.Cells, Is.Empty);
            }
            Assert.That(game.State.moves, Is.EqualTo(moves));
            Assert.That((game.State.pink, game.State.yellow), Is.EqualTo((0, game.YellowTarget)));
            Assert.That(game.State.grid[5], Is.EqualTo(2), "The tile underneath stays.");
            Assert.That(game.GoldCount, Is.Zero);
        }

        [Test]
        public void GoldIsNotCollectedOnAFinishedAttempt()
        {
            var game = new BytePopGame(seed: 3, rules: NoGold());
            game.State.goldBytes[0] = true;
            game.State.completed = true;
            Assert.That(game.Tap(0, false).Accepted, Is.False);
            Assert.That(game.IsGold(0), Is.True);
        }

        [Test]
        public void GoldBlocksRegularFloodFill()
        {
            var game = new BytePopGame(seed: 3, rules: NoGold());
            Fill(game, 0);
            game.State.grid[0] = game.State.grid[1] = game.State.grid[2] = 1;
            game.State.goldBytes[1] = true;
            Assert.That(game.Group(0), Is.EquivalentTo(new[] { 0 }));
            Assert.That(game.HasMatch(), Is.False);
            Assert.That(game.Tap(0, false).Accepted, Is.False);

            game.State.goldBytes[1] = false;
            Assert.That(game.Group(0), Is.EquivalentTo(new[] { 0, 1, 2 }));
        }

        [Test]
        public void YellowCollectedCountsOnlyYellowTilesAndKeepsTheLevelTotal()
        {
            var game = new BytePopGame(seed: 3, rules: NoGold());
            Fill(game, 0);
            game.State.grid[0] = game.State.grid[1] = game.State.grid[7] = 2;
            game.State.grid[40] = game.State.grid[41] = 1;
            var r = game.Tap(0, false);
            Assert.That(r.YellowCollected, Is.EqualTo(3));
            Assert.That(game.State.yellow, Is.EqualTo(3));
            Assert.That(game.Tap(40, false).YellowCollected, Is.Zero);
            Assert.That(game.State.pink, Is.EqualTo(2));
        }

        [Test]
        public void OrdinaryPopsSpawnGoldUpToTheCap()
        {
            var rules = new BytePopRuleValues { initialGoldBytes = 0, goldSpawnChance = 1, maxGoldBytes = 3, moves = 50,
                pinkTarget = 500, yellowTarget = 500 };
            var game = new BytePopGame(seed: 7, rules: rules);
            for (int round = 0; round < 6; round++)
            {
                for (int i = 0; i < BytePopGame.CellCount; i++) game.State.grid[i] = 1;
                int cell = Enumerable.Range(0, BytePopGame.CellCount).First(i => !game.IsGold(i) && game.Group(i).Length >= 2);
                Assert.That(game.Tap(cell, false).Accepted, Is.True);
                Assert.That(game.GoldCount, Is.EqualTo(Math.Min(3, round + 1)));
            }

            var hammer = new BytePopGame(seed: 7, rules: rules);
            Fill(hammer, 1);
            hammer.Tap(0, true);
            Assert.That(hammer.GoldCount, Is.Zero, "Hammer pops do not spawn gold.");

            var never = new BytePopGame(seed: 7, rules: NoGold());
            Fill(never, 1);
            never.Tap(0, false);
            Assert.That(never.GoldCount, Is.Zero);
        }

        [Test]
        public void GoldNeverCoversTheLastValidMatch()
        {
            var game = new BytePopGame(seed: 11, rules: NoGold());
            Fill(game, 0);
            game.State.grid[0] = game.State.grid[1] = 1;
            PlaceGold(game, 3);
            Assert.That(game.GoldCount, Is.EqualTo(3));
            Assert.That(game.IsGold(0) || game.IsGold(1), Is.False);
            Assert.That(game.HasMatch(), Is.True);
        }

        [Test]
        public void ShuffleMovesGoldWithItsTileAndKeepsTheCount()
        {
            var game = new BytePopGame(seed: 5, rules: NoGold());
            Fill(game, 0);
            game.State.grid[8] = game.State.grid[16] = 1;
            game.State.goldBytes[0] = game.State.goldBytes[40] = true;
            int[] Cells() => Enumerable.Range(0, BytePopGame.CellCount)
                .Select(i => game.State.grid[i] * 2 + (game.State.goldBytes[i] ? 1 : 0)).OrderBy(x => x).ToArray();
            var before = Cells();
            Assert.That(game.Shuffle(), Is.True);
            Assert.That(Cells(), Is.EqualTo(before));
            Assert.That(game.HasMatch(), Is.True);
        }

        [Test]
        public void ShuffleFallbackKeepsGoldAndStillMakesAMatch()
        {
            for (int seed = 0; seed < 20; seed++)
            {
                var game = new BytePopGame(seed: seed, rules: NoGold());
                Fill(game, 0); // no goal colour at all: only the fallback can help
                game.State.goldBytes[23] = game.State.goldBytes[24] = game.State.goldBytes[10] = true;
                Assert.That(game.Shuffle(), Is.True);
                Assert.That(game.GoldCount, Is.EqualTo(3));
                Assert.That(game.HasMatch(), Is.True);
            }
        }

        [Test]
        public void GoldSurvivesLocalSaveAndOldSavesLoadWithoutGold()
        {
            string folder = Path.Combine(Path.GetTempPath(), "BytePopGold-" + Guid.NewGuid());
            try
            {
                var game = new BytePopGame(seed: 2);
                var save = new LocalSave(Path.Combine(folder, "save.json"));
                Assert.That(save.Write(game.State), Is.True);
                var loaded = new BytePopGame(save.Load(), seed: 2);
                Assert.That(loaded.State.goldBytes, Is.EqualTo(game.State.goldBytes));

                // A save written before Gold Bytes has no goldBytes field.
                string json = JsonUtility.ToJson(game.State);
                int start = json.IndexOf("\"goldBytes\"", StringComparison.Ordinal);
                int end = json.IndexOf(']', start) + 1;
                json = json.Remove(start, end - start + (json[end] == ',' ? 1 : 0));
                File.WriteAllText(save.Path, json);
                var legacy = new BytePopGame(save.Load(), seed: 2);
                Assert.That(legacy.State.goldBytes, Has.Length.EqualTo(BytePopGame.CellCount));
                Assert.That(legacy.State.grid, Is.EqualTo(game.State.grid));

                Assert.That(new BytePopGame(new BytePopState { goldBytes = null }).State.goldBytes, Has.Length.EqualTo(BytePopGame.CellCount));
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }

        [Test]
        public void GoldTravelsThroughCloudSaveAndOldRecordsHaveNone()
        {
            var phone = new BytePopGame(seed: 4);
            var fields = CloudProgress.ToFields(phone.State, 2);
            var record = CloudProgress.FromFields(fields);
            Assert.That(record.Attempt.goldBytes, Is.EqualTo(phone.State.goldBytes));

            var tablet = new BytePopGame(seed: 9, rules: NoGold());
            tablet.Continue(record.Attempt);
            Assert.That(tablet.State.goldBytes, Is.EqualTo(phone.State.goldBytes));

            fields.Remove("gold");
            Assert.That(CloudProgress.FromFields(fields).Attempt.goldBytes.Any(g => g), Is.False);
            fields["gold"] = "bad";
            Assert.That(CloudProgress.FromFields(fields).Attempt, Is.Not.Null, "A damaged gold field does not discard the board.");
        }

        // ---- Counters queued by the session ----

        [Test]
        public void SessionQueuesYellowAndGoldPerPlayer()
        {
            string directory = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N"));
            var host = new GameObject("Byte challenge session");
            try
            {
                var session = host.AddComponent<GameSession>();
                session.Initialize(new LocalSave(Path.Combine(directory, "test.json")), 42, NoGold());
                session.RestorePlayer("a", true, new CloudProgress { Level = 3 });
                var state = session.Game.State;
                Fill(session.Game, 0);
                state.grid[0] = state.grid[1] = 2;
                state.goldBytes[10] = state.goldBytes[20] = true;
                int moves = state.moves;

                Assert.That(session.Tap(0, false).YellowCollected, Is.EqualTo(2));
                Assert.That(session.Tap(10, false).GoldCollected, Is.EqualTo(1));
                Assert.That((state.tilesToReport, state.yellowToReport, state.goldToReport), Is.EqualTo((2, 2, 1)));
                Assert.That(state.moves, Is.EqualTo(moves - 1));
                Assert.That(GameSession.HasUnsentCounters(state), Is.True);

                session.RestorePlayer("b", true, new CloudProgress { Level = 3 });
                Assert.That((session.Game.State.yellowToReport, session.Game.State.goldToReport), Is.EqualTo((0, 0)));

                session.RestorePlayer("a", true, new CloudProgress { Level = 3 });
                var restored = session.Game.State;
                Assert.That((restored.yellowToReport, restored.goldToReport), Is.EqualTo((2, 1)));
                Assert.That(restored.goldBytes[10], Is.False);
                Assert.That(restored.goldBytes[20], Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        [Test]
        public void EmptyBatchRestoredFromJsonIsNotPending()
        {
            var state = JsonUtility.FromJson<BytePopState>(JsonUtility.ToJson(new BytePopState()));
            Assert.That(PendingStatistic.IsPending(state.tileBatch), Is.False);
            Assert.That(PendingStatistic.IsPending(state.goldBatch), Is.False);
            Assert.That(PendingStatistic.IsPending(new PendingStatistic { id = "x" }), Is.True);
            Assert.That(GameSession.HasUnsentCounters(state), Is.False);
        }

        // ---- Reading the assigned weekly goal ----

        private static GoalProgressionInfo Goal(string stat, double current, double target, string name = null, string description = null) =>
            new GoalProgressionInfo
            {
                Goal = new ChallengeGoalMeta
                {
                    Name = name, Description = description,
                    RequirementGroups = new[] { new ChallengeRequirement { Predicates = new[] { new ChallengePredicate
                    {
                        ParameterType = "STATISTIC_CYCLE", ParameterName = stat, StatCycleId = "weekly",
                        Matcher = "GREATER_THAN_EQUAL", TargetValue = target
                    }}}}
                },
                RequirementProgressions = new[] { new ChallengeRequirementProgressionResponse
                {
                    ParameterName = stat, StatCycleId = "weekly", CurrentValue = current, TargetValue = target
                }}
            };

        [TestCase("wins", ChallengeMetric.LevelsCompleted)]
        [TestCase("tiles", ChallengeMetric.TilesPopped)]
        [TestCase("yellow", ChallengeMetric.YellowPopped)]
        [TestCase("gold", ChallengeMetric.GoldPopped)]
        [TestCase("something-else", ChallengeMetric.Unknown)]
        public void AssignedGoalReportsItsMetric(string stat, ChallengeMetric expected)
        {
            var state = new SprintStatus();
            ChallengeWrapper.ApplyProgress(state, Goal(stat, 7.0, 20.0), "wins", "tiles", "yellow", "gold");
            Assert.That(state.Metric, Is.EqualTo(expected));
            Assert.That(state.Target, Is.EqualTo(expected == ChallengeMetric.Unknown ? 0 : 20));
            Assert.That(state.Progress, Is.EqualTo(expected == ChallengeMetric.Unknown ? 0 : 7));
            Assert.That(state.ShowsStars, Is.EqualTo(expected == ChallengeMetric.LevelsCompleted));
            Assert.That(state.TracksTiles, Is.EqualTo(expected == ChallengeMetric.TilesPopped));
        }

        [Test]
        public void NumericProgressRoundsDownAndEmptyCodesNeverMatch()
        {
            var state = new SprintStatus();
            ChallengeWrapper.ApplyProgress(state, Goal("gold", 14.9, 15.0), "wins", "tiles", "yellow", "gold");
            Assert.That((state.Progress, state.Target), Is.EqualTo((14, 15)));

            var old = new SprintStatus();
            ChallengeWrapper.ApplyProgress(old, Goal("", 1, 3), "wins", "tiles", "", null);
            Assert.That(old.Metric, Is.EqualTo(ChallengeMetric.Unknown));
        }

        [Test]
        public void GoalNameAndDescriptionFillTheCardWithOldFallback()
        {
            var state = new SprintStatus { Title = "Weekly Star Sprint" };
            ChallengeWrapper.ApplyText(state, Goal("yellow", 0, 20, "Color Rush", "Collect 20 yellow Bytes").Goal);
            Assert.That((state.Title, state.Goal), Is.EqualTo(("Color Rush", "Collect 20 yellow Bytes")));

            var old = new SprintStatus { Title = "Weekly Star Sprint" };
            ChallengeWrapper.ApplyText(old, Goal("wins", 0, 3, "Win 3 levels this week", " ").Goal);
            Assert.That((old.Title, old.Goal), Is.EqualTo(("Weekly Star Sprint", "Win 3 levels this week")));
        }

        [Test]
        public void DeploymentNamesTheChallengeStatistics()
        {
            var config = BytePopDeployment.Current;
            Assert.That(config.yellowPopped, Is.EqualTo("bytepop-yellow-popped"));
            Assert.That(config.goldPopped, Is.EqualTo("bytepop-gold-popped"));
        }

        [TestCase("bytepop-event-golden-bytes", "bytepop-event-golden-bytes")]
        [TestCase(" Bytepop-Event-Color-Rush ", "bytepop-event-color-rush")]
        [TestCase("a-challenge-added-later", "a-challenge-added-later")]
        [TestCase("weekly-code", "weekly-code")]
        [TestCase(" ", "weekly-code")]
        [TestCase(null, "weekly-code")]
        public void FeaturedRecordNamesTheChallenge(object value, string expected)
        {
            var record = new Dictionary<string, object> { ["event"] = value };
            Assert.That(ChallengeWrapper.ChallengeFor(record, "weekly-code"), Is.EqualTo(expected));
        }

        [Test]
        public void MissingFeaturedRecordShowsTheWeeklyChallenge()
        {
            Assert.That(ChallengeWrapper.ChallengeFor(null, "weekly-code"), Is.EqualTo("weekly-code"));
            Assert.That(ChallengeWrapper.ChallengeFor(new Dictionary<string, object>(), "weekly-code"), Is.EqualTo("weekly-code"));
        }

        [Test]
        public void FailedReadDropsTheCardOnlyWhenAnotherEventIsFeatured()
        {
            var host = new GameObject("Featured event session");
            try
            {
                var session = host.AddComponent<GameSession>();
                using var progress = new BytePopProgressController(session, session, null, null, "featured-test");
                void Finish(SprintStatus value) => typeof(BytePopProgressController)
                    .GetMethod("FinishSprintRead", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(progress, new object[] { 0, value });
                object wrapper = typeof(BytePopProgressController)
                    .GetField("challenge", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(progress);
                void Feature(string code) => typeof(ChallengeWrapper).GetProperty("Featured").SetValue(wrapper, code);

                var shown = new SprintStatus { Challenge = "rush", EndsAt = DateTimeOffset.UtcNow.AddDays(1) };
                Finish(shown);
                Finish(null); // the record itself could not be read
                Assert.That(progress.Sprint, Is.SameAs(shown));
                Feature("rush");
                Finish(null);
                Assert.That(progress.Sprint, Is.SameAs(shown));
                Feature("gold");
                Finish(null);
                Assert.That(progress.Sprint, Is.Null);
                Assert.That(progress.SprintMessage, Is.Not.Null);
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }
    }
}
