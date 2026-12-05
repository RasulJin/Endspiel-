using System.Collections;
using System.Collections.Generic;
using Jam.Core;
using UnityEngine;

namespace Jam
{
    // The turn's die (Tools/Blender/dice.py), thrown before the camera: it falls, tumbles, bounces twice and settles with the
    // thrown number on top. One wooden die for both sides; whose throw it is shows in the number's colour. Twenty faces,
    // Defs.DiceFaces.
    public partial class Fx
    {
        static Material dieMat;
        GameObject thrown, number;   // one die on the screen: a new throw takes the last one away
        static Font labelFont;

        public IEnumerator Die(Camera cam, bool mine, int value, float speed)
        {
            var model = cam != null ? ArtLibrary.Load()?.Get("Die") : null;
            if (model == null) yield break;
            // it rides with the camera (its child), close to it at a fixed place on the screen: no wall hides it, no camera
            // move leaves it behind
            const float size = 0.45f;
            var land = cam.transform.InverseTransformPoint(cam.ViewportToWorldPoint(new Vector3(0.76f, 0.19f, 5f)));   // the free band over the points, off the board
            if (thrown != null) Destroy(thrown);
            if (number != null) Destroy(number);
            var up = cam.transform.InverseTransformDirection(Vector3.up);

            var die = thrown = Instantiate(model);
            die.name = "Die";
            // which faces carry which number: where each "N<number>_<face>" sits on the body
            var faces = new Dictionary<int, List<Vector3>>();
            foreach (Transform part in die.GetComponentsInChildren<Transform>())
            {
                var name = part.name.Split('_')[0];
                if (name.Length < 2 || name[0] != 'N' || !int.TryParse(name.Substring(1), out int k)) continue;
                if (!faces.TryGetValue(k, out var list)) faces[k] = list = new List<Vector3>();
                list.Add(die.transform.InverseTransformPoint(part.GetComponent<Renderer>() is { } r ? r.bounds.center : part.position).normalized);
            }
            die.transform.SetParent(cam.transform, false);
            die.transform.localScale = model.transform.localScale * size;
            dieMat ??= Resources.Load<Material>("AshenLitFigure");   // lifted out of the dark like the figures
            if (dieMat != null) foreach (var r in die.GetComponentsInChildren<Renderer>()) r.sharedMaterials = System.Array.ConvertAll(r.sharedMaterials, _ => dieMat);

            // it comes to rest the way a die does: the thrown face up (tipped a little to the camera so it reads), any twist
            var top = (up - Vector3.forward * 1.1f).normalized;
            var face = faces.TryGetValue(value, out var all) ? all[Random.Range(0, all.Count)] : Vector3.up;
            var shown = Quaternion.AngleAxis(Random.Range(0f, 360f), top) * Quaternion.FromToRotation(face, top);
            var from = land + up * 1.6f - Vector3.right * 0.9f;
            var spin = Random.rotationUniform;
            var axis = Random.onUnitSphere;
            Sfx.Play("click", 0.6f);
            float seconds = 0.95f / speed;
            int bounces = 0;
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
            {
                // a fall, then two shrinking hops; turning fast at first, then settling on the thrown face
                float f = t / 0.45f;
                die.transform.localPosition = t < 0.45f ? Vector3.Lerp(from, land, f * f)
                    : land + up * (t < 0.75f ? 0.35f * Mathf.Sin((t - 0.45f) / 0.3f * Mathf.PI) : 0.1f * Mathf.Sin((t - 0.75f) / 0.25f * Mathf.PI));
                float turn = (1f - t) * (1f - t) * 1400f * Time.deltaTime / seconds;
                spin = Quaternion.AngleAxis(turn, axis) * spin;
                die.transform.localRotation = t < 0.7f ? spin : Quaternion.Slerp(spin, shown, Mathf.SmoothStep(0f, 1f, (t - 0.7f) / 0.3f));
                if (t >= 0.45f && bounces == 0 || t >= 0.75f && bounces == 1) { bounces++; Sfx.Play("land", 0.5f); Dust(cam.transform.TransformPoint(land - up * size / 2f), new Color(0.6f, 0.52f, 0.45f, 0.5f), 4, 0.15f, 0.18f, 0.4f); }
                yield return null;
            }
            die.transform.localPosition = land;
            die.transform.localRotation = shown;
            Sfx.Play("coin");
            Flash(die.transform.position, mine ? new Color(1f, 0.85f, 0.5f) : new Color(1f, 0.35f, 0.25f), 0.9f, 0.25f);
            // and the number itself, big above it: a d20's faces are small
            labelFont ??= Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var label = new GameObject("Thrown").AddComponent<TextMesh>();
            number = label.gameObject;
            label.transform.SetParent(die.transform.parent, false);   // the camera: it faces the screen
            label.transform.localPosition = land + Vector3.left * 0.62f + Vector3.up * 0.05f;   // beside the die, on the free band, not over the near row
            label.font = labelFont;
            label.GetComponent<MeshRenderer>().sharedMaterial = labelFont.material;
            label.text = value.ToString();
            label.fontSize = 120;
            label.characterSize = 0.034f;
            label.anchor = TextAnchor.MiddleCenter;
            label.fontStyle = FontStyle.Bold;
            label.color = mine ? new Color(1f, 0.85f, 0.45f) : new Color(1f, 0.35f, 0.28f);   // gold: yours; red: the enemy's
            StartCoroutine(Fade(label.gameObject, 1.3f / speed));
            StartCoroutine(Fade(die, 1.3f / speed));
        }

        // The die rides on the camera, not on the fight: it goes with the fight, or it hangs over the screens between them.
        void OnDestroy() => DropDie();
        public void DropDie() { if (thrown != null) Destroy(thrown); if (number != null) Destroy(number); }

        IEnumerator Fade(GameObject die, float after)
        {
            yield return new WaitForSeconds(after);
            if (die == null) yield break;   // a new throw took it already
            var s = die.transform.localScale;
            for (float t = 0f; t < 1f && die != null; t += Time.deltaTime / 0.25f)
            {
                die.transform.localScale = s * (1f - t);
                yield return null;
            }
            if (die != null) Destroy(die);
        }
    }
}
