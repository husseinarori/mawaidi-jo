# MAWAIDI — iOS TECHNICAL AUDIT REPORT

**Date:** 2026-12-12  
**Repository Root:** `C:\Users\haror\OneDrive\Desktop\Mawaidi` (`main` branch, `origin: https://github.com/husseinarori/mawaidi-jo.git`)  
**Flutter App Directory:** `C:\Users\haror\OneDrive\Desktop\Mawaidi\mawaidi_mobile_app`  
**Host OS:** Windows (no local macOS / Xcode installation)  
**Target Test Device:** iPhone 15 Pro Max (Personal Team free sideloading via unsigned IPA)

---

## 1. Project Structure

- **Backend & Web Portals:** `MawaidiClinics.Api/` (.NET 8 Web API, Entity Framework Core, static portals in `wwwroot/`)
- **Flutter Mobile Client:** `mawaidi_mobile_app/`
  - Application entry point: `lib/main.dart` -> `MawaidiJordanApp` (`lib/app.dart`)
  - Localization & Theme: RTL Arabic (`ar`) + LTR English (`en`), brand palette `MwdColors` (`#0C6B63` primary teal, `#14B8A6` turquoise, `#083335` hero dark teal), Material 3
  - State Management & API: `AppState` (`ChangeNotifier`), `MawaidiRepository`, `ApiClient`, `ApiConfig`
  - Storage & Notifications: `SessionService` (`FlutterSecureStorage` + `SharedPreferences`), `LocalNotificationService` (`FlutterLocalNotificationsPlugin`)
  - External Intents & Sharing: `ExternalActions` (`url_launcher`, `share_plus`)
  - Existing native folders before audit: `android/` and `web/` only (`ios/` was **not present**)
- **Assets & Fonts:** `pubspec.yaml` uses `uses-material-design: true` with MaterialIcons (`MaterialIcons-Regular.otf`) and `cupertino_icons`; no custom asset folders (`assets/`, `fonts/`) are declared.

---

## 2. Flutter & Dart Versions

- **Flutter SDK:** `3.24.5` (`channel: stable`, revision `dec2ee5c1f`)
- **Dart SDK:** `3.5.4` (`pubspec.yaml` constraint: `sdk: ^3.5.4`)
- **Target API Endpoint Currently Configured:** `http://178.104.126.99:3951/api/v1` (via `ApiConfig.defaultBaseUrl` and `--dart-define=API_BASE_URL` override support)

---

## 3. Dependency Compatibility Audit (iOS Readiness)

| Package (`pubspec.yaml`) | Resolved Darwin Pod / Version | Min iOS Target | Privacy Manifest (`PrivacyInfo.xcprivacy`) | Status & Required iOS Notes |
|---|---|---|---|---|
| `flutter_localizations` (SDK) | Built-in | iOS 12.0+ | Built-in | Supports `ar` (RTL) and `en` (LTR) via `GlobalCupertinoLocalizations`. |
| `cupertino_icons: ^1.0.8` | Asset font | Any | N/A | Fully compatible; bundled in Flutter assets. |
| `http: ^1.6.0` | Dart `dart:io` / Foundation | Any | N/A | Compatible with iOS; subject to **App Transport Security (ATS)** when calling plain `http://`. |
| `shared_preferences: ^2.5.3` | `shared_preferences_foundation: 2.5.4` | iOS `12.0` (`Swift 5.0`) | Included (`shared_preferences_foundation_privacy`) | Works out-of-the-box using `NSUserDefaults`. |
| `flutter_secure_storage: ^10.3.4` | `flutter_secure_storage_darwin: 0.3.2` | iOS `12.0` (`Swift 5.0`) | Included (`flutter_secure_storage`) | Uses iOS Keychain. Needs explicit `IOSOptions(accessibility: KeychainAccessibility.first_unlock_this_device, synchronizable: false)` to prevent iCloud Keychain sync of JWT/PII. |
| `flutter_local_notifications: ^19.5.0` | `flutter_local_notifications` | iOS `11.0` | Included (`flutter_local_notifications_privacy`) | Requires `UNUserNotificationCenter.current().delegate = self` in `AppDelegate.swift` for foreground notifications on iOS 10+, plus explicit `DarwinNotificationDetails` banner/alert/sound flags. |
| `url_launcher: ^6.3.1` | `url_launcher_ios: 6.3.3` | iOS `12.0` (`Swift 5.0`) | Included (`url_launcher_ios_privacy`) | Launches `https://www.google.com/maps/...` and `tel:...`. Add `tel`, `comgooglemaps`, `maps` to `LSApplicationQueriesSchemes` in `Info.plist`. Note: `geo:` scheme is not supported natively by Apple Maps (already handled because `ExternalActions.buildGoogleMapsUri` generates `https://www.google.com/maps/...` URLs). |
| `share_plus: ^12.0.2` | `share_plus: 12.0.2` | iOS `12.0` (`LinkPresentation`) | Included (`share_plus_privacy`) | Works on iPhone; supplying `sharePositionOrigin` in `ShareParams` prevents popover assertion if ever opened on iPad (`TARGETED_DEVICE_FAMILY`). |
| `path_provider_foundation` (transitive) | `2.4.1` | iOS `12.0` (`Swift 5.0`) | Included (`path_provider_foundation_privacy`) | Fully iOS compatible. |

- **Unused Services Verified Absent:** No Firebase (`firebase_core`, `firebase_messaging`, `GoogleService-Info.plist`), no `geolocator`/`location`, no camera/microphone/photo-picker packages exist. Therefore, invasive `NSCameraUsageDescription` or `NSLocationWhenInUseUsageDescription` keys must **not** be declared unnecessarily.

