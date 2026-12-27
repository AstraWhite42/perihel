import Foundation
import Darwin

enum AntigravityPlan {
    static func label(_ raw: String) -> String? {
        let value = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !value.isEmpty, value.count <= 80, value.rangeOfCharacter(from: .controlCharacters) == nil else { return nil }
        let prefix = "Antigravity ", suffix = " Quota"
        if value.hasPrefix(prefix), value.hasSuffix(suffix) {
            let label = value.dropFirst(prefix.count).dropLast(suffix.count).trimmingCharacters(in: .whitespaces)
            return label.isEmpty ? nil : label
        }
        return value
    }

    // agy only invokes statusLine in terminal sessions. Keep the terminal private and
    // pass just the tier through a named pipe, never the full session payload.
    static func read(path: String, timeout: TimeInterval = 18) -> String? {
        let directory = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        guard mkdir(directory.path, 0o700) == 0 else { return nil }
        defer { rmdir(directory.path) }
        let pipe = directory.appendingPathComponent("tier").path
        guard mkfifo(pipe, 0o600) == 0 else { return nil }
        defer { unlink(pipe) }
        let fd = open(pipe, O_RDWR | O_NONBLOCK | O_CLOEXEC)
        guard fd >= 0 else { return nil }
        defer { close(fd) }
        let command = "tier=$(/usr/bin/plutil -extract plan_tier raw -o - - 2>/dev/null) && printf '%s\\n' \"$tier\" > " + CLIReader.shellQuote(pipe) + " || :"
        let settings = ["statusLine": ["type": "command", "command": command]]
        guard let data = try? JSONEncoder().encode(settings) else { return nil }

        var master: Int32 = -1, slave: Int32 = -1
        var size = winsize(ws_row: 40, ws_col: 130, ws_xpixel: 0, ws_ypixel: 0)
        guard openpty(&master, &slave, nil, nil, &size) == 0 else { return nil }
        defer { close(master) }
        let terminal = FileHandle(fileDescriptor: slave, closeOnDealloc: true)
        let process = Process()
        process.executableURL = URL(fileURLWithPath: path)
        process.arguments = ["--settings", String(decoding: data, as: UTF8.self)]
        process.currentDirectoryURL = FileManager.default.homeDirectoryForCurrentUser
        var environment = CLIReader.environment(for: path)
        environment["TERM"] = "xterm-256color"
        process.environment = environment
        process.standardInput = terminal
        process.standardOutput = terminal
        process.standardError = terminal
        do { try process.run() } catch { return nil }
        try? terminal.close()
        defer {
            if process.isRunning {
                process.terminate()
                let stop = ProcessInfo.processInfo.systemUptime + 0.5
                while process.isRunning && ProcessInfo.processInfo.systemUptime < stop { usleep(10_000) }
                if process.isRunning { kill(process.processIdentifier, SIGKILL) }
            }
            process.waitUntilExit()
        }
        var fds = [pollfd(fd: fd, events: Int16(POLLIN), revents: 0),
                   pollfd(fd: master, events: Int16(POLLIN), revents: 0)]
        var buffer = [UInt8](repeating: 0, count: 8192)
        let deadline = ProcessInfo.processInfo.systemUptime + timeout
        while process.isRunning && ProcessInfo.processInfo.systemUptime < deadline {
            let ready = poll(&fds, 2, 200)
            if ready < 0 && errno != EINTR { return nil }
            guard ready > 0 else { continue }
            if fds[0].revents & Int16(POLLIN) != 0 {
                let count = Darwin.read(fd, &buffer, buffer.count)
                if count > 0, let end = buffer[..<count].firstIndex(of: 10),
                   let tier = label(String(decoding: buffer[..<end], as: UTF8.self)) { return tier }
            }
            if fds[1].revents != 0 {
                guard Darwin.read(master, &buffer, buffer.count) > 0 else { return nil }
            }
        }
        return nil
    }
}
