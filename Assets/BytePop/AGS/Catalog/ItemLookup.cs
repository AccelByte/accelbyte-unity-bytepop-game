using System;
using AccelByte.Core;
using AccelByte.Models;

namespace BytePop.AGS.Catalog
{
    /// <summary>
    /// Store item reads. Items are localized per region and language, and a store may not support the
    /// player's locale, so each read tries the player's locale first and then the deployment's fallback.
    /// </summary>
    public static class ItemLookup
    {
        /// <summary>Returns the item, or null when neither locale has it.</summary>
        public static void BySku(ApiClient api, string sku, Action<ItemInfo> done)
        {
            var config = BytePopDeployment.Current;
            var locale = config.Locale;
            api.GetItems().GetItemBySku(sku, result =>
            {
                if (!result.IsError && result.Value != null)
                {
                    done(result.Value);
                    return;
                }
                api.GetItems().GetItemBySku(sku, fallback => done(fallback.IsError ? null : fallback.Value),
                    language: config.fallbackLanguage, region: config.fallbackRegion);
            }, language: locale.language, region: locale.region);
        }

        /// <summary>Returns the item, or null when neither locale has it.</summary>
        public static void ById(ApiClient api, string itemId, Action<PopulatedItemInfo> done)
        {
            var config = BytePopDeployment.Current;
            var locale = config.Locale;
            api.GetItems().GetItemById(itemId, locale.region, locale.language, false, result =>
            {
                if (!result.IsError && result.Value != null)
                {
                    done(result.Value);
                    return;
                }
                api.GetItems().GetItemById(itemId, config.fallbackRegion, config.fallbackLanguage, false,
                    fallback => done(fallback.IsError ? null : fallback.Value));
            });
        }
    }
}
