using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using BytePop.AGS.Storage;
using UnityEngine;

namespace BytePop.Tests
{
    /// <summary>Two sessions with separate local saves stand in for two devices on one account.</summary>
    public sealed class CloudResumeTests
    {
        private string directory;
        private GameObject host;
        private GameSession phone, tablet;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N"));
            host = new GameObject("Cloud resume tests");
            phone = Device("phone");
            tablet = Device("tablet");
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(host);
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        [Test]
        public void AnotherDeviceContinuesTheSameBoard()
        {
            Pop(phone);
            var record = Upload(phone);
            Assert.That(tablet.ResolveCloudRead(record), Is.True);
            AssertSameBoard(phone, tablet);
            Assert.That(tablet.Game.State.tilesToReport, Is.Zero, "Only the device that popped tiles reports them.");

            Pop(tablet);
            Assert.That(phone.ResolveCloudRead(Upload(tablet)), Is.True);
            AssertSameBoard(tablet, phone);
            Assert.That(phone.Game.State.tilesToReport, Is.GreaterThan(0));
        }

        [Test]
        public void OwnSaveIsNotMistakenForAnotherDevice()
        {
            Pop(phone);
            // The save reached AGS but its response was lost, and the player kept playing.
            var record = Record(phone, 1);
            Pop(phone);
            int moves = phone.Game.State.moves;
            Assert.That(phone.ResolveCloudRead(record), Is.False);
            Assert.That(phone.Game.State.moves, Is.EqualTo(moves));
            Assert.That(phone.Game.State.cloudWritePending, Is.True);
            Assert.That(phone.Game.State.cloudRevision, Is.EqualTo(1));
        }

        [Test]
        public void CloudBoardWinsWhenBothDevicesChangedTheLevel()
        {
            Pop(phone);
            var record = Upload(phone);
            Pop(tablet);
            int unsent = tablet.Game.State.tilesToReport;
            Assert.That(tablet.ResolveCloudRead(record), Is.True);
            AssertSameBoard(phone, tablet);
            Assert.That(tablet.Game.State.tilesToReport, Is.EqualTo(unsent));
            Assert.That(tablet.Game.State.cloudWritePending, Is.False);
        }

        [Test]
        public void FinishedLevelIsNotReplacedByAnUnfinishedOne()
        {
            Pop(phone);
            var unfinished = Upload(phone);
            Win(tablet);
            Assert.That(tablet.ResolveCloudRead(unfinished), Is.False);
            var won = Upload(tablet);
            Pop(phone);
            Assert.That(phone.ResolveCloudRead(won), Is.True);
            Assert.That(phone.Game.Won, Is.True);
            Assert.That(phone.Game.State.winsToReport, Is.Empty);
        }

        [Test]
        public void HigherLevelWinsAndUnsentWinsSurvive()
        {
            Win(tablet);
            Assert.That(tablet.ResolveCloudRead(new CloudProgress { Level = 15, Revision = 4, Writer = "other" }), Is.True);
            Assert.That(tablet.Game.State.level, Is.EqualTo(15));
            Assert.That(tablet.Game.State.completed, Is.False);
            Assert.That(tablet.Game.State.winsToReport.Count, Is.EqualTo(1));

            tablet.NextLevel();
            Assert.That(tablet.ResolveCloudRead(new CloudProgress { Level = 15, Revision = 5, Writer = "other" }), Is.False);
            Assert.That(tablet.Game.State.level, Is.EqualTo(16));
        }

        [Test]
        public void MoveMadeDuringAnUploadStaysPending()
        {
            Pop(phone);
            int changes = phone.Changes;
            Pop(phone);
            phone.CloudSaved(1, changes);
            Assert.That(phone.Game.State.cloudWritePending, Is.True);
            phone.CloudSaved(2, phone.Changes);
            Assert.That(phone.Game.State.cloudWritePending, Is.False);
        }

