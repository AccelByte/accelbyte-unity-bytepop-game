using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AccelByte.Core;
using AccelByte.Models;
using BytePop.AGS.Catalog;

namespace BytePop.AGS.Engagement
{
    /// <summary>Which statistic the assigned weekly goal counts. Unknown when it is not one the game reports.</summary>
    public enum ChallengeMetric { Unknown, LevelsCompleted, TilesPopped, YellowPopped, GoldPopped }

    /// <summary>What the weekly challenge card shows.</summary>
    public sealed class SprintStatus
    {
        /// <summary>Title is the goal's name (for example "Color Rush") and Goal its description, when AGS has one.</summary>
        public string Title, Goal, RewardLabel, GoalStatus;
        /// <summary>Code of the challenge this was read from: the weekly one or a featured event.</summary>
        public string Challenge;
        /// <summary>Code of the goal on the card, or null without exactly one active goal.</summary>
        public string GoalCode;
        public int Progress, Target;
        public DateTimeOffset? EndsAt;
        public string[] RewardIds = Array.Empty<string>();
        public bool Claimed, ShowsStars, TracksTiles;
        public ChallengeMetric Metric;
        /// <summary>The card panel from AGS for this event or weekly goal, or null for the default one.</summary>
        public UnityEngine.Sprite Panel;
        public bool CanClaim => RewardIds.Length > 0;

        /// <summary>Says how long the event has left, following the schedule set in AGS.</summary>
        public static string EndText(DateTimeOffset? endsAt, DateTimeOffset now)
        {
            if (!endsAt.HasValue) return "End time unavailable.";
            var left = endsAt.Value - now;
            if (left <= TimeSpan.Zero) return "This event has ended.";
            string Count(int value, string unit) => $"{value} {unit}{(value == 1 ? "" : "s")}";
            if (left.TotalHours < 1) return $"Ends in {Count(Math.Max(1, left.Minutes), "minute")}.";
            if (left.TotalDays < 1) return $"Ends in {Count(left.Hours, "hour")}.";
            return $"Ends in {Count(left.Days, "day")}{(left.Hours > 0 ? ", " + Count(left.Hours, "hour") : "")}.";
        }
    }

    /// <summary>
    /// Reads and claims the challenge on the card: the event featured by a Cloud Save game record, otherwise the
    /// weekly challenge. The sample expects exactly one active goal in each.
    /// </summary>
    public sealed class ChallengeWrapper
    {
        private const string Retired = "RETIRED", Completed = "COMPLETED";
        // AGS answers this for an unknown challenge or one that has not started. The SDK has no name for it.
        private const ErrorCode ResourceNotFound = (ErrorCode)20029;
        private readonly ApiClient api;
        private readonly Func<bool> active;

        private static BytePopDeployment Config => BytePopDeployment.Current;

        /// <summary>Code of the challenge the card should show, from the last successful record read.</summary>
        public string Featured { get; private set; }

        /// <param name="active">Returns false once the owner is disposed, so late callbacks are dropped.</param>
        public ChallengeWrapper(ApiClient api, Func<bool> active)
        {
            this.api = api;
            this.active = active;
        }

        /// <summary>Finds the featured challenge, then reads it. Calls back with null on failure.</summary>
        public void Read(Action<SprintStatus> done)
        {
            if (string.IsNullOrEmpty(Config.featuredRecord))
            {
                Read(Featured = Config.challenge, done);
                return;
            }
            api.GetCloudSave().GetGameRecord(Config.featuredRecord, result =>
            {
                if (!active())
                    return;
                // Without an answer from AGS the card keeps what it shows, instead of jumping to the weekly challenge.
                if (result.IsError && result.Error.Code != ErrorCode.GameRecordNotFound)
                {
                    done(null);
                    return;
                }
                Featured = ChallengeFor(result.IsError ? null : result.Value?.value, Config.challenge);
                if (Featured == Config.challenge)
                {
                    Read(Featured, done);
                    return;
                }
                // A mistyped, deleted or not yet started event shows the weekly challenge.
                Read(Featured, done, () => Read(Featured = Config.challenge, done));
            });
        }

