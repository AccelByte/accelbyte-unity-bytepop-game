using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using BytePop.AGS.Monetization;
using UnityEngine.Purchasing;

namespace BytePop.Tests
{
    /// <summary>
    /// Drives the Google purchase flow of <see cref="NativeGooglePurchase"/> against a fake store, a fake AGS and a clock
    /// that the test moves by hand, so no test waits for a real timeout.
    /// </summary>
    /// <remarks>
    /// Unity IAP 5.6.2 has no public constructor for Product or ProductFetchFailed, so <see cref="MakeProduct"/> and
    /// FakeStore.RaiseProductsFailed call the internal ones by reflection. After a Unity IAP upgrade, a
    /// MissingMethodException or a "Unity IAP changed how ..." failure in this class points there first.
    /// </remarks>
    public sealed class NativeGooglePurchaseFlowTests
    {
        private const string Owner = "0123456789abcdef0123456789abcdef";
        private const string OtherPlayer = "fedcba9876543210fedcba9876543210";
        private const string Starter = "bytepop_starter_bundle";
        private const string Advanced = "bytepop_advanced_bundle";
        private const string OtherPlayerNotice = "This purchase belongs to another player. Sign in with that account to finish it.";
        private const string RetryNotice = "Purchase verified. Reopen Shop to finish it.";
        private static readonly string[] Sold = { Starter, Advanced };

        private FakeStore store;
        private FakeAgs ags;
        private FakeClock clock;
        private NativeGooglePurchase purchase;
        private string signedIn;
        private List<string> fulfilled, notices;
        private SynchronizationContext previousContext;

        [SetUp]
        public void SetUp()
        {
            // Without a context, the code after each await runs as soon as the test finishes the task it waits for.
            previousContext = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            store = new FakeStore();
            ags = new FakeAgs();
            clock = new FakeClock();
            signedIn = Owner;
            fulfilled = new List<string>();
            notices = new List<string>();
            purchase = new NativeGooglePurchase(Owner, Sold, () => store, ags.Sync, () => signedIn, clock.Delay);
            purchase.Fulfilled += fulfilled.Add;
            purchase.Notice += notices.Add;
        }

        [TearDown]
        public void TearDown()
        {
            purchase.Dispose();
            SynchronizationContext.SetSynchronizationContext(previousContext);
        }

        // (1) The main path: checkout, AGS grants, Google consumes.

        [Test]
        public void PaidOrderIsGrantedAtAgsThenConsumedAtGoogle()
        {
            OpenShop();
            Assert.That(purchase.CanBuy(Starter), Is.True);

            purchase.Buy(Starter);
            Assert.That(store.Purchases, Is.EqualTo(new[] { (Starter, Owner) }), "Google gets the player's AGS ID");
            Assert.That(purchase.Busy, Is.True);

            var order = Pending("token-a", Starter, Owner);
            store.RaisePending(order);
            Assert.That(ags.Calls.Select(call => (call.OrderId, call.Sku, call.Token)),
                Is.EqualTo(new[] { ("GPA.token-a", Starter, "token-a") }));
            Assert.That(ags.Calls[0].PurchasedAt, Is.EqualTo(new DateTimeOffset(order.Info.PurchaseDate.Value).ToUnixTimeMilliseconds()));
            Assert.That(store.Confirmed, Is.Empty, "nothing is consumed before AGS grants it");

            ags.Accept(0);
            Assert.That(store.Confirmed, Is.EqualTo(new[] { order }));
            Assert.That(fulfilled, Is.Empty, "the purchase finishes only when Google answers");

            store.RaiseConfirmed(Confirmed(order));
            Assert.That(fulfilled, Is.EqualTo(new[] { Starter }));
            Assert.That(purchase.Busy, Is.False);
            Assert.That(purchase.CanBuy(Starter), Is.True, "the bundle can be bought again");
            Assert.That(notices, Is.Empty);

            clock.Finish(NativeGooglePurchase.ConsumeTimeoutMs);
            Assert.That(notices, Is.Empty, "the consume wait ends quietly after an answer");
            store.RaiseConfirmed(Confirmed(order));
            Assert.That(fulfilled, Is.EqualTo(new[] { Starter }), "the ended wait did not mark the order as timed out");
        }

