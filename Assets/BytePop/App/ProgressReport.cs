using System;
using System.Collections;
using UnityEngine;
using BytePop.AGS.Engagement;
using BytePop.AGS.Storage;

namespace BytePop
{
    public static class ProgressReport
    {
        public static IEnumerator Submit(IProgressStatistics stats, Func<bool> save, string code,
            PendingStatistic entry, Action<bool> done)
        {
            // If a response is lost, only a matching server marker proves acceptance.
            if (entry.submitted)
            {
                bool read = false, accepted = false;
                stats.HasUpdate(code, entry.id, found => { accepted = found; read = true; });
                yield return new WaitUntil(() => read);
                done(accepted);
                yield break;
            }

            // A win has a level. Another device may have continued the same board and reported it already.
            if (entry.level > 0)
            {
                bool read = false, counted = false;
                stats.HasUpdate(code, entry.id, found => { counted = found; read = true; });
                yield return new WaitUntil(() => read);
                if (counted)
                {
                    entry.expectedReward = 0;
                    done(true);
                    yield break;
                }
            }

            entry.submitted = true;
            if (!save()) { entry.submitted = false; done(false); yield break; }
            StatSubmission? result = null;
            stats.Increment(code, entry.amount, entry.id, outcome => result = outcome);
            yield return new WaitUntil(() => result.HasValue);
            if (result == StatSubmission.Rejected)
            {
                entry.submitted = false;
                save();
            }
            done(result == StatSubmission.Accepted);
        }
    }

    public sealed class SprintClaim
    {
        public bool Busy { get; private set; }

        public bool TryStart(SprintStatus status)
        {
            if (Busy || status?.CanClaim != true) return false;
            Busy = true;
            return true;
        }

        public string Finish(SprintStatus readBack, bool responseSucceeded)
        {
            Busy = false;
            if (readBack?.Claimed == true) return null;
            return responseSucceeded ? "Reward status is updating. Refresh to check."
                : "The claim could not be confirmed. Refresh to check.";
        }
    }
}
