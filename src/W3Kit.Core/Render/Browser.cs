using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;

namespace W3Kit.Render;

/// <summary>
/// Draws the scene in headless Edge. The page and game files come from the local address 127.0.0.1 with a random path, nothing goes to the network.
/// </summary>
public static class Browser
{
    static readonly string[] Paths = [@"Microsoft\Edge\Application\msedge.exe", @"Google\Chrome\Application\chrome.exe"];
    static string Find()
    {
        if (Environment.GetEnvironmentVariable("W3KIT_BROWSER") is { Length: > 0 } e) return File.Exists(e) ? e : throw new UserError("NO_BROWSER", $"W3KIT_BROWSER: no file {e}");
        foreach (var p in Paths) foreach (var root in new[] { "ProgramFiles(x86)", "ProgramFiles", "LocalAppData" }) if (Environment.GetEnvironmentVariable(root) is { } r && Path.Combine(r, p) is var f && File.Exists(f)) return f;
        throw new UserError("NO_BROWSER", "the scene and cards need Edge or Chrome, none was found", "variable W3KIT_BROWSER: path to the browser", "render map works without a browser");
    }
    static byte[] Web(string n) { using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("web." + n)!; var b = new byte[s.Length]; s.ReadExactly(b); return b; }

    /// <param name="read">A map or game file by name.</param>
    public static (byte[] Image, JsonObject Info, string[] Missing) Shoot(JsonObject scene, Func<string, byte[]?> read, int seconds = 90)
    {
        var r = Try(scene, read, seconds, false); if (r.Info["fatal"] is not null) r = Try(scene, read, seconds, true);
        if (r.Info["fatal"] is { } f) throw new UserError("RENDER_FAILED", "the browser did not draw the scene: " + f, "W3KIT_BROWSER with another browser", "render map works without a browser");
        return r;
    }

    static (byte[] Image, JsonObject Info, string[] Missing) Try(JsonObject scene, Func<string, byte[]?> read, int seconds, bool soft)
    {
        var exe = Find(); var tmp = Directory.CreateTempSubdirectory("w3kit-web-").FullName; var token = Guid.NewGuid().ToString("N"); var missing = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        HttpListener? web = null; int port = 0;
        for (int i = 0; ; i++) { port = Random.Shared.Next(20000, 60000); web = new(); web.Prefixes.Add($"http://127.0.0.1:{port}/{token}/"); try { web.Start(); break; } catch (HttpListenerException) when (i < 20) { } }
        byte[] image = []; JsonObject? info = null; using var done = new ManualResetEventSlim(); var body = Encoding.UTF8.GetBytes(scene.ToJsonString());
        var thread = new Thread(() =>
        {
            while (true)
            {
                HttpListenerContext c; try { c = web.GetContext(); } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException) { return; }
                try
                {
                    var path = c.Request.Url!.AbsolutePath[(token.Length + 2)..]; byte[]? o = [];
                    if (c.Request.HttpMethod == "POST")
                    {
                        using var m = new MemoryStream(); c.Request.InputStream.CopyTo(m);
                        if (path == "image") image = m.ToArray(); else if (path == "done") { info = JsonNode.Parse(m.ToArray())!.AsObject(); done.Set(); }
                    }
                    else if (path is "" or "scene.js" or "viewer.min.js") { o = Web(path == "" ? "index.html" : path); c.Response.ContentType = path == "" ? "text/html; charset=utf-8" : "text/javascript; charset=utf-8"; }
                    else if (path == "scene.json") o = body;
                    else if (path == "asset") { var n = c.Request.QueryString["p"] ?? ""; try { o = read(n); } catch (InvalidDataException) { o = null; } if (o is null) missing.TryAdd(n, 0); }
                    else o = null;
                    if (o is null) c.Response.StatusCode = 404; else { c.Response.ContentLength64 = o.Length; c.Response.OutputStream.Write(o); } c.Response.Close();
                }
                catch (Exception e) when (e is HttpListenerException or IOException or InvalidOperationException or System.Text.Json.JsonException) { }
            }
        }) { IsBackground = true };
        thread.Start(); Process? p = null;
        try
        {
            var s = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in new[] { "--headless=new", "--user-data-dir=" + Path.Combine(tmp, "p"), "--no-first-run", "--no-default-browser-check", "--disable-extensions", "--disable-background-networking", "--disable-sync", "--mute-audio" }) s.ArgumentList.Add(a);
            if (soft) { s.ArgumentList.Add("--use-angle=swiftshader"); s.ArgumentList.Add("--enable-unsafe-swiftshader"); } s.ArgumentList.Add($"http://127.0.0.1:{port}/{token}/");
            p = Process.Start(s)!; p.OutputDataReceived += (_, _) => { }; p.ErrorDataReceived += (_, _) => { }; p.BeginOutputReadLine(); p.BeginErrorReadLine();
            if (!done.Wait(TimeSpan.FromSeconds(seconds))) info = new() { ["fatal"] = $"no answer in {seconds} s" };
        }
        finally
        {
            try { p?.Kill(true); p?.WaitForExit(3000); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } p?.Dispose(); web.Close();
            for (int i = 0; i < 10; i++) try { Directory.Delete(tmp, true); break; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(150); }
        }
        return (image, info!, [.. missing.Keys.Order()]);
    }
}
