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
        Темы: objects, placement, terrain, triggers, assets, cinema, settings, render. Откат: undo, redo, log.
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
        doodad.scatter область, types[], spacing?=128, density?=1, scale?=[0.8, 1.2], seed?     лес или камни; обходит воду, клиффы, юнитов и старты
        doodad.clear   область, types[]?
        Область - как в теме terrain. Высота, проходимость, миникарта и значки пересчитываются сами. Деревья: LTlt (Лордерон), ATtr (Ясеневый лес), WTst (зима), BTtw (Степи), NTtw (Нортренд).
        """),
        ("terrain", """
        Область, одна на выбор: circle [x, y, радиус] | rect [слева, снизу, справа, сверху] | path [[x, y], ...] и width | all true
        terrain.raise    область, by, falloff?=smooth     поднять или опустить: холм, яма
        terrain.flatten  область, to?=0, falloff?=flat     выровнять, to - высота над уровнем клиффа
        terrain.smooth   область, passes?=2
        terrain.noise    область, height?=48, size?=1024, seed?     мягкие неровности
        terrain.cliff    область, level (0-14, обычная земля 2) или by, cliff?     обрыв; соседи подтянутся, если перепад больше 2
        terrain.ramp     at[x, y], width?=512, up? (north south east west)     подъём на 1 уровень у прямого края клиффа не короче 256
        terrain.water    область, depth?=shallow (вброд) | deep (не пройти) | none, bank?=slope | cliff, level?
        terrain.tile     область, tile, density?=1, seed?     тип земли. Коды - в выводе terrain, до 16 на карту
        Сетка 128 единиц. Порядок: клиффы, рампы, вода, высоты, земля, декорации, юниты. Проверка: terrain покажет карту текстом, а с path ответит, есть ли проход.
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
        ("assets", """
        asset.add      source, path?, replace?, size?     свой файл в карту. Без path ляжет в war3mapImported\<имя>
        asset.remove   path
        icon.add       source, name, passive?, replace?     картинка -> BTN<name>.blp 64x64 с рамкой и тусклая DISBTN<name>.blp. У пассивной PASBTN без рамки
        source: полный путь или путь от папки проекта. path - путь внутри карты, на него ссылаются поля и скрипт.
        Модели: mdx версии 800 (модели Reforged не подойдут). Текстуры модели добавь ровно по тем путям, что в ней записаны: недостающие назовёт предупреждение.
        obj -> mdx: height? (высота в игре, пехотинец около 90) или scale?, up? (y | z), turn? (градусы; лицо модели должно смотреть по оси X). Текстуры берутся из mtl. Модель неподвижная: Stand и Death. Материал с team в имени - цвет игрока.
        Картинки: png jpg bmp -> blp до 512 точек (size - другой предел), 256 цветов и прозрачность. blp (BLP1) и tga кладутся как есть.
        Куда вписать: модель юнита umdl, масштаб usca, круг выбора ussc, иконка uico; предмет ifil и iico; способность aart и arar; декорация dfil; снаряд ua1m.
        Проверить: render object <код>. Размер карты - в ответе build.
        """),
        ("cinema", """
        sound.add      name, source? (wav или mp3) | path? (файл игры или карты), music?, loop?, is3d?, volume?=127, pitch?=1, replace?     глобальная gg_snd_<имя>
        sound.remove   name
        camera.add     name, at[x,y], distance?=1650, angle?=304, rotation?=90, z?=0, fov?=70, roll?=0, far?=5000     глобальная gg_cam_<имя>
        camera.set / camera.remove     name
        cinematic.add  name, shots[], start?=map | none, skip?=true (Esc), fade?=true, then?=функция после ролика, replace?     триггер gg_trg_<имя>
        angle: 270 - прямо сверху, 304 - обычная игра, 345 - почти с земли. rotation: куда смотрит камера, 90 - на север. Кадр: render scene с camera.
        shots: [{camera, move? (секунды перелёта к ней), to? (камера, к которой плавно едем весь кадр), unit?, speaker?, text?, owner?=0, sound?, time?, run? (функция в начале кадра)}]
        time по умолчанию - длина голоса или времени чтения. unit - код юнита для портрета. Пример:
        {"op":"cinematic.add","name":"Intro","then":"Start_Waves","shots":[{"camera":"far","to":"near","time":4},{"camera":"hero","unit":"Hpal","speaker":"Арден","text":"К оружию!","sound":"v1"}]}
        Звук в скрипте: StartSound(gg_snd_x); в точке карты - is3d и моно файл, SetSoundPosition. Музыка: music true, тогда gg_snd_x - строка: ClearMapMusic() и PlayMusic(gg_snd_x).
        Мир во время ролика не стоит: волны запускай из then.
        """),
        ("settings", """
        map.set        name?, author?, description?, recommended?, loadingTitle?, loadingSubtitle?, loadingText?, melee?
        player.set     slot, name?, race? (selectable human orc undead nightelf), start?[x,y], controller? (user computer neutral rescuable)
        force.set      forces: [{name, players: [0, 1], allied?=true, vision?=true}]     все команды сразу, каждый игрок ровно в одной. В карте на одного игрока new добавляет компьютерного игрока 1 в другой команде: без него игра не начнётся
        string.set     text, id?     строка карты; без id создаётся новая
        constant.set   key, value, section?, file? (misc - игровые константы, skin - интерфейс)
        Новых игроков в готовую карту и доступность технологий командами пока не добавить.
        """),
        ("render", """
        map      схема сверху с координатами, быстро: расстановка, рельеф, проходы. diff N - что изменилось после правки N, 0 - с импорта
        scene    вид из игры: модели, клиффы, рампы, вода, тени
        object   карточка по id: модель, иконка, числа, подсказка
        Кадр: rect (слева, снизу, справа, сверху) | at x,y | n номер юнита или декорации | camera имя камеры из карты. Без него - вся карта.
        scene: view game (у точки, как в игре) | over (вся карта под углом) | top (сверху); distance 1650, pitch 56, yaw 90 - как в игре.
        layers: units doodads regions grid labels pathing. pathing: красное - нельзя ходить, жёлтое - нельзя строить.
        В ответе objects с px - место в кадре. missing - чего нет ни в карте, ни в игре, вместо модели яркий куб.
        Из пикселя схемы в точку карты - формула toMap.
        check не видит здание, перекрывшее рампу или проход: после расстановки зданий смотри картинку.
        """),
    ];
    public static string Get(string? topic) => topic is null or "" ? "Темы: " + string.Join(", ", Topics.Select(t => t.Topic)) + "\n\n" + Topics[0].Text
        : Topics.FirstOrDefault(t => t.Topic == topic).Text ?? Topics.FirstOrDefault(t => Editor.Names.Contains(topic) && t.Text.Contains(topic.Split('.')[0] + ".")).Text ?? throw new UserError("NOT_FOUND", $"нет темы {topic}", Topics.Select(t => t.Topic).ToArray());
}
