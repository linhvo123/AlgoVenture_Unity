using AlgoVenture.Core;
using UnityEngine;

namespace AlgoVenture.Infrastructure.Audio
{
    [DisallowMultipleComponent]
    public sealed class UiAudioService : MonoBehaviour, IAudioService
    {
        private const string VolumeKey = "AlgoVenture.MasterVolume";
        private const float DefaultVolume = .5f;
        private const float SaveDelay = .4f;
        [SerializeField] private AudioSource uiSource;
        [SerializeField] private AudioClip tap;
        [SerializeField] private AudioClip islandSelect;
        [SerializeField] private AudioClip locked;
        [SerializeField] private AudioClip uiOpen;
        [SerializeField] private AudioClip uiClose;
        [SerializeField] private AudioClip soundOn;
        [SerializeField] private AudioClip achievement;
        [SerializeField] private AudioClip aiRecommendation;
        [SerializeField, Range(0, 8)] private float effectsGain = 4f;
        private bool _enabled = true;
        private float _volume = DefaultVolume;
        private float _saveAt = -1f;
#if !UNITY_WEBGL || UNITY_EDITOR
        private MasterAudioGain _masterGain;
#endif

        public bool Enabled
        {
            get => _enabled;
            set
            {
                _enabled = value;
                if (!value && uiSource) uiSource.Stop();
                ApplyVolume();
            }
        }

        public float Volume
        {
            get => _volume;
            set
            {
                float volume = ClampVolume(value);
                if (_volume == volume) return;
                _volume = volume;
                ApplyVolume();
                PlayerPrefs.SetFloat(VolumeKey, volume);
                _saveAt = Time.unscaledTime + SaveDelay;
            }
        }

        private void Awake()
        {
            _volume = ClampVolume(PlayerPrefs.GetFloat(VolumeKey, DefaultVolume));
#if !UNITY_WEBGL || UNITY_EDITOR
            if (GetComponentInChildren<AudioListener>() is { } listener && listener)
                _masterGain = listener.gameObject.AddComponent<MasterAudioGain>();
#endif
            ApplyVolume();
        }

        private void Update()
        {
            if (_saveAt >= 0 && Time.unscaledTime >= _saveAt) SaveVolume();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) SaveVolume();
        }

        private void OnApplicationQuit() => SaveVolume();

        private void SaveVolume()
        {
            if (_saveAt < 0) return;
            PlayerPrefs.Save();
            _saveAt = -1;
        }

        private void ApplyVolume()
        {
            AudioListener.volume = _enabled ? _volume : 0f;
#if !UNITY_WEBGL || UNITY_EDITOR
            if (_masterGain) _masterGain.Gain = 1 + Mathf.InverseLerp(DefaultVolume, 1, _volume);
#endif
        }

        private static float ClampVolume(float value) => float.IsNaN(value) ? DefaultVolume : Mathf.Clamp01(value);

        public void PlayTap() => Play(AudioCue.Tap);

        public void Play(AudioCue cue)
        {
            AudioClip clip = cue switch
            {
                AudioCue.IslandSelect => islandSelect,
                AudioCue.Locked => locked,
                AudioCue.UiOpen => uiOpen,
                AudioCue.UiClose => uiClose,
                AudioCue.SoundOn or AudioCue.Notification => soundOn,
                AudioCue.Achievement => achievement,
                AudioCue.AiRecommendation => aiRecommendation,
                _ => tap
            };
            if (_enabled && uiSource && clip)
                uiSource.PlayOneShot(clip, cue is AudioCue.Achievement or AudioCue.Notification or AudioCue.AiRecommendation ? 1f : effectsGain);
        }
    }
}
