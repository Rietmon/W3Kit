# w3kit

Редактор карт Warcraft III 1.27b для агента: командная строка, без запуска игры. Готовы импорт, карта с нуля, поиск, правка, рельеф, свои модели и звук, ролики, рендер, проверка, сборка и сервер MCP. Замысел и план - в [docs/design.md](docs/design.md), форматы - в [docs/map-format.md](docs/map-format.md), отложенное - в [docs/backlog.md](docs/backlog.md).

## Запуск
Нужен .NET SDK 10. Путь к игре: файл `w3kit.local.json` в корне с `{"game": "D:/Games/..."}`, переменная `W3KIT_GAME` или ключ `--game`. Папка игры только читается.

```powershell
dotnet build w3kit.sln -c Release
```
Программа: `src/W3Kit.Cli/bin/Release/net10.0/w3kit.exe`, список команд - `w3kit help`.

```
w3kit import карта.w3x maps/arena      разложить карту в папку
w3kit new maps/arena --size 64x64 --tileset L --players 2   пустая карта с нуля
w3kit terrain -p maps/arena            рельеф текстом, с --path x,y,x,y - есть ли проход
w3kit find -p maps/arena "Страж"       найти в карте
w3kit find -p maps/arena --near 0,0,600
w3kit show -p maps/arena h000          карточка объекта, * - изменённые поля
w3kit data find footman                найти в игре
w3kit build -p maps/arena              собрать в maps/arena/build/
w3kit edit -p maps/arena ops.json      правка пачкой
w3kit check -p maps/arena              проверка
w3kit render map -p maps/arena         схема с координатами, --diff 3 - что изменилось после правки 3
w3kit render scene -p maps/arena --at -600,-1300   вид из игры
w3kit render object h000 -p maps/arena   карточка: модель, иконка, подсказка
w3kit undo -p maps/arena               откат
```
`--json` - ответ для программ. Операции и примеры: `w3kit help edit`, `objects`, `placement`, `terrain`, `triggers`, `assets`, `cinema`, `settings`, `render`.

Картинки ложатся в `maps/arena/build/render/` или по ключу `-o`. Для `scene` и `object` нужен Edge или Chrome (свой путь - `W3KIT_BROWSER`), окно не открывается. Модели рисует [mdx-m3-viewer](https://github.com/flowtsohg/mdx-m3-viewer) 5.12.0 (MIT), он лежит в [web](src/W3Kit.Core/Render/web/).

## Арена
[maps/survival](maps/survival/) - карта на выживание, целиком собранная через w3kit: `make.mjs` создаёт её с нуля (таблицы баланса внутри), `script/*.j` - логика, `simulate.mjs` доигрывает партии на заглушках без игры.
```powershell
node maps/survival/make.mjs
```

## Демо импорта и роликов
[maps/intro](maps/intro/) - модель из OBJ, иконка из PNG, озвучка и заставка с пропуском по Esc. `make.mjs` сам создаёт все файлы: картинки, модель, звон и голос (системный голос Windows).
```powershell
node maps/intro/make.mjs
```

## pjass
Скрипт проверяет [pjass](https://github.com/lep/pjass) release-2026-10-13, он лежит в [tools/pjass](tools/pjass/) и ставить его не нужно. Лицензия BSD 2-Clause, текст рядом. Версия сверяется по SHA-256 из [Pjass.cs](src/W3Kit.Core/Check/Pjass.cs), своя сборка pjass не подойдёт.

## Подключение агента
Сервер MCP: `w3kit mcp`. Пример `.mcp.json`:
```json
{"mcpServers": {"w3kit": {"command": "C:/Projects/wc3 maps/src/W3Kit.Cli/bin/Release/net10.0/w3kit.exe", "args": ["mcp"]}}}
```

Файлы проекта можно править и руками, сборка их проверит. Но расстановку, регионы и триггеры меняй через `edit`: игра исполняет `script/war3map.j`, а он обновляется только операциями.

## Проверка
```powershell
tests/W3Kit.Tests/bin/Release/net10.0/W3Kit.Tests.exe "<папка игры>"
```
Кодеки на всех картах клиента, около 20 секунд. Весь путь через папку проекта - с первым аргументом `projects:1/4` (четверть карт, 45 секунд) или `projects` (все, около 3 минут). Правки на каждой карте - `edits:1/8` (восьмая часть, около минуты) или `edits`. Карты с нуля на всех тайлсетах - `new`, меньше минуты. Рендер - `render:1/8`, около минуты.