        /// <summary>The challenge code in a record like {"event": "bytepop-event-color-rush"}, or the weekly one without it.</summary>
        public static string ChallengeFor(IDictionary<string, object> record, string weekly)
        {
            object value = null;
            record?.TryGetValue("event", out value);
            // AGS challenge codes are always lowercase.
            string code = value?.ToString().Trim().ToLowerInvariant();
            return string.IsNullOrEmpty(code) ? weekly : code;
        }

        /// <summary>
        /// Evaluates progress, then reads the goal, its claim state, its reward label and the event's panel.
        /// Calls back with null on failure.
        /// </summary>
        /// <param name="notFound">Called instead of <paramref name="done"/> when AGS has no such running challenge.</param>
        public void Read(string code, Action<SprintStatus> done, Action notFound = null)
        {
            var challenge = api.GetChallenge();
            var evaluate = new EvaluateChallengeProgressOptionalParameters { ChallengeCodesToEvaluate = new[] { code } };
            challenge.EvaluateChallengeProgress(evaluate, evaluation =>
            {
                if (!active())
                    return;
                if (evaluation.IsError)
                {
                    done(null);
                    return;
                }
                challenge.GetChallengeProgress(code, 0, response =>
                {
                    if (!active())
                        return;
                    if (notFound != null && response.IsError &&
                        (response.Error.Code == ResourceNotFound || response.Error.Code == ErrorCode.NotFound))
                    {
                        notFound();
                        return;
                    }
                    if (response.IsError || response.Value == null)
                    {
                        done(null);
                        return;
                    }
                    ReadGoal(code, response.Value, state =>
                        // Wait for the panel, so the card never changes its art after it appears.
                        EventPanel.Read(api, EventPanel.KeyFor(code, Config.challenge, state.GoalCode), active, panel =>
                        {
                            state.Panel = panel;
                            done(state);
                        }));
                });
            });
        }

        private void ReadGoal(string code, GoalProgressionResponse progress, Action<SprintStatus> done)
        {
            var state = new SprintStatus { Challenge = code, Title = progress.Meta?.Name };
            if (DateTimeOffset.TryParse(progress.Meta?.Period?.EndTime, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal, out var endsAt))
                state.EndsAt = endsAt;

            var goals = (progress.Data ?? Array.Empty<GoalProgressionInfo>())
                .Where(goal => goal?.Goal != null && goal.Status != Retired).ToArray();
            if (goals.Length != 1)
            {
                state.Goal = "No weekly goal is available.";
                done(state);
                return;
            }

            var current = goals[0];
            ApplyText(state, current.Goal);
            state.GoalCode = current.Goal.Code;
            state.GoalStatus = current.Status;
            ApplyProgress(state, current, Config.wins, Config.tiles, Config.yellowPopped, Config.goldPopped);
            state.RewardIds = current.ToClaimRewards?
                .Where(row => !string.IsNullOrEmpty(row.Id) &&
                    (row.Status == ChallengeRewardStatus.Unclaimed || row.Status == ChallengeRewardStatus.GrantFailed))
                .Select(row => row.Id).Distinct().ToArray() ?? Array.Empty<string>();

            // A completed goal with nothing left to claim was either claimed already or never granted: ask.
            bool checkClaimed = !state.CanClaim && !string.IsNullOrEmpty(current.GoalProgressionId) && current.Status == Completed;
            if (!checkClaimed)
            {
                ReadRewardLabel(current.Goal.Rewards, state, done);
                return;
            }
            api.GetChallenge().GetRewards(ChallengeRewardStatus.Claimed, claimed =>
            {
                if (!active())
                    return;
                state.Claimed = !claimed.IsError && (claimed.Value?.Data?.Any(row =>
                    row.ChallengeCode == code && row.GoalProgressionId == current.GoalProgressionId) ?? false);
                ReadRewardLabel(current.Goal.Rewards, state, done);
            });
        }

        /// <summary>
        /// The goal's name becomes the card title and its description the goal line. A goal without a
        /// description keeps the old layout: challenge name as title, goal name as the goal line.
        /// </summary>
        public static void ApplyText(SprintStatus state, ChallengeGoalMeta goal)
        {
            string name = goal?.Name?.Trim(), description = goal?.Description?.Trim();
            if (string.IsNullOrEmpty(description))
            {
                state.Goal = name;
                return;
            }
            if (!string.IsNullOrEmpty(name)) state.Title = name;
            state.Goal = description;
        }

