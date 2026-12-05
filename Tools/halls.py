"""Writes the six fighting locations, Assets/Resources/Levels/hall1..6.txt (and three variants of each but the 5th), from the sketches below.

    python3 Tools/halls.py

Every floor cell is part of the field: rooms joined by wide passages. Sketch: # wall or rock, . floor, , planks, ^v>< stairs, G gate
(two cells, two deep), F brazier (stands on its cell), V the vane, S an obstacle (its model in `things`), r rune floor,
space = void. Top row = far side. The script works out how tall each wall is, so that none hides the floor behind it: a wall
with floor right behind it (seen from the player) is a low parapet 'w', then it rises with the distance.
"""
import os, random
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Resources", "Levels")
FLOOR = set(".,^v><rFVSX~")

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
""", things={"S": ["Column", "ColumnStump", "ColumnStump"]},
 foes=[("Warden", 11, 12), ("Swordsman", 6, 9), ("Archer", 16, 11), ("Swordsman", 15, 9)],
 extra=["Rubble 3 2", "Bones 8 5 40", "Candles 1 1", "Rubble 20 5 70", "Bones 18 8 200", "RubblePile 9 2 30"]),
2: dict(name="Логово инкубатора", raised=None, start=(8, 1, 8), tall=4, banner="BannerGreen", torch=True,
 sketch="""
########################
#####GG####GG####GG#####
#####GG####GG####GG#####
  ....................  
  ..F.....S~~~....F...  
 ........~~~~~......... 
 ....S....~~~.....S.... 
..~~..........~~........
..~~~...S....~~~~...S...
 ..~~.........~~~...... 
  ......~~.........F..  
 ..F....~~~....S....... 
.........~..............
...S....................
 ...................... 
  ....................  
    ................    
""", things={"S": ["Pod1", "Root1", "Mushrooms", "Pod2", "Root2"]},
 foes=[("Incubator", 7, 12), ("Archer", 18, 11), ("Swordsman", 6, 9), ("Swordsman", 10, 8)],
 extra=["Root1 1 9 30", "Root2 22 8 120", "Mushrooms 2 4 0 0 0.6", "Mushrooms 21 12 0 0 0.7", "Bones 12 3 60", "Puddle 6 2 0"]),
3: dict(name="Костяной склеп", raised=None, start=(8, 1, 8), tall=4, banner="Banner", torch=True,
 sketch="""
########################
#####GG####GG####GG#####
#####GG####GG####GG#####
##.....#.......#.......#
##.X.F.#...F...#..X.F..#
##.....#..S.S..#.......#
###.####...X...####.####
##....................##
##..F......S.......F..##
####.####......####.####
#.....#..........#.....#
#.X...#..........#..X..#
#.....#..........#.....#
###.###..........###.###
#......................#
#..F................F..#
########################
""", things={"S": ["Obelisk", "StatuePawn", "ColumnFallen"]},
 foes=[("Necromancer", 10, 12), ("Swordsman", 6, 8), ("Archer", 17, 12)],
 extra=["Cobweb 2 13", "Candles 13 13", "Bones 9 6 40", "Candles 22 6", "Cobweb 21 13 90", "Bones 15 8 200"]),
4: dict(name="Оружейная скупщика", raised=None, start=(8, 1, 8), tall=4, banner="BannerGold", torch=True,
 sketch="""
########################
#####GG####GG####GG#####
#####GG####GG####GG#####
##....................##
##.F.SS..SS..SS..SS.F.##
##....................##
##..SS....SS..SS....S.##
##....................##
##,,,,,,,,,,,,,,,,,,,,##
##.F..SS..SS..SS..SS.F##
##....................##
##..SS..SS....SS..SS..##
##....................##
#......................#
#.F..................F.#
#......................#
########################
""", things={"S": ["CrateStack", "Crate", "Barrel", "WeaponRack", "Crate", "Barrel"]},
 foes=[("Captain", 11, 11), ("Mage", 5, 9), ("Archer", 16, 9), ("Swordsman", 13, 9)],
 extra=["Gold 3 3", "Gold 20 3 40", "CoinHeap 11 12", "Chest 12 6 0", "Rubble 7 2 50", "Gold 21 10 80"]),
5: dict(name="Застава Рыцаря смерти", raised=10, start=(8, 1, 8), tall=4, banner="BannerRed", torch=True,
 sketch="""
