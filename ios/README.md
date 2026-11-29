# DealMe iOS

SwiftUI home-lab control app — see `docs/IOS_APP.md` for the full plan and the server API.

Tabs: **Home** (Pi-hole toggle, storage bars, system, alerts) · **Apps** (TrueNAS app start/stop) · **Deals** · **Settings**.

## Build & install on your iPhone (free Apple ID)

1. On a Mac with Xcode 16+: `brew install xcodegen`
2. `cd ios && xcodegen generate && open DealMe.xcodeproj`
3. Xcode → target **DealMe** → *Signing & Capabilities* → pick your Personal Team, and change the bundle id
   to something unique (e.g. `com.<yourname>.dealme`).
4. Plug in the iPhone, select it as the run destination, press ▶. First time: on the phone go to
   Settings → General → VPN & Device Management → trust your developer certificate.
5. In the app: server `http://<truenas-tailscale-name>:5001`, key = `DEALME_API_KEY` → Test → Save.

App icon source: `design/AppIcon.svg` (edit, then re-export a 1024×1024 opaque PNG to `AppIcon.appiconset/AppIcon.png`).

Free-account builds expire after 7 days — just press ▶ again from Xcode.

CI (`.github/workflows/ios.yml`) generates the project and compiles it for the simulator on every change under `ios/`.
