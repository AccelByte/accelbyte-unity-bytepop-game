using UnityEngine;
using UnityEngine.Audio;

namespace BytePop
{
    public sealed class AudioController : MonoBehaviour
    {
        private const string MusicKey = "BytePop.Music";
        private const string EffectsKey = "BytePop.Effects";
        public AudioLibrary library;
        private readonly AudioSource[] voices = new AudioSource[8];
        private AudioSource music;
        private int nextVoice;
        private int lastCueFrame = -1;
        private float duckUntil;
        private readonly System.Random variation = new System.Random();

        /// <summary>What the player chose, also before the audio is loaded.</summary>
        public static bool EffectsSetting => PlayerPrefs.GetInt(EffectsKey, 1) != 0;

        public bool MusicEnabled { get; private set; }
        public bool EffectsEnabled { get; private set; }

        private void Awake()
        {
            MusicEnabled = PlayerPrefs.GetInt(MusicKey, 1) != 0;
            EffectsEnabled = EffectsSetting;
            if (!FindAnyObjectByType<AudioListener>()) gameObject.AddComponent<AudioListener>();
            music = Loop(library.menuLoop ? library.menuLoop : library.playLoop);
            for (int i = 0; i < voices.Length; i++) voices[i] = Source(library.effects);
        }

        private AudioSource Source(AudioMixerGroup group)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.outputAudioMixerGroup = group;
            return source;
        }

        private AudioSource Loop(AudioClip clip)
        {
            var source = Source(library.music);
            source.clip = clip;
            source.loop = true;
            source.volume = 0;
            return source;
        }

        public event System.Action SettingsApplied;
        public event System.Action<BytePopSettings> Edited;
        public BytePopSettings Current => new BytePopSettings { musicEnabled = MusicEnabled, soundEffectsEnabled = EffectsEnabled };

        public void SetMusic(bool enabled)
        {
            var value = Current;
            value.musicEnabled = enabled;
            Edit(value);
        }

        public void SetEffects(bool enabled)
        {
            var value = Current;
            value.soundEffectsEnabled = enabled;
            Edit(value);
        }

        private void Edit(BytePopSettings value)
        {
            if (Edited != null) Edited(value);
            else
            {
                Apply(value);
                PlayerPrefs.Save();
            }
        }

        public void Apply(BytePopSettings value)
        {
            MusicEnabled = value.musicEnabled;
            EffectsEnabled = value.soundEffectsEnabled;
            if (!EffectsEnabled)
                foreach (var voice in voices) voice.Stop();
            PlayerPrefs.SetInt(MusicKey, MusicEnabled ? 1 : 0);
            PlayerPrefs.SetInt(EffectsKey, EffectsEnabled ? 1 : 0);
            SettingsApplied?.Invoke();
        }

        private void Update()
        {
            float gain = MusicEnabled ? library.musicVolume : 0;
            if (Time.unscaledTime < duckUntil) gain *= .35f;
            Fade(music, gain);
        }

        private static void Fade(AudioSource source, float target)
        {
            if (!source.clip || source.volume == target) return;
            if (target > 0 && !source.isPlaying) source.Play();
            source.volume = Mathf.MoveTowards(source.volume, target, Time.unscaledDeltaTime * .45f);
            if (source.volume == 0) source.Stop();
        }

        public void Play(SoundEffect effect)
        {
            if (!EffectsEnabled || AudioListener.pause) return;
            if (effect == SoundEffect.Click && lastCueFrame == Time.frameCount) return;
            foreach (var cue in library.cues)
            {
                if (cue.effect != effect || !cue.clip) continue;
                var voice = voices[nextVoice];
                nextVoice = (nextVoice + 1) % voices.Length;
                voice.clip = cue.clip;
                voice.volume = cue.volume;
                voice.pitch = cue.pitch;
                if (effect == SoundEffect.Pop || effect == SoundEffect.Cascade)
                    voice.pitch *= .94f + (float)variation.NextDouble() * .12f;
                if (effect == SoundEffect.Win || effect == SoundEffect.Lose || effect == SoundEffect.Claim)
                    duckUntil = Time.unscaledTime + cue.clip.length;
                lastCueFrame = Time.frameCount;
                voice.Play();
                return;
            }
        }

        private void OnApplicationPause(bool paused) => AudioListener.pause = paused;
        private void OnDestroy() => AudioListener.pause = false;
    }
}
