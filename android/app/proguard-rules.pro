# Keep kotlinx.serialization DTOs, custom serializers, and Retrofit contracts under R8 full mode.
-keepattributes *Annotation*, Signature, InnerClasses, EnclosingMethod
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
-keep class io.github.mily260.recura.data.remote.BigDecimalSerializer { *; }
-keep class io.github.mily260.recura.data.remote.LocalDateSerializer { *; }

# Keep WorkManager worker and Glance widget entry points instantiated by Android.
-keep class io.github.mily260.recura.notifications.LocalReminderWorker { *; }
-keep class io.github.mily260.recura.widget.RecuraWidget { *; }
-keep class io.github.mily260.recura.widget.RecuraWidgetReceiver { *; }
