import Foundation

public struct UserError: LocalizedError, Equatable {
    public let message: String
    public init(_ message: String) { self.message = message }
    public var errorDescription: String? { message }
}

public struct Engine: Identifiable, Equatable {
    public let provider: String
    public let model: String
    public let label: String
    public var id: String { model }
    public var groq: Bool { provider == "Groq" }
    public var baseURL: String { groq ? "https://api.groq.com/openai/v1/" : "https://api.openai.com/v1/" }
    public var keysURL: String { groq ? "https://console.groq.com/keys" : "https://platform.openai.com/api-keys" }
    public var usageURL: String { groq ? "https://console.groq.com/settings/limits" : "https://platform.openai.com/usage" }

    public static let all = [
        Engine(provider: "Groq", model: "whisper-large-v3-turbo", label: "Whisper Large v3 Turbo"),
        Engine(provider: "Groq", model: "whisper-large-v3", label: "Whisper Large v3"),
        Engine(provider: "OpenAI", model: "gpt-transcribe", label: "GPT Transcribe"),
    ]
}
