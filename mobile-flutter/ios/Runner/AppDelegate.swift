import AudioToolbox
import Flutter
import UIKit
#if canImport(GoogleMaps)
import GoogleMaps
#endif

@main
@objc class AppDelegate: FlutterAppDelegate, FlutterImplicitEngineDelegate {
  private var mapsApiKeyProvided = false

  override func application(
    _ application: UIApplication,
    didFinishLaunchingWithOptions launchOptions: [UIApplication.LaunchOptionsKey: Any]?
  ) -> Bool {
    if let apiKey = Bundle.main.object(forInfoDictionaryKey: "GMSApiKey") as? String {
      _ = configureMapsApiKey(apiKey)
    }
    return super.application(application, didFinishLaunchingWithOptions: launchOptions)
  }

  func didInitializeImplicitFlutterEngine(_ engineBridge: FlutterImplicitEngineBridge) {
    GeneratedPluginRegistrant.register(with: engineBridge.pluginRegistry)
    if let registrar = engineBridge.pluginRegistry.registrar(forPlugin: "TailorFitMaps") {
      let channel = FlutterMethodChannel(
        name: "tailorfit/maps",
        binaryMessenger: registrar.messenger()
      )
      channel.setMethodCallHandler { [weak self] call, result in
        guard let self = self else {
          result(false)
          return
        }
        switch call.method {
        case "configureApiKey":
          if let key = call.arguments as? String {
            result(self.configureMapsApiKey(key))
          } else {
            result(self.mapsApiKeyProvided)
          }
        case "isConfigured":
          result(self.mapsApiKeyProvided)
        default:
          result(FlutterMethodNotImplemented)
        }
      }
    }
    if let soundRegistrar = engineBridge.pluginRegistry.registrar(forPlugin: "TailorFitNotificationSound") {
      let soundChannel = FlutterMethodChannel(
        name: "tailorfit/notification_sound",
        binaryMessenger: soundRegistrar.messenger()
      )
      soundChannel.setMethodCallHandler { call, result in
        switch call.method {
        case "play":
          AudioServicesPlaySystemSound(1007)
          result(true)
        default:
          result(FlutterMethodNotImplemented)
        }
      }
    }
  }

  private func configureMapsApiKey(_ rawKey: String) -> Bool {
    let key = rawKey.trimmingCharacters(in: .whitespacesAndNewlines)
    #if canImport(GoogleMaps)
    if !mapsApiKeyProvided && !key.isEmpty && !key.hasPrefix("$(") {
      GMSServices.provideAPIKey(key)
      mapsApiKeyProvided = true
    }
    #endif
    return mapsApiKeyProvided
  }
}
