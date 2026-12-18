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
        AudioSource hub, ruins, layer, cutting, ui;
        readonly AudioSource[] voices = new AudioSource[16];
        int voice, lastWood = -1, lastMetal = -1, lastLock = -1, coins, coinIndex;
        float blockedUntil, pickupTime = -1, pickupPitch, nextCoin, duck, intensity;

        AudioSource Source(string group, AudioClip clip = null)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.outputAudioMixerGroup = mixer.FindMatchingGroups("Master/" + group)[0];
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
            hub = Source("Music/MusicDuck", music[0]);
            ruins = Source("Music/MusicDuck", music[1]);
            layer = Source("Music/MusicDuck", music[2]);
            layer.volume = ruins.volume = 0;
            double start = AudioSettings.dspTime + .2;
            hub.PlayScheduled(start);
            ruins.PlayScheduled(start);
            layer.PlayScheduled(start);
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
            float db = value <= .0001f ? -80 : 20 * Mathf.Log10(value * value);
            mixer.SetFloat(Bus[index] + "Volume", db);
        }

        public void Mix(bool home, bool intense, bool quiet, bool running, float heat)
        {
            float dt = Time.unscaledDeltaTime;
            hub.volume = Mathf.MoveTowards(hub.volume, home ? 1 : 0, dt / 1.5f);
            ruins.volume = 1 - hub.volume;
            intensity = Mathf.MoveTowards(intensity, intense ? 1 : 0, dt / .8f);
            layer.volume = ruins.volume * intensity;
            duck = Mathf.MoveTowards(duck, quiet ? -8 : 0, dt * 32);
            mixer.SetFloat("MusicDuckVolume", duck);
            cutting.pitch = Mathf.Lerp(.95f, 1.18f, heat);
            if (running && !cutting.isPlaying) cutting.Play();
            if (!running && cutting.isPlaying) cutting.Stop();
            if (coins > 0 && Time.unscaledTime >= nextCoin)
            {
                nextCoin = Time.unscaledTime + .06f;
                Play(tick, Mathf.Min(1.48f, 1 + .04f * coinIndex++));
                if (--coins == 0) Play(complete);
            }
        }

        void Play(AudioClip clip, float pitch = 1)
        {
            var source = voices[voice++ % voices.Length];
            source.pitch = pitch;
            source.clip = clip;
            source.Play();
        }

        static AudioClip Variant(AudioClip[] clips, ref int last)
        {
            last = (last + Random.Range(1, clips.Length)) % clips.Length;
            return clips[last];
        }

        public void Hit(bool timber, bool locked)
        {
            if (locked)
            {
                if (Time.time < blockedUntil) return;
                blockedUntil = Time.time + .18f;
                Play(Variant(blocked, ref lastLock));
            }
            else if (timber) Play(Variant(wood, ref lastWood), Random.Range(.95f, 1.06f));
            else Play(Variant(metal, ref lastMetal), Random.Range(.94f, 1.07f));
        }

        public void Pickup(bool filled)
        {
            pickupPitch = Time.time - pickupTime > .45f ? 1 : Mathf.Min(1.48f, pickupPitch + .04f);
            pickupTime = Time.time;
            Play(pip, pickupPitch);
            if (filled) Play(full);
        }

        public void Burst(bool heavy) => Play(burst, heavy ? .85f : 1);
        public void Sale(int units)
        {
            if (coins == 0) coinIndex = 0;
            coins += units;
        }
        public void Card(bool picked) => ui.PlayOneShot(picked ? select : appear);
    }
}
