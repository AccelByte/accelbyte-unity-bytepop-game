using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AccelByte.Core;
using UnityEngine;
using UnityEngine.Purchasing;

namespace BytePop.AGS.Monetization
{
    /// <summary>Sends a Google order to AGS. <c>done</c> gets null when AGS granted it, or the reason when it did not.</summary>
    internal delegate void SyncGoogleOrder(string orderId, string sku, long purchasedAt, string token, Action<string> done);

    /// <summary>Buys AGS items through Google Play Billing. AGS verifies each purchase and grants the item.</summary>
    /// <remarks>
    /// The Google product ID equals the AGS SKU. Each order carries the AGS player ID as its obfuscated account ID,
    /// so an unfinished order is only ever fulfilled for the player who started it. AGS does not check this itself.
    /// </remarks>
    public sealed class NativeGooglePurchase : INativeBundlePurchase
    {
        private const string OtherPlayerNotice = "This purchase belongs to another player. Sign in with that account to finish it.";
        internal const int LoadTimeoutMs = 15000, FetchRetryMs = 1500, FetchAttempts = 4, ConsumeTimeoutMs = 20000;

        private readonly string owner;
        private readonly string[] skus;
        private readonly Func<IGooglePlayStore> openStore;
        private readonly SyncGoogleOrder sync;
        private readonly Func<string> signedInPlayer;
        private readonly Func<int, Task> delay;
        private readonly Dictionary<string, Product> products = new();
        private readonly Queue<PendingOrder> waiting = new();
        // Google refuses to sell a product again while any player on this phone has an unfinished order for it.
        private readonly HashSet<string> heldByOtherPlayer = new();
        private IGooglePlayStore store;
        private bool connecting, connected, loading, recovering, checkout, unresolved, disposed;
        private int loadRequest, fetchRequest;
        private string pendingToken, checkoutSku;
        // Orders whose consume answer did not come in time. AGS already granted them, so a late answer still completes them.
        private readonly HashSet<string> timedOut = new();

        public event Action Changed;
        public event Action<string> Fulfilled;
        public event Action<string> Notice;

        public bool HasPrices => products.Count > 0;
        public bool LoadingProducts => loading || recovering;
        public bool Busy => checkout || pendingToken != null;
        private bool IsCurrentOwner => !disposed && signedInPlayer() == owner;

        /// <summary>Returns null when this is not an Android build or no Google products are configured.</summary>
        public static NativeGooglePurchase Create(ApiClient api, string playerId)
        {
            var skus = BytePopDeployment.Current.googleProducts;
            if (Application.platform != RuntimePlatform.Android || skus == null || skus.Length == 0 || string.IsNullOrEmpty(playerId))
                return null;
            return new NativeGooglePurchase(playerId, skus, () => new UnityGooglePlayStore(),
                (orderId, sku, purchasedAt, token, done) => api.GetEntitlement().SyncMobilePlatformPurchaseGoogle(
                    orderId, Application.identifier, sku, purchasedAt, token, false,
                    result => done(result.IsError ? $"{(int)result.Error.Code} {result.Error.Message}" : null)),
                () => api.session.UserId, milliseconds => Task.Delay(milliseconds));
        }

        /// <param name="openStore">Called once, on the first <see cref="Open"/>.</param>
        /// <param name="signedInPlayer">The AGS player ID signed in now. Orders are processed only while it is <paramref name="owner"/>.</param>
        /// <param name="delay">Waits this many milliseconds. Tests pass a delay they finish themselves.</param>
        internal NativeGooglePurchase(string owner, string[] skus, Func<IGooglePlayStore> openStore, SyncGoogleOrder sync,
            Func<string> signedInPlayer, Func<int, Task> delay)
        {
            this.owner = owner;
            this.skus = skus;
            this.openStore = openStore;
            this.sync = sync;
            this.signedInPlayer = signedInPlayer;
            this.delay = delay;
        }

        public bool Sells(string sku) => skus.Contains(sku);
        public string Price(string sku) => products.TryGetValue(sku, out var product) ? product.metadata.localizedPriceString : null;
        public bool CanBuy(string sku) => CanStartCheckout(products.ContainsKey(sku), LoadingProducts, Busy, unresolved);

        public void Open()
        {
            if (disposed || LoadingProducts || Busy) return;
            if (connected && products.Count == skus.Length) FetchPending();
            else Connect();
        }

