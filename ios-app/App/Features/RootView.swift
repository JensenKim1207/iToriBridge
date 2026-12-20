import SwiftUI

struct RootView: View {
    @EnvironmentObject private var auth: AuthService

    var body: some View {
        Group {
            if auth.session == nil {
                AuthView()
            } else {
                MainTabsView()
            }
        }
        .task(id: auth.session?.token) {
            if auth.session != nil {
                auth.startHeartbeat()
                await auth.refreshMe()
            }
        }
        .alert("계정이 차단되었습니다", isPresented: $auth.isBlocked) {
            Button("확인", role: .cancel) {}
        } message: {
            Text("관리자가 이 계정을 차단했습니다. 관리자에게 문의해 주세요.")
        }
    }
}

struct MainTabsView: View {
    var body: some View {
        TabView {
            ConnectView()
                .tabItem { Label("연결", systemImage: "iphone.gen3.radiowaves.left.and.right") }
            SessionView()
                .tabItem { Label("세션", systemImage: "person.crop.circle") }
            GuideView()
                .tabItem { Label("안내", systemImage: "questionmark.circle") }
        }
    }
}
