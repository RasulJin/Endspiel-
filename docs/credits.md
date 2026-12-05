# Лицензии

- **Код игры** полностью написан ИИ Claude (Claude Code, Anthropic) по идее, гейм-дизайну и правилам команды.

- `Assets/Resources/Audio/*_1.wav`, `*_2.wav` (кроме rocks, whisper), `AirLoop.wav`, `MusicLoop.wav`: ElevenLabs, платный план Creator, 3 декабря 2026.
- `FireLoop.wav`, `rocks`, `whisper`: ElevenLabs, из прошлого проекта AshenGambit (ноябрь 2026). План того времени не проверен.
- `Assets/Resources/Fonts`: Philosopher (The Philosopher Project Authors) и Forum (Denis Masharov), Google Fonts, лицензия SIL OFL 1.1, скачаны 4 декабря 2026.
- `Assets/Resources/Ui`: нарисовано скриптом `Tools/ui_art.py`, который написал Claude, 4 декабря 2026.
- `Assets/Resources/Icons/Ability*.png`: нарисовано скриптом `Tools/ability_icons.py`, который написал Claude, 5 декабря 2026.
- `Assets/Resources/Voice`: голос Архилича — ElevenLabs eleven_v3, голос «Endspiel Lich King», созданный нами в ElevenLabs Voice Design (не из библиотеки), платный план; обработка ffmpeg (эхо и низкий двойник).
- `Assets/Resources/Models/Archlich.fbx` (+ `ArchlichTex.png`): модель Архилича — сгенерирована командой в Tripo AI (Smart Mesh, ~3 000 треугольников, текстура Tripo), переведена в FBX в Blender.
- Шрифты Philosopher и Forum — SIL Open Font License 1.1, текст лицензии: `docs/licenses/OFL-fonts.txt` (кладётся и в папку билда).
- Модели залов, пропсов, врагов, предметов, иконки вещей и кубик — созданы Claude скриптами Blender `Tools/Blender` (см. `PREMADE.md`).
- Шахматные фигуры отряда (`Assets/Art/Figures`) — сделаны командой для этой игры (пакет `Ready_pieces`, палитра «Towa»).
- Живой разум Лича по желанию игрока — Claude API (Anthropic) или совместимый сервис по ключу игрока; ключ в игру и репозиторий не входит.
- `docs/art-refs` — референсы, сгенерированные ChatGPT по нашим описаниям; в игру не входят.
