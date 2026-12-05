using System.Collections;
using System.Collections.Generic;
using Jam.Core;
using UnityEngine;

namespace Jam
{
    // A piece on the board. It moves the way a hand moves a miniature: lifted along an arc and set down. A player's piece has
    // two bodies, white and black, and shows the one of the cell it stands on.
    public class Figurine : MonoBehaviour
    {
        public const float HopHeight = 0.5f, HopSeconds = 0.35f, Scale = 1.28f, PlayerScale = 1.6f;
        public int UnitId;
        public Kind Kind { get; private set; }
        public int ShownHp, MaxHp;
        public bool Dead { get; private set; }
        public Vector3 Head => transform.position + Vector3.up * height;
        GameObject white, black;
        public bool Picked;   // held up off the board while chosen, as a hand lifts a miniature
        float lift;
        static Material figureMat;
        float height = 1.2f;
        bool isWhite;

        public static Figurine Create(LevelView level, Unit u, Vector3 at)
        {
            var go = new GameObject(u.Kind + " " + u.Id);
            go.transform.SetParent(level.transform, false);
            go.transform.position = at;
            var f = go.AddComponent<Figurine>();
            f.UnitId = u.Id;
            f.ShownHp = u.Hp;
            f.MaxHp = u.MaxHp;
            f.Body(level, u);
            return f;
        }