        [Test]
        public void OrderAgsRefusesStaysUnfinished()
        {
            OpenShop();
            purchase.Buy(Starter);
            store.RaisePending(Pending("token-a", Starter, Owner));

            ags.Refuse(0, "20000 internal error");
            Assert.That(store.Confirmed, Is.Empty, "an order AGS did not grant is never consumed");
            Assert.That(fulfilled, Is.Empty);
            Assert.That(notices, Is.EqualTo(new[] { "Purchase pending. Reopen Shop with this account to retry." }));
            Assert.That(purchase.CanBuy(Starter), Is.False, "buying waits until the order is settled");
        }

        [Test]
        public void OrderWithoutOrderIdIsNotSentToAgs()
        {
            OpenShop();
            purchase.Buy(Starter);
            store.RaisePending(Pending("token-a", Starter, Owner, orderId: null));

            Assert.That(ags.Calls, Is.Empty);
            Assert.That(notices, Is.EqualTo(new[] { "Purchase pending. Reopen Shop with this account to retry." }));
        }

        [Test]
        public void AnswerFromAgsAfterThePlayerSignedOutIsDropped()
        {
            OpenShop();
            purchase.Buy(Starter);
            store.RaisePending(Pending("token-a", Starter, Owner));

            signedIn = OtherPlayer;
            ags.Accept(0);
            Assert.That(store.Confirmed, Is.Empty);
            Assert.That(fulfilled, Is.Empty);
        }

        // (2) Google delivers the same order more than once.

        [Test]
        public void SameOrderDeliveredTwiceIsGrantedOnce()
        {
            OpenShop();
            purchase.Buy(Starter);
            var order = Pending("token-a", Starter, Owner);
            store.RaisePending(order);
            store.RaisePending(Pending("token-a", Starter, Owner));
            Assert.That(ags.Calls, Has.Count.EqualTo(1), "the copy of the open order is not queued");

            ags.Accept(0);
            store.RaiseConfirmed(Confirmed(order));
            Assert.That(ags.Calls, Has.Count.EqualTo(1), "nothing was left in the queue");
            Assert.That(fulfilled, Is.EqualTo(new[] { Starter }));
        }

        [Test]
        public void OrdersFoundOnOpenAreGrantedOneAfterTheOther()
        {
            var starter = Pending("token-a", Starter, Owner);
            var advanced = Pending("token-b", Advanced, Owner);
            OpenShop(starter, advanced, Pending("token-b", Advanced, Owner));
            Assert.That(ags.Calls.Select(call => call.Token), Is.EqualTo(new[] { "token-a" }), "one order at a time");

            ags.Accept(0);
            store.RaiseConfirmed(Confirmed(starter));
            Assert.That(ags.Calls.Select(call => call.Token), Is.EqualTo(new[] { "token-a", "token-b" }));

            ags.Accept(1);
            store.RaiseConfirmed(Confirmed(advanced));
            Assert.That(ags.Calls, Has.Count.EqualTo(2), "the duplicate of token-b was not queued");
            Assert.That(fulfilled, Is.EqualTo(new[] { Starter, Advanced }));
            Assert.That(purchase.CanBuy(Starter), Is.True);
        }

        // (3) An order that another player on this phone started.

        [Test]
        public void OrderOfAnotherPlayerIsHeldWithANotice()
        {
            OpenShop();
            purchase.Buy(Starter);
            store.RaisePending(Pending("token-x", Starter, OtherPlayer));

            Assert.That(ags.Calls, Is.Empty, "another player's order is never granted to this one");
            Assert.That(store.Confirmed, Is.Empty);
            Assert.That(notices, Is.EqualTo(new[] { OtherPlayerNotice }));
            Assert.That(purchase.Busy, Is.False);

            purchase.Buy(Starter);
            Assert.That(store.Purchases, Has.Count.EqualTo(1), "the held bundle does not open checkout again");
            Assert.That(notices, Is.EqualTo(new[] { OtherPlayerNotice, OtherPlayerNotice }));

            purchase.Buy(Advanced);
            Assert.That(store.Purchases.Last(), Is.EqualTo((Advanced, Owner)), "the other bundle is still for sale");
        }

        [Test]
        public void OrderOfAnotherPlayerFoundOnOpenHoldsOnlyItsBundle()
        {
            OpenShop(Pending("token-x", Advanced, OtherPlayer));
            Assert.That(ags.Calls, Is.Empty);
            Assert.That(notices, Is.Empty, "no notice until this player tries that bundle");

            purchase.Buy(Advanced);
            Assert.That(store.Purchases, Is.Empty);
            Assert.That(notices, Is.EqualTo(new[] { OtherPlayerNotice }));

            purchase.Buy(Starter);
            Assert.That(store.Purchases, Is.EqualTo(new[] { (Starter, Owner) }));
        }

