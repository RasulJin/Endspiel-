"""Writes the four fighting locations, Assets/Resources/Levels/hall1..4.txt, from the sketches below.

    python3 Tools/halls.py

Every floor cell is part of the field: rooms joined by wide passages. Sketch: # wall or rock, . floor, , planks, ^v>< stairs, G gate
(two cells, two deep), F brazier (stands on its cell), V the vane, S an obstacle (its model in `things`), r rune floor,
space = void. Top row = far side. The script works out how tall each wall is, so that none hides the floor behind it: a wall
with floor right behind it (seen from the player) is a low parapet 'w', then it rises with the distance.
"""
import os, random
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Resources", "Levels")
FLOOR = set(".,^v><rFVS")

HALLS = {
1: dict(name="Сторожевой зал", raised=None, start=(2, 1, 8), tall=4, banner="BannerRed", torch=True,
 sketch="""
########################
#####GG####GG####GG#####
#####GG####GG####GG#####
##....................##
##.F................F.##
##......S......S......##
##....................##
##....................##
##....................##
####rrrrr######rrrrr####
####.....######.....####
#.........####F.......##
#.F......,,,,,........##
#........,.,,,........##
#.........####.....S..##
#.........####........##
########################
""", things={"S": ["Column", "ColumnStump", "ColumnStump"]}, vane=(11, 7),
 foes=[("Swordsman", 6, 9), ("Archer", 13, 12), ("Swordsman", 16, 9), ("Archer", 9, 12)],
 extra=["Rubble 3 2", "Bones 8 5 40", "Candles 1 1", "Rubble 20 5 70", "Bones 18 8 200", "RubblePile 9 2 30"]),
2: dict(name="Логово инкубатора", raised=None, start=(7, 1, 8), tall=4, banner="BannerGreen", torch=True,
 sketch="""
########################
#####GG####GG####GG#####
#####GG####GG####GG#####
###..................###
##..F..............F..##
##......S.......S.....##
##....................##
##....................##
###.......####.......###
####rrrrr######rrrrr####
####.....######.....####
#......S.######.......##
#..F....,,,,,,....F...##
#.......,.,,.,........##
##....................##
#####............#######
     #...........#
     #############
""", things={"S": ["Pod1", "Pod2", "Mushrooms"]}, vane=(11, 9),
 foes=[("Incubator", 12, 11), ("Archer", 18, 11), ("Swordsman", 6, 11), ("Swordsman", 14, 12)],
 extra=["Root1 4 4 30", "Root2 19 6 120", "Mushrooms 3 13 0 0 0.6", "Bones 12 4 60", "SlimePool1 21 14 0 0 0.8", "SlimePool1 2 12 0 0 0.7"]),
3: dict(name="Оружейная капитана", raised=8, start=(2, 1, 8), tall=4, banner="BannerGold", torch=True,
 sketch="""
########################
#####GG####GG####GG#####
#####GG####GG####GG#####
##....................##
##.F......S.........F.##
##....................##
##..S............S....##
##....................##
##....................##
####^^^^^######^^^^^####
####rrrrr######rrrrr####
#.........####........##
#.F......,,,,,......F.##
#........,.,.,........##
#.........####...S....##
#.........####........##
########################
""", things={"S": ["Crate", "Barrel", "Crate", "Barrel"]}, vane=(11, 7),
 foes=[("Captain", 11, 10), ("Mage", 5, 11), ("Archer", 16, 11), ("Swordsman", 13, 11)],
 extra=["Gold 20 5", "Gold 21 4 40", "Bones 4 5 10", "Gold 3 13 0 0 1.2", "Gold 20 13 80 0 1.2", "Rubble 7 2 50"]),
4: dict(name="Тронный зал Ферзя", raised=None, start=(8, 1, 8), tall=5, banner="BannerViolet", torch=True, sealed=True,
 sketch="""
########################
#####GG####GG####GG#####
#####GG####GG####GG#####
#......................#
#.F..................F.#
#......S........S......#
#......................#
#......................#
#......................#
#......S........S......#
#......................#
#.F..................F.#
###rrrr######rrrrr######
###....######.....######
#.......................#
#.F..................F..#
#.......................#
####................#####
   ##################
""", things={"S": ["StoneBlock"]}, vane=(11, 6),
 foes=[("Queen", 11, 12), ("Swordsman", 8, 11), ("Swordsman", 15, 11), ("Archer", 13, 13)],
 extra=["Crystal1 1 15 0 0 0.8", "Crystal2 22 15 90 0 0.8", "Bones 5 4 60", "Candles 10 15", "Candles 13 15", "Rubble 18 3 20"]),
}

