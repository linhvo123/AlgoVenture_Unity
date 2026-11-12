using UnityEngine;

namespace AlgoVenture.Infrastructure.Audio
{
#if !UNITY_WEBGL || UNITY_EDITOR
    [RequireComponent(typeof(AudioListener))]
    internal sealed class MasterAudioGain : MonoBehaviour
    {
        internal volatile float Gain = 1;

        private void OnAudioFilterRead(float[] data, int channels)
        {
            float gain = Gain;
            if (gain <= 1) return;

            const float knee = .8f;
            const float headroom = 1 - knee;
            for (int i = 0; i < data.Length; i++)
            {
                float sample = data[i] * gain;
                float magnitude = System.Math.Abs(sample);
                if (magnitude > knee)
                {
                    float excess = magnitude - knee;
                    magnitude = knee + headroom * excess / (headroom + excess);
                }
                data[i] = sample < 0 ? -magnitude : magnitude;
            }
        }
    }
#endif
}
