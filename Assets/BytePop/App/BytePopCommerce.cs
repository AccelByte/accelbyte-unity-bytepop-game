using System;
using System.Collections;
using System.Linq;
using AccelByte.Models;
using BytePop.AGS.Monetization;
using UnityEngine;

namespace BytePop
{
    public sealed class BytePopCommerce
    {
        readonly MonoBehaviour host;
        readonly ShopCatalog catalog;
        readonly CoinWallet wallet;
        readonly HammerEntitlements hammers;
        readonly string orderKey;
        EntitlementInfo[] owned;
        string pendingConsumeId, pendingEntitlementId;
        bool busy;
        int assetsVersion, offersVersion;

        public int? Coins { get; private set; }
        public int HammerCount => owned?.Sum(item => item.useCount) ?? 0;
        public bool Busy => busy;
        /// <summary>A purchase is being placed or confirmed, so the game shows the full-screen loader.</summary>
        public bool Buying { get; private set; }
        public bool LoadingCatalog { get; private set; }
        public string StoreTitle => catalog.Title;
        public bool HasExpiredOffer => Featured?.Expired == true || Offers?.Any(offer => offer.Expired) == true;
        public bool HammerUsePending => pendingConsumeId != null;
        /// <summary>The shop needs a full load: nothing to show, an ended offer, or an order to settle.</summary>
        public bool NeedsOpen => Offers == null || HasExpiredOffer || PlayerPrefs.HasKey(orderKey);
        public ShopOffer[] Offers { get; private set; }
        public ShopOffer Featured { get; private set; }
        public Action<Action<bool>> PrepareTargeting { private get; set; }
        public string Message { get; private set; }
        public event Action Changed;
        public event Action<string,bool> Notice;

        public BytePopCommerce(MonoBehaviour host, AccelByte.Core.ApiClient api, string playerId)
        {
            this.host = host;
            catalog = new ShopCatalog(api);
            wallet = new CoinWallet(api);
            hammers = new HammerEntitlements(api);
            orderKey = KeyFor(playerId);
        }

        static string KeyFor(string playerId) => "BytePop.PendingShopOrder." + playerId;
        public static void Forget(string playerId) => PlayerPrefs.DeleteKey(KeyFor(playerId));

        /// <summary>Re-reads coins and hammers. The last known values stay when a read fails.</summary>
        public void RefreshAssets()
        {
            int version = ++assetsVersion;
            wallet.Read(balance => ApplyCoins(version, balance));
            hammers.Read(items => ApplyHammers(version, items));
        }

        void ApplyCoins(int version, int? balance)
        {
            if (version != assetsVersion || !balance.HasValue) return;
            Coins = balance;
            Changed?.Invoke();
        }

        void ApplyHammers(int version, EntitlementInfo[] items)
        {
            if (version != assetsVersion || items == null) return;
            owned = items;
            Changed?.Invoke();
        }

        /// <summary>Re-reads the offers while the current ones stay usable. A purchase started meanwhile wins.</summary>
        public void RefreshOffers()
        {
            if (busy) return;
            int version = ++offersVersion;
            catalog.Read(offers =>
            {
                if (version != offersVersion || offers == null) return;
                var regular = offers.Where(offer => !catalog.IsTargeted(offer)).ToArray();
                if (PrepareTargeting == null || !offers.Any(catalog.IsTargeted)) { ApplyOffers(version, regular, null); return; }
                PrepareTargeting(ready =>
                {
                    if (version != offersVersion) return;
                    if (!ready) { ApplyOffers(version, regular, Featured); return; }
                    catalog.ReadFeatured(offers, (read, featured) => ApplyOffers(version, regular, read ? featured : Featured));
                });
            });
        }

        // The shop redraws its rows when these references change, so keep them when nothing changed.
        void ApplyOffers(int version, ShopOffer[] offers, ShopOffer featured)
        {
            if (version != offersVersion) return;
            bool sameOffers = Offers != null && Offers.Length == offers.Length &&
                Offers.Zip(offers, ShopOffer.Same).All(same => same);
            if (sameOffers && ShopOffer.Same(Featured, featured)) return;
            if (!sameOffers) Offers = offers;
            if (!ShopOffer.Same(Featured, featured)) Featured = featured;
            Changed?.Invoke();
        }