        [Test]
        public void DamagedOrOldRecordsFallBackToTheLevel()
        {
            var fields = CloudProgress.ToFields(phone.Game.State, 3);
            fields["grid"] = "999";
            var damaged = CloudProgress.FromFields(fields);
            Assert.That(damaged.Level, Is.EqualTo(phone.Game.State.level));
            Assert.That(damaged.Revision, Is.EqualTo(3));
            Assert.That(damaged.Attempt, Is.Null);
            // AGS returns JSON numbers as long.
            var old = CloudProgress.FromFields(new System.Collections.Generic.Dictionary<string, object> { ["level"] = 18L });
            Assert.That(old.Level, Is.EqualTo(18));
            Assert.That(old.Attempt, Is.Null);
            Assert.That(CloudProgress.FromFields(null), Is.Null);
        }

        [Test]
        public void WinReportedByAnotherDeviceIsNotSentAgain()
        {
            Pop(phone);
            tablet.ResolveCloudRead(Upload(phone));
            Win(phone);
            Win(tablet);
            var win = tablet.Game.State.winsToReport[0];
            Assert.That(win.id, Is.EqualTo(phone.Game.State.winsToReport[0].id));
            win.expectedReward = 75;
            var stats = new CountedStats { LastId = win.id };
            bool done = false;
            var submit = ProgressReport.Submit(stats, () => true, "wins", win, ok => done = ok);
            while (submit.MoveNext()) { }
            Assert.That(done, Is.True);
            Assert.That(stats.Writes, Is.Zero);
            Assert.That(win.expectedReward, Is.Zero, "No reward is coming for a win that was already paid.");
        }

        private GameSession Device(string name)
        {
            var session = host.AddComponent<GameSession>();
            session.Initialize(new LocalSave(Path.Combine(directory, name + ".json")), 42, new BytePopRuleValues());
            session.RestorePlayer("player", true, new CloudProgress { Level = 14 });
            return session;
        }

        private static CloudProgress Record(GameSession session, int revision) =>
            CloudProgress.FromFields(CloudProgress.ToFields(session.Game.State, revision));

        private static CloudProgress Upload(GameSession session)
        {
            int revision = session.Game.State.cloudRevision + 1;
            var record = Record(session, revision);
            session.CloudSaved(revision, session.Changes);
            return record;
        }

        private static void Pop(GameSession session)
        {
            // Reset the goals so any number of test moves stays unfinished.
            var state = session.Game.State;
            state.pink = state.yellow = 0;
            for (int i = 0; i < state.grid.Length; i++) { state.grid[i] = 3; state.goldBytes[i] = false; }
            state.grid[0] = state.grid[1] = 1;
            Assert.That(session.Tap(0, false).Accepted, Is.True);
        }

        private static void Win(GameSession session)
        {
            var state = session.Game.State;
            for (int i = 0; i < state.grid.Length; i++) { state.grid[i] = 3; state.goldBytes[i] = false; }
            state.grid[0] = state.grid[1] = 1;
            state.yellow = session.Game.YellowTarget;
            state.pink = session.Game.PinkTarget - 1;
            Assert.That(session.Tap(0, false).Won, Is.True);
        }

        private static void AssertSameBoard(GameSession expected, GameSession actual)
        {
            var a = expected.Game.State;
            var b = actual.Game.State;
            Assert.That(b.grid, Is.EqualTo(a.grid));
            Assert.That(b.goldBytes, Is.EqualTo(a.goldBytes));
            Assert.That((b.level, b.attemptId, b.moves, b.pink, b.yellow, b.completed),
                Is.EqualTo((a.level, a.attemptId, a.moves, a.pink, a.yellow, a.completed)));
        }

        private sealed class CountedStats : IProgressStatistics
        {
            public int Writes;
            public string LastId;
            public void Increment(string code, int count, string id, Action<StatSubmission> done) { Writes++; done(StatSubmission.Accepted); }
            public void HasUpdate(string code, string id, Action<bool> done) => done(id == LastId);
        }
    }
}
