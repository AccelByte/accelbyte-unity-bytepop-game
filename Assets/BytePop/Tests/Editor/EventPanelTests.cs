using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using AccelByte.Models;
using NUnit.Framework;
using BytePop.AGS.Engagement;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BytePop.Tests
{
    /// <summary>Event panels from AGS: their record keys, which images are accepted, and reuse by upload.</summary>
    public sealed class EventPanelTests
    {
        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var item in created)
                if (item) Object.DestroyImmediate(item);
            created.Clear();
        }

        private Texture2D Image(int width, int height)
        {
            var texture = new Texture2D(width, height);
            created.Add(texture);
            return texture;
        }

        private Sprite Track(Sprite sprite)
        {
            if (sprite) created.Add(sprite);
            return sprite;
        }

        [Test]
        public void RecordKeyIsTheEventOrTheWeeklyChallengesActiveGoal()
        {
            Assert.That(EventPanel.KeyFor("bytepop-event-golden-bytes", "weekly", "any-goal"), Is.EqualTo("bytepop-event-golden-bytes"));
            Assert.That(EventPanel.KeyFor("weekly", "weekly", "bytepop-event-color-rush"), Is.EqualTo("bytepop-event-color-rush"));
            Assert.That(EventPanel.KeyFor("weekly", "weekly", null), Is.Null);
            Assert.That(EventPanel.KeyFor(null, "weekly", "any-goal"), Is.Null);
        }

        [TestCase(752, 386, 84)]
        [TestCase(1504, 772, 168)]
        public void PanelCornersFollowTheImageSize(int width, int height, int corner)
        {
            var panel = Track(EventPanel.ToPanel(Image(width, height)));
            Assert.That(panel.border, Is.EqualTo(Vector4.one * corner));
            Assert.That(panel.rect.size, Is.EqualTo(new Vector2(width, height)));
        }

        [TestCase(2, 2)]
        [TestCase(200, 100)]
        [TestCase(752, 160)]
        public void ImageThatCannotFitTheCardIsRejected(int width, int height)
        {
            Assert.That(EventPanel.ToPanel(Image(width, height)), Is.Null);
            Assert.That(EventPanel.ToPanel(null), Is.Null);
        }

        [Test]
        public void SameUploadIsReusedAndANewUploadReplacesIt()
        {
            string key = Guid.NewGuid().ToString();
            DateTime At(int minute) => new DateTime(2026, 12, 15, 6, minute, 0, DateTimeKind.Utc);
            Assert.That(EventPanel.TryGet(key, At(1), out _), Is.False);
            var first = Track(EventPanel.Keep(key, At(1), Image(752, 386)));
            Assert.That(EventPanel.TryGet(key, At(1), out var found) && found == first, Is.True);

            Assert.That(EventPanel.TryGet(key, At(2), out _), Is.False, "A replaced image must be downloaded.");
            var second = Track(EventPanel.Keep(key, At(2), Image(752, 386)));
            Assert.That(EventPanel.TryGet(key, At(2), out found) && found == second, Is.True);
            Assert.That(first, Is.Not.SameAs(second));

            Object.DestroyImmediate(second);
            Assert.That(EventPanel.TryGet(key, At(2), out _), Is.False, "A destroyed image must be downloaded again.");

            LogAssert.Expect(LogType.Warning, new Regex(key));
            EventPanel.Keep(key, At(3), null);
            Assert.That(EventPanel.TryGet(key, At(3), out found), Is.True, "An unusable image is not downloaded again.");
            Assert.That(found, Is.Null);
        }

        [Test]
        public void OnlyImagesWrittenByTheServerAreShown()
        {
            GameBinaryRecord Record(string setBy, string url) =>
                new GameBinaryRecord { SetBy = setBy, BinaryInfo = new BinaryInfo { Url = url } };
            Assert.That(EventPanel.Trusted(Record("SERVER", "https://example.com/panel.png")), Is.True);
            Assert.That(EventPanel.Trusted(Record("CLIENT", "https://example.com/panel.png")), Is.False);
            Assert.That(EventPanel.Trusted(Record("SERVER", "http://example.com/panel.png")), Is.False);
            Assert.That(EventPanel.Trusted(Record("SERVER", null)), Is.False, "Created, but nothing uploaded yet.");
            Assert.That(EventPanel.Trusted(new GameBinaryRecord { SetBy = "SERVER" }), Is.False);
            Assert.That(EventPanel.Trusted(null), Is.False);
        }
    }
}
