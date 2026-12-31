package io.github.mily260.recura.domain

import java.net.URI
import java.net.URLDecoder
import java.nio.charset.StandardCharsets

sealed interface OidcCallbackResult {
    data class Success(val code: String) : OidcCallbackResult
    data class Failure(val error: String) : OidcCallbackResult
}

/**
 * Parses `recura://auth/callback?oidc_code=...` or `?oidc_error=...` deep-links.
 * Uses pure JDK [URI] so it can be unit-tested on the JVM without Robolectric.
 */
object OidcCallbackParser {
    private const val SCHEME = "recura"
    private const val HOST = "auth"
    private const val PATH = "/callback"

    fun parse(uriString: String?): OidcCallbackResult? {
        if (uriString.isNullOrBlank()) return null
        val uri = runCatching { URI(uriString) }.getOrNull() ?: return null
        if (!SCHEME.equals(uri.scheme, ignoreCase = true)) return null
        if (!HOST.equals(uri.host, ignoreCase = true)) return null
        if (uri.path != PATH) return null

        val params = parseQuery(uri.rawQuery)
        val error = params["oidc_error"]
        if (!error.isNullOrBlank()) {
            return OidcCallbackResult.Failure(error)
        }
        val code = params["oidc_code"]
        if (!code.isNullOrBlank()) {
            return OidcCallbackResult.Success(code)
        }
        return null
    }

    private fun parseQuery(rawQuery: String?): Map<String, String> {
        if (rawQuery.isNullOrBlank()) return emptyMap()
        return buildMap {
            for (pair in rawQuery.split('&')) {
                if (pair.isEmpty()) continue
                val eq = pair.indexOf('=')
                if (eq <= 0) continue
                val key = runCatching {
                    URLDecoder.decode(pair.substring(0, eq), StandardCharsets.UTF_8.name())
                }.getOrNull() ?: continue
                val value = runCatching {
                    URLDecoder.decode(pair.substring(eq + 1), StandardCharsets.UTF_8.name())
                }.getOrNull() ?: continue
                put(key, value)
            }
        }
    }
}
