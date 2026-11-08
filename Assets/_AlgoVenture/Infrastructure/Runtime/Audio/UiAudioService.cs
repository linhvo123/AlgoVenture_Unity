using AlgoVenture.Core;
using UnityEngine;

namespace AlgoVenture.Infrastructure.Audio
{
    [DisallowMultipleComponent]
    public sealed class UiAudioService : MonoBehaviour, IAudioService
    {
        [SerializeField] private AudioSource uiSource;
        [SerializeField] private AudioClip tap;
        [SerializeField] private AudioClip islandSelect;
        [SerializeField] private AudioClip locked;
        [SerializeField] private AudioClip uiOpen;
        [SerializeField] private AudioClip uiClose;
        [SerializeField] private AudioClip soundOn;
        [SerializeField, Range(0, 8)] private float effectsGain = 4f;
        private bool _enabled = true;
        public bool Enabled { get => _enabled; set { _enabled = value; if (!value && uiSource) uiSource.Stop(); } }

        public void PlayTap() => Play(AudioCue.Tap);

        public void Play(AudioCue cue)
        {
            AudioClip clip = cue switch
            {
                AudioCue.IslandSelect => islandSelect,
                AudioCue.Locked => locked,
                AudioCue.UiOpen => uiOpen,
                AudioCue.UiClose => uiClose,
                AudioCue.SoundOn => soundOn,
                _ => tap
            };
            if (_enabled && uiSource && clip) uiSource.PlayOneShot(clip, effectsGain);
        }
    }
}
