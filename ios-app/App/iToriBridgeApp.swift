import SwiftUI

@main
struct iToriBridgeApp: App {
    @StateObject private var auth = AuthService()

    var body: some Scene {
        WindowGroup {
            RootView()
                .environmentObject(auth)
                .tint(Theme.accent)
                .environment(\.locale, Locale(identifier: "ko_KR"))
        }
    }
}
