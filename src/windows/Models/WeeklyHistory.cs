using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Perihel;

internal sealed class WeeklyHistory
{
    public record Sample(string Name, DateTimeOffset Start, DateTimeOffset End, DateTimeOffset SampledAt, double Used);
    public record Entry(Sample Sample, DateTimeOffset? NextStart, DateTimeOffset? Estimate = null)
    {
        public DateTimeOffset Reset => (NextStart ?? Estimate) is { } start && start < Sample.End ? start : Sample.End;
        public double Expected => (Reset - Sample.Start).TotalSeconds / (Sample.End - Sample.Start).TotalSeconds * 100;
    }
    public Dictionary<string, DateTimeOffset> EstimatedStarts { get; init; } = new();
    public IEnumerable<Entry> VisibleEntries(DateTimeOffset now) => Entries
        .Concat(Pending.Where(p => p.Value.End <= now || EstimatedStarts.ContainsKey(p.Key))
            .Select(p => new Entry(p.Value, null, EstimatedStarts.TryGetValue(p.Key, out var start) ? start : null)))
        .OrderByDescending(e => e.Reset);
    public Dictionary<string, Sample> Pending { get; init; } = new();
    public List<Entry> Entries { get; init; } = new();

    public static string? AccountKey(string? id, string? email)
    {
        var identity = string.Join("\n", new[] { id, email?.ToLowerInvariant() }.Where(s => !string.IsNullOrEmpty(s)));
        return identity.Length == 0 ? null : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
    }

    public void Observe(Snapshot snapshot, DateTimeOffset now, string? plan = null)
    {
        foreach (var (key, _, name, window) in snapshot.Cards(plan)
            .Where(c => c.Window.WindowDurationMins == 10080).DistinctBy(c => c.Bucket))
        {
            if (window.Start is not { } start || window.End is not { } end || start > now || now >= end ||
                window.UsedPercent is not double used || used < 0 || used > 100) continue;
            Pending.TryGetValue(key, out var old);
            // The same CLI deadline can differ by a second between polls.
            if (old != null && Math.Abs((start - old.Start).TotalSeconds) <= 1)
                (start, end) = (old.Start, old.End);
            if (used == 0)
            {
                if (old != null && start > old.Start && start >= old.SampledAt && start < old.End)
                    EstimatedStarts[key] = start;
                continue;
            }
            if (old != null)
            {
                if (now < old.SampledAt || start < old.Start) continue;
                if (start > old.Start)
                {
                    if (start < old.SampledAt) continue;
                    Entries.Add(new(old, start));
                }
                else if (used < old.Used) continue;
            }
            EstimatedStarts.Remove(key);
            Pending[key] = new(name, start, end, now, used);
        }
        Entries.Sort((a, b) => b.Reset.CompareTo(a.Reset));
    }

    public static WeeklyHistory Update(string accountKey, Snapshot snapshot, DateTimeOffset now, string? plan)
    {
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Perihel");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"weekly-v1-{accountKey}.json");
        var history = File.Exists(path) ? JsonSerializer.Deserialize<WeeklyHistory>(File.ReadAllText(path))
            ?? throw new JsonException() : new WeeklyHistory();
        history.Observe(snapshot, now, plan);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(history));
        File.Move(path + ".tmp", path, true);
        return history;
    }
}
