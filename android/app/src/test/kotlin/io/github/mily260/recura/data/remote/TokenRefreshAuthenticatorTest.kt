package io.github.mily260.recura.data.remote

import io.github.mily260.recura.data.local.ServerConfig
import io.github.mily260.recura.data.local.ServerConfigProvider
import io.github.mily260.recura.data.local.SessionTokenStore
import io.github.mily260.recura.data.local.SessionTokens
import kotlinx.coroutines.test.runTest
import okhttp3.mockwebserver.MockResponse
import okhttp3.mockwebserver.MockWebServer
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import retrofit2.HttpException
import java.io.IOException
import java.util.concurrent.atomic.AtomicInteger

class TokenRefreshAuthenticatorTest {
    private lateinit var server: MockWebServer

    @Before
    fun setUp() {
        server = MockWebServer()
        server.start()
    }

    @After
    fun tearDown() {
        server.shutdown()
    }

    @Test
    fun rotatesRefreshTokenOn401AndRetriesAuthorizedRequest() = runTest {
        val tokenStore = InMemoryTokenStore(SessionTokens("expired-access", "refresh-1"))
        val expiredCount = AtomicInteger(0)
        val baseUrl = server.url("/").toString().trimEnd('/')

        val api = RecuraNetworkFactory.createAuthApi(
            serverConfigProvider = ServerConfigProvider { ServerConfig(baseUrl, allowLanHttp = true) },
            tokenStore = tokenStore,
            deviceNameProvider = { "Pixel 9" },
            onSessionExpired = { expiredCount.incrementAndGet() },
        )

        // 1. Original /me fails with 401
        server.enqueue(MockResponse().setResponseCode(401))
        // 2. /refresh succeeds with rotated tokens
        server.enqueue(
            MockResponse()
                .setResponseCode(200)
                .setBody(
                    """
                    {
                      "accessToken": "fresh-access",
                      "accessTokenExpiresAt": "2026-12-25T23:00:00Z",
                      "refreshToken": "refresh-2",
                      "refreshTokenExpiresAt": "2027-01-24T23:00:00Z",
                      "user": {
                        "id": "01940000-0000-7000-8000-000000000001",
                        "email": "user@example.com",
                        "baseCurrency": "PLN",
                        "timezone": "Europe/Warsaw",
                        "locale": "pl",
                        "notifyTimeLocal": "09:00:00",
                        "createdAt": "2026-12-25T20:00:00Z",
                        "updatedAt": "2026-12-25T20:00:00Z",
                        "isAdmin": false
                      }
                    }
                    """.trimIndent(),
                ),
        )
        // 3. Retried /me succeeds
        server.enqueue(
            MockResponse()
                .setResponseCode(200)
                .setBody(
                    """
                    {
                      "id": "01940000-0000-7000-8000-000000000001",
                      "email": "user@example.com",
                      "baseCurrency": "PLN",
                      "timezone": "Europe/Warsaw",
                      "locale": "pl",
                      "notifyTimeLocal": "09:00:00",
                      "createdAt": "2026-12-25T20:00:00Z",
                      "updatedAt": "2026-12-25T20:00:00Z",
                      "isAdmin": false
                    }
                    """.trimIndent(),
                ),
        )

        val profile = api.getMe()

        assertEquals("user@example.com", profile.email)
        assertEquals(SessionTokens("fresh-access", "refresh-2"), tokenStore.currentTokens())
        assertEquals(0, expiredCount.get())

        val firstReq = server.takeRequest()
        assertEquals("Bearer expired-access", firstReq.getHeader("Authorization"))

        val refreshReq = server.takeRequest()
        assertEquals("/api/v1/auth/refresh", refreshReq.path)
        val refreshBody = refreshReq.body.readUtf8()
        assertTrue(refreshBody.contains("\"refreshToken\":\"refresh-1\""))
        assertTrue(refreshBody.contains("\"deviceName\":\"Pixel 9\""))

        val retryReq = server.takeRequest()
        assertEquals("Bearer fresh-access", retryReq.getHeader("Authorization"))
    }

