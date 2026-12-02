using System.Collections;
using Jam.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Jam
{
    // The d20 thrown on the floor beside whoever rolls: an icosahedron (dark red, gold-edged look from AshenLit's ink) that
    // tumbles for 0.8 s and lands, with the result over it — gold on a natural 20, red on a 1, "+N = total" when modified.
    // Match decides the throw; this only shows it.
    public class D20View : MonoBehaviour
    {
        public const float TumbleSeconds = 0.8f, HoldSeconds = 0.7f;
        public int LastShown { get; private set; }
        GameObject die;
        TextMesh label;

        static Mesh icosa;

        static Mesh Icosahedron()
        {
            if (icosa != null) return icosa;
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var v = new[]
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            int[] f =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            var verts = new Vector3[f.Length];   // flat-shaded: every face its own three vertices
            var tris = new int[f.Length];
            for (int i = 0; i < f.Length; i++) { verts[i] = v[f[i]].normalized * 0.22f; tris[i] = i; }
            icosa = new Mesh { name = "D20", vertices = verts, triangles = tris };
            icosa.RecalculateNormals();
            icosa.RecalculateBounds();
            return icosa;
        }

        void Ensure()
        {
            if (die != null) return;
            die = new GameObject("D20", typeof(MeshFilter), typeof(MeshRenderer));
            die.transform.SetParent(transform, false);
            die.GetComponent<MeshFilter>().sharedMesh = Icosahedron();
            var m = new Material(Shader.Find("AshenGambit/AshenLit"));
            m.SetColor("_BaseColor", Palette.Hex("#8E2A26"));
            die.GetComponent<MeshRenderer>().sharedMaterial = m;
            var text = new GameObject("Result");
            text.transform.SetParent(transform, false);
            label = text.AddComponent<TextMesh>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.GetComponent<MeshRenderer>().sharedMaterial = label.font.material;
            label.fontSize = 96;
            label.characterSize = 0.03f;
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            die.SetActive(false);
            text.SetActive(false);
        }

        // Throw from `from` to land at `at`, facing the camera with its result; hides again after a moment.
        public IEnumerator Show(Roll roll, Vector3 from, Vector3 at, Camera cam)
        {
            Ensure();
            LastShown = roll.Natural;
            die.SetActive(true);
            var spin = Random.onUnitSphere * 900f;
            for (float t = 0f; t < 1f; t += Time.deltaTime / TumbleSeconds)
            {
                float k = 1f - (1f - t) * (1f - t);
                die.transform.position = Vector3.Lerp(from, at, k) + Vector3.up * (0.22f + Mathf.Abs(Mathf.Sin(k * Mathf.PI * 2.5f)) * 0.6f * (1f - k));
                die.transform.rotation = Quaternion.Euler(spin * (1f - k) * Time.deltaTime) * die.transform.rotation;
                yield return null;
            }
            die.transform.position = at + Vector3.up * 0.22f;
            label.text = roll.Modifier == 0 ? roll.Natural.ToString() : $"{roll.Natural} {(roll.Modifier > 0 ? "+" : "−")}{Mathf.Abs(roll.Modifier)} = {roll.Total}";
            label.color = roll.IsCrit ? Palette.Hex("#FFD24A") : roll.IsFumble ? Palette.Hex("#FF4A3A") : Color.white;
            label.transform.position = at + Vector3.up * 0.9f;
            if (cam != null) label.transform.rotation = Quaternion.LookRotation(label.transform.position - cam.transform.position);
            label.gameObject.SetActive(true);
            yield return new WaitForSeconds(HoldSeconds);
            label.gameObject.SetActive(false);
            die.SetActive(false);
        }
    }
}
