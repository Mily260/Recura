package io.github.mily260.recura.domain

import io.github.mily260.recura.data.remote.CategoryRequestDto
import io.github.mily260.recura.data.remote.EmailChannelConfigDto
import io.github.mily260.recura.data.remote.PaymentMethodRequestDto
import io.github.mily260.recura.data.remote.RecuraJson
import io.github.mily260.recura.data.remote.UpdateProfileRequestDto
import io.github.mily260.recura.data.remote.UpsertOidcProviderRequestDto
import io.github.mily260.recura.data.remote.WebhookChannelConfigDto
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import java.io.ByteArrayOutputStream
import java.io.InputStream
import java.net.URI
import java.nio.charset.StandardCharsets
import java.time.LocalTime
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.util.Locale

object SettingsValidators {
    const val MAX_IMPORT_BYTES = 5 * 1024 * 1024

    private val HEX_COLOR_REGEX = Regex("^#[0-9A-Fa-f]{6}$")
    private val OIDC_SLUG_REGEX = Regex("^[a-z0-9]+(?:-[a-z0-9]+)*$")
    private val SUPPORTED_LOCALES = setOf("en", "pl")
    private val DISCORD_WEBHOOK_REGEX = Regex("(/api/webhooks/[^/]+/)[^/?#]+", RegexOption.IGNORE_CASE)
    private val TELEGRAM_BOT_REGEX = Regex("(/bot)[^/?#]+", RegexOption.IGNORE_CASE)
    private val URL_USERINFO_REGEX = Regex("(https?://)[^/@]+@", RegexOption.IGNORE_CASE)
    private val URL_QUERY_REGEX = Regex("\\?[^#]*")
    private val LOOPBACK_HOSTS = setOf("localhost", "127.0.0.1", "::1", "0:0:0:0:0:0:0:1")

    val WEBHOOK_PRESETS = listOf("Generic", "Discord", "Ntfy", "Gotify", "Telegram", "HomeAssistant")
    val PAYMENT_METHOD_TYPES = listOf("Card", "BankAccount", "PayPal", "Other")
    val PRESET_CATEGORY_COLORS = listOf(
        "#047857", "#2563EB", "#D97706", "#DC2626",
        "#7C3AED", "#0891B2", "#4B5563", "#DB2777",
    )

    fun buildProfileRequest(
        baseCurrency: String,
        timezone: String,
        locale: String,
        notifyTimeHHmm: String,
    ): UpdateProfileRequestDto? {
        val currency = baseCurrency.trim().uppercase(Locale.ROOT)
        if (currency.length != 3 || !currency.all { it in 'A'..'Z' }) return null

        val tz = timezone.trim()
        if (tz.isEmpty() || tz.length > 64 || runCatching { ZoneId.of(tz) }.isFailure) return null

        val loc = locale.trim().lowercase(Locale.ROOT)
        if (loc !in SUPPORTED_LOCALES) return null

        val normalizedTime = normalizeTimeToIso(notifyTimeHHmm) ?: return null
        return UpdateProfileRequestDto(
            baseCurrency = currency,
            timezone = tz,
            locale = loc,
            notifyTimeLocal = normalizedTime,
        )
    }

    fun normalizeTimeToIso(raw: String): String? {
        val trimmed = raw.trim()
        val parsed = runCatching { LocalTime.parse(trimmed) }.getOrNull() ?: return null
        return parsed.format(DateTimeFormatter.ofPattern("HH:mm:ss"))
    }

    fun formatTimeShort(raw: String): String {
        val parsed = runCatching { LocalTime.parse(raw.trim()) }.getOrNull() ?: return raw.take(5)
        return parsed.format(DateTimeFormatter.ofPattern("HH:mm"))
    }

    fun buildCategoryRequest(name: String, colorHex: String): CategoryRequestDto? {
        val cleanName = name.trim()
        val cleanColor = colorHex.trim().uppercase(Locale.ROOT)
        if (cleanName.isEmpty() || cleanName.length > 100) return null
        if (!HEX_COLOR_REGEX.matches(cleanColor)) return null
        return CategoryRequestDto(name = cleanName, colorHex = cleanColor)
    }

    fun buildPaymentMethodRequest(
        name: String,
        type: String,
        expiryMonthInput: String,
        expiryYearInput: String,
    ): PaymentMethodRequestDto? {
        val cleanName = name.trim()
        if (cleanName.isEmpty() || cleanName.length > 100) return null
        if (type !in PAYMENT_METHOD_TYPES) return null

        val mRaw = expiryMonthInput.trim()
        val yRaw = expiryYearInput.trim()
        if (mRaw.isEmpty() && yRaw.isEmpty()) {
            return PaymentMethodRequestDto(cleanName, type, null, null)
        }
        if (mRaw.isEmpty() || yRaw.isEmpty()) return null
        val month = mRaw.toIntOrNull() ?: return null
        val year = yRaw.toIntOrNull() ?: return null
        if (month !in 1..12 || year !in 2000..2100) return null
        return PaymentMethodRequestDto(cleanName, type, month, year)
    }