        // (4) AGS granted the order, Google does not answer the consume in time, then answers late.

        [Test]
        public void LateConsumeAnswerFinishesThePurchaseOnce()
        {
            OpenShop();
            purchase.Buy(Starter);
            var order = Pending("token-a", Starter, Owner);
            store.RaisePending(order);
            ags.Accept(0);

            clock.Finish(NativeGooglePurchase.ConsumeTimeoutMs);
            Assert.That(notices, Is.EqualTo(new[] { RetryNotice }));
            Assert.That(purchase.Busy, Is.False);
            Assert.That(fulfilled, Is.Empty);

            store.RaiseConfirmed(Confirmed(order));
            Assert.That(fulfilled, Is.EqualTo(new[] { Starter }), "the late answer still completes it");

            store.RaiseConfirmed(Confirmed(order));
            Assert.That(fulfilled, Is.EqualTo(new[] { Starter }), "a second answer for the same order is ignored");
        }

        [Test]
        public void LateConsumeAnswerDropsTheQueuedCopyOfItsOrder()
        {
            OpenShop();
            purchase.Buy(Starter);
            var starter = Pending("token-a", Starter, Owner);
            store.RaisePending(starter);
            ags.Accept(0);
            clock.Finish(NativeGooglePurchase.ConsumeTimeoutMs);

            // The player reopens Shop. Google still lists the starter order, behind an advanced one.
            var advanced = Pending("token-b", Advanced, Owner);
            ReopenShop(advanced, Pending("token-a", Starter, Owner));
            Assert.That(ags.Calls.Select(call => call.Token), Is.EqualTo(new[] { "token-a", "token-b" }));

            store.RaiseConfirmed(Confirmed(starter));
            Assert.That(fulfilled, Is.EqualTo(new[] { Starter }));
            Assert.That(purchase.Busy, Is.True, "the advanced order is still open");

            ags.Accept(1);
            store.RaiseConfirmed(Confirmed(advanced));
            Assert.That(ags.Calls.Select(call => call.Token), Is.EqualTo(new[] { "token-a", "token-b" }),
                "the queued copy of the starter order was dropped, not sent again");
            Assert.That(fulfilled, Is.EqualTo(new[] { Starter, Advanced }));
        }

        // (5) The order is retried while the first consume is still outstanding at Google.

        [Test]
        public void RetryRefusedWhileTheFirstConsumeIsOutstandingStillFinishesOnTheLateAnswer()
        {
            OpenShop();
            purchase.Buy(Starter);
            var order = Pending("token-a", Starter, Owner);
            store.RaisePending(order);
            ags.Accept(0);
            clock.Finish(NativeGooglePurchase.ConsumeTimeoutMs);

            ReopenShop(Pending("token-a", Starter, Owner));
            Assert.That(ags.Calls, Has.Count.EqualTo(2), "AGS gets the order again and grants it only once");
            ags.Accept(1);
            Assert.That(store.Confirmed, Has.Count.EqualTo(2));

            store.RaiseConfirmed(new FailedOrder(order, PurchaseFailureReason.ExistingPurchasePending, "consume already running"));
            Assert.That(fulfilled, Is.Empty);
            Assert.That(notices, Is.EqualTo(new[] { RetryNotice, RetryNotice }));

            store.RaiseConfirmed(Confirmed(order));
            Assert.That(fulfilled, Is.EqualTo(new[] { Starter }), "the failed retry kept the order waiting for the late answer");

            clock.Finish(NativeGooglePurchase.ConsumeTimeoutMs);
            Assert.That(notices, Has.Count.EqualTo(2), "the retry's own wait ends quietly");
            store.RaiseConfirmed(Confirmed(order));
            Assert.That(fulfilled, Is.EqualTo(new[] { Starter }), "the retry's ended wait did not mark the order as timed out again");
        }

        // (6) Failed checkouts.

