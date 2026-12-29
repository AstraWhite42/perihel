using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Perihel;

internal sealed class LoginRequired(string message) : SetupIssue(message);

internal static class Antigravity
{
    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static readonly string InstallDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "agy", "bin");

    public static string? Locate(string? selected)
    {
        if (!string.IsNullOrWhiteSpace(selected))
            return Path.IsPathFullyQualified(selected) && selected.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                && File.Exists(selected) ? selected : null;
        return (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Select(dir => dir.Trim('"')).Append(InstallDir).Append(Path.Combine(Home, ".local", "bin"))
            .Where(Path.IsPathFullyQualified).Select(dir => Path.Combine(dir, "agy.exe")).FirstOrDefault(File.Exists);
    }

    private static Process Start(string path, bool console, params string[] arguments)
    {
        var info = new ProcessStartInfo(path) {
            UseShellExecute = false, WorkingDirectory = Home, WindowStyle = ProcessWindowStyle.Hidden,
            CreateNoWindow = !console, RedirectStandardOutput = !console, RedirectStandardInput = !console,
            RedirectStandardError = !console
        };
        foreach (var arg in arguments) info.ArgumentList.Add(arg);
        try { return Process.Start(info) ?? throw new SetupIssue("无法启动 Antigravity CLI。"); }
        catch (Win32Exception) { throw new SetupIssue("无法启动 agy，请重新选择 Antigravity CLI。"); }
    }

    public static void Login(string path)
    {
        using var process = Process.Start(new ProcessStartInfo(path, "login") {
            WorkingDirectory = Home, UseShellExecute = false, CreateNoWindow = false
        });
    }

    private static void Stop(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or AggregateException) { }
    }

    private static async Task<(int Code, byte[] Data)> Run(string path, int seconds, CancellationToken stop,
        params string[] arguments)
    {
        stop.ThrowIfCancellationRequested();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(TimeSpan.FromSeconds(seconds));
        var token = timeout.Token;
        using var process = Start(path, false, arguments);
        using var cleanup = token.Register(() => Stop(process));
        try
        {
            process.StandardInput.Close();
            var drain = process.StandardError.BaseStream.CopyToAsync(Stream.Null, token);
            using var data = new MemoryStream();
            var block = new byte[8192];
            int n;
            while ((n = await process.StandardOutput.BaseStream.ReadAsync(block, token).ConfigureAwait(false)) > 0)
            {
                if (data.Length + n > 1_000_000) throw new InvalidOperationException("Antigravity 响应过大。");
                data.Write(block, 0, n);
            }
            await process.WaitForExitAsync(token).ConfigureAwait(false);
            await drain.ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return (process.ExitCode, data.ToArray());
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested)
        {
            throw new InvalidOperationException("Antigravity 查询超时，请检查网络后重试。");
        }
        finally { Stop(process); }
    }

    public static async Task<string> Version(string path, CancellationToken stop)
    {
        var (code, data) = await Run(path, 5, stop, "--version").ConfigureAwait(false);
        var number = Encoding.UTF8.GetString(data).Trim();
        if (code != 0 || !System.Version.TryParse(number, out var v) || v.Build < 0 || v.Revision >= 0 ||
            v < new System.Version(1, 5, 22))
            throw new SetupIssue("请选择 1.5.22 或更高版本的 Antigravity CLI（agy.exe）。");
        return "agy " + number;
    }

    public static async Task<Inspection> Read(string path, string version, CancellationToken stop)
    {
        var (code, data) = await Run(path, 30, stop, "usage", "--json").ConfigureAwait(false);
        if (code != 0)
        {
            var status = await Run(path, 5, stop, "login", "--status").ConfigureAwait(false);
            if (status.Code == 1) throw new LoginRequired("请先在 Antigravity 中登录 Google 账户。");
            throw new InvalidOperationException("Antigravity 查询失败，请检查网络和登录方式。Gemini API 密钥不支持订阅额度查询。");
        }
        return new(AntigravityUsage.Parse(data, DateTimeOffset.UtcNow), null, null);
    }

    internal static string? TierLabel(string raw)
    {
        var label = raw.Trim();
        if (label.Length is 0 or > 80 || label.Any(char.IsControl)) return null;
        const string prefix = "Antigravity ", suffix = " Quota";
        if (label.StartsWith(prefix, StringComparison.Ordinal) && label.EndsWith(suffix, StringComparison.Ordinal))
            label = label.Length <= prefix.Length + suffix.Length ? "" : label[prefix.Length..^suffix.Length].Trim();
        return label.Length == 0 ? null : label;
    }

    // agy invokes statusLine only in a terminal. Pass a session-only command to a hidden
    // console and return only plan_tier through a private pipe, never the full session.
    internal static string TierSettings(string pipeName)
    {
        var powershell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var command = $"{powershell} -NoProfile -NonInteractive -Command \"" +
            "$tier = ([Console]::In.ReadToEnd() | ConvertFrom-Json).plan_tier; " +
            $"$pipe = [IO.Pipes.NamedPipeClientStream]::new('.', '{pipeName}', 'Out'); " +
            "$pipe.Connect(1000); $bytes = [Text.Encoding]::UTF8.GetBytes([string]$tier); " +
            "$pipe.Write($bytes, 0, $bytes.Length); $pipe.Dispose()\"";
        return JsonSerializer.Serialize(new { statusLine = new { type = "command", command } });
    }

    public static async Task<string?> ReadTier(string path, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(TimeSpan.FromSeconds(18));
        var name = $"perihel-tier-{Guid.NewGuid():N}";
        try
        {
            using var pipe = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            using var process = Start(path, true, "--settings", TierSettings(name));
            try
            {
                var connected = pipe.WaitForConnectionAsync(timeout.Token);
                var exited = process.WaitForExitAsync(timeout.Token);
                if (await Task.WhenAny(connected, exited).ConfigureAwait(false) == exited && !connected.IsCompletedSuccessfully)
                    return null;
                await connected.ConfigureAwait(false);
                var data = new byte[512];
                int n = await pipe.ReadAtLeastAsync(data, data.Length, false, timeout.Token).ConfigureAwait(false);
                return n == data.Length ? null : TierLabel(Encoding.UTF8.GetString(data, 0, n));
            }
            finally { Stop(process); }
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { return null; }
        catch (Exception ex) when (ex is IOException or SetupIssue or Win32Exception or UnauthorizedAccessException)
        { return null; }
    }
}
