using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Jam
{
    // The game's sounds: recordings from Resources/Audio (<name>_1, <name>_2...: one is picked at random, never the same twice
    // running); a name without a recording falls back to a tone made from code.
    public static class Sfx
    {
        static AudioSource source, dry;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Fresh() { ambience = false; quietTill = 0f; Danger = 0f; source = dry = voice = null; recorded.Clear(); last.Clear(); }
        static readonly Dictionary<string, AudioClip> clips = new();
        const int Rate = 44100;

        public static void Play(string name, float volume = 1f)
        {
            if (!Application.isPlaying) return;
            if (source == null)
            {
                var go = new GameObject("Sfx");
                Object.DontDestroyOnLoad(go);
                source = go.AddComponent<AudioSource>();
                go.AddComponent<AudioReverbFilter>().reverbPreset = AudioReverbPreset.Stoneroom;   // everything in the hall rings in the same stone
                var ui = new GameObject("Sfx dry");
                Object.DontDestroyOnLoad(ui);
                dry = ui.AddComponent<AudioSource>();
            }
            if (name is "check" or "blast" or "dark" or "win" or "lose") quietTill = Time.unscaledTime + 2f;
            var from = name == "click" ? dry : source;
            var takes = Takes(name);
            from.pitch = Random.Range(0.96f, 1.04f);
            if (takes.Length > 0)
            {
                int i = Random.Range(0, takes.Length);
                if (takes.Length > 1 && last.TryGetValue(name, out int was) && was == i) i = (i + 1) % takes.Length;
                last[name] = i;
                from.PlayOneShot(takes[i], volume * Gain(name) * Mix(name));
                return;
            }
            if (!clips.TryGetValue(name, out var clip)) clips[name] = clip = Make(name);
            from.PlayOneShot(clip, volume * 0.25f * Mix(name));
        }

        static readonly Dictionary<string, AudioClip[]> recorded = new();
        static readonly Dictionary<string, int> last = new();

        public static AudioClip[] Takes(string name)
        {
            if (recorded.TryGetValue(name, out var t)) return t;
            var list = new List<AudioClip>();
            for (int i = 1; i <= 4; i++) if (Resources.Load<AudioClip>("Audio/" + name + "_" + i) is { } c) list.Add(c);
            return recorded[name] = list.ToArray();
        }

        // how loud each one is in the mix: often-heard ones quiet, rare ones loud
        static float Gain(string name) => name switch { "step" => 0.45f, "click" => 0.18f, "vane" => 0.35f, "wind" => 0.55f, "check" => 0.8f, "blast" => 0.95f, "dark" => 0.7f, "rocks" => 0.30f, "chain" => 0.26f, "whisper" => 0.20f, "drip" => 0.22f, "creak" => 0.30f, _ => 0.65f };

        // The Lich's recorded lines (Resources/Voice/v<hash>, Tools/voice.py makes them), found by the line's own words; a line
        // with no recording stays silent. A new line cuts the one before. Returns how long it speaks (0: silent).
        static AudioSource voice;
        public static float Voice(string line)
        {
            if (!Application.isPlaying || string.IsNullOrWhiteSpace(line)) return 0f;
            var clip = Resources.Load<AudioClip>("Voice/" + VoiceKey(line));
            if (clip == null) return 0f;
            if (voice == null)
            {
                var go = new GameObject("Voice");
                Object.DontDestroyOnLoad(go);
                voice = go.AddComponent<AudioSource>();
                go.AddComponent<AudioReverbFilter>().reverbPreset = AudioReverbPreset.Cave;   // he speaks from the dark of the dungeon itself
            }
            voice.Stop();
            voice.PlayOneShot(clip, Settings.Effects);
            quietTill = Time.unscaledTime + clip.length;   // the music steps back while he speaks
            return clip.length;
        }

        // FNV-1a of the line's UTF-8: the same in Tools/voice.py.
        public static string VoiceKey(string line)
        {
            uint h = 2166136261;
            foreach (byte b in System.Text.Encoding.UTF8.GetBytes(line.Trim())) { h ^= b; h *= 16777619; }
            return "v" + h.ToString("x8");
        }

        static float Mix(string name) => System.Array.IndexOf(Noises, name) >= 0 ? Settings.Ambient : Settings.Effects;

        static bool ambience;

        // The dungeon's own sound under everything: still underground air, fire and music. Once for the whole game.
        public static void Ambience()
        {
            if (ambience || !Application.isPlaying) return;
            ambience = true;
            foreach (var (name, gain) in new[] { ("AirLoop", 0.22f), ("FireLoop", 0.12f), ("MusicLoop", MusicGain) })
            {
                var clip = Resources.Load<AudioClip>("Audio/" + name);
                if (clip == null) continue;
                var go = new GameObject("Ambience " + name);
                Object.DontDestroyOnLoad(go);
                var a = go.AddComponent<AudioSource>();
                a.clip = clip;
                a.loop = true;
                a.volume = gain * (name == "MusicLoop" ? Settings.Music : Settings.Ambient);
                if (name != "MusicLoop") go.AddComponent<Loop>().Gain = gain;
                a.Play();
                if (name == "AirLoop") go.AddComponent<DungeonNoises>();
                if (name == "MusicLoop") { go.AddComponent<MusicDuck>(); go.AddComponent<DangerLayer>(); }
            }
        }

        public static readonly string[] Noises = { "drip", "drip", "drip", "rocks", "chain", "creak", "whisper" };   // drips the most often

        // One sound of the dungeon now and then, somewhere in the dark: one shared timer, so they never pile up.
        class DungeonNoises : MonoBehaviour
        {
            IEnumerator Start()
            {
                while (true)
                {
                    yield return new WaitForSecondsRealtime(Random.Range(9f, 22f));
                    Play(Noises[Random.Range(0, Noises.Length)], Random.Range(0.6f, 1f));
                }
            }
        }

        // Keeps to the volume chosen in the settings.
        class Loop : MonoBehaviour
        {
            public float Gain;
            AudioSource a;
            void Awake() => a = GetComponent<AudioSource>();
            void Update() => a.volume = Gain * Settings.Ambient;
        }

        const float MusicGain = 0.35f;
        public static float Danger;   // 0 calm .. 1 the king in check: the drums under the music, set by the fight

        // Low war drums at 110 beats a minute, made from code, as loud as the danger.
        class DangerLayer : MonoBehaviour
        {
            AudioSource a;
            void Awake()
            {
                a = gameObject.AddComponent<AudioSource>();
                const float beatLen = 60f / 110f;
                a.clip = Build(beatLen * 4f, (t, k) =>
                {
                    int beatNo = (int)(t / beatLen);
                    float p = t - beatNo * beatLen;
                    float drum = Mathf.Sin(2f * Mathf.PI * (44f * p + 0.6f * (1f - Mathf.Exp(-p * 30f)))) * Mathf.Exp(-p * 7f);
                    return drum * (beatNo == 0 ? 1f : 0.65f) + Noise() * 0.12f * Mathf.Exp(-p * 40f);
                });
                a.loop = true;
                a.volume = 0f;
                a.Play();
            }
            void Update() => a.volume = Mathf.MoveTowards(a.volume, Danger * 0.55f * Settings.Music, Time.unscaledDeltaTime * 0.4f);
        }
        static float quietTill;

        // The music steps back while something important sounds.
        class MusicDuck : MonoBehaviour
        {
            AudioSource music;
            void Awake() => music = GetComponent<AudioSource>();
            void Update() => music.volume = Mathf.MoveTowards(music.volume, (Time.unscaledTime < quietTill ? MusicGain * 0.35f : MusicGain * (1f + 0.35f * Danger)) * Settings.Music, Time.unscaledDeltaTime * 0.5f);
        }

        static AudioClip Make(string name) => name switch
        {
            "step" => Build(0.09f, (t, k) => Noise() * 0.5f * Fall(k, 8f) + Tone(t, 110f) * Fall(k, 6f)),
            "click" => Build(0.05f, (t, k) => Tone(t, 900f) * 0.5f * Fall(k, 8f)),
            "hit" => Build(0.22f, (t, k) => Noise() * 0.7f * Fall(k, 9f) + Tone(t, 160f - 90f * k) * Fall(k, 5f)),
            "shot" => Build(0.25f, (t, k) => Tone(t, 900f - 600f * k) * 0.5f * Fall(k, 4f) + Noise() * 0.15f * Fall(k, 4f)),
            "bounce" => Build(0.22f, (t, k) => Tone(t, 1300f + 500f * k) * 0.5f * Fall(k, 5f)),
            "blast" => Build(1.1f, (t, k) => Noise() * Fall(k, 3.5f) + Tone(t, 60f - 25f * k) * 1.2f * Fall(k, 2.5f)),
            "heal" => Build(0.6f, (t, k) => (Tone(t, 523f) + Tone(t, 659f) * Late(k, 0.2f) + Tone(t, 784f) * Late(k, 0.4f)) * 0.3f * Fall(k, 2f)),
            "die" => Build(0.5f, (t, k) => Tone(t, 220f - 160f * k) * 0.7f * Fall(k, 3f) + Noise() * 0.3f * Fall(k, 5f)),
            "spawn" => Build(0.4f, (t, k) => Tone(t, 120f + 180f * k) * 0.5f * Fall(k, 2f) * (0.6f + 0.4f * Mathf.Sin(t * 70f))),
            "status" => Build(0.3f, (t, k) => (Tone(t, 440f) + Tone(t, 554f)) * 0.3f * Fall(k, 3f)),
            "check" => Build(0.7f, (t, k) => (Tone(t, 392f) + Tone(t, 415f)) * 0.5f * Fall(k, 2.2f)),
            "turn" => Build(0.5f, (t, k) => Tone(t, k < 0.4f ? 294f : 440f) * 0.4f * Fall(k, 2f)),
            "coin" => Build(0.3f, (t, k) => Tone(t, k < 0.25f ? 988f : 1319f) * 0.35f * Fall(k, 3f)),
            "door" => Build(0.9f, (t, k) => Noise() * 0.35f * Mathf.Sin(k * Mathf.PI) + Tone(t, 70f) * 0.5f * Fall(k, 1.5f)),
            "vane" => Build(0.07f, (t, k) => Noise() * 0.3f * Fall(k, 10f) + Tone(t, 1500f) * 0.15f * Fall(k, 8f)),
            "win" => Build(1.3f, (t, k) => (Tone(t, 392f) + Tone(t, 494f) * Late(k, 0.15f) + Tone(t, 587f) * Late(k, 0.3f) + Tone(t, 784f) * Late(k, 0.45f)) * 0.28f * Fall(k, 1.6f)),
            "lose" => Build(1.5f, (t, k) => (Tone(t, 220f - 60f * k) + Tone(t, 262f - 70f * k)) * 0.4f * Fall(k, 1.5f)),
            "time" => Build(1f, (t, k) => Tone(t, 1200f - 1000f * k) * 0.35f * Mathf.Sin(k * Mathf.PI)),
            "land" => Build(0.16f, (t, k) => Noise() * 0.45f * Fall(k, 14f) + Tone(t, 90f - 40f * k) * 0.9f * Fall(k, 9f)),
            "heart" => Build(0.5f, (t, k) => Tone(t, 52f) * 1.4f * Thump(t, 0f) + Tone(t, 46f) * 1.1f * Thump(t, 0.2f)),   // lub-dub
            "stand" => Build(1.6f, (t, k) => (Tone(t, 98f) + Tone(t, 147f) * 0.7f + Tone(t, 196f) * 0.4f) * 0.5f * Fall(k, 1.2f) + Noise() * 0.25f * Fall(k, 7f)),
            "queen" => Build(2.2f, (t, k) => (Tone(t, 73f) + Tone(t, 110f) * 0.6f + Tone(t, 103.8f) * 0.5f) * 0.55f * Mathf.Sin(Mathf.Min(1f, k * 4f) * Mathf.PI * 0.5f) * (1f - k) + Tone(t, 880f - 300f * k) * 0.06f * Fall(k, 2f)),
            _ => Build(0.2f, (t, k) => Tone(t, 330f) * 0.3f * Fall(k, 4f)),
        };

        static readonly System.Random rng = new(3);
        static float Noise() => (float)rng.NextDouble() * 2f - 1f;
        static float Tone(float t, float hz) => Mathf.Sin(t * hz * Mathf.PI * 2f);
        static float Fall(float k, float power) => Mathf.Exp(-k * power) * Mathf.Min(1f, k * 60f) * (1f - k);
        static float Late(float k, float from) => k < from ? 0f : 1f;
        static float Thump(float t, float at) => t < at ? 0f : Mathf.Exp(-(t - at) * 22f) * Mathf.Min(1f, (t - at) * 400f);

        static AudioClip Build(float seconds, System.Func<float, float, float> f)
        {
            int n = (int)(Rate * seconds);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(f(i / (float)Rate, i / (float)n), -1f, 1f) * 0.8f;
            var clip = AudioClip.Create("sfx", n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
