using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Perihel;

const string Pro = """
    {"status":"SUCCESS","command":{"name":"usage","data":{"groups":[
      {"name":"Claude and GPT models","description":"Models within this group: Claude Opus, Claude Sonnet","buckets":[
        {"id":"3p-weekly","window":"weekly","remaining_fraction":1},
        {"id":"3p-5h","window":"5h","remaining_fraction":1}]},
      {"name":"Gemini Models","buckets":[
        {"id":"gemini-5h","window":"5h","remaining_fraction":0.962196409702301,"reset_time":"2026-12-18T06:21:46Z"},
        {"id":"gemini-weekly","window":"weekly","remaining_fraction":0.5580489039421082,"reset_time":"2026-12-24T03:24:51Z"}]}
    ]}}}
    """;
const string Free = """
    {"status":"SUCCESS","command":{"name":"usage","data":{"groups":[
      {"name":"Gemini Models","buckets":[
        {"window":"weekly","remaining_fraction":1,"reset_time":"1970-01-01T00:00:00Z"},
        {"window":"5h","remaining_fraction":1,"reset_time":"2026-12-18T08:00:00Z"},
        {"name":"Requests","remaining_count":12}]}
    ]}}}
    """;
const string Scenario = "PERIHEL_TEST_SCENARIO";

// Run this apphost as the CLI to exercise argument quoting, pipes and cancellation offline.
if (args.Length != 0)
{
    var mode = Environment.GetEnvironmentVariable(Scenario);
    switch (args)
    {
        case ["--version"]:
            Console.WriteLine(mode?.StartsWith("codex") == true ? "codex-cli 0.100.0" : mode == "old" ? "1.5.21" : "1.6.5");
            return 0;
        case ["usage", "--json"]:
            if (mode == "slow") await Task.Delay(TimeSpan.FromSeconds(45));
            if (mode is "offline" or "logout") return 1;
            Console.WriteLine(mode switch { "free" => Free, "renamed" => Pro.Replace("Claude and GPT models", "Other models").Replace("Gemini Models", "3p"), _ => Pro });
            return 0;
        case ["login", "--status"]: return mode == "logout" ? 1 : 0;
        case ["app-server"]:
            while (Console.ReadLine() is { } line)
            {
                using var msg = JsonDocument.Parse(line);
                switch (msg.RootElement.GetProperty("method").GetString())
                {
                    case "initialize": Console.WriteLine("""{"id":1,"result":{}}"""); break;
                    case "account/read": Console.WriteLine("""{"id":2,"result":{"account":{"type":"chatgpt","planType":"plus"}}}"""); break;
                    case "account/rateLimits/read":
                        Console.WriteLine(mode switch {
                            "codex-offline" => """{"id":3,"error":{"message":"Timeout contacting login server on port 4012"}}""",
                            "codex-logout" => """{"id":3,"error":{"message":"token has expired"}}""",
                            _ => """{"id":3,"result":{"rateLimits":{"primary":{"usedPercent":22,"windowDurationMins":300},"secondary":{"usedPercent":50,"windowDurationMins":10080}}}}"""
                        });
                        return 0;
                }
            }
            return 2;
        case ["--settings", var json] when mode is "tier" or "missing":
            using (var doc = JsonDocument.Parse(json))
            {
                var command = doc.RootElement.GetProperty("statusLine").GetProperty("command").GetString();
                var name = System.Text.RegularExpressions.Regex.Match(command ?? "", @"perihel-tier-[a-f0-9]{32}");
                if (!name.Success || json != Antigravity.TierSettings(name.Value)) return 2;
                using var callback = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe")) {
                    Arguments = $"/d /s /c \"{command}\"", UseShellExecute = false, RedirectStandardInput = true
                })!;
                callback.StandardInput.WriteLine(mode == "tier" ? """{"plan_tier":"Antigravity Google AI Pro Quota"}""" : "{}");
                callback.StandardInput.Close();
                await callback.WaitForExitAsync();
                return callback.ExitCode;
            }
        default: return 2;
    }
}

static void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException($"Failed: {name}");
}

var now = DateTimeOffset.Parse("2026-12-18T03:00:00Z");
Snapshot Parse(string data) => AntigravityUsage.Parse(Encoding.UTF8.GetBytes(data), now);
var groups = Parse(Pro).Groups(true).ToArray();
Check(groups.Length == 2 && groups[0].Value.GroupId == "gemini", "Gemini first");
var windows = groups[0].Value.Windows.Select(p => p.Window).ToArray();
Check(windows[0].Remaining is > 55.80 and < 55.81 && windows[1].Remaining is > 96.21 and < 96.22, "weekly first");
Check(windows[0].End - windows[0].Start == TimeSpan.FromDays(7) && windows[1].Theory(now) is > 32 and < 33, "time budget");
Check(groups[1].Value is { LimitName: "Claude", GroupId: "3p" } &&
    groups[1].Value.Windows.All(p => p.Window.Remaining == 100 && p.Window.Theory(now) == null), "unused pool");
