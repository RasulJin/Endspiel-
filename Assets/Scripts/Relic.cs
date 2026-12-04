using Jam.Core;
using UnityEngine;

namespace Jam
{
    // What a fallen figure leaves: a small golden likeness of it, turning over its cell in its own light.
    public class Relic : MonoBehaviour
    {
        public Kind Kind { get; private set; }
        Transform body;

        public static Relic Create(LevelView level, Kind kind, Vector3 at)
        {
            var r = new GameObject("Relic " + kind).AddComponent<Relic>();
            r.transform.SetParent(level.transform, false);
            r.transform.position = at;
            r.Kind = kind;
            var go = level.Put(kind + "White", at);
            if (go != null)
            {
                go.transform.SetParent(r.transform, true);
                go.transform.localScale *= 0.95f;
                var gold = new MaterialPropertyBlock();
                gold.SetColor("_BaseColor", new Color(1.5f, 1.1f, 0.4f));
                foreach (var m in go.GetComponentsInChildren<Renderer>()) m.SetPropertyBlock(gold);
                r.body = go.transform;
            }
            var lamp = new GameObject("Light").AddComponent<Light>();
            lamp.transform.SetParent(r.transform, false);
            lamp.transform.localPosition = Vector3.up * 0.8f;
            lamp.color = Palette.Hex("#FFC860");
            lamp.range = 1.8f;
            lamp.intensity = 1.6f;
            return r;
        }

        void Update()
        {
            if (body == null) return;
            body.Rotate(0f, 60f * Time.deltaTime, 0f, Space.World);
            body.localPosition = Vector3.up * (0.25f + 0.06f * Mathf.Sin(Time.time * 2f));
        }
    }
}
