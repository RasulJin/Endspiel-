using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Jam
{
    // Shorthand for building the screens from code out of the pieces in Resources/Ui (Tools/ui_art.py): stone, iron, gems. Sizes are in
    // 1920x1080 units.
    public static class Ui
    {
        public static readonly Color Panel = new(0.085f, 0.055f, 0.095f, 0.93f), Inner = new(0.15f, 0.1f, 0.15f, 0.96f), Off = new(1f, 1f, 1f, 0.13f);
        public static readonly Color Gold = Palette.Hex("#F2B45A"), Cream = Palette.Hex("#F2E6CC"), Red = Palette.Hex("#E0483A"), Green = Palette.Hex("#7FC46A"),
                                     Blue = Palette.Hex("#6FC3F0"), Grey = Palette.Hex("#B9ADB6"), Ink = Palette.Hex("#1B1220");
        // Over the 3D scene (warm floors, fire): the same colours, brighter, so they hold against any floor
        public static readonly Color HotRed = Palette.Hex("#FF5A48"), Sky = Palette.Hex("#A8E4FF");
        public static Color OverScene(Color c) => c == Red ? HotRed : c == Blue ? Sky : c == Grey ? Cream : c;

        // A thick dark rim: text that lies on the scene itself reads on any floor.
        public static Text Outlined(Text t, float px = 2f)
        {
            var o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.92f);
            o.effectDistance = new Vector2(px, -px);
            return t;
        }

        public static Font BoldFace => Face("Philosopher-Bold");
        static readonly Dictionary<string, Sprite> icons = new();

        public static Transform Canvas(Transform parent, string name, int order)
        {
            var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false);
            var c = go.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = order;
            var s = go.GetComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            Scale(s);
            if (EventSystem.current == null && UnityEngine.Object.FindAnyObjectByType<EventSystem>() == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
            return go.transform;
        }

        // A window that isn't 16:9: the whole interface fits (smaller), or it keeps its size and its edges may be cut (a setting).
        public static void Scale(CanvasScaler s)
        {
            s.referenceResolution = new Vector2(1920f, 1080f) / Settings.UiScale;
            s.screenMatchMode = Settings.UiWhole ? CanvasScaler.ScreenMatchMode.Expand : CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            s.matchWidthOrHeight = 0.5f;
        }

        // ---- the pieces

        static readonly Dictionary<string, Sprite> pieces = new();

        public static Sprite Piece(string name)
        {
            if (pieces.TryGetValue(name, out var s) && s != null) return s;
            var t = Resources.Load<Texture2D>("Ui/" + name);
            if (t == null) return null;
            float b = name switch { "panel" or "edge" => 56f, "button" or "button_edge" => 24f, "channel" => 16f, "fill" => 12f, _ => 0f };
            return pieces[name] = Sprite.Create(t, new UnityEngine.Rect(0f, 0f, t.width, t.height), Mid, 100f, 0, SpriteMeshType.FullRect, Vector4.one * b);
        }

        // An image of a piece; border: how wide its frame is on the screen (0: it is simply stretched).
        public static Image Art(Transform parent, string name, string piece, Vector2 anchor, Vector2 at, Vector2 size, Color c, float border = 0f, bool clicks = false)
        {
            var i = Box(parent, name, anchor, at, size, c, clicks);
            Dress(i, piece, border);
            return i;
        }

        static void Dress(Image i, string piece, float border)
        {
            i.sprite = Piece(piece);
            if (border <= 0f || i.sprite == null) return;
            i.type = Image.Type.Sliced;
            i.pixelsPerUnitMultiplier = i.sprite.border.x / border;
        }

        // A row of gems in their sockets: show the first n with Light.
        public static Image[] Gems(Transform parent, int n, float y, float step, float size)
        {
            var gems = new Image[n];
            for (int i = 0; i < n; i++)
            {
                var at = new Vector2((i - (n - 1) / 2f) * step, y);
                Art(parent, "Socket", "socket", Mid, at, new Vector2(size, size) * 1.12f, Color.white);
                gems[i] = Art(parent, "Gem", "gem", Mid, at, new Vector2(size, size), Color.clear);
            }
            return gems;
        }

        public static void Light(Image[] gems, int n, Color c) { for (int i = 0; i < gems.Length; i++) gems[i].color = i < n ? c : Color.clear; }

        public static void Divider(Transform parent, Vector2 at, float width, Color c) => Art(parent, "Divider", "divider", Mid, at, new Vector2(width, width / 8f), c);

        public static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 at, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = at;
            rt.sizeDelta = size;
            return rt;
        }

        public static readonly Vector2 Mid = new(0.5f, 0.5f);

        public static Image Box(Transform parent, string name, Vector2 anchor, Vector2 at, Vector2 size, Color c, bool clicks = false)
        {
            var i = Rect(parent, name, anchor, at, size).gameObject.AddComponent<Image>();
            i.color = c;
            i.raycastTarget = clicks;
            return i;
        }

        // A stone panel in an iron frame, with a thin inlaid line of the given colour.
        public static Image Framed(Transform parent, string name, Vector2 anchor, Vector2 at, Vector2 size, Color edge, bool clicks = true)
        {
            float small = Mathf.Min(size.x, size.y), border = small >= 220f ? 34f : small >= 120f ? 26f : 19f;
            var rim = Art(parent, name, "panel", anchor, at, size, Color.white, border, clicks);
            Art(rim.transform, "Edge", "edge", Mid, Vector2.zero, size, edge, border);
            return rim;
        }

        static readonly Dictionary<string, Font> faces = new();
        static Font Face(string name)
        {
            if (faces.TryGetValue(name, out var f) && f != null) return f;
            return faces[name] = Resources.Load<Font>("Fonts/" + name) ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        // A worn plate with a thin iron edge: a row in a panel.
        public static Image Plate(Transform parent, string name, Vector2 anchor, Vector2 at, Vector2 size, Color edge)
        {
            var rim = Art(parent, name, "button", anchor, at, size, Color.white, 9f, true);
            Art(rim.transform, "Edge", "button_edge", Mid, Vector2.zero, size, edge, 9f);
            return rim;
        }

        public static Text Label(Transform parent, Vector2 anchor, Vector2 at, Vector2 size, int font, Color c, string text = "", TextAnchor align = TextAnchor.MiddleCenter, bool bold = false)
        {
            var t = Rect(parent, "Text", anchor, at, size).gameObject.AddComponent<Text>();
            t.font = Face(bold && font >= 44 ? "Forum-Regular" : bold ? "Philosopher-Bold" : "Philosopher-Regular");
            t.fontSize = Mathf.RoundToInt(font * 1.06f);
            if (bold) { var s = t.gameObject.AddComponent<Shadow>(); s.effectColor = new Color(0f, 0f, 0f, 0.75f); s.effectDistance = new Vector2(1.5f, -2f); }
            t.alignment = align;
            t.color = c;
            t.text = text;
            t.raycastTarget = false;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.lineSpacing = 0.95f;
            return t;
        }

        public static Button Button(Transform parent, string name, Vector2 anchor, Vector2 at, Vector2 size, string text, int font, Action click, Color? edge = null)
        {
            float border = size.y >= 80f ? 16f : 12f;
            var rim = Art(parent, name, "button", anchor, at, size, Color.white, border, true);
            Art(rim.transform, "Edge", "button_edge", Mid, Vector2.zero, size, edge ?? Gold, border);
            var t = Label(rim.transform, Mid, new Vector2(0f, 1f), size - new Vector2(30f, 8f), font, edge ?? Gold, text, TextAnchor.MiddleCenter, true);
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 14;
            t.resizeTextMaxSize = t.fontSize;
            var b = Live(rim.gameObject);
            b.onClick.AddListener(() => { Sfx.Play("click"); click?.Invoke(); });
            return b;
        }

        // Makes a panel something to click: it brightens and grows a little under the pointer.
        public static Button Live(GameObject go)
        {
            var b = go.AddComponent<Button>();
            var colours = b.colors;
            colours.normalColor = new Color(0.86f, 0.86f, 0.86f, 1f);
            colours.highlightedColor = Color.white;
            colours.selectedColor = colours.normalColor;
            colours.pressedColor = new Color(0.62f, 0.6f, 0.6f, 1f);
            colours.disabledColor = new Color(0.42f, 0.42f, 0.45f, 0.95f);
            colours.fadeDuration = 0.08f;
            b.colors = colours;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            go.AddComponent<CanvasGroup>();
            go.AddComponent<Lively>();
            return b;
        }

        class Lively : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
        {
            float to = 1f;
            Selectable me;
            CanvasGroup group;
            void Awake() { me = GetComponent<Selectable>(); group = GetComponent<CanvasGroup>(); }
            public void OnPointerEnter(PointerEventData _) => to = 1.035f;
            public void OnPointerExit(PointerEventData _) => to = 1f;
            void OnDisable() { to = 1f; transform.localScale = Vector3.one; }
            void Update()
            {
                bool on = me != null && me.interactable;
                transform.localScale = Vector3.one * Mathf.MoveTowards(transform.localScale.x, on ? to : 1f, Time.unscaledDeltaTime * 0.45f);
                if (group != null) group.alpha = Mathf.MoveTowards(group.alpha, on ? 1f : 0.55f, Time.unscaledDeltaTime * 3f);   // softly: no blinking each move
            }
        }

        // ---- controls for the settings

        public static Slider Slide(Transform parent, string name, Vector2 at, float width, float min, float max, float value, Action<float> changed)
        {
            var rt = Rect(parent, name, Mid, at, new Vector2(width, 44f));
            Box(rt, "Catch", Mid, Vector2.zero, new Vector2(width + 30f, 44f), Color.clear, true);
            Art(rt, "Channel", "channel", Mid, Vector2.zero, new Vector2(width, 24f), Color.white, 8f);
            var area = Rect(rt, "Area", Mid, Vector2.zero, new Vector2(width - 14f, 12f));
            var fill = Art(area, "Fill", "fill", Mid, Vector2.zero, Vector2.zero, Gold, 5f).rectTransform;
            fill.anchorMin = Vector2.zero; fill.anchorMax = Vector2.one;
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            var run = Rect(rt, "Run", Mid, Vector2.zero, new Vector2(width - 14f, 40f));
            var knob = Art(run, "Knob", "gem", Mid, Vector2.zero, new Vector2(40f, 0f), Gold, 0f, true);
            var s = rt.gameObject.AddComponent<Slider>();
            s.fillRect = fill;
            s.handleRect = knob.rectTransform;
            s.targetGraphic = knob;
            s.navigation = new Navigation { mode = Navigation.Mode.None };
            s.minValue = min; s.maxValue = max;
            s.SetValueWithoutNotify(value);
            s.onValueChanged.AddListener(v => changed(v));
            return s;
        }

        // A line to type in. A secret one is never shown: it starts empty and hides what is typed.
        public static InputField Field(Transform parent, string name, Vector2 at, float width, string value, string empty, bool secret, Action<string> done)
        {
            var box = Art(parent, name, "channel", Mid, at, new Vector2(width, 60f), Color.white, 10f, true);
            Text Line(string text, Color c)
            {
                var t = Label(box.transform, Mid, Vector2.zero, new Vector2(width - 44f, 44f), 22, c, text, TextAnchor.MiddleLeft);
                t.supportRichText = false;
                t.horizontalOverflow = HorizontalWrapMode.Wrap;
                t.verticalOverflow = VerticalWrapMode.Truncate;
                return t;
            }
            var hint = Line(empty, Grey);
            var shown = Line("", Cream);
            var f = box.gameObject.AddComponent<InputField>();
            f.textComponent = shown;
            f.placeholder = hint;
            f.contentType = secret ? InputField.ContentType.Password : InputField.ContentType.Standard;
            f.lineType = InputField.LineType.SingleLine;
            f.characterLimit = 400;
            f.customCaretColor = true;
            f.caretColor = Gold;
            f.selectionColor = new Color(0.95f, 0.7f, 0.35f, 0.4f);
            f.navigation = new Navigation { mode = Navigation.Mode.None };
            f.SetTextWithoutNotify(value);
            f.onEndEdit.AddListener(v => done(v));
            return f;
        }

        // Is something being typed? Then the keys mean letters.
        public static bool Typing => EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null && EventSystem.current.currentSelectedGameObject.GetComponent<InputField>() is { isFocused: true };

        // ---- pictures

        public static Sprite Icon(string name)
        {
            if (icons.TryGetValue(name, out var s) && s != null) return s;
            var t = Resources.Load<Texture2D>("Icons/" + name);
            return icons[name] = t == null ? null : Sprite.Create(t, new Rect(0, 0, t.width, t.height), Mid);
        }

        public static Image Picture(Transform parent, Vector2 anchor, Vector2 at, float size, string icon)
        {
            var i = Box(parent, "Icon", anchor, at, new Vector2(size, size), Color.white);
            i.sprite = Icon(icon);
            i.preserveAspect = true;
            if (i.sprite == null) i.color = Off;
            return i;
        }

        public static void Hover(GameObject go, Action enter, Action exit)
        {
            var t = go.AddComponent<EventTrigger>();
            void Add(EventTriggerType type, Action a)
            {
                var e = new EventTrigger.Entry { eventID = type };
                e.callback.AddListener(_ => a());
                t.triggers.Add(e);
            }
            Add(EventTriggerType.PointerEnter, enter);
            Add(EventTriggerType.PointerExit, exit);
        }

        public static void Wipe(Transform t) { foreach (Transform c in t) UnityEngine.Object.Destroy(c.gameObject); }
    }
}
