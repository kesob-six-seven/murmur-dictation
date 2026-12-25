import AppKit
import ApplicationServices
import Carbon.HIToolbox
import MurmurCore

/// Carbon hot keys report press and release and need no Accessibility access.
final class HotKeys {
    static let shared = HotKeys()
    private var refs: [UInt32: EventHotKeyRef] = [:]
    var onPress: ((UInt32) -> Void)?
    var onRelease: ((UInt32) -> Void)?

    private init() {
        var types = [EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed)),
                     EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyReleased))]
        InstallEventHandler(GetApplicationEventTarget(), { _, event, _ in
            var id = EventHotKeyID()
            GetEventParameter(event, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID), nil,
                              MemoryLayout<EventHotKeyID>.size, nil, &id)
            if GetEventKind(event) == UInt32(kEventHotKeyPressed) { HotKeys.shared.onPress?(id.id) }
            else { HotKeys.shared.onRelease?(id.id) }
            return noErr
        }, 2, &types, nil, nil)
    }

    @discardableResult
    func register(_ id: UInt32, _ combo: Combo) -> Bool {
        unregister(id)
        var ref: EventHotKeyRef?
        let status = RegisterEventHotKey(combo.key, combo.modifiers, EventHotKeyID(signature: 0x4D52_4D52, id: id),
                                         GetApplicationEventTarget(), 0, &ref)
        if status == noErr, let ref { refs[id] = ref; return true }
        return false
    }
    func unregister(_ id: UInt32) {
        if let ref = refs.removeValue(forKey: id) { UnregisterEventHotKey(ref) }
    }
}

enum Paster {
    static var allowed: Bool { AXIsProcessTrusted() }
    static func askForAccess() {
        _ = AXIsProcessTrustedWithOptions([kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: true] as CFDictionary)
    }
    static func copy(_ text: String) {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(text, forType: .string)
    }
    /// Copies, then sends Command V only if the original app is still in front.
    @MainActor static func deliver(_ text: String, to target: pid_t?) async -> String {
        copy(text)
        guard let target else { return "Copied to clipboard" }
        let sequence = NSPasteboard.general.changeCount
        let modifiers: CGEventFlags = [.maskCommand, .maskAlternate, .maskControl, .maskShift]
        for _ in 0..<30 {
            if CGEventSource.flagsState(.combinedSessionState).intersection(modifiers).isEmpty { break }
            try? await Task.sleep(nanoseconds: 30_000_000)
        }
        if sequence != NSPasteboard.general.changeCount { return "Clipboard changed. Copy the text from Dictation." }
        guard allowed, NSWorkspace.shared.frontmostApplication?.processIdentifier == target,
              CGEventSource.flagsState(.combinedSessionState).intersection(modifiers).isEmpty
        else { return "Copied • Press ⌘ V to paste" }
        let source = CGEventSource(stateID: .hidSystemState)
        for down in [true, false] {
            let event = CGEvent(keyboardEventSource: source, virtualKey: CGKeyCode(kVK_ANSI_V), keyDown: down)
            event?.flags = .maskCommand
            event?.post(tap: .cghidEventTap)
        }
        return "Paste sent • Text copied"
    }
}

/// Click-through waveform at the bottom of the screen while recording.
final class Capsule {
    private let bars = BarsView(frame: NSRect(x: 0, y: 0, width: 100, height: 40))
    private lazy var panel: NSPanel = {
        let p = NSPanel(contentRect: bars.frame, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        p.level = .statusBar
        p.isOpaque = false
        p.backgroundColor = .clear
        p.ignoresMouseEvents = true
        p.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary]
        p.contentView = bars
        return p
    }()
    func show() {
        bars.samples = Array(repeating: 0, count: 9)
        let area = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame
        panel.setFrameOrigin(NSPoint(x: area.midX - 50, y: area.minY + 16))
        panel.orderFrontRegardless()
    }
    func meter(_ level: Double) { bars.samples.removeFirst(); bars.samples.append(level) }
    func hide() { panel.orderOut(nil) }

    final class BarsView: NSView {
        var samples = Array(repeating: 0.0, count: 9) { didSet { needsDisplay = true } }
        override func draw(_ dirtyRect: NSRect) {
            NSColor(white: 0.075, alpha: 0.98).setFill()
            let shape = NSBezierPath(roundedRect: bounds.insetBy(dx: 0.5, dy: 0.5), xRadius: 19.5, yRadius: 19.5)
            shape.fill()
            NSColor(white: 0.29, alpha: 1).setStroke()
            shape.stroke()
            NSColor(red: 1, green: 0.39, blue: 0.42, alpha: 1).setFill()
            NSBezierPath(ovalIn: NSRect(x: 14, y: 16, width: 8, height: 8)).fill()
            NSColor(white: 0.96, alpha: 1).setFill()
            let weights = [0.18, 0.45, 0.75, 0.54, 1, 0.68, 0.86, 0.41, 0.22]
            for (i, sample) in samples.enumerated() {
                let h = (2 + weights[i] * (2 + 11 * sample)) * (40.0 / 24)
                NSBezierPath(roundedRect: NSRect(x: 59 + Double(i - 4) * 6 - 1.5, y: 20 - h / 2, width: 3.3, height: h),
                             xRadius: 1.6, yRadius: 1.6).fill()
            }
        }
    }
}
