using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Perihel;

// State is owned by the UI dispatcher. A retired instance can never publish a result.
internal sealed class ServiceState(Service service, string appVersion, Action<ServiceState> changed)
{
    public Service Service => service;
    private bool Agy => service == Service.Antigravity;
    private CancellationTokenSource? request, tierRequest;
    private DateTimeOffset lastAttempt, nextTier;
    private string? snapshotVersion;
    public string? Path { get; private set; }
    public string? Version { get; private set; }
    public string? Tier { get; private set; }
    public Inspection? Data { get; private set; }
    public DateTimeOffset? Updated { get; private set; }
    public string? Error { get; private set; }
    public bool SignedOut { get; private set; }
    public bool NeedsSetup { get; private set; }
    public bool Loading => request != null;
    public WeeklyHistory? History { get; private set; }
    public string? HistoryWarning { get; private set; }
    public IEnumerable<KeyValuePair<string, Bucket>> Groups => Data?.Snapshot.Groups(Agy) ?? [];
    private KeyValuePair<string, Bucket> PinnedGroup(string pin) =>
        Groups.FirstOrDefault(g => g.Value.GroupId == pin) is { Value: not null } byId
            ? byId : Groups.FirstOrDefault(g => g.Key == pin);
    public string? ActiveKey(string? pin) => Agy && pin != null
        ? PinnedGroup(pin).Key ?? Groups.FirstOrDefault().Key : Groups.FirstOrDefault().Key;
    public string? StablePin(string? pin) => Agy && pin != null ? PinnedGroup(pin).Value?.GroupId ?? pin : pin;
    public bool Expired(DateTimeOffset now, string? key = null) =>
        Groups.Any(g => (key == null || key == g.Key) && g.Value.Windows.Any(w => w.Window.End <= now));

    public void Cancel()
    {
        var previous = request;
        request = null;
        previous?.Cancel();
        ClearTier();
    }
    private void ClearTier()
    {
        var previous = tierRequest;
        tierRequest = null;
        previous?.Cancel();
        Tier = null;
        nextTier = default;
    }

    public async Task Refresh(string? selected, int minimumSeconds)
    {
        var now = DateTimeOffset.Now;
        if (Loading || (now >= lastAttempt && (now - lastAttempt).TotalSeconds < minimumSeconds)) return;
        using var pending = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        request = pending;
        lastAttempt = now;
        changed(this);
        var token = pending.Token;
        string? path = null, version = null;
        try
        {
            var result = await Task.Run(async () => {
                path = Agy ? Antigravity.Locate(selected) : Cli.Locate(selected);
                if (path == null) throw new SetupIssue($"尚未找到 {(Agy ? "agy.exe" : "Codex CLI")}，请安装或选择本机 CLI。");
                version = Agy ? await Antigravity.Version(path, token) : await Cli.Version(path, token);
                token.ThrowIfCancellationRequested();
                return Agy ? await Antigravity.Read(path, version, token) : await Cli.Read(path, appVersion, token);
            }, token).WaitAsync(token);
            if (request != pending) return;
            if (Agy && (snapshotVersion != version || Path != path ||
                !Groups.Select(p => p.Key).SequenceEqual(result.Snapshot.Groups(true).Select(p => p.Key)))) ClearTier();
            Data = result;
            snapshotVersion = version;
            Error = null;
            SignedOut = NeedsSetup = false;
            Updated = DateTimeOffset.Now;
            if (!Agy) RecordHistory(result, Updated.Value);
        }
        catch (Exception e)
        {
            if (request != pending) return;
            NeedsSetup = e is SetupIssue or System.ComponentModel.Win32Exception;
            Error = e switch {
                OperationCanceledException => "额度查询超时，请重试。",
                SetupIssue or InvalidOperationException => e.Message,
                System.ComponentModel.Win32Exception => "无法启动 CLI，请重新选择。",
                _ => $"读取 {service} 额度失败，请检查网络后重试。"
            };
            SignedOut = e is LoginRequired;
            if (SignedOut)
            {
                Data = null;
                Updated = null;
                History = null;
                HistoryWarning = null;
                ClearTier();
            }
        }
        finally
        {
            if (request == pending)
            {
                request = null;
                Path = path;
                Version = version;
                changed(this);
                if (Agy && Error == null && path != null) _ = RefreshTier(path);
            }
        }
    }

    private void RecordHistory(Inspection result, DateTimeOffset now)
    {
        History = null;
        HistoryWarning = null;
        if (result.HistoryKey is not { } key) { HistoryWarning = "无法识别当前账户，已暂停记录。"; return; }
        try { History = WeeklyHistory.Update(key, result.Snapshot, now, result.Plan); }
        catch (Exception) { HistoryWarning = "无法读写历史记录，原数据已保留。"; }
    }

    private async Task RefreshTier(string path)
    {
        if (tierRequest != null || DateTimeOffset.Now < nextTier) return;
        using var pending = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        tierRequest = pending;
        var token = pending.Token;
        string? tier = null;
        try { tier = await Task.Run(() => Antigravity.ReadTier(path, token), token).WaitAsync(token); }
        catch (Exception) { /* Optional plan lookup never invalidates quota. */ }
        if (tierRequest != pending) return;
        tierRequest = null;
        Tier = tier;
        nextTier = DateTimeOffset.Now.AddMinutes(tier == null ? 10 : 30);
        changed(this);
    }
}
