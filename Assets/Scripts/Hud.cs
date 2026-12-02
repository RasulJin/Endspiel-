using System.Collections.Generic;
using System.Linq;
using Jam.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Jam
{
    // The UI over the level (uGUI, Unity's built-in font, which covers Cyrillic): a card for each hero bottom-left (name,
    // health and action squares; click it to pick the hero), a message at the top, the end-turn button bottom-right.
    public class Hud : MonoBehaviour
    {
        static readonly Dictionary<string, string> Names = new() { ["warrior"] = "Воин", ["thief"] = "Вор", ["priestess"] = "Жрица" };
        static readonly Color Panel = new(0.09f, 0.06f, 0.1f, 0.88f), Gold = Palette.Hex("#F2B45A"), Cream = Palette.Hex("#F2E6CC"),
                              Red = Palette.Hex("#D8483A"), Off = new(1f, 1f, 1f, 0.12f);

        sealed class Card
        {
            public Image Frame;
            public Image[] Hp, Pips;
        }

        public Button EndTurn { get; private set; }
        public string Message => message.text;
        public int CardCount => cards.Count;
        public int PipsLit(Unit u) => cards[u].Pips.Count(p => p.color == Gold);

        readonly Dictionary<Unit, Card> cards = new();
        Text message;
        Image messagePanel;

        public static Hud Create(Transform parent)
        {
            var go = new GameObject("Hud", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false);
            go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            var hud = go.AddComponent<Hud>();

            hud.messagePanel = Box(go.transform, "MessagePanel", new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(620f, 90f), Panel);
            hud.message = Label(hud.messagePanel.transform, Vector2.zero, new Vector2(600f, 90f), 50, Cream);
            hud.Say("");

            var rim = Box(go.transform, "EndTurn", new Vector2(1f, 0f), new Vector2(-210f, 95f), new Vector2(340f, 110f), Gold);
            var face = Box(rim.transform, "Face", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(330f, 100f), new Color(0.16f, 0.09f, 0.1f));
            face.raycastTarget = false;
            Label(face.transform, Vector2.zero, new Vector2(330f, 100f), 46, Gold).text = "Конец хода";
            hud.EndTurn = rim.gameObject.AddComponent<Button>();

            // one event system for the whole game, not under the level's root: the next level is built before the old root
            // is gone, and would find (and then lose) an event system parented there
            if (UnityEngine.EventSystems.EventSystem.current == null)
                new GameObject("EventSystem", typeof(UnityEngine.EventSystems.EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
            return hud;
        }

        public void Fill(Match match, TableInput input)
        {
            int i = 0;
            foreach (var u in match.Units.Where(u => u.Team == Team.Heroes))
            {
                var hero = u;
                var frame = Box(transform, "Card " + u.Id, Vector2.zero, new Vector2(165f + i * 290f, 110f), new Vector2(270f, 160f), Off);
                var face = Box(frame.transform, "Face", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(260f, 150f), Panel);
                face.raycastTarget = false;
                Label(face.transform, new Vector2(0f, 42f), new Vector2(250f, 60f), 42, Cream).text = Names.GetValueOrDefault(u.Id, u.Id);
                frame.gameObject.AddComponent<Button>().onClick.AddListener(() => { if (hero.Alive) input.ClickCell(hero.Cell); });
                cards[u] = new Card
                {
                    Frame = frame,
                    Hp = Row(face.transform, u.MaxHp, -8f, 28f, 36f),
                    Pips = Row(face.transform, Unit.Actions, -50f, 34f, 46f),
                };
                i++;
            }
            Refresh(null);
        }

        // Health (red) and actions left (gold) of every hero; the picked hero's card is framed in gold.
        public void Refresh(Unit selected)
        {
            foreach (var (u, card) in cards)
            {
                card.Frame.color = u == selected ? Gold : Off;
                for (int i = 0; i < card.Hp.Length; i++) card.Hp[i].color = i < u.Hp ? Red : Off;
                for (int i = 0; i < card.Pips.Length; i++) card.Pips[i].color = u.Alive && i < u.ActionsLeft ? Gold : Off;
            }
        }

        public void Say(string text)
        {
            message.text = text;
            messagePanel.enabled = text.Length > 0;
        }

        static Image[] Row(Transform parent, int n, float y, float size, float step) =>
            Enumerable.Range(0, n).Select(i => Box(parent, "Square", new Vector2(0.5f, 0.5f), new Vector2((i - (n - 1) / 2f) * step, y), new Vector2(size, size), Off)).ToArray();

        static Image Box(Transform parent, string name, Vector2 anchor, Vector2 offset, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.anchoredPosition = offset;
            rt.sizeDelta = size;
            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = name.StartsWith("Card") || name == "EndTurn";
            return image;
        }

        static Text Label(Transform parent, Vector2 offset, Vector2 size, int fontSize, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = offset;
            rt.sizeDelta = size;
            var t = go.AddComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = fontSize;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = color;
            t.raycastTarget = false;
            return t;
        }
    }
}
