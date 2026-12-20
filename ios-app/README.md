# iToriBridge iOS app (open source)

Main-phone app. Signs in to https://itoribridge.vercel.app, lists PCs and paired sub-iPhones from `GET /api/bridges`, and opens a sub-iPhone with one tap over ITB3 (TCP `bridge.host:49152`, see ITB3_SPEC.md).

* No pairing on the main phone (done in the PC program). No Rust/DeviceHub engine on iOS anymore.
* `App/Core/ITB3Client.swift` - NWConnection client (handshake, frames 0x01-0x04 / 0x10-0x14, 10 s ping)
* `App/Core/HEVCRenderer.swift` - Annex-B HEVC -> CMSampleBuffer -> AVSampleBufferDisplayLayer
* `App/Features/ITB3RemoteView.swift` - edge-to-edge view, 36 pt floating menu, Korean control sheet

Build: push to `main` (or run the workflow). Artifact `iToriBridge-v2.0.0` contains `iToriBridge-v2.0.0.ipa`.

Author: Jensen Kim
