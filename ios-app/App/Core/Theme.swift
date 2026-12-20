import SwiftUI

/// iToriBridge v2.0 visual language: bright grouped surfaces, one blue accent.
enum Theme {
    static let background = Color(hex: 0xF2F3F7)
    static let surface = Color(hex: 0xFFFFFF)
    static let ink = Color(hex: 0x111827)
    static let inkSecondary = Color(hex: 0x6B7280)
    static let accent = Color(hex: 0x1F6FEB)
    static let accentSoft = Color(hex: 0xEAF2FE)
    static let accentBorder = Color(hex: 0xC9DCFB)
    static let hairline = Color(hex: 0xE5E7EB)
    static let positive = Color(hex: 0x15803D)
    static let negative = Color(hex: 0xB91C1C)
    static let deviceDark = Color(hex: 0x1F2937)
    static let corner: CGFloat = 14
}

extension Color {
    init(hex: UInt32) {
        self.init(.sRGB,
                  red: Double((hex >> 16) & 0xFF) / 255,
                  green: Double((hex >> 8) & 0xFF) / 255,
                  blue: Double(hex & 0xFF) / 255,
                  opacity: 1)
    }
}
