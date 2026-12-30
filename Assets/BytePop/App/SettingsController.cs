using System;
using System.Collections.Generic;
using UnityEngine;

namespace BytePop
{
    [Serializable]
    public struct BytePopSettings
    {
        public bool musicEnabled, soundEffectsEnabled;

        public static BytePopSettings Defaults => new BytePopSettings { musicEnabled = true, soundEffectsEnabled = true };

        public Dictionary<string, object> ToFields() => new Dictionary<string, object>
        {
            [nameof(musicEnabled)] = musicEnabled,
            [nameof(soundEffectsEnabled)] = soundEffectsEnabled
        };

        public static BytePopSettings? FromFields(IDictionary<string, object> fields)
        {
            if (fields == null) return null;
            var settings = Defaults;
            if (fields.TryGetValue(nameof(musicEnabled), out var music) &&
                !bool.TryParse(music?.ToString(), out settings.musicEnabled)) return null;
            if (fields.TryGetValue(nameof(soundEffectsEnabled), out var effects) &&
                !bool.TryParse(effects?.ToString(), out settings.soundEffectsEnabled)) return null;
            return settings;
        }
    }

    public interface ISettingsStore
    {
        void ReadSettings(Action<bool, BytePopSettings?> done);
        void WriteSettings(BytePopSettings settings, Action<bool> done);
    }

    // One instance per signed-in session. The local copy also journals unsent edits.
    public sealed class SettingsController : IDisposable
    {
        [Serializable]
        private class Cache
        {
            public BytePopSettings value;
            public bool musicDirty, effectsDirty;
        }

        private readonly ISettingsStore store;
        private readonly Action<BytePopSettings> apply;
        private readonly string key;
        private readonly Cache cache;
        private bool disposed, busy, refreshQueued, loaded;
        private float due = float.PositiveInfinity;
        public bool Pending => cache.musicDirty || cache.effectsDirty;

        public SettingsController(string playerId, ISettingsStore store, Action<BytePopSettings> apply,
            BytePopSettings initial)
        {
            if (string.IsNullOrEmpty(playerId)) throw new ArgumentException(nameof(playerId));
            this.store = store;
            this.apply = apply;
            key = KeyFor(playerId);
            cache = PlayerPrefs.HasKey(key) ? JsonUtility.FromJson<Cache>(PlayerPrefs.GetString(key)) : null;
            cache ??= new Cache { value = initial };
            Save();
            Refresh();
        }

        private static string KeyFor(string playerId) => "BytePop.Settings." + playerId;
        public static void Forget(string playerId) => PlayerPrefs.DeleteKey(KeyFor(playerId));

        private void Save()
        {
            PlayerPrefs.SetString(key, JsonUtility.ToJson(cache));
            apply(cache.value);
            PlayerPrefs.Save();
        }

        public void Change(BytePopSettings value, float now)
        {
            if (disposed || value.Equals(cache.value)) return;
            cache.musicDirty |= value.musicEnabled != cache.value.musicEnabled;
            cache.effectsDirty |= value.soundEffectsEnabled != cache.value.soundEffectsEnabled;
            cache.value = value;
            due = now + .5f;
            Save();
        }

        public void Refresh()
        {
            if (disposed) return;
            if (busy) { refreshQueued = true; return; }
            busy = true;
            loaded = false;
            store.ReadSettings((ok, remote) =>
            {
                if (disposed) return;
                loaded = ok;
                if (ok)
                {
                    if (remote.HasValue)
                    {
                        if (!cache.musicDirty) cache.value.musicEnabled = remote.Value.musicEnabled;
                        if (!cache.effectsDirty) cache.value.soundEffectsEnabled = remote.Value.soundEffectsEnabled;
                    }
                    else cache.musicDirty = cache.effectsDirty = true;
                    if (Pending && float.IsPositiveInfinity(due)) due = 0;
                    Save();
                }
                Finish();
            });
        }

        public void Tick(float now)
        {
            if (disposed || busy || !Pending || float.IsPositiveInfinity(due) || now < due) return;
            due = float.PositiveInfinity;
            if (!loaded) { Refresh(); return; }
            var sent = cache.value;
            busy = true;
            store.WriteSettings(sent, ok =>
            {
                if (disposed) return;
                if (ok)
                {
                    cache.musicDirty &= cache.value.musicEnabled != sent.musicEnabled;
                    cache.effectsDirty &= cache.value.soundEffectsEnabled != sent.soundEffectsEnabled;
                    Save();
                }
                else loaded = false;
                Finish();
            });
        }

        private void Finish()
        {
            busy = false;
            if (!refreshQueued) return;
            refreshQueued = false;
            Refresh();
        }

        public void Dispose() => disposed = true;
    }
}