########################
#####GG####GG####GG#####
#####GG####GG####GG#####
##....................##
##.F...S.......S...F..##
##....................##
##...^^.........^^....##
     ,,         ,,      
     ,,         ,,      
     ,,         ,,      
##....................##
##.F......S.......F...##
##....................##
#.....................##
#......................#
#......................#
########################
""", things={"S": ["StatueKnight", "WeaponRack", "StatueKnight"]},
 foes=[("DeathKnight", 11, 12), ("Swordsman", 5, 11), ("Archer", 16, 11)],
 extra=["Chains 3 11", "Shield 20 11 40", "Bones 4 6 10", "Rubble 19 3 50"]),
6: dict(name="Тронный зал Королевы", raised=12, start=(8, 1, 8), tall=5, banner="BannerViolet", torch=True, sealed=True,
 sketch="""
########################
#####GG####GG####GG#####
#####GG####GG####GG#####
###........S.........###
###..F...........F...###
###^^^^^^^^^^^^^^^^^^###
##....................##
##..S...S....S...S....##
##....................##
##.F................F.##
##....................##
##..S...S....S...S....##
##....................##
#......................#
#......................#
#......................#
########################
""", things={"S": ["Throne", "StatueQueen", "Column", "Column", "StatueQueen", "StatueQueen", "Column", "Column", "StatueQueen"]},
 foes=[("Queen", 11, 12), ("Swordsman", 8, 10), ("Swordsman", 15, 10), ("Archer", 12, 9)],
 extra=["CarpetViolet 11 2", "CarpetViolet 11 5", "CarpetViolet 11 8", "Crystal1 3 13 0 0 0.8", "Crystal2 20 13 90 0 0.8", "Candles 9 12", "Candles 14 12"]),
7: dict(name="Сердце Алгоритма", raised=None, start=(8, 1, 8), tall=5, banner="BannerViolet", torch=True, sealed=True,
 sketch="""