---

## 4. Existing iOS Readiness & Identified Problems

1. **Missing `ios/` Directory:** `mawaidi_mobile_app/.metadata` tracks only `root`, `android`, and `web`. No Xcode project (`Runner.xcodeproj`), `Podfile`, `Info.plist`, `AppDelegate.swift`, `LaunchScreen.storyboard`, or `AppIcon.appiconset` exists yet.
2. **Android-Only Package ID Mapping Needed:** Android uses `applicationId = "jo.mawaidi.mawaidi_mobile_app"` (`build.gradle`). A clean, App-Store-valid iOS `PRODUCT_BUNDLE_IDENTIFIER` derived from it (without underscores, e.g., `jo.mawaidi.app`) should be assigned cleanly.
3. **Foreground Notification Presentation on iOS:** `LocalNotificationService` uses `DarwinInitializationSettings()` without `AppDelegate.swift` setting `UNUserNotificationCenter.current().delegate`, and `showAppointmentUpdate` sends bare `DarwinNotificationDetails()` without explicit banner/sound presentation flags.
4. **Keychain Sync & Lock Accessibility:** `SessionService` configures `AndroidOptions()` and `WebOptions(...)` on `FlutterSecureStorage`, leaving `iOptions` at default (`.unlocked`), instead of `first_unlock_this_device` with `synchronizable: false`.
5. **App Transport Security (ATS) vs. Temporary Cloud HTTP:** The current cloud backend endpoint (`http://178.104.126.99:3951/api/v1`) serves HTTP only (verified during prior cloud probing: TLS on `:3951` fails handshake). Under default iOS ATS, `NSURLSession` / `dart:io` requests to `http://178.104.126.99:3951` would fail with `NSURLErrorAppTransportSecurityRequiresSecureConnection` (`-1022`). **Global `NSAllowsArbitraryLoads` is unacceptable**; a strictly scoped `NSExceptionDomains` entry for `178.104.126.99` (`NSExceptionAllowsInsecureHTTPLoads = YES`) allows testing against the current cloud server while keeping ATS enabled for all other hosts.
6. **iPad Share Sheet Safety:** `ShareParams(...)` in `ExternalActions.shareTextWithFallback` lacks `sharePositionOrigin`, which can raise a native iOS/iPadOS exception on wide/tablet viewports.
7. **Deployment Target Alignment:** Default Flutter iOS template may target iOS `12.0`, whereas modern Xcode 15/16 toolchains and CocoaPods (`13.0`) run cleanest with `platform :ios, '13.0'` and `IPHONEOS_DEPLOYMENT_TARGET = 13.0`.

---

## 5. Required Fixes & Scope Plan

- **Phase 2:** Generate `ios/` cleanly via `flutter create --platforms=ios --org jo.mawaidi .` without overwriting `lib/`, `android/`, or `pubspec.yaml`; configure `PRODUCT_BUNDLE_IDENTIFIER = jo.mawaidi.app`, display name `Mawaidi`, `IPHONEOS_DEPLOYMENT_TARGET = 13.0`, `Podfile` (`platform :ios, '13.0'`), `AppDelegate.swift` notification delegate, Arabic/English `Info.plist` (`CFBundleDisplayName`, `LSApplicationQueriesSchemes`, scoped ATS exception for `178.104.126.99`), clean `LaunchScreen.storyboard` + Mawaidi-branded `AppIcon` assets (generated from Mawaidi `#0C6B63`/`#14B8A6` theme without any signing keys or Team ID).
- **Phase 3:** Update `SessionService` (`IOSOptions`), `LocalNotificationService` (`DarwinNotificationDetails` + clean foreground alert flags), and `ExternalActions` (`sharePositionOrigin` safe fallback); verify `ApiConfig` & `ApiClient` HTTP/ATS error reporting and `API_BASE_URL` `--dart-define` handling.
- **Phase 4:** Create `.github/workflows/ios-build.yml` running on `macos-latest` (`macos-15`/`macos-14` stable Flutter setup), installing dependencies, running `flutter analyze` & `flutter test`, resolving CocoaPods, building `flutter build ios --release --no-codesign`, packaging `Payload/Runner.app` into `Mawaidi-iOS-Unsigned.ipa`, and uploading artifact `Mawaidi-iOS-IPA`.
- **Phases 5 & 6:** Produce complete Arabic installation/sideloading documentation (`IOS_BUILD_GUIDE.md`), preparation report (`IOS_PREPARATION_REPORT.md`), and verification checklist (`IOS_BUILD_CHECKLIST.md`), then run full Windows local validation (`flutter doctor -v`, `flutter pub get`, `flutter analyze`, `flutter test`, YAML validation, secret/Git hygiene checks).

---

## 6. Remaining Environmental Limitations

1. **No Mac / Xcode locally on Windows:** `xcodebuild`, CocoaPods (`pod install`), and `flutter build ios` cannot run on Windows; execution requires a GitHub-hosted macOS runner (`workflow_dispatch` or `main` push).
2. **Free Personal Team Signing (`7-Day Expiry`):** No paid Apple Developer Program membership exists; `.ipa` produced by CI is **unsigned** and must be signed locally from Windows using Sideloadly (or AltStore) with the user's free Apple Account and re-signed every 7 days.
3. **Plain HTTP Backend:** Current cloud API runs `http://178.104.126.99:3951/api/v1`; production App Store distribution requires HTTPS TLS termination and removal of the temporary ATS domain exception.
