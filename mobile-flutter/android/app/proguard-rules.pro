# TailorFit Android R8 / ProGuard rules for release builds.

# Flutter engine, app entry point & generated plugin registrant
-keep class com.tailorfit.tailorfit_mobile.** { *; }
-keep class io.flutter.app.** { *; }
-keep class io.flutter.plugin.** { *; }
-keep class io.flutter.plugins.** { *; }
-keep class io.flutter.util.** { *; }
-keep class io.flutter.view.** { *; }
-keep class io.flutter.embedding.** { *; }
-dontwarn com.google.android.play.core.**

# AndroidX Startup, Lifecycle, WorkManager & Room (required under AGP 9 R8 Full Mode)
-keep class androidx.startup.** { *; }
-keep class * implements androidx.startup.Initializer {
    public <init>();
}
-keep class androidx.lifecycle.** { *; }
-keep class androidx.work.** { *; }
-keep class androidx.room.** { *; }
-keep class * extends androidx.room.RoomDatabase { *; }
-keep class androidx.datastore.** { *; }

# Google ML Kit pose detection (Quick Scan)
-keep class com.google.mlkit.** { *; }
-dontwarn com.google.mlkit.**

# Google Play Services / Maps / Location
-keep class com.google.android.gms.maps.** { *; }
-keep class com.google.android.gms.location.** { *; }
-keep class com.baseflow.geolocator.** { *; }
-dontwarn com.google.android.gms.**

# Firebase Core, Messaging, Crashlytics & ComponentRegistrars
-keep class * implements com.google.firebase.components.ComponentRegistrar {
    public <init>();
}
-keep class com.google.firebase.** { *; }
-dontwarn com.google.firebase.**

# flutter_secure_storage, AndroidX Security Crypto & Google Tink
-keep class com.it_nomads.fluttersecurestorage.** { *; }
-keep class androidx.security.crypto.** { *; }
-keep class com.google.crypto.tink.** { *; }
-dontwarn com.google.crypto.tink.**

# File picker plugin
-keep class com.mr.flutter.plugin.filepicker.** { *; }

# Biometric / fingerprint unlock (local_auth + AndroidX BiometricPrompt)
-keep class androidx.biometric.** { *; }
-keep class io.flutter.plugins.localauth.** { *; }
-dontwarn androidx.biometric.**

# Strip verbose and debug Android log calls in release builds
-assumenosideeffects class android.util.Log {
    public static int v(...);
    public static int d(...);
}
