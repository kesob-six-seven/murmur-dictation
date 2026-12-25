import Foundation

public enum Wave {
    public static let maxSeconds = 12.0 * 60
    static let bytesPerSecond = 32000

    /// Drops taps and silence, trims quiet edges (keeping 200 ms) and adds the WAV header.
    public static func finish(_ input: [Int16], peak: Double) -> (data: Data, seconds: Double)? {
        if Double(input.count * 2) < 0.35 * Double(bytesPerSecond) || peak < 0.001 { return nil }
        var first = 0, last = input.count
        while first < last && abs(Int(input[first])) <= 16 { first += 1 }
        while last > first && abs(Int(input[last - 1])) <= 16 { last -= 1 }
        var samples = input[...]
        if last > first { samples = input[max(0, first - 3200)..<min(input.count, last + 3200)] }
        let length = samples.count * 2
        var d = Data()
        func u32(_ v: Int) { withUnsafeBytes(of: UInt32(v).littleEndian) { d.append(contentsOf: $0) } }
        func u16(_ v: Int) { withUnsafeBytes(of: UInt16(v).littleEndian) { d.append(contentsOf: $0) } }
        d.append(Data("RIFF".utf8)); u32(36 + length); d.append(Data("WAVEfmt ".utf8)); u32(16)
        u16(1); u16(1); u32(16000); u32(bytesPerSecond); u16(2); u16(16)
        d.append(Data("data".utf8)); u32(length)
        for s in samples { u16(Int(UInt16(bitPattern: s))) }
        return (d, Double(length) / Double(bytesPerSecond))
    }
}
