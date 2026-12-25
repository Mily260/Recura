package io.github.mily260.recura.domain

import java.net.URI
import java.net.URLEncoder
import java.nio.charset.StandardCharsets
import java.util.Locale

sealed interface ServerUrlValidationResult {
    data class Valid(val normalizedUrl: String, val isLanHttp: Boolean) : ServerUrlValidationResult
    data class NeedsLanHttpConsent(val normalizedUrl: String) : ServerUrlValidationResult
    data object PublicHttpNotAllowed : ServerUrlValidationResult
    data object InvalidUrl : ServerUrlValidationResult
}

/**
 * Validates self-hosted Recura instance URLs.
 * HTTPS is allowed for any valid host. Cleartext HTTP is rejected for public hosts
 * and allowed for private LAN / loopback hosts only after explicit user opt-in.
 */
object ServerUrlValidator {
    fun validate(rawInput: String, allowLanHttp: Boolean): ServerUrlValidationResult {
        val trimmed = rawInput.trim().trimEnd('/')
        if (trimmed.isEmpty()) return ServerUrlValidationResult.InvalidUrl

        val uri = runCatching { URI(trimmed) }.getOrNull() ?: return ServerUrlValidationResult.InvalidUrl
        val scheme = uri.scheme?.lowercase(Locale.ROOT) ?: return ServerUrlValidationResult.InvalidUrl
        if (scheme != "https" && scheme != "http") return ServerUrlValidationResult.InvalidUrl
        if (!uri.userInfo.isNullOrEmpty() || !uri.rawQuery.isNullOrEmpty() || !uri.rawFragment.isNullOrEmpty()) {
            return ServerUrlValidationResult.InvalidUrl
        }

        val host = uri.host?.lowercase(Locale.ROOT)?.trim('[', ']')
        if (host.isNullOrBlank()) return ServerUrlValidationResult.InvalidUrl

        val port = uri.port
        if (port < -1 || port == 0 || port > 65535) return ServerUrlValidationResult.InvalidUrl

        val formattedHost = if (host.contains(':')) "[$host]" else host
        val defaultPort = (scheme == "https" && port == 443) || (scheme == "http" && port == 80)
        val portSuffix = if (port > 0 && !defaultPort) ":$port" else ""
        val cleanPath = uri.rawPath.orEmpty().trimEnd('/')
        val normalized = "$scheme://$formattedHost$portSuffix$cleanPath"

        if (scheme == "https") {
            return ServerUrlValidationResult.Valid(normalized, isLanHttp = false)
        }

        if (!isPrivateOrLocalHost(host)) {
            return ServerUrlValidationResult.PublicHttpNotAllowed
        }

        return if (allowLanHttp) {
            ServerUrlValidationResult.Valid(normalized, isLanHttp = true)
        } else {
            ServerUrlValidationResult.NeedsLanHttpConsent(normalized)
        }
    }

    fun isPrivateOrLocalHost(rawHost: String): Boolean {
        val host = rawHost.lowercase(Locale.ROOT).trim('[', ']')
        if (host == "localhost" || host == "::1" || host == "0:0:0:0:0:0:0:1") return true
        if (host.endsWith(".local") || host.endsWith(".lan") || host.endsWith(".home.arpa")) return true

        // IPv6 ULA (fc00::/7)
        if (host.contains(':')) {
            val firstGroup = host.substringBefore(':').toIntOrNull(16) ?: return false
            return (firstGroup and 0xFE00) == 0xFC00
        }

        val ipv4 = parseIpv4(host) ?: return false
        val a = ipv4[0]
        val b = ipv4[1]
        return a == 127 ||
            a == 10 ||
            (a == 172 && b in 16..31) ||
            (a == 192 && b == 168) ||
            (a == 100 && b in 64..127) // CGNAT / Tailscale
    }

    fun buildOidcLoginUrl(serverBaseUrl: String, slug: String): String {
        val encodedSlug = URLEncoder.encode(slug.trim(), StandardCharsets.UTF_8.name())
        return "${serverBaseUrl.trimEnd('/')}/api/v1/auth/oidc/$encodedSlug/login?client=mobile"
    }

    private fun parseIpv4(host: String): IntArray? {
        val parts = host.split('.')
        if (parts.size != 4) return null
        val octets = IntArray(4)
        for (i in 0 until 4) {
            val value = parts[i].toIntOrNull() ?: return null
            if (value !in 0..255) return null
            octets[i] = value
        }
        return octets
    }
}
