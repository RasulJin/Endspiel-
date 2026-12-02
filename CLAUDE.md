# Pieces of Mind (Dungeon GameJam SU 2026)

Настольное подземелье в духе D&D на Unity 6000.6.4f1 (URP, Input System): герои-фигурки с характером не всегда слушаются. Дизайн — `docs/superpowers/specs/`, планы — `docs/superpowers/plans/`.

## Сборки
- `Jam.Core` — чистая логика без Unity (`noEngineReferences`), namespace `Jam.Core`.
- `Jam` — игра; `Jam.Editor` — редакторские скрипты.
- Тесты: `Assets/Tests/EditMode` (`Jam.Tests`), `Assets/Tests/PlayMode` (`Jam.PlayTests`).

## Правила
- Сцены и префабы только кодом (Editor-скрипты) или через Unity CLI. YAML сцен, префабов и `.meta` руками не править.
- Перед batch-запуском (`unity test|build|run`) — `unity status`.
- Тесты — `.superpowers/test.sh <EditMode|PlayMode> [фильтр]` (локальный, не в git).
- Цель сборки — Windows x64, Mono (с Mac IL2CPP под Windows не собрать).
- `ClaudeKey.txt` никогда не коммитить.
- Тексты в игре — по-русски. Общение с пользователем — по-русски.
- Всё, что сделано до старта джема (3 декабря 13:00), — в `PREMADE.md`.
- Коммиты заканчиваются строкой `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
