using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Perihel;

internal static class Diagnostics
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(uint processId);
    [DllImport("kernel32.dll")]
    private static extern nint GetStdHandle(int handle);

    internal static async Task<int> Run(string[] args)
    {
        // WinExe has no console by default. Preserve inherited pipes when redirected.
        if (GetStdHandle(-11) == 0 && GetStdHandle(-12) == 0) AttachConsole(uint.MaxValue);
        if (Console.IsOutputRedirected && Console.IsErrorRedirected)
            Console.OutputEncoding = new UTF8Encoding(false);
        return await Execute(args, Console.Out, Console.Error);
    }

    internal static async Task<int> Execute(string[] args, TextWriter output, TextWriter error)
    {
        try
        {
            string? path = null;
            bool news = args.Contains("--news-probe"), agy = args.Contains("--antigravity");
            var option = news ? "--news-fixture" : agy ? "--agy-path" : "--cli-path";
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == (news ? "--news-probe" : "--probe") || (!news && args[i] == "--antigravity")) continue;
                if (args[i] != option || path != null || ++i >= args.Length || args[i].StartsWith("--") || string.IsNullOrWhiteSpace(args[i]))
                    throw new SetupIssue("用法：--probe [--cli-path 路径] | --probe --antigravity [--agy-path 路径] | --news-probe [--news-fixture 路径]");
                path = Path.GetFullPath(args[i]);
            }
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(news ? 20 : 65));
            if (news)
            {
                using var feed = new ResetFeed();
                await feed.Refresh(path, timeout.Token);
                if (!feed.HasFreshResponse) throw new SetupIssue("重置消息读取失败。");
                output.WriteLine($"Codex Resets 读取成功；当前消息：{feed.Notice(DateTimeOffset.Now)?.Title ?? "无待执行预告或有效动向"}");
            }
            else await Probe(agy, path, output, timeout.Token);
            return 0;
        }
        catch (Exception e)
        {
            error.WriteLine(e switch {
                SetupIssue => e.Message,
                OperationCanceledException => "诊断超时。",
                _ => "额度诊断失败，请检查 CLI、网络及登录状态。"
            });
            return 1;
        }
    }

    private static async Task Probe(bool agy, string? path, TextWriter output, CancellationToken token)
    {
        var settings = Settings.Load();
        if (agy)
        {
            var exe = Antigravity.Locate(path ?? settings.AgyPath) ?? throw new SetupIssue("找不到 agy.exe。");
            var version = await Antigravity.Version(exe, token);
            var data = await Antigravity.Read(exe, version, token);
            var tier = await Antigravity.ReadTier(exe, token);
            output.WriteLine($"Antigravity · {tier ?? "套餐未知"}");
            foreach (var (key, group) in data.Snapshot.Groups(true))
                foreach (var (window, _) in group.Windows)
                    output.WriteLine($"{group.LimitName ?? key} · {window.LimitLabel ?? window.Duration} · 剩余 {Remaining(window)} · 重置 {window.End?.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss") ?? "待定"}");
            return;
        }

        var cli = Cli.Locate(path ?? settings.CliPath) ?? throw new SetupIssue("找不到 Codex CLI。");
        await Cli.Version(cli, token);
        using var metadata = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "version.json")));
        var inspection = await Cli.Read(cli, metadata.RootElement.GetProperty("version").GetString()!, token);
        var snapshot = inspection.Snapshot;
        var groups = snapshot.Groups().ToArray();
        var first = groups.FirstOrDefault().Value;
        output.WriteLine($"Codex · 套餐 {Snapshot.Plan(first?.PlanType ?? inspection.Plan)} · 额度池 {groups.Length} · 剩余 {Remaining(first?.Windows.FirstOrDefault().Window)} · 重置机会 {snapshot.RateLimitResetCredits?.AvailableCount?.ToString() ?? "未知"}");
    }

    private static string Remaining(QuotaWindow? window) => window?.Remaining is double r ? $"{r:F1}%" :
        window?.RemainingCount is int n ? $"{n} 次" : "未知";
}
