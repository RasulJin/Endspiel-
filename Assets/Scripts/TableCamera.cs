using UnityEngine;
using UnityEngine.InputSystem;

namespace Jam
{
    // Looks down at the table from the player's side (-Z) at Pitch, as far back as keeps the whole map in view at the screen's
    // aspect; the wheel zooms in to MinZoom of that distance.
    public class TableCamera : MonoBehaviour
    {
        public const float Pitch = 55f, Fov = 40f, MinZoom = 0.6f, Margin = 0.92f;
        public Bounds Board;
        Camera cam;
        float zoom = 1f;

        void Awake() => cam = GetComponent<Camera>();

        // The distance from the map's centre at which all four corners of a w x d map fit (the formula of AshenGambit's
        // CameraRig.Fit, for a rectangle).
        public static float FitDistance(Bounds board, float vFovDeg, float aspect, float pitchDeg)
        {
            var rot = Quaternion.Euler(pitchDeg, 0f, 0f);
            Vector3 fwd = rot * Vector3.forward, up = rot * Vector3.up, right = rot * Vector3.right;
            float tanV = Mathf.Tan(vFovDeg * 0.5f * Mathf.Deg2Rad) * Margin, tanH = tanV * aspect;
            float d = 0f, hx = board.extents.x, hz = board.extents.z;
            for (int i = 0; i < 4; i++)
            {
                var c = new Vector3(i % 2 == 0 ? -hx : hx, 0f, i < 2 ? -hz : hz);
                float depth = Vector3.Dot(c, fwd);
                d = Mathf.Max(d, Mathf.Abs(Vector3.Dot(c, right)) / tanH - depth, Mathf.Abs(Vector3.Dot(c, up)) / tanV - depth);
            }
            return d;
        }

        public void Snap()
        {
            if (cam == null) cam = GetComponent<Camera>();
            cam.fieldOfView = Fov;
            var rot = Quaternion.Euler(Pitch, 0f, 0f);
            float d = FitDistance(Board, Fov, cam.aspect, Pitch) * zoom;
            transform.SetPositionAndRotation(Board.center - rot * Vector3.forward * d, rot);
        }

        void LateUpdate()
        {
            float scroll = Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f;
            if (scroll != 0f) zoom = Mathf.Clamp(zoom - Mathf.Sign(scroll) * 0.05f, MinZoom, 1f);
            Snap();
        }
    }
}
