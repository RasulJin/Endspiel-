using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Jam
{
    // Small effects made of glowing shapes: bolts, flashes, bursts of sparks, rings.
    public partial class Fx : MonoBehaviour
    {
        public static Fx Create(Transform parent)
        {
            var f = new GameObject("Fx").AddComponent<Fx>();
            f.transform.SetParent(parent, false);
            return f;
        }

        GameObject Shape(PrimitiveType type, Color c, float glow)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            m.SetColor("_BaseColor", c * glow);
            var r = go.GetComponent<Renderer>();
            r.material = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        Light Lamp(Vector3 at, Color c, float range, float power)
        {
            var l = new GameObject("FxLight").AddComponent<Light>();
            l.transform.SetParent(transform, false);
            l.transform.position = at;
            l.color = c;
            l.range = range;
            l.intensity = power;
            return l;
        }

        public IEnumerator Bolt(Vector3 from, Vector3 to, Color c, float speed = 14f)
        {
            var go = Shape(PrimitiveType.Sphere, c, 3f);
            go.transform.localScale = Vector3.one * 0.2f;
            var lamp = Lamp(from, c, 3.5f, 3f);
            float time = Mathf.Max(0.08f, Vector3.Distance(from, to) / speed);
            for (float t = 0f; t < 1f; t += Time.deltaTime / time)
            {
                go.transform.position = Vector3.Lerp(from, to, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.35f;
                go.transform.localScale = new Vector3(0.2f, 0.2f, 0.2f) * (1f + 0.3f * Mathf.Sin(t * 30f));
                lamp.transform.position = go.transform.position;
                yield return null;
            }
            Destroy(go);
            Destroy(lamp.gameObject);
            Sparks(to, c, 8);
        }

        public void Sparks(Vector3 at, Color c, int n, float power = 2.6f) => StartCoroutine(SparksRun(at, c, n, power));

        IEnumerator SparksRun(Vector3 at, Color c, int n, float power)
        {
            var bits = new GameObject[n];
            var vel = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                bits[i] = Shape(PrimitiveType.Cube, c, 2.4f);
                bits[i].transform.position = at;
                bits[i].transform.localScale = Vector3.one * Random.Range(0.04f, 0.1f);
                vel[i] = new Vector3(Random.Range(-1f, 1f), Random.Range(0.4f, 1.4f), Random.Range(-1f, 1f)) * power;
            }
            for (float t = 0f; t < 0.6f; t += Time.deltaTime)
            {
                for (int i = 0; i < n; i++)
                {
                    vel[i] += Vector3.down * 9f * Time.deltaTime;
                    bits[i].transform.position += vel[i] * Time.deltaTime;
                    bits[i].transform.Rotate(400f * Time.deltaTime, 300f * Time.deltaTime, 0f);
                    bits[i].transform.localScale *= 1f - 1.5f * Time.deltaTime;
                }
                yield return null;
            }
            foreach (var b in bits) Destroy(b);
        }

        // A big blast: a growing ball of light, a ring of sparks, a shaking camera.
        public IEnumerator Blast(Vector3 at, float radius, Color c, TableCamera cam)
        {
            var ball = Shape(PrimitiveType.Sphere, c, 4f);
            ball.transform.position = at;
            var lamp = Lamp(at + Vector3.up, c, radius * 4f, 12f);
            Sparks(at, c, 26, 4.5f);
            Shake(cam, 0.35f, 0.18f * radius);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.4f)
            {
                float s = Mathf.Sin(Mathf.Min(1f, t * 1.4f) * Mathf.PI) * radius * 1.6f;
                ball.transform.localScale = new Vector3(s, s * 0.7f, s);
                lamp.intensity = 12f * (1f - t);
                yield return null;
            }
            Destroy(ball);
            Destroy(lamp.gameObject);
        }

        public void Shake(TableCamera cam, float seconds, float size) { if (cam != null && Settings.Shake) StartCoroutine(ShakeRun(cam.transform, seconds, size)); }

        Vector3 shake;
        IEnumerator ShakeRun(Transform cam, float seconds, float size)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                shake = Random.insideUnitSphere * size * (1f - t / seconds);
                yield return new WaitForEndOfFrame();
                if (cam == null) yield break;
            }
            shake = Vector3.zero;
        }

        // after the camera rig has placed itself
        void LateUpdate() { if (shake != Vector3.zero && Camera.main != null) Camera.main.transform.position += shake; }

        // A beam between two linked units while the link lasts, and the like.
        public GameObject Ring(Vector3 at, Color c, float size)
        {
            var go = Shape(PrimitiveType.Cylinder, c, 2f);
            go.transform.position = at;
            go.transform.localScale = new Vector3(size, 0.01f, size);
            return go;
        }
    }
}