THEMES = {}   # kept from the files as they are


def theme(hall):
    path = os.path.join(OUT, "hall%d.txt" % hall)
    text = open(path, encoding="utf-8").read()
    i = text.index("\n[theme]\n") + 9
    return [l for l in text[i:].split("\n[")[0].split("\n") if l.strip() and not l.startswith("far ")]


def build(hall, h):
    rows = [r for r in h["sketch"].strip("\n").split("\n")]
    w = max(len(r) for r in rows)
    rows = [r.ljust(w) for r in rows]
    H = len(rows)
    at = lambda x, y: rows[H - 1 - y][x] if 0 <= x < w and 0 <= y < H else " "
    raised = h["raised"]
    lvl = lambda x, y: 1 if raised is not None and y >= raised and at(x, y) in FLOOR | {"G"} and at(x, y) != "^" else 0
    out, heights = [], []
    floor = lambda x, y: at(x, y) in FLOOR
    for y in range(H - 1, -1, -1):
        line, hline = "", ""
        for x in range(w):
            c = at(x, y)
            if c == "#":
                k = next((k for k in range(1, 5) if floor(x, y + k)), None)   # how far behind it the floor is
                base = max([lvl(x + dx, y + dy) for dx, dy in ((0, -1), (0, 1), (1, 0), (-1, 0), (1, 1), (-1, 1), (1, -1), (-1, -1))] or [0])
                beside = floor(x - 1, y) and floor(x + 1, y)
                if k == 1: c, n = "w", max(1, base)
                else: c, n = "W", base + (2 if k == 2 else 3 if k in (3, 4) else h["tall"])
                line += c; hline += str(min(9, n))
            elif c == " ":
                line += " "; hline += " "
            else:
                line += c; hline += str(lvl(x, y)) if c != "^" else "0"
        out.append(line); heights.append(hline)
    doors = [(x, 0) for x in ()]
    gy = min(y for y in range(H) for x in range(w) if at(x, y) == "G")
    doors = [(x, gy) for x in range(w) if at(x, gy) == "G" and at(x - 1, gy) != "G"]
    props, rng, s = [], random.Random(hall), 0
    for y in range(H - 1, -1, -1):
        for x in range(w):
            if at(x, y) == "S":
                models = h["things"]["S"]
                m = models[s % len(models)]; s += 1
                scale = {"Column": 0.8, "StoneBlock": 1, "Pod1": 0.9, "Pod2": 0.8, "Mushrooms": 1.4, "Crate": 1.25, "Barrel": 1.25}.get(m, 1)
                props.append("%s %d %d %d 0 %s" % (m, x, y, rng.choice([0, 40, 120, 200]), scale))
            # what hangs on the walls that face the player
            if at(x, y) == "#" and floor(x, y - 1) and at(x, y - 1) not in "FV":
                face = y - 0.57
                up = lvl(x, y - 1) * 0.0
                tall = out[H - 1 - y][x] == "W"
                near_gate = any(at(x + d, y) == "G" for d in (-1, 1))
                if tall and not near_gate:
                    if x % 4 == 1: props.append("Torch %d %.2f 0 1.35" % (x, face))
                    elif x % 4 == 3 and int(heights[H - 1 - y][x]) - (lvl(x, y - 1)) >= 3 and rng.random() < 0.8: props.append("%s %d %.2f 0 %s" % (h["banner"], x, face, 1.0))
    props += h["extra"]
    th = theme(hall)
    text = ["# Зал %d — «%s»: made by Tools/halls.py, change it there" % (hall, h["name"]), "[map]"] + out + ["[height]"] + heights
    text += ["[start]", "%d %d %d" % h["start"], "[foes]"] + ["%s %d %d" % f for f in h["foes"]]
    text += ["[doors]"] + ["%d %d" % d for d in doors] + ["[theme]"] + th + ["vane %d,%d" % h["vane"], "[props]"] + props
    open(os.path.join(OUT, "hall%d.txt" % hall), "w", encoding="utf-8").write("\n".join(text) + "\n")
    print(hall, w, "x", H, "floor", sum(at(x, y) in FLOOR - set("FVS") for y in range(H) for x in range(w)), "doors", doors)


for n, h in HALLS.items(): build(n, h)
