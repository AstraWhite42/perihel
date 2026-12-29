using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace Perihel;

internal static class AntigravityUsage
{
    private record Report(string? Status, Command? Command);
    private record Command(string? Name, Payload? Data);
    private record Payload(Group[]? Groups);
    private record Group(string Name, string? Description, Limit[]? Buckets);
    private record Limit(string? Id, string? Name, string? Window, double? RemainingFraction,
        int? RemainingCount, string? ResetTime)
    {
        public string? GroupId => !string.IsNullOrEmpty(Window) && Id != null && Id.Length > Window.Length + 1
            && Id.EndsWith("-" + Window, StringComparison.Ordinal) ? Id[..^(Window.Length + 1)] : null;

        public QuotaWindow ToWindow(DateTimeOffset now)
        {
            if (RemainingFraction is < 0 or > 1 || RemainingCount is < 0 ||
                (RemainingFraction == null && RemainingCount == null))
                throw new InvalidOperationException("Antigravity 返回的剩余额度无效，请更新 agy 后重试。");
            double? minutes = Window?.ToLowerInvariant() switch
            {
                "weekly" or "7d" => 10080,
                "5h" or "five_hour" or "five_hours" or "five-hour" or "5_hour" => 300,
                _ when Name?.Replace('-', ' ').StartsWith("5 hour", StringComparison.OrdinalIgnoreCase) == true => 300,
                _ => null
            };
            long? reset = null;
            if (DateTimeOffset.TryParse(ResetTime, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var end) && end > DateTimeOffset.UnixEpoch)
            {
                // An unused bucket can return a moving full window instead of a fixed reset.
                if (!(RemainingFraction == 1 && minutes.HasValue && (end - now).TotalSeconds >= minutes * 60 - 90))
                    reset = end.ToUnixTimeSeconds();
            }
            return new(100 * (1 - RemainingFraction), minutes, reset, RemainingCount, minutes == null ? Name : null);
        }
    }

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public static Snapshot Parse(ReadOnlySpan<byte> json, DateTimeOffset now)
    {
        const string invalid = "无法读取 Antigravity 额度，请检查网络和登录状态，或更新 agy。";
        Report? report;
        try { report = JsonSerializer.Deserialize<Report>(json, Json); }
        catch (JsonException) { throw new InvalidOperationException(invalid); }
        if (report?.Status != "SUCCESS" || report.Command?.Name != "usage" ||
            report.Command.Data?.Groups is not { } groups) throw new InvalidOperationException(invalid);
        var result = new Dictionary<string, Bucket>(StringComparer.Ordinal);
        foreach (var group in groups)
        {
            if (group == null || string.IsNullOrWhiteSpace(group.Name)) throw new InvalidOperationException(invalid);
            if (group.Buckets is not { Length: > 0 } limits) continue;
            if (limits.Any(l => l == null)) throw new InvalidOperationException(invalid);
            var windows = limits.Select(l => l.ToWindow(now)).ToArray();
            var ids = limits.Select(l => l.GroupId).OfType<string>().Distinct().ToArray();
            var id = ids.Length == 1 ? ids[0] : null;
            var key = group.Name.Trim();
            const string prefix = "Models within this group:";
            var detail = group.Description?.Trim();
            if (detail?.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) == true)
                detail = detail[prefix.Length..].Trim();
            if (!result.TryAdd(key, new(Label(key, id, detail), null, windows[0], windows.ElementAtOrDefault(1),
                windows.Skip(2).ToArray(), detail, id))) throw new InvalidOperationException(invalid);
        }
        if (result.Count == 0) throw new InvalidOperationException("当前 Antigravity 账户未返回模型额度。");
        return new(result, null, null);
    }

    private static string Label(string name, string? id, string? detail)
    {
        var label = name.EndsWith(" models", StringComparison.OrdinalIgnoreCase) ? name[..^7] : name;
        if (id != "3p" && !label.Equals("Claude and GPT", StringComparison.OrdinalIgnoreCase)) return label;
        var models = (detail ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        bool claude = false, gpt = false;
        foreach (var model in models)
        {
            if (model.StartsWith("Claude", StringComparison.OrdinalIgnoreCase)) claude = true;
            else if (model.StartsWith("GPT", StringComparison.OrdinalIgnoreCase)) gpt = true;
            else return "第三方模型";
        }
        return (claude, gpt) switch
        {
            (true, true) => "Claude 与 GPT", (true, false) => "Claude", (false, true) => "GPT", _ => "第三方模型"
        };
    }
}
