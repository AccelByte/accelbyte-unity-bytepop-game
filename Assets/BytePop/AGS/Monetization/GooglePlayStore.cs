using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine.Purchasing;

namespace BytePop.AGS.Monetization
{
    /// <summary>The Unity IAP calls and events that <see cref="NativeGooglePurchase"/> uses. EditMode tests replace it with a fake.</summary>
    internal interface IGooglePlayStore
    {
        event Action<List<Product>> ProductsFetched;
        event Action<ProductFetchFailed> ProductsFetchFailed;
        event Action<Orders> PurchasesFetched;
        event Action<PurchasesFetchFailureDescription> PurchasesFetchFailed;
        event Action<PendingOrder> PurchasePending;
        event Action<FailedOrder> PurchaseFailed;
        event Action<DeferredOrder> PurchaseDeferred;
        event Action<Order> PurchaseConfirmed;

        /// <summary>False when Google Play's own purchase service is not available.</summary>
        bool CanCheckout { get; }

        Task Connect();
        void FetchProducts(List<ProductDefinition> definitions);
        void FetchPurchases();
        /// <summary>Starts checkout. Google stores the account ID on the order.</summary>
        void Purchase(Product product, string obfuscatedAccountId);
        void ConfirmPurchase(PendingOrder order);
    }

    /// <summary>The Google Play store of Unity IAP.</summary>
    internal sealed class UnityGooglePlayStore : IGooglePlayStore
    {
        private readonly StoreController store;

        public UnityGooglePlayStore()
        {
            store = UnityIAPServices.StoreController(GooglePlay.Name);
            store.ProcessPendingOrdersOnPurchasesFetched(false);
        }

        public event Action<List<Product>> ProductsFetched
        {
            add => store.OnProductsFetched += value;
            remove => store.OnProductsFetched -= value;
        }

        public event Action<ProductFetchFailed> ProductsFetchFailed
        {
            add => store.OnProductsFetchFailed += value;
            remove => store.OnProductsFetchFailed -= value;
        }

        public event Action<Orders> PurchasesFetched
        {
            add => store.OnPurchasesFetched += value;
            remove => store.OnPurchasesFetched -= value;
        }

        public event Action<PurchasesFetchFailureDescription> PurchasesFetchFailed
        {
            add => store.OnPurchasesFetchFailed += value;
            remove => store.OnPurchasesFetchFailed -= value;
        }

        public event Action<PendingOrder> PurchasePending
        {
            add => store.OnPurchasePending += value;
            remove => store.OnPurchasePending -= value;
        }

        public event Action<FailedOrder> PurchaseFailed
        {
            add => store.OnPurchaseFailed += value;
            remove => store.OnPurchaseFailed -= value;
        }

        public event Action<DeferredOrder> PurchaseDeferred
        {
            add => store.OnPurchaseDeferred += value;
            remove => store.OnPurchaseDeferred -= value;
        }

        public event Action<Order> PurchaseConfirmed
        {
            add => store.OnPurchaseConfirmed += value;
            remove => store.OnPurchaseConfirmed -= value;
        }

        public bool CanCheckout => store.GooglePlayStoreExtendedService != null;

        public Task Connect() => store.Connect();

        // FetchProductsWithNoRetries retries without end in Unity IAP 5.6.2, so the limit is set here.
        public void FetchProducts(List<ProductDefinition> definitions) =>
            store.FetchProducts(definitions,
                new AggregateRetryPolicy(new MaximumNumberOfAttemptsRetryPolicy(3), new ExponentialBackOffRetryPolicy()));

        public void FetchPurchases() => store.FetchPurchases();

        public void Purchase(Product product, string obfuscatedAccountId)
        {
            store.GooglePlayStoreExtendedService.SetObfuscatedAccountId(obfuscatedAccountId);
            store.PurchaseProduct(product);
        }

        public void ConfirmPurchase(PendingOrder order) => store.ConfirmPurchase(order);
    }
}
