# Заготовки, сделанные до джема

Правила Dungeon GameJam SU 2026 разрешают до 50% заготовок, сделанных самими участниками и перечисленных в отчёте. Здесь перечислено всё, что появилось в проекте до старта джема (3 декабря 2026, 13:00).

## Перенесено 2 декабря 2026 из нашего прошлого проекта AshenGambit (код и шейдеры наши)
- `Assets/Shaders/AshenLit.shader`: стилизованный шейдер с контуром, штриховкой и растворением.
- `Assets/Shaders/AshenFx.shader`, `Assets/Shaders/AshenSky.shader`: эффекты частиц и небо.
- `Assets/Scripts/Flicker.cs`: мерцание огня.
- `Assets/Scripts/Editor/RendererSetup.cs`, `ModelImport.cs`, `AudioImport.cs`: настройки рендера и импорта.
- `Assets/Settings/`, `ProjectSettings/`, `Packages/manifest.json`: настройки URP и проекта.

## Сделано 2 декабря 2026 для этого проекта
(дополняется по мере выполнения плана `docs/superpowers/plans/2026-12-02-prep.md`)

- Рефы `docs/art-refs/01..06` (сгенерированы ChatGPT по нашим описаниям, 2 декабря 2026): таверна, герои, враги, Мастер, уровень в пустоте, пропсы.
- Blender-скрипты `Tools/Blender/kit.py`, `heroes.py` (на основе наших `board.py`, `ink_paint.py` из AshenGambit) и их модели: плитки пола (4), стены (обычная, разрушенная, высокая, высокая разрушенная, низкая), арка, дверь, колонна, жаровня, знамя, камни края диорамы (3), летающие камни (2), стол, свеча; фигурки Воин, Вор, Жрица; каменная подставка `Base.fbx` из AshenGambit.
- Код до джема: сетка, ходы и d20 (`Assets/Scripts/Core`), таверна, камера, превью-скрипты `TableShot`, `VoidShot`.
- Код игры до джема (2 декабря 2026): разбор карты уровня (`LevelMap`), построение уровня в игре (`LevelView`, `VoidStage`, `ArtLibrary`), фигурки и мышка (`Figurine`, `TableInput`), кубик d20 (`D20View`), интерфейс (`Hud`), ход Мастера, сборка под Windows; тесты к ним; уровень 1 (`Assets/Resources/Levels/level1.txt`) и его сборка в Blender (`Tools/Blender/level.py`).

## Перенесено 3 декабря 2026 из нашего прошлого проекта AshenGambit (сделано до джема, ElevenLabs)
- `Assets/Resources/Audio/FireLoop.wav`, `rocks_1-2`, `whisper_1-2`: огонь и редкие звуки подземелья. Все остальные звуки и музыка сделаны 3 декабря 2026, во время джема, для этой игры.
