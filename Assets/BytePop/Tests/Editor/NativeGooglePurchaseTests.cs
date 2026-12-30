using NUnit.Framework;
using BytePop.AGS;
using BytePop.AGS.Monetization;
using Answer = BytePop.AGS.Monetization.NativeGooglePurchase.ConsumeAnswer;

namespace BytePop.Tests
{
    public sealed class NativeGooglePurchaseTests
    {
        private const string Owner = "0123456789abcdef0123456789abcdef";
        private const string OtherPlayer = "fedcba9876543210fedcba9876543210";
        private static readonly string[] Sold = { "bytepop_starter_bundle", "bytepop_advanced_bundle" };

        [Test]
        public void GoogleSellsBothLevelBundlesOrNone()
        {
            var config = BytePopDeployment.Current;
            // Empty after Tools/ags_setup, which leaves the bundles priced in coins.
            Assert.That(config.googleProducts, Is.Empty.Or.EquivalentTo(new[] { config.starterSku, config.advancedSku }));
        }

        [Test]
        public void GooglePurchasesAreOffOutsideAndroid() =>
            Assert.That(NativeGooglePurchase.Create(null, Owner), Is.Null);

        // Which product an order is for.

        [Test]
        public void SkuIsTheFirstProductThisGameSells() =>
            Assert.That(NativeGooglePurchase.SoldSku(new[] { "some_other_game_item", "bytepop_advanced_bundle" }, Sold),
                Is.EqualTo("bytepop_advanced_bundle"));

        [Test]
        public void OrderWithBothBundlesTakesTheFirst() =>
            Assert.That(NativeGooglePurchase.SoldSku(new[] { "bytepop_advanced_bundle", "bytepop_starter_bundle" }, Sold),
                Is.EqualTo("bytepop_advanced_bundle"));

        [Test]
        public void OrderForAnotherProductHasNoSku() =>
            Assert.That(NativeGooglePurchase.SoldSku(new[] { "some_other_game_item" }, Sold), Is.Null);

        [Test]
        public void OrderWithoutCartHasNoSku()
        {
            Assert.That(NativeGooglePurchase.SoldSku(null, Sold), Is.Null);
            Assert.That(NativeGooglePurchase.SoldSku(new string[0], Sold), Is.Null);
        }

        // Whose order it is.

        [Test]
        public void OrderStartedByThisPlayerIsTheirs() =>
            Assert.That(NativeGooglePurchase.BelongsTo("bytepop_starter_bundle", Owner, Owner), Is.True);

        [Test]
        public void OrderStartedByAnotherPlayerIsNotTheirs() =>
            Assert.That(NativeGooglePurchase.BelongsTo("bytepop_starter_bundle", OtherPlayer, Owner), Is.False);

        [Test]
        public void OrderWithoutAccountIdBelongsToNobody()
        {
            Assert.That(NativeGooglePurchase.BelongsTo("bytepop_starter_bundle", null, Owner), Is.False);
            Assert.That(NativeGooglePurchase.BelongsTo("bytepop_starter_bundle", "", Owner), Is.False);
            Assert.That(NativeGooglePurchase.BelongsTo("bytepop_starter_bundle", null, null), Is.False);
            Assert.That(NativeGooglePurchase.BelongsTo("bytepop_starter_bundle", "", ""), Is.False);
        }

        [Test]
        public void OrderForAProductThisGameDoesNotSellIsNeverTheirs() =>
            Assert.That(NativeGooglePurchase.BelongsTo(null, Owner, Owner), Is.False);

        // Google sending the same order more than once.

        [Test]
        public void NewOrderIsQueued() =>
            Assert.That(NativeGooglePurchase.ShouldEnqueue("token-b", "token-a", new[] { "token-c" }), Is.True);

        [Test]
        public void OrderBeingGrantedIsNotQueuedAgain() =>
            Assert.That(NativeGooglePurchase.ShouldEnqueue("token-a", "token-a", new string[0]), Is.False);

        [Test]
        public void OrderAlreadyWaitingIsNotQueuedAgain() =>
            Assert.That(NativeGooglePurchase.ShouldEnqueue("token-c", null, new[] { "token-b", "token-c" }), Is.False);

        [Test]
        public void OrderWithoutTransactionIdIsNeverQueued()
        {
            Assert.That(NativeGooglePurchase.ShouldEnqueue(null, null, new string[0]), Is.False);
            Assert.That(NativeGooglePurchase.ShouldEnqueue("", "token-a", new string[0]), Is.False);
            Assert.That(NativeGooglePurchase.ShouldEnqueue(null, "token-a", new string[0]), Is.False);
        }

        // When the Buy button works.

        [Test]
        public void CheckoutStartsOnlyWhenPriceIsKnownAndNothingIsOpen()
        {
            Assert.That(NativeGooglePurchase.CanStartCheckout(true, false, false, false), Is.True);
            Assert.That(NativeGooglePurchase.CanStartCheckout(false, false, false, false), Is.False, "no price from Google");
            Assert.That(NativeGooglePurchase.CanStartCheckout(true, true, false, false), Is.False, "prices or orders loading");
            Assert.That(NativeGooglePurchase.CanStartCheckout(true, false, true, false), Is.False, "checkout or grant running");
            Assert.That(NativeGooglePurchase.CanStartCheckout(true, false, false, true), Is.False, "unfinished order not settled");
        }

