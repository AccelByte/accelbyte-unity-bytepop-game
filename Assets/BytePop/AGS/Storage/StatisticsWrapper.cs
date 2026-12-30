using System;
using System.Collections.Generic;
using System.Linq;
using AccelByte.Core;
using AccelByte.Models;

namespace BytePop.AGS.Storage
{
    public enum StatSubmission { Accepted, Rejected, Unknown }

    /// <summary>The statistic calls ProgressReport needs, so tests can fake them.</summary>
    public interface IProgressStatistics
    {
        void Increment(string code, int count, string updateId, Action<StatSubmission> done);
        void HasUpdate(string code, string updateId, Action<bool> done);
    }

    /// <summary>Player statistics: current level, and the win/tile counters that drive challenges and rewards.</summary>
    public sealed class StatisticsWrapper : IProgressStatistics
    {
        // Each increment stores its id in additionalData, so a lost response can be checked instead of resent.
        private const string UpdateIdKey = "bytepopUpdateId";
        private readonly ApiClient api;

        public StatisticsWrapper(ApiClient api) => this.api = api;

        public void PublishLevel(int level, Action<bool> done) =>
            api.GetStatistic().UpdateUserStatItemsValue(BytePopDeployment.Current.currentLevel, "",
                new PublicUpdateUserStatItem { updateStrategy = StatisticUpdateStrategy.MAX, value = level },
                result => done(!result.IsError));

        public void Increment(string code, int count, string updateId, Action<StatSubmission> done)
        {
            var update = new PublicUpdateUserStatItem
            {
                updateStrategy = StatisticUpdateStrategy.INCREMENT,
                value = count,
                additionalData = new Dictionary<string, object> { [UpdateIdKey] = updateId }
            };
            api.GetStatistic().UpdateUserStatItemsValue(code, "", update, result =>
            {
                if (!result.IsError)
                {
                    done(StatSubmission.Accepted);
                    return;
                }
                // A client error other than timeout, conflict or rate limit means the update can never succeed.
                long status = result.Error.HttpResponse?.Code ?? 0;
                bool rejected = status >= 400 && status < 500 && status != 408 && status != 409 && status != 429;
                done(rejected ? StatSubmission.Rejected : StatSubmission.Unknown);
            });
        }

        public void HasUpdate(string code, string updateId, Action<bool> done) =>
            api.GetStatistic().GetMyStatItems(new GetMyStatItemsOptionalParam { StatCodes = new[] { code } }, result =>
            {
                var item = result.IsError ? null : result.Value?.data?.FirstOrDefault(row => row.statCode == code);
                done(item?.additionalData != null && item.additionalData.TryGetValue(UpdateIdKey, out var value) &&
                    string.Equals(value?.ToString(), updateId, StringComparison.Ordinal));
            });
    }
}
