package io.github.mily260.recura.data.remote

import io.github.mily260.recura.data.local.ServerConfigProvider
import io.github.mily260.recura.data.local.SessionTokenStore
import io.github.mily260.recura.data.local.SessionTokens
import io.github.mily260.recura.domain.ServerUrlValidationResult
import io.github.mily260.recura.domain.ServerUrlValidator
import okhttp3.Authenticator
import okhttp3.HttpUrl
import okhttp3.HttpUrl.Companion.toHttpUrlOrNull
import okhttp3.Interceptor
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody
import okhttp3.Response
import okhttp3.Route
import retrofit2.Retrofit
import retrofit2.converter.kotlinx.serialization.asConverterFactory
import retrofit2.http.Body
import retrofit2.http.GET
import retrofit2.http.POST
import retrofit2.http.Url
import java.io.IOException
import java.util.concurrent.TimeUnit

const val PLACEHOLDER_BASE_URL = "https://recura.invalid/"

interface AuthApi {
    @GET
    suspend fun getHealth(@Url url: String): HealthDto

    @GET("api/v1/auth/config")
    suspend fun getAuthConfig(): AuthConfigDto

    @GET("api/v1/auth/oidc/providers")
    suspend fun getPublicOidcProviders(): List<PublicOidcProviderDto>

    @POST("api/v1/auth/login")
    suspend fun login(@Body request: LoginRequestDto): AuthResponseDto

    @POST("api/v1/auth/register")
    suspend fun register(@Body request: RegisterRequestDto): AuthResponseDto

    @POST("api/v1/auth/logout")
    suspend fun logout(@Body request: LogoutRequestDto): retrofit2.Response<Unit>

    @POST("api/v1/auth/forgot-password")
    suspend fun forgotPassword(@Body request: ForgotPasswordRequestDto): retrofit2.Response<Unit>

    @POST("api/v1/auth/oidc/exchange")
    suspend fun exchangeOidcCode(@Body request: OidcExchangeRequestDto): AuthResponseDto

    @GET("api/v1/auth/me")
    suspend fun getMe(): UserProfileDto
}

/**
 * Rewrites placeholder requests to the user's configured self-hosted instance and
 * enforces the HTTPS / explicit LAN-HTTP rule right at the network boundary.
 */
class ServerRoutingInterceptor(
    private val serverConfigProvider: ServerConfigProvider,
) : Interceptor {
    override fun intercept(chain: Interceptor.Chain): Response {
        val original = chain.request()
        val targetUrl = if (original.url.host == "recura.invalid") {
            val config = serverConfigProvider.currentServerConfig()
                ?: throw IOException("No Recura server configured.")
            enforceTransportPolicy(config.baseUrl, config.allowLanHttp)
            val base = config.baseUrl.trimEnd('/').toHttpUrlOrNull()
                ?: throw IOException("Configured server URL is invalid.")
            rewriteUrl(base, original.url)
        } else {
            // Direct @Url call (e.g. health check before saving server config) still cannot leak public HTTP.
            if (original.url.scheme == "http" && !ServerUrlValidator.isPrivateOrLocalHost(original.url.host)) {
                throw IOException("Cleartext HTTP is blocked for public hosts.")
            }
            original.url
        }

        val updated = original.newBuilder().url(targetUrl).build()
        return chain.proceed(updated)
    }

    private fun enforceTransportPolicy(baseUrl: String, allowLanHttp: Boolean) {
        if (ServerUrlValidator.validate(baseUrl, allowLanHttp) !is ServerUrlValidationResult.Valid) {
            throw IOException("Server URL rejected by transport security policy.")
        }
    }

    private fun rewriteUrl(base: HttpUrl, original: HttpUrl): HttpUrl {
        val basePath = base.encodedPath.trimEnd('/')
        val suffixPath = original.encodedPath.trimStart('/')
        val mergedPath = if (basePath.isEmpty()) "/$suffixPath" else "$basePath/$suffixPath"
        return base.newBuilder()
            .encodedPath(mergedPath)
            .encodedQuery(original.encodedQuery)
            .build()
    }
}

