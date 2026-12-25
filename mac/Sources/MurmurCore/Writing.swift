import Foundation

public enum WritingMode: String, Codable, CaseIterable, Identifiable {
    case original = "Original", clean = "Clean", notes = "Notes"
    public var id: String { rawValue }
    public var detail: String {
        switch self {
        case .original: return "Keep the words and punctuation returned by your provider."
        case .clean: return "Tidy spacing and capitals. A comma before “new line” starts a line."
        case .notes: return "Make bullets at sentences, semicolons and “, next point”."
        }
    }
}

public struct Phrase: Codable, Equatable, Identifiable {
    public var id: UUID
    public var spoken: String
    public var written: String
    public init(_ spoken: String, _ written: String) {
        id = UUID(); self.spoken = spoken; self.written = written
    }
}

extension String {
    func replacing(pattern: String, with template: String) -> String {
        let regex = try! NSRegularExpression(pattern: pattern)
        return regex.stringByReplacingMatches(in: self, range: NSRange(startIndex..., in: self), withTemplate: template)
    }
    func transforming(pattern: String, _ transform: (NSTextCheckingResult, NSString) -> String) -> String {
        let regex = try! NSRegularExpression(pattern: pattern)
        let source = self as NSString
        var result = "", cursor = 0
        for match in regex.matches(in: self, range: NSRange(location: 0, length: source.length)) {
            result += source.substring(with: NSRange(location: cursor, length: match.range.location - cursor))
            result += transform(match, source)
            cursor = NSMaxRange(match.range)
        }
        return result + source.substring(from: cursor)
    }
    var trimmed: String { trimmingCharacters(in: .whitespacesAndNewlines) }
}

public enum Writing {
    public static func normalize(_ phrase: String) -> String {
        phrase.trimmed.replacing(pattern: #"\s+"#, with: " ")
    }

    public static func sentenceCase(_ text: String) -> String {
        text.transforming(pattern: #"(?m)(?:^|(?<=[.!?])\s+)[a-z](?![A-Z])"#) { m, s in
            s.substring(with: m.range).uppercased()
        }
    }

    public static func format(_ raw: String, cleanUp: Bool) -> String {
        if !cleanUp { return raw.trimmed }
        var text = raw.replacing(pattern: #"(?m)^[ \t]*(?:[Uu]h+|[Uu]m+|[Ee]rm+|[Uu]mm+h+)[,.…]+[ \t]+(?=\S)"#, with: "")
        text = text.transforming(pattern: #"(?i),[ \t]+new[ \t]+(line|paragraph)\b[,. \t]*(?=\w)"#) { m, s in
            s.substring(with: m.range(at: 1)).lowercased() == "line" ? "\n" : "\n\n"
        }
        text = text.replacing(pattern: #"[ \t]+"#, with: " ").replacing(pattern: #" +([.,!?;:])"#, with: "$1").trimmed
        text = text.replacing(pattern: #"(?<![\w./@])i(?=\s|$|[!?.,]|['’](?:m|ll|d|ve)\b)"#, with: "I")
        return sentenceCase(text)
    }

    public static func apply(_ raw: String, mode: WritingMode, corrections: [Phrase], snippets: [Phrase]) throws -> String {
        var text = format(raw, cleanUp: mode != .original)
        if text.isEmpty { return "" }
        // A standalone spoken snippet keeps its exact punctuation even if the
        // speech service appended a full stop to the trigger.
        let spoken = normalize(text)
        func snippet(_ key: String) -> Phrase? { snippets.first { $0.spoken.lowercased() == key.lowercased() } }
        var bare = spoken
        while let last = bare.last, ".!?。！？".contains(last) { bare.removeLast() }
        if let exact = snippet(spoken) ?? snippet(bare) { return exact.written }

        if mode == .notes {
            text = text.replacing(pattern: #"(?i),[ \t]+(?:new bullet(?: point)?|next point)\b[:,. \t]*(?=\w)"#, with: "\n")
            text = text.replacing(pattern: #"(?<=[.!?])\s+|(?<=[。！？।])\s*|[;\r\n•]+"#, with: "\n")
            text = text.components(separatedBy: "\n")
                .map { $0.trimmed.replacing(pattern: #"^[-*]\s+"#, with: "") }
                .filter { !$0.isEmpty }
                .map { "• " + sentenceCase($0) }
                .joined(separator: "\n")
        }

        // Match literal whole phrases longest first, never treating user text
        // as a pattern or rescanning expansions.
        var lookup: [String: String] = [:]
        for item in corrections + snippets where !item.spoken.isEmpty { lookup[item.spoken.lowercased()] = item.written }
        if lookup.isEmpty { return text }
        let alternatives = lookup.keys.sorted { $0.count > $1.count }.map {
            $0.components(separatedBy: " ").map { NSRegularExpression.escapedPattern(for: $0) }.joined(separator: #"[ \t]+"#)
        }
        let pattern = #"(?i)(?<![\p{L}\p{M}\p{N}_])(?:"# + alternatives.joined(separator: "|") + #")(?![\p{L}\p{M}\p{N}_])"#
        let regex = try NSRegularExpression(pattern: pattern)
        let source = text as NSString
        var result = "", cursor = 0
        for match in regex.matches(in: text, range: NSRange(location: 0, length: source.length)) {
            if match.range.location < cursor { continue }
            guard let replacement = lookup[normalize(source.substring(with: match.range)).lowercased()] else { continue }
            if result.utf16.count + replacement.utf16.count > 150_000 {
                throw UserError("The expanded text is too long. Shorten the snippet or its trigger.")
            }
            result += source.substring(with: NSRange(location: cursor, length: match.range.location - cursor))
            result += replacement
            cursor = NSMaxRange(match.range)
            if cursor < source.length, let last = replacement.last, ".!?".contains(last),
               source.substring(with: NSRange(location: cursor, length: 1)) == String(last) { cursor += 1 }
        }
        return result + source.substring(from: cursor)
    }
}
