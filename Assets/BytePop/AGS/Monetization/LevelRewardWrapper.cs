using System;
using AccelByte.Core;
using AccelByte.Models;
using BytePop.AGS.Catalog;

namespace BytePop.AGS.Monetization
{
    /// <summary>
    /// Reads how many coins the level reward grants. AGS grants it on the server when the wins statistic
    /// changes; the client only needs the amount to tell the player.
    /// </summary>
    public sealed class LevelRewardWrapper
    {
        private readonly ApiClient api;
        private readonly Func<bool> active;

        /// <param name="active">Returns false once the owner is disposed, so late callbacks are dropped.</param>
        public LevelRewardWrapper(ApiClient api, Func<bool> active)
        {
            this.api = api;
            this.active = active;
        }

        /// <summary>Calls back with the coin amount, or 0 when the reward is missing or not the expected shape.</summary>
        public void Read(Action<int> done)
        {
            var config = BytePopDeployment.Current;
            api.GetReward().GetRewardByRewardCode(config.levelReward, result =>
            {
                if (!active())
                    return;
                var definition = result.IsError ? null : result.Value;
                var conditions = definition?.rewardConditions;
                var items = conditions?.Length == 1 ? conditions[0].rewardItems : null;
                bool expectedShape = definition?.eventTopic == "statistic" && conditions?[0].eventName == "statItemUpdated" &&
                    items != null && items.Length > 0;
                if (!expectedShape)
                {
                    done(0);
                    return;
                }
                Sum(items, 0, 0, done);
            });
        }

        private void Sum(RewardItem[] items, int index, int total, Action<int> done)
        {
            if (index >= items.Length)
            {
                done(total);
                return;
            }
            var reward = items[index];
            if (reward == null || reward.quantity <= 0 || string.IsNullOrEmpty(reward.itemId))
            {
                done(0);
                return;
            }
            ItemLookup.ById(api, reward.itemId, item =>
            {
                if (!active())
                    return;
                if (item == null)
                {
                    done(0);
                    return;
                }
                var config = BytePopDeployment.Current;
                long coins = item.itemType == ItemType.COINS && item.targetCurrencyCode == config.currency
                    ? (long)item.useCount * reward.quantity : 0;
                long sum = total + coins;
                if (sum < 0 || sum > int.MaxValue)
                    done(0);
                else
                    Sum(items, index + 1, (int)sum, done);
            });
        }
    }
}
