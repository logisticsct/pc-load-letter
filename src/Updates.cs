using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PCLoadMonitor;

/// <summary>
/// Looks for a newer version among the releases of the public GitHub repository. It only asks; nothing about the PC or its user is sent.
/// Nothing is downloaded before somebody presses the button.
/// </summary>
public sealed partial class Updates(string offFile)
{
    public enum State { NotChecked, Checking, Latest, Found, Offline, Trouble }
    public sealed record Release(string Version, string Notes, string Url, long Size, string Sha);
    /// <summary>What went wrong, in words for the person.</summary>
    public sealed class Problem(string say) : Exception(say);

    const string Repository = "logisticsct/pc-load-letter", Exe = "PCLoadLetter.exe", ZipEnd = "-win-x64.zip";
#if DEMO
    static readonly string? Pretend = Environment.GetEnvironmentVariable("PLL_GITHUB"); // a pretend GitHub, for tests
#else
    const string? Pretend = null;
#endif
    static readonly string Api = Pretend ?? "https://api.github.com", Files = (Pretend ?? "https://github.com") + $"/{Repository}/releases/download/";
    static readonly HttpClient Http = Client();
    static HttpClient Client()
    {
        var c = new HttpClient { Timeout = Timeout.InfiniteTimeSpan }; // each request has its own limit
        c.DefaultRequestHeaders.UserAgent.ParseAdd("PCLoadLetter"); // GitHub wants a name
        return c;
    }

    public State Now { get; private set; }
    public Release? Newer { get; private set; }

    /// <summary>Whether to look when the app opens: yes, until somebody turns it off.</summary>
    public bool AtOpening
    {
        get => !File.Exists(offFile);
        set { if (value) File.Delete(offFile); else { Directory.CreateDirectory(Path.GetDirectoryName(offFile)!); File.WriteAllText(offFile, ""); } }
    }

