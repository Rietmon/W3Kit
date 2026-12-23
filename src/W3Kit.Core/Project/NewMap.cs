using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using W3Kit.Edit;
using W3Kit.Formats;
using W3Kit.Game;
using W3Kit.World;

namespace W3Kit.Project;

/// <summary>An empty map from scratch: flat ground, player start locations, a script that World Editor recognizes as its own.</summary>
public static class NewMap
{
    static readonly Dictionary<char, (string Light, string Sound)> Look = new()
    {
        ['A'] = ("Ashenvale", "Ashenvale"), ['B'] = ("Lordaeron", "Barrens"), ['C'] = ("Felwood", "Felwood"), ['F'] = ("Lordaeron", "LordaeronFall"), ['I'] = ("Lordaeron", "IceCrown"), ['J'] = ("Dalaran", "DalaranRuins"), ['K'] = ("Lordaeron", "BlackCitadel"), ['L'] = ("Lordaeron", "LordaeronSummer"),
        ['N'] = ("Lordaeron", "Northrend"), ['O'] = ("Lordaeron", "BlackCitadel"), ['Q'] = ("Lordaeron", "VillageFall"), ['V'] = ("Lordaeron", "Village"), ['W'] = ("Lordaeron", "LordaeronWinter"), ['X'] = ("Dalaran", "Dalaran"), ['Y'] = ("Lordaeron", "CityScape"), ['Z'] = ("Lordaeron", "SunkenRuins"),
    };
    static string N(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);