        // The model(s) for the unit's kind: again when a pawn becomes the heir.
        public void Body(LevelView level, Unit u)
        {
            foreach (Transform child in transform) Destroy(child.gameObject);
            Kind = u.Kind;
            MaxHp = u.MaxHp;
            bool player = u.Born == Side.Player;
            if (player || u.Kind == Kind.Queen)
            {
                string kind = u.Kind == Kind.Pawn && u.Slot == 5 ? "Pawn2" : u.Kind.ToString();   // the second pawn is her sister, not her twin
                white = Add(level, kind + "White", player);
                black = Add(level, kind + "Black", player);
            }
            else if (u.Kind == Kind.Algorithm && Resources.Load<GameObject>("Models/Archlich") is { } arch) white = Archlich(level, arch);
            else white = Add(level, Model(u.Kind), false);
            if (white == null) white = Add(level, "Thief", player);
            if (black == null) black = white;
            var b = new Bounds(transform.position, Vector3.zero);
            foreach (var r in white.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            height = Mathf.Max(0.5f, b.max.y - transform.position.y);
            isWhite = u.Kind != Kind.Queen;
            Show();
        }

        // Which model shows a kind, when it isn't the one named after it: the warlock wears the hooded one with the green staff.
        static string Model(Kind k) => k switch
        {
            Kind.Mage => "Necromancer", Kind.Necromancer => "Priestess", Kind.Warden => "Thief", Kind.DeathKnight => "Warrior",
            Kind.ShadowRook => "RookBlack", Kind.ShadowKnight => "KnightBlack", Kind.ShadowBishop => "BishopBlack", Kind.ShadowPawn => "PawnBlack", Kind.Algorithm => "KingBlack",   // your own squad, in black
            _ => k.ToString(),
        };

        // The Archlich has a body of his own (made in Tripo): a head taller than the black king he would otherwise be.
        const float ArchTall = 1.35f, ArchYaw = 180f;
        GameObject Archlich(LevelView level, GameObject arch)
        {
            var king = Add(level, "KingBlack", false);
            float want = king != null ? Box(king).max.y - transform.position.y : 1f;
            if (king != null) DestroyImmediate(king);
            var go = Instantiate(arch, transform);
            go.transform.localPosition = Vector3.zero;
            go.transform.rotation = Quaternion.Euler(0f, ArchYaw, 0f) * arch.transform.rotation;
            var b = Box(go);
            if (b.size.y > 1e-3f) go.transform.localScale *= want * ArchTall / b.size.y;
            go.transform.position += Vector3.up * (transform.position.y - Box(go).min.y);   // feet on the floor
            return go;
        }

        static Bounds Box(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        GameObject Add(LevelView level, string model, bool player)
        {
            var art = ArtLibrary.Load();
            if (art == null || art.Get(model) == null) return null;
            var go = level.Put(model, transform.position, player ? 180f : 0f);
            go.transform.SetParent(transform, true);
            go.transform.localScale *= player ? PlayerScale : Scale;   // the squad stands out: bigger than the enemies
            figureMat ??= Resources.Load<Material>("AshenLitFigure");   // lifted out of the dark: a figure in shade stays readable
            if (figureMat != null) foreach (var r in go.GetComponentsInChildren<Renderer>()) if (r.sharedMaterial != null && r.sharedMaterial.name == "AshenLitVertex") r.sharedMaterials = System.Array.ConvertAll(r.sharedMaterials, _ => figureMat);
            return go;
        }

        void Show()
        {
            if (white == null) return;
            black.SetActive(!isWhite || black == white);
            white.SetActive(isWhite || black == white);
        }

        public void SetColour(bool toWhite)
        {
            if (isWhite == toWhite) return;
            isWhite = toWhite;
            Show();
        }

        void Update()
        {
            lift = Mathf.MoveTowards(lift, Picked ? 0.2f : 0f, Time.unscaledDeltaTime * 1.4f);
            float y = lift + (Picked ? 0.03f * Mathf.Sin(Time.unscaledTime * 3f) : 0f);
            foreach (var body in new[] { white, black }) if (body != null) { var p = body.transform.localPosition; p.y = y / Mathf.Max(1e-3f, transform.lossyScale.y); body.transform.localPosition = p; }
        }

        public IEnumerator HopTo(Vector3 to, float seconds = HopSeconds, float high = HopHeight)
        {
            var from = transform.position;
            for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(seconds, 1e-3f))
            {
                float k = Mathf.SmoothStep(0f, 1f, t);
                transform.position = Vector3.Lerp(from, to, k) + Vector3.up * high * 4f * k * (1f - k);
                yield return null;
            }
            transform.position = to;
        }

        // Slides along the points the way a hand slides a miniature: one run from start to end, easing in and out, lifted a
        // little in the middle, no stop at each cell.
        public IEnumerator Glide(List<Vector3> points, float speed = 3.4f, float lift = 0.1f)
        {
            var path = new List<Vector3> { transform.position };
            path.AddRange(points);
            float total = 0f;
            for (int i = 1; i < path.Count; i++) total += Vector3.Distance(path[i - 1], path[i]);
            if (total < 1e-3f) yield break;
            float seconds = Mathf.Clamp(total / speed, 0.22f, 1.4f);
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
            {
                float s = Mathf.SmoothStep(0f, 1f, t) * total;
                int i = 1;
                for (; i < path.Count - 1; i++) { float d = Vector3.Distance(path[i - 1], path[i]); if (s <= d) break; s -= d; }
                float seg = Vector3.Distance(path[i - 1], path[i]);
                transform.position = Vector3.Lerp(path[i - 1], path[i], seg > 1e-4f ? s / seg : 1f) + Vector3.up * lift * Mathf.Sin(t * Mathf.PI);
                yield return null;
            }
            transform.position = path[path.Count - 1];
        }

        // Lean out toward the target and back.
        public IEnumerator Lunge(Vector3 at, float seconds = 0.26f)
        {
            var home = transform.position;
            var dir = at - home;
            dir.y = 0f;
            var tip = home + dir.normalized * Mathf.Min(0.6f, dir.magnitude * 0.6f);
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
            {
                float k = t < 0.4f ? Mathf.Pow(t / 0.4f, 2f) : 1f - (t - 0.4f) / 0.6f;
                transform.position = Vector3.Lerp(home, tip, k) + Vector3.up * 0.15f * k;
                yield return null;
            }
            transform.position = home;
        }

        // Knocked back from the blow and settling again, flashing white for an instant.
        public IEnumerator Recoil(Vector3 from, float seconds = 0.3f, float push = 0.3f)
        {
            var home = transform.position;
            var dir = home - from;
            dir.y = 0f;
            dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : -transform.forward;
            StartCoroutine(Flash(0.1f));
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
            {
                float k = t < 0.2f ? Mathf.Sin(t / 0.2f * Mathf.PI * 0.5f) : 1f - Mathf.SmoothStep(0f, 1f, (t - 0.2f) / 0.8f);
                transform.position = home + dir * push * k + Vector3.up * 0.05f * k;
                yield return null;
            }
            transform.position = home;
        }

        // White-hot for a blink, in real time: it shows even while the world stands still.
        IEnumerator Flash(float seconds)
        {
            var rs = GetComponentsInChildren<Renderer>();
            var saved = new MaterialPropertyBlock[rs.Length];
            for (int i = 0; i < rs.Length; i++)
            {
                saved[i] = new MaterialPropertyBlock();
                rs[i].GetPropertyBlock(saved[i]);
                var hot = new MaterialPropertyBlock();
                rs[i].GetPropertyBlock(hot);
                hot.SetColor("_BaseColor", new Color(3.2f, 2.9f, 2.6f));
                rs[i].SetPropertyBlock(hot);
            }
            yield return new WaitForSecondsRealtime(seconds);
            for (int i = 0; i < rs.Length; i++) if (rs[i] != null) rs[i].SetPropertyBlock(saved[i]);
        }

        public IEnumerator Shake(float seconds = 0.22f)
        {
            var home = transform.position;
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
            {
                transform.position = home + transform.right * Mathf.Sin(t * 40f) * 0.09f * (1f - t);
                yield return null;
            }
            transform.position = home;
        }

        public IEnumerator Die(float seconds = 0.5f)
        {
            Dead = true;
            var rot = transform.rotation;
            var scale = transform.localScale;
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
            {
                transform.rotation = rot * Quaternion.Euler(Mathf.SmoothStep(0f, 85f, t * 1.6f), 0f, 0f);
                transform.localScale = scale * (t < 0.6f ? 1f : Mathf.Lerp(1f, 0.02f, (t - 0.6f) / 0.4f));
                yield return null;
            }
            gameObject.SetActive(false);
            transform.SetPositionAndRotation(transform.position, rot);
            transform.localScale = scale;
        }

        public IEnumerator Appear(float seconds = 0.35f)
        {
            gameObject.SetActive(true);
            Dead = false;
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
            {
                transform.localScale = Vector3.one * Mathf.Max(0.02f, 1.15f * Mathf.Sin(Mathf.Min(1f, t * 1.1f) * Mathf.PI / 2f));
                yield return null;
            }
            transform.localScale = Vector3.one;
        }

        // Lying down when spent, dim when hidden.
        public void Pose(Unit u)
        {
            var want = Quaternion.Euler(u.Exhausted > 0 ? 70f : u.Stunned > 0 ? 14f : 0f, 0f, 0f);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, 240f * Time.deltaTime);
            if (hidden == u.Cloaked) return;
            hidden = u.Cloaked;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (hidden) { var block = new MaterialPropertyBlock(); block.SetColor("_BaseColor", new Color(0.25f, 0.4f, 0.65f)); r.SetPropertyBlock(block); }
                else r.SetPropertyBlock(null);
            }
        }

        bool hidden;
    }
}
