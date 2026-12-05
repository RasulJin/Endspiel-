using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Jam
{
    // The fight's effects, in the look of the halls' own fire and ash: soft round motes (the Fx shader's Dot) that glow
    // (embers, sparks, magic) or darken (dust, smoke), grown and faded over their short lives. One kind for each blow.
    public partial class Fx
    {
        sealed class Mote
        {
            public Transform T;
            public MeshRenderer R;
            public Vector3 V;
            public float Age, Life, From, To, Fall, Drag;
            public Color C;
            public bool Glow;
        }

        readonly List<Mote> motes = new(), spare = new();
        static Mesh quad;
        Material glowMat, smokeMat;
        MaterialPropertyBlock block;
        public int Live => motes.Count;

        Mote Take(bool glow)
        {
            Mote m;
            if (spare.Count > 0) { m = spare[spare.Count - 1]; spare.RemoveAt(spare.Count - 1); m.T.gameObject.SetActive(true); }
            else
            {
                if (quad == null) { var q = GameObject.CreatePrimitive(PrimitiveType.Quad); quad = q.GetComponent<MeshFilter>().sharedMesh; Destroy(q); }
                var go = new GameObject("Mote", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(transform, false);
                go.GetComponent<MeshFilter>().sharedMesh = quad;
                m = new Mote { T = go.transform, R = go.GetComponent<MeshRenderer>() };
                m.R.shadowCastingMode = ShadowCastingMode.Off;
                m.R.receiveShadows = false;
            }
            glowMat ??= VoidStage.Dot(Color.white, 1f, 0.12f);   // a short soft edge: they live near the floor
            if (smokeMat == null)
            {
                smokeMat = VoidStage.Dot(Color.white, 1f, 0.12f);
                smokeMat.SetFloat("_Additive", 0f);
                smokeMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                smokeMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                smokeMat.SetFloat("_Softness", 1f);
            }
            m.R.sharedMaterial = glow ? glowMat : smokeMat;
            m.Glow = glow;
            m.Age = 0f;
            motes.Add(m);
            return m;
        }

        // One mote: where, how it moves, how big from birth to death, for how long, how fast it falls (negative: rises).
        void Spawn(Vector3 at, Vector3 v, Color c, float from, float to, float life, bool glow, float fall = 0f, float drag = 0f)
        {
            var m = Take(glow);
            m.T.position = at;
            m.V = v; m.C = c; m.From = from; m.To = to; m.Life = Mathf.Max(0.05f, life / BattleView.Speed); m.Fall = fall; m.Drag = drag;
            Draw(m, 0f);
        }

        void Draw(Mote m, float k)
        {
            block ??= new MaterialPropertyBlock();
            float fade = m.Glow ? (1f - k) * (1f - k) : Mathf.Sin(Mathf.Min(1f, k * 1.25f) * Mathf.PI) * 0.85f;
            var c = m.C;
            block.SetColor("_Color", new Color(c.r, c.g, c.b, c.a * fade));
            block.SetFloat("_Intensity", m.Glow ? 3f : 1f);
            m.R.SetPropertyBlock(block);
            m.T.localScale = Vector3.one * Mathf.Lerp(m.From, m.To, k);
        }

        void Update()
        {
            var cam = Camera.main;
            float dt = Time.deltaTime;
            for (int i = motes.Count - 1; i >= 0; i--)
            {
                var m = motes[i];
                m.Age += dt;
                if (m.Age >= m.Life) { m.T.gameObject.SetActive(false); motes.RemoveAt(i); spare.Add(m); continue; }
                m.V += Vector3.down * m.Fall * dt;
                m.V *= 1f - Mathf.Clamp01(m.Drag * dt);
                m.T.position += m.V * dt;
                if (cam != null) m.T.rotation = cam.transform.rotation;
                Draw(m, m.Age / m.Life);
            }
        }

        static Vector3 Around(float spread) { var r = Random.insideUnitCircle * spread; return new Vector3(r.x, 0f, r.y); }

        // ---- the pieces effects are made of

        public void Embers(Vector3 at, Color c, int n, float speed, float size = 0.14f, float life = 0.55f, float fall = 6f)
        {
            for (int i = 0; i < n; i++)
            {
                var d = Random.onUnitSphere; d.y = Mathf.Abs(d.y) * 0.9f + 0.25f;
                Spawn(at, d * speed * Random.Range(0.5f, 1f), c, size * Random.Range(0.7f, 1.3f), 0f, life * Random.Range(0.7f, 1.2f), true, fall, 1.5f);
            }
        }

        public void Dust(Vector3 at, Color c, int n, float spread, float size = 0.5f, float life = 0.9f)
        {
            for (int i = 0; i < n; i++)
            {
                var off = Around(spread);
                Spawn(at + off + Vector3.up * 0.1f, off.normalized * Random.Range(0.4f, 1.2f) + Vector3.up * Random.Range(0.2f, 0.7f), c, size * 0.5f, size * Random.Range(1f, 1.6f), life * Random.Range(0.8f, 1.2f), false, -0.3f, 2.5f);
            }
        }

        public void Flash(Vector3 at, Color c, float size, float life = 0.22f) => Spawn(at, Vector3.zero, c, size * 0.4f, size, life, true);

        // A ring that runs out along the floor.
        public void Wave(Vector3 at, Color c, float radius, int n = 24, bool glow = true, float life = 0.45f)
        {
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Spawn(at + d * 0.2f + Vector3.up * 0.12f, d * radius / life * 1.1f, c, glow ? 0.26f : 0.55f, glow ? 0.08f : 0.9f, life, glow, 0f, 1.2f);
            }
        }

        public void Rising(Vector3 at, Color c, int n, float spread, float height, float life = 1f, float size = 0.14f)
        {
            for (int i = 0; i < n; i++)
                Spawn(at + Around(spread) + Vector3.up * Random.Range(0f, 0.6f), Vector3.up * height / life * Random.Range(0.6f, 1.2f), c, size, size * 0.2f, life * Random.Range(0.6f, 1.1f), true, 0f, 0.6f);
        }

        // ---- the effects

        // A blade's sweep across the target, then sparks and a little dust where it bit.
        public IEnumerator Slash(Vector3 from, Vector3 at, Color c)
        {
            var dir = at - from; dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
            dir.Normalize();
            var side = Vector3.Cross(Vector3.up, dir);
            var mid = at + Vector3.up * 0.75f;
            const int N = 11;
            for (int i = 0; i < N; i++)
            {
                float k = i / (N - 1f), a = Mathf.Lerp(-1.1f, 1.1f, k);
                var p = mid + side * Mathf.Sin(a) * 0.55f + Vector3.up * (Mathf.Cos(a) * 0.45f - 0.2f) - dir * 0.15f;
                Spawn(p, dir * 0.6f, c, 0.42f * (1f - 0.6f * Mathf.Abs(k - 0.5f)), 0.04f, 0.3f, true);
                if (i % 3 == 2) yield return null;
            }
            Embers(mid, c, 12, 3.2f, 0.12f, 0.5f);
            Dust(at, DustColour, 3, 0.25f, 0.35f, 0.6f);
        }

        // A heavy charge lands: the floor shakes up a ring of dust.
        public void Slam(Vector3 at, Color c)
        {
            Wave(at, DustColour, 1.1f, 14, false, 0.55f);
            Embers(at + Vector3.up * 0.5f, c, 12, 3.6f, 0.08f, 0.5f);
        }

        public static readonly Color DustColour = new(0.36f, 0.29f, 0.3f, 0.7f), SmokeColour = new(0.12f, 0.08f, 0.11f, 0.8f);

        // A magic bolt: a glowing core with a tail of fading motes; a ring of light where it strikes.
        public IEnumerator Orb(Vector3 from, Vector3 to, Color c, float speed = 14f)
        {
            float time = Mathf.Max(0.1f, Vector3.Distance(from, to) / speed);
            var lamp = Lamp(from, c, 2.5f, 1.4f);
            for (float t = 0f; t < 1f; t += Time.deltaTime / time)
            {
                var p = Vector3.Lerp(from, to, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.35f;
                Spawn(p, Random.insideUnitSphere * 0.3f, c, 0.34f, 0.04f, 0.28f, true);
                Spawn(p, Vector3.zero, Color.Lerp(c, Color.white, 0.6f), 0.18f, 0.12f, 0.06f, true);
                lamp.transform.position = p;
                yield return null;
            }
            Destroy(lamp.gameObject);
            Flash(to, c, 0.9f);
            Wave(to - Vector3.up * 0.5f, c, 0.8f, 14);
            Embers(to, c, 10, 2.6f, 0.07f);
        }

        // An arrow: a dark shaft in a low arc, a pale streak behind it, splinters where it lands.
        public IEnumerator Arrow(Vector3 from, Vector3 to, Color c, float speed = 20f)
        {
            var shaft = Shape(PrimitiveType.Cube, new Color(0.23f, 0.16f, 0.12f), 1f);
            shaft.transform.localScale = new Vector3(0.035f, 0.035f, 0.5f);
            float time = Mathf.Max(0.08f, Vector3.Distance(from, to) / speed);
            var was = from;
            for (float t = 0f; t < 1f; t += Time.deltaTime / time)
            {
                var p = Vector3.Lerp(from, to, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.5f;
                if ((p - was).sqrMagnitude > 1e-6f) shaft.transform.rotation = Quaternion.LookRotation(p - was);
                shaft.transform.position = p;
                Spawn(p, Vector3.zero, c, 0.1f, 0.02f, 0.2f, true);
                was = p;
                yield return null;
            }
            Destroy(shaft);
            Embers(to, new Color(0.75f, 0.6f, 0.45f), 8, 2.4f, 0.06f, 0.4f);
            Dust(to - Vector3.up * 0.5f, DustColour, 3, 0.2f, 0.3f, 0.5f);
        }

        // Fire: a flash, a fireball that rises and turns to smoke, a ring of flame along the floor, embers.
        public IEnumerator Explosion(Vector3 at, float radius, Color fire, TableCamera cam)
        {
            var lamp = Lamp(at + Vector3.up, fire, radius * 4f, 14f);
            Shake(cam, 0.4f, 0.2f * radius);
            Flash(at + Vector3.up * 0.4f, Color.Lerp(fire, Color.white, 0.5f), radius * 2.4f, 0.25f);
            for (int i = 0; i < 18; i++)
                Spawn(at + Around(radius * 0.5f) + Vector3.up * 0.3f, Vector3.up * Random.Range(1f, 2.2f) + Around(1.2f), fire, radius * 0.5f, radius * 0.9f, Random.Range(0.35f, 0.6f), true, -1f, 1.5f);
            Wave(at, fire, radius * 1.15f, 30, true, 0.4f);
            Embers(at + Vector3.up * 0.5f, new Color(1f, 0.7f, 0.35f), 30, 5f, 0.1f, 0.9f);
            for (float t = 0f; t < 1f; t += Time.deltaTime / (0.45f / BattleView.Speed))
            {
                lamp.intensity = 14f * (1f - t) * (1f - t);
                yield return null;
            }
            Destroy(lamp.gameObject);
            for (int i = 0; i < 10; i++)
                Spawn(at + Around(radius * 0.6f) + Vector3.up * Random.Range(0.6f, 1.4f), Vector3.up * Random.Range(0.5f, 1f), SmokeColour, radius * 0.5f, radius * 1.1f, Random.Range(1f, 1.6f), false, -0.2f, 0.8f);
        }

        // Dark magic over the cells it strikes: violet light up from the floor, flecks rising.
        public IEnumerator Curse(Vector3[] cells, Vector3 centre, Color c)
        {
            var lamp = Lamp(centre + Vector3.up, c, 4f, 2.5f);
            foreach (var p in cells)
            {
                Flash(p + Vector3.up * 0.1f, c, 1.3f, 0.35f);
                Rising(p, c, 6, 0.35f, 1.4f, 0.7f, 0.1f);
            }
            for (float t = 0f; t < 1f; t += Time.deltaTime / (0.4f / BattleView.Speed)) { lamp.intensity = 2.5f * (1f - t); yield return null; }
            Destroy(lamp.gameObject);
        }

        // A stomp: dust thrown up all round, the floor's ring.
        public IEnumerator Stomp(Vector3 at, Color c, TableCamera cam)
        {
            Shake(cam, 0.25f, 0.12f);
            Wave(at, DustColour, 1.6f, 18, false, 0.6f);
            Wave(at, c, 1.4f, 16, true, 0.35f);
            Embers(at + Vector3.up * 0.3f, c, 14, 3.5f, 0.08f, 0.5f);
            yield return new WaitForSeconds(0.25f / BattleView.Speed);
        }

        // A light that heals: a glowing ring on the floor and motes rising round the figure.
        public void Mend(Vector3 at, Color c)
        {
            Wave(at, c, 0.6f, 14, true, 0.5f);
            Rising(at, c, 16, 0.35f, 1.8f, 1.1f, 0.1f);
        }

        // Falling: a puff of dust, and ash or a pale wisp going up.
        public void Fall(Vector3 at, Color soul)
        {
            Dust(at, DustColour, 6, 0.35f, 0.55f, 1f);
            Rising(at + Vector3.up * 0.4f, soul, 10, 0.25f, 2.2f, 1.4f, 0.11f);
        }

        // A spell taking hold of a figure: a ring of motes circling its head.
        public IEnumerator Circle(Transform who, Vector3 head, Color c, float seconds = 0.8f)
        {
            const int N = 6;
            for (float t = 0f; t < 1f; t += Time.deltaTime / (seconds / BattleView.Speed))
            {
                var at = head;
                for (int i = 0; i < N; i++)
                {
                    float a = t * 9f + i * Mathf.PI * 2f / N;
                    Spawn(at + new Vector3(Mathf.Cos(a) * 0.38f, 0.05f * Mathf.Sin(a * 2f), Mathf.Sin(a) * 0.38f), Vector3.zero, c, 0.12f, 0.02f, 0.12f, true);
                }
                yield return null;
            }
        }
    }
}