        [Test]
        public void AlreadyOwnedFetchesTheUnfinishedOrderAndGrantsIt()
        {
            OpenShop();
            purchase.Buy(Starter);
            store.RaiseFailed(new FailedOrder(MakeCart(Starter), PurchaseFailureReason.DuplicateTransaction, "item already owned"));

            Assert.That(store.FetchPurchasesCalls, Is.EqualTo(2), "one fetch on open, one for the failure");
            Assert.That(purchase.LoadingProducts, Is.True);
            Assert.That(notices, Is.EqualTo(new[] { "This bundle has an unfinished purchase. Checking it now." }));

            var order = Pending("token-a", Starter, Owner);
            store.RaiseFetched(order);
            ags.Accept(0);
            store.RaiseConfirmed(Confirmed(order));
            Assert.That(fulfilled, Is.EqualTo(new[] { Starter }));
        }

        [Test]
        public void AlreadyOwnedAfterCheckoutEndedStillFetches()
        {
            OpenShop();
            purchase.Buy(Starter);
            store.RaiseFailed(new FailedOrder(MakeCart(Starter), PurchaseFailureReason.Unknown, "general failure"));
            Assert.That(notices, Is.EqualTo(new[] { "Google Play could not complete the purchase." }));

            store.RaiseFailed(new FailedOrder(MakeCart(Starter), PurchaseFailureReason.DuplicateTransaction, "item already owned"));
            Assert.That(store.FetchPurchasesCalls, Is.EqualTo(2));

            store.RaiseFailed(new FailedOrder(MakeCart(Starter), PurchaseFailureReason.Unknown, "general failure"));
            Assert.That(notices, Has.Count.EqualTo(2), "another failure outside checkout is ignored");
        }

        [Test]
        public void CancelledCheckoutEndsQuietly()
        {
            OpenShop();
            purchase.Buy(Starter);
            store.RaiseFailed(new FailedOrder(MakeCart(Starter), PurchaseFailureReason.UserCancelled, "cancelled"));

            Assert.That(notices, Is.EqualTo(new[] { "Purchase cancelled." }));
            Assert.That(purchase.Busy, Is.False);
            Assert.That(purchase.CanBuy(Starter), Is.True);
            Assert.That(store.FetchPurchasesCalls, Is.EqualTo(1));
        }

        [Test]
        public void BuyDoesNothingWhenGooglePlayCannotCheckout()
        {
            OpenShop();
            store.CanCheckout = false;
            purchase.Buy(Starter);

            Assert.That(store.Purchases, Is.Empty);
            Assert.That(purchase.Busy, Is.False);
            Assert.That(notices, Is.Empty);
        }

        [Test]
        public void DeferredPaymentEndsCheckoutAndBlocksBuyingUntilSettled()
        {
            OpenShop();
            purchase.Buy(Starter);
            store.RaiseDeferred(new DeferredOrder(MakeCart(Starter), new FakeOrderInfo("token-a", "GPA.token-a", Owner)));

            Assert.That(notices, Is.EqualTo(new[] { "Google Play is waiting for the payment to finish." }));
            Assert.That(purchase.Busy, Is.False);
            Assert.That(purchase.CanBuy(Starter), Is.False, "the deferred order is not settled yet");
            Assert.That(ags.Calls, Is.Empty, "nothing is granted before Google takes the payment");

            store.RaiseDeferred(new DeferredOrder(MakeCart(Starter), new FakeOrderInfo("token-a", "GPA.token-a", Owner)));
            Assert.That(notices, Has.Count.EqualTo(1), "a deferred order outside checkout is ignored");
        }

        // Loading the shop.

        [Test]
        public void ProductsThatFailToLoadEndTheLoadingScreen()
        {
            purchase.Open();
            Assert.That(purchase.LoadingProducts, Is.True);
            store.RaiseProductsFailed(Sold);

            Assert.That(purchase.LoadingProducts, Is.False);
            Assert.That(purchase.HasPrices, Is.False);
            Assert.That(purchase.CanBuy(Starter), Is.False);
        }

        [Test]
        public void StoreNotConnectedWhileFetchingOrdersConnectsAgainOnReopen()
        {
            purchase.Open();
            store.RaiseProducts(Sold);
            store.RaiseFetchFailed(PurchasesFetchFailureReason.StoreNotConnected);
            Assert.That(purchase.LoadingProducts, Is.False);
            Assert.That(purchase.CanBuy(Starter), Is.False, "unfinished orders are still unknown");

            purchase.Open();
            Assert.That(store.ConnectCalls, Is.EqualTo(2), "reopening connects again");
            Assert.That(store.FetchedProducts, Has.Count.EqualTo(2 * Sold.Length));
        }

