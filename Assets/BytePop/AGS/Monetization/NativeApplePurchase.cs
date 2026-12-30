using System;
using System.Collections.Generic;
using System.Linq;
using AccelByte.Core;
using UnityEngine;
using UnityEngine.Purchasing;

namespace BytePop.AGS.Monetization
{
    /// <summary>Buys AGS items through Apple In-App Purchase. AGS verifies each transaction and grants the item.</summary>
    /// <remarks>
    /// The App Store product ID equals the AGS SKU. Each order carries the AGS player ID as its app account token,
    /// so an unfinished order is only ever fulfilled for the player who started it.
    /// </remarks>
    public sealed class NativeApplePurchase : INativeBundlePurchase
    {
        private readonly ApiClient api;
        private readonly string owner;
        private readonly Guid ownerToken;
        private readonly string[] skus;
        private readonly Dictionary<string, Product> products = new();
        private readonly Queue<PendingOrder> waiting = new();
        private StoreController store;
        private bool loading, recovering, checkout, unresolved, disposed;
        private string pendingKey, checkoutSku;

        public event Action Changed;
        /// <summary>AGS granted the item with this SKU.</summary>
        public event Action<string> Fulfilled;
        public event Action<string> Notice;

        public bool HasPrices => products.Count > 0;
        public bool LoadingProducts => loading || recovering;
        public bool Busy => checkout || pendingKey != null;
        private bool IsCurrentOwner => !disposed && api.session.UserId == owner;

        /// <summary>Returns null when this is not an iPhone build or no Apple products are configured.</summary>
        public static NativeApplePurchase Create(ApiClient api, string playerId)
        {
            var skus = BytePopDeployment.Current.appleProducts;
            if (Application.platform != RuntimePlatform.IPhonePlayer || skus == null || skus.Length == 0 ||
                !Guid.TryParse(playerId, out var token))
                return null;
            return new NativeApplePurchase(api, playerId, token, skus);
        }

        private NativeApplePurchase(ApiClient api, string owner, Guid ownerToken, string[] skus)
        {
            this.api = api;
            this.owner = owner;
            this.ownerToken = ownerToken;
            this.skus = skus;
        }

        public bool Sells(string sku) => skus.Contains(sku);
        public string Price(string sku) => products.TryGetValue(sku, out var product) ? product.metadata.localizedPriceString : null;
        public bool CanBuy(string sku) => products.ContainsKey(sku) && !LoadingProducts && !Busy && !unresolved;

        /// <summary>Loads the App Store prices, then settles any unfinished order.</summary>
        public void Open()
        {
            if (disposed || LoadingProducts || Busy) return;
            if (products.Count == skus.Length) FetchPending();
            else Connect();
        }

        public void Buy(string sku)
        {
            if (!CanBuy(sku) || !IsCurrentOwner || store.AppleStoreExtendedService == null) return;
            checkout = true;
            checkoutSku = sku;
            Log($"buying {sku}");
            Changed?.Invoke();
            try
            {
                store.AppleStoreExtendedService.SetAppAccountToken(ownerToken);
                store.PurchaseProduct(products[sku]);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                checkout = false;
                Changed?.Invoke();
                Notice?.Invoke("The App Store could not start checkout.");
            }
        }

        private async void Connect()
        {
            loading = true;
            Changed?.Invoke();
            try
            {
                if (store == null)
                {
                    store = UnityIAPServices.StoreController(AppleAppStore.Name);
                    store.ProcessPendingOrdersOnPurchasesFetched(false);
                    // AGS config V2 checks the transaction ID, so skip the receipt refresh: it can ask for an App Store login.
                    store.AppleStoreExtendedPurchaseService?.SetRefreshAppReceipt(false);
                    store.OnProductsFetched += ProductsFetched;
                    store.OnProductsFetchFailed += ProductsFetchFailed;
                    store.OnPurchasesFetched += PurchasesFetched;
                    store.OnPurchasesFetchFailed += PurchasesFetchFailed;
                    store.OnPurchasePending += PurchasePending;
                    store.OnPurchaseFailed += PurchaseFailed;
                    store.OnPurchaseDeferred += PurchaseDeferred;
                    store.OnPurchaseConfirmed += PurchaseConfirmed;
                }
                await store.Connect();
                if (!disposed)
                    store.FetchProductsWithNoRetries(skus.Select(sku => new ProductDefinition(sku, ProductType.Consumable)).ToList());
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                FinishLoading();
            }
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
            Debug.LogWarning($"App Store products did not load: {failure.FailureReason}");
            FinishLoading();
        }

        private void FinishLoading()
        {
            if (disposed) return;
            loading = false;
            Changed?.Invoke();
        }

        // Buying stays blocked until we know whether this player has an unfinished order.
        private void FetchPending()
        {
            recovering = true;
            Changed?.Invoke();
            store.FetchPurchases();
        }

        private void PurchasesFetched(Orders orders)
        {
            recovering = unresolved = false;
            foreach (var order in orders.PendingOrders)
            {
                if (IsMyOrder(order)) Enqueue(order);
                else LogIgnored(order);
            }
            ProcessNext();
        }

        private void PurchasesFetchFailed(PurchasesFetchFailureDescription failure)
        {
            Debug.LogWarning($"App Store unfinished orders did not load: {failure.FailureReason} {failure.Message}");
            recovering = false;
            unresolved = true;
            Changed?.Invoke();
        }