        public void Open()
        {
            if (busy) return;
            busy = true;
            offersVersion++;
            LoadingCatalog = true;
            Offers = null;
            Featured = null;
            Message = "Loading shop…";
            Changed?.Invoke();
            RefreshAssets();
            catalog.Read(offers =>
            {
                Offers = offers?.Where(offer => !catalog.IsTargeted(offer)).ToArray();
                if (offers == null || PrepareTargeting == null || !offers.Any(catalog.IsTargeted))
                { CompleteOpen(); return; }
                Changed?.Invoke();
                PrepareTargeting(ready =>
                {
                    if (!ready) { CompleteOpen(); return; }
                    catalog.ReadFeatured(offers, (_, featured) => { Featured = featured; CompleteOpen(); });
                });
            });

            void CompleteOpen()
            {
                var pending = PlayerPrefs.GetString(orderKey);
                if (!string.IsNullOrEmpty(pending))
                {
                    CheckOrder(pending);
                    return;
                }
                Finish(Offers == null ? "Shop unavailable. Reopen to retry." :
                    Offers.Length == 0 && Featured == null ? "No items available." : "");
            }
        }

        public void Buy(ShopOffer offer)
        {
            if (!CanBuy || offer == null || (offer != Featured && Offers?.Contains(offer) != true) || !offer.Purchasable) return;
            if (offer.Expired) { Open(); return; }
            if (Coins.HasValue && Coins.Value < offer.DiscountedPrice) { Finish("Not enough coins."); return; }
            busy = true;
            Buying = true;
            offersVersion++;
            Message = "Buying…";
            Changed?.Invoke();
            catalog.Buy(offer, result =>
            {
                if (result.IsError || result.Value == null || string.IsNullOrEmpty(result.Value.orderNo))
                {
                    RefreshAssets();
                    Finish("Purchase could not be confirmed. Check your balance and hammers before retrying.");
                    if (catalog.IsTargeted(offer) && result.IsError && result.Error.HttpResponse?.Code is >= 400 and < 500)
                        Open();
                    return;
                }
                var order = result.Value;
                PlayerPrefs.SetString(orderKey, order.orderNo);
                PlayerPrefs.Save();
                if (!ResolveOrder(order)) CheckOrder(order.orderNo);
            });
        }

        void CheckOrder(string orderNo, int attempts = 8)
        {
            Message = "Checking purchase…";
            Changed?.Invoke();
            catalog.ReadOrder(orderNo, result =>
            {
                if (!result.IsError && result.Value != null && ResolveOrder(result.Value)) return;
                if (attempts <= 1) { Finish("Purchase pending. Reopen Shop to check its status."); return; }
                host.StartCoroutine(CheckAgain(orderNo, attempts - 1));
            });
        }

        IEnumerator CheckAgain(string orderNo, int attempts)
        {
            yield return new WaitForSecondsRealtime(1);
            CheckOrder(orderNo, attempts);
        }

        bool ResolveOrder(OrderInfo order)
        {
            switch (order.status)
            {
                case OrderStatus.FULFILLED:
                    ClearPendingOrder();
                    RefreshAssets();
                    Finish("Purchase complete!", succeeded: true);
                    return true;
                case OrderStatus.CLOSED:
                case OrderStatus.REFUNDED:
                case OrderStatus.DELETED:
                    ClearPendingOrder();
                    RefreshAssets();
                    Finish("Purchase did not complete. Try again if you still want the item.");
                    return true;
                default:
                    return false;
            }
        }

        void ClearPendingOrder()
        {
            PlayerPrefs.DeleteKey(orderKey);
            PlayerPrefs.Save();
        }

        public bool CanBuy => !busy && !PlayerPrefs.HasKey(orderKey);

        public void UseHammer(Action<bool> done)
        {
            if (busy || (HammerCount == 0 && pendingConsumeId == null)) { done(false); return; }
            pendingEntitlementId ??= owned.First().id;
            pendingConsumeId ??= Guid.NewGuid().ToString("N");
            busy = true;
            Changed?.Invoke();
            ++assetsVersion;
            hammers.Consume(pendingEntitlementId, pendingConsumeId, result =>
            {
                if (!result.IsError)
                {
                    owned = (owned ?? Array.Empty<EntitlementInfo>()).Where(e => e.id != pendingEntitlementId)
                        .Concat(result.Value != null && result.Value.useCount > 0 ? new[] { result.Value } : Array.Empty<EntitlementInfo>())
                        .ToArray();
                    pendingEntitlementId = pendingConsumeId = null;
                }
                else if (result.Error.HttpResponse?.Code is >= 400 and < 500 && result.Error.HttpResponse.Code != 408)
                {
                    pendingEntitlementId = pendingConsumeId = null;
                }
                Finish("");
                done(!result.IsError);
                RefreshAssets();
            });
        }

        void Finish(string message, bool succeeded = false)
        {
            busy = false;
            Buying = false;
            LoadingCatalog = false;
            Message = message;
            Changed?.Invoke();
            if (!string.IsNullOrEmpty(message) && message != "No items available.")
                Notice?.Invoke(message,succeeded);
        }
    }
}