        public void Buy(string sku)
        {
            if (!CanBuy(sku) || !IsCurrentOwner || !store.CanCheckout) return;
            if (heldByOtherPlayer.Contains(sku))
            {
                Notice?.Invoke(OtherPlayerNotice);
                return;
            }
            checkout = true;
            checkoutSku = sku;
            Log($"buying {sku}");
            Changed?.Invoke();
            try
            {
                store.Purchase(products[sku], owner);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                checkout = false;
                Changed?.Invoke();
                Notice?.Invoke("Google Play could not start checkout.");
            }
        }

        private async void Connect()
        {
            loading = true;
            Changed?.Invoke();
            StopLoadingAfterTimeout(++loadRequest);
            // An earlier attempt may still be waiting for Google. It loads the prices when it gets through.
            if (connecting) return;
            connecting = true;
            try
            {
                if (store == null)
                {
                    store = openStore();
                    store.ProductsFetched += ProductsFetched;
                    store.ProductsFetchFailed += ProductsFetchFailed;
                    store.PurchasesFetched += PurchasesFetched;
                    store.PurchasesFetchFailed += PurchasesFetchFailed;
                    store.PurchasePending += PurchasePending;
                    store.PurchaseFailed += PurchaseFailed;
                    store.PurchaseDeferred += PurchaseDeferred;
                    store.PurchaseConfirmed += PurchaseConfirmed;
                }
                await store.Connect();
                if (disposed) return;
                connected = true;
                store.FetchProducts(skus.Select(sku => new ProductDefinition(sku, ProductType.Consumable)).ToList());
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                FinishLoading();
            }
            finally { connecting = false; }
        }

        // Unity IAP keeps trying to connect while Google Play is unavailable. Do not hold the player on the loading screen.
        private async void StopLoadingAfterTimeout(int request)
        {
            await delay(LoadTimeoutMs);
            if (disposed || !loading || request != loadRequest) return;
            Debug.LogWarning("Google IAP: prices are taking too long to load");
            FinishLoading();
        }

        private void ProductsFetched(List<Product> fetched)
        {
            foreach (var product in fetched.Where(item => Sells(item.definition.storeSpecificId) && item.availableToPurchase))
            {
                products[product.definition.storeSpecificId] = product;
                Log($"{product.definition.storeSpecificId} costs {product.metadata.localizedPriceString} ({product.metadata.isoCurrencyCode})");
            }
            if (HasPrices) FetchPending();
            FinishLoading();
        }

        private void ProductsFetchFailed(ProductFetchFailed failure)
        {
            Debug.LogWarning($"Google Play products did not load: {failure.FailureReason}");
            FinishLoading();
        }

        private void FinishLoading()
        {
            if (disposed) return;
            loading = false;
            Changed?.Invoke();
        }

        // Buying stays blocked until we know whether this player has an unfinished order.
        // Unity IAP also fetches when the game regains focus, and that fetch replaces ours without raising
        // OnPurchasesFetched, so ask again when no answer comes.
        private async void FetchPending()
        {
            recovering = true;
            int request = ++fetchRequest;
            Changed?.Invoke();
            for (int attempt = 0; attempt < FetchAttempts; attempt++)
            {
                store.FetchPurchases();
                await delay(FetchRetryMs);
                if (disposed || !recovering || request != fetchRequest) return;
            }
            Debug.LogWarning("Google IAP: unfinished orders did not load in time");
            recovering = false;
            unresolved = true;
            Changed?.Invoke();
        }

        private void PurchasesFetched(Orders orders)
        {
            if (!recovering) return;
            recovering = unresolved = false;
            heldByOtherPlayer.Clear();
            foreach (var order in orders.PendingOrders)
            {
                if (IsMyOrder(order)) Enqueue(order);
                else HoldForOtherPlayer(order);
            }
            ProcessNext();
        }

        private void PurchasesFetchFailed(PurchasesFetchFailureDescription failure)
        {
            Debug.LogWarning($"Google Play unfinished orders did not load: {failure.FailureReason} {failure.Message}");
            // Reopening Shop then connects again instead of only fetching.
            if (failure.FailureReason == PurchasesFetchFailureReason.StoreNotConnected) connected = false;
            recovering = false;
            unresolved = true;
            Changed?.Invoke();
        }

        private void PurchasePending(PendingOrder order)
        {
            if (!IsCurrentOwner) return;
            if (!IsMyOrder(order))
            {
                HoldForOtherPlayer(order);
                if (!checkout || SkuOf(order) != checkoutSku) return;
                checkout = false;
                Changed?.Invoke();
                Notice?.Invoke(OtherPlayerNotice);
                return;
            }
            Log($"Google accepted {SkuOf(order)}, order {order.Info.Google?.OrderId}");
            checkout = false;
            Enqueue(order);
            ProcessNext();
        }