        /// <summary>
        /// Shows progress only for one "statistic ≥ target" requirement on a statistic the game reports
        /// (levels, tiles, yellow or gold). Anything else is left blank rather than guessed.
        /// </summary>
        public static void ApplyProgress(SprintStatus state, GoalProgressionInfo goal, string wins, string tiles,
            string yellow = null, string gold = null)
        {
            var predicates = goal.Goal.RequirementGroups?.SelectMany(group => group.Predicates ?? Array.Empty<ChallengePredicate>()).ToArray();
            if (predicates?.Length > 1 || goal.RequirementProgressions?.Length > 1)
                return;
            var predicate = predicates?.FirstOrDefault();
            var requirement = goal.RequirementProgressions?.FirstOrDefault();

            bool Is(string value, string expected) => string.Equals(value?.Trim(), expected, StringComparison.OrdinalIgnoreCase);
            string metric = requirement?.ParameterName ?? predicate?.ParameterName;
            string kind = requirement?.ParameterType ?? predicate?.ParameterType;
            string matcher = requirement?.Matcher ?? predicate?.Matcher;
            bool isStatistic = Is(kind, "STATISTIC_CYCLE") || Is(kind, "STATISTIC");
            var found = ChallengeMetric.Unknown;
            // An empty code (older deployment file) never matches.
            bool Matches(string code) => !string.IsNullOrWhiteSpace(code) && Is(metric, code.Trim());
            if (Matches(wins)) found = ChallengeMetric.LevelsCompleted;
            else if (Matches(tiles)) found = ChallengeMetric.TilesPopped;
            else if (Matches(yellow)) found = ChallengeMetric.YellowPopped;
            else if (Matches(gold)) found = ChallengeMetric.GoldPopped;
            if (!isStatistic || found == ChallengeMetric.Unknown || !Is(matcher, "GREATER_THAN_EQUAL"))
                return;

            // AGS sends statistic values as numbers with a fraction part; counts are whole, so round down.
            double target = requirement?.TargetValue > 0 ? requirement.TargetValue : predicate?.TargetValue ?? 0;
            double value = requirement?.CurrentValue ?? 0;
            if (double.IsNaN(value) || !(target >= 1 && target <= int.MaxValue && value >= 0 && value <= int.MaxValue))
                return;
            state.Metric = found;
            state.Target = (int)Math.Floor(target);
            state.Progress = (int)Math.Floor(value);
            state.ShowsStars = found == ChallengeMetric.LevelsCompleted;
            state.TracksTiles = found == ChallengeMetric.TilesPopped;
        }

        /// <summary>Builds a label such as "300 coins + Hammer": coin items are summed, other items listed by title.</summary>
        private void ReadRewardLabel(ChallengeReward[] rewards, SprintStatus state, Action<SprintStatus> done)
        {
            var labels = new List<string>();
            long coins = 0;
            Next(0);

            void Next(int index)
            {
                if (index >= (rewards?.Length ?? 0))
                {
                    if (coins > 0)
                        labels.Insert(0, $"{coins} coins");
                    state.RewardLabel = labels.Count > 0 ? string.Join(" + ", labels) : null;
                    done(state);
                    return;
                }
                var reward = rewards[index];
                if (reward?.Type != "ENTITLEMENT" || string.IsNullOrEmpty(reward.ItemId))
                {
                    if (!string.IsNullOrEmpty(reward?.ItemName))
                        labels.Add(reward.ItemName);
                    Next(index + 1);
                    return;
                }
                // Challenge entitlement rewards reference the store item by its SKU.
                ItemLookup.BySku(api, reward.ItemId, item =>
                {
                    if (!active())
                        return;
                    if (item != null && item.itemType == ItemType.COINS && item.targetCurrencyCode == Config.currency &&
                        item.useCount > 0 && reward.Quantity > 0)
                        coins += (long)(item.useCount * (double)reward.Quantity);
                    else if (!string.IsNullOrEmpty(item?.title ?? reward.ItemName))
                        labels.Add(item?.title ?? reward.ItemName);
                    Next(index + 1);
                });
            }
        }

        public void Claim(string[] rewardIds, Action<bool> done) =>
            api.GetChallenge().ClaimReward(rewardIds, result => done(!result.IsError));
    }
}
