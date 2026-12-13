# Brauzer – nav refleksijas / JS interfeisu, R8 noklusējums pietiek.

# Google code scanner (ML Kit): komponentus atrod caur refleksiju – bez šiem noteikumiem skeneris avarē startā (NPE zzny.<init>)
-keep class com.google.mlkit.** { *; }
-keep class com.google.android.gms.internal.mlkit_code_scanner.** { *; }
-keep class com.google.android.gms.internal.mlkit_vision_common.** { *; }
-keep class com.google.firebase.components.** { *; }
-keep class * implements com.google.firebase.components.ComponentRegistrar { *; }
