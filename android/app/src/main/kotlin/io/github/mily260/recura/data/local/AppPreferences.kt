package io.github.mily260.recura.data.local

import android.content.Context
import androidx.datastore.core.DataStore
import androidx.datastore.preferences.core.Preferences
import androidx.datastore.preferences.core.booleanPreferencesKey
import androidx.datastore.preferences.core.edit
import androidx.datastore.preferences.core.stringPreferencesKey
import androidx.datastore.preferences.preferencesDataStore
import io.github.mily260.recura.data.remote.RecuraJson
import io.github.mily260.recura.data.remote.UserProfileDto
import io.github.mily260.recura.data.security.SecretCipher
import io.github.mily260.recura.ui.theme.ThemeMode
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.runBlocking
import java.util.concurrent.atomic.AtomicReference

private val Context.recuraDataStore: DataStore<Preferences> by preferencesDataStore(name = "recura_prefs")

data class ServerConfig(
    val baseUrl: String,
    val allowLanHttp: Boolean,
)

data class SessionTokens(
    val accessToken: String,
    val refreshToken: String,
)

data class AppSettingsSnapshot(
    val serverConfig: ServerConfig?,
    val themeMode: ThemeMode,
    val privacyMode: Boolean,
    val biometricLockEnabled: Boolean,
    val localRemindersEnabled: Boolean,
    val notifyTimeLocal: String,
)

fun interface ServerConfigProvider {
    fun currentServerConfig(): ServerConfig?
}

interface SessionTokenStore {
    fun currentTokens(): SessionTokens?
    fun saveTokens(tokens: SessionTokens)
    fun clearTokens()
}

