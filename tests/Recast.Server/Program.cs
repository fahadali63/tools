// Runs the native host behind a small web server, so the real interface can be tested against the real engines
// on any machine: open /app/index.html?bridge=<port>. Listens on this machine only.
//   dotnet run --project tests/Recast.Server -- <port> <web/dist> <work folder>
using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Recast.Host;

var port = int.Parse(args[0]);
var web = Path.GetFullPath(args[1]);
var work = Path.GetFullPath(args[2]);
Directory.CreateDirectory(Path.Combine(work, "Downloads"));
var shell = new TestShell(work);
await using var host = new RecastHost(shell, Path.Combine(work, "data"));
var clients = new ConcurrentDictionary<Guid, BlockingCollection<string>>();
host.Send += m => { foreach (var c in clients.Values) c.Add(m); };

using var http = new HttpListener();
http.Prefixes.Add($"http://127.0.0.1:{port}/");
http.Start();
Console.WriteLine($"http://127.0.0.1:{port}/app/index.html?bridge={port}");
while (true)
{
    var ctx = await http.GetContextAsync();
    _ = Task.Run(async () =>
    {
        try { await Serve(ctx); }
        catch (Exception e) { try { ctx.Response.StatusCode = 500; await Text(ctx, e.Message); } catch (Exception) { } }
    });
}

async Task Serve(HttpListenerContext ctx)
{
    var url = ctx.Request.Url!;
    var query = ctx.Request.QueryString;
    ctx.Response.AddHeader("Access-Control-Allow-Origin", "http://127.0.0.1:5199"); // the Vite dev server
    ctx.Response.AddHeader("Cache-Control", "no-store");
    switch (url.AbsolutePath)
    {
        case "/events":
            ctx.Response.ContentType = "text/event-stream";
            var id = Guid.NewGuid();
            var queue = clients[id] = [];
            try
            {
                foreach (var m in queue.GetConsumingEnumerable())
                {
                    await ctx.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes($"data: {m}\n\n"));
                    await ctx.Response.OutputStream.FlushAsync();
                }
            }
            catch (HttpListenerException) { clients.TryRemove(id, out _); }
            return;
        case "/rpc":
            await Text(ctx, await host.Handle(await new StreamReader(ctx.Request.InputStream, Encoding.UTF8).ReadToEndAsync()));
            return;
        case "/upload":
        {
            var path = Path.Combine(work, "in", Path.GetFileName(query["name"]!));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await using (var f = File.Create(path)) await ctx.Request.InputStream.CopyToAsync(f);
            await Text(ctx, path);
            return;
        }
        case "/file":
            if (!host.MayRead(query["path"]!)) { ctx.Response.StatusCode = 404; ctx.Response.Close(); return; }
            await Send(ctx, query["path"]!);
            return;
        case "/test/incoming": host.Incoming(query.GetValues("path")!, query["target"]); await Text(ctx, "ok"); return;
        case "/test/log": await Text(ctx, string.Join('\n', shell.Log)); return;
        case "/test/pick": shell.Picks = query.GetValues("path") ?? []; await Text(ctx, "ok"); return;
    }
    var file = Path.GetFullPath(Path.Combine(web, url.AbsolutePath.TrimStart('/')));
    if (Directory.Exists(file)) file = Path.Combine(file, "index.html");
    if (!file.StartsWith(web, StringComparison.Ordinal) || !File.Exists(file)) { ctx.Response.StatusCode = 404; ctx.Response.Close(); return; }
    await Send(ctx, file);
}

static async Task Send(HttpListenerContext ctx, string file)
{
    ctx.Response.ContentType = Mime.Of(file);
    await using var f = File.OpenRead(file);
    ctx.Response.ContentLength64 = f.Length;
    await f.CopyToAsync(ctx.Response.OutputStream);
    ctx.Response.Close();
}

static async Task Text(HttpListenerContext ctx, string text)
{
    ctx.Response.ContentType = "text/plain; charset=utf-8";
    await ctx.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(text));
    ctx.Response.Close();
}

sealed class TestShell(string work) : IShell
{
    public ConcurrentQueue<string> Log { get; } = [];
    public string[] Picks { get; set; } = [];
    private readonly ConcurrentDictionary<string, bool> _switches = new();
    public string Platform => "windows";
    public string Version => "test";
    public string? UserName => "Fahad";
    public string DefaultOutput => Path.Combine(work, "Downloads", "Recast");
    public bool CanSaveBeside => true;
    public IReadOnlyList<string> UsualFolders => [Path.Combine(work, "Downloads")];
    public Task<IReadOnlyList<string>> PickFiles(IReadOnlyList<string> extensions) { Log.Enqueue($"pick {string.Join(',', extensions)}"); return Task.FromResult<IReadOnlyList<string>>(Picks); }
    public Task<string?> PickFolder() => Task.FromResult(Picks.FirstOrDefault());
    public Task<string?> PickSave(string name) => Task.FromResult<string?>(Path.Combine(work, name));
    public void Reveal(string path) => Log.Enqueue($"reveal {path}");
    public void Open(string path) => Log.Enqueue($"open {path}");
    public void Share(IReadOnlyList<string> paths) => Log.Enqueue($"share {string.Join(',', paths)}");
    public void Written(IReadOnlyList<string> paths) { }
    public void Window(string action) => Log.Enqueue($"window {action}");
    public void Theme(string look, string mode) => Log.Enqueue($"theme {look} {mode}");
    public bool GetSwitch(string key) => _switches.GetValueOrDefault(key);
    public void SetSwitch(string key, bool on) { _switches[key] = on; Log.Enqueue($"switch {key} {on}"); }
}
