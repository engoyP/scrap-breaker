using UnityEngine;

namespace ScrapBreaker
{
    // Keep allocation and Unity API calls off the audio thread.
    public sealed class MasterCeiling : MonoBehaviour
    {
        volatile PeakLimiter limiter;
        void Awake() => limiter = new PeakLimiter(AudioSettings.outputSampleRate);
        void OnAudioFilterRead(float[] samples, int channels) => limiter?.Process(samples, channels);
    }
}