class AppPreferences(
    private val dataStore: DataStore<Preferences>,
    private val cipher: SecretCipher,
) : ServerConfigProvider, SessionTokenStore {

    constructor(context: Context, cipher: SecretCipher) : this(context.recuraDataStore, cipher)

    private val cachedServer = AtomicReference<ServerConfig?>(null)
    private val cachedTokens = AtomicReference<SessionTokens?>(null)
    @Volatile
    private var hydrated = false

    val settingsFlow: Flow<AppSettingsSnapshot> = dataStore.data.map { prefs ->
        val url = prefs[KEY_SERVER_URL]
        val allowLan = prefs[KEY_ALLOW_LAN_HTTP] ?: false
        val server = if (url.isNullOrBlank()) null else ServerConfig(url, allowLan)
        cachedServer.set(server)
        AppSettingsSnapshot(
            serverConfig = server,
            themeMode = prefs[KEY_THEME_MODE]?.let { name ->
                ThemeMode.entries.firstOrNull { it.name == name }
            } ?: ThemeMode.System,
            privacyMode = prefs[KEY_PRIVACY_MODE] ?: false,
            biometricLockEnabled = prefs[KEY_BIOMETRIC_LOCK] ?: false,
            localRemindersEnabled = prefs[KEY_LOCAL_REMINDERS] ?: false,
            notifyTimeLocal = prefs[KEY_NOTIFY_TIME_LOCAL] ?: DEFAULT_NOTIFY_TIME,
        )
    }

    suspend fun hydrate(): AppSettingsSnapshot {
        val prefs = dataStore.data.first()
        val url = prefs[KEY_SERVER_URL]
        val allowLan = prefs[KEY_ALLOW_LAN_HTTP] ?: false
        val server = if (url.isNullOrBlank()) null else ServerConfig(url, allowLan)
        cachedServer.set(server)

        val encAccess = prefs[KEY_ACCESS_TOKEN]
        val encRefresh = prefs[KEY_REFRESH_TOKEN]
        val access = encAccess?.let(cipher::decrypt)
        val refresh = encRefresh?.let(cipher::decrypt)
        if (!access.isNullOrBlank() && !refresh.isNullOrBlank()) {
            cachedTokens.set(SessionTokens(access, refresh))
        } else {
            cachedTokens.set(null)
            if (encAccess != null || encRefresh != null) {
                clearStoredTokenKeys()
            }
        }
        hydrated = true
        return AppSettingsSnapshot(
            serverConfig = server,
            themeMode = prefs[KEY_THEME_MODE]?.let { name ->
                ThemeMode.entries.firstOrNull { it.name == name }
            } ?: ThemeMode.System,
            privacyMode = prefs[KEY_PRIVACY_MODE] ?: false,
            biometricLockEnabled = prefs[KEY_BIOMETRIC_LOCK] ?: false,
            localRemindersEnabled = prefs[KEY_LOCAL_REMINDERS] ?: false,
            notifyTimeLocal = prefs[KEY_NOTIFY_TIME_LOCAL] ?: DEFAULT_NOTIFY_TIME,
        )
    }

    suspend fun getServerConfig(): ServerConfig? {
        if (!hydrated) {
            hydrate()
        }
        return cachedServer.get()
    }

    suspend fun getTokens(): SessionTokens? {
        if (!hydrated) {
            hydrate()
        }
        return cachedTokens.get()
    }

    override fun currentServerConfig(): ServerConfig? {
        if (!hydrated) {
            runBlocking { hydrate() }
        }
        return cachedServer.get()
    }

    override fun currentTokens(): SessionTokens? {
        if (!hydrated) {
            runBlocking { hydrate() }
        }
        return cachedTokens.get()
    }

    override fun saveTokens(tokens: SessionTokens) {
        val encAccess = cipher.encrypt(tokens.accessToken) ?: return
        val encRefresh = cipher.encrypt(tokens.refreshToken) ?: return
        runBlocking {
            dataStore.edit { prefs ->
                prefs[KEY_ACCESS_TOKEN] = encAccess
                prefs[KEY_REFRESH_TOKEN] = encRefresh
            }
        }
        cachedTokens.set(tokens)
    }

    override fun clearTokens() {
        cachedTokens.set(null)
        runBlocking { clearStoredTokenKeys() }
    }

    suspend fun saveCachedUserProfile(profile: UserProfileDto) {
        val json = RecuraJson.encodeToString(profile)
        dataStore.edit { prefs ->
            prefs[KEY_CACHED_USER_PROFILE] = json
        }
    }

    suspend fun loadCachedUserProfile(): UserProfileDto? {
        val raw = dataStore.data.first()[KEY_CACHED_USER_PROFILE] ?: return null
        return runCatching { RecuraJson.decodeFromString<UserProfileDto>(raw) }.getOrNull()
    }

    suspend fun saveServerConfig(config: ServerConfig) {
        cachedServer.set(config)
        dataStore.edit { prefs ->
            prefs[KEY_SERVER_URL] = config.baseUrl
            prefs[KEY_ALLOW_LAN_HTTP] = config.allowLanHttp
        }
    }

    suspend fun clearServerConfig() {
        cachedServer.set(null)
        dataStore.edit { prefs ->
            prefs.remove(KEY_SERVER_URL)
            prefs.remove(KEY_ALLOW_LAN_HTTP)
        }
    }

    suspend fun setThemeMode(mode: ThemeMode) {
        dataStore.edit { prefs -> prefs[KEY_THEME_MODE] = mode.name }
    }

    suspend fun setPrivacyMode(enabled: Boolean) {
        dataStore.edit { prefs -> prefs[KEY_PRIVACY_MODE] = enabled }
    }

    suspend fun setBiometricLockEnabled(enabled: Boolean) {
        dataStore.edit { prefs -> prefs[KEY_BIOMETRIC_LOCK] = enabled }
    }

    suspend fun setLocalRemindersEnabled(enabled: Boolean) {
        dataStore.edit { prefs -> prefs[KEY_LOCAL_REMINDERS] = enabled }
    }

    suspend fun setNotifyTimeLocal(notifyTimeLocal: String) {
        dataStore.edit { prefs -> prefs[KEY_NOTIFY_TIME_LOCAL] = notifyTimeLocal }
    }

    private suspend fun clearStoredTokenKeys() {
        dataStore.edit { prefs ->
            prefs.remove(KEY_ACCESS_TOKEN)
            prefs.remove(KEY_REFRESH_TOKEN)
            prefs.remove(KEY_CACHED_USER_PROFILE)
        }
    }

    private companion object {
        val KEY_SERVER_URL = stringPreferencesKey("server_url")
        val KEY_ALLOW_LAN_HTTP = booleanPreferencesKey("allow_lan_http")
        val KEY_THEME_MODE = stringPreferencesKey("theme_mode")
        val KEY_PRIVACY_MODE = booleanPreferencesKey("privacy_mode")
        val KEY_BIOMETRIC_LOCK = booleanPreferencesKey("biometric_lock")
        val KEY_LOCAL_REMINDERS = booleanPreferencesKey("local_reminders")
        val KEY_NOTIFY_TIME_LOCAL = stringPreferencesKey("notify_time_local")
        val KEY_ACCESS_TOKEN = stringPreferencesKey("enc_access_token")
        val KEY_REFRESH_TOKEN = stringPreferencesKey("enc_refresh_token")
        val KEY_CACHED_USER_PROFILE = stringPreferencesKey("cached_user_profile_json")
        const val DEFAULT_NOTIFY_TIME = "09:00:00"
    }
}
