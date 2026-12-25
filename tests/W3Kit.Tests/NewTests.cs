using System.Text.Json.Nodes;
using W3Kit.Commands;
using W3Kit.Formats;
using W3Kit.Project;

namespace W3Kit.Tests;

/// <summary>A map from scratch on every tileset: the check is clean, a cliff with a ramp is passable, a new ability has its own tooltips.</summary>
static class NewTests
{
    static void Files(string dir)
    {
        var d = Path.Combine(dir, "build"); Directory.CreateDirectory(d); using (var b = new System.Drawing.Bitmap(60, 30)) { for (int y = 0; y < 30; y++) for (int x = 0; x < 60; x++) b.SetPixel(x, y, System.Drawing.Color.FromArgb(x * 4, x * 4, y * 8, 90)); b.Save(Path.Combine(d, "pic.png")); }
        File.WriteAllText(Path.Combine(d, "cube.obj"), "mtllib cube.mtl\nv -1 -1 -1\nv 1 -1 -1\nv 1 1 -1\nv -1 1 -1\nv -1 -1 1\nv 1 -1 1\nv 1 1 1\nv -1 1 1\nvt 0 0\nvt 1 0\nvt 1 1\nvt 0 1\nusemtl skin\nf 5/1 6/2 7/3 8/4\nf 2/1 1/2 4/3 3/4\nf 6/1 2/2 3/3 7/4\nf 1/1 5/2 8/3 4/4\nusemtl team\nf 8 7 3 4\nf 1 2 6 5\n"); File.WriteAllText(Path.Combine(d, "cube.mtl"), "newmtl skin\nmap_Kd pic.png\n");
        using var w = new BinaryWriter(File.Create(Path.Combine(d, "beep.wav"))); w.Write("RIFF"u8); w.Write(36 + 22050); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(22050); w.Write(44100); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(22050); w.Write(new byte[22050]);
    }
    public static int Run(string game, string pjass)
    {
        int fail = 0; var root = Path.Combine(Path.GetTempPath(), "w3kit-new-test-" + Guid.NewGuid().ToString("N")[..8]); Directory.CreateDirectory(root); (string, int)[] size = [("64x64", 2), ("32x32", 1), ("96x64", 4), ("128x128", 12)]; int i = 0;
        void Check(bool c, string what) { if (!c) throw new Exception(what); }
        try
        {
            Parallel.ForEach("ABCFIJKLNOQVWXYZ".Select((t, k) => (t, k)), new ParallelOptions { MaxDegreeOfParallelism = 4 }, tk =>
            {
                var t = tk.t; Interlocked.Increment(ref i); var (s, n) = size[tk.k % size.Length]; var dir = Path.Combine(root, t.ToString()); string step = "creation";
                try
                {
                    using var w = new Workspace(game, dir, pjass); w.New(dir, "Test", s, t.ToString(), n); var c = w.Check(true, 50, 0); Check(c["issues"]!.AsArray().Count == 0, c.ToJsonString()); step = "terrain"; var p = MapProject.Open(dir);
                    JsonObject E(string ops) => w.Edit(JsonNode.Parse(ops)!.AsArray(), false, null);
                    JsonArray Way() => w.Terrain(null, null, [0, 0, 0, -1100]) is var r && r["reachable"]!.GetValue<bool>() ? new(1) : [];
                    E("""[{"op":"unit.add","type":"hfoo","owner":0,"at":[0,0]},{"op":"terrain.cliff","rect":[-600,-600,600,600],"level":3}]"""); Check(Way().Count == 0, "a cliff without a ramp is passable");
                    var z = p.Json("placed/units.json")!["units"]!.AsArray().First(u => u!["id"]!.ToString() == "hfoo")!["z"]!.GetValue<double>(); Check(Math.Abs(z - 128) < 1, $"the unit did not rise: {z}");
                    foreach (var up in new[] { "north", "south", "east", "west" })
                    {
                        step = "ramp " + up; int k = up is "north" or "east" ? -1 : 1; var at = up is "north" or "south" ? $"0,{600 * k}" : $"{600 * k},0"; E($$"""[{"op":"terrain.ramp","at":[{{at}}],"up":"{{up}}","width":384}]"""); Check(Way().Count == 1, "the ramp cannot be walked");
                        var g = Terrain.Read(File.ReadAllBytes(p.At("terrain/war3map.w3e"))); Check(g.Corners.Count(q => q.Ramp) == 12 && g.Corners.Where(q => q.Ramp).All(q => q.CliffType < g.Cliffs.Length), "ramp pattern"); using (var data = new W3Kit.Game.GameData(game)) { var rel = new W3Kit.Render.Relief(g, data); Check(rel.Ramps == 2 && rel.Missing.Count == 0, $"ramp in render: sides {rel.Ramps}, missing models {string.Join(", ", rel.Missing)}"); } w.Undo(false);
                    }
                    step = "foreign ground"; Terrain Land() => Terrain.Read(File.ReadAllBytes(p.At("terrain/war3map.w3e"))); E($$"""[{"op":"terrain.tile","tile":"{{Land().Tiles[1]}}","circle":[0,900,200]}]"""); Check(Land().CustomTileset == 0, "the flag was set for own ground");
                    E($$"""[{"op":"terrain.tile","tile":"{{(t == 'L' ? "Nsnw" : "Lgrs")}}","circle":[0,900,200]}]"""); var land = Land(); Check(land.CustomTileset == 1 && land.HasForeignTiles, "no custom tileset flag for foreign ground");
                    step = "water"; E("""[{"op":"terrain.water","path":[[-9000,-900],[9000,-900]],"width":700,"depth":"deep"}]""".Replace("9000", "2000")); Check(p.Json("info.json") is not null, "info");
                    if (n == 1) { var pl = p.Json("info.json")!; Check(pl["players"]!.AsArray().Count == 2 && pl["players"]![1]!["type"]!.GetValue<int>() == 2 && pl["forces"]!.AsArray().Count == 2, "a single-player map needs a computer opponent"); }
                    if (n > 1)
                    {
                        step = "forces"; string all = string.Join(",", Enumerable.Range(0, n - 1)); E($$"""[{"op":"player.set","slot":{{n - 1}},"controller":"computer"},{"op":"force.set","forces":[{"name":"People","players":[{{all}}]},{"name":"Enemies","players":[{{n - 1}}]}]}]""");
                        var j = File.ReadAllText(p.At("script/war3map.j")); Check(j.Contains($"SetPlayerController( Player({n - 1}), MAP_CONTROL_COMPUTER )") && j.Contains($"SetPlayerTeam( Player({n - 1}), 1 )") && j.Contains("call InitCustomTeams(  )") && !j.Contains("SetPlayerSlotAvailable"), "forces in the script");
                        try { E("""[{"op":"force.set","forces":[{"name":"Some","players":[0]}]}]"""); Check(false, "a player without a force was accepted"); } catch (UserError) { }
                    }
                    step = "ability"; E("""[{"op":"object.create","kind":"ability","base":"AHhb","id":"A000","set":{"anam":"My ability"}}]"""); var o = File.ReadAllText(p.At("objects/abilities.json")); Check(o.Contains("<A000,DataA1>") && !o.Contains("<AHhb,") && o.Contains("My ability, ["), "tooltips were left from the base");
                    foreach (var id in new[] { "ADEV", "a000", "AHHB" }) try { E($$"""[{"op":"object.create","kind":"ability","base":"AHhb","id":"{{id}}"}]"""); Check(false, $"id {id} differs only in letter case and was accepted"); } catch (UserError e) { Check(e.Code == "BAD_ID", $"{id}: {e.Code}"); }
                    step = "long text"; void Text(string s) => E($$"""[{"op":"object.set","id":"A000","set":{"aub1":"{{s}}"} }]"""); Text(new string('ж', 511) + "a"); w.Undo(false); try { Text(new string('ж', 512)); Check(false, "a text of 1024 bytes was accepted"); } catch (UserError e) { Check(e.Message.Contains("TEXT_TOO_LONG") || (e.ToString() + string.Join(" ", e.Suggest ?? [])).Contains("1024 bytes"), e.Message); }
                    step = "custom files"; Files(dir); int rev = w.Log(1)["rev"]!.GetValue<int>(); string At(string f) => JsonValue.Create(Path.Combine(dir, "build", f)).ToJsonString();
                    var add = E($$"""[{"op":"asset.add","source":{{At("cube.obj")}},"height":200},{"op":"icon.add","source":{{At("pic.png")}},"name":"W3kitT"},{"op":"icon.add","source":{{At("pic.png")}},"name":"W3kitP","passive":true},{"op":"asset.add","source":{{At("pic.png")}},"path":"Textures\\W3kit.blp"},{"op":"sound.add","name":"beep","source":{{At("beep.wav")}} },{"op":"object.create","kind":"unit","base":"hfoo","id":"h9ZZ","set":{"unam":"Cube","umdl":"war3mapImported\\cube.mdx","uico":"ReplaceableTextures\\CommandButtons\\BTNW3kitT.blp"} }]""");
                    Check(add["warnings"]!.AsArray().Count == 0, add["warnings"]!.ToJsonString()); var mdx = Mdx.Read(File.ReadAllBytes(p.At("assets/war3mapImported/cube.mdx"))); Check(mdx is { Version: 800, Faces: 12, Geosets: 2, Bones: 1, Cameras: 1 } && mdx.Textures.Count == 1 && mdx.Animations.SequenceEqual(["Stand", "Death"]) && Math.Abs(mdx.Max[2] - 200) < .01 && mdx.Min[2] == 0, "the model was built incorrectly");
                    var blp = File.ReadAllBytes(p.At("assets/Textures/W3kit.blp")); Check(BitConverter.ToInt32(blp, 12) == 64 && BitConverter.ToInt32(blp, 16) == 32 && BitConverter.ToInt32(blp, 8) == 8 && blp.Length == 156 + 1024 + 2 * (2048 + 512 + 128 + 32 + 8 + 2 + 1), $"BLP: {blp.Length}"); Check(File.ReadAllText(p.At("script/war3map.j")).Contains("SetSoundDuration( gg_snd_beep, 500 )"), "sound length");
                    foreach (var (bad, code) in new[] { ($$"""{"op":"asset.add","source":{{At("cube.obj")}} }""", "EXISTS"), ($$"""{"op":"asset.add","source":{{At("pic.png")}},"path":"..\\x.blp"}""", "BAD_NAME"), ($$"""{"op":"asset.add","source":{{At("pic.png")}},"path":"war3map.j"}""", "BAD_NAME"), ("""{"op":"asset.remove","path":"war3mapImported\\beep.wav"}""", "IN_USE") }) try { E($"[{bad}]"); Check(false, "accepted: " + bad); } catch (UserError e) when (e.Code == code) { }
                    Check(E("""[{"op":"asset.remove","path":"war3mapImported\\cube_1.blp"}]""")["ok"]!.GetValue<bool>() && w.Check(true, 50, 0).ToJsonString().Contains("cube_1.blp"), "a missing texture was not noticed"); w.Undo(false); var c2 = w.Check(true, 50, 0); /* on the 32x32 map the test cliff runs over the start location of the opponent */ Check(c2["issues"]!.AsArray().All(q => n == 1 && q!["rule"]!.ToString() == "REACH"), c2.ToJsonString());
                    step = "build"; var b = w.Build(null)["path"]!.GetValue<string>(); using var w2 = new Workspace(game, dir + "2", pjass); w2.Import(b, dir + "2"); Check(!w2.Check(true, 50, 0)["issues"]!.AsArray().Any(q => q!["severity"]!.ToString() == "error"), "errors after the build");
                }
                catch (Exception e) { Interlocked.Increment(ref fail); Console.WriteLine($"  {t} {s} [{step}] {e.GetType().Name}: {e.Message}\n{e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("W3Kit"))}"); }
            });
        }
        finally { Directory.Delete(root, true); }
        Console.WriteLine($"new maps {i}, errors {fail}"); return fail;
    }
}