    /// <summary>Asks for the newest release. Never throws: the answer is in Now.</summary>
    public async Task Check()
    {
        if (Now == State.Checking) return;
        (Now, Newer) = (State.Checking, null);
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var answer = await Http.GetAsync($"{Api}/repos/{Repository}/releases/latest", limit.Token);
            if (answer.StatusCode != HttpStatusCode.OK) { Now = State.Trouble; return; }
            using var json = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(limit.Token));
            Newer = Read(json.RootElement);
            Now = Newer is null ? State.Latest : State.Found;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException) { Now = State.Offline; } // without a network it fails at once, and nothing is sent
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or Problem) { Now = State.Trouble; }
    }

    static Release? Read(JsonElement j)
    {
        var tag = j.GetProperty("tag_name").GetString() ?? "";
        if (Number(tag) is not { } there) throw new FormatException();
        if (Number(Application.ProductVersion) is { } here && there.CompareTo(here) <= 0) return null;
        foreach (var f in j.GetProperty("assets").EnumerateArray())
        {
            if (f.GetProperty("name").GetString()?.EndsWith(ZipEnd, StringComparison.OrdinalIgnoreCase) != true) continue;
            var (url, sha) = (f.GetProperty("browser_download_url").GetString() ?? "", f.GetProperty("digest").GetString() ?? "");
            if (!url.StartsWith(Files, StringComparison.Ordinal) || !sha.StartsWith("sha256:")) break;
            return new(tag.TrimStart('v'), News(j.GetProperty("body").GetString() ?? ""), url, f.GetProperty("size").GetInt64(), sha[7..]);
        }
        throw new FormatException(); // newer, but its Windows file is not there (yet)
    }

    /// <summary>1.0.2 comes before 1.0.2a, that before 1.0.2d, and that before 1.0.3.</summary>
    public static (int, int, int, string)? Number(string s) => Shape().Match(s) is { Success: true } m
        ? (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value), m.Groups[4].Value) : null;
    [GeneratedRegex(@"^v?(\d{1,6})\.(\d{1,6})\.(\d{1,6})([a-z]?)$")] private static partial Regex Shape();

    /// <summary>The part "New in this version" of a release's description, or all of it, without the marks for bold and code.</summary>
    static string News(string all)
    {
        all = all.Replace("\r", "");
        var part = Regex.Match(all, @"^\*\*New in this version\*\*\s*\n(.*?)(?=\n\s*\n\*\*|\z)", RegexOptions.Singleline | RegexOptions.Multiline);
        var text = (part.Success ? part.Groups[1].Value : all).Replace("**", "").Replace("`", "");
        return Regex.Replace(text, @"^[-*] ", "\u2022 ", RegexOptions.Multiline).Trim();
    }

    // ---- installing ----

    static string Running => Environment.ProcessPath!;
    static string Beside(string end) => Path.Combine(Path.GetDirectoryName(Running)!, Path.GetFileNameWithoutExtension(Running) + end);

    /// <summary>Downloads the newer version, compares it with what GitHub says it is, puts it in place of this one and starts it. The caller then closes the app.</summary>
    public async Task Install(Release r, Action<int> percent, CancellationToken stop)
    {
        // Opened from inside a zip, Windows runs a copy in its folder for temporary files: an update there would be lost
        if (Running.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase)) throw new Problem("Take the app out of the zip first, then update it there.");
        string fresh = Beside(".new"), old = Beside(".old");
        try
        {
            File.WriteAllBytes(fresh, []); // shows early whether this folder can be written to
            // Held open from the first byte until it is unpacked, so that what was compared is what is used
            await using var zip = new FileStream(Path.Combine(Path.GetTempPath(), $"PCLoadLetter-{Guid.NewGuid():N}.zip"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1 << 16, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
            await Download(r, zip, percent, stop);
            zip.Position = 0;
            await using (var all = new ZipArchive(zip, ZipArchiveMode.Read, true))
            {
                var app = all.Entries.FirstOrDefault(e => e.Name.Equals(Exe, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException();
                await using var from = await app.OpenAsync(stop);
                await using var to = File.Create(fresh);
                await from.CopyToAsync(to, stop);
            }
            stop.ThrowIfCancellationRequested();
            // Windows lets a running program be renamed, but not overwritten
            File.Delete(old);
            File.Move(Running, old);
            try { File.Move(fresh, Running); Process.Start(new ProcessStartInfo(Running, "--updated") { UseShellExecute = false })?.Dispose(); }
            catch { File.Delete(Running); File.Move(old, Running); throw; }
        }
        catch (UnauthorizedAccessException) { throw new Problem("Windows does not let the app change its own folder. Move the app to your desktop and update it there."); }
        catch (HttpRequestException) { throw new Problem(Broken); }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new Problem(Broken); }
        catch (InvalidDataException) { throw new Problem(Broken); }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception) { throw new Problem("The update could not be put in place. Nothing was changed. Windows says: " + e.Message); }
        finally { Remove(fresh); }
    }

    const string Broken = "The download did not arrive whole. Nothing was changed. Try again.";

    static async Task Download(Release r, Stream to, Action<int> percent, CancellationToken stop)
    {
        using var late = CancellationTokenSource.CreateLinkedTokenSource(stop);
        late.CancelAfter(TimeSpan.FromSeconds(30)); // without any progress
        try
        {
            using var answer = await Http.GetAsync(r.Url, HttpCompletionOption.ResponseHeadersRead, late.Token);
            if (answer.StatusCode != HttpStatusCode.OK) throw new Problem(Broken);
            await using var from = await answer.Content.ReadAsStreamAsync(late.Token);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var part = new byte[128 * 1024];
            long have = 0;
            int shown = -1;
            for (int n; (n = await from.ReadAsync(part, late.Token)) > 0;)
            {
                late.CancelAfter(TimeSpan.FromSeconds(30));
                if ((have += n) > r.Size) break;
                sha.AppendData(part, 0, n);
                await to.WriteAsync(part.AsMemory(0, n), late.Token);
                if ((int)(have * 100 / r.Size) is var now && now != shown) percent(shown = now);
            }
            if (have != r.Size || !Convert.ToHexString(sha.GetHashAndReset()).Equals(r.Sha, StringComparison.OrdinalIgnoreCase)) throw new Problem(Broken);
        }
        catch (IOException e) when (e is HttpIOException || e.InnerException is System.Net.Sockets.SocketException) { throw new Problem(Broken); }
    }

    static bool Remove(string file)
    {
        try { File.Delete(file); return true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Clears away the version before this one, which can only be deleted once it and its sensor reader have closed.</summary>
    public static async Task CleanUp()
    {
        for (int i = 0; i < 30 && File.Exists(Beside(".old")) && !Remove(Beside(".old")); i++) await Task.Delay(2000);
    }
}