Check(Parse(Pro.Replace("Claude Sonnet", "GPT")).Groups(true).Last().Value.LimitName == "Claude 与 GPT", "mixed models");
var free = Parse(Free).Groups(true).Single().Value.Windows.Select(p => p.Window).ToArray();
Check(free.All(w => w.End == null) && free[2] is { Remaining: null, RemainingCount: 12, LimitLabel: "Requests" }, "unknown reset and count");
foreach (var data in new[] { "{}", "null", "invalid", Pro.Replace("SUCCESS", "ERROR"), Free.Replace(":12", ":-1"),
    Pro.Replace(":0.55", ":1.55"), Pro.Replace("Gemini Models", "Claude and GPT models") })
{
    try { Parse(data); }
    catch (InvalidOperationException) { continue; }
    throw new Exception("Invalid quota accepted");
}
Check(Antigravity.TierLabel("Antigravity Quota") == null && Antigravity.TierLabel("x\ny") == null, "bad tier");
Check(new Settings().Normalize() is { CodexEnabled: true, AgyEnabled: false, MenuSource: Service.Codex }, "legacy defaults");
Check(new Settings(CodexEnabled: false, AgyEnabled: true).Normalize().MenuSource == Service.Antigravity, "source fallback");
Check(new ResetCredits(0, [new(1000)]).SortedExpiries().Length == 0, "used last reset");
foreach (var error in new[] { "HTTP 401", "Unauthorized", "not authenticated", "not signed in", "Please log in again", "token has expired", "LOGIN REQUIRED" })
    Check(Cli.RequiresLogin(error), error);
foreach (var error in new[] { "login server unavailable", "port 4012", "sign in service timeout", "not logged to disk" })
    Check(!Cli.RequiresLogin(error), error);

var history = new WeeklyHistory();
Snapshot Week(int remainingDays) => new(null, new(null, "plus", new(8, 300, null),
    new(42, 10080, now.AddDays(remainingDays).ToUnixTimeSeconds())), null);
history.Observe(Week(4), now);
history.Observe(Week(8), now.AddDays(1));
Check(history.Pending.Count == 1 && history.Entries.Single().Reset == now.AddDays(1), "early Codex reset");
var saved = JsonSerializer.Serialize(history);
var resumed = JsonSerializer.Deserialize<WeeklyHistory>(saved)!;
var deadline = now.AddDays(8);
var shortOnly = new Snapshot(null, new(null, "plus", new(5, 300, now.AddHours(1).ToUnixTimeSeconds()), null), null);
resumed.Observe(shortOnly, now.AddDays(2));
resumed.Observe(new(null, new(null, "plus", new(0, 10080, now.AddDays(10).ToUnixTimeSeconds()), null), new(0, [])), now.AddDays(3));
Check(resumed.Entries.Count == 1 && resumed.Pending["codex"].Used == 42, "short reset, expired credit and full estimate ignored");
var provisional = resumed.VisibleEntries(now.AddDays(3)).First();
Check(provisional.NextStart == null && provisional.Reset == now.AddDays(3) && provisional.Sample.Used == 42,
    "full allowance with a new weekly start shows a provisional reset");
var reloaded = JsonSerializer.Deserialize<WeeklyHistory>(JsonSerializer.Serialize(resumed))!;
Check(reloaded.VisibleEntries(now.AddDays(3)).Count() == 2, "provisional reset survives restart");
reloaded.Observe(Week(11), now.AddDays(4));
Check(reloaded.VisibleEntries(now.AddDays(4)).Count() == 2 && reloaded.Entries[0].Reset == now.AddDays(4) &&
    reloaded.EstimatedStarts.Count == 0, "confirmation replaces the estimate");
reloaded.Observe(new(null, new(null, "plus", new(48, 10080, now.AddDays(11).AddSeconds(-1).ToUnixTimeSeconds()), null), null), now.AddDays(5));
Check(reloaded.Entries.Count == 2 && reloaded.Pending["codex"].Used == 48, "one-second deadline drift");
resumed = JsonSerializer.Deserialize<WeeklyHistory>(saved)!;
Check(resumed.VisibleEntries(deadline).First() is { NextStart: null, Expected: 100 }, "provisional expiry");
var late = JsonSerializer.Deserialize<WeeklyHistory>(saved)!;
late.Observe(Week(17), now.AddDays(11));
late.Observe(Week(17), now.AddDays(12));
Check(late.Entries.Count == 2 && late.Entries[0].Reset == deadline &&
    late.Entries[0].NextStart == now.AddDays(10) && late.Entries[0].Expected == 100, "idle gap and repeat poll");