        // Failed purchases.

        [Test]
        public void FailureDuringCheckoutIsHandled() =>
            Assert.That(NativeGooglePurchase.HandlesFailure(true, false), Is.True);

        [Test]
        public void AlreadyOwnedIsHandledEvenAfterCheckoutEnded()
        {
            Assert.That(NativeGooglePurchase.HandlesFailure(false, true), Is.True);
            Assert.That(NativeGooglePurchase.HandlesFailure(true, true), Is.True, "already owned during checkout");
        }

        [Test]
        public void OtherFailureOutsideCheckoutIsIgnored() =>
            Assert.That(NativeGooglePurchase.HandlesFailure(false, false), Is.False);

        // Answers from Google after the order is consumed.

        [Test]
        public void ConsumeAnswerForTheOpenOrderFinishesIt()
        {
            Assert.That(NativeGooglePurchase.AnswerFor("token-a", false, true, "token-a", false), Is.EqualTo(Answer.PendingOrder));
            Assert.That(NativeGooglePurchase.AnswerFor("token-a", true, false, "token-a", false), Is.EqualTo(Answer.PendingOrder));
        }

        [Test]
        public void FailureWithoutTransactionIdBelongsToTheOpenOrder() =>
            Assert.That(NativeGooglePurchase.AnswerFor(null, true, false, "token-a", false), Is.EqualTo(Answer.PendingOrder));

        [Test]
        public void FailureWithoutTransactionIdWhenNoOrderIsOpenIsIgnored() =>
            Assert.That(NativeGooglePurchase.AnswerFor(null, true, false, null, false), Is.EqualTo(Answer.Ignore));

        [Test]
        public void SuccessWithoutTransactionIdIsIgnored() =>
            Assert.That(NativeGooglePurchase.AnswerFor(null, false, true, "token-a", false), Is.EqualTo(Answer.Ignore));

        [Test]
        public void AnswerForAnotherOrderIsIgnored()
        {
            Assert.That(NativeGooglePurchase.AnswerFor("token-b", false, true, "token-a", false), Is.EqualTo(Answer.Ignore));
            Assert.That(NativeGooglePurchase.AnswerFor("token-b", false, true, null, false), Is.EqualTo(Answer.Ignore));
        }

        [Test]
        public void LateSuccessForTheTimedOutOrderStillCompletesIt()
        {
            Assert.That(NativeGooglePurchase.AnswerFor("token-a", false, true, null, true), Is.EqualTo(Answer.LateSuccess));
            // A newer order is open by then: the late answer still completes the old one and leaves the new one alone.
            Assert.That(NativeGooglePurchase.AnswerFor("token-a", false, true, "token-b", true), Is.EqualTo(Answer.LateSuccess));
        }

        [Test]
        public void LateFailureForTheTimedOutOrderIsIgnored() =>
            Assert.That(NativeGooglePurchase.AnswerFor("token-a", true, false, null, true), Is.EqualTo(Answer.Ignore));

        [Test]
        public void RetryFailingWhileTheFirstConsumeIsOutstandingIsTheOpenOrder() =>
            // The caller keeps the order in its timed-out set, because only a success ends the wait.
            Assert.That(NativeGooglePurchase.AnswerFor("token-a", true, false, "token-a", true), Is.EqualTo(Answer.PendingOrder));

        [Test]
        public void TimedOutOrderRetriedFromShopIsTheOpenOrderAgain() =>
            Assert.That(NativeGooglePurchase.AnswerFor("token-a", false, true, "token-a", true), Is.EqualTo(Answer.PendingOrder));

        // Bookkeeping after a timed-out consume.

        [Test]
        public void OnlyASuccessEndsTheWaitForATimedOutOrder()
        {
            var timedOut = new System.Collections.Generic.HashSet<string> { "token-a", "token-b" };
            NativeGooglePurchase.SettleTimedOut(timedOut, "token-a", false);
            Assert.That(timedOut, Is.EquivalentTo(new[] { "token-a", "token-b" }), "a failed retry keeps waiting");
            NativeGooglePurchase.SettleTimedOut(timedOut, "token-a", true);
            Assert.That(timedOut, Is.EquivalentTo(new[] { "token-b" }), "the success ends only its own wait");
            NativeGooglePurchase.SettleTimedOut(timedOut, null, true);
            Assert.That(timedOut, Is.EquivalentTo(new[] { "token-b" }));
        }

        [Test]
        public void LateSuccessDropsOnlyTheQueuedCopyOfItsOrder() =>
            Assert.That(NativeGooglePurchase.Without(new[] { "token-c", "token-a", "token-d" }, token => token, "token-a"),
                Is.EqualTo(new[] { "token-c", "token-d" }));
    }
}
