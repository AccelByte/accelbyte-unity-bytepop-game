using System;
using System.Reflection;
using NUnit.Framework;
using BytePop.AGS.Access.PlayerProfile;
using BytePop.AGS.Engagement;
using BytePop.AGS.Monetization;
using UnityEngine;

namespace BytePop.Tests
{
    public sealed class BackendRefreshTests
    {
        private GameObject host;

        [SetUp] public void SetUp() => host = new GameObject("Backend refresh tests");
        [TearDown] public void TearDown() => UnityEngine.Object.DestroyImmediate(host);

        [Test]
        public void ScheduleSkipsRecentDataPerKindUntilReset()
        {
            var schedule = new RefreshSchedule();
            Assert.That(schedule.TryStart(BackendData.Sprint, 1, 5), Is.True);
            Assert.That(schedule.TryStart(BackendData.Sprint, 4, 5), Is.False);
            Assert.That(schedule.TryStart(BackendData.Assets, 4, 5), Is.True);
            Assert.That(schedule.TryStart(BackendData.Sprint, 6, 5), Is.True);
            Assert.That(schedule.TryStart(BackendData.Sprint, 6, 0), Is.True);
            schedule.Reset();
            Assert.That(schedule.TryStart(BackendData.Sprint, 6, 5), Is.True);
        }

        [Test]
        public void IntervalFollowsTheSettingAndCannotFloodAgs()
        {
            Assert.That(new BytePopRuleValues().refreshSeconds, Is.EqualTo(30));
            Assert.That(RefreshSchedule.Interval(12), Is.EqualTo(12));
            Assert.That(RefreshSchedule.Interval(1), Is.EqualTo(5));
            Assert.That(RefreshSchedule.Interval(0), Is.Null);
        }

        [Test]
        public void FailedAssetReadKeepsTheLastCoins()
        {
            var commerce = new BytePopCommerce(null, null, "refresh-test");
            Invoke(commerce, "ApplyCoins", 0, (int?)240);
            Invoke(commerce, "ApplyCoins", 0, null);
            Assert.That(commerce.Coins, Is.EqualTo(240));
        }

        [Test]
        public void OfferRefreshReplacesTheListOnlyWhenItChanged()
        {
            var commerce = new BytePopCommerce(null, null, "refresh-test");
            int changes = 0;
            commerce.Changed += () => changes++;
            Invoke(commerce, "ApplyOffers", 0, new[] { Offer(50) }, null);
            var shown = commerce.Offers;
            Invoke(commerce, "ApplyOffers", 0, new[] { Offer(50) }, null);
            Assert.That(commerce.Offers, Is.SameAs(shown));
            Assert.That(changes, Is.EqualTo(1));
            Invoke(commerce, "ApplyOffers", 0, new[] { Offer(60) }, null);
            Assert.That(commerce.Offers[0].Price, Is.EqualTo(60));
            Invoke(commerce, "ApplyOffers", 9, new[] { Offer(70) }, null);
            Assert.That(commerce.Offers[0].Price, Is.EqualTo(60), "An outdated read must be ignored.");
        }

        [Test]
        public void BuyingLastsFromTheTapUntilThePurchaseFinishes()
        {
            var commerce = new BytePopCommerce(null, null, "refresh-test");
            var offer = Offer(50);
            offer.Purchasable = true;
            Invoke(commerce, "ApplyOffers", 0, new[] { offer }, null);
            Assert.That(commerce.Buying, Is.False);
            // There is no AGS client here, so the order request itself fails.
            Assert.Catch(() => commerce.Buy(offer));
            Assert.That(commerce.Buying, Is.True);
            Invoke(commerce, "Finish", "", false);
            Assert.That(commerce.Buying, Is.False);
            Assert.That(commerce.CanBuy, Is.True);
        }

        [TestCase(77, "Ends in 3 days, 5 hours.")]
        [TestCase(24, "Ends in 1 day.")]
        [TestCase(1, "Ends in 1 hour.")]
        [TestCase(.5, "Ends in 30 minutes.")]
        [TestCase(.001, "Ends in 1 minute.")]
        [TestCase(0, "This event has ended.")]
        public void EventEndFollowsTheAgsSchedule(double hours, string expected)
        {
            var now = DateTimeOffset.UtcNow;
            Assert.That(SprintStatus.EndText(now.AddHours(hours), now), Is.EqualTo(expected));
            Assert.That(SprintStatus.EndText(null, now), Is.EqualTo("End time unavailable."));
        }

        [Test]
        public void FailedOrOutdatedSprintReadKeepsTheLastSprint()
        {
            var session = host.AddComponent<GameSession>();
            using var progress = new BytePopProgressController(session, session, null, null, "refresh-test");
            var sprint = new SprintStatus { EndsAt = DateTimeOffset.UtcNow.AddDays(1) };
            Invoke(progress, "FinishSprintRead", 0, sprint);
            Invoke(progress, "FinishSprintRead", 0, null);
            Assert.That(progress.Sprint, Is.SameAs(sprint));
            Assert.That(progress.SprintMessage, Is.Null);
            Invoke(progress, "FinishSprintRead", 7, new SprintStatus());
            Assert.That(progress.Sprint, Is.SameAs(sprint));
        }

        [Test]
        public void RefreshedNameReplacesTheOldOneAndFailureKeepsIt()
        {
            var profile = host.AddComponent<ProfileWrapper>();
            Invoke(profile, "ApplyRefresh", 0, "Before", "https://example.com/a.png");
            Invoke(profile, "ApplyRefresh", 0, null, "");
            Assert.That(profile.DisplayName, Is.EqualTo("Before"));
            Assert.That(profile.AvatarUrl, Does.EndWith("a.png"));
            Invoke(profile, "ApplyRefresh", 0, "After", "https://example.com/b.png");
            Assert.That(profile.DisplayName, Is.EqualTo("After"));
            Assert.That(profile.AvatarUrl, Does.EndWith("b.png"));
            profile.Clear();
            Invoke(profile, "ApplyRefresh", 0, "Previous player", "https://example.com/b.png");
            Assert.That(profile.DisplayName + profile.AvatarUrl, Is.Empty);
        }

        [Test]
        public void AvatarFillsTheCircleWithoutStretching()
        {
            Assert.That(AvatarView.SquareCrop(64, 64), Is.EqualTo(new Rect(0, 0, 1, 1)));
            Assert.That(AvatarView.SquareCrop(200, 100), Is.EqualTo(new Rect(.25f, 0, .5f, 1)));
            Assert.That(AvatarView.SquareCrop(100, 200), Is.EqualTo(new Rect(0, .25f, 1, .5f)));
        }

        [Test]
        public void IconShowsWhileThereIsNoUsablePicture()
        {
            var picture = new GameObject("Picture").AddComponent<UnityEngine.UI.RawImage>();
            var icon = new GameObject("Icon").AddComponent<UnityEngine.UI.Image>();
            picture.transform.SetParent(host.transform);
            icon.transform.SetParent(host.transform);
            var avatar = host.AddComponent<AvatarView>();
            avatar.Initialize(picture, icon);
            foreach (var url in new[] { null, "", "not a link", "http://example.com/a.png" })
            {
                avatar.Show(url);
                Assert.That(icon.enabled, Is.True);
                Assert.That(picture.enabled, Is.False);
            }
        }

        private static ShopOffer Offer(int price) => new ShopOffer { Id = "offer", Title = "Offer", Price = price };

        private static void Invoke(object target, string method, params object[] arguments) =>
            target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, arguments);
    }
}
