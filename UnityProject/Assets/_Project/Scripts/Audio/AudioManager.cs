using UnityEngine;
using UnityEngine.Audio;

namespace ScrapBreaker
{
    public sealed class AudioManager : MonoBehaviour
    {
        public AudioMixer mixer;
        public AudioClip[] music, wood, metal, blocked;
        public AudioClip saw, burst, pip, tick, complete, full, appear, select;
        public readonly float[] sliders = {1, 1, .6f, 1};
        public static readonly string[] Bus = {"Music", "SFX", "Ambience", "UI"};

        const float MaxComboPitch = 1.24f;
        const float HitCooldown = .055f;
        const float BlockedCooldown = .18f;
        const float PickupCooldown = .04f;
        const float FullCooldown = .45f;
        const float BurstCooldown = .06f;
        const float CardCooldown = .04f;

        AudioSource hub, ruins, layer, cutting, ui;
        readonly AudioSource[] voices = new AudioSource[16];
        readonly float[] voiceEndTimes = new float[16];
        readonly int[] voicePriorities = new int[16];
        int voice, lastWood = -1, lastMetal = -1, lastLock = -1, coins, coinIndex;
        float hitUntil, blockedUntil, pickupUntil, fullUntil, burstUntil, cardUntil;
        float pickupTime = -1, pickupPitch = 1f, nextCoin, duck, intensity;

        AudioSource Source(string group, AudioClip clip = null)
        {
            var source = gameObject.AddComponent<AudioSource>();
            if (mixer != null)
            {
                var groups = mixer.FindMatchingGroups("Master/" + group);
                if (groups != null && groups.Length > 0) source.outputAudioMixerGroup = groups[0];
            }
            source.playOnAwake = false;
            source.loop = clip != null;
            source.clip = clip;
            return source;
        }

        void Awake()
        {
            for (int i = 0; i < voices.Length; i++) voices[i] = Source("SFX");
            ui = Source("UI");
            ui.ignoreListenerPause = true;
            cutting = Source("SFX", saw);
            if (music != null && music.Length >= 3)
            {
                hub = Source("Music/MusicDuck", music[0]);
                ruins = Source("Music/MusicDuck", music[1]);
                layer = Source("Music/MusicDuck", music[2]);
                layer.volume = ruins.volume = 0;
                double start = AudioSettings.dspTime + .2;
                hub.PlayScheduled(start);
                ruins.PlayScheduled(start);
                layer.PlayScheduled(start);
            }
            var wind = AudioClip.Create("Yard wind", 96000, 1, 24000, false);
            var samples = new float[wind.samples];
            var noise = new System.Random(91);
            float sample = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                sample += ((float)noise.NextDouble() - .5f - sample) * .042f;
                samples[i] = sample * .12f * Mathf.Clamp01(Mathf.Min(i, samples.Length - i) / 800f);
            }
            wind.SetData(samples, 0);
            Source("Ambience", wind).Play();
        }

        void Start()
        {
            for (int i = 0; i < sliders.Length; i++) Volume(i, sliders[i]);
        }

        public void Volume(int index, float value)
        {
            sliders[index] = value;
            if (mixer == null) return;
            float db = value <= .0001f ? -80 : 20 * Mathf.Log10(value * value);
            mixer.SetFloat(Bus[index] + "Volume", db);
        }

        public void Mix(bool home, bool intense, bool quiet, bool running, float heat)
        {
            float dt = Time.unscaledDeltaTime;
            if (hub != null && ruins != null && layer != null)
            {
                hub.volume = Mathf.MoveTowards(hub.volume, home ? 1 : 0, dt / 1.5f);
                ruins.volume = 1 - hub.volume;
                intensity = Mathf.MoveTowards(intensity, intense ? 1 : 0, dt / .8f);
                layer.volume = ruins.volume * intensity;
            }
            duck = Mathf.MoveTowards(duck, quiet ? -8 : 0, dt * 32);
            if (mixer != null) mixer.SetFloat("MusicDuckVolume", duck);
            if (cutting != null)
            {
                cutting.pitch = Mathf.Lerp(.95f, 1.15f, heat);
                if (running && !cutting.isPlaying) cutting.Play();
                if (!running && cutting.isPlaying) cutting.Stop();
            }
            if (coins > 0 && Time.unscaledTime >= nextCoin)
            {
                nextCoin = Time.unscaledTime + .06f;
                float tickPitch = Mathf.Min(MaxComboPitch, 1f + .025f * coinIndex++) * Random.Range(.985f, 1.015f);
                Play(tick, tickPitch, .88f, 1);
                if (--coins == 0) Play(complete, Random.Range(.99f, 1.01f), 1f, 3);
            }
        }