        [Test]
        public void OtherOrderFetchFailureOnlyFetchesAgainOnReopen()
        {
            purchase.Open();
            store.RaiseProducts(Sold);
            store.RaiseFetchFailed(PurchasesFetchFailureReason.Unknown);
            Assert.That(purchase.CanBuy(Starter), Is.False);

            purchase.Open();
            Assert.That(store.ConnectCalls, Is.EqualTo(1), "still connected");
            Assert.That(store.FetchPurchasesCalls, Is.EqualTo(2));
            store.RaiseFetched();
            Assert.That(purchase.CanBuy(Starter), Is.True);
        }

        [Test]
        public void BuyingWaitsUntilUnfinishedOrdersAreKnown()
        {
            purchase.Open();
            store.RaiseProducts(Sold);
            Assert.That(purchase.HasPrices, Is.True);
            Assert.That(purchase.CanBuy(Starter), Is.False, "Google has not listed unfinished orders yet");

            for (int attempt = 0; attempt < NativeGooglePurchase.FetchAttempts; attempt++)
                clock.Finish(NativeGooglePurchase.FetchRetryMs);
            Assert.That(store.FetchPurchasesCalls, Is.EqualTo(NativeGooglePurchase.FetchAttempts), "asks again when no answer comes");
            Assert.That(purchase.LoadingProducts, Is.False);
            Assert.That(purchase.CanBuy(Starter), Is.False, "still blocked after the last attempt");
        }

        [Test]
        public void SlowStoreDoesNotHoldTheLoadingScreen()
        {
            store.ConnectAnswer = new TaskCompletionSource<bool>().Task;
            purchase.Open();
            Assert.That(purchase.LoadingProducts, Is.True);

            clock.Finish(NativeGooglePurchase.LoadTimeoutMs);
            Assert.That(purchase.LoadingProducts, Is.False);
            Assert.That(purchase.HasPrices, Is.False);
        }

        // Helpers.

        private void OpenShop(params PendingOrder[] unfinished)
        {
            purchase.Open();
            Assert.That(store.FetchedProducts, Is.EquivalentTo(Sold));
            // A consumable is consumed at Google, so the bundle can be bought again. Any other type is only acknowledged.
            Assert.That(store.FetchedTypes, Is.All.EqualTo(ProductType.Consumable));
            store.RaiseProducts(Sold);
            store.RaiseFetched(unfinished);
        }

        private void ReopenShop(params PendingOrder[] unfinished)
        {
            purchase.Open();
            store.RaiseFetched(unfinished);
        }

        private static PendingOrder Pending(string token, string sku, string accountId, string orderId = "") =>
            new(MakeCart(sku), new FakeOrderInfo(token, orderId == "" ? "GPA." + token : orderId, accountId));

        private static ConfirmedOrder Confirmed(PendingOrder order) => new(order.CartOrdered, order.Info);

        private static Cart MakeCart(string sku) => new(new CartItem(MakeProduct(sku)));

        // Unity IAP 5.6.2 builds products only inside the package, so the test calls its internal constructor.
        private static Product MakeProduct(string sku)
        {
            var product = (Product)Activator.CreateInstance(typeof(Product), BindingFlags.Instance | BindingFlags.NonPublic, null,
                new object[] { new ProductDefinition(sku, ProductType.Consumable), new ProductMetadata("$0.99", sku, sku, "USD", 0.99m), true },
                null);
            Assert.That(product.definition.storeSpecificId, Is.EqualTo(sku), "Unity IAP changed how a Product is built");
            Assert.That(product.availableToPurchase, Is.True, "Unity IAP changed how a Product is built");
            return product;
        }

        private sealed class FakeOrderInfo : IOrderInfo, IGoogleOrderInfo
        {
            public FakeOrderInfo(string token, string orderId, string accountId)
            {
                TransactionID = token;
                OrderId = orderId;
                ObfuscatedAccountId = accountId;
            }

            public string TransactionID { get; }
            public DateTime? PurchaseDate { get; } = new DateTime(2026, 12, 16, 9, 30, 0, DateTimeKind.Utc);
            public string Receipt => "";
            public IAppleOrderInfo Apple => null;
            public IGoogleOrderInfo Google => this;
            public IPaymentProvidersOrderInfo PaymentProviders => null;
            public List<IPurchasedProductInfo> PurchasedProductInfo { get; set; } = new();
            public string ObfuscatedAccountId { get; set; }
            public string ObfuscatedProfileId { get; set; }
            public string OrderId { get; }
            public string PurchaseToken => TransactionID;
        }

