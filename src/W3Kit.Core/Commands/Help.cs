using W3Kit.Edit;

namespace W3Kit.Commands;

/// <summary>Справка по запросу: не занимает контекст агента, пока не понадобилась.</summary>
public static class Help
{
    static readonly (string Topic, string Text)[] Topics =
    [
        ("edit", """
        Пачка операций: {"dry_run": false, "summary": "что сделано", "ops": [{"op": "...", ...}]}. Выполняется вся или никак.
        После правки сам проверяется скрипт и ссылки: если появилась ошибка, ничего не записывается.
        Темы: objects, placement, triggers, settings. Откат: undo, redo, log.
        """),
        ("objects", """
        object.create  kind, base, id?, set?     новый объект от основы игры или своего объекта. Без id код подберётся сам
        object.set     id, set, kind?            изменить поля, в том числе у объекта игры
        object.reset   id, fields[]              вернуть поля к основе
        object.delete  id                        удалить свой объект, если он нигде не используется
        kind: unit item ability buff upgrade destructable doodad
        set: {"unam": "Страж", "uhpm": 650, "uabi": ["Adef", "A000"]}. Коды полей: data find <слово> kind=field.
        Поля с уровнями: одно значение на все уровни, список [6, 5, 4] или точечно "acdn@2": 5. Число уровней: alev.
        У способности игрок видит подсказки и иконку, а не anam: задавай atp1 (название с клавишей), aub1 (описание), aret и arut (окно изучения), aart и arar (иконки).
        Герой: основа с заглавной буквы (Hpal, Obla, Udea, Edem). Имя класса unam, имена героя upro, геройские способности uhab.
        """),
        ("placement", """
        unit.add       type, at[x,y], owner, facing?, hp?, mana?, level?, gold?, acquire?     юнит или предмет
        unit.set       n и те же поля, кроме type     n - номер из find
        unit.remove    n
        doodad.add     type, at, facing?, scale?, variation?, snap?     деревья и ворота ложатся на сетку 64
        doodad.set / doodad.remove     n
        region.add     name, rect[слева, снизу, справа, сверху], weather?     в скрипте gg_rct_<имя>
        region.set     name, rect     region.remove  name
        owner: 0-11, hostile (враждебные), passive (мирные). facing в градусах: 0 - вправо, 90 - вверх, по умолчанию 270.
        Высота берётся по рельефу. Проходимость под декорациями пока не пересчитывается, у деревьев и ворот она своя.
        """),
        ("triggers", """
        trigger.add    name, text, category?     text - JASS с функцией InitTrig_<имя>, она запускается при старте карты
        trigger.set    name, text                заменить текст. Триггер из блоков станет текстовым
        trigger.remove name
        variable.add   name, type, array?, value?     глобальная udg_<имя>
        function.set   text, before?     добавить или заменить функции прямо в скрипте, для карт без дерева триггеров
        function.remove name
        Переменная триггера gg_trg_<имя> объявляется сама. Пробелы в имени становятся _. Функции стоят выше тех, кто их зовёт.
        Только JASS из 1.27b: без vJass и без Blz*. Утечки: освобождай location, group, effect. Пример:
        function Trig_Wave_Actions takes nothing returns nothing
            call CreateUnit(Player(PLAYER_NEUTRAL_AGGRESSIVE), 'hfoo', GetRectCenterX(gg_rct_spawn), GetRectCenterY(gg_rct_spawn), 270.0)
        endfunction
        function InitTrig_Wave takes nothing returns nothing
            set gg_trg_Wave = CreateTrigger()
            call TriggerRegisterTimerEvent(gg_trg_Wave, 30.0, true)
            call TriggerAddAction(gg_trg_Wave, function Trig_Wave_Actions)
        endfunction
        """),
        ("settings", """
        map.set        name?, author?, description?, recommended?, loadingTitle?, loadingSubtitle?, loadingText?, melee?
        player.set     slot, name?, race? (selectable human orc undead nightelf), start?[x,y]
        string.set     text, id?     строка карты; без id создаётся новая
        constant.set   key, value, section?, file? (misc - игровые константы, skin - интерфейс)
        Новые игроки, силы, камеры, звуки, константы доступности и импорт файлов командами пока не делаются.
        """),
    ];
    public static string Get(string? topic) => topic is null or "" ? "Темы: " + string.Join(", ", Topics.Select(t => t.Topic)) + "\n\n" + Topics[0].Text
        : Topics.FirstOrDefault(t => t.Topic == topic).Text ?? Topics.FirstOrDefault(t => Editor.Names.Contains(topic) && t.Text.Contains(topic.Split('.')[0] + ".")).Text ?? throw new UserError("NOT_FOUND", $"нет темы {topic}", Topics.Select(t => t.Topic).ToArray());
}
