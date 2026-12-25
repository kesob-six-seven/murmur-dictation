import AppKit
import AVFoundation
import Combine
import MurmurCore

@MainActor
final class Model: ObservableObject {
    @Published var data: Profile
    @Published var section = "Dictation"
    @Published var recording = false
    @Published var holding = false
    @Published var queued = 0
    @Published var level = 0.0
    @Published var elapsed = 0
    @Published var error: String?
    @Published var notice: String?
    @Published var bound = true
    @Published var latest: Entry?
    @Published var capturing = false
    @Published var testing = false
    @Published var testLevel = 0.0

    private let vault: Vault?
    private var recorder: Recorder?
    private var tester: Recorder?
    private let capsule = Capsule()
    private var timer: Timer?
    private var started = Date()
    private var target: pid_t?
    private var uploads: [(wave: Data, seconds: Double, target: pid_t?)] = []
    private var sender: Task<Void, Never>?
    private var requestingMic = false
    var sending: Bool { sender != nil }
    var busy: Bool { recording || sending }

    init(vault: Vault?, profile: Profile? = nil) {
        self.vault = vault
        var loadError: String?
        var loaded = profile ?? Profile()
        if profile == nil, let vault {
            do { loaded = try vault.load() } catch {
                loadError = "Could not open your saved profile. Quit and allow Murmur to use its keychain item."
            }
        }
        data = loaded
        unreadable = loadError != nil
        error = loadError
    }
    private let unreadable: Bool

    func listen() {
        HotKeys.shared.onPress = { [weak self] id in MainActor.assumeIsolated { self?.pressed(id) } }
        HotKeys.shared.onRelease = { [weak self] id in MainActor.assumeIsolated { self?.released(id) } }
        bind()
    }
    func bind() { bound = HotKeys.shared.register(1, data.shortcut) }
    func suspendShortcut() { HotKeys.shared.unregister(1) }

    private func pressed(_ id: UInt32) {
        if id == 2 { cancel(); return }
        if data.key(data.active).isEmpty { section = "API keys"; AppDelegate.shared?.open(); return }
        let front = NSWorkspace.shared.frontmostApplication?.processIdentifier
        let destination = front == ProcessInfo.processInfo.processIdentifier ? nil : front
        if data.hold {
            if !recording { holding = true; start(destination) }
        } else { toggle(destination) }
    }
    private func released(_ id: UInt32) {
        if id == 1 && holding { holding = false; finish() }
    }

    func toggle(_ destination: pid_t? = nil) {
        if recording { finish() } else { start(destination) }
    }

    func start(_ destination: pid_t?) {
        if recording || testing { return }
        switch AVCaptureDevice.authorizationStatus(for: .audio) {
        case .authorized: break
        case .notDetermined:
            holding = false
            if requestingMic { return }
            requestingMic = true
            AVCaptureDevice.requestAccess(for: .audio) { _ in
                DispatchQueue.main.async { self.requestingMic = false }
            }
            return
        default:
            holding = false
            error = "Allow Murmur to use the microphone in System Settings → Privacy & Security."
            AppDelegate.shared?.open()
            return
        }
        error = nil
        target = destination
        do {
            let mic = try Recorder(input: data.microphone)
            mic.onLevel = { [weak self] value in
                MainActor.assumeIsolated {
                    self?.level = value
                    self?.capsule.meter(value)
                }
            }
            mic.start()
            recorder = mic
        } catch {
            holding = false
            self.error = error.localizedDescription
            return
        }
        recording = true
        elapsed = 0
        started = Date()
        HotKeys.shared.register(2, Combo(0, 53))
        capsule.show()
        if data.paste && destination != nil && !Paster.allowed { Paster.askForAccess() }
        Transcriber.live.prepare(data.active)
        timer = Timer.scheduledTimer(withTimeInterval: 0.5, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self else { return }
                self.elapsed = Int(Date().timeIntervalSince(self.started))
                if Double(self.elapsed) >= Wave.maxSeconds { self.finish() }
            }
        }
    }

    private func stopMic() -> (data: Data, seconds: Double)? {
        timer?.invalidate()
        capsule.hide()
        holding = false
        recording = false
        level = 0
        let result = recorder?.stop()
        recorder = nil
        return result
    }

    func finish() {
        if !recording { return }
        if let clip = stopMic() {
            uploads.append((clip.data, clip.seconds, target))
            queued = uploads.count
            if sender == nil { send() }
        }
        if sender == nil { HotKeys.shared.unregister(2) }
    }

    /// Esc cancels the active recording; if only transcribing, cancels the queue.
    func cancel() {
        if recording { _ = stopMic() }
        else { uploads.removeAll(); queued = 0; sender?.cancel() }
        if sender == nil { HotKeys.shared.unregister(2) }
    }

    private func send() {
        sender = Task {
            while !uploads.isEmpty && !Task.isCancelled {
                let clip = uploads.removeFirst()
                await deliver(clip.wave, clip.seconds, clip.target)
            }
            sender = nil
            queued = 0
            if !recording { HotKeys.shared.unregister(2) }
            // A clip finished while a cancelled upload was unwinding.
            if !uploads.isEmpty { send() }
            objectWillChange.send()
        }
    }

    private func deliver(_ wave: Data, _ seconds: Double, _ destination: pid_t?) async {
        let engine = data.active
        do {
            let text = try await Transcriber.live.transcribe(engine, key: data.key(engine), wave: wave,
                language: data.language, vocabulary: data.vocabulary) { limit in
                Task { @MainActor in self.data.limits[engine.model] = limit; self.save() }
            }
            try Task.checkCancellation()
            let output = try Writing.apply(text, mode: data.mode, corrections: data.corrections, snippets: data.snippets)
            let entry = data.record(engine, text: output, seconds: seconds, at: Date())
            save()
            if output.isEmpty { return }
            latest = data.keepHistory ? nil : entry
            toast(await Paster.deliver(output, to: data.paste ? destination : nil))
        } catch is CancellationError {
        } catch let failure as UserError { error = failure.message
        } catch let failure as URLError {
            if failure.code == .cancelled { return }
            error = failure.code == .timedOut ? "The provider timed out. Try a shorter dictation."
                : "Couldn’t reach \(engine.provider). Check your connection."
        } catch { self.error = "Transcription failed. Check your API key and try again." }
    }

    @discardableResult
    func save() -> Bool {
        guard let vault else { return true }
        // Never overwrite a profile that could not be read.
        if unreadable { return false }
        do { try vault.save(data); return true }
        catch { toast("Could not save locally. Check access to your Murmur folder."); return false }
    }
    func update(_ change: (inout Profile) -> Void) { change(&data); save() }

    func toast(_ message: String) {
        notice = message
        DispatchQueue.main.asyncAfter(deadline: .now() + 4) { if self.notice == message { self.notice = nil } }
    }

    func startTest() {
        if recording || testing { return }
        AVCaptureDevice.requestAccess(for: .audio) { granted in
            DispatchQueue.main.async {
                guard granted, let mic = try? Recorder(input: self.data.microphone) else {
                    self.toast("Could not open the microphone."); return
                }
                mic.onLevel = { value in MainActor.assumeIsolated { self.testLevel = value } }
                mic.start()
                self.tester = mic
                self.testing = true
                DispatchQueue.main.asyncAfter(deadline: .now() + 20) { if self.tester === mic { self.stopTest() } }
            }
        }
    }
    func stopTest() {
        _ = tester?.stop()
        tester = nil
        testing = false
        testLevel = 0
    }
}
