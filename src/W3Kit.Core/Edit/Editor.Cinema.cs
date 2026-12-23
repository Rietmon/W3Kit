using System.Text;
using System.Text.Json.Nodes;

namespace W3Kit.Edit;

/// <summary>Cameras and cinematics.</summary>
public sealed partial class Editor
{
    JsonArray Cameras => Rows("placed/cameras.json", "cameras", 0);
    static readonly (string Arg, string Key, double Def, double Min, double Max, string Field)[] Lens =
    [
        ("z", "zOffset", 0, -2000, 5000, "ZOFFSET"), ("rotation", "rotation", 90, -360, 720, "ROTATION"), ("angle", "attack", 304, 0, 360, "ANGLE_OF_ATTACK"), ("distance", "distance", 1650, 50, 10000, "TARGET_DISTANCE"),
        ("roll", "roll", 0, -360, 360, "ROLL"), ("fov", "fov", 70, 10, 150, "FIELD_OF_VIEW"), ("far", "farZ", 5000, 500, 20000, "FARZ"),
    ];
    JsonObject Cam(string n) => Cameras.FirstOrDefault(c => S(c!, "name") == n)?.AsObject() ?? throw new UserError("NOT_FOUND", $"no camera {n}", Close(n, Cameras.Select(c => S(c!, "name"))));
    void Lenses(OpArgs a, JsonObject o)
    {
        if (a.Nums("at", 2) is { } p) { o["x"] = p[0]; o["y"] = p[1]; }
        foreach (var l in Lens) if (a.Num(l.Arg) is { } v) o[l.Key] = v >= l.Min && v <= l.Max ? v : throw new UserError("BAD_VALUE", $"{l.Arg}: from {l.Min} to {l.Max}");
    }
    void CameraScript(JsonObject o)
    {
        var g = "gg_cam_" + J(S(o, "name")); CameraLines(g); Script.AddLine("CreateCameras", $"set {g} = CreateCameraSetup(  )");
        foreach (var l in Lens) Script.AddLine("CreateCameras", $"call CameraSetupSetField( {g}, CAMERA_FIELD_{l.Field}, {N(D(o, l.Key, l.Def))}, 0.0 )"); Script.AddLine("CreateCameras", $"call CameraSetupSetDestPosition( {g}, {N(D(o, "x"))}, {N(D(o, "y"))}, 0.0 )");
    }
    void CameraLines(string g) => Script.RemoveLines("CreateCameras", $@"^\s*(set\s+{g}\s*=|call\s+CameraSetupSet\w+\(\s*{g}\b)");
    void CameraAdd(OpArgs a)
    {
        var n = NewName(a.Need("name")); var g = "gg_cam_" + J(n); if (Script.HasGlobal(g) || Cameras.Any(c => J(S(c!, "name")) == J(n))) throw new UserError("EXISTS", $"camera {n} already exists", "camera.set"); if (!a.Has("at")) throw new UserError("MISSING", "missing at: [x, y], the point the camera looks at");
        var o = new JsonObject { ["x"] = 0, ["y"] = 0 }; foreach (var l in Lens) o[l.Key] = l.Def; o["nearZ"] = 100; o["name"] = n; Lenses(a, o); Cameras.Add((JsonNode)o); Script.AddGlobal($"camerasetup             {g} = null");
        EnsureInit("CreateCameras", "CreateAllDestructables", "CreateAllItems", "CreateAllUnits", UnitsFn); CameraScript(o); New("camera", n);
    }
    void CameraSet(OpArgs a) { var o = Cam(a.Need("name")); if (Script.Function("CreateCameras") is null) throw new UserError("NOT_IN_SCRIPT", "camera creation was not found in the script"); Lenses(a, o); CameraScript(o); }
    void CameraRemove(OpArgs a) { var o = Cam(a.Need("name")); var g = "gg_cam_" + J(S(o, "name")); CameraLines(g); Script.RemoveGlobal(g); if (Script.Count(g) is > 0 and var c) throw new UserError("IN_USE", $"camera {S(o, "name")} is still mentioned in the script: {c} times"); Cameras.Remove(o); }