    fun buildEmailConfigJson(email: String?): String {
        val clean = email?.trim()?.ifEmpty { null }
        return RecuraJson.encodeToString(EmailChannelConfigDto(email = clean))
    }

    fun parseEmailConfig(configJson: String): EmailChannelConfigDto =
        runCatching { RecuraJson.decodeFromString<EmailChannelConfigDto>(configJson) }
            .getOrDefault(EmailChannelConfigDto())

    fun parseWebhookConfig(configJson: String): WebhookChannelConfigDto =
        runCatching { RecuraJson.decodeFromString<WebhookChannelConfigDto>(configJson) }
            .getOrDefault(WebhookChannelConfigDto())

    fun buildWebhookConfigJson(
        url: String,
        preset: String,
        chatId: String,
        token: String,
    ): String? {
        val cleanUrl = url.trim()
        val uri = runCatching { URI(cleanUrl) }.getOrNull() ?: return null
        val scheme = uri.scheme?.lowercase(Locale.ROOT)
        if ((scheme != "https" && scheme != "http") || uri.host.isNullOrBlank()) return null
        if (preset !in WEBHOOK_PRESETS) return null

        val cleanChatId = chatId.trim().ifEmpty { null }
        if (preset == "Telegram" && cleanChatId == null) return null

        val cleanToken = token.trim().ifEmpty { null }
        val payload = buildMap<String, JsonPrimitive> {
            put("url", JsonPrimitive(cleanUrl))
            put("preset", JsonPrimitive(preset))
            if (cleanChatId != null) put("chatId", JsonPrimitive(cleanChatId))
            if (cleanToken != null) put("token", JsonPrimitive(cleanToken))
        }
        return JsonObject(payload).toString()
    }

    fun buildOidcProviderRequest(
        slug: String,
        displayName: String,
        issuer: String,
        clientId: String,
        clientSecret: String,
        clearClientSecret: Boolean,
        scopes: String,
        isEnabled: Boolean,
        autoRegister: Boolean,
    ): UpsertOidcProviderRequestDto? {
        val cleanSlug = slug.trim().lowercase(Locale.ROOT)
        if (cleanSlug.isEmpty() || cleanSlug.length > 64 || !OIDC_SLUG_REGEX.matches(cleanSlug)) return null

        val cleanName = displayName.trim()
        if (cleanName.isEmpty() || cleanName.length > 100) return null

        val cleanIssuer = issuer.trim().trimEnd('/')
        val uri = runCatching { URI(cleanIssuer) }.getOrNull() ?: return null
        val scheme = uri.scheme?.lowercase(Locale.ROOT)
        val normalizedHost = uri.host?.lowercase(Locale.ROOT)?.trim('[', ']').orEmpty()
        val isValidIssuer = scheme == "https" ||
            (scheme == "http" && normalizedHost in LOOPBACK_HOSTS)
        if (!isValidIssuer || normalizedHost.isBlank()) return null

        val cleanClientId = clientId.trim()
        if (cleanClientId.isEmpty() || cleanClientId.length > 255) return null

        val cleanScopes = scopes.trim().split(Regex("\\s+")).filter { it.isNotEmpty() }.joinToString(" ")
        if ("openid" !in cleanScopes.split(' ')) return null

        return UpsertOidcProviderRequestDto(
            slug = cleanSlug,
            displayName = cleanName,
            issuer = cleanIssuer,
            clientId = cleanClientId,
            clientSecret = clientSecret.trim().ifEmpty { null },
            clearClientSecret = clearClientSecret,
            scopes = cleanScopes,
            isEnabled = isEnabled,
            autoRegister = autoRegister,
        )
    }

    fun buildOidcCallbackUrl(serverUrl: String, slug: String): String =
        "${serverUrl.trimEnd('/')}/api/v1/auth/oidc/${slug.trim().lowercase(Locale.ROOT)}/callback"

    fun maskWebhookUrlForDisplay(rawUrl: String): String {
        var masked = URL_USERINFO_REGEX.replace(rawUrl, "$1••••@")
        masked = DISCORD_WEBHOOK_REGEX.replace(masked, "$1••••")
        masked = TELEGRAM_BOT_REGEX.replace(masked, "$1••••")
        masked = URL_QUERY_REGEX.replace(masked, "?••••")
        return masked
    }

    fun readUtf8WithLimit(stream: InputStream, maxBytes: Int = MAX_IMPORT_BYTES): String? {
        val buffer = ByteArray(8 * 1024)
        val out = ByteArrayOutputStream()
        var total = 0
        while (true) {
            val read = stream.read(buffer)
            if (read == -1) break
            total += read
            if (total > maxBytes) return null
            out.write(buffer, 0, read)
        }
        return out.toString(StandardCharsets.UTF_8.name())
    }

    fun wrapImportBackupJson(rawDocumentJson: String, mode: String): String? {
        if (mode != "Merge" && mode != "Replace") return null
        val element = runCatching { RecuraJson.parseToJsonElement(rawDocumentJson) }.getOrNull() ?: return null
        if (element !is JsonObject) return null
        return JsonObject(
            mapOf(
                "mode" to JsonPrimitive(mode),
                "data" to element,
            ),
        ).toString()
    }
}
