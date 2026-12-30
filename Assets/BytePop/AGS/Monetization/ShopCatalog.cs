using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using AccelByte.Core;
using AccelByte.Models;
using AccelByte.Utils;
using UnityEngine.Scripting;

namespace BytePop.AGS.Monetization
{
    /// <summary>A store item the player can buy with coins, priced for one region and language.</summary>
    public sealed class ShopOffer
    {
        public string Id, Sku, Title, Description, Region, Language, Currency, ThumbnailUrl, SectionId, SectionTitle;
        public int Price, DiscountedPrice;
        public bool Purchasable;
        public DateTime? EndsAt;
        public bool Expired => EndsAt.HasValue && EndsAt.Value.ToUniversalTime() <= DateTime.UtcNow;

        /// <summary>True when both offers look and behave the same, so the shop does not need to redraw.</summary>
        public static bool Same(ShopOffer a, ShopOffer b) => ReferenceEquals(a, b) || a != null && b != null &&
            (a.Id, a.Sku, a.Title, a.Description, a.Region, a.Language, a.Currency) ==
            (b.Id, b.Sku, b.Title, b.Description, b.Region, b.Language, b.Currency) &&
            (a.ThumbnailUrl, a.SectionId, a.SectionTitle, a.Price, a.DiscountedPrice, a.Purchasable, a.EndsAt) ==
            (b.ThumbnailUrl, b.SectionId, b.SectionTitle, b.Price, b.DiscountedPrice, b.Purchasable, b.EndsAt);
    }

    /// <summary>
    /// Reads coin offers from the store's display view (rotating sections), or from the store category when
    /// the view is missing, and buys them with virtual-currency orders.
    /// </summary>
    public sealed class ShopCatalog
    {
        private const int PageSize = 20;
        private readonly ApiClient api;

        public string Title { get; private set; }

        private static BytePopDeployment Config => BytePopDeployment.Current;

        public ShopCatalog(ApiClient api) => this.api = api;

        /// <summary>Starter/advanced offers are shown only to players that the store's purchase conditions allow.</summary>
        public bool IsTargeted(ShopOffer offer) => offer.Sku == Config.starterSku || offer.Sku == Config.advancedSku;

        /// <summary>Calls back with the offers, an empty array when no store is published, or null on failure.</summary>
        public void Read(Action<ShopOffer[]> done)
        {
            var locale = Config.Locale;
            api.GetItems().GetListAllStore(result =>
            {
                if (result.IsError)
                {
                    done(null);
                    return;
                }
                var store = result.Value?.FirstOrDefault(entry => entry.published);
                if (store == null)
                {
                    done(Array.Empty<ShopOffer>());
                    return;
                }
                string region = store.supportedRegions?.Contains(locale.region) == true
                    ? locale.region : store.defaultRegion ?? Config.fallbackRegion;
                string language = store.supportedLanguages?.Contains(locale.language) == true
                    ? locale.language : store.defaultLanguage ?? Config.fallbackLanguage;
                ReadView(store.storeId, region, language, done);
            });
        }

        /// <summary>Calls back with (read succeeded, the one targeted offer this player may buy or null).</summary>
        public void ReadFeatured(ShopOffer[] candidates, Action<bool, ShopOffer> done)
        {
            var eligible = candidates.Where(offer => IsTargeted(offer) && offer.Purchasable && !offer.Expired)
                .GroupBy(offer => offer.Id).Select(group => group.First()).ToArray();
            if (eligible.Length == 0)
                done(true, null);
            else
                api.coroutineRunner.Run(ValidatePurchaseConditions(eligible, done));
        }

        public void Buy(ShopOffer offer, ResultCallback<OrderInfo> done) =>
            api.GetOrders().CreateOrder(new OrderRequest
            {
                itemId = offer.Id,
                quantity = 1,
                currencyCode = offer.Currency,
                price = offer.Price,
                discountedPrice = offer.DiscountedPrice,
                region = offer.Region,
                language = offer.Language,
                SectionId = offer.SectionId
            }, done);

        public void ReadOrder(string orderNo, ResultCallback<OrderInfo> done) => api.GetOrders().GetUserOrder(orderNo, done);

        private void ReadView(string storeId, string region, string language, Action<ShopOffer[]> done)
        {
            var displays = api.GetStoreDisplayService();
            displays.GetAllViews(storeId, language, views =>
            {
                if (views.IsError)
                {
                    done(null);
                    return;
                }
                var view = views.Value?.FirstOrDefault(x => x.name == Config.display);
                if (view == null)
                {
                    Title = null;
                    ReadCategory(region, language, done);
                    return;
                }
                Title = view.title;
                displays.ListActiveSectionContents(storeId, view.viewId, region, language, false, sections =>
                {
                    if (sections.IsError)
                    {
                        done(null);
                        return;
                    }
                    // AGS does not send the section display order to players, so the base section is put first here.
                    var ordered = (sections.Value ?? Array.Empty<SectionInfo>()).OrderBy(x => x.name != Config.baseSection);
                    var offers = from section in ordered
                                 from item in section.currentRotationItems ?? Array.Empty<ItemInfo>()
                                 let offer = Map(item, region, language, section)
                                 where offer != null && !offer.Expired
                                 select offer;
                    done(offers.ToArray());
                });
            });
        }