    @Test
    fun clearsTokensAndNotifiesWhenRefreshFails() = runTest {
        val tokenStore = InMemoryTokenStore(SessionTokens("expired-access", "revoked-refresh"))
        val expiredCount = AtomicInteger(0)
        val baseUrl = server.url("/").toString().trimEnd('/')

        val api = RecuraNetworkFactory.createAuthApi(
            serverConfigProvider = ServerConfigProvider { ServerConfig(baseUrl, allowLanHttp = true) },
            tokenStore = tokenStore,
            deviceNameProvider = { "Pixel 9" },
            onSessionExpired = { expiredCount.incrementAndGet() },
        )

        server.enqueue(MockResponse().setResponseCode(401))
        server.enqueue(MockResponse().setResponseCode(401))

        var caughtHttp: HttpException? = null
        try {
            api.getMe()
        } catch (ex: HttpException) {
            caughtHttp = ex
        }

        assertEquals(401, caughtHttp?.code())
        assertNull(tokenStore.currentTokens())
        assertEquals(1, expiredCount.get())
    }

    @Test
    fun blocksPublicHttpAtNetworkBoundary() = runTest {
        val tokenStore = InMemoryTokenStore(null)
        val api = RecuraNetworkFactory.createAuthApi(
            serverConfigProvider = ServerConfigProvider {
                ServerConfig("http://public.example.com", allowLanHttp = true)
            },
            tokenStore = tokenStore,
            deviceNameProvider = { "Pixel 9" },
            onSessionExpired = {},
        )

        var blocked = false
        try {
            api.getAuthConfig()
        } catch (_: IOException) {
            blocked = true
        }
        assertTrue("Expected ServerRoutingInterceptor to block public HTTP", blocked)
    }

    @Test
    fun preservesTokensOnTransient503DuringRefresh() = runTest {
        val initial = SessionTokens("expired-access", "refresh-1")
        val tokenStore = InMemoryTokenStore(initial)
        val expiredCount = AtomicInteger(0)
        val baseUrl = server.url("/").toString().trimEnd('/')

        val api = RecuraNetworkFactory.createAuthApi(
            serverConfigProvider = ServerConfigProvider { ServerConfig(baseUrl, allowLanHttp = true) },
            tokenStore = tokenStore,
            deviceNameProvider = { "Pixel 9" },
            onSessionExpired = { expiredCount.incrementAndGet() },
        )

        server.enqueue(MockResponse().setResponseCode(401))
        server.enqueue(MockResponse().setResponseCode(503))

        var caughtHttp: HttpException? = null
        try {
            api.getMe()
        } catch (ex: HttpException) {
            caughtHttp = ex
        }

        assertEquals(401, caughtHttp?.code())
        assertEquals(initial, tokenStore.currentTokens())
        assertEquals(0, expiredCount.get())
    }

    @Test
    fun preservesTokensOnIoFailureDuringRefresh() = runTest {
        val initial = SessionTokens("expired-access", "refresh-1")
        val tokenStore = InMemoryTokenStore(initial)
        val expiredCount = AtomicInteger(0)
        val baseUrl = server.url("/").toString().trimEnd('/')

        val api = RecuraNetworkFactory.createAuthApi(
            serverConfigProvider = ServerConfigProvider { ServerConfig(baseUrl, allowLanHttp = true) },
            tokenStore = tokenStore,
            deviceNameProvider = { "Pixel 9" },
            onSessionExpired = { expiredCount.incrementAndGet() },
        )

        server.enqueue(MockResponse().setResponseCode(401))
        server.enqueue(MockResponse().setSocketPolicy(okhttp3.mockwebserver.SocketPolicy.DISCONNECT_AT_START))

        var caughtHttp: HttpException? = null
        try {
            api.getMe()
        } catch (ex: HttpException) {
            caughtHttp = ex
        }

        assertEquals(401, caughtHttp?.code())
        assertEquals(initial, tokenStore.currentTokens())
        assertEquals(0, expiredCount.get())
    }

