import AppKit
import MurmurCore
import SwiftUI

struct EntryRow: View {
    @ObservedObject var model: Model
    let entry: Entry
    @State private var reading = false
    @State private var deleting = false
    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack(alignment: .top) {
                VStack(alignment: .leading, spacing: 6) {
                    Text(entry.text).lineLimit(3).onTapGesture { reading = true }
                    let mode = entry.mode.map { "  ·  \($0.rawValue)" } ?? ""
                    Text("\(entry.at.formatted(date: .abbreviated, time: .shortened))  ·  \(entry.provider)\(mode)  ·  \(entry.words) words  ·  \(timeLabel(entry.seconds))")
                        .font(.system(size: 12)).foregroundColor(.muted)
                }
                Spacer()
                Button { Paster.copy(entry.text); model.toast("Copied to clipboard") } label: { Image(systemName: "doc.on.doc") }
                    .help("Copy transcript")
                Button { deleting = true } label: { Image(systemName: "trash") }.help("Delete transcript")
            }.buttonStyle(.borderless)
            Divider()
        }
        .sheet(isPresented: $reading) {
            Sheet(title: "Dictation", close: { reading = false }) {
                ScrollView { Text(entry.text).textSelection(.enabled).frame(maxWidth: .infinity, alignment: .leading) }
                    .frame(maxHeight: 320)
                Button("Copy text") { Paster.copy(entry.text); reading = false }
            }
        }
        .confirmationDialog("Delete this dictation? Usage totals will stay the same.", isPresented: $deleting) {
            Button("Delete", role: .destructive) {
                if model.latest == entry { model.latest = nil }
                model.update { $0.history.removeAll { $0.id == entry.id } }
            }
        }
    }
}

struct HistoryPage: View {
    @ObservedObject var model: Model
    @State private var search = ""
    @State private var clearing = false
    var body: some View {
        if model.data.history.isEmpty {
            Text(model.data.keepHistory ? "Your dictations will appear here." : "History is turned off.").foregroundColor(.muted)
        } else {
            TextField("Search transcripts", text: $search).textFieldStyle(.roundedBorder).frame(width: 260)
            let found = model.data.history.filter { search.isEmpty || $0.text.localizedCaseInsensitiveContains(search) }
            if found.isEmpty { Text("No matches").foregroundColor(.muted) }
            ForEach(found) { EntryRow(model: model, entry: $0) }
            Button("Clear history", role: .destructive) { clearing = true }
                .confirmationDialog("Remove all saved dictations on this Mac? Usage totals will stay the same.", isPresented: $clearing) {
                    Button("Clear history", role: .destructive) { model.update { $0.history = [] } }
                }
        }
    }
}

struct PhrasePage: View {
    @ObservedObject var model: Model
    let snippet: Bool
    @State private var editing = false
    @State private var original: Phrase?
    @State private var spoken = ""
    @State private var written = ""
    @State private var problem = ""
    @State private var hints = false
    @State private var hintText = ""
    @State private var trying = false
    @State private var sample = ""
    @State private var removing: Phrase?

    private var list: WritableKeyPath<Profile, [Phrase]> { snippet ? \.snippets : \.corrections }

