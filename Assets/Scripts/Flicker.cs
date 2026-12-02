using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Jam
{
    // A fire's light: its brightness wanders up to +-15 % round the level it starts at (Level), at 6-9 Hz, never the same
    // twice (Unity's Perlin noise read along a slanted line, so its period never comes round); each fire's rate and phase come
    // from where it stands, so the game's random stream is left alone. It also keeps art-style's rule that only the two
    // fires nearest the camera cast shadows, as the camera goes round the board.
    [RequireComponent(typeof(Light))]
    public class Flicker : MonoBehaviour
    {
        public const float Swing = 0.15f, MinHz = 6f, MaxHz = 9f;
        public const int Shadowed = 2;
        public const float Hysteresis = 1.5f; // a fire that casts shadows keeps them until another is this much (m) nearer
        static readonly List<Flicker> lit = new();
        static int shadowsPicked = -1;

        public float Level { get; private set; }
        Light lamp;
        float hz, seed;

        void Awake()
        {
            lamp = GetComponent<Light>();
            Level = lamp.intensity;
            var p = transform.position;
            float h = Mathf.Abs(Mathf.Sin(p.x * 12.9898f + p.z * 78.233f) * 43758.5453f) % 1f; // a hash of where it stands
            hz = Mathf.Lerp(MinHz, MaxHz, h);
            seed = h * 997f % 200f;
        }

        void OnEnable() => lit.Add(this);
        void OnDisable() => lit.Remove(this);

        void Update()
        {
            float t = Time.time * hz;
            float wobble = Mathf.Clamp((Mathf.PerlinNoise(seed + t * 0.6180339f, t) - 0.5f) * 2.6f, -1f, 1f); // Perlin keeps to ~0.1..0.9
            lamp.intensity = Level * (1f + Swing * wobble);
            var eye = Camera.main;
            if (eye != null && shadowsPicked != Time.frameCount)
            {
                shadowsPicked = Time.frameCount;
                ShadowNearest(lit.Select(f => f.lamp), eye.transform.position);
            }
        }

        // The `Shadowed` lights nearest the eye cast soft shadows, the rest none; one already casting them counts Hysteresis m
        // nearer, so two fires at about the same distance (mid-turn, on the flyby) don't swap their shadows back and forth.
        public static void ShadowNearest(IEnumerable<Light> lights, Vector3 eye)
        {
            int i = 0;
            foreach (var l in lights.OrderBy(l => Vector3.Distance(l.transform.position, eye) - (l.shadows != LightShadows.None ? Hysteresis : 0f)))
                l.shadows = i++ < Shadowed ? LightShadows.Soft : LightShadows.None;
        }
    }
}
