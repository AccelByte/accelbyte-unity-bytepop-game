using System;

namespace BytePop.AGS.Monetization
{
    /// <summary>Sells the level bundles for real money through this phone's store. Each platform has one implementation.</summary>
    public interface INativeBundlePurchase : IDisposable
    {
        event Action Changed;
        /// <summary>AGS granted the item with this SKU.</summary>
        event Action<string> Fulfilled;
        event Action<string> Notice;

        bool HasPrices { get; }
        bool LoadingProducts { get; }
        bool Busy { get; }

        bool Sells(string sku);
        string Price(string sku);
        bool CanBuy(string sku);

        /// <summary>Loads the store prices, then settles any unfinished order.</summary>
        void Open();
        void Buy(string sku);
    }
}
