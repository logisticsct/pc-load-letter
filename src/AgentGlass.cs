using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PCLoadMonitor;

public sealed record AgentStatus(int Working, int NeedsYou, int Total, double CostToday, float[] Pulse);

/// <summary>
/// Reads live agent counts from agentglass (github.com/SirAllap/agentglass) when it is running on this PC.
/// Read-only and local-only. Null while agentglass is not running.
/// </summary>
public sealed class AgentGlass : IDisposable
{
    static readonly HttpClient Http = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(4) };
    static readonly string Config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "agentglass");
    readonly CancellationTokenSource _cts = new();
    volatile AgentStatus? _latest;

    public AgentStatus? Latest => _latest;

    public void Start() => _ = Task.Run(async () =>
    {
        while (!_cts.IsCancellationRequested)
        {
            try { _latest = await ReadAsync(); }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or IOException
                or UnauthorizedAccessException or InvalidOperationException or KeyNotFoundException) { _latest = null; }
            try { await Task.Delay(5000, _cts.Token); } catch (OperationCanceledException) { }
        }
    });

    static string? ReadFile(string name)
    {
        var p = Path.Combine(Config, name);
        return File.Exists(p) ? File.ReadAllText(p).Trim() : null;
    }

    async Task<AgentStatus?> ReadAsync()
    {
        int port = int.TryParse(ReadFile("port"), out var n) && n is > 0 and < 65536 ? n : 4000;
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        using var health = await GetAsync(port, $"/health?challenge={nonce}", null);
        if (health.RootElement.GetProperty("service").GetString() != "agentglass") return null;

        // Any program could be sitting on this port, so the token is sent only to a server
        // that first proves it already holds the same one.
        string? token = null;
        if (!(health.RootElement.TryGetProperty("tokenless", out var tl) && tl.ValueKind == JsonValueKind.True))
        {
            token = ReadFile("token");
            if (string.IsNullOrEmpty(token)) return null;
            var expected = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(token), Encoding.UTF8.GetBytes($"agentglass-health:{port}:{nonce}")));
            if (!health.RootElement.TryGetProperty("proof", out var proof) || proof.GetString() != expected) return null;
        }

        using var board = await GetAsync(port, "/agents/board", token);
        using var stats = await GetAsync(port, "/stats?window=24h", token);
        int working = 0, needs = 0, total = 0;
        var pulse = new float[12];
        foreach (var a in board.RootElement.GetProperty("agents").EnumerateArray())
        {
            total++;
            if (a.TryGetProperty("needsYou", out var ny) && ny.ValueKind == JsonValueKind.Object) needs++;
            else if (a.TryGetProperty("state", out var st) && st.GetString() == "working") working++;
            if (a.TryGetProperty("pulse", out var ps) && ps.ValueKind == JsonValueKind.Array)
                foreach (var (v, i) in ps.EnumerateArray().TakeLast(12).Select((v, i) => (v, i))) pulse[i] += v.GetSingle();
        }
        return new(working, needs, total, stats.RootElement.GetProperty("totals").GetProperty("cost_usd").GetDouble(), pulse);
    }

    async Task<JsonDocument> GetAsync(int port, string path, string? token)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}{path}");
        if (token != null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var res = await Http.SendAsync(req, _cts.Token);
        res.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await res.Content.ReadAsStringAsync(_cts.Token));
    }

    public void Dispose() => _cts.Cancel();
}
