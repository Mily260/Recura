package io.github.mily260.recura.ui.auth

import androidx.datastore.preferences.core.PreferenceDataStoreFactory
import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.ViewModelStore
import io.github.mily260.recura.data.auth.AuthError
import io.github.mily260.recura.data.auth.AuthRepository
import io.github.mily260.recura.data.local.AppPreferences
import io.github.mily260.recura.data.local.ServerConfig
import io.github.mily260.recura.data.local.SessionTokens
import io.github.mily260.recura.data.remote.RecuraNetworkFactory
import io.github.mily260.recura.data.remote.UserProfileDto
import io.github.mily260.recura.data.security.SecretCipher
import io.github.mily260.recura.domain.OidcCallbackResult
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.test.StandardTestDispatcher
import kotlinx.coroutines.test.resetMain
import kotlinx.coroutines.test.runTest
import kotlinx.coroutines.test.setMain
import okhttp3.mockwebserver.MockResponse
import okhttp3.mockwebserver.MockWebServer
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import java.io.File
import java.util.concurrent.atomic.AtomicInteger

@OptIn(ExperimentalCoroutinesApi::class)
class SessionViewModelTest {
    @get:Rule
    val tempFolder = TemporaryFolder()

    private val testDispatcher = StandardTestDispatcher()
    private lateinit var server: MockWebServer

    @Before
    fun setUp() {
        Dispatchers.setMain(testDispatcher)
        server = MockWebServer()
        server.start()
    }

    @After
    fun tearDown() {
        server.shutdown()
        Dispatchers.resetMain()
    }

    @Test
    fun ignoresUnexpectedOidcCallbackWhileAuthenticatedAndBiometricLocked() = runTest(testDispatcher) {
        val dsScope = CoroutineScope(Dispatchers.IO + SupervisorJob())
        val vmStore = ViewModelStore()
        try {
            val prefs = createPreferences(dsScope)
            val baseUrl = server.url("/").toString().trimEnd('/')
            prefs.saveServerConfig(ServerConfig(baseUrl, allowLanHttp = true))
            prefs.saveTokens(SessionTokens("valid-access", "valid-refresh"))
            prefs.setBiometricLockEnabled(true)

            server.enqueue(MockResponse().setResponseCode(200).setBody(SAMPLE_PROFILE_JSON))

            val expiredFlow = MutableSharedFlow<Unit>(extraBufferCapacity = 1)
            val oidcFlow = MutableStateFlow<OidcCallbackResult?>(null)
            val authApi = RecuraNetworkFactory.createAuthApi(
                serverConfigProvider = prefs,
                tokenStore = prefs,
                deviceNameProvider = { "Test" },
                onSessionExpired = { expiredFlow.tryEmit(Unit) },
            )
            val repo = AuthRepository(authApi, prefs, deviceNameProvider = { "Test" })
            val vm = createViewModel(vmStore) {
                SessionViewModel(
                    preferences = prefs,
                    authRepository = repo,
                    sessionExpiredEvents = expiredFlow,
                    pendingOidcCallback = oidcFlow,
                    consumeOidcCallback = { oidcFlow.value = null },
                    onPrivacyModeUpdated = {},
                    onLocalRemindersChanged = {},
                    onSessionActive = {},
                    onSessionEnded = {},
                )
            }

            awaitCondition { vm.uiState.value.route is SessionRoute.Authenticated }
            val before = vm.uiState.value.route as SessionRoute.Authenticated
            assertTrue("Expected biometric lock active on cold start", before.isBiometricLocked)
            val requestsBefore = server.requestCount

            // Inject an attacker-forged OIDC callback deep link while locked.
            oidcFlow.value = OidcCallbackResult.Success("attacker-code")
            awaitCondition { oidcFlow.value == null }
            Thread.sleep(100)

            val after = vm.uiState.value.route as SessionRoute.Authenticated
            assertTrue("OIDC callback must NOT unlock biometric gate", after.isBiometricLocked)
            assertEquals("OIDC exchange must NOT be called", requestsBefore, server.requestCount)
        } finally {
            vmStore.clear()
            testDispatcher.scheduler.runCurrent()
            dsScope.coroutineContext[Job]?.cancelAndJoin()
        }
    }

