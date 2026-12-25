import Foundation

public struct Entry: Codable, Equatable, Identifiable {
    public var id = UUID()
    public var at: Date
    public var text: String
    public var seconds: Double
    public var provider: String
    public var words: Int
    public var mode: WritingMode?
}

public struct AudioClip: Codable, Equatable { public var at: Date; public var seconds: Double }
public struct GroqLimits: Codable, Equatable {
    public var hourMinutes = 30
    public var dayMinutes = 120
    public init(hourMinutes: Int = 30, dayMinutes: Int = 120) { self.hourMinutes = hourMinutes; self.dayMinutes = dayMinutes }
}

public struct AudioBalance {
    public let minutes: Int
    public let used: Double
    public var left: Double { max(0, Double(minutes) * 60 - used) }
    public var fraction: Double { minutes > 0 ? min(1, max(0, left / (Double(minutes) * 60))) : 0 }
    public var label: String {
        let s = Int(left.rounded(.down))
        if s == 0 && left > 0 { return "<1s left" }
        if s % 60 == 0 { return "\(s / 60) min left" }
        return s < 60 ? "\(s)s left" : String(format: "%dm %02ds left", s / 60, s % 60)
    }
}

public struct Daily: Codable, Equatable {
    public var seconds = 0.0
    public var requests = 0
    public var words = 0
    public init() {}
}

public struct Limit: Codable, Equatable {
    public var left: Int?
    public var total: Int?
    public var seen: Date
    public var resets: Date?
    public init(left: Int?, total: Int?, seen: Date, resets: Date?) {
        self.left = left; self.total = total; self.seen = seen; self.resets = resets
    }
    public func current(_ now: Date) -> Bool {
        left != nil && now >= seen && now < (resets ?? seen.addingTimeInterval(300))
    }
    public static func read(_ response: HTTPURLResponse, now: Date) -> Limit {
        func header(_ s: String) -> String? { response.value(forHTTPHeaderField: "x-ratelimit-\(s)-requests") }
        func count(_ s: String) -> Int? { header(s).flatMap { Int($0) }.flatMap { $0 >= 0 ? $0 : nil } }
        return Limit(left: count("remaining"), total: count("limit"), seen: now,
                     resets: duration(header("reset")).map { now.addingTimeInterval($0) })
    }
    /// Providers return durations such as 2m59.56s, 1d3h or 340ms.
    public static func duration(_ input: String?) -> Double? {
        guard let input, !input.trimmed.isEmpty, input.count <= 80 else { return nil }
        let regex = try! NSRegularExpression(pattern: #"(\d{1,10}(?:\.\d+)?)(ms|s|m|h|d)"#)
        let s = input as NSString
        var total = 0.0, cursor = 0
        for m in regex.matches(in: input, range: NSRange(location: 0, length: s.length)) {
            if m.range.location != cursor { return nil }
            cursor += m.range.length
            let unit = s.substring(with: m.range(at: 2))
            let factor = ["ms": 0.001, "s": 1, "m": 60, "h": 3600, "d": 86400][unit]!
            total += Double(s.substring(with: m.range(at: 1)))! * factor
        }
        return cursor == s.length && total <= 31 * 86400 ? total : nil
    }
}

public struct Combo: Codable, Equatable, Hashable {
    /// Carbon virtual key code and modifier mask.
    public var key: UInt32
    public var modifiers: UInt32
    public static let command: UInt32 = 256, shift: UInt32 = 512, option: UInt32 = 2048, control: UInt32 = 4096
    public init(_ modifiers: UInt32, _ key: UInt32) { self.modifiers = modifiers; self.key = key }

    static let names: [UInt32: String] = [
        0: "A", 11: "B", 8: "C", 2: "D", 14: "E", 3: "F", 5: "G", 4: "H", 34: "I", 38: "J", 40: "K", 37: "L",
        46: "M", 45: "N", 31: "O", 35: "P", 12: "Q", 15: "R", 1: "S", 17: "T", 32: "U", 9: "V", 13: "W",
        7: "X", 16: "Y", 6: "Z", 29: "0", 18: "1", 19: "2", 20: "3", 21: "4", 23: "5", 22: "6", 26: "7",
        28: "8", 25: "9", 49: "Space", 36: "Return", 48: "Tab", 51: "Delete", 124: "→", 123: "←", 125: "↓",
        126: "↑", 122: "F1", 120: "F2", 99: "F3", 118: "F4", 96: "F5", 97: "F6", 98: "F7", 100: "F8",
        101: "F9", 109: "F10", 103: "F11", 111: "F12", 105: "F13", 107: "F14", 113: "F15", 106: "F16",
        64: "F17", 79: "F18", 80: "F19", 27: "-", 24: "=", 33: "[", 30: "]", 41: ";", 39: "'", 43: ",",
        47: ".", 44: "/", 42: "\\", 50: "`",
    ]
    public var parts: [String] {
        var p: [String] = []
        if modifiers & Combo.control != 0 { p.append("⌃ Control") }
        if modifiers & Combo.option != 0 { p.append("⌥ Option") }
        if modifiers & Combo.shift != 0 { p.append("⇧ Shift") }
        if modifiers & Combo.command != 0 { p.append("⌘ Command") }
        p.append(Combo.names[key] ?? "Key \(key)")
        return p
    }
    public var label: String { parts.joined(separator: " + ") }
    public var problem: String? {
        if key == 53 { return "Esc is used to cancel recording." }
        if Combo.names[key] == nil { return "Add a letter, number, function key or another key." }
        if modifiers == Combo.command && [9, 8, 7, 0, 12, 13, 48].contains(key) {
            return "macOS apps need that shortcut. Try another."
        }
        return nil
    }

