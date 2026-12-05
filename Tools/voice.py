"""The Lich's recorded lines: which lines, and the file each one must have in Assets/Resources/Voice (Sfx.VoiceKey).

    python3 Tools/voice.py            # prints the lines, their keys and the total length
    python3 Tools/voice.py place DIR  # copies DIR/<n>.mp3 (n = the line's number here) to Assets/Resources/Voice/v<key>.mp3
"""
import os, re, sys, json, shutil
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")

def key(line):
    h = 2166136261
    for b in line.strip().encode("utf-8"):
        h ^= b; h = (h * 16777619) & 0xFFFFFFFF
    return "v%08x" % h

def lines():
    voice = open(os.path.join(ROOT, "Assets/Scripts/Core/LichVoice.cs"), encoding="utf-8").read()
    game = open(os.path.join(ROOT, "Assets/Scripts/Game.cs"), encoding="utf-8").read()
    out = []
    for block in ("Entry =", "Stories =", "Fell =", "Lost =", "Quiet ="):
        i = voice.index(block); j = voice.index(";", i)
        found = re.findall(r'"([^"]+)"', voice[i:j])
        out += [s for s in found if "{" not in s]
    out.append(re.search(r'const string Wrong = "([^"]+)"', voice).group(1))
    i = game.index("Intro ="); j = game.index("};", i)
    out += re.findall(r'"([^"]+)"', game[i:j])
    out += ["Все двери закрыты, Герцог. Я проверил.", "Туда не ступай. Там уже стою я.", "Вставайте, двое. Она устала.", "Вставай. Тебя ещё не отпустили.",
            "Сначала Герцог. Остальных я подберу потом.", "Ложись рядом с ней, Герцог. Места хватит.",
            "«Ты сломал мою куклу. Я не сержусь: она всё равно устала.»", "«Каждого, кто приходит, я читаю, как книгу. Тебя не смог: ты ни разу не повторился.»",
            "«Спускайся. Архилич больше не прячется за чужими спинами.»", "Тысячу лет я учился у героев. Ты первый научил меня проигрывать.",
            "Жаль. Ты был почти нечитаемым.", "Пешки. У меня их всегда больше."]   # the Duchess's hall lines and the end screen's last word
    return out

if __name__ == "__main__":
    ls = lines()
    if len(sys.argv) > 2 and sys.argv[1] == "place":
        dst = os.path.join(ROOT, "Assets/Resources/Voice"); os.makedirs(dst, exist_ok=True)
        for n, l in enumerate(ls, 1):
            src = os.path.join(sys.argv[2], "%d.mp3" % n)
            if os.path.exists(src): shutil.copy(src, os.path.join(dst, key(l) + ".mp3"))
        print("placed", len(os.listdir(dst)))
    else:
        for n, l in enumerate(ls, 1): print(n, key(l), l)
        print(len(ls), "lines,", sum(len(l) for l in ls), "chars")