########################
#####GG####GG####GG#####
#####GG####GG####GG#####
##....................##
##.F................F.##
##....................##
##..S..............S..##
##....................##
##....................##
##.F................F.##
##....................##
##..S..............S..##
##....................##
##....................##
#......................#
#......................#
########################
""", things={"S": ["StatueKing", "StatueQueen", "StatueKing", "StatueQueen"]},
 foes=[("Algorithm", 11, 11), ("ShadowRook", 8, 11), ("ShadowKnight", 9, 11), ("ShadowBishop", 13, 11), ("ShadowPawn", 10, 10), ("ShadowPawn", 13, 10)],
 extra=["Crystal1 3 13 0 0 0.8", "Crystal2 20 13 90 0 0.8", "Candles 4 2", "Candles 19 2"]),
}

# How each hall looks (colours of the light, the haze, the fire), and its own rule keys (brood).
THEMES = {
1: ["void #22161F", "fire #FF9A4A", "glow #FF9A4A", "haze #8A4230", "gate #FFB860", "ember #FFB060"],
2: ["void #131F1C", "shade #2E4238", "sky #4E6A5E", "equator #324A42", "ground #1C2A22", "key #8EC8B0", "fire #FFA050", "glow #7EE04A", "haze #2E7A4A", "ember #9AF07A", "gate #B8E890", "brood 1"],
3: ["void #10182A", "shade #2A3A55", "sky #3E5070", "equator #2A3650", "ground #141C2A", "key #8FB8FF", "fire #7FC8FF", "glow #6FB8FF", "haze #2A4A8A", "ember #9AD0FF", "gate #A0C8FF"],
4: ["void #231A14", "shade #46343A", "sky #66584E", "equator #48403E", "ground #2E241E", "key #C8B090", "fire #FFA84A", "glow #FFC860", "haze #8A6020", "ember #FFC860", "gate #FFB860"],
5: ["void #1A0C0C", "shade #4A2222", "sky #6A3A3A", "equator #4A2626", "ground #2A1414", "key #D89090", "fire #FF5A30", "glow #FF4030", "haze #7A1A14", "ember #FF6A40", "gate #FF8060"],
6: ["void #1A1030", "shade #3A2A58", "sky #544A80", "equator #3A3060", "ground #221A34", "key #A8A0D8", "fire #B888FF", "glow #9A70FF", "haze #5A2E9A", "ember #C090FF", "gate #B080FF", "doors sealed"],
7: ["void #050C12", "shade #1C3442", "sky #3A6A80", "equator #234050", "ground #0A1820", "key #9FE8FF", "fire #7FE8FF", "glow #5FE0FF", "haze #1F5A70", "ember #9FF0FF", "gate #9FE8FF", "doors sealed"],
}


def theme(hall):
    return list(THEMES[hall])


def build(hall, h, name=None):
    rows = [r for r in h["sketch"].strip("\n").split("\n")]
    w = max(len(r) for r in rows)
    rows = [r.ljust(w) for r in rows]
    H = len(rows)
    at = lambda x, y: rows[H - 1 - y][x] if 0 <= x < w and 0 <= y < H else " "
    raised = h["raised"]
    lvl = lambda x, y: 1 if raised is not None and y >= raised and at(x, y) in FLOOR | {"G"} and at(x, y) != "^" else 0
    out, heights, graves, pools = [], [], [], []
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
                if c == "X": graves.append((x, y)); c = "."
                if c == "~": pools.append((x, y))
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
    props += ["SlimePool%d %d %d %d 0 0.95" % (1 + (x + y) % 2, x, y, rng.choice([0, 90, 180, 270])) for x, y in pools]
    props += ["Bones %d %d %d 0 1.3" % (x, y, rng.choice([0, 60, 130])) for x, y in graves] + ["Candle %d.3 %d.3" % (x, y) for x, y in graves]
    th = theme(hall) + (["graves " + ";".join("%d,%d" % g for g in graves)] if graves else [])
    text = ["# Зал %d — «%s»: made by Tools/halls.py, change it there" % (hall, h["name"]), "[map]"] + out + ["[height]"] + heights
    text += ["[start]", "%d %d %d" % h["start"], "[foes]"] + ["%s %d %d" % f for f in h["foes"]]
    text += ["[doors]"] + ["%d %d" % d for d in doors] + ["[theme]"] + th + ["[props]"] + props
    name = name or "hall%d" % hall
    open(os.path.join(OUT, name + ".txt"), "w", encoding="utf-8").write("\n".join(text) + "\n")
    print(name, w, "x", H, "floor", sum(at(x, y) in FLOOR - set("FVS") for y in range(H) for x in range(w)), "doors", doors)


# ---- the generated halls: smaller, a different shape every run (the game picks one by the run's seed)

VARIANTS = 3
W = 24
GATES = (5, 11, 17)


def generate(hall, k):
    """One hall: a far room under the three gates and a near room with the squad's start, joined by openings in a wall,
    with pillars, braziers, a patch of planks and the hall's own clutter. Retried until every floor cell is reachable."""
    base = HALLS[hall]
    look = hall   # every hall its own: the look and the rule go together
    rng = random.Random(hall * 1000 + k)
    for attempt in range(200):
        far, near = rng.randint(4, 6), rng.randint(4, 5)
        H = 3 + far + 1 + near + 1
        g = [["#"] * W for _ in range(H)]
        for y in (1, 2):
            for x in GATES: g[y][x] = g[y][x + 1] = "G"
        lm, rm = rng.randint(1, 3), rng.randint(1, 3)
        for y in range(3, 3 + far):
            for x in range(lm, W - rm): g[y][x] = "."
        d = 3 + far
        nl, nr = rng.randint(1, 2), rng.randint(1, 2)
        for y in range(d + 1, H - 1):
            for x in range(nl, W - nr): g[y][x] = "."
        # openings in the wall between: two or three, three to five wide
        spans = [(2, 8), (9, 15), (16, 22)]
        rng.shuffle(spans)
        for a, b in spans[:rng.choice((2, 2, 2, 3))]:
            wdt = rng.randint(2, 4); x0 = rng.randint(a, max(a, b - wdt))
            for x in range(x0, min(W - 2, x0 + wdt)): g[d][x] = "."
        # a notch or two: a block of wall into a room
        for _ in range(rng.randint(0, 2)):
            y = rng.randint(4, 3 + far - 1) if rng.random() < 0.6 else rng.randint(d + 1, H - 4)
            x = rng.randint(3, W - 5)
            g[y][x] = g[y][x + 1] = "#"
        start_x = rng.randint(max(nl + 1, 2), min(W - nr - 9, 14))
        for y in (H - 2, H - 3, H - 4):              # the squad's three rows stay clear
            for x in range(start_x, start_x + 8): g[y][x] = "."
        free = lambda x, y: g[y][x] == "." and not (H - 5 <= y <= H - 2 and start_x - 1 <= x <= start_x + 8)
        cells = [(x, y) for y in range(3, H - 1) for x in range(W) if free(x, y)]
        rng.shuffle(cells)
        for (x, y) in cells[:rng.randint(2, 5)]:
            if all(g[y + dy][x + dx] != "S" for dx in (-1, 0, 1) for dy in (-1, 0, 1)): g[y][x] = "S"
        # braziers: two in each room, near its sides
        for rows, n in (((3, 3 + far - 1), 2), ((d + 1, H - 4), 2)):
            placed = 0
            for (x, y) in [c for c in cells if rows[0] <= c[1] <= rows[1] and (c[0] < 7 or c[0] > W - 8)]:
                if placed >= n: break
                if g[y][x] == "." and all(g[y + dy][x + dx] not in "FS" for dx in (-1, 0, 1) for dy in (-1, 0, 1)):
                    g[y][x] = "F"; placed += 1
        # planks
        px, py = rng.randint(3, W - 7), rng.randint(4, H - 4)
        for y in range(py, py + 2):
            for x in range(px, px + 4):
                if g[y][x] == "." and not (H - 4 <= y <= H - 2 and start_x <= x < start_x + 8): g[y][x] = ","
        # everything reachable from the start
        walk = set(".,FVS^v<>r") - set("FS")
        seen, todo = {(start_x, H - 2)}, [(start_x, H - 2)]
        while todo:
            x, y = todo.pop()
            for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
                if 0 <= nx < W and 0 <= ny < H and (nx, ny) not in seen and g[ny][nx] in walk: seen.add((nx, ny)); todo.append((nx, ny))
        floor = [(x, y) for y in range(H) for x in range(W) if g[y][x] in walk]
        lamps = sum(r.count("F") for r in g)
        if len(seen) == len(floor) and lamps >= 4 and any(g[d][x] == "#" for x in range(9, 15)): break
    sketch = "\n" + "\n".join("".join(r) for r in g) + "\n"
    by = lambda y: H - 1 - y                         # sketch row -> board y (0 = the player's side)
    far_cells = [(x, by(y)) for y in range(3, 3 + far) for x in range(W) if g[y][x] in ".,"]
    rng.shuffle(far_cells)
    if hall == 3:   # the crypt's graves, in the far room
        for (x, y) in far_cells[-3:]: g[by(y)][x] = "X"
        sketch = "\n" + "\n".join("".join(r) for r in g) + "\n"
        far_cells = far_cells[:-3]
    foes = [(kind, x, y) for (kind, _, _), (x, y) in zip(base["foes"], far_cells)]
    clutter = [e.split()[0] for e in HALLS[look]["extra"]]
    spots = [(x, by(y)) for (x, y) in cells if g[y][x] in ".,"][:6]
    extra = ["%s %d %d %d" % (clutter[i % len(clutter)], x, y, rng.choice((0, 40, 90, 200))) for i, (x, y) in enumerate(spots)]
    h = dict(base, sketch=sketch, raised=None, start=(start_x, 1, 8), foes=foes, extra=extra, look=look, things=HALLS[look]["things"], banner=HALLS[look]["banner"])
    return h


def mirror(h):
    """The same place seen from the other side: every hall's second map."""
    rows = h["sketch"].strip("\n").split("\n")
    W = max(len(r) for r in rows)
    def mx(e):
        p = e.split(); p[1] = "%g" % (W - 1 - float(p[1])); return " ".join(p)
    sx, sy, sw = h["start"]
    return dict(h, sketch="\n" + "\n".join(r.ljust(W)[::-1] for r in rows) + "\n", start=(W - sx - sw, sy, sw),
                foes=[(k, W - 1 - x, y) for k, x, y in h["foes"]], extra=[mx(e) for e in h["extra"]])


if __name__ == "__main__":
    for n, h in HALLS.items(): build(n, h)
    for k in range(1, VARIANTS + 1): build(1, generate(1, k), "hall1_%d" % k)   # the watch's yards: a new shape each run
    for n in HALLS:
        if n not in (1, 7): build(n, mirror(HALLS[n]), "hall%d_1" % n)   # the others are places of their own: drawn, and mirrored