    @Test
    fun doesNotResurrectSessionWhenTokensClearedDuringInFlightRefresh() = runTest {
        val tokenStore = InMemoryTokenStore(SessionTokens("expired-access", "refresh-1"))
        val expiredCount = AtomicInteger(0)
        val baseUrl = server.url("/").toString().trimEnd('/')

        server.dispatcher = object : okhttp3.mockwebserver.Dispatcher() {
            override fun dispatch(request: okhttp3.mockwebserver.RecordedRequest): MockResponse {
                return when (request.path) {
                    "/api/v1/auth/me" -> MockResponse().setResponseCode(401)
                    "/api/v1/auth/refresh" -> {
                        // Simulate user logging out while /refresh is in flight.
                        tokenStore.clearTokens()
                        MockResponse()
                            .setResponseCode(200)
                            .setBody(
                                """
                                {
                                  "accessToken": "fresh-access",
                                  "accessTokenExpiresAt": "2026-12-25T23:00:00Z",
                                  "refreshToken": "refresh-2",
                                  "refreshTokenExpiresAt": "2027-01-24T23:00:00Z",
                                  "user": {
                                    "id": "01940000-0000-7000-8000-000000000001",
                                    "email": "user@example.com",
                                    "baseCurrency": "PLN",
                                    "timezone": "Europe/Warsaw",
                                    "locale": "pl",
                                    "notifyTimeLocal": "09:00:00",
                                    "createdAt": "2026-12-25T20:00:00Z",
                                    "updatedAt": "2026-12-25T20:00:00Z",
                                    "isAdmin": false
                                  }
                                }
                                """.trimIndent(),
                            )
                    }
                    else -> MockResponse().setResponseCode(404)
                }
            }
        }

        val api = RecuraNetworkFactory.createAuthApi(
            serverConfigProvider = ServerConfigProvider { ServerConfig(baseUrl, allowLanHttp = true) },
            tokenStore = tokenStore,
            deviceNameProvider = { "Pixel 9" },
            onSessionExpired = { expiredCount.incrementAndGet() },
        )

        var caughtHttp: HttpException? = null
        try {
            api.getMe()
        } catch (ex: HttpException) {
            caughtHttp = ex
        }

        assertEquals(401, caughtHttp?.code())
        assertNull(tokenStore.currentTokens())
        assertEquals(0, expiredCount.get())
    }

    @Test
    fun authHeaderNeverLeaksToForeignHostOrCatalogIconsAndRedirectsAreDisabled() = runTest {
        val foreignServer = MockWebServer()
        foreignServer.start()
        try {
            val tokenStore = InMemoryTokenStore(SessionTokens("secret-access", "refresh-1"))
            val baseUrl = server.url("/").toString().trimEnd('/')
            val apis = RecuraNetworkFactory.createApis(
                serverConfigProvider = ServerConfigProvider { ServerConfig(baseUrl, allowLanHttp = true) },
                tokenStore = tokenStore,
                deviceNameProvider = { "Pixel 9" },
                onSessionExpired = {},
            )

            // 1. Foreign host direct call -> no Authorization header
            foreignServer.enqueue(MockResponse().setResponseCode(200).setBody("ok"))
            val foreignReq = okhttp3.Request.Builder()
                .url(foreignServer.url("/anything"))
                .build()
            apis.okHttpClient.newCall(foreignReq).execute().use { resp ->
                assertEquals(200, resp.code)
            }
            assertNull(foreignServer.takeRequest().getHeader("Authorization"))

            // 2. /catalog/icons/ on configured server -> no Authorization header
            server.enqueue(MockResponse().setResponseCode(200).setBody("<svg/>"))
            val iconReq = okhttp3.Request.Builder()
                .url(server.url("/catalog/icons/spotify.svg"))
                .build()
            apis.okHttpClient.newCall(iconReq).execute().use { resp ->
                assertEquals(200, resp.code)
            }
            assertNull(server.takeRequest().getHeader("Authorization"))

            // 3. 302 redirect to foreign host is NOT followed
            server.enqueue(
                MockResponse()
                    .setResponseCode(302)
                    .addHeader("Location", foreignServer.url("/steal-token").toString()),
            )
            val redirectReq = okhttp3.Request.Builder()
                .url("${PLACEHOLDER_BASE_URL}api/v1/auth/me")
                .build()
            apis.okHttpClient.newCall(redirectReq).execute().use { resp ->
                assertEquals(302, resp.code)
            }
            assertEquals(0, foreignServer.requestCount - 1)
        } finally {
            foreignServer.shutdown()
        }
    }

    private class InMemoryTokenStore(initial: SessionTokens?) : SessionTokenStore {
        private var tokens: SessionTokens? = initial
        override fun currentTokens(): SessionTokens? = tokens
        override fun saveTokens(tokens: SessionTokens) {
            this.tokens = tokens
        }
        override fun clearTokens() {
            this.tokens = null
        }
    }
}