    var body: some View {
        Text(snippet ? "Say a short phrase to insert a longer piece of text."
                     : "Replace common transcription mistakes with your preferred spelling.").foregroundColor(.muted)
        HStack {
            Button(snippet ? "Add snippet" : "Add correction") { edit(nil) }.buttonStyle(.borderedProminent)
            if !snippet { Button("Spelling hints") { hintText = model.data.vocabulary; hints = true } }
            if !model.data[keyPath: list].isEmpty { Button("Try a phrase") { sample = ""; trying = true } }
        }
        .sheet(isPresented: $editing) { editor }
        if model.data[keyPath: list].isEmpty {
            Card { Text(snippet ? "Example:  “My sign-off”  →  Best regards, Alex" : "Example:  “open eye”  →  OpenAI") }
        }
        ForEach(model.data[keyPath: list].sorted { $0.spoken.localizedCaseInsensitiveCompare($1.spoken) == .orderedAscending }) { p in
            VStack(spacing: 8) {
                HStack {
                    VStack(alignment: .leading, spacing: 4) {
                        Text(p.spoken).fontWeight(.semibold)
                        Text(p.written).foregroundColor(.muted).lineLimit(3)
                    }
                    Spacer()
                    Button { edit(p) } label: { Image(systemName: "pencil") }.help("Edit \(p.spoken)")
                    Button { removing = p } label: { Image(systemName: "trash") }.help("Delete \(p.spoken)")
                }.buttonStyle(.borderless)
                Divider()
            }
        }
        Text(snippet ? "Murmur expands snippets locally. Say the trigger by itself to insert the exact saved text."
                     : "Corrections happen locally. Use spelling hints to help your provider recognize names and terms.")
            .font(.system(size: 12)).foregroundColor(.muted)
            .confirmationDialog("“\(removing?.spoken ?? "")” will no longer be replaced.",
                                isPresented: Binding(get: { removing != nil }, set: { if !$0 { removing = nil } })) {
                Button("Delete", role: .destructive) {
                    if let r = removing { model.update { $0[keyPath: list].removeAll { $0.id == r.id } } }
                }
            }
            .sheet(isPresented: $hints) {
                Sheet(title: "Spelling hints", close: { hints = false }) {
                    Text("Enter names and terms, one per line. These hints are sent with every recording to your transcription provider.")
                        .foregroundColor(.muted)
                    TextEditor(text: $hintText).frame(height: 200)
                    HStack {
                        Text("\(hintText.count) / 500 characters").foregroundColor(.muted)
                        Spacer()
                        Button("Save hints") {
                            model.update { $0.vocabulary = hintText.trimmingCharacters(in: .whitespacesAndNewlines) }
                            hints = false
                        }.disabled(hintText.count > 500)
                    }
                }
            }
        Color.clear.frame(height: 0).sheet(isPresented: $trying) {
            Sheet(title: "Try a phrase", close: { trying = false }) {
                TextField("Sample dictation", text: $sample)
                Text("Result · \(model.data.mode.rawValue)").fontWeight(.semibold)
                Text(preview).textSelection(.enabled)
                Text("Local preview only. Nothing is sent, saved or pasted.").foregroundColor(.muted)
            }
        }
    }

    private var preview: String {
        if sample.trimmingCharacters(in: .whitespaces).isEmpty { return "Type a phrase to see the result." }
        do {
            return try Writing.apply(sample, mode: model.data.mode, corrections: model.data.corrections, snippets: model.data.snippets)
        } catch { return error.localizedDescription }
    }
    private func edit(_ p: Phrase?) {
        original = p; spoken = p?.spoken ?? ""; written = p?.written ?? ""; problem = ""; editing = true
    }
    private var editor: some View {
        Sheet(title: (original == nil ? "Add " : "Edit ") + (snippet ? "snippet" : "correction"), close: { editing = false }) {
            Text(snippet ? "Spoken trigger" : "Heard as")
            TextField("", text: $spoken)
            Text(snippet ? "Insert this text" : "Write as")
            if snippet { TextEditor(text: $written).frame(height: 120) } else { TextField("", text: $written) }
            Text("Matches whole phrases, ignoring capitalization.").foregroundColor(.muted)
            if !problem.isEmpty { Text(problem).foregroundColor(.bad) }
            Button("Save") { save() }.keyboardShortcut(.defaultAction)
        }
    }
    private func save() {
        let key = Writing.normalize(spoken)
        let value = written.trimmingCharacters(in: .whitespacesAndNewlines)
        if key.isEmpty || value.isEmpty { problem = "Enter both the spoken phrase and the replacement."; return }
        if key.count > 90 || value.count > (snippet ? 3000 : 180) { problem = "That text is too long."; return }
        if (model.data.corrections + model.data.snippets).contains(where: { $0.id != original?.id && $0.spoken.lowercased() == key.lowercased() }) {
            problem = "That phrase already exists in Dictionary or Snippets."; return
        }
        model.update {
            if let o = original, let i = $0[keyPath: list].firstIndex(where: { $0.id == o.id }) {
                $0[keyPath: list][i].spoken = key; $0[keyPath: list][i].written = value
            } else { $0[keyPath: list].append(Phrase(key, value)) }
        }
        editing = false
    }
}

struct EnginePicker: View {
    @ObservedObject var model: Model
    var body: some View {
        Picker("Model", selection: Binding(get: { model.data.model }, set: { v in model.update { $0.model = v } })) {
            ForEach(Engine.all) { Text("\($0.provider) · \($0.label)").tag($0.model) }
        }.frame(width: 360).disabled(model.busy)
    }
}

