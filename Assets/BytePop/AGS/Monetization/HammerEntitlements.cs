using System;
using System.Collections.Generic;
using System.Linq;
using AccelByte.Core;
using AccelByte.Models;
using BytePop.AGS.Catalog;

namespace BytePop.AGS.Monetization
{
    /// <summary>Hammer boosters are consumable entitlements: reading counts them, using one consumes one.</summary>
    public sealed class HammerEntitlements
    {
        private const int PageSize = 20;
        private readonly ApiClient api;
        private string hammerId;

        public HammerEntitlements(ApiClient api) => this.api = api;

        /// <summary>Calls back with the active hammer entitlements, or null on failure.</summary>
        public void Read(Action<EntitlementInfo[]> done)
        {
            if (!string.IsNullOrEmpty(hammerId))
            {
                ReadOwned(done);
                return;
            }
            // Entitlements are queried by item id, but the deployment names the hammer by SKU.
            ItemLookup.BySku(api, BytePopDeployment.Current.hammerSku, item =>
            {
                if (string.IsNullOrEmpty(item?.itemId))
                {
                    done(null);
                    return;
                }
                hammerId = item.itemId;
                ReadOwned(done);
            });
        }

        private void ReadOwned(Action<EntitlementInfo[]> done)
        {
            var owned = new List<EntitlementInfo>();
            ReadPage(0);

            void ReadPage(int offset)
            {
                var query = new QueryUserEntitlementsOptionalParameters { ItemId = hammerId, Offset = offset, Limit = PageSize };
                api.GetEntitlement().QueryUserEntitlements(query, result =>
                {
                    if (result.IsError || result.Value == null)
                    {
                        done(null);
                        return;
                    }
                    var page = result.Value.data ?? Array.Empty<EntitlementInfo>();
                    owned.AddRange(page.Where(item => item != null && item.itemId == hammerId &&
                        item.status == EntitlementStatus.ACTIVE && item.useCount > 0));
                    if (!string.IsNullOrEmpty(result.Value.paging?.next) && page.Length > 0)
                        ReadPage(offset + page.Length);
                    else
                        done(owned.ToArray());
                });
            }
        }

        /// <summary>Consumes one use. Reusing the same requestId makes a retry safe after a lost response.</summary>
        public void Consume(string entitlementId, string requestId, ResultCallback<EntitlementInfo> done) =>
            api.GetEntitlement().ConsumeUserEntitlement(entitlementId, 1, done, requestId: requestId);
    }
}