class AuthHeaderInterceptor(
    private val tokenStore: SessionTokenStore,
    private val serverConfigProvider: ServerConfigProvider,
) : Interceptor {
    override fun intercept(chain: Interceptor.Chain): Response {
        val request = chain.request()
        if (!matchesConfiguredServer(request.url) ||
            isPublicEndpoint(request.url.encodedPath) ||
            request.header("Authorization") != null
        ) {
            return chain.proceed(request)
        }
        val accessToken = tokenStore.currentTokens()?.accessToken ?: return chain.proceed(request)
        val authorized = request.newBuilder()
            .header("Authorization", "Bearer $accessToken")
            .build()
        return chain.proceed(authorized)
    }

    private fun matchesConfiguredServer(url: HttpUrl): Boolean {
        val base = serverConfigProvider.currentServerConfig()?.baseUrl?.trimEnd('/')?.toHttpUrlOrNull()
            ?: return false
        return url.scheme.equals(base.scheme, ignoreCase = true) &&
            url.host.equals(base.host, ignoreCase = true) &&
            url.port == base.port
    }

    private fun isPublicEndpoint(path: String): Boolean {
        return PUBLIC_PATH_SUFFIXES.any { path.endsWith(it) } ||
            path.contains("/api/v1/auth/oidc/") ||
            path.contains("/catalog/icons/")
    }

    private companion object {
        val PUBLIC_PATH_SUFFIXES = listOf(
            "/api/v1/health",
            "/api/v1/auth/config",
            "/api/v1/auth/login",
            "/api/v1/auth/register",
            "/api/v1/auth/refresh",
            "/api/v1/auth/logout",
            "/api/v1/auth/forgot-password",
            "/api/v1/auth/reset-password",
        )
    }
}

private sealed interface RefreshOutcome {
    data class Success(val tokens: SessionTokens) : RefreshOutcome
    data object Unauthorized : RefreshOutcome
    data object TransientFailure : RefreshOutcome
}

/**
 * Single-flight JWT refresh authenticator.
 * Synchronizes concurrent 401 responses so a rotated refresh token is never reused
 * (which would trigger backend reuse detection and revoke every active session).
 */
class TokenRefreshAuthenticator(
    private val tokenStore: SessionTokenStore,
    private val refreshClient: OkHttpClient,
    private val deviceNameProvider: () -> String,
    private val onSessionExpired: () -> Unit,
) : Authenticator {
    private val lock = Any()

    override fun authenticate(route: Route?, response: Response): Request? {
        if (responseCount(response) >= 2) return null
        val path = response.request.url.encodedPath
        if (path.endsWith("/api/v1/auth/login") ||
            path.endsWith("/api/v1/auth/register") ||
            path.endsWith("/api/v1/auth/refresh") ||
            path.endsWith("/api/v1/auth/logout") ||
            path.endsWith("/api/v1/auth/oidc/exchange")
        ) {
            return null
        }

        val failedToken = response.request.header("Authorization")?.removePrefix("Bearer ")?.trim()

        synchronized(lock) {
            val current = tokenStore.currentTokens() ?: return null
            if (!failedToken.isNullOrEmpty() && current.accessToken != failedToken) {
                return response.request.newBuilder()
                    .header("Authorization", "Bearer ${current.accessToken}")
                    .build()
            }

            val startingRefresh = current.refreshToken
            when (val outcome = executeRefresh(startingRefresh)) {
                is RefreshOutcome.Success -> {
                    // Guard against concurrent logout/account switch while refresh was in flight.
                    if (tokenStore.currentTokens()?.refreshToken != startingRefresh) {
                        return null
                    }
                    tokenStore.saveTokens(outcome.tokens)
                    return response.request.newBuilder()
                        .header("Authorization", "Bearer ${outcome.tokens.accessToken}")
                        .build()
                }
                RefreshOutcome.Unauthorized -> {
                    if (tokenStore.currentTokens()?.refreshToken == startingRefresh) {
                        tokenStore.clearTokens()
                        onSessionExpired()
                    }
                    return null
                }
                RefreshOutcome.TransientFailure -> {
                    return null
                }
            }
        }
    }

    private fun executeRefresh(refreshToken: String): RefreshOutcome {
        val payload = RecuraJson.encodeToString(
            RefreshRequestDto(refreshToken = refreshToken, deviceName = deviceNameProvider()),
        )
        val request = Request.Builder()
            .url("${PLACEHOLDER_BASE_URL}api/v1/auth/refresh")
            .post(payload.toRequestBody(JSON_MEDIA_TYPE))
            .build()

        return try {
            refreshClient.newCall(request).execute().use { resp ->
                when {
                    resp.isSuccessful -> {
                        val body = resp.body?.string() ?: return RefreshOutcome.TransientFailure
                        val parsed = RecuraJson.decodeFromString<AuthResponseDto>(body)
                        RefreshOutcome.Success(SessionTokens(parsed.accessToken, parsed.refreshToken))
                    }
                    resp.code == 401 || resp.code == 403 -> RefreshOutcome.Unauthorized
                    else -> RefreshOutcome.TransientFailure
                }
            }
        } catch (_: IOException) {
            RefreshOutcome.TransientFailure
        } catch (_: IllegalArgumentException) {
            RefreshOutcome.TransientFailure
        }
    }

    private fun responseCount(response: Response): Int {
        var count = 1
        var prior = response.priorResponse
        while (prior != null) {
            count++
            prior = prior.priorResponse
        }
        return count
    }

    private companion object {
        val JSON_MEDIA_TYPE = "application/json; charset=utf-8".toMediaType()
    }
}