    public static byte[] Create(GameData game, string name, int w, int h, char tileset, int players)
    {
        if (!Look.TryGetValue(tileset, out var look)) throw new UserError("BAD_VALUE", $"no tileset {tileset}", Look.Select(k => $"{k.Key} ({k.Value.Sound})").ToArray());
        if (w % 32 != 0 || h % 32 != 0 || w is < 32 or > 256 || h is < 32 or > 256) throw new UserError("BAD_VALUE", "size: sides from 32 to 256, multiples of 32", "64x64", "96x96", "128x128"); if (players is < 1 or > 12) throw new UserError("BAD_VALUE", "players: from 1 to 12"); if (name.Length is 0 or > 100) throw new UserError("BAD_VALUE", "name: from 1 to 100 characters");
        var terr = game.Table(@"TerrainArt\Terrain.slk"); var cliffs = game.Table(@"TerrainArt\CliffTypes.slk"); var cl = cliffs.Ids.Where(i => i[1] == tileset).ToArray(); var tiles = terr.Ids.Where(i => i[0] == tileset).Take(16).ToArray();
        // Grass or snow goes first: the map starts on it.
        int basic = Array.FindIndex(tiles, i => i[1..].StartsWith("grs") || i.EndsWith("snw") || i.EndsWith("gsb")); if (basic < 0) basic = 0;
        var t = new Terrain { Tileset = tileset, Tiles = tiles, Cliffs = cl, Columns = w + 1, Rows = h + 1, OffsetX = -w * 64, OffsetY = -h * 64, Corners = new Terrain.Corner[(w + 1) * (h + 1)] };
        const int L = 6, R = 6, B = 4, T = 8;
        for (int y = 0; y <= h; y++) for (int x = 0; x <= w; x++) t.At(x, y) = new() { Ground = 0x2000, Water = 0x2000, Layer = 2, CliffType = 15, Tile = (byte)basic, GroundVariation = Editor.Variation(x, y), MapEdge = x < w && y < h && (x < L || x >= w - R || y < B || y >= h - T) };

        double l = t.OffsetX + L * 128, b = t.OffsetY + B * 128, r = -t.OffsetX - R * 128, u = -t.OffsetY - T * 128, cx = (l + r) / 2, cy = (b + u) / 2; var strings = new JsonObject(); string Str(string s) { strings[(strings.Count + 1).ToString()] = s; return $"TRIGSTR_{strings.Count:D3}"; }
        // The 1.27b game does not start a map with a single slot (NEED_MORE_THAN_ONE): a single-player map needs a computer player in another force.
        bool solo = players == 1; int slots = solo ? 2 : players, flags = 0xDC10 | (solo ? 0x60 : 0);
        var starts = Enumerable.Range(0, slots).Select(i => solo ? (X: cx, Y: i == 0 ? cy : Math.Round((cy + (u - b) * .34) / 64) * 64) : (X: Math.Round((cx + (r - l) * .34 * Math.Cos(Math.PI * (1 - 2.0 * i / players))) / 64) * 64, Y: Math.Round((cy + (u - b) * .34 * Math.Sin(Math.PI * (1 - 2.0 * i / players))) / 64) * 64)).ToArray();
        var pl = new JsonArray(); for (int i = 0; i < slots; i++) pl.Add((JsonNode)new JsonObject { ["slot"] = i, ["type"] = solo && i == 1 ? 2 : 1, ["race"] = 1 + i % 4, ["fixedStart"] = solo ? 1 : 0, ["name"] = Str(solo && i == 1 ? "Opponent" : $"Player {i + 1}"), ["x"] = starts[i].X, ["y"] = starts[i].Y });
        var force = Str("Force 1"); string title = Str(name), rec = Str(solo ? "1" : $"1-{players}"), desc = Str("Map created with w3kit"), author = Str("w3kit");
        var info = new JsonObject
        {
            ["version"] = 25, ["saves"] = 1, ["editorVersion"] = 6059, ["name"] = title, ["author"] = author, ["description"] = desc, ["recommendedPlayers"] = rec,
            ["camera.left"] = l + 512, ["camera.bottom"] = b + 256, ["camera.right"] = r - 512, ["camera.top"] = u - 256, ["camera.left2"] = l + 512, ["camera.top2"] = u - 256, ["camera.right2"] = r - 512, ["camera.bottom2"] = b + 256,
            ["margin.left"] = L, ["margin.right"] = R, ["margin.bottom"] = B, ["margin.top"] = T, ["playableWidth"] = w - L - R, ["playableHeight"] = h - B - T, ["flags"] = flags, ["tileset"] = tileset.ToString(),
            ["fog.type"] = 0, ["fog.start"] = 3000, ["fog.end"] = 5000, ["fog.density"] = 0.5, ["fog.rgba"] = "000000FF", ["weather"] = "", ["lightEnvironment"] = "", ["players"] = pl,
            ["forces"] = solo ? new JsonArray(new JsonObject { ["flags"] = 0, ["players"] = -3, ["name"] = force }, new JsonObject { ["flags"] = 0, ["players"] = 2, ["name"] = Str("Force 2") }) : new JsonArray(new JsonObject { ["flags"] = 0, ["players"] = -1, ["name"] = force }), ["upgrades"] = new JsonArray(), ["tech"] = new JsonArray(), ["randomUnits"] = new JsonArray(), ["randomItems"] = new JsonArray(),
        };
        var units = new JsonArray(); for (int i = 0; i < slots; i++) units.Add((JsonNode)new JsonObject { ["id"] = "sloc", ["x"] = starts[i].X, ["y"] = starts[i].Y, ["z"] = 0, ["angle"] = 270, ["owner"] = i, ["n"] = i });
        var field = PlayField.Of(t, info); var tree = new JsonObject { ["version"] = 7, ["categories"] = new JsonArray(new JsonObject { ["id"] = 0, ["name"] = "Initialization" }), ["unknown"] = 2, ["variables"] = new JsonArray(), ["triggers"] = new JsonArray() };
        byte[] J(JsonObject o, Action<BinJson, JsonObject> f) => BinJson.Encode(BinJson.Parse(BinJson.Format(o)), f);
        var files = new Dictionary<string, byte[]?>
        {
            ["war3map.w3i"] = J(info, Codecs.Info), ["war3map.w3e"] = t.Write(), ["war3map.wpm"] = new Pathing(game).Compute(t, []), ["war3map.shd"] = Shadows.Compute(t), ["war3map.wts"] = Wts.Encode(strings, null),
            ["war3map.doo"] = J(new() { ["version"] = 8, ["subversion"] = 11, ["doodads"] = new JsonArray() }, Codecs.Doodads(false)), ["war3mapUnits.doo"] = J(new() { ["version"] = 8, ["subversion"] = 11, ["units"] = units }, Codecs.Units(false)),
            ["war3map.mmp"] = J(new() { ["version"] = 0, ["icons"] = new JsonArray(Minimap.Icons(units, field, game, x => x).ToArray<JsonNode>()) }, Codecs.Icons), ["war3mapMap.blp"] = Minimap.Render(t, field, game, _ => null, []),
            ["war3map.wtg"] = J(tree, Wtg.Format), ["war3map.wct"] = J(new() { ["version"] = 1, ["comment"] = "", ["texts"] = new JsonArray() }, Codecs.TriggerText), ["war3map.j"] = Encoding.UTF8.GetBytes(Script(starts, solo, title, desc, look, l, b, r, u).Replace("\n", "\r\n")),
        };
        files["(listfile)"] = Encoding.ASCII.GetBytes(string.Join("\r\n", files.Keys) + "\r\n"); return Mpq.Open(Mpq.Blank(name, flags, slots)).Rebuild(files, []);
    }