        void Play(AudioClip clip, float pitch = 1f, float volume = 1f, int priority = 1)
        {
            if (clip == null) return;
            float now = Time.unscaledTime;
            int chosen = -1;

            for (int offset = 0; offset < voices.Length; offset++)
            {
                int idx = (voice + offset) % voices.Length;
                if (!voices[idx].isPlaying || now >= voiceEndTimes[idx])
                {
                    chosen = idx;
                    break;
                }
            }

            if (chosen < 0)
            {
                float bestScore = float.PositiveInfinity;
                for (int i = 0; i < voices.Length; i++)
                {
                    float remaining = Mathf.Max(0f, voiceEndTimes[i] - now);
                    float score = voicePriorities[i] * 10f + remaining;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        chosen = i;
                    }
                }
            }

            voice = (chosen + 1) % voices.Length;
            var source = voices[chosen];
            source.Stop();
            source.loop = false;
            source.pitch = Mathf.Clamp(pitch, .5f, 1.5f);
            source.volume = Mathf.Clamp01(volume);
            source.clip = clip;
            source.Play();

            float estDuration = clip.length / Mathf.Max(.5f, source.pitch);
            voiceEndTimes[chosen] = now + estDuration;
            voicePriorities[chosen] = priority;
        }

        static AudioClip Variant(AudioClip[] clips, ref int last)
        {
            if (clips == null || clips.Length == 0) return null;
            if (clips.Length == 1) { last = 0; return clips[0]; }
            last = (last + Random.Range(1, clips.Length)) % clips.Length;
            return clips[last];
        }

        public void Hit(bool timber, bool locked)
        {
            float now = Time.time;
            if (locked)
            {
                if (now < blockedUntil) return;
                blockedUntil = now + BlockedCooldown;
                Play(Variant(blocked, ref lastLock), Random.Range(.96f, 1.04f), Random.Range(.90f, 1.0f), 1);
                return;
            }
            if (now < hitUntil) return;
            hitUntil = now + HitCooldown;
            if (timber) Play(Variant(wood, ref lastWood), Random.Range(.95f, 1.05f), Random.Range(.92f, 1.0f), 1);
            else Play(Variant(metal, ref lastMetal), Random.Range(.94f, 1.05f), Random.Range(.90f, 1.0f), 1);
        }

        public void Pickup(bool filled)
        {
            float now = Time.time;
            if (now >= pickupUntil)
            {
                pickupUntil = now + PickupCooldown;
                pickupPitch = now - pickupTime > .45f ? 1f : Mathf.Min(MaxComboPitch, pickupPitch + .025f);
                pickupTime = now;
                Play(pip, pickupPitch * Random.Range(.985f, 1.015f), .92f, 1);
            }
            if (filled && now >= fullUntil)
            {
                fullUntil = now + FullCooldown;
                Play(full, Random.Range(.98f, 1.02f), 1f, 2);
            }
        }

        public void Burst(bool heavy)
        {
            float now = Time.time;
            if (now < burstUntil) return;
            burstUntil = now + BurstCooldown;
            float basePitch = heavy ? .86f : 1f;
            Play(burst, basePitch * Random.Range(.96f, 1.04f), 1f, 2);
        }

        public void Sale(int units)
        {
            if (coins == 0) coinIndex = 0;
            coins += units;
        }

        public void Card(bool picked)
        {
            float now = Time.unscaledTime;
            if (now < cardUntil || ui == null) return;
            cardUntil = now + CardCooldown;
            var clip = picked ? select : appear;
            if (clip == null) return;
            ui.pitch = Random.Range(.98f, 1.02f);
            ui.PlayOneShot(clip, .95f);
        }
    }
}
