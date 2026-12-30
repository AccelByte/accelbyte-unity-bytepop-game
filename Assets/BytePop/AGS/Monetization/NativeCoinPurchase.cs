using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using AccelByte.Core;
using BytePop.AGS.Catalog;
using UnityEngine;
using UnityEngine.Purchasing;

namespace BytePop.AGS.Monetization
{
    /// <summary>
    /// Buys the coin bundle through Apple/Google In-App Purchase and syncs the receipt to AGS, which grants the coins.
    /// </summary>
    /// <remarks>
    /// Each store order carries the AGS account that started it (Apple app account token, Google obfuscated
    /// account id), so a pending order is only ever fulfilled for that account. A receipt AGS accepted is
    /// remembered locally, so a crash before ConfirmPurchase does not sync the same receipt twice.
    /// </remarks>
    public sealed class NativeCoinPurchase : IDisposable
    {
        private readonly ApiClient api;
        private readonly string owner, productId, sku;
        private readonly bool apple;
        private readonly Guid appleOwner;
        private readonly string googleOwner;
        private StoreController store;
        private Product product;
        private bool loading, disposed, checkout, recovering, unresolved;
        private string pendingKey;
        private int coins;

        public string Price => product?.metadata.localizedPriceString;
        public string Quantity => coins > 0 ? $"+{coins:N0} coins" : "";
        public bool Busy => checkout || pendingKey != null;
        public bool LoadingProduct => loading || recovering;
        public bool CanBuy => product != null && !LoadingProduct && !Busy && !unresolved;
        public event Action Changed, Fulfilled;
        public event Action<string> Notice;

        /// <summary>Returns null when native IAP is off, unsupported on this platform or not configured.</summary>
        public static NativeCoinPurchase Create(ApiClient api, string playerId)
        {
            var config = BytePopDeployment.Current;
            bool apple = Application.platform == RuntimePlatform.IPhonePlayer;
            bool supported = apple || Application.platform == RuntimePlatform.Android;
            string product = apple ? config.appleCoinProduct : config.googleCoinProduct;
            if (!config.nativeIapEnabled || !supported || string.IsNullOrEmpty(product) || !Guid.TryParse(playerId, out var account))
                return null;
            return new NativeCoinPurchase(api, playerId, apple, account, product, config.nativeCoinSku);
        }

        private NativeCoinPurchase(ApiClient api, string owner, bool apple, Guid appleOwner, string productId, string sku)
        {
            this.api = api;
            this.owner = owner;
            this.apple = apple;
            this.appleOwner = appleOwner;
            this.productId = productId;
            this.sku = sku;
            googleOwner = Hash(owner);
        }

        private bool IsCurrentOwner => !disposed && api.session.UserId == owner;

        /// <summary>Loads the coin amount and store product, then checks for an unfinished order.</summary>
        public void Open()
        {
            if (disposed || LoadingProduct || Busy)
                return;
            if (product != null)
            {
                FetchPending();
                return;
            }
            loading = true;
            Changed?.Invoke();
            ItemLookup.BySku(api, sku, item =>
            {
                if (disposed)
                    return;
                coins = item?.useCount ?? 0;
                if (coins > 0)
                    Connect();
                else
                    FinishLoading();
            });
        }

        public void Buy()
        {
            if (!CanBuy || !IsCurrentOwner)
                return;
            try
            {
                if (!TagOrderWithOwner())
                    return;
                checkout = true;
                Changed?.Invoke();
                store.PurchaseProduct(product);
            }
            catch (Exception)
            {
                checkout = false;
                Changed?.Invoke();
                Notice?.Invoke("The store could not start checkout.");
            }
        }

        private async void Connect()
        {
            try
            {
                if (store == null)
                {
                    store = UnityIAPServices.StoreController(apple ? "AppleAppStore" : "GooglePlay");
                    store.ProcessPendingOrdersOnPurchasesFetched(false);
                    store.OnProductsFetched += ProductsFetched;
                    store.OnProductsFetchFailed += ProductFetchFailed;
                    store.OnPurchasesFetched += PurchasesFetched;
                    store.OnPurchasesFetchFailed += PurchasesFetchFailed;
                    store.OnPurchasePending += PurchasePending;
                    store.OnPurchaseFailed += PurchaseFailed;
                    store.OnPurchaseDeferred += PurchaseDeferred;
                    store.OnPurchaseConfirmed += PurchaseConfirmed;
                }
                await store.Connect();
                if (disposed)
                    return;
                store.FetchProductsWithNoRetries(new List<ProductDefinition>
                {
                    new ProductDefinition(sku, productId, ProductType.Consumable)
                });
            }
            catch (Exception)
            {
                if (!disposed)
                    FinishLoading();
            }
        }

        private void ProductsFetched(List<Product> products)
        {
            product = products.FirstOrDefault(item => item.definition.storeSpecificId == productId && item.availableToPurchase);
            if (product != null)
                FetchPending();
            FinishLoading();
        }

        private void ProductFetchFailed(ProductFetchFailed failure) => FinishLoading();

        private void FinishLoading()
        {
            loading = false;
            Changed?.Invoke();
        }

        // Buying is blocked until we know whether this account has an unfinished order.
        private void FetchPending()
        {
            recovering = true;
            Changed?.Invoke();
            try { store.FetchPurchases(); }
            catch (Exception)
            {
                recovering = false;
                unresolved = true;
                Changed?.Invoke();
            }
        }

