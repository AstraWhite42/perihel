import SwiftUI
import CryptoKit

struct WeeklyHistory: Codable {
    struct Sample: Codable {
        let id: UUID
        let name: String
        let start, end, sampledAt: Date
        let used: Double
    }
    struct Entry: Codable, Identifiable {
        let sample: Sample
        let nextStart: Date?
        var id: UUID { sample.id }
        let reset: Date
        let expected: Double
        init(_ sample: Sample, nextStart: Date?, estimate: Date? = nil) {
            self.sample = sample
            self.nextStart = nextStart
            reset = min(sample.end, nextStart ?? estimate ?? sample.end)
            expected = reset.timeIntervalSince(sample.start) / sample.end.timeIntervalSince(sample.start) * 100
        }
        var delta: Double { sample.used - expected }
    }
    private(set) var pending: [String: Sample] = [:]
    private(set) var entries: [Entry] = []

    // Keep the old reading until a nonzero observation confirms the new window.
    private var estimatedStarts: [String: Date]?

    func visibleEntries(at now: Date) -> [Entry] {
        let due = pending.compactMap { key, sample -> Entry? in
            let estimate = estimatedStarts?[key]
            guard sample.end <= now || estimate != nil else { return nil }
            return Entry(sample, nextStart: nil, estimate: estimate)
        }
        return due.isEmpty ? entries : (due + entries).sorted { $0.reset > $1.reset }
    }

    mutating func observe(_ snapshot: Snapshot, at now: Date) {
        for (key, bucket) in snapshot.buckets {
            // A full allowance can carry a moving estimate until the first usage.
            guard let window = bucket.orderedWindows.first(where: { $0.1.isWeekly })?.1,
                  let reportedStart = window.start, let reportedEnd = window.end, reportedStart <= now, now < reportedEnd,
                  let used = window.usedPercent, (0...100).contains(used) else { continue }
            let old = pending[key]
            // The same CLI deadline can differ by a second between polls.
            let sameWindow = old.map { abs(reportedStart.timeIntervalSince($0.start)) <= 1 } ?? false
            let start = sameWindow ? old?.start ?? reportedStart : reportedStart
            let end = sameWindow ? old?.end ?? reportedEnd : reportedEnd
            if used == 0 {
                if let old, start > old.start, start >= old.sampledAt, start < old.end {
                    if estimatedStarts == nil { estimatedStarts = [:] }
                    estimatedStarts?[key] = start
                }
                continue
            }
            if let old {
                guard now >= old.sampledAt, start >= old.start else { continue }
                if start > old.start {
                    guard start >= old.sampledAt else { continue }
                    entries.insert(Entry(old, nextStart: start), at: 0)
                } else if used < old.used {
                    continue
                }
            }
            estimatedStarts?.removeValue(forKey: key)
            let id = old.flatMap { $0.start == start ? $0.id : nil } ?? UUID()
            pending[key] = Sample(id: id, name: bucket.limitName ?? (key == "codex" ? "Codex" : key),
                                  start: start, end: end, sampledAt: now, used: used)
        }
        entries.sort { $0.reset > $1.reset }
    }

    static func storageKey(id: String?, email: String?) -> String? {
        let identity = [id, email?.lowercased()].compactMap { $0 }.filter { !$0.isEmpty }.joined(separator: "\n")
        guard !identity.isEmpty else { return nil }
        return "weeklyHistory.v1." + Data(SHA256.hash(data: Data(identity.utf8))).base64EncodedString()
    }
}
