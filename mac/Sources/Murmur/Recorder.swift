import AVFoundation
import MurmurCore

/// Captures 16 kHz mono 16-bit audio in memory.
final class Recorder: NSObject, AVCaptureAudioDataOutputSampleBufferDelegate {
    private let session = AVCaptureSession()
    private let queue = DispatchQueue(label: "murmur.audio")
    private var samples: [Int16] = []
    private var peak = 0.0
    var onLevel: ((Double) -> Void)?

    static func inputs() -> [AVCaptureDevice] {
        AVCaptureDevice.DiscoverySession(deviceTypes: [.builtInMicrophone, .externalUnknown],
                                         mediaType: .audio, position: .unspecified).devices
    }

    init(input: String) throws {
        super.init()
        let chosen = input.isEmpty ? AVCaptureDevice.default(for: .audio)
            : Recorder.inputs().first { $0.localizedName == input }
        guard let device = chosen, let source = try? AVCaptureDeviceInput(device: device), session.canAddInput(source)
        else { throw UserError("Could not open the microphone. Check your input in Settings.") }
        session.addInput(source)
        let output = AVCaptureAudioDataOutput()
        output.audioSettings = [AVFormatIDKey: kAudioFormatLinearPCM, AVSampleRateKey: 16000, AVNumberOfChannelsKey: 1,
                                AVLinearPCMBitDepthKey: 16, AVLinearPCMIsFloatKey: false,
                                AVLinearPCMIsBigEndianKey: false, AVLinearPCMIsNonInterleaved: false]
        output.setSampleBufferDelegate(self, queue: queue)
        guard session.canAddOutput(output) else { throw UserError("Could not open the microphone. Check your input in Settings.") }
        session.addOutput(output)
    }

    func start() { queue.async { self.session.startRunning() } }

    func captureOutput(_ output: AVCaptureOutput, didOutput buffer: CMSampleBuffer, from connection: AVCaptureConnection) {
        guard let block = CMSampleBufferGetDataBuffer(buffer) else { return }
        var chunk = [Int16](repeating: 0, count: CMBlockBufferGetDataLength(block) / 2)
        if chunk.isEmpty { return }
        chunk.withUnsafeMutableBytes {
            _ = CMBlockBufferCopyDataBytes(block, atOffset: 0, dataLength: $0.count, destination: $0.baseAddress!)
        }
        samples += chunk
        var sum: Double = 0
        for sample in chunk { let v = Double(sample); sum += v * v }
        let rms: Double = (sum / Double(chunk.count)).squareRoot() / 32768
        peak = max(peak, rms)
        let level = min(1, (rms * 5).squareRoot())
        DispatchQueue.main.async { self.onLevel?(level) }
    }

    func stop() -> (data: Data, seconds: Double)? {
        onLevel = nil
        return queue.sync {
            session.stopRunning()
            return Wave.finish(samples, peak: peak)
        }
    }
}