        private void PurchasesFetched(Orders orders)
        {
            recovering = false;
            var pending = orders.PendingOrders.FirstOrDefault(IsMyOrder);
            unresolved = pending != null;
            if (pending != null)
                PurchasePending(pending);
            Changed?.Invoke();
        }

        private void PurchasesFetchFailed(PurchasesFetchFailureDescription failure)
        {
            recovering = false;
            unresolved = true;
            Changed?.Invoke();
        }

        /// <summary>The store paid; sync the receipt to AGS (which grants the coins), then confirm with the store.</summary>
        private void PurchasePending(PendingOrder order)
        {
            if (!IsCurrentOwner || pendingKey != null || !IsMyOrder(order))
                return;
            checkout = false;
            unresolved = true;
            var transaction = order.Info.TransactionID;
            if (string.IsNullOrEmpty(transaction))
            {
                Changed?.Invoke();
                return;
            }
            string key = pendingKey = ReceiptKey(transaction);
            Changed?.Invoke();
            if (PlayerPrefs.HasKey(key))
            {
                Confirm(order);
                return;
            }

            SyncReceipt(order, transaction, synced =>
            {
                if (!IsCurrentOwner || pendingKey != key)
                    return;
                if (!synced)
                {
                    pendingKey = null;
                    Changed?.Invoke();
                    Notice?.Invoke("Purchase pending. Reopen Shop with this account to retry.");
                    return;
                }
                PlayerPrefs.SetInt(key, 1);
                PlayerPrefs.Save();
                Confirm(order);
            });
        }

        private void Confirm(PendingOrder order)
        {
            try { store.ConfirmPurchase(order); }
            catch (Exception)
            {
                pendingKey = null;
                Changed?.Invoke();
                Notice?.Invoke("Purchase verified. Reopen Shop to finish it.");
            }
        }

        private void PurchaseConfirmed(Order order)
        {
            if (pendingKey == null)
                return;
            var transaction = order.Info.TransactionID;
            bool isPendingOrder = string.IsNullOrEmpty(transaction) ? order is FailedOrder : ReceiptKey(transaction) == pendingKey;
            if (!isPendingOrder)
                return;
            pendingKey = null;
            if (order is ConfirmedOrder)
            {
                unresolved = false;
                Fulfilled?.Invoke();
            }
            else
            {
                Notice?.Invoke("Purchase verified. Reopen Shop to finish it.");
            }
            Changed?.Invoke();
        }

        private void PurchaseFailed(FailedOrder order)
        {
            if (!checkout)
                return;
            checkout = false;
            Changed?.Invoke();
            if (order.FailureReason != PurchaseFailureReason.UserCancelled)
                Notice?.Invoke("The store could not complete the purchase.");
        }

        private void PurchaseDeferred(DeferredOrder order)
        {
            if (!checkout)
                return;
            checkout = false;
            unresolved = true;
            Changed?.Invoke();
            Notice?.Invoke("The store is waiting for purchase approval.");
        }

        // --- Platform specifics ---

        private bool TagOrderWithOwner()
        {
            if (apple)
            {
                if (store.AppleStoreExtendedService == null)
                    return false;
                store.AppleStoreExtendedService.SetAppAccountToken(appleOwner);
            }
            else
            {
                if (store.GooglePlayStoreExtendedService == null)
                    return false;
                store.GooglePlayStoreExtendedService.SetObfuscatedAccountId(googleOwner);
            }
            return true;
        }

        private bool IsMyOrder(Order order) =>
            order?.CartOrdered?.Items().Any(item => item.Product.definition.storeSpecificId == productId) == true &&
            (apple ? order.Info.Apple?.AppAccountToken == appleOwner : order.Info.Google?.ObfuscatedAccountId == googleOwner);

        private void SyncReceipt(PendingOrder order, string transaction, Action<bool> done)
        {
            try
            {
                var entitlement = api.GetEntitlement();
                if (apple)
                {
                    entitlement.SyncMobilePlatformPurchaseApple(productId, transaction, order.Info.Apple.AppReceipt,
                        result => done(!result.IsError));
                    return;
                }
                var google = order.Info.Google;
                if (google == null || string.IsNullOrEmpty(google.OrderId) || string.IsNullOrEmpty(google.PurchaseToken) ||
                    !order.Info.PurchaseDate.HasValue)
                {
                    done(false);
                    return;
                }
                long purchasedAt = new DateTimeOffset(order.Info.PurchaseDate.Value).ToUnixTimeMilliseconds();
                entitlement.SyncMobilePlatformPurchaseGoogle(google.OrderId, Application.identifier, productId,
                    purchasedAt, google.PurchaseToken, false, result => done(!result.IsError));
            }
            catch (Exception)
            {
                done(false);
            }
        }

        private string ReceiptKey(string transaction) =>
            "BytePop.NativeFulfilled." + Hash(owner + ":" + (apple ? "apple" : "google") + ":" + transaction);

        private static string Hash(string value)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "").ToLowerInvariant();
        }

        public void Dispose()
        {
            disposed = true;
            if (store == null)
                return;
            store.OnProductsFetched -= ProductsFetched;
            store.OnProductsFetchFailed -= ProductFetchFailed;
            store.OnPurchasesFetched -= PurchasesFetched;
            store.OnPurchasesFetchFailed -= PurchasesFetchFailed;
            store.OnPurchasePending -= PurchasePending;
            store.OnPurchaseFailed -= PurchaseFailed;
            store.OnPurchaseDeferred -= PurchaseDeferred;
            store.OnPurchaseConfirmed -= PurchaseConfirmed;
        }
    }
}