        private void ReadCategory(string region, string language, Action<ShopOffer[]> done)
        {
            var offers = new List<ShopOffer>();
            ReadPage(0);

            void ReadPage(int offset)
            {
                var criteria = new ItemCriteria
                {
                    categoryPath = Config.category,
                    region = region,
                    language = language,
                    limit = PageSize,
                    offset = offset,
                    sortBy = "displayOrder:asc,name:asc"
                };
                api.GetItems().GetItemsByCriteria(criteria, result =>
                {
                    if (result.IsError || result.Value == null)
                    {
                        done(null);
                        return;
                    }
                    var items = result.Value.data ?? Array.Empty<ItemInfo>();
                    offers.AddRange(items.Where(item => item?.SectionExclusive != true)
                        .Select(item => Map(item, region, language)).Where(offer => offer != null));
                    if (!string.IsNullOrEmpty(result.Value.paging?.next) && items.Length > 0)
                        ReadPage(offset + items.Length);
                    else
                        done(offers.ToArray());
                });
            }
        }

        private static ShopOffer Map(ItemInfo item, string region, string language, SectionInfo section = null)
        {
            // Only coin-priced items and fixed bundles; native IAP and flexible bundles are fulfilled differently.
            if (item == null || !item.listable ||
                (item.itemType != ItemType.INGAMEITEM && (item.itemType != ItemType.BUNDLE || item.Flexible)))
                return null;
            var price = item.regionData?.FirstOrDefault(row => row.currencyCode == Config.currency);
            if (price == null)
                return null;

            // The offer ends when its section or its current rotation ends, whichever is sooner.
            DateTime? ends = section?.endDate > DateTime.MinValue ? section.endDate : null;
            if (section?.currentRotationExpireAt > DateTime.MinValue &&
                (!ends.HasValue || section.currentRotationExpireAt < ends.Value))
                ends = section.currentRotationExpireAt;

            return new ShopOffer
            {
                Id = item.itemId,
                Sku = item.sku,
                Title = string.IsNullOrEmpty(item.title) ? item.name : item.title,
                Description = item.description,
                ThumbnailUrl = Thumbnail(item),
                Currency = price.currencyCode,
                Price = price.price,
                DiscountedPrice = price.discountedPrice,
                Region = region,
                Language = language,
                Purchasable = item.purchasable && item.status == ItemStatus.ACTIVE,
                SectionId = section?.sectionId,
                SectionTitle = section?.title,
                EndsAt = ends
            };
        }

        private static string Thumbnail(ItemInfo item)
        {
            if (IsHttps(item.thumbnailUrl))
                return item.thumbnailUrl;
            foreach (var image in item.images ?? Array.Empty<Image>())
            {
                if (IsHttps(image?.smallImageUrl))
                    return image.smallImageUrl;
                if (IsHttps(image?.imageUrl))
                    return image.imageUrl;
            }
            return null;
        }

        private static bool IsHttps(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

        // Calls the endpoint directly: the pinned SDK response model spells the field "purchaseable",
        // but the service returns "purchasable", so the SDK method always reports false.
        private IEnumerator ValidatePurchaseConditions(ShopOffer[] offers, Action<bool, ShopOffer> done)
        {
            if (!api.session.IsValid())
            {
                done(false, null);
                yield break;
            }
            var request = HttpRequestBuilder
                .CreatePost(AccelByteSDK.GetClientConfig().PlatformServerUrl + "/public/namespaces/{namespace}/items/purchase/conditions/validate")
                .WithPathParam("namespace", Config.namespaceId)
                .WithBearerAuth(api.session.AuthorizationToken)
                .WithContentType(MediaType.ApplicationJson)
                .WithBody(new ValidateUserItemPurchaseConditionRequest { ItemIds = offers.Select(offer => offer.Id).ToArray() }.ToUtf8Json())
                .GetResult();
            IHttpResponse response = null;
            yield return api.httpClient.SendRequest(request, result => response = result);

            var parsed = response?.TryParseJson<PurchaseEligibility[]>();
            if (parsed == null || parsed.IsError || parsed.Value == null)
            {
                done(false, null);
                yield break;
            }
            var permitted = offers.Where(offer => parsed.Value.Any(row => row != null && row.ItemId == offer.Id && row.Purchasable)).ToArray();
            done(true, permitted.Length == 1 ? permitted[0] : null);
        }

        [DataContract, Preserve]
        private sealed class PurchaseEligibility
        {
            [DataMember(Name = "itemId"), Preserve] public string ItemId;
            [DataMember(Name = "purchasable"), Preserve] public bool Purchasable;
        }
    }
}
