import XCTest
@testable import MurmurCore

final class CoreTests: XCTestCase {
    func testDurations() {
        XCTAssertEqual(Limit.duration("1h2m3.5s250ms")!, 3723.75, accuracy: 0.001)
        XCTAssertEqual(Limit.duration("2m59.56s")!, 179.56, accuracy: 0.001)
        XCTAssertNil(Limit.duration("bad"))
        XCTAssertNil(Limit.duration("10h invalid"))
    }

    // Same expectations as the Windows tests (with Mac line endings).
    func testCleanup() {
        XCTAssertEqual(Writing.format(" Um, thanks, new line hello  there. ", cleanUp: true), "Thanks\nHello there.")
        XCTAssertEqual(Writing.format("The new line is called UM. Say uh again.", cleanUp: true), "The new line is called UM. Say uh again.")
        XCTAssertEqual(Writing.format("Uhh... i’ll check. send it, new paragraph i agree!", cleanUp: true), "I’ll check. Send it\n\nI agree!")
        XCTAssertEqual(Writing.format("Um, new line", cleanUp: false), "Um, new line")
    }

    func testPhrasesAndNotes() throws {
        let corrections = [Phrase("open eye", "OpenAI"), Phrase("eye", "I"), Phrase("a+b", "A+B")]
        let snippets = [Phrase("my signature", "Regards,\nChris $1"), Phrase("tail", "literal"), Phrase("quote cost", "The total is $100.")]
        func apply(_ s: String, _ m: WritingMode = .original) throws -> String {
            try Writing.apply(s, mode: m, corrections: corrections, snippets: snippets)
        }
        XCTAssertEqual(try apply("Try Open   Eye today. Eye!"), "Try OpenAI today. I!")
        XCTAssertEqual(try apply("cocktail, tail, a+b"), "cocktail, literal, A+B")
        XCTAssertEqual(try apply("MY SIGNATURE."), "Regards,\nChris $1")
        XCTAssertEqual(try apply("Hello. Quote cost."), "Hello. The total is $100.")
        XCTAssertEqual(try apply("Um, try Open Eye. Review it!", .notes), "• Try OpenAI.\n• Review it!")
        XCTAssertEqual(try apply("first; second, next point third", .notes), "• First\n• Second\n• Third")
        XCTAssertEqual(try apply("The next point is a new bullet design.", .notes), "• The next point is a new bullet design.")
    }

    func testRecordAndLimits() {
        var p = Profile()
        let now = Date()
        p.record(Engine.all[0], text: "don't stop, well-known fact", seconds: 90, at: now)
        XCTAssertEqual(p.history.first?.words, 4)
        XCTAssertEqual(p.groqRemaining(now).hour.label, "28m 30s left")
        XCTAssertEqual(p.groqRemaining(now.addingTimeInterval(3601)).hour.label, "30 min left")
        XCTAssertEqual(p.month(now, "Groq").requests, 1)
        p.keepHistory = false
        p.record(Engine.all[0], text: "x", seconds: 1, at: now)
        XCTAssertEqual(p.history.count, 1)
    }

    func testWave() {
        XCTAssertNil(Wave.finish([Int16](repeating: 0, count: 16000), peak: 0))
        XCTAssertNil(Wave.finish([Int16](repeating: 999, count: 100), peak: 1))
        var samples = [Int16](repeating: 0, count: 32000)
        for i in 16000..<24000 { samples[i] = 4000 }
        let result = Wave.finish(samples, peak: 0.2)!
        XCTAssertEqual(result.data.count, 44 + (8000 + 6400) * 2)
        XCTAssertEqual(result.seconds, 0.9, accuracy: 0.001)
    }

    func testRequestBodyAndKeys() {
        let body = String(decoding: Transcriber.body(engine: Engine.all[2], wave: Data("W".utf8), language: "en",
                                                     vocabulary: "Murmur\n\nKesob", boundary: "b"), as: UTF8.self)
        XCTAssertTrue(body.contains("name=\"languages[]\""))
        XCTAssertTrue(body.contains("Murmur, Kesob"))
        XCTAssertThrowsError(try Transcriber.validate(Engine.all[0], "sk-abc"))
        XCTAssertThrowsError(try Transcriber.validate(Engine.all[0], "a b"))
        XCTAssertNoThrow(try Transcriber.validate(Engine.all[0], "gsk_abc"))
    }

    func testShortcutsAndProfile() throws {
        XCTAssertEqual(Set(Combo.presets).count, 24)
        XCTAssertTrue(Combo.presets.allSatisfy { $0.problem == nil })
        var p = Profile()
        p.setKey(Engine.all[0], "gsk_x")
        p.snippets = [Phrase("a", "b")]
        XCTAssertEqual(try JSONDecoder().decode(Profile.self, from: JSONEncoder().encode(p)), p)
    }
}