    static let c = control, o = option, s = shift
    public static let presets: [Combo] = [
        Combo(c | o, 49), Combo(c | o, 2), Combo(c | o, 46), Combo(c | o, 101),
        Combo(o | s, 49), Combo(o | s, 2), Combo(o | s, 46), Combo(o | s, 101),
        Combo(c | s, 49), Combo(c | s, 2), Combo(c | s, 46), Combo(c | s, 101),
        Combo(c, 49), Combo(c, 101), Combo(o, 101), Combo(s, 124),
        Combo(0, 118), Combo(0, 96), Combo(0, 97), Combo(0, 98),
        Combo(0, 100), Combo(0, 101), Combo(0, 109), Combo(0, 103),
    ]
}

public struct Profile: Codable, Equatable {
    public var model = Engine.all[0].model
    public var keys: [String: String] = [:]
    public var limits: [String: Limit] = [:]
    public var monthlyMinutes: [String: Int] = [:]
    public var groqLimits = GroqLimits()
    public var groqAudio: [AudioClip] = []
    public var usage: [String: Daily] = [:]
    public var history: [Entry] = []
    public var vocabulary = ""
    public var corrections: [Phrase] = []
    public var snippets: [Phrase] = []
    public var language = ""
    public var microphone = ""
    public var shortcut = Combo.presets[0]
    public var hold = false
    public var paste = true
    public var keepHistory = true
    public var mode = WritingMode.original
    public var menuBar = true
    public init() {}

    public var active: Engine { Engine.all.first { $0.model == model } ?? Engine.all[0] }
    public func key(_ e: Engine) -> String { keys[e.provider] ?? "" }
    public mutating func setKey(_ e: Engine, _ key: String) {
        if self.key(e) != key { for c in Engine.all where c.provider == e.provider { limits[c.model] = nil } }
        keys[e.provider] = key.isEmpty ? nil : key
    }

    static func dayKey(_ date: Date, _ provider: String) -> String {
        let c = Calendar.current.dateComponents([.year, .month, .day], from: date)
        return String(format: "%04d%02d%02d", c.year!, c.month!, c.day!) + provider
    }
    public func day(_ date: Date, _ provider: String) -> Daily { usage[Profile.dayKey(date, provider)] ?? Daily() }
    public func month(_ date: Date, _ provider: String) -> Daily {
        var total = Daily()
        for i in 0..<Calendar.current.component(.day, from: date) {
            let d = day(Calendar.current.date(byAdding: .day, value: -i, to: date)!, provider)
            total.seconds += d.seconds; total.requests += d.requests; total.words += d.words
        }
        return total
    }
    public mutating func prune(_ now: Date) {
        let cutoff = now.addingTimeInterval(-86400)
        groqAudio.removeAll { $0.at <= cutoff || $0.seconds <= 0 || !$0.seconds.isFinite }
    }
    public func groqRemaining(_ now: Date) -> (hour: AudioBalance, day: AudioBalance) {
        var hour = 0.0, day = 0.0
        for clip in groqAudio where clip.at <= now {
            if clip.at > now.addingTimeInterval(-86400) { day += clip.seconds }
            if clip.at > now.addingTimeInterval(-3600) { hour += clip.seconds }
        }
        return (AudioBalance(minutes: groqLimits.hourMinutes, used: hour),
                AudioBalance(minutes: groqLimits.dayMinutes, used: day))
    }
    public static func wordCount(_ text: String) -> Int {
        let regex = try! NSRegularExpression(pattern: #"[\p{L}\p{N}]+(?:['’\-][\p{L}\p{N}]+)*"#)
        return regex.numberOfMatches(in: text, range: NSRange(text.startIndex..., in: text))
    }
    @discardableResult
    public mutating func record(_ engine: Engine, text: String, seconds: Double, at: Date) -> Entry {
        let words = Profile.wordCount(text)
        let key = Profile.dayKey(at, engine.provider)
        var today = usage[key] ?? Daily()
        today.requests += 1; today.seconds += seconds; today.words += words
        usage[key] = today
        if engine.groq && seconds > 0 { prune(at); groqAudio.append(AudioClip(at: at, seconds: seconds)) }
        let entry = Entry(at: at, text: text, seconds: seconds, provider: engine.provider, words: words, mode: mode)
        if keepHistory && !text.isEmpty {
            history.insert(entry, at: 0)
            if history.count > 100 { history.removeLast(history.count - 100) }
        }
        return entry
    }
}
