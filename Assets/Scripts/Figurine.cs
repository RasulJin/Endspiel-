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
        public const float HopHeight = 0.5f, HopSeconds = 0.35f, Scale = 1.28f;
        public int UnitId;
        public Kind Kind { get; private set; }
        public int ShownHp, MaxHp;
        public bool Dead { get; private set; }
        public Vector3 Head => transform.position + Vector3.up * height;
        GameObject white, black;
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
                white = Add(level, u.Kind + "White", player);
                black = Add(level, u.Kind + "Black", player);
            }
            else white = Add(level, u.Kind.ToString(), false);
            if (white == null) white = Add(level, "Thief", player);
            if (black == null) black = white;
            var b = new Bounds(transform.position, Vector3.zero);
            foreach (var r in white.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            height = Mathf.Max(0.5f, b.max.y - transform.position.y);
            isWhite = u.Kind != Kind.Queen;
            Show();
        }

        GameObject Add(LevelView level, string model, bool player)
        {
            var art = ArtLibrary.Load();
            if (art == null || art.Get(model) == null) return null;
            var go = level.Put(model, transform.position, player ? 180f : 0f);
            go.transform.SetParent(transform, true);
            go.transform.localScale *= Scale;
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
