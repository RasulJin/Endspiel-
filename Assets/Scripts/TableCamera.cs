using Jam.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Jam
{
    // Looks down at the table from the player's side (-Z) at Pitch, as far back as keeps Board in view in the part of the
    // screen the UI leaves free. The wheel zooms in to MinZoom of that distance, the right button or the arrows slide the view
    // (clamped to Roam round Board's centre), Q and E turn it round Board's centre in steps of 45 degrees. LookAtDoors lifts the
    // view to the far wall's doors. All of it is damped, and none of it happens while the component is disabled.
    public class TableCamera : MonoBehaviour
    {
        public const float Pitch = 54f, Fov = 40f, MinZoom = 0.55f, MaxZoom = 1.7f, Margin = 0.97f;
        public const float UiBottom = 0.15f, UiTop = 0.16f;   // the share of the screen's height the UI covers, below and above
        const float Damp = 9f, KeySpeed = 7f, YawStep = 45f, DragPixels = 8f, DoorPitch = 24f, DoorSeconds = 1.2f;
        public Bounds Board;
        public Vector2 Roam = new(4f, 3f);   // how far (m, x and z) the view may slide from Board's centre
        public float Yaw { get; private set; }   // where the view is turned to, in degrees
        // The right button is being dragged (not just clicked); still true in the frame it is let go.
        public bool Dragging { get; private set; }
        Camera cam;
        float zoom = 1f, zoomNow = 1f, yawNow, doors, doorsNow, dragged;
        Vector3 pan, panNow, doorsAt;
        float doorsHalf = 6f, ui;   // ui: UiBottom in a framed hall, else nothing is kept free

        void Awake() => cam = GetComponent<Camera>();
        void OnDisable() { Dragging = false; dragged = 0f; }

        // The default view of this hall, and how far the player may slide it. Snap() after it jumps there.
        public void Frame(LevelView level)
        {
            var map = level.Map;
            middle = level.BoardCentre;
            Roam = new Vector2(map.Width / 2f, map.Height / 2f);
            Board = new Bounds(middle, new Vector3(WindowWide, 0f, WindowDeep));
            Focus(level.BoardToWorld(new Cell(map.StartX + map.StartWidth / 2, map.StartY + 3)), true);
            ui = UiBottom;
            zoom = 1f; Yaw = 0f; pan = Vector3.zero; doors = 0f;
            doorsAt = middle + Vector3.forward * map.Height / 2f;
            doorsHalf = 6f;
            if (level.DoorPoints.Count == 0) return;
            var b = new Bounds(level.DoorPoints[0], Vector3.zero);
            foreach (var p in level.DoorPoints) b.Encapsulate(p);
            doorsAt = b.center + Vector3.up * 1.5f;
            doorsHalf = b.extents.x + 2.2f;
        }

        // The view follows the fight: what the player is doing, then what the enemy does. It keeps inside the location.
        const float WindowWide = 13f, WindowDeep = 8.6f;
        Vector3 middle, focus;

        public void Focus(Vector3 at, bool atOnce = false)
        {
            float x = Mathf.Max(0f, Roam.x - WindowWide * 0.46f), z = Mathf.Max(0f, Roam.y - WindowDeep * 0.42f);
            focus = new Vector3(Mathf.Clamp(at.x, middle.x - x, middle.x + x), middle.y, Mathf.Clamp(at.z, middle.z - z + 0.9f, middle.z + z));
            pan = Vector3.zero;
            if (atOnce) { Board.center = focus; panNow = Vector3.zero; }
        }

        // Far enough from the view's middle to be worth moving to.
        public bool Away(Vector3 at) => Mathf.Abs(at.x - focus.x) > WindowWide * 0.3f || Mathf.Abs(at.z - focus.z) > WindowDeep * 0.28f;

        // Lifts and tilts the view to show the far wall with its doors; false: back to the board.
        public void LookAtDoors(bool on) => doors = on ? 1f : 0f;

        // The distance from the map's centre at which all four corners of a w x d map fit (the formula of AshenGambit's
        // CameraRig.Fit, for a rectangle).
        public static float FitDistance(Bounds board, float vFovDeg, float aspect, float pitchDeg, float free = 1f)
        {
            var rot = Quaternion.Euler(pitchDeg, 0f, 0f);
            Vector3 fwd = rot * Vector3.forward, up = rot * Vector3.up, right = rot * Vector3.right;
            float tanV = Mathf.Tan(vFovDeg * 0.5f * Mathf.Deg2Rad) * Margin, tanH = tanV * aspect;
            float d = 0f, hx = board.extents.x, hz = board.extents.z;
            for (int i = 0; i < 4; i++)
            {
                var c = new Vector3(i % 2 == 0 ? -hx : hx, 0f, i < 2 ? -hz : hz);
                float depth = Vector3.Dot(c, fwd);
                d = Mathf.Max(d, Mathf.Abs(Vector3.Dot(c, right)) / tanH - depth, Mathf.Abs(Vector3.Dot(c, up)) / (tanV * free) - depth);
            }
            return d;
        }

        public void Turn(int steps) => Yaw += steps * YawStep;
        public void Zoom(float k) => zoom = Mathf.Clamp(k, MinZoom, MaxZoom);
        public float ZoomLevel => zoom;

        public void Slide(Vector3 by)
        {
            pan += by;
            pan = new Vector3(Mathf.Clamp(pan.x, -Roam.x, Roam.x), 0f, Mathf.Clamp(pan.z, -Roam.y, Roam.y));
        }

        // Where the wheel, the keys and the drag have asked it to be, at once.
        public void Snap()
        {
            zoomNow = zoom; yawNow = Yaw; panNow = pan; doorsNow = doors;
            if (focus != Vector3.zero) Board.center = focus;
            Apply();
        }

        void Apply()
        {
            if (cam == null) cam = GetComponent<Camera>();
            cam.fieldOfView = Fov;
            var rot = Quaternion.Euler(Pitch, yawNow, 0f);
            float top = ui > 0f ? UiTop : 0f;
            float d = FitDistance(Board, Fov, cam.aspect, Pitch, 1f - ui - top) * zoomNow * (1f + 0.16f * Mathf.Abs(Mathf.Sin(2f * yawNow * Mathf.Deg2Rad)));   // a turned board is wider
            // Board's centre sits in the middle of what the UI leaves free: half of it above the screen's middle
            float below = (ui - top) * d * Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad) / Mathf.Sin(Pitch * Mathf.Deg2Rad);
            var look = Board.center + panNow - Quaternion.Euler(0f, yawNow, 0f) * Vector3.forward * below;
            var eye = look - rot * Vector3.forward * d;
            if (doorsNow > 0f)
            {
                float k = Mathf.SmoothStep(0f, 1f, doorsNow);
                float half = Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad) * Margin;
                float far = Mathf.Max(10.5f, doorsHalf / (half * cam.aspect));
                var tilt = Quaternion.Euler(DoorPitch, 0f, 0f);
                var at = doorsAt - Vector3.up * (ui * far * half);
                eye = Vector3.Lerp(eye, at - tilt * Vector3.forward * far, k);
                rot = Quaternion.Slerp(rot, tilt, k);
            }
            transform.SetPositionAndRotation(eye, rot);
        }

        void LateUpdate()
        {
            var mouse = Mouse.current;
            var keys = Keyboard.current;
            float scroll = mouse != null ? mouse.scroll.ReadValue().y : 0f;
            if (scroll != 0f && !BattleView.PointerOverUi(mouse.position.ReadValue())) Zoom(zoom - Mathf.Sign(scroll) * 0.07f * Settings.CameraSpeed);
            var move = Vector2.zero;
            if (mouse == null || (!mouse.rightButton.isPressed && !mouse.rightButton.wasReleasedThisFrame)) { Dragging = false; dragged = 0f; }
            else if (mouse.rightButton.isPressed)
            {
                if (mouse.rightButton.wasPressedThisFrame) { Dragging = false; dragged = 0f; }
                else dragged += mouse.delta.ReadValue().magnitude;
                Dragging = dragged > DragPixels;
                float metre = 2f * Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad) * Vector3.Distance(transform.position, Board.center) / Screen.height;
                if (Dragging) move -= mouse.delta.ReadValue() * metre * Settings.CameraSpeed;
            }
            if (keys != null && !Ui.Typing)
            {
                float step = KeySpeed * Settings.CameraSpeed * Time.unscaledDeltaTime;
                if (keys.leftArrowKey.isPressed) move.x -= step;
                if (keys.rightArrowKey.isPressed) move.x += step;
                if (keys.downArrowKey.isPressed) move.y -= step;
                if (keys.upArrowKey.isPressed) move.y += step;
                if (keys.qKey.wasPressedThisFrame) Turn(1);
                if (keys.eKey.wasPressedThisFrame) Turn(-1);
            }
            if (move != Vector2.zero) Slide(Quaternion.Euler(0f, Yaw, 0f) * new Vector3(move.x, 0f, move.y));
            float k = 1f - Mathf.Exp(-Damp * Time.unscaledDeltaTime);
            zoomNow = Mathf.Lerp(zoomNow, zoom, k);
            yawNow = Mathf.Lerp(yawNow, Yaw, k * 0.6f);
            panNow = Vector3.Lerp(panNow, pan, k);
            if (focus != Vector3.zero) Board.center = Vector3.Lerp(Board.center, focus, k * 0.55f);
            doorsNow = Mathf.MoveTowards(doorsNow, doors, Time.unscaledDeltaTime / DoorSeconds);
            Apply();
        }
    }
}