    @Test
    fun ignoresUnsolicitedOidcCallbackOnAuthScreenWithoutMarkOidcLoginStarted() = runTest(testDispatcher) {
        val dsScope = CoroutineScope(Dispatchers.IO + SupervisorJob())
        val vmStore = ViewModelStore()
        try {
            val prefs = createPreferences(dsScope)
            val baseUrl = server.url("/").toString().trimEnd('/')
            prefs.saveServerConfig(ServerConfig(baseUrl, allowLanHttp = true))

            server.enqueue(
                MockResponse()
                    .setResponseCode(200)
                    .setBody("""{"allowRegistration":true,"passwordResetEnabled":false}"""),
            )
            server.enqueue(MockResponse().setResponseCode(200).setBody("[]"))

            val expiredFlow = MutableSharedFlow<Unit>(extraBufferCapacity = 1)
            val oidcFlow = MutableStateFlow<OidcCallbackResult?>(null)
            val authApi = RecuraNetworkFactory.createAuthApi(
                serverConfigProvider = prefs,
                tokenStore = prefs,
                deviceNameProvider = { "Test" },
                onSessionExpired = { expiredFlow.tryEmit(Unit) },
            )
            val repo = AuthRepository(authApi, prefs, deviceNameProvider = { "Test" })
            val vm = createViewModel(vmStore) {
                SessionViewModel(
                    preferences = prefs,
                    authRepository = repo,
                    sessionExpiredEvents = expiredFlow,
                    pendingOidcCallback = oidcFlow,
                    consumeOidcCallback = { oidcFlow.value = null },
                    onPrivacyModeUpdated = {},
                    onLocalRemindersChanged = {},
                    onSessionActive = {},
                    onSessionEnded = {},
                )
            }

            awaitCondition {
                val r = vm.uiState.value.route
                r is SessionRoute.Auth && !r.isBusy
            }
            val requestsBefore = server.requestCount

            // Unsolicited OIDC callback without markOidcLoginStarted() must be ignored.
            oidcFlow.value = OidcCallbackResult.Success("forged-code")
            awaitCondition { oidcFlow.value == null }
            Thread.sleep(100)

            assertTrue(vm.uiState.value.route is SessionRoute.Auth)
            assertEquals(requestsBefore, server.requestCount)
        } finally {
            vmStore.clear()
            testDispatcher.scheduler.runCurrent()
            dsScope.coroutineContext[Job]?.cancelAndJoin()
        }
    }

    @Test
    fun coldStartOfflineWithCachedProfileEntersAuthenticatedRespectingBiometricLock() = runTest(testDispatcher) {
        val dsScope = CoroutineScope(Dispatchers.IO + SupervisorJob())
        val vmStore = ViewModelStore()
        try {
            val prefs = createPreferences(dsScope)
            val baseUrl = server.url("/").toString().trimEnd('/')
            server.shutdown() // Ensure ServerUnreachable (IOException)

            prefs.saveServerConfig(ServerConfig(baseUrl, allowLanHttp = true))
            prefs.saveTokens(SessionTokens("cached-access", "cached-refresh"))
            prefs.saveCachedUserProfile(SAMPLE_PROFILE)
            prefs.setBiometricLockEnabled(true)

            val expiredFlow = MutableSharedFlow<Unit>(extraBufferCapacity = 1)
            val oidcFlow = MutableStateFlow<OidcCallbackResult?>(null)
            val activeCount = AtomicInteger(0)
            val authApi = RecuraNetworkFactory.createAuthApi(
                serverConfigProvider = prefs,
                tokenStore = prefs,
                deviceNameProvider = { "Test" },
                onSessionExpired = { expiredFlow.tryEmit(Unit) },
            )
            val repo = AuthRepository(authApi, prefs, deviceNameProvider = { "Test" })
            val vm = createViewModel(vmStore) {
                SessionViewModel(
                    preferences = prefs,
                    authRepository = repo,
                    sessionExpiredEvents = expiredFlow,
                    pendingOidcCallback = oidcFlow,
                    consumeOidcCallback = { oidcFlow.value = null },
                    onPrivacyModeUpdated = {},
                    onLocalRemindersChanged = {},
                    onSessionActive = { activeCount.incrementAndGet() },
                    onSessionEnded = {},
                )
            }

            awaitCondition { vm.uiState.value.route is SessionRoute.Authenticated }
            val route = vm.uiState.value.route as SessionRoute.Authenticated
            assertEquals(SAMPLE_PROFILE.email, route.user.email)
            assertTrue(route.isBiometricLocked)
            assertEquals(1, activeCount.get())
        } finally {
            vmStore.clear()
            testDispatcher.scheduler.runCurrent()
            dsScope.coroutineContext[Job]?.cancelAndJoin()
        }
    }

