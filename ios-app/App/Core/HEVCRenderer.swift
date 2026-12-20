import AVFoundation
import CoreMedia
import UIKit

/// Hardware HEVC display: Annex-B access units (ITB3 0x01) → CMSampleBuffer → AVSampleBufferDisplayLayer.
/// Low-latency: no timestamps, every sample is marked DisplayImmediately.
final class HEVCRenderer {
    let layer = AVSampleBufferDisplayLayer()
    private(set) var videoSize: CGSize = .zero
    var needsKeyframe: (() -> Void)?

    private var vps: Data?
    private var sps: Data?
    private var pps: Data?
    private var format: CMVideoFormatDescription?

    init() {
        layer.videoGravity = .resizeAspect
        layer.backgroundColor = UIColor.black.cgColor
    }

    func reset() {
        vps = nil; sps = nil; pps = nil
        format = nil
        videoSize = .zero
        layer.sampleBufferRenderer.flush()
    }

    /// Returns true when a picture was handed to the decoder.
    @discardableResult
    func enqueue(annexB: Data) -> Bool {
        let nals = Self.splitAnnexB(annexB)
        guard !nals.isEmpty else { return false }
        var newVPS: Data?, newSPS: Data?, newPPS: Data?
        var avcc = Data()
        var isSync = false
        for nal in nals {
            guard let first = nal.first else { continue }
            let type = Int((first >> 1) & 0x3F)
            switch type {
            case 32: newVPS = nal
            case 33: newSPS = nal
            case 34: newPPS = nal
            case 35, 39, 40: continue // AUD / SEI: not needed for display
            default:
                if (16 ... 23).contains(type) { isSync = true } // BLA/IDR/CRA (IRAP)
                let n = UInt32(nal.count)
                avcc.append(contentsOf: [UInt8((n >> 24) & 0xFF), UInt8((n >> 16) & 0xFF), UInt8((n >> 8) & 0xFF), UInt8(n & 0xFF)])
                avcc.append(nal)
            }
        }

        if let v = newVPS, let s = newSPS, let p = newPPS, format == nil || v != vps || s != sps || p != pps {
            vps = v; sps = s; pps = p
            format = Self.makeFormat(v, s, p)
            if let f = format {
                let d = CMVideoFormatDescriptionGetDimensions(f)
                videoSize = CGSize(width: Int(d.width), height: Int(d.height))
            }
        }

        guard let fmt = format else {
            needsKeyframe?()
            return false
        }
        guard !avcc.isEmpty else { return false }

        let renderer = layer.sampleBufferRenderer
        if renderer.status == .failed {
            renderer.flush()
            if !isSync {
                needsKeyframe?()
                return false
            }
        }
        guard let sample = Self.makeSample(avcc, format: fmt, sync: isSync) else { return false }
        renderer.enqueue(sample)
        return true
    }

    static func splitAnnexB(_ data: Data) -> [Data] {
        let b = [UInt8](data)
        let n = b.count
        var out: [Data] = []
        var i = 0
        var start = -1
        while i + 2 < n {
            if b[i] == 0, b[i + 1] == 0, b[i + 2] == 1 {
                if start >= 0 {
                    var end = i
                    while end > start, b[end - 1] == 0 { end -= 1 }
                    if end > start { out.append(Data(b[start ..< end])) }
                }
                i += 3
                start = i
            } else {
                i += 1
            }
        }
        if start >= 0, start < n { out.append(Data(b[start ..< n])) }
        return out
    }

    private static func makeFormat(_ v: Data, _ s: Data, _ p: Data) -> CMVideoFormatDescription? {
        var out: CMFormatDescription?
        let status: OSStatus = v.withUnsafeBytes { (vb: UnsafeRawBufferPointer) -> OSStatus in
            s.withUnsafeBytes { (sb: UnsafeRawBufferPointer) -> OSStatus in
                p.withUnsafeBytes { (pb: UnsafeRawBufferPointer) -> OSStatus in
                    guard let v0 = vb.bindMemory(to: UInt8.self).baseAddress,
                          let s0 = sb.bindMemory(to: UInt8.self).baseAddress,
                          let p0 = pb.bindMemory(to: UInt8.self).baseAddress else { return -1 }
                    let pointers: [UnsafePointer<UInt8>] = [v0, s0, p0]
                    let sizes: [Int] = [vb.count, sb.count, pb.count]
                    return CMVideoFormatDescriptionCreateFromHEVCParameterSets(
                        allocator: kCFAllocatorDefault,
                        parameterSetCount: 3,
                        parameterSetPointers: pointers,
                        parameterSetSizes: sizes,
                        nalUnitHeaderLength: 4,
                        extensions: nil,
                        formatDescriptionOut: &out)
                }
            }
        }
        return status == noErr ? out : nil
    }

    private static func makeSample(_ data: Data, format: CMVideoFormatDescription, sync: Bool) -> CMSampleBuffer? {
        let length = data.count
        var block: CMBlockBuffer?
        let created = CMBlockBufferCreateWithMemoryBlock(
            allocator: kCFAllocatorDefault, memoryBlock: nil, blockLength: length,
            blockAllocator: kCFAllocatorDefault, customBlockSource: nil,
            offsetToData: 0, dataLength: length, flags: 0, blockBufferOut: &block)
        guard created == kCMBlockBufferNoErr, let block else { return nil }
        let copied: OSStatus = data.withUnsafeBytes { (raw: UnsafeRawBufferPointer) -> OSStatus in
            guard let base = raw.baseAddress else { return -1 }
            return CMBlockBufferReplaceDataBytes(with: base, blockBuffer: block, offsetIntoDestination: 0, dataLength: length)
        }
        guard copied == kCMBlockBufferNoErr else { return nil }

        var sample: CMSampleBuffer?
        var sampleSize = length
        let made = CMSampleBufferCreateReady(
            allocator: kCFAllocatorDefault, dataBuffer: block, formatDescription: format,
            sampleCount: 1, sampleTimingEntryCount: 0, sampleTimingArray: nil,
            sampleSizeEntryCount: 1, sampleSizeArray: &sampleSize, sampleBufferOut: &sample)
        guard made == noErr, let sample else { return nil }

        if let attachments = CMSampleBufferGetSampleAttachmentsArray(sample, createIfNecessary: true),
           CFArrayGetCount(attachments) > 0 {
            let dict = unsafeBitCast(CFArrayGetValueAtIndex(attachments, 0), to: CFMutableDictionary.self)
            CFDictionarySetValue(dict,
                                 Unmanaged.passUnretained(kCMSampleAttachmentKey_DisplayImmediately).toOpaque(),
                                 Unmanaged.passUnretained(kCFBooleanTrue as CFBoolean).toOpaque())
            if !sync {
                CFDictionarySetValue(dict,
                                     Unmanaged.passUnretained(kCMSampleAttachmentKey_NotSync).toOpaque(),
                                     Unmanaged.passUnretained(kCFBooleanTrue as CFBoolean).toOpaque())
            }
        }
        return sample
    }
}
