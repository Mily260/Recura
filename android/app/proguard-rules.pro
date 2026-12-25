# Keep kotlinx.serialization DTOs and Retrofit service interfaces in release builds.
-keepattributes *Annotation*, InnerClasses
-dontnote kotlinx.serialization.AnnotationsKt
-keepclassmembers class kotlinx.serialization.json.** {
    *** Companion;
}
-keepclasseswithmembers class * {
    kotlinx.serialization.KSerializer serializer(...);
}
-keep,includedescriptorclasses class io.github.mily260.recura.data.remote.**$$serializer { *; }
-keepclassmembers class io.github.mily260.recura.data.remote.** {
    *** Companion;
}