    /// <summary>A cinematic in one operation: a list of shots becomes an ordinary text trigger.</summary>
    void CinematicAdd(OpArgs a)
    {
        var name = NewName(a.Need("name")); var n = J(name); bool replace = a.Bool("replace") ?? false, skip = a.Bool("skip") ?? true, fade = a.Bool("fade") ?? true; var start = a.Str("start") ?? "map"; if (start is not ("map" or "none")) throw new UserError("BAD_VALUE", "start: map (right after loading) or none (started from your own trigger)");
        var then = a.Str("then"); if (a.Node("shots") is not JsonArray { Count: > 0 } shots) throw new UserError("MISSING", "missing shots: a list of shots"); var stop = $"udg_cine_{n}_stop"; var b = new StringBuilder(); var used = new HashSet<string>(); double total = 0; void L(string s) => b.Append("    ").Append(s).Append('\n');
        string Fn(string f) => Script.Function(f) is not null ? $"call ExecuteFunc( \"{f}\" )" : throw new UserError("NOT_FOUND", $"no function {f}: add it before the cinematic", Close(f, Script.Functions()));
        foreach (var node in shots)
        {
            if (node is not JsonObject so) throw new UserError("BAD_VALUE", "a shot is an object"); var s = new OpArgs(so); L($"if not {stop} then");
            if (s.Str("run") is { } run) L("    " + Fn(run));
            if (s.Str("camera") is { } cam) L($"    call CameraSetupApplyForceDuration( gg_cam_{J(S(Cam(cam), "name"))}, true, {N(Math.Max(0, s.Num("move") ?? 0), "0.0#")} )"); else if (s.Has("move")) throw new UserError("BAD_VALUE", "move - is the flight time to the camera, it needs camera");
            string? text = s.Str("text"), unit = s.Str("unit"), speaker = s.Str("speaker"); var snd = s.Str("sound") is { } sn ? Sound(sn) : null; if (snd is not null && ((int)D(snd, "flags") & 8) != 0) throw new UserError("BAD_VALUE", "sound: this is music, a line of speech needs an ordinary sound"); double voice = snd is null ? 0 : SoundMs(snd) / 1000.0, time = s.Num("time") ?? (snd is not null ? voice + .5 : text is not null ? Math.Max(2.5, text.Length / 14.0 + 1) : throw new UserError("MISSING", "a shot without speech and sound needs time, seconds")); if (time is <= 0 or > 600) throw new UserError("BAD_VALUE", "time: seconds, up to 600");
            if (time < voice) Warnings.Add($"{name}: the shot is shorter than the voice ({N(time, "0.0#")} s against {N(voice, "0.0#")} s), the lines will overlap");
            if (s.Str("to") is { } to) L($"    call CameraSetupApplyForceDuration( gg_cam_{J(S(Cam(to), "name"))}, true, {N(time, "0.0#")} )");
            if (text is not null) { if (unit is not null && !Known(Game.GameData.KindOf("unit"), unit)) throw new UserError("NOT_FOUND", $"no unit {unit}"); int owner = s.Int("owner") ?? 0; if (owner is < 0 or > 11) throw new UserError("BAD_VALUE", "owner: player from 0 to 11, their color is used for the portrait"); if (Encoding.UTF8.GetByteCount(text) > 1000) throw new UserError("BAD_VALUE", "text is longer than 1000 bytes: split it into shots"); L($"    call SetCinematicScene( {(unit is null ? "0" : $"'{unit}'")}, GetPlayerColor( Player({owner}) ), {Q(speaker ?? "")}, {Q(text)}, {N(time, "0.0#")}, {N(snd is null ? time : voice, "0.0#")} )"); }
            else if (unit is not null || speaker is not null) throw new UserError("MISSING", "unit and speaker are only used together with text"); else L("    call EndCinematicScene(  )");
            if (snd is not null) { used.Add(S(snd, "name")); L($"    call StartSound( {S(snd, "name")} )"); }
            L($"    call Trig_{n}_Wait( {N(time, "0.0#")} )"); L("endif"); s.Done(); total += time;
        }
        var t = new StringBuilder(); t.Append($$"""
            function Trig_{{n}}_Wait takes real seconds returns nothing
                local timer t = CreateTimer()
                call TimerStart( t, seconds, false, null )
                loop
                    exitwhen {{stop}} or TimerGetRemaining( t ) <= 0.0
                    call TriggerSleepAction( 0.1 )
                endloop
                call DestroyTimer( t )
                set t = null
            endfunction
            function Trig_{{n}}_Actions takes nothing returns nothing
                set {{stop}} = false
                call CinematicModeBJ( true, bj_FORCE_ALL_PLAYERS )

            """.Replace("\r", ""));
        if (fade) t.Append("    call CinematicFadeBJ( bj_CINEFADETYPE_FADEIN, 1.5, \"ReplaceableTextures\\\\CameraMasks\\\\Black_mask.blp\", 0.0, 0.0, 0.0, 0.0 )\n"); t.Append(b); foreach (var g in used) t.Append($"    call StopSound( {g}, false, true )\n");
        t.Append("    call EndCinematicScene(  )\n    call CinematicModeBJ( false, bj_FORCE_ALL_PLAYERS )\n    call ResetToGameCamera( 0.0 )\n    call PanCameraToTimed( GetPlayerStartLocationX( GetLocalPlayer() ), GetPlayerStartLocationY( GetLocalPlayer() ), 0.0 )\n"); if (then is not null) t.Append("    " + Fn(then) + "\n"); t.Append("endfunction\n");
        if (skip) t.Append($"function Trig_{n}_Skip takes nothing returns nothing\n    set {stop} = true\nendfunction\n"); t.Append($"function InitTrig_{n} takes nothing returns nothing\n"); if (skip) t.Append("    local trigger esc = CreateTrigger()\n    local integer i = 0\n"); t.Append($"    set gg_trg_{n} = CreateTrigger()\n"); if (start == "map") t.Append($"    call TriggerRegisterTimerEvent( gg_trg_{n}, 0.01, false )\n"); t.Append($"    call TriggerAddAction( gg_trg_{n}, function Trig_{n}_Actions )\n");
        if (skip) t.Append($"    loop\n        exitwhen i > 11\n        call TriggerRegisterPlayerEvent( esc, Player(i), EVENT_PLAYER_END_CINEMATIC )\n        set i = i + 1\n    endloop\n    call TriggerAddAction( esc, function Trig_{n}_Skip )\n    set esc = null\n"); t.Append("endfunction\n");
        if (!Script.HasGlobal(stop)) VariableAdd(new(new() { ["name"] = stop[4..], ["type"] = "boolean" })); var op = new OpArgs(new() { ["name"] = name, ["text"] = t.ToString() });
        if (replace && Script.Function("InitTrig_" + n) is not null) TriggerSet(op); else TriggerAdd(op); if (start == "none") Warnings.Add($"{name}: the cinematic is started with the line call TriggerExecute( gg_trg_{n} )"); Warnings.Add($"{name}: length {N(total)} s. Combat goes on meanwhile: stop the waves or play the cinematic before them");
    }
}
