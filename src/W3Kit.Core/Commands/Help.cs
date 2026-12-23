using W3Kit.Edit;

namespace W3Kit.Commands;

/// <summary>Help on demand: does not take up agent context until needed.</summary>
public static class Help
{
    static readonly (string Topic, string Text)[] Topics =
    [
        ("edit", """
        A batch of operations: {"dry_run": false, "summary": "what was done", "ops": [{"op": "...", ...}]}. Everything is applied or nothing is.
        The script and references are checked automatically after an edit: if an error appears, nothing is written.
        Topics: objects, placement, terrain, triggers, assets, cinema, settings, render. History: undo, redo, log.
        """),
        ("objects", """
        object.create  kind, base, id?, set?     a new object based on a game object or your own. Without id a free one is picked
        object.set     id, set, kind?            change fields, also works for game objects
        object.reset   id, fields[]              return fields to the base values
        object.delete  id                        delete your own object if nothing uses it
        kind: unit item ability buff upgrade destructable doodad
        set: {"unam": "Guardian", "uhpm": 650, "uabi": ["Adef", "A000"]}. Field codes: data find <word> kind=field.
        Fields with levels: one value for all levels, a list [6, 5, 4] or a single level "acdn@2": 5. Number of levels: alev.
        The player sees tooltips and the icon of an ability, not anam: set atp1 (title with hotkey), aub1 (description), aret and arut (learn screen), aart and arar (icons).
        Hero: a base that starts with a capital letter (Hpal, Obla, Udea, Edem). Class name is unam, hero names are upro, hero abilities are uhab.
        """),
        ("placement", """
        unit.add       type, at[x,y], owner, facing?, hp?, mana?, level?, gold?, acquire?     a unit or an item
        unit.set       n and the same fields except type     n is the number from find
        unit.remove    n
        doodad.add     type, at, facing?, scale?, variation?, snap?     trees and gates snap to the grid of 64
        doodad.set / doodad.remove     n
        region.add     name, rect[left, bottom, right, top], weather?     gg_rct_<name> in the script
        region.set     name, rect     region.remove  name
        owner: 0-11, hostile (neutral hostile), passive (neutral passive). facing in degrees: 0 is right, 90 is up, default 270.
        doodad.scatter area, types[], spacing?=128, density?=1, scale?=[0.8, 1.2], seed?     forest or rocks; avoids water, cliffs, units and start locations
        doodad.clear   area, types[]?
        Area works as in the terrain topic. Height, pathing, minimap and icons are recalculated automatically. Trees: LTlt (Lordaeron), ATtr (Ashenvale), WTst (winter), BTtw (Barrens), NTtw (Northrend).
        """),
        ("terrain", """
        Area, pick one: circle [x, y, radius] | rect [left, bottom, right, top] | path [[x, y], ...] and width | all true
        terrain.raise    area, by, falloff?=smooth     raise or lower: hill, pit
        terrain.flatten  area, to?=0, falloff?=flat     level the ground, to is the height above the cliff level
        terrain.smooth   area, passes?=2
        terrain.noise    area, height?=48, size?=1024, seed?     soft bumps
        terrain.cliff    area, level (0-14, normal ground is 2) or by, cliff?     cliff; neighbors follow if the step is more than 2
        terrain.ramp     at[x, y], width?=512, up? (north south east west)     a climb of 1 level at a straight cliff edge not shorter than 256
        terrain.water    area, depth?=shallow (can wade) | deep (cannot walk) | none, bank?=slope | cliff, level?
        terrain.tile     area, tile, density?=1, seed?     ground type. Codes are in the terrain output, up to 16 per map
        The grid step is 128. Order: cliffs, ramps, water, heights, ground, doodads, units. To check: terrain shows the map as text, with path it tells whether there is a way.
        """),
        ("triggers", """
        trigger.add    name, text, category?     text - JASS with a function InitTrig_<name>, it runs when the map starts
        trigger.set    name, text                replace the text. A block (GUI) trigger becomes a text one
        trigger.remove name
        variable.add   name, type, array?, value?     global udg_<name>
        function.set   text, before?     add or replace functions right in the script, for maps without a trigger tree
        function.remove name
        The trigger variable gg_trg_<name> is declared for you. Spaces in the name become _. Functions must stand above the ones that call them.
        Only 1.27b JASS: no vJass and no Blz*. Leaks: free location, group, effect. Example:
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
        asset.add      source, path?, replace?, size?     put your file into the map. Without path it goes to war3mapImported\<name>
        asset.remove   path
        icon.add       source, name, passive?, replace?     image -> BTN<name>.blp 64x64 with a frame and a dimmed DISBTN<name>.blp. Passive ones are PASBTN without a frame
        source: full path or a path from the project folder. path is the path inside the map, fields and script refer to it.
        Models: mdx version 800 (Reforged models will not work). Add model textures at exactly the paths written in the model: a warning names the missing ones.
        obj -> mdx: height? (height in game, a footman is about 90) or scale?, up? (y | z), turn? (degrees; the model must face along the X axis). Textures come from the mtl. The model is static: Stand and Death. A material with team in its name gets the player color.
        Images: png jpg bmp -> blp up to 512 pixels (size sets another limit), 256 colors and transparency. blp (BLP1) and tga are stored as is.
        Where to put it: unit model umdl, scale usca, selection circle ussc, icon uico; item ifil and iico; ability aart and arar; doodad dfil; projectile ua1m.
        To check: render object <id>. The map size is in the reply of build.
        """),
        ("cinema", """
        sound.add      name, source? (wav or mp3) | path? (a game or map file), music?, loop?, is3d?, volume?=127, pitch?=1, replace?     global gg_snd_<name>
        sound.remove   name
        camera.add     name, at[x,y], distance?=1650, angle?=304, rotation?=90, z?=0, fov?=70, roll?=0, far?=5000     global gg_cam_<name>
        camera.set / camera.remove     name
        cinematic.add  name, shots[], start?=map | none, skip?=true (Esc), fade?=true, then?=function to call afterwards, replace?     trigger gg_trg_<name>
        angle: 270 - straight down, 304 the normal game view, 345 almost ground level. rotation: view direction, 90 is north. To see the frame: render scene with camera.
        shots: [{camera, move? (seconds of flight to it), to? (a camera to glide to during the whole shot), unit?, speaker?, text?, owner?=0, sound?, time?, run? (a function at the start of the shot)}]
        time defaults to the voice length or the reading time. unit is the unit id for the portrait. Example:
        {"op":"cinematic.add","name":"Intro","then":"Start_Waves","shots":[{"camera":"far","to":"near","time":4},{"camera":"hero","unit":"Hpal","speaker":"Arden","text":"To arms!","sound":"v1"}]}
        Sound in the script: StartSound(gg_snd_x); at a map point use is3d, a mono file and SetSoundPosition. Music: music true, then gg_snd_x is a string: ClearMapMusic() and PlayMusic(gg_snd_x).
        The world does not stop during a cinematic: start the waves from then.
        """),
        ("settings", """
        map.set        name?, author?, description?, recommended?, loadingTitle?, loadingSubtitle?, loadingText?, melee?
        player.set     slot, name?, race? (selectable human orc undead nightelf), start?[x,y], controller? (user computer neutral rescuable)
        force.set      forces: [{name, players: [0, 1], allied?=true, vision?=true}]     all forces at once, each player in exactly one. For a single-player map new adds computer player 1 in another force: the game will not start without it
        string.set     text, id?     a map string; without id a new one is created
        constant.set   key, value, section?, file? (misc - gameplay constants, skin - interface)
        There are no operations yet for adding new players to an existing map or for tech availability.
        """),
        ("render", """
        map      top-down scheme with coordinates, fast: placement, terrain, passages. diff N shows what changed after edit N, 0 means since import
        scene    in-game view: models, cliffs, ramps, water, shadows
        object   card by id: model, icon, numbers, tooltip
        Frame: rect (left, bottom, right, top) | at x,y | n number of a unit or doodad | camera name of a map camera. Without it the whole map.
        scene: view game (at a point, as in game) | over (the whole map at an angle) | top (straight down); distance 1650, pitch 56, yaw 90 are the game values.
        layers: units doodads regions grid labels pathing. pathing: red cannot be walked, yellow cannot be built on.
        In the reply objects with px is the place in the frame. missing is what neither the map nor the game has, a bright cube stands in for the model.
        From a scheme pixel to a map point: the formula toMap.
        check does not see a building that blocks a ramp or passage: look at the picture after placing buildings.
        """),
    ];
    public static string Get(string? topic) => topic is null or "" ? "Topics: " + string.Join(", ", Topics.Select(t => t.Topic)) + "\n\n" + Topics[0].Text
        : Topics.FirstOrDefault(t => t.Topic == topic).Text ?? Topics.FirstOrDefault(t => Editor.Names.Contains(topic) && t.Text.Contains(topic.Split('.')[0] + ".")).Text ?? throw new UserError("NOT_FOUND", $"no topic {topic}", Topics.Select(t => t.Topic).ToArray());
}
