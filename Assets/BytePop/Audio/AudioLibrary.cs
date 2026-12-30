using UnityEngine;
using UnityEngine.Audio;

namespace BytePop
{
    public enum SoundEffect
    {
        Click, Tab, Open, Close, Pop, Cascade, Invalid, Select, Hammer, Shuffle,
        Goal, Win, Lose, Coins, Purchase, Claim, Error
    }

    [CreateAssetMenu(menuName = "Byte Pop/Audio library")]
    public sealed class AudioLibrary : ScriptableObject
    {
        [System.Serializable]
        public struct Cue
        {
            public SoundEffect effect;
            public AudioClip clip;
            [Range(0, 1)] public float volume;
            [Range(.5f, 2)] public float pitch;
        }

        public AudioMixerGroup music, effects;
        public AudioClip menuLoop, playLoop;
        [Range(0, 1)] public float musicVolume = .22f;
        public Cue[] cues;
    }
}