        private sealed class FakeStore : IGooglePlayStore
        {
            public event Action<List<Product>> ProductsFetched;
            public event Action<Orders> PurchasesFetched;
            public event Action<PendingOrder> PurchasePending;
            public event Action<FailedOrder> PurchaseFailed;
            public event Action<Order> PurchaseConfirmed;
            public event Action<ProductFetchFailed> ProductsFetchFailed;
            public event Action<PurchasesFetchFailureDescription> PurchasesFetchFailed;
            public event Action<DeferredOrder> PurchaseDeferred;

            public Task ConnectAnswer = Task.CompletedTask;
            public readonly List<string> FetchedProducts = new();
            public readonly List<ProductType> FetchedTypes = new();
            public readonly List<(string Sku, string AccountId)> Purchases = new();
            public readonly List<PendingOrder> Confirmed = new();
            public int FetchPurchasesCalls, ConnectCalls;

            public bool CanCheckout { get; set; } = true;

            public Task Connect()
            {
                ConnectCalls++;
                return ConnectAnswer;
            }
            public void FetchProducts(List<ProductDefinition> definitions)
            {
                FetchedProducts.AddRange(definitions.Select(item => item.storeSpecificId));
                FetchedTypes.AddRange(definitions.Select(item => item.type));
            }
            public void FetchPurchases() => FetchPurchasesCalls++;
            public void Purchase(Product product, string obfuscatedAccountId) => Purchases.Add((product.definition.storeSpecificId, obfuscatedAccountId));
            public void ConfirmPurchase(PendingOrder order) => Confirmed.Add(order);

            public void RaiseProducts(IEnumerable<string> skus) => ProductsFetched?.Invoke(skus.Select(MakeProduct).ToList());
            public void RaiseFetched(params PendingOrder[] pending) =>
                PurchasesFetched?.Invoke(new Orders(new List<ConfirmedOrder>(), pending.ToList(), new List<DeferredOrder>()));
            public void RaisePending(PendingOrder order) => PurchasePending?.Invoke(order);
            public void RaiseFailed(FailedOrder order) => PurchaseFailed?.Invoke(order);
            public void RaiseConfirmed(Order order) => PurchaseConfirmed?.Invoke(order);
            public void RaiseDeferred(DeferredOrder order) => PurchaseDeferred?.Invoke(order);
            public void RaiseFetchFailed(PurchasesFetchFailureReason reason) =>
                PurchasesFetchFailed?.Invoke(new PurchasesFetchFailureDescription(reason, "test"));

            // Unity IAP 5.6.2 builds this failure only inside the package, so the test calls its internal constructor.
            public void RaiseProductsFailed(IEnumerable<string> skus)
            {
                var definitions = skus.Select(sku => new ProductDefinition(sku, ProductType.Consumable)).ToList();
                var failure = (ProductFetchFailed)Activator.CreateInstance(typeof(ProductFetchFailed),
                    BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { definitions, "test" }, null);
                Assert.That(failure.FailureReason, Is.EqualTo("test"), "Unity IAP changed how a ProductFetchFailed is built");
                ProductsFetchFailed?.Invoke(failure);
            }
        }

        private sealed class FakeAgs
        {
            public readonly List<(string OrderId, string Sku, long PurchasedAt, string Token, Action<string> Done)> Calls = new();

            public void Sync(string orderId, string sku, long purchasedAt, string token, Action<string> done) =>
                Calls.Add((orderId, sku, purchasedAt, token, done));

            public void Accept(int call) => Calls[call].Done(null);
            public void Refuse(int call, string reason) => Calls[call].Done(reason);
        }

        /// <summary>Each wait finishes only when the test says that much time has passed.</summary>
        private sealed class FakeClock
        {
            private readonly List<(int Milliseconds, TaskCompletionSource<bool> Wait)> waits = new();

            public Task Delay(int milliseconds)
            {
                var wait = new TaskCompletionSource<bool>();
                waits.Add((milliseconds, wait));
                return wait.Task;
            }

            /// <summary>Finishes every wait of this length that is running now.</summary>
            public void Finish(int milliseconds)
            {
                var due = waits.Where(item => item.Milliseconds == milliseconds).ToList();
                foreach (var item in due)
                {
                    waits.Remove(item);
                    item.Wait.SetResult(true);
                }
            }
        }
    }
}