        private void Enqueue(PendingOrder order)
        {
            unresolved = true;
            if (ShouldEnqueue(order.Info.TransactionID, pendingToken, waiting.Select(other => other.Info.TransactionID)))
                waiting.Enqueue(order);
        }

        /// <summary>Google took the payment: AGS grants the item first, and only then is the order consumed at Google.</summary>
        private void ProcessNext()
        {
            if (pendingToken == null && IsCurrentOwner && waiting.Count > 0)
            {
                var order = waiting.Dequeue();
                pendingToken = order.Info.TransactionID;
                Sync(order, pendingToken);
            }
            Changed?.Invoke();
        }

        // AGS grants a Google order once, so sending it again after an interrupted purchase is safe.
        private void Sync(PendingOrder order, string token)
        {
            string sku = SkuOf(order);
            string orderId = order.Info.Google?.OrderId;
            if (string.IsNullOrEmpty(orderId) || !order.Info.PurchaseDate.HasValue)
            {
                Debug.LogWarning($"Google Play sent no order ID or purchase time for {sku}");
                Stop("Purchase pending. Reopen Shop with this account to retry.");
                return;
            }
            long purchasedAt = new DateTimeOffset(order.Info.PurchaseDate.Value).ToUnixTimeMilliseconds();
            sync(orderId, sku, purchasedAt, token, error =>
            {
                if (error != null)
                    Debug.LogWarning($"AGS did not accept the {sku} purchase: {error}");
                if (!IsCurrentOwner || pendingToken != token) return;
                if (error != null)
                {
                    Stop("Purchase pending. Reopen Shop with this account to retry.");
                    return;
                }
                Log($"AGS accepted {sku}, order {orderId}");
                // Always consume, so the bundle can be bought again. NeedConsume is false here because the AGS bundle item is durable.
                Confirm(order);
            });
        }

        private async void Confirm(PendingOrder order)
        {
            string token = order.Info.TransactionID;
            try
            {
                store.ConfirmPurchase(order);
                // Unity IAP gives no answer for an order it already consumed in this session.
                await delay(ConsumeTimeoutMs);
                if (disposed || pendingToken != token) return;
                Debug.LogWarning("Google IAP: no answer when consuming the order");
                timedOut.Add(token);
            }
            catch (Exception error) { Debug.LogException(error); }
            if (pendingToken == token) Stop("Purchase verified. Reopen Shop to finish it.");
        }

        private void PurchaseConfirmed(Order order)
        {
            var token = order.Info.TransactionID;
            bool confirmed = order is ConfirmedOrder;
            var answer = AnswerFor(token, order is FailedOrder, confirmed, pendingToken, timedOut.Contains(token ?? ""));
            if (answer == ConsumeAnswer.Ignore) return;
            SettleTimedOut(timedOut, token, confirmed);
            if (answer == ConsumeAnswer.LateSuccess)
            {
                if (disposed) return;
                // A fetch after the timeout may have queued this order again. It is consumed now, so drop that copy.
                var rest = Without(waiting, other => other.Info.TransactionID, token);
                waiting.Clear();
                foreach (var other in rest) waiting.Enqueue(other);
                // Stop already asked the player to reopen Shop. That fetch finds nothing for this order and unblocks buying.
                Log($"finished {SkuOf(order)} after the wait");
                Fulfilled?.Invoke(SkuOf(order));
                Changed?.Invoke();
                return;
            }
            if (order is not ConfirmedOrder)
            {
                Debug.LogWarning($"Google did not consume the purchase: {(order as FailedOrder)?.FailureReason} {(order as FailedOrder)?.Details}");
                Stop("Purchase verified. Reopen Shop to finish it.");
                return;
            }
            Log($"finished {SkuOf(order)}");
            pendingToken = null;
            unresolved = waiting.Count > 0;
            Fulfilled?.Invoke(SkuOf(order));
            ProcessNext();
        }

        // The order stays unfinished at Google, so reopening Shop fetches and retries it.
        private void Stop(string notice)
        {
            pendingToken = null;
            waiting.Clear();
            unresolved = true;
            Changed?.Invoke();
            Notice?.Invoke(notice);
        }

        private void PurchaseFailed(FailedOrder order)
        {
            // Unity IAP can report a general failure first and "already owned" after it, so handle that one outside checkout too.
            bool alreadyOwned = order.FailureReason == PurchaseFailureReason.DuplicateTransaction;
            if (!HandlesFailure(checkout, alreadyOwned)) return;
            checkout = false;
            Debug.LogWarning($"Google Play purchase failed: {order.FailureReason} {order.Details}");
            if (alreadyOwned)
            {
                // Google still holds an unfinished order for this bundle: finish it if it is ours.
                FetchPending();
                Notice?.Invoke("This bundle has an unfinished purchase. Checking it now.");
                return;
            }
            Changed?.Invoke();
            Notice?.Invoke(order.FailureReason == PurchaseFailureReason.UserCancelled
                ? "Purchase cancelled."
                : "Google Play could not complete the purchase.");
        }

