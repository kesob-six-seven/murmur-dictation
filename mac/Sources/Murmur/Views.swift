import AppKit
import MurmurCore
import SwiftUI

extension Color {
    init(hex: Int) { self.init(red: Double(hex >> 16 & 255) / 255, green: Double(hex >> 8 & 255) / 255, blue: Double(hex & 255) / 255) }
    static let canvas = Color(hex: 0x17171A), sidebar = Color(hex: 0x1F1F23), card = Color(hex: 0x222227)
    static let accent = Color(hex: 0x8B7CF6), muted = Color(hex: 0xA5A5B0), good = Color(hex: 0x4ECB95), bad = Color(hex: 0xFF7A85)
}

func timeLabel(_ seconds: Double) -> String {
    let s = Int(seconds.rounded())
    return s >= 3600 ? "\(s / 3600)h \(s / 60 % 60)m" : String(format: "%dm %02ds", s / 60, s % 60)
}

func openURL(_ s: String) { if let url = URL(string: s) { NSWorkspace.shared.open(url) } }

struct Card<Content: View>: View {
    @ViewBuilder var content: Content
    var body: some View {
        VStack(alignment: .leading, spacing: 14) { content }
            .padding(18).frame(maxWidth: .infinity, alignment: .leading)
            .background(Color.card).cornerRadius(16)
    }
}

struct RootView: View {
    @ObservedObject var model: Model
    private let pages = [("Dictation", "waveform"), ("History", "clock.arrow.circlepath"), ("Dictionary", "book"),
                         ("Snippets", "doc.badge.plus"), ("Usage", "chart.bar")]
    var body: some View {
        HStack(spacing: 0) {
            VStack(alignment: .leading, spacing: 4) {
                Label("Murmur", systemImage: "waveform.circle.fill").font(.system(size: 21, weight: .semibold))
                    .padding(.bottom, 20).padding(.leading, 8)
                ForEach(pages, id: \.0) { nav($0.0, $0.1) }
                Spacer()
                nav("API keys", "key")
                nav("Settings", "gearshape")
                Divider().padding(.vertical, 8)
                Text(model.data.active.provider).font(.system(size: 14, weight: .semibold)).padding(.leading, 10)
                Text(model.data.key(model.data.active).isEmpty ? "Add API key" : "Key saved").font(.system(size: 12))
                    .foregroundColor(model.data.key(model.data.active).isEmpty ? .muted : .good).padding(.leading, 10)
            }
            .padding(14).frame(width: 200).frame(maxHeight: .infinity).background(Color.sidebar)
            ScrollView {
                VStack(alignment: .leading, spacing: 18) {
                    Text(model.section).font(.system(size: 29, weight: .semibold))
                    switch model.section {
                    case "History": HistoryPage(model: model)
                    case "Dictionary": PhrasePage(model: model, snippet: false).id("dictionary")
                    case "Snippets": PhrasePage(model: model, snippet: true).id("snippets")
                    case "Usage": UsagePage(model: model)
                    case "API keys": KeysPage(model: model)
                    case "Settings": SettingsPage(model: model)
                    default: HomePage(model: model)
                    }
                }
                .padding(.horizontal, 34).padding(.vertical, 28).frame(maxWidth: 960, alignment: .leading)
                .frame(maxWidth: .infinity)
            }
        }
        .background(Color.canvas)
        .tint(.accent)
        .preferredColorScheme(.dark)
        .overlay(alignment: .bottom) {
            if let notice = model.notice {
                Text(notice).padding(12).background(Color(hex: 0x34343B)).cornerRadius(10).padding(.bottom, 20)
            }
        }
    }
    private func nav(_ title: String, _ icon: String) -> some View {
        Button { model.section = title } label: {
            HStack(spacing: 10) { Image(systemName: icon).frame(width: 20); Text(title); Spacer() }
                .padding(.horizontal, 12).frame(height: 38).contentShape(Rectangle())
                .background(model.section == title ? Color(hex: 0x34343B) : .clear).cornerRadius(10)
        }.buttonStyle(.plain)
    }
}