struct UsagePage: View {
    @ObservedObject var model: Model
    @State private var budgeting = false
    @State private var minutes = ""
    var body: some View {
        let e = model.data.active
        EnginePicker(model: model)
        Card {
            HStack {
                Text(e.groq ? "Daily requests left" : "Requests left in this window").foregroundColor(.muted)
                Spacer()
                Button("Provider dashboard ↗") { openURL(e.usageURL) }.buttonStyle(.link)
            }
            let limit = model.data.limits[e.model]
            let current = limit?.current(Date()) == true
            Text(current ? "\(limit!.left!)" : "—").font(.system(size: 35, weight: .semibold))
            Text(current ? "Checked \(limit!.seen.formatted(date: .omitted, time: .standard))"
                 : "Dictate with a saved key to see the provider’s remaining requests.").foregroundColor(.muted)
        }
        let month = model.data.month(Date(), e.provider)
        let budget = model.data.monthlyMinutes[e.provider] ?? 0
        Card {
            HStack {
                Text("\(Date().formatted(.dateTime.month(.wide).year()))  ·  \(e.provider)").font(.headline)
                Spacer()
                Button(budget > 0 ? "Edit budget" : "Set a budget") { minutes = budget > 0 ? "\(budget)" : ""; budgeting = true }
            }
            HStack(spacing: 40) {
                stat("Audio sent", timeLabel(month.seconds))
                stat("Words", "\(month.words)")
                stat("Successful requests", "\(month.requests)")
            }
            if budget > 0 {
                Text("\(timeLabel(max(0, Double(budget * 60) - month.seconds))) left of \(budget) min").foregroundColor(.accent)
                ProgressView(value: min(1, month.seconds / Double(budget * 60)))
            }
            Text("This Mac only. The optional budget won’t stop recording or change your provider’s plan.").foregroundColor(.muted)
        }
        .sheet(isPresented: $budgeting) {
            Sheet(title: "Monthly minutes", close: { budgeting = false }) {
                TextField("Minutes", text: $minutes)
                HStack {
                    Button("Remove") { model.update { $0.monthlyMinutes[e.provider] = nil }; budgeting = false }
                    Spacer()
                    Button("Save budget") { model.update { $0.monthlyMinutes[e.provider] = Int(minutes) }; budgeting = false }
                        .disabled(!(1...99999).contains(Int(minutes) ?? 0))
                }
            }
        }
    }
    private func stat(_ name: String, _ value: String) -> some View {
        VStack(alignment: .leading) { Text(name).foregroundColor(.muted); Text(value).font(.system(size: 21, weight: .semibold)) }
    }
}

struct KeysPage: View {
    @ObservedObject var model: Model
    var body: some View {
        Text("Murmur sends each recording directly to the selected provider for transcription. Your provider may charge for usage.")
            .foregroundColor(.muted)
        EnginePicker(model: model)
        KeyCard(model: model, engine: Engine.all[0])
        KeyCard(model: model, engine: Engine.all[2])
        Label("Keys are encrypted on this Mac.", systemImage: "lock").foregroundColor(.muted)
    }
}

struct KeyCard: View {
    @ObservedObject var model: Model
    let engine: Engine
    @State private var key = ""
    @State private var status = ""
    var body: some View {
        let saved = model.data.key(engine)
        Card {
            HStack {
                Text(engine.provider).font(.headline)
                Text(saved.isEmpty ? "No key saved" : "Key saved").foregroundColor(saved.isEmpty ? .muted : .good)
                Spacer()
                Button("Get an API key ↗") { openURL(engine.keysURL) }.buttonStyle(.link)
                if !saved.isEmpty { Button("Remove", role: .destructive) { model.update { $0.setKey(engine, "") }; status = "" } }
            }
            SecureField(saved.isEmpty ? "Paste your \(engine.provider) API key" : "Leave blank to keep the saved key", text: $key)
                .textFieldStyle(.roundedBorder)
            HStack {
                Button("Test key") { test(value(saved)) }
                Button("Save and use") {
                    let v = value(saved)
                    do {
                        try Transcriber.validate(engine, v)
                        model.update {
                            $0.setKey(engine, v)
                            if $0.active.provider != engine.provider { $0.model = engine.model }
                        }
                        key = ""; status = "Saved"
                    } catch { status = error.localizedDescription }
                }.buttonStyle(.borderedProminent)
                Text(status).foregroundColor(.muted)
            }
        }
    }
    private func value(_ saved: String) -> String {
        let typed = key.trimmingCharacters(in: .whitespacesAndNewlines)
        return typed.isEmpty ? saved : typed
    }
    private func test(_ v: String) {
        status = "Checking model access…"
        let e = model.data.active.provider == engine.provider ? model.data.active : engine
        Task {
            do { try await Transcriber.live.verify(e, key: v); status = "Connected to \(e.label)." }
            catch let failure as UserError { status = failure.message }
            catch { status = "Connection failed. Check your network or try again." }
        }
    }
}

