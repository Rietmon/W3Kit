# w3kit

Редактор карт Warcraft III 1.27b для агента: командная строка, без запуска игры. Сейчас готово чтение: импорт, сборка, поиск. Замысел и план - в [docs/design.md](docs/design.md), форматы - в [docs/map-format.md](docs/map-format.md).

## Запуск
Нужен .NET SDK 10. Путь к игре: файл `w3kit.local.json` в корне с `{"game": "D:/Games/..."}`, переменная `W3KIT_GAME` или ключ `--game`. Папка игры только читается.

```powershell
dotnet build w3kit.sln -c Release
```
Программа: `src/W3Kit.Cli/bin/Release/net10.0/w3kit.exe`, список команд - `w3kit help`.

```
w3kit import карта.w3x maps/arena      разложить карту в папку
w3kit find -p maps/arena "Страж"       найти в карте
w3kit find -p maps/arena --near 0,0,600
w3kit show -p maps/arena h000          карточка объекта, * - изменённые поля
w3kit data find footman                найти в игре
w3kit build -p maps/arena              собрать в maps/arena/build/
```
`--json` - ответ для программ.

Файлы проекта можно править руками, сборка их проверит. Правка дерева триггеров, расстановки юнитов и регионов пока не меняет `script/war3map.j`, а игра исполняет именно его: это этап 2.

## Проверка
```powershell
tests/W3Kit.Tests/bin/Release/net10.0/W3Kit.Tests.exe "<папка игры>"
```
Кодеки на всех картах клиента, около 20 секунд. Весь путь через папку проекта - с первым аргументом `projects:1/4` (четверть карт, 45 секунд) или `projects` (все, около 3 минут).