struct RibbonView: View {
    let level: Double
    var body: some View {
        TimelineView(.animation(minimumInterval: 0.05)) { context in
            Canvas { g, size in
                let t = context.date.timeIntervalSinceReferenceDate
                let colors = [Color(hex: 0x3EA8FF), Color(hex: 0x6A6CFF), Color(hex: 0xA45CFF), Color(hex: 0xF27AC0)]
                for line in 0..<14 {
                    var path = Path()
                    for x in stride(from: 0.0, through: size.width, by: 4) {
                        let u: Double = x / size.width
                        let phase: Double = u * 14 + Double(line) * 0.22 + t * 1.3
                        let envelope: Double = sin(u * .pi) * (0.16 + 0.28 * level)
                        let fade: Double = 1 - Double(line) / 30
                        let y: Double = size.height / 2 + sin(phase) * envelope * size.height * fade
                        if x == 0 { path.move(to: CGPoint(x: x, y: y)) } else { path.addLine(to: CGPoint(x: x, y: y)) }
                    }
                    g.stroke(path, with: .linearGradient(Gradient(colors: colors), startPoint: .zero,
                             endPoint: CGPoint(x: size.width, y: 0)), lineWidth: 0.8)
                }
            }
        }.frame(height: 150)
    }
}

struct HomePage: View {
    @ObservedObject var model: Model
    var body: some View {
        let data = model.data
        let ready = !data.key(data.active).isEmpty
        HStack {
            Picker("Style", selection: bind(\.mode)) { ForEach(WritingMode.allCases) { Text($0.rawValue).tag($0) } }
            InputPicker(model: model)
            LanguagePicker(model: model)
        }
        RibbonView(level: model.level)
        VStack(spacing: 10) {
            // Keep the same view while held, so the release still reaches it.
            if ready && data.hold && (!model.recording || model.holding) {
                pill(model.recording ? "Release to finish" : "Hold to dictate", "mic.fill")
                    .gesture(DragGesture(minimumDistance: 0)
                        .onChanged { _ in if !model.recording && !model.holding { model.holding = true; model.start(nil) } }
                        .onEnded { _ in model.holding = false; model.finish() })
            } else {
                Button {
                    if model.holding { return }
                    if !ready { model.section = "API keys" } else if model.sending && !model.recording { model.cancel() }
                    else { model.toggle() }
                } label: {
                    pill(model.recording ? "Finish dictation" : model.sending ? "Cancel transcription"
                         : ready ? "Start dictation" : "Set up dictation",
                         model.recording ? "stop.fill" : model.sending ? "xmark" : "mic.fill")
                }.buttonStyle(.plain)
            }
            if model.recording {
                Text("Listening    \(model.elapsed / 60):\(String(format: "%02d", model.elapsed % 60)) / 12:00    ·    Esc cancels")
            } else if model.sending {
                Text("Transcribing…").foregroundColor(.muted)
            } else if !ready {
                Text("Connect your Groq or OpenAI key").foregroundColor(.muted)
            } else if !model.bound {
                Button("Choose an available shortcut") { model.section = "Settings" }
            } else {
                HStack {
                    Text("Shortcut  \(data.shortcut.label)").foregroundColor(.muted)
                    Toggle("Hold to talk", isOn: bind(\.hold)).toggleStyle(.switch).controlSize(.mini)
                }
            }
            if let error = model.error { Text(error).foregroundColor(.bad) }
        }.frame(maxWidth: .infinity)
        if data.active.groq { GroqBars(model: model) }
        let today = Engine.all.map(\.provider).unique.map { data.day(Date(), $0) }
        HStack {
            metric("Words today", "\(today.map(\.words).reduce(0, +))")
            metric("Dictations today", "\(today.map(\.requests).reduce(0, +))")
            metric("Time today", timeLabel(today.map(\.seconds).reduce(0, +)))
            let limit = data.limits[data.active.model]
            metric("Requests left", limit?.current(Date()) == true ? "\(limit!.left!)" : "—")
        }
        Divider()
        Text(data.keepHistory ? "Recent dictations" : "Latest dictation").font(.system(size: 20, weight: .semibold))
        if let latest = model.latest { EntryRow(model: model, entry: latest) }
        else if data.history.isEmpty { Text("Your dictations will appear here.").foregroundColor(.muted) }
        else { ForEach(data.history.prefix(3)) { EntryRow(model: model, entry: $0) } }
    }
    private func bind<T>(_ path: WritableKeyPath<Profile, T>) -> Binding<T> {
        Binding(get: { model.data[keyPath: path] }, set: { v in model.update { $0[keyPath: path] = v } })
    }
    private func pill(_ title: String, _ icon: String) -> some View {
        Label(title, systemImage: icon).font(.system(size: 15, weight: .semibold))
            .foregroundColor(model.recording ? .white : .canvas)
            .padding(.horizontal, 26).frame(height: 48)
            .background(model.recording ? Color(hex: 0xDB3E62) : Color(hex: 0xF5F5F7)).clipShape(SwiftUI.Capsule())
    }
    private func metric(_ name: String, _ value: String) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(value).font(.system(size: 23, weight: .semibold))
            Text(name).foregroundColor(.muted)
        }.frame(maxWidth: .infinity, alignment: .leading)
    }
}