        private void PurchaseDeferred(DeferredOrder order)
        {
            if (!checkout) return;
            Log($"{SkuOf(order)} is waiting for payment");
            checkout = false;
            unresolved = true;
            Changed?.Invoke();
            Notice?.Invoke("Google Play is waiting for the payment to finish.");
        }

        private string SkuOf(Order order) =>
            SoldSku(order?.CartOrdered?.Items().Select(item => item.Product.definition.storeSpecificId), skus);

        private bool IsMyOrder(Order order) => BelongsTo(SkuOf(order), order.Info.Google?.ObfuscatedAccountId, owner);

        // The decisions below take plain values, so EditMode tests cover them without a store.

        public enum ConsumeAnswer { Ignore, PendingOrder, LateSuccess }

        /// <summary>The first product in the order that this game sells through Google, or null.</summary>
        public static string SoldSku(IEnumerable<string> productIds, IReadOnlyCollection<string> sold) =>
            productIds?.FirstOrDefault(id => sold.Contains(id));

        /// <summary>An order is fulfilled only for the player whose AGS ID Google stored on it.</summary>
        public static bool BelongsTo(string sku, string obfuscatedAccountId, string owner) =>
            sku != null && !string.IsNullOrEmpty(owner) && obfuscatedAccountId == owner;

        /// <summary>Google can send the same order more than once. Queue it only when it is new.</summary>
        public static bool ShouldEnqueue(string token, string pendingToken, IEnumerable<string> waitingTokens) =>
            !string.IsNullOrEmpty(token) && token != pendingToken && !waitingTokens.Contains(token);

        public static bool CanStartCheckout(bool hasPrice, bool loading, bool busy, bool unresolved) =>
            hasPrice && !loading && !busy && !unresolved;

        /// <summary>Unity IAP can report "already owned" after checkout has ended, so that one is always handled.</summary>
        public static bool HandlesFailure(bool inCheckout, bool alreadyOwned) => inCheckout || alreadyOwned;

        /// <summary>A retry can fail while the first consume is still outstanding, so only a success ends the wait.</summary>
        public static void SettleTimedOut(ISet<string> timedOut, string token, bool confirmed)
        {
            if (confirmed && token != null) timedOut.Remove(token);
        }

        /// <summary>The items in order, without the ones for this transaction.</summary>
        public static List<T> Without<T>(IEnumerable<T> items, Func<T, string> tokenOf, string token) =>
            items.Where(item => tokenOf(item) != token).ToList();

        /// <summary>Which order a consume answer from Google belongs to. A failure can arrive without a transaction ID.</summary>
        public static ConsumeAnswer AnswerFor(string token, bool failed, bool confirmed, string pendingToken, bool timedOutBefore)
        {
            bool hasToken = !string.IsNullOrEmpty(token);
            if (pendingToken != null && (hasToken ? token == pendingToken : failed)) return ConsumeAnswer.PendingOrder;
            if (confirmed && hasToken && timedOutBefore) return ConsumeAnswer.LateSuccess;
            return ConsumeAnswer.Ignore;
        }

        private void HoldForOtherPlayer(Order order)
        {
            string sku = SkuOf(order);
            if (sku != null) heldByOtherPlayer.Add(sku);
            Debug.LogWarning($"Google IAP: ignored order {order.Info.Google?.OrderId} for {sku ?? "an unknown product"}, " +
                $"it does not belong to the signed-in player (has account ID: {!string.IsNullOrEmpty(order.Info.Google?.ObfuscatedAccountId)})");
        }

        private static void Log(string message) => Debug.Log($"Google IAP: {message}");

        public void Dispose()
        {
            disposed = true;
            if (store == null) return;
            store.ProductsFetched -= ProductsFetched;
            store.ProductsFetchFailed -= ProductsFetchFailed;
            store.PurchasesFetched -= PurchasesFetched;
            store.PurchasesFetchFailed -= PurchasesFetchFailed;
            store.PurchasePending -= PurchasePending;
            store.PurchaseFailed -= PurchaseFailed;
            store.PurchaseDeferred -= PurchaseDeferred;
            store.PurchaseConfirmed -= PurchaseConfirmed;
        }
    }
}
