using System.Collections;
using Jam.Core;
using UnityEngine;

namespace Jam
{
    // A miniature on the board: moved the way a hand moves one, lifted along an arc, turned toward where it goes, set down.
    public class Figurine : MonoBehaviour
    {
        public const float HopHeight = 0.4f, HopSeconds = 0.35f;
        public Unit Unit;
        public Quaternion Rest = Quaternion.identity;   // the model's own root turn (Blender's axes): looking down +Z
        public bool Busy { get; private set; }

        public IEnumerator HopTo(Vector3 to, float seconds = HopSeconds)
        {
            Busy = true;
            var from = transform.position;
            var flat = new Vector3(to.x - from.x, 0f, to.z - from.z);
            var startRot = transform.rotation;
            var faceRot = flat.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(flat) * Rest : startRot;
            for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(seconds, 1e-3f))
            {
                float k = Mathf.SmoothStep(0f, 1f, t);
                transform.position = Vector3.Lerp(from, to, k) + Vector3.up * (HopHeight * 4f * k * (1f - k) + Mathf.Max(0f, to.y - from.y) * Mathf.Sin(k * Mathf.PI) * 0.5f);
                transform.rotation = Quaternion.Slerp(startRot, faceRot, Mathf.Clamp01(t * 3f));
                yield return null;
            }
            transform.position = to;
            transform.rotation = faceRot;
            Busy = false;
        }
    }
}
