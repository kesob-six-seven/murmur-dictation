import AppKit
import MurmurCore
import SwiftUI

/// Renders every page with sample data, for screenshots and a launch check.
@MainActor
enum Snapshot {
    static func run(folder: String) {
        var p = Profile()
        p.keys["Groq"] = "gsk_sample"
        p.hold = true
        p.mode = .clean
        p.shortcut = Combo(0, 101)
        p.record(Engine.all[0], text: "Can you send me the latest version before the meeting?", seconds: 6, at: Date())
        p.corrections = [Phrase("open eye", "OpenAI")]
        p.snippets = [Phrase("my email", "work@example.org")]
        p.limits[p.model] = Limit(left: 47, total: 2000, seen: Date(), resets: Date().addingTimeInterval(600))
        try? FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        let model = Model(vault: nil, profile: p)
        let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 1060, height: 740), styleMask: [.titled],
                              backing: .buffered, defer: false)
        window.appearance = NSAppearance(named: .darkAqua)
        let view = NSHostingView(rootView: RootView(model: model))
        window.contentView = view
        window.orderFrontRegardless()
        for name in ["Dictation", "History", "Dictionary", "Snippets", "Usage", "API keys", "Settings"] {
            model.section = name
            RunLoop.main.run(until: Date().addingTimeInterval(0.6))
            guard let rep = view.bitmapImageRepForCachingDisplay(in: view.bounds) else { exit(1) }
            view.cacheDisplay(in: view.bounds, to: rep)
            let png = rep.representation(using: .png, properties: [:])!
            try! png.write(to: URL(fileURLWithPath: folder).appendingPathComponent(name.replacingOccurrences(of: " ", with: "-") + ".png"))
        }
        exit(0)
    }
}
