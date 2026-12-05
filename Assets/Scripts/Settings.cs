using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Jam
{
    // What the player has chosen in the settings; kept between launches.
    public static class Settings
    {
        public static float Master, Music, Effects, Ambient, Brightness, CameraSpeed, UiScale, Speed;
        public static bool Window, VSync, Shake, AutoEnd, Hints, UiWhole;
        public static int Fps;                 // 0: no limit
        public static string Resolution = "";  // "": as the system has it
        public static bool Volatile;           // tests: nothing is saved

        static Settings() => Load();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Fresh() { Volatile = false; Load(); }

        static void Walk(System.Func<string, float, float> number, System.Func<string, bool, bool> flag, System.Func<string, string, string> text)
        {
            Master = number("master", 1f); Music = number("music", 1f); Effects = number("effects", 1f); Ambient = number("ambient", 1f);
            Brightness = number("brightness", 0f); CameraSpeed = number("camera", 1f); UiScale = number("uiScale", 1f); Speed = number("speed", 1f);
            Fps = Mathf.RoundToInt(number("fps", 0f));
            Window = flag("window", false); VSync = flag("vsync", true); Shake = flag("shake", true); AutoEnd = flag("autoEnd", true); Hints = flag("hints", true); UiWhole = flag("uiWhole", true);
            Resolution = text("resolution", "");
        }

        const string Key = "jam.";
        static void Load() => Walk((k, d) => PlayerPrefs.GetFloat(Key + k, d), (k, d) => PlayerPrefs.GetInt(Key + k, d ? 1 : 0) == 1, (k, d) => PlayerPrefs.GetString(Key + k, d));

        public static void Reset()
        {
            Walk((_, d) => d, (_, d) => d, (_, d) => d);
            Changed();
        }

        // Call after changing anything: it takes effect at once and is kept.
        public static void Changed()
        {
            Apply();
            if (Volatile) return;
            foreach (var (k, v) in new[] { ("master", Master), ("music", Music), ("effects", Effects), ("ambient", Ambient), ("brightness", Brightness), ("camera", CameraSpeed), ("uiScale", UiScale), ("speed", Speed), ("fps", (float)Fps) }) PlayerPrefs.SetFloat(Key + k, v);
            foreach (var (k, v) in new[] { ("window", Window), ("vsync", VSync), ("shake", Shake), ("autoEnd", AutoEnd), ("hints", Hints), ("uiWhole", UiWhole) }) PlayerPrefs.SetInt(Key + k, v ? 1 : 0);
            PlayerPrefs.SetString(Key + "resolution", Resolution);
            PlayerPrefs.Save();
        }

        public static void Apply()
        {
            AudioListener.volume = Master;
            BattleView.Speed = Speed;
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            Application.targetFrameRate = VSync || Fps == 0 ? -1 : Fps;
            VoidStage.Brighten();
            foreach (var s in Object.FindObjectsByType<CanvasScaler>(FindObjectsInactive.Include)) Ui.Scale(s);
        }

        // The window itself changes only when the player asks for it.
        public static void ApplyScreen()
        {
            if (Application.isEditor) return;
            var mode = Window ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow;
            var p = Resolution.Split('x');
            if (p.Length == 2 && int.TryParse(p[0], out int w) && int.TryParse(p[1], out int h)) Screen.SetResolution(w, h, mode);
            else if (Window) Screen.SetResolution(1600, 900, mode);
            else Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, mode);
        }

        public static List<string> Resolutions() =>
            new[] { "" }.Concat(Screen.resolutions.Where(r => r.width >= 1024).Select(r => r.width + "x" + r.height).Distinct()).ToList();
    }
}