    static string Script((double X, double Y)[] starts, bool solo, string title, string desc, (string Light, string Sound) look, double l, double b, double r, double u)
    {
        int n = starts.Length; var s = new StringBuilder("""
            //===========================================================================
            // Map script: created with w3kit
            //===========================================================================
            globals
            endglobals

            function InitGlobals takes nothing returns nothing
            endfunction

            function InitCustomTriggers takes nothing returns nothing
            endfunction

            function RunInitializationTriggers takes nothing returns nothing
            endfunction

            function InitCustomPlayerSlots takes nothing returns nothing

            """.Replace("\r\n", "\n"));
        void A(string x) => s.Append(x).Append('\n'); string[] race = ["HUMAN", "ORC", "UNDEAD", "NIGHTELF"];
        for (int i = 0; i < n; i++) { A($"\n    // Player {i}"); A($"    call SetPlayerStartLocation( Player({i}), {i} )"); if (solo) A($"    call ForcePlayerStartLocation( Player({i}), {i} )"); A($"    call SetPlayerColor( Player({i}), ConvertPlayerColor({i}) )"); A($"    call SetPlayerRacePreference( Player({i}), RACE_PREF_{race[i % 4]} )"); A($"    call SetPlayerRaceSelectable( Player({i}), true )"); A($"    call SetPlayerController( Player({i}), MAP_CONTROL_{(solo && i == 1 ? "COMPUTER" : "USER")} )"); }
        A("\nendfunction\n\nfunction InitCustomTeams takes nothing returns nothing"); for (int i = 0; i < n; i++) A($"    call SetPlayerTeam( Player({i}), {(solo ? i : 0)} )"); A("endfunction\n\nfunction main takes nothing returns nothing");
        string C(double v, char sign, string side) => $"{N(v)} {sign} GetCameraMargin(CAMERA_MARGIN_{side})"; string le = C(l, '+', "LEFT"), bo = C(b, '+', "BOTTOM"), ri = C(r, '-', "RIGHT"), to = C(u, '-', "TOP");
        A($"    call SetCameraBounds( {le}, {bo}, {ri}, {to}, {le}, {to}, {ri}, {bo} )"); string D(string k) => $"\"Environment\\\\DNC\\\\DNC{look.Light}\\\\DNC{look.Light}{k}\\\\DNC{look.Light}{k}.mdl\""; A($"    call SetDayNightModels( {D("Terrain")}, {D("Unit")} )");
        A($"    call NewSoundEnvironment( \"Default\" )\n    call SetAmbientDaySound( \"{look.Sound}Day\" )\n    call SetAmbientNightSound( \"{look.Sound}Night\" )\n    call SetMapMusic( \"Music\", true, 0 )\n    call InitBlizzard(  )\n    call InitGlobals(  )\n    call InitCustomTriggers(  )\n    call RunInitializationTriggers(  )\n\nendfunction\n\nfunction config takes nothing returns nothing");
        A($"    call SetMapName( \"{title}\" )\n    call SetMapDescription( \"{desc}\" )\n    call SetPlayers( {n} )\n    call SetTeams( {n} )\n    call SetGamePlacement( MAP_PLACEMENT_TEAMS_TOGETHER )\n"); for (int i = 0; i < n; i++) A($"    call DefineStartLocation( {i}, {N(starts[i].X)}, {N(starts[i].Y)} )"); A("\n    // Player setup\n    call InitCustomPlayerSlots(  )"); if (solo) A("    call InitCustomTeams(  )"); else { for (int i = 0; i < n; i++) A($"    call SetPlayerSlotAvailable( Player({i}), MAP_CONTROL_USER )"); A("    call InitGenericPlayerSlots(  )"); } A("endfunction"); return s.ToString();
    }
}