    @Test
    fun sessionExpiredEventClearsSessionAndTransitionsToAuthWithError() = runTest(testDispatcher) {
        val dsScope = CoroutineScope(Dispatchers.IO + SupervisorJob())
        val vmStore = ViewModelStore()
        try {
            val prefs = createPreferences(dsScope)
            val baseUrl = server.url("/").toString().trimEnd('/')
            prefs.saveServerConfig(ServerConfig(baseUrl, allowLanHttp = true))
            prefs.saveTokens(SessionTokens("valid-access", "valid-refresh"))

            server.enqueue(MockResponse().setResponseCode(200).setBody(SAMPLE_PROFILE_JSON))
            server.enqueue(
                MockResponse()
                    .setResponseCode(200)
                    .setBody("""{"allowRegistration":true,"passwordResetEnabled":false}"""),
            )
            server.enqueue(MockResponse().setResponseCode(200).setBody("[]"))

            val expiredFlow = MutableSharedFlow<Unit>(extraBufferCapacity = 1)
            val oidcFlow = MutableStateFlow<OidcCallbackResult?>(null)
            val endedCount = AtomicInteger(0)
            val authApi = RecuraNetworkFactory.createAuthApi(
                serverConfigProvider = prefs,
                tokenStore = prefs,
                deviceNameProvider = { "Test" },
                onSessionExpired = { expiredFlow.tryEmit(Unit) },
            )
            val repo = AuthRepository(authApi, prefs, deviceNameProvider = { "Test" })
            val vm = createViewModel(vmStore) {
                SessionViewModel(
                    preferences = prefs,
                    authRepository = repo,
                    sessionExpiredEvents = expiredFlow,
                    pendingOidcCallback = oidcFlow,
                    consumeOidcCallback = { oidcFlow.value = null },
                    onPrivacyModeUpdated = {},
                    onLocalRemindersChanged = {},
                    onSessionActive = {},
                    onSessionEnded = { endedCount.incrementAndGet() },
                )
            }

            awaitCondition { vm.uiState.value.route is SessionRoute.Authenticated }

            expiredFlow.tryEmit(Unit)

            awaitCondition {
                val r = vm.uiState.value.route
                r is SessionRoute.Auth && !r.isBusy
            }
            val authRoute = vm.uiState.value.route as SessionRoute.Auth
            assertEquals(AuthError.SessionExpired, authRoute.error)
            assertNull(prefs.currentTokens())
            assertEquals(1, endedCount.get())
        } finally {
            vmStore.clear()
            testDispatcher.scheduler.runCurrent()
            dsScope.coroutineContext[Job]?.cancelAndJoin()
        }
    }

    private fun createViewModel(
        store: ViewModelStore,
        builder: () -> SessionViewModel,
    ): SessionViewModel {
        val factory = object : ViewModelProvider.Factory {
            @Suppress("UNCHECKED_CAST")
            override fun <T : ViewModel> create(modelClass: Class<T>): T = builder() as T
        }
        return ViewModelProvider(store, factory)[SessionViewModel::class.java]
    }

    private fun createPreferences(scope: kotlinx.coroutines.CoroutineScope): AppPreferences {
        val file = File(tempFolder.newFolder(), "test_prefs.preferences_pb")
        val dataStore = PreferenceDataStoreFactory.create(
            scope = scope,
            produceFile = { file },
        )
        return AppPreferences(dataStore, FakeSecretCipher())
    }

    private fun awaitCondition(timeoutMs: Long = 3_000, predicate: () -> Boolean) {
        val deadline = System.currentTimeMillis() + timeoutMs
        while (System.currentTimeMillis() < deadline) {
            testDispatcher.scheduler.runCurrent()
            if (predicate()) return
            Thread.sleep(20)
        }
        testDispatcher.scheduler.runCurrent()
        assertTrue("Condition was not satisfied within ${timeoutMs}ms", predicate())
    }

    private class FakeSecretCipher : SecretCipher {
        override fun encrypt(plainText: String): String = "enc:$plainText"
        override fun decrypt(cipherText: String): String? =
            if (cipherText.startsWith("enc:")) cipherText.removePrefix("enc:") else null
    }

    private companion object {
        val SAMPLE_PROFILE = UserProfileDto(
            id = "01940000-0000-7000-8000-000000000001",
            email = "user@example.com",
            baseCurrency = "PLN",
            timezone = "Europe/Warsaw",
            locale = "pl",
            notifyTimeLocal = "09:00:00",
            createdAt = "2026-12-25T20:00:00Z",
            updatedAt = "2026-12-25T20:00:00Z",
            isAdmin = false,
        )

        val SAMPLE_PROFILE_JSON = """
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
        """.trimIndent()
    }
}
