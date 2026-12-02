using UnityEngine;
using UnityEngine.UI;

namespace Jam
{
    // The little UI over the table (uGUI, legacy text with Unity's built-in font, which covers Cyrillic): the selected hero's
    // actions bottom-left, a message in the middle top ("Ход Мастера…", "Отряд пал"), the end-turn button bottom-right.
    public class Hud : MonoBehaviour
    {
        public Button EndTurn { get; private set; }
        public string Message => message.text;
        Text message, actions;

        public static Hud Create(Transform parent)
        {
            var go = new GameObject("Hud", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false);
            go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            var hud = go.AddComponent<Hud>();
            hud.message = Label(go.transform, "Message", new Vector2(0.5f, 1f), new Vector2(0f, -60f), 40);
            hud.actions = Label(go.transform, "Actions", new Vector2(0f, 0f), new Vector2(220f, 60f), 32);
            hud.EndTurn = MakeButton(go.transform, "Конец хода", new Vector2(1f, 0f), new Vector2(-180f, 70f));
            // one event system for the whole game, not under the level's root: the next level is built before the old root
            // is gone, and would find (and then lose) an event system parented there
            if (UnityEngine.EventSystems.EventSystem.current == null)
                new GameObject("EventSystem", typeof(UnityEngine.EventSystems.EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
            return hud;
        }

        static Font UiFont => Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        static Text Label(Transform parent, string name, Vector2 anchor, Vector2 offset, int size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = anchor;
            rt.anchoredPosition = offset;
            rt.sizeDelta = new Vector2(800f, 80f);
            var t = go.AddComponent<Text>();
            t.font = UiFont;
            t.fontSize = size;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = Palette.Hex("#F2E6CC");
            go.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            return t;
        }

        static Button MakeButton(Transform parent, string text, Vector2 anchor, Vector2 offset)
        {
            var go = new GameObject("EndTurn", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = anchor;
            rt.anchoredPosition = offset;
            rt.sizeDelta = new Vector2(280f, 80f);
            go.GetComponent<Image>().color = Palette.Hex("#3A2A30");
            var label = Label(go.transform, "Label", new Vector2(0.5f, 0.5f), Vector2.zero, 34);
            label.text = text;
            label.color = Palette.Hex("#F2B45A");
            return go.GetComponent<Button>();
        }

        public void Say(string text) => message.text = text;
        public void Actions(string heroName, int left) => actions.text = heroName == null ? "" : $"{heroName}: действий {left}";
    }
}