extension Array where Element: Hashable {
    var unique: [Element] { var seen = Set<Element>(); return filter { seen.insert($0).inserted } }
}

struct InputPicker: View {
    @ObservedObject var model: Model
    var body: some View {
        let names = Recorder.inputs().map(\.localizedName)
        Picker("Input", selection: Binding(get: { model.data.microphone }, set: { v in model.update { $0.microphone = v } })) {
            Text("Default input").tag("")
            ForEach(names, id: \.self) { Text($0).tag($0) }
            if !model.data.microphone.isEmpty && !names.contains(model.data.microphone) {
                Text(model.data.microphone + " (unavailable)").tag(model.data.microphone)
            }
        }.disabled(model.busy)
    }
}

struct LanguagePicker: View {
    @ObservedObject var model: Model
    static let languages = [("Auto-detect", ""), ("English", "en"), ("Hindi", "hi"), ("Spanish", "es"), ("French", "fr"),
        ("German", "de"), ("Arabic", "ar"), ("Bengali", "bn"), ("Chinese", "zh"), ("Dutch", "nl"), ("Gujarati", "gu"),
        ("Indonesian", "id"), ("Italian", "it"), ("Japanese", "ja"), ("Kannada", "kn"), ("Korean", "ko"),
        ("Malayalam", "ml"), ("Marathi", "mr"), ("Polish", "pl"), ("Portuguese", "pt"), ("Punjabi", "pa"),
        ("Russian", "ru"), ("Tamil", "ta"), ("Telugu", "te"), ("Thai", "th"), ("Turkish", "tr"), ("Ukrainian", "uk"),
        ("Urdu", "ur"), ("Vietnamese", "vi")]
    var body: some View {
        Picker("Language", selection: Binding(get: { model.data.language }, set: { v in model.update { $0.language = v } })) {
            ForEach(Self.languages, id: \.1) { Text($0.0).tag($0.1) }
        }.disabled(model.busy)
    }
}

struct GroqBars: View {
    @ObservedObject var model: Model
    @State private var editing = false
    @State private var hour = ""
    @State private var day = ""
    var body: some View {
        TimelineView(.periodic(from: .now, by: 5)) { _ in
            let left = model.data.groqRemaining(Date())
            VStack(spacing: 8) {
                HStack {
                    Text("Groq audio").fontWeight(.semibold)
                    Text("· Estimated on this Mac").foregroundColor(.muted)
                    Spacer()
                    Button("Edit limits") {
                        hour = "\(model.data.groqLimits.hourMinutes)"; day = "\(model.data.groqLimits.dayMinutes)"; editing = true
                    }.buttonStyle(.link)
                }
                bar("Last hour", left.hour)
                bar("Last 24 hours", left.day)
            }
        }
        .sheet(isPresented: $editing) {
            Sheet(title: "Groq audio limits", close: { editing = false }) {
                Text("Match these minutes to your plan. Changes only affect Murmur’s estimates.").foregroundColor(.muted)
                TextField("Minutes per hour", text: $hour)
                TextField("Minutes per day", text: $day)
                HStack {
                    Button("Use free limits") { hour = "30"; day = "120" }
                    Button("Check your Groq limits") { openURL(model.data.active.usageURL) }
                    Spacer()
                    Button("Save limits") {
                        model.update { $0.groqLimits = GroqLimits(hourMinutes: Int(hour)!, dayMinutes: Int(day)!) }
                        editing = false
                    }.disabled((Int(hour) ?? 0) <= 0 || (Int(day) ?? 0) <= 0)
                }
            }
        }
    }
    private func bar(_ name: String, _ b: AudioBalance) -> some View {
        HStack(spacing: 14) {
            Text(name).foregroundColor(.muted).frame(width: 100, alignment: .leading)
            ProgressView(value: b.fraction)
            Text("\(b.label) of \(b.minutes) min").frame(width: 190, alignment: .trailing)
        }
    }
}

struct Sheet<Content: View>: View {
    let title: String
    let close: () -> Void
    @ViewBuilder var content: Content
    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack {
                Text(title).font(.title2.bold())
                Spacer()
                Button("Close", action: close).keyboardShortcut(.cancelAction)
            }
            content
        }.padding(24).frame(width: 480).textFieldStyle(.roundedBorder)
    }
}
