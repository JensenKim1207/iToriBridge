import SwiftUI

struct AuthView: View {
    @EnvironmentObject private var auth: AuthService
    @State private var isSignUp = false
    @State private var email = ""
    @State private var password = ""
    @State private var busy = false
    @State private var error: String?

    var body: some View {
        ScrollView {
            VStack(spacing: 22) {
                VStack(spacing: 10) {
                    Image("LaunchMark")
                        .resizable()
                        .frame(width: 72, height: 72)
                        .clipShape(RoundedRectangle(cornerRadius: 16, style: .continuous))
                    Text("iToriBridge").font(.title2.weight(.bold)).foregroundStyle(Theme.ink)
                    Text("PC와 같은 계정으로 로그인하면\nPC에 연결된 서브폰을 바로 볼 수 있습니다.")
                        .font(.subheadline)
                        .foregroundStyle(Theme.inkSecondary)
                        .multilineTextAlignment(.center)
                }
                .padding(.top, 56)

                Picker("", selection: $isSignUp) {
                    Text("로그인").tag(false)
                    Text("가입").tag(true)
                }
                .pickerStyle(.segmented)

                VStack(spacing: 0) {
                    TextField("이메일", text: $email)
                        .keyboardType(.emailAddress)
                        .textContentType(.username)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()
                        .padding(14)
                    Divider()
                    SecureField("비밀번호 (8자 이상)", text: $password)
                        .textContentType(isSignUp ? .newPassword : .password)
                        .padding(14)
                }
                .background(RoundedRectangle(cornerRadius: Theme.corner, style: .continuous).fill(Theme.surface))

                if let error {
                    Text(error)
                        .font(.footnote)
                        .foregroundStyle(Theme.negative)
                        .frame(maxWidth: .infinity, alignment: .leading)
                }

                Button {
                    Task { await submit() }
                } label: {
                    HStack {
                        if busy { ProgressView().tint(.white) }
                        Text(isSignUp ? "가입하고 시작하기" : "로그인").font(.headline)
                    }
                    .frame(maxWidth: .infinity, minHeight: 48)
                }
                .buttonStyle(.borderedProminent)
                .clipShape(RoundedRectangle(cornerRadius: Theme.corner, style: .continuous))
                .disabled(busy || email.isEmpty || password.isEmpty)
            }
            .padding(.horizontal, 22)
        }
        .background(Theme.background.ignoresSafeArea())
    }

    private func submit() async {
        busy = true
        error = nil
        let failure = isSignUp
            ? await auth.signUp(email: email, password: password)
            : await auth.signIn(email: email, password: password)
        busy = false
        if let failure { error = failure.message } else { password = "" }
    }
}
