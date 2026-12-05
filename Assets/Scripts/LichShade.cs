using UnityEngine;

namespace Jam
{
    // The Lich over the table: a giant dark figure beyond the hall's far wall, two green eyes that flare when it speaks.
    // The voice the player hears all run has a body, even before the throne room tells whose it is.
    public class LichShade : MonoBehaviour
    {
        static LichShade current;
        Light[] eyes;
        Vector3 rest;
        float flare;

        public static void Create(LevelView level)
        {
            if (current != null) Destroy(current.gameObject);
            var art = ArtLibrary.Load();
            var model = art != null ? art.Get("Lich") : null;
            if (model == null || level == null) return;
            var map = level.Map;
            var near = level.BoardToWorld(new Jam.Core.Cell(map.Width / 2, 0));
            var far = level.BoardToWorld(new Jam.Core.Cell(map.Width / 2, map.Height - 1));
            var away = far - near; away.y = 0f; away.Normalize();
            var root = new GameObject("LichShade").AddComponent<LichShade>();
            root.transform.SetParent(level.transform, true);
            var body = Instantiate(model, root.transform);
            body.name = "Lich";
            const float Tall = 11f;   // a giant over the table
            var bounds = Bounds(body);
            float k = Tall / Mathf.Max(0.01f, bounds.size.y);
            body.transform.localScale = model.transform.localScale * k;
            body.transform.rotation = Quaternion.LookRotation(-away, Vector3.up) * model.transform.rotation;
            root.transform.position = far + away * 6f + Vector3.down * 3.2f;
            bounds = Bounds(body);
            body.transform.position += root.transform.position - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            // a shade, not a lit figure: almost black, a little of the void's colour
            var dark = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = new Color(0.035f, 0.03f, 0.05f) };
            foreach (var r in body.GetComponentsInChildren<Renderer>()) r.sharedMaterials = System.Array.ConvertAll(r.sharedMaterials, _ => dark);
            // the eyes: where the skull is, a little toward the hall
            bounds = Bounds(body);
            var face = new Vector3(bounds.center.x, bounds.min.y + bounds.size.y * 0.79f, bounds.center.z) - away * bounds.extents.z * 0.9f;
            var side = Vector3.Cross(Vector3.up, away).normalized * bounds.size.y * 0.035f;
            root.eyes = new Light[2];
            for (int i = 0; i < 2; i++)
            {
                var eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(eye.GetComponent<Collider>());
                eye.name = "Eye";
                eye.transform.SetParent(root.transform, true);
                eye.transform.position = face + (i == 0 ? side : -side);
                eye.transform.localScale = Vector3.one * bounds.size.y * 0.022f;
                eye.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = new Color(0.55f, 1f, 0.5f) };
                var l = eye.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(0.5f, 1f, 0.45f);
                l.range = bounds.size.y * 0.25f;
                l.intensity = 2f;
                root.eyes[i] = l;
            }
            root.rest = root.transform.position;
            current = root;
        }

        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        // The Lich speaks: the eyes flare and fade.
        public static void Speak() { if (current != null) current.flare = 1f; }

        void Update()
        {
            flare = Mathf.MoveTowards(flare, 0f, Time.unscaledDeltaTime * 0.6f);
            float t = Time.unscaledTime;
            transform.position = rest + Vector3.up * Mathf.Sin(t * 0.6f) * 0.25f;   // it breathes, slowly
            foreach (var e in eyes)
                if (e != null) e.intensity = 1.6f + 0.4f * Mathf.Sin(t * 1.7f) + 7f * flare;
        }
    }
}