        private void PurchasePending(PendingOrder order)
        {
            if (!IsCurrentOwner || !IsMyOrder(order))
            {
                LogIgnored(order);
                // Apple answers a purchase with an older unfinished order of the same product, which may be another player's.
                if (!IsCurrentOwner || !checkout || SkuOf(order) != checkoutSku) return;
                checkout = false;
                Changed?.Invoke();
                Notice?.Invoke("This purchase belongs to another player. Sign in with that account to finish it.");
                return;
            }
            Log($"Apple accepted {SkuOf(order)}, transaction {order.Info.TransactionID}");
            checkout = false;
            Enqueue(order);
            ProcessNext();
        }

        private void Enqueue(PendingOrder order)
        {
            unresolved = true;
            var transaction = order.Info.TransactionID;
            if (string.IsNullOrEmpty(transaction) || ReceiptKey(transaction) == pendingKey ||
                waiting.Any(other => other.Info.TransactionID == transaction)) return;
            waiting.Enqueue(order);
        }

        /// <summary>Apple took the payment: AGS grants the item first, and only then is the order confirmed with Apple.</summary>
        private void ProcessNext()
        {
            if (pendingKey == null && IsCurrentOwner && waiting.Count > 0)
            {
                var order = waiting.Dequeue();
                string key = pendingKey = ReceiptKey(order.Info.TransactionID);
                // Saved when AGS accepted the order but the game closed before confirming it.
                if (PlayerPrefs.HasKey(key)) Confirm(order);
                else Sync(order, key);
            }
            Changed?.Invoke();
        }

        private void Sync(PendingOrder order, string key)
        {
            string sku = SkuOf(order);
            // The SDK reads the AGS config version. V2 sends only the transaction ID, V1 also sends the receipt.
            api.GetEntitlement().SyncMobilePlatformPurchaseApple(sku, order.Info.TransactionID, order.Info.Apple.AppReceipt, result =>
            {
                if (result.IsError)
                    Debug.LogWarning($"AGS did not accept the {sku} purchase: {(int)result.Error.Code} {result.Error.Message}");
                if (!IsCurrentOwner || pendingKey != key) return;
                if (result.IsError)
                {
                    Stop("Purchase pending. Reopen Shop with this account to retry.");
                    return;
                }
                Log($"AGS accepted {sku}, transaction {order.Info.TransactionID}");
                PlayerPrefs.SetInt(key, 1);
                PlayerPrefs.Save();
                Confirm(order);
            });
        }

        private void Confirm(PendingOrder order)
        {
            try { store.ConfirmPurchase(order); }
            catch (Exception error)
            {
                Debug.LogException(error);
                Stop("Purchase verified. Reopen Shop to finish it.");
            }
        }

        private void PurchaseConfirmed(Order order)
        {
            if (pendingKey == null) return;
            var transaction = order.Info.TransactionID;
            bool isPendingOrder = string.IsNullOrEmpty(transaction) ? order is FailedOrder : ReceiptKey(transaction) == pendingKey;
            if (!isPendingOrder) return;
            if (order is not ConfirmedOrder)
            {
                Debug.LogWarning($"Apple did not confirm transaction {transaction}: {(order as FailedOrder)?.FailureReason} {(order as FailedOrder)?.Details}");
                Stop("Purchase verified. Reopen Shop to finish it.");
                return;
            }
            Log($"finished {SkuOf(order)}, transaction {transaction}");
            pendingKey = null;
            unresolved = waiting.Count > 0;
            Fulfilled?.Invoke(SkuOf(order));
            ProcessNext();
        }

        // The order stays unfinished at Apple, so reopening Shop fetches and retries it.
        private void Stop(string notice)
        {
            pendingKey = null;
            waiting.Clear();
            unresolved = true;
            Changed?.Invoke();
            Notice?.Invoke(notice);
        }

        private void PurchaseFailed(FailedOrder order)
        {
            if (!checkout) return;
            checkout = false;
            Changed?.Invoke();
            Debug.LogWarning($"App Store purchase failed: {order.FailureReason} {order.Details}");
            Notice?.Invoke(order.FailureReason == PurchaseFailureReason.UserCancelled
                ? "Purchase cancelled."
                : "The App Store could not complete the purchase.");
        }

        private void PurchaseDeferred(DeferredOrder order)
        {
            if (!checkout) return;
            Log($"{SkuOf(order)} is waiting for approval");
            checkout = false;
            unresolved = true;
            Changed?.Invoke();
            Notice?.Invoke("The App Store is waiting for purchase approval.");
        }

        private string SkuOf(Order order) => order?.CartOrdered?.Items()
            .Select(item => item.Product.definition.storeSpecificId).FirstOrDefault(Sells);

        private bool IsMyOrder(Order order) => SkuOf(order) != null && order.Info.Apple?.AppAccountToken == ownerToken;

        private static void Log(string message) => Debug.Log($"Apple IAP: {message}");

        private void LogIgnored(Order order) => Debug.LogWarning(
            $"Apple IAP: ignored transaction {order.Info.TransactionID} for {SkuOf(order) ?? "an unknown product"}, " +
            $"it does not belong to the signed-in player (has account token: {order.Info.Apple?.AppAccountToken != null})");

        private string ReceiptKey(string transaction) => $"BytePop.AppleFulfilled.{owner}.{transaction}";

        public void Dispose()
        {
            disposed = true;
            if (store == null) return;
            store.OnProductsFetched -= ProductsFetched;
            store.OnProductsFetchFailed -= ProductsFetchFailed;
            store.OnPurchasesFetched -= PurchasesFetched;
            store.OnPurchasesFetchFailed -= PurchasesFetchFailed;
            store.OnPurchasePending -= PurchasePending;
            store.OnPurchaseFailed -= PurchaseFailed;
            store.OnPurchaseDeferred -= PurchaseDeferred;
            store.OnPurchaseConfirmed -= PurchaseConfirmed;
        }
    }
}
