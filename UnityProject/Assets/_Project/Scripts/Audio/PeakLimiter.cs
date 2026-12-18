using System;

namespace ScrapBreaker
{
    // Estimate peaks at 4x rate with a windowed sinc. Link channels so stereo positioning stays intact.
    public sealed class PeakLimiter
    {
        const int Taps = 12, Channels = 8;
        const float Ceiling = .881f; // -1.1 dB, leaving a small margin for reconstruction.
        readonly float[] history = new float[Channels * Taps * 2];
        readonly float[] weights = new float[3 * Taps];
        readonly float release;
        int cursor, hold;
        float gain = 1f;

        public PeakLimiter(int sampleRate)
        {
            release = 1f - (float)Math.Exp(-1.0 / (.1 * sampleRate));
            for (int phase = 0; phase < 3; phase++)
            {
                float sum = 0;
                for (int i = 0; i < Taps; i++)
                {
                    double x = Math.PI * (i - 5 - .25 * (phase + 1));
                    float tap = (float)(Math.Sin(x) / x * (.5 + .5 * Math.Cos(x / 6)));
                    weights[phase * Taps + i] = tap;
                    sum += tap;
                }
                for (int i = 0; i < Taps; i++) weights[phase * Taps + i] /= sum;
            }
        }

        public void Process(float[] samples, int channels)
        {
            if (channels < 1 || channels > Channels) return;
            for (int frame = 0; frame < samples.Length; frame += channels)
            {
                float peak = Ceiling;
                for (int ch = 0; ch < channels; ch++)
                {
                    int start = ch * Taps * 2 + cursor;
                    float input = samples[frame + ch];
                    history[start] = history[start + Taps] = input;
                    peak = Math.Max(peak, Math.Abs(input));
                    for (int phase = 0; phase < 3; phase++)
                    {
                        float value = 0;
                        for (int i = 0; i < Taps; i++)
                            value += history[start + 1 + i] * weights[phase * Taps + i];
                        peak = Math.Max(peak, Math.Abs(value));
                    }
                    samples[frame + ch] = history[start + 1];
                }
                float target = Ceiling / peak;
                if (target < gain) { gain = target; hold = Taps; }
                else if (hold > 0) hold--;
                else gain = Math.Min(target, gain + (1 - gain) * release);
                for (int ch = 0; ch < channels; ch++) samples[frame + ch] *= gain;
                cursor = (cursor + 1) % Taps;
            }
        }
    }
}