data class RecuraApis(
    val auth: AuthApi,
    val ledger: LedgerApi,
    val settings: SettingsApi,
    val analytics: AnalyticsApi,
    val okHttpClient: OkHttpClient,
    val imageOkHttpClient: OkHttpClient,
)

object RecuraNetworkFactory {
    fun createApis(
        serverConfigProvider: ServerConfigProvider,
        tokenStore: SessionTokenStore,
        deviceNameProvider: () -> String,
        onSessionExpired: () -> Unit,
    ): RecuraApis {
        val routingInterceptor = ServerRoutingInterceptor(serverConfigProvider)

        val refreshClient = OkHttpClient.Builder()
            .connectTimeout(15, TimeUnit.SECONDS)
            .readTimeout(20, TimeUnit.SECONDS)
            .writeTimeout(20, TimeUnit.SECONDS)
            .followRedirects(false)
            .followSslRedirects(false)
            .addInterceptor(routingInterceptor)
            .build()

        val imageClient = OkHttpClient.Builder()
            .connectTimeout(15, TimeUnit.SECONDS)
            .readTimeout(20, TimeUnit.SECONDS)
            .followSslRedirects(false)
            .addInterceptor(routingInterceptor)
            .build()

        val apiClient = OkHttpClient.Builder()
            .connectTimeout(15, TimeUnit.SECONDS)
            .readTimeout(20, TimeUnit.SECONDS)
            .writeTimeout(20, TimeUnit.SECONDS)
            .followRedirects(false)
            .followSslRedirects(false)
            .addInterceptor(routingInterceptor)
            .addInterceptor(AuthHeaderInterceptor(tokenStore, serverConfigProvider))
            .authenticator(
                TokenRefreshAuthenticator(
                    tokenStore = tokenStore,
                    refreshClient = refreshClient,
                    deviceNameProvider = deviceNameProvider,
                    onSessionExpired = onSessionExpired,
                ),
            )
            .build()

        val retrofit = Retrofit.Builder()
            .baseUrl(PLACEHOLDER_BASE_URL)
            .client(apiClient)
            .addConverterFactory(RecuraJson.asConverterFactory("application/json".toMediaType()))
            .build()

        return RecuraApis(
            auth = retrofit.create(AuthApi::class.java),
            ledger = retrofit.create(LedgerApi::class.java),
            settings = retrofit.create(SettingsApi::class.java),
            analytics = retrofit.create(AnalyticsApi::class.java),
            okHttpClient = apiClient,
            imageOkHttpClient = imageClient,
        )
    }

    fun createAuthApi(
        serverConfigProvider: ServerConfigProvider,
        tokenStore: SessionTokenStore,
        deviceNameProvider: () -> String,
        onSessionExpired: () -> Unit,
    ): AuthApi = createApis(serverConfigProvider, tokenStore, deviceNameProvider, onSessionExpired).auth
}