resumed.Observe(Week(12), now.AddDays(9));
Check(resumed.VisibleEntries(now.AddDays(9)).Count() == 2 && resumed.Entries[0].Reset == now.AddDays(5) &&
    Math.Abs(resumed.Entries[0].Expected - 400.0 / 7) < 0.0001, "reconcile offline early reset without duplicates");
Check(WeeklyHistory.AccountKey("a", null) != WeeklyHistory.AccountKey("b", null) &&
    WeeklyHistory.AccountKey(null, null) == null, "account isolation");
Console.WriteLine("Quota, budget, history, group and settings checks passed.");

if (OperatingSystem.IsWindows())
{
    var path = Environment.ProcessPath!;
    Check(Antigravity.Locate(path) == path && Antigravity.Locate("relative.exe") == null, "custom path");
    Environment.SetEnvironmentVariable(Scenario, "tier");
    Check(await Antigravity.ReadTier(path, default) == "Google AI Pro", "status line callback");
    Environment.SetEnvironmentVariable(Scenario, "missing");
    Check(await Antigravity.ReadTier(path, default) == null, "missing plan");
    var state = new ServiceState(Service.Antigravity, "test", _ => { });
    async Task Refresh(string mode)
    {
        Environment.SetEnvironmentVariable(Scenario, mode);
        await state.Refresh(path, 0);
    }
    await Refresh("old");
    Check(state.NeedsSetup && state.Data == null, "unsupported CLI");
    await Refresh("pro");
    var previous = state.Data;
    Check(previous != null && state.ActiveKey("3p") == "Claude and GPT models", "pin");
    var pin = state.StablePin("Claude and GPT models");
    Check(pin == "3p" && state.StablePin(null) == null && state.StablePin("unknown") == "unknown", "legacy pin migration");
    await Refresh("renamed");
    Check(state.StablePin(pin) == pin && state.ActiveKey(pin) == "Other models", "stable ID wins over renamed group");
    previous = state.Data;
    await state.Refresh(path + ".missing", 0);
    Check(state.Data == previous && state.NeedsSetup && !state.SignedOut, "temporarily missing CLI");
    await Refresh("offline");
    Check(state.Data == previous && state.Error != null && !state.NeedsSetup, "keep snapshot on failure");
    await Refresh("free");
    Check(state.Error == null && state.ActiveKey("3p") == "Gemini Models" && state.StablePin(pin) == pin, "pin fallback");
    await Refresh("logout");
    Check(state.Data == null && state.Updated == null && state.Tier == null && state.SignedOut, "clear signed-out data");
    await Refresh("pro");
    Check(state.Data != null && !state.SignedOut && state.Error == null, "recover in place");
    state.Cancel();
    state = new ServiceState(Service.Antigravity, "test", _ => { });
    var pending = Refresh("slow");
    await Task.Delay(350);
    state.Cancel();
    await pending.WaitAsync(TimeSpan.FromSeconds(5));
    Check(!state.Loading && state.Data == null, "retired request");
    state = new ServiceState(Service.Codex, "test", _ => { });
    await Refresh("codex");
    previous = state.Data;
    Check(previous is { Plan: "plus", HistoryKey: null } && previous.Snapshot.Cards(null).First().Window.Remaining == 50, "Codex weekly first");
    await Refresh("codex-offline");
    Check(state.Data == previous && state.Error != null && !state.NeedsSetup, "Codex refresh failure");
    await Refresh("codex-logout");
    Check(state.Data == null && state.Updated == null && state.SignedOut, "Codex logout");
    async Task VerifyProbe(string scenario, int expected, string summary, params string[] options)
    {
        Environment.SetEnvironmentVariable(Scenario, scenario);
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = await Diagnostics.Execute(options, output, error);
        Check(code == expected && (code == 0 ? output : error).ToString().Contains(summary) &&
            (code == 0 ? error : output).ToString().Length == 0, $"probe {scenario}");
    }
    await VerifyProbe("codex", 0, "Plus", "--probe", "--cli-path", path);
    await VerifyProbe("codex-logout", 1, "重新登录", "--probe", "--cli-path", path);
    await VerifyProbe("tier", 0, "Google AI Pro", "--probe", "--antigravity", "--agy-path", path);
    await VerifyProbe("invalid", 1, "用法", "--probe", "--news-probe");
    var fixture = Path.GetTempFileName();
    try
    {
        await File.WriteAllTextAsync(fixture, """{"data":{},"meta":{"generated_at":"2026-12-18T03:00:00Z"}}""");
        await VerifyProbe("news", 0, "无待执行预告", "--news-probe", "--news-fixture", fixture);
        await File.WriteAllTextAsync(fixture, "invalid");
        await VerifyProbe("bad-news", 1, "读取失败", "--news-probe", "--news-fixture", fixture);
    }
    finally { File.Delete(fixture); }
    Console.WriteLine("Windows process, tier lookup and refresh lifecycle checks passed.");
}
return 0;