struct SettingsPage: View {
    @ObservedObject var model: Model
    @State private var monitor: Any?
    @State private var shortcutProblem = ""
    @State private var turningOff = false
    var body: some View {
        Card {
            Text("Recording").font(.headline)
            HStack {
                Text("Global shortcut")
                Spacer()
                Button(model.capturing ? "Press your shortcut… (Esc cancels)" : model.data.shortcut.label) {
                    model.capturing ? stopCapture() : capture()
                }
                Menu("Presets") {
                    ForEach(Combo.presets, id: \.self) { combo in Button(combo.label) { use(combo) } }
                }.frame(width: 100)
                Button("Use default") { use(Combo.presets[0]) }
            }.disabled(model.busy)
            if !shortcutProblem.isEmpty || !model.bound {
                Text(shortcutProblem.isEmpty ? "Shortcut in use. Choose another." : shortcutProblem).foregroundColor(.bad)
            }
            toggle("Hold to talk", "Release the key or mic button to finish.", \.hold)
            InputPicker(model: model)
            HStack {
                Button(model.testing ? "Stop test" : "Test microphone") { model.testing ? model.stopTest() : model.startTest() }
                if model.testing { ProgressView(value: model.testLevel) }
            }
            LanguagePicker(model: model)
        }
        Card {
            Text("Text and privacy").font(.headline)
            toggle("Auto-paste", "Paste into the original app if it’s still in front. Needs Accessibility access.", \.paste)
            if model.data.paste && !Paster.allowed {
                Button("Allow Accessibility access") { Paster.askForAccess() }
            }
            Picker("Writing style", selection: Binding(get: { model.data.mode }, set: { v in model.update { $0.mode = v } })) {
                ForEach(WritingMode.allCases) { Text($0.rawValue).tag($0) }
            }.pickerStyle(.segmented)
            Text(model.data.mode.detail).foregroundColor(.muted)
            row("Save history", "Keep the last 100 transcripts encrypted on this Mac.", Binding(
                get: { model.data.keepHistory },
                set: { on in
                    if !on && !model.data.history.isEmpty { turningOff = true }
                    else { model.latest = nil; model.update { $0.keepHistory = on; $0.history = [] } }
                }))
            .confirmationDialog("Turn off history? This also deletes saved dictations on this Mac.", isPresented: $turningOff) {
                Button("Turn off and delete", role: .destructive) { model.update { $0.keepHistory = false; $0.history = [] } }
            }
        }
        Card {
            Text("Mac").font(.headline)
            toggle("Keep in menu bar", "Closing the window keeps the shortcut active.", \.menuBar)
            Button("Microphone settings ↗") { openURL("x-apple.systempreferences:com.apple.preference.security?Privacy_Microphone") }
        }
        .onDisappear { stopCapture(); model.stopTest() }
        Text("Murmur · \(Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "0.4.7") · macOS")
            .font(.system(size: 12)).foregroundColor(.muted).frame(maxWidth: .infinity)
    }

    private func toggle(_ title: String, _ detail: String, _ path: WritableKeyPath<Profile, Bool>) -> some View {
        row(title, detail, Binding(get: { model.data[keyPath: path] }, set: { v in model.update { $0[keyPath: path] = v } }))
    }
    private func row(_ title: String, _ detail: String, _ value: Binding<Bool>) -> some View {
        HStack {
            VStack(alignment: .leading, spacing: 3) { Text(title); Text(detail).font(.system(size: 12)).foregroundColor(.muted) }
            Spacer()
            Toggle(title, isOn: value).labelsHidden().toggleStyle(.switch)
        }
    }

    private func capture() {
        shortcutProblem = ""
        model.capturing = true
        model.suspendShortcut()
        monitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { event in
            if event.isARepeat { return nil }
            if event.keyCode == 53 { stopCapture(); return nil }
            var m: UInt32 = 0
            if event.modifierFlags.contains(.command) { m |= Combo.command }
            if event.modifierFlags.contains(.shift) { m |= Combo.shift }
            if event.modifierFlags.contains(.option) { m |= Combo.option }
            if event.modifierFlags.contains(.control) { m |= Combo.control }
            stopCapture()
            use(Combo(m, UInt32(event.keyCode)))
            return nil
        }
    }
    private func stopCapture() {
        guard let m = monitor else { return }
        NSEvent.removeMonitor(m)
        monitor = nil
        model.capturing = false
        model.bind()
    }
    private func use(_ combo: Combo) {
        stopCapture()
        if let problem = combo.problem { shortcutProblem = problem; return }
        // A conflict leaves the old shortcut in place.
        if HotKeys.shared.register(1, combo) {
            shortcutProblem = ""
            model.update { $0.shortcut = combo }
            model.bound = true
        } else {
            shortcutProblem = "That shortcut is in use. Choose another."
            model.bind()
        }
    }
}
