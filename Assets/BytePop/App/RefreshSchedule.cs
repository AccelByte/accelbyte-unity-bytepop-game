using System.Collections.Generic;

namespace BytePop
{
    public enum BackendData { Sprint, Assets, Offers, Profile, Progress }

    /// <summary>Remembers when each kind of AGS data was last requested, so tabs do not request it too often.</summary>
    public sealed class RefreshSchedule
    {
        public const float MinimumAge = 5;
        private readonly Dictionary<BackendData, float> requested = new Dictionary<BackendData, float>();

        /// <summary>The repeat interval for a configured value, or null when repeating is turned off.</summary>
        public static float? Interval(float configured) =>
            configured <= 0 ? (float?)null : configured < MinimumAge ? MinimumAge : configured;

        /// <summary>Returns true, and counts the data as requested now, when its last request is at least minAge old.</summary>
        public bool TryStart(BackendData data, float now, float minAge)
        {
            if (requested.TryGetValue(data, out float last) && now - last < minAge)
                return false;
            requested[data] = now;
            return true;
        }

        public void Mark(BackendData data, float now) => requested[data] = now;

        public void Reset() => requested.Clear();
    }
}
