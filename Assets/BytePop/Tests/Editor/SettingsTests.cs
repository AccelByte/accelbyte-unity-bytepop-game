using System;
using NUnit.Framework;
using UnityEngine;

namespace BytePop.Tests
{
    public sealed class SettingsTests : ISettingsStore
    {
        private string player;
        private SettingsController sync;
        private Action<bool, BytePopSettings?> read;
        private Action<bool> write;
        private BytePopSettings shown, sent;
        private int writes;

        public void ReadSettings(Action<bool, BytePopSettings?> done) => read = done;
        public void WriteSettings(BytePopSettings settings, Action<bool> done)
        {
            writes++;
            sent = settings;
            write = done;
        }

        private void Login() => sync = new SettingsController(player, this, v => shown = v, BytePopSettings.Defaults);

        [SetUp]
        public void Start()
        {
            writes = 0;
            player = Guid.NewGuid().ToString("N");
            Login();
        }

        [TearDown]
        public void Stop()
        {
            sync.Dispose();
            PlayerPrefs.DeleteKey("BytePop.Settings." + player);
        }

        [Test]
        public void LateReadMergesOnlyUntouchedSwitch()
        {
            sync.Change(new BytePopSettings { soundEffectsEnabled = true }, 1);
            read(true, new BytePopSettings { musicEnabled = true });
            Assert.AreEqual(default(BytePopSettings), shown);
            sync.Tick(1.49f);
            Assert.Zero(writes);
            sync.Tick(1.5f);
            Assert.AreEqual(shown, sent);
            write(true);
            Assert.IsFalse(sync.Pending);
        }

        [Test]
        public void BurstCoalescesAndInFlightChangesArePreserved()
        {
            read(true, BytePopSettings.Defaults);
            sync.Change(default, 0);
            sync.Change(BytePopSettings.Defaults, .3f);
            sync.Tick(.6f);
            Assert.Zero(writes);
            sync.Tick(1);
            sync.Change(default, 2);
            sync.Tick(3);
            Assert.AreEqual(1, writes);
            write(true);
            sync.Tick(4);
            Assert.AreEqual(2, writes);
            Assert.AreEqual(default(BytePopSettings), sent);
            write(true);
            Assert.IsFalse(sync.Pending);
        }

        [Test]
        public void MissingRecordIsSeededOnceAndFailedWriteSurvivesRestart()
        {
            read(true, null);
            sync.Tick(0);
            Assert.AreEqual(BytePopSettings.Defaults, sent);
            write(false);
            sync.Tick(100);
            Assert.AreEqual(1, writes);
            sync.Dispose();
            Login();
            Assert.IsTrue(sync.Pending);
            read(true, null);
            sync.Tick(101);
            write(true);
            sync.Tick(200);
            Assert.AreEqual(2, writes);
        }

        [Test]
        public void OfflineEditStaysWithOwnerAndStaleCallbackIsIgnored()
        {
            string owner = player;
            sync.Change(default, 0);
            var late = read;
            sync.Dispose();
            player = owner + "B";
            Login();
            late(true, null);
            Assert.AreEqual(BytePopSettings.Defaults, shown);
            Assert.IsFalse(sync.Pending);
            Stop();
            player = owner;
            Login();
            Assert.AreEqual(default(BytePopSettings), shown);
            read(false, null);
            sync.Tick(10);
            Assert.Zero(writes);
            sync.Refresh();
            read(true, BytePopSettings.Defaults);
            sync.Tick(11);
            Assert.AreEqual(1, writes);
            Assert.AreEqual(default(BytePopSettings), sent);
        }

        [Test]
        public void CloudFieldsRoundTripAndInvalidDataDoesNotBecomeDefaults()
        {
            var values = BytePopSettings.Defaults.ToFields();
            Assert.AreEqual(BytePopSettings.Defaults, BytePopSettings.FromFields(values));
            values["musicEnabled"] = "invalid";
            Assert.IsNull(BytePopSettings.FromFields(values));
        }
    }
}
