using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Jam
{
    // Which artificial mind thinks for the enemies, as the player has chosen: Claude, or any other service that speaks the
    // common "chat completions" language, or a model running on this computer. Keys are kept in a file of the player's own
    // computer (never in the project, git or a build) and sent only to the chosen address.
    public static class Brain
    {
        public sealed class Service
        {
            public readonly string Id, Name, Url, Model;
            public Service(string id, string name, string url, string model) { Id = id; Name = name; Url = url; Model = model; }
        }

        // Model: what is asked when the player has named none; "" - it must be named.
        public static readonly Service[] Services =
        {
            new("off", "Враги думают сами", "", ""),
            new("claude", "Claude", "https://api.anthropic.com/v1/messages", "claude-haiku-5-5"),
            new("openai", "OpenAI", "https://api.openai.com/v1/chat/completions", ""),
            new("gemini", "Google Gemini", "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions", ""),
            new("deepseek", "DeepSeek", "https://api.deepseek.com/chat/completions", ""),
            new("openrouter", "OpenRouter", "https://openrouter.ai/api/v1/chat/completions", ""),
            new("ollama", "Ollama на этом компьютере", "http://localhost:11434/v1/chat/completions", ""),
            new("own", "Свой адрес", "", ""),
        };

        [Serializable] public sealed class Entry { public string id = "", url = "", model = "", key = ""; }
        [Serializable] sealed class Store { public string chosen = "claude"; public List<Entry> entries = new(); }
        static Store store;
        static string keyFile;   // the key from ClaudeKey.txt beside the game; null: not looked for yet

        static string StorePath => Path.Combine(Application.persistentDataPath, "ai.json");

        static Store Kept
        {
            get
            {
                if (store != null) return store;
                try { if (!Settings.Volatile && File.Exists(StorePath)) store = JsonUtility.FromJson<Store>(File.ReadAllText(StorePath)); }
                catch (Exception e) { Debug.LogWarning("ai.json: " + e.GetType().Name); }
                return store ??= new Store();
            }
        }

        public static void Forget() { store = null; keyFile = null; }

        static void Save()
        {
            LichMind.Retry();
            if (Settings.Volatile) return;
            try { File.WriteAllText(StorePath, JsonUtility.ToJson(Kept)); }
            catch (Exception e) { Debug.LogWarning("ai.json: " + e.GetType().Name); }
        }

        public static int Index => Mathf.Max(0, Array.FindIndex(Services, s => s.Id == Kept.chosen));
        public static Service Chosen => Services[Index];
        public static void Choose(int i) { Kept.chosen = Services[i].Id; Save(); }
        public static bool Claude => Chosen.Id == "claude";

        static Entry Mine
        {
            get
            {
                var e = Kept.entries.FirstOrDefault(x => x.id == Chosen.Id);
                if (e == null) Kept.entries.Add(e = new Entry { id = Chosen.Id });
                return e;
            }
        }

        public static bool OwnUrl => Chosen.Id is "own" or "ollama";
        public static string Url => OwnUrl && Mine.url.Length > 0 ? Mine.url : Chosen.Url;
        public static string Model => Mine.model.Length > 0 ? Mine.model : Chosen.Model;
        public static string Key => Mine.key.Length > 0 ? Mine.key : Claude ? FromFile() : "";
        public static bool HasKey => Key.Length > 0;
        public static bool OwnKey => Mine.key.Length > 0;   // typed in here: it can be wiped here
        public static void SetUrl(string s) { Mine.url = Clean(s); Save(); }
        public static void SetModel(string s) { s = Clean(s); Mine.model = s == Chosen.Model ? "" : s; Save(); }   // the default isn't pinned: it follows the game
        public static void SetKey(string s) { Mine.key = Clean(s); Save(); }
        static string Clean(string s) => new((s ?? "").Where(c => c > ' ' && c < 127).ToArray());

        // Only a secure address, or this very computer: a key is never sent in the open.
        public static bool Local => Uri.TryCreate(Url, UriKind.Absolute, out var u) && u.IsLoopback;
        public static bool SafeUrl => Uri.TryCreate(Url, UriKind.Absolute, out var u) && (u.Scheme == "https" || u.Scheme == "http" && u.IsLoopback);

        // What is still missing; null: it can be asked.
        public static string Missing =>
            Chosen.Id == "off" ? "ИИ выключен"
            : !SafeUrl ? (Url.Length == 0 ? "нет адреса" : "адрес должен начинаться с https://")
            : Model.Length == 0 ? "не указана модель"
            : !HasKey && !Local ? "нет ключа" : null;

        static string FromFile()
        {
            if (keyFile != null) return keyFile;
            keyFile = "";
            if (Settings.Volatile) return keyFile;   // tests never use the real key
            try
            {
                var file = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "ClaudeKey.txt");
                if (File.Exists(file)) keyFile = File.ReadAllLines(file).Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("sk-")) ?? "";
            }
            catch (Exception e) { Debug.LogWarning("ClaudeKey.txt: " + e.GetType().Name); }
            return keyFile;
        }
    }
}
