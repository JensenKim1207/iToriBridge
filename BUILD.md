# iToriBridge v2.1.2 — Open Source Build & Verification Guide
# iToriBridge v2.1.2 — 오픈소스 빌드 및 검증 안내

This repository contains the complete client source of **iToriBridge v2.1.2**, released under the [MIT License](LICENSE).
You can read every line, check that there is no malware, spyware, keylogger or hidden data upload, and build the programs yourself.

이 저장소에는 **iToriBridge v2.1.2** 클라이언트 전체 소스코드가 [MIT 라이선스](LICENSE)로 공개되어 있습니다.
모든 코드를 직접 읽고 악성코드·스파이웨어·키로거·숨은 데이터 전송이 없는지 확인할 수 있으며, 직접 빌드할 수도 있습니다.

## Layout / 폴더 구성

| Folder | What it is | 설명 |
| --- | --- | --- |
| `pc-client/` | Windows PC app (C# / WPF, .NET 8) → `iToriBridge.exe` | 윈도우 PC 프로그램 |
| `ios-app/` | iPhone app (SwiftUI) → `iToriBridge-v2.0.0.ipa` (optional add-on) | 아이폰 앱 (선택 기능) |
| `native-engine/Rust/` | Live-control engine (Rust, C ABI) → `tap_engine.dll` | 실시간 제어 엔진 |
| `native-engine/Vendor/` | Pinned `idevice` dependency + patch (MIT) | 엔진이 쓰는 외부 라이브러리 |
| `native-engine/hevc-preview/` | HEVC preview decoder wrapper (C) → `hevc_preview.dll` | 화면 미리보기 디코더 |

The two native DLLs are **not** shipped as binaries in this source tree; build them as shown below and place them in `pc-client/native/`.
네이티브 DLL 2개는 소스에 바이너리로 들어 있지 않습니다. 아래 방법으로 빌드해서 `pc-client/native/`에 넣으세요.

The account server is a separate hosted service and is not part of this client source. The only server address in the code is `https://itoribridge.vercel.app` (sign-in / account check).
계정 서버는 별도 서비스이며 클라이언트 소스에 포함되지 않습니다. 코드 속 서버 주소는 로그인·계정 확인용 `https://itoribridge.vercel.app` 하나뿐입니다.

## 1. Audit the code / 코드 살펴보기

```bash
# Search for network destinations / 네트워크 접속 주소 찾기
grep -rniE "https?://|TcpClient|HttpClient|URLSession|NWConnection" pc-client ios-app native-engine/Rust
# Search for process execution, file writes, clipboard or keyboard hooks
grep -rniE "Process\.Start|cmd\.exe|powershell|Clipboard|SetWindowsHookEx" pc-client
```

Things you should find / 확인할 수 있는 점:
- The sign-in token is stored locally and protected with Windows DPAPI (`pc-client/Core/TokenStore.cs`) or the iOS Keychain (`ios-app/App/Core/KeychainStore.swift`).
- Pairing records stay on your PC (`pc-client/Core/PairingStore.cs`).
- iPhone screen/control traffic goes directly between your PC and your iPhones (USB, LAN or Tailscale), not through a third-party relay.
- 로그인 토큰은 PC에서는 Windows DPAPI, 아이폰에서는 iOS 키체인으로 보호되어 기기에만 저장됩니다.
- 페어링 정보는 PC에만 저장됩니다.
- 아이폰 화면·제어 데이터는 PC와 아이폰 사이(USB, 같은 와이파이 또는 Tailscale)로 직접 오갑니다.

## 2. Build the native engine / 네이티브 엔진 빌드

Requirements: Rust 1.88 or newer (workspace needs edition 2024), and for Windows DLLs the `x86_64-pc-windows-gnu` target plus MinGW-w64.

```bash
rustup target add x86_64-pc-windows-gnu
cd native-engine/Rust
cargo build --release --locked --target x86_64-pc-windows-gnu
cp target/x86_64-pc-windows-gnu/release/device_hub_ffi.dll ../../pc-client/native/tap_engine.dll
cargo test --locked          # optional: engine unit tests
```

On Linux you can also just run `cargo build --release` (produces `libdevice_hub_ffi.so`) to confirm the engine compiles.

## 3. Build the HEVC preview decoder / HEVC 디코더 빌드

```bash
# FFmpeg 7.1.1 static libraries for Windows x64 (LGPL build)
curl -LO https://ffmpeg.org/releases/ffmpeg-7.1.1.tar.xz
tar xf ffmpeg-7.1.1.tar.xz && cd ffmpeg-7.1.1
./configure --prefix=$PWD/../install-win64 --arch=x86_64 --target-os=mingw32 \
  --cross-prefix=x86_64-w64-mingw32- --pkg-config=false --disable-everything \
  --disable-programs --disable-doc --disable-network --disable-autodetect \
  --disable-avdevice --disable-avformat --disable-avfilter --disable-swresample \
  --disable-postproc --disable-debug --disable-pthreads --enable-w32threads \
  --enable-avcodec --enable-avutil --enable-swscale --enable-decoder=hevc \
  --enable-parser=hevc --enable-static --disable-shared --disable-gpl --disable-nonfree \
  --extra-cflags='-O3 -ffunction-sections -fdata-sections'
make -j && make install && cd ..

x86_64-w64-mingw32-gcc -O3 -shared -static-libgcc -o pc-client/native/hevc_preview.dll \
  native-engine/hevc-preview/hevc_preview.c -Iinstall-win64/include \
  -Wl,--start-group install-win64/lib/libavcodec.a install-win64/lib/libswscale.a install-win64/lib/libavutil.a -Wl,--end-group \
  -Wl,--gc-sections -lbcrypt -lm
```

## 4. Build the PC app / PC 프로그램 빌드

Requirements: .NET 8 SDK (Windows, or Linux/macOS with Windows targeting enabled).

```powershell
cd pc-client
dotnet publish iToriBridge.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o out
# result: out\iToriBridge.exe
```

## 5. Build the iPhone app / 아이폰 앱 빌드

On a Mac with Xcode 27.x and [XcodeGen](https://github.com/yonaskolb/XcodeGen):

```bash
cd ios-app
xcodegen generate
xcodebuild -project iToriBridge.xcodeproj -scheme iToriBridge -configuration Release \
  -sdk iphoneos CODE_SIGNING_ALLOWED=NO build
# package Payload/iToriBridge.app into an .ipa (zip)
```

The GitHub Actions workflow in `ios-app/.github/workflows/` does the same.

## 6. Verify SHA-256 / SHA-256 확인

Check that a downloaded release file is exactly the one published on GitHub:

```powershell
# Windows
Get-FileHash .\iToriBridge-v2.1.2.exe -Algorithm SHA256
```

```bash
# macOS / Linux
shasum -a 256 iToriBridge-v2.1.2.exe
shasum -a 256 iToriBridge-v2.0.0.ipa
```

Compare the result with the `.sha256` file attached to the [GitHub Release](https://github.com/JensenKim1207/iToriBridge/releases).
Published v2.1.2 EXE SHA-256 / 공개된 v2.1.2 EXE SHA-256:

```
fd278f97b5866ed9e8c8e114c686bff7f7ad07ee42440ba931755073fd5cd46e  iToriBridge-v2.1.2.exe
```

Note: a binary you build yourself will usually have a **different** SHA-256 from the release file, because compiler versions, timestamps and paths change the bytes. This is normal. To trust your own build, review the source and compare the behaviour; to trust the download, compare its SHA-256 with the release `.sha256`.

참고: 직접 빌드한 파일은 컴파일러 버전·시간·경로 차이 때문에 릴리스 파일과 SHA-256이 **다르게** 나오는 것이 보통입니다. 직접 빌드한 파일은 소스를 검토하고 동작을 비교해서 확인하고, 내려받은 파일은 릴리스의 `.sha256` 값과 비교하세요.
