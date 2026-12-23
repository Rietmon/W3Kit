using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using W3Kit.Game;

namespace W3Kit.Check;

/// <summary>Checks JASS with pjass using common.j and Blizzard.j from the client.</summary>
public static partial class Pjass
{
    public const string Sha256 = "45911ae998b23155c8d408597c616cf080a3fa16b4cf2e1bacb239757c704d5c";
    public sealed record Error(int Line, string Message);
    [GeneratedRegex(@"^(.*?):(\d+): (.*)$")] private static partial Regex Msg();

    public static List<Error> Run(string exe, GameData game, string script)
    {
        if (!File.Exists(exe)) throw new UserError("NO_PJASS", "pjass.exe is missing: nothing to check the script with", "tools/pjass/pjass.exe", "variable W3KIT_PJASS", "pjass in w3kit.local.json");
        if (Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(exe))) != Sha256) throw new UserError("BAD_PJASS", $"{exe}: this is not pjass release-2026-10-13, the hash does not match");
        var dir = Path.Combine(Path.GetTempPath(), "w3kit-jass-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
        try
        {
            string F(string n, byte[] b) { var p = Path.Combine(dir, n); File.WriteAllBytes(p, b); return p; }
            var psi = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = dir };
            psi.ArgumentList.Add(F("common.j", game.Read(@"Scripts\common.j")!)); psi.ArgumentList.Add(F("Blizzard.j", game.Read(@"Scripts\Blizzard.j")!)); psi.ArgumentList.Add(F("war3map.j", Formats.BinJson.ToBytes(script)));
            using var p = Process.Start(psi)!; var err = p.StandardError.ReadToEndAsync(); var text = p.StandardOutput.ReadToEnd() + "\n" + err.Result;
            if (!p.WaitForExit(30000)) { p.Kill(); throw new UserError("PJASS_TIMEOUT", "pjass gave no answer in 30 seconds"); }
            var r = text.Split('\n').Select(l => Msg().Match(l.TrimEnd('\r'))).Where(m => m.Success).Select(m => new Error(int.Parse(m.Groups[2].Value), m.Groups[3].Value)).ToList();
            if (p.ExitCode != 0 && r.Count == 0) r.Add(new(0, text.Trim() is { Length: > 0 } t ? t[..Math.Min(300, t.Length)] : $"pjass exited with code {p.ExitCode}"));
            return p.ExitCode == 0 ? [] : r;
        }
        finally { Directory.Delete(dir, true); }
    }
}
