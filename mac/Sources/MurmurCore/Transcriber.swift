import Foundation

private final class NoRedirect: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse,
                    newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(nil)
    }
}

public struct Transcriber {
    let session: URLSession
    public init(session: URLSession) { self.session = session }
    public static let live: Transcriber = {
        let config = URLSessionConfiguration.ephemeral
        config.timeoutIntervalForRequest = 120
        return Transcriber(session: URLSession(configuration: config, delegate: NoRedirect(), delegateQueue: nil))
    }()

    public static func validate(_ engine: Engine, _ key: String) throws {
        if key.isEmpty || key.unicodeScalars.contains(where: { $0.value <= 32 || $0.value >= 127 }) {
            throw UserError("Enter a valid API key without spaces.")
        }
        if (engine.groq && key.hasPrefix("sk-")) || (!engine.groq && key.hasPrefix("gsk_")) {
            throw UserError("This looks like a key for another provider. Check your \(engine.provider) key.")
        }
    }

    func request(_ engine: Engine, _ key: String, _ path: String) throws -> URLRequest {
        try Transcriber.validate(engine, key)
        var r = URLRequest(url: URL(string: engine.baseURL + path)!)
        r.setValue("Bearer \(key)", forHTTPHeaderField: "Authorization")
        return r
    }

    static func check(_ response: HTTPURLResponse, _ provider: String) throws {
        let code = response.statusCode
        if (200..<300).contains(code) { return }
        let retry = response.value(forHTTPHeaderField: "retry-after").flatMap { Double($0) }
        let message: String
        switch code {
        case 401: message = "\(provider) rejected the API key. Replace it in API keys."
        case 403: message = "This key lacks access. Check your \(provider) project permissions."
        case 429:
            message = retry.map { "\(provider) reached a limit. Try again in \(Int($0.rounded(.up))) seconds." }
                ?? "\(provider) reached a limit. Check usage and billing on your account."
        case 404: message = "Model unavailable. Check your \(provider) model access."
        case 413: message = "This recording is too long. Try a shorter dictation."
        case 400: message = "Check your model, language and dictionary in \(provider). The request was rejected."
        default: message = "\(provider) returned error \(code). Please try again later."
        }
        throw UserError(message)
    }

    /// Opens the TLS connection early. No key or audio is sent.
    public func prepare(_ engine: Engine) {
        var r = URLRequest(url: URL(string: engine.baseURL)!, timeoutInterval: 4)
        r.httpMethod = "HEAD"
        session.dataTask(with: r).resume()
    }

    public func verify(_ engine: Engine, key: String) async throws {
        var r = try request(engine, key, "models/" + engine.model)
        r.timeoutInterval = 15
        let (_, response) = try await session.data(for: r)
        try Transcriber.check(response as! HTTPURLResponse, engine.provider)
    }

    public static func body(engine: Engine, wave: Data, language: String, vocabulary: String, boundary: String) -> Data {
        var body = Data()
        func add(_ s: String) { body.append(Data(s.utf8)) }
        func field(_ name: String, _ value: String) {
            add("--\(boundary)\r\nContent-Disposition: form-data; name=\"\(name)\"\r\n\r\n\(value)\r\n")
        }
        field("model", engine.model)
        if !language.isEmpty { field(engine.groq ? "language" : "languages[]", language) }
        let terms = vocabulary.components(separatedBy: .newlines).map { $0.trimmed }.filter { !$0.isEmpty }
        if !terms.isEmpty { field("prompt", terms.joined(separator: ", ")) }
        add("--\(boundary)\r\nContent-Disposition: form-data; name=\"file\"; filename=\"dictation.wav\"\r\nContent-Type: audio/wav\r\n\r\n")
        body.append(wave)
        add("\r\n--\(boundary)--\r\n")
        return body
    }

    public func transcribe(_ engine: Engine, key: String, wave: Data, language: String, vocabulary: String,
                           limit: @escaping (Limit) -> Void) async throws -> String {
        var r = try request(engine, key, "audio/transcriptions")
        r.httpMethod = "POST"
        let boundary = "murmur-" + UUID().uuidString
        r.setValue("multipart/form-data; boundary=\(boundary)", forHTTPHeaderField: "Content-Type")
        let data = Transcriber.body(engine: engine, wave: wave, language: language, vocabulary: vocabulary, boundary: boundary)
        let (reply, raw) = try await session.upload(for: r, from: data)
        let response = raw as! HTTPURLResponse
        if (200..<300).contains(response.statusCode) || response.statusCode == 429 { limit(Limit.read(response, now: Date())) }
        try Transcriber.check(response, engine.provider)
        guard let json = try JSONSerialization.jsonObject(with: reply) as? [String: Any], let text = json["text"] as? String
        else { throw UserError("The provider did not return a transcript.") }
        return text.trimmed
    }
}
