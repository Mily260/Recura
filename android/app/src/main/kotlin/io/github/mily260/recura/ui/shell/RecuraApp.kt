package io.github.mily260.recura.ui.shell

import android.content.res.Configuration
import androidx.activity.compose.BackHandler
import androidx.annotation.DrawableRes
import androidx.annotation.StringRes
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FloatingActionButton
import androidx.compose.material3.FloatingActionButtonDefaults
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.NavigationBarItemDefaults
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.material3.TopAppBar
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.tooling.preview.Preview
import androidx.compose.ui.unit.dp
import io.github.mily260.recura.R
import io.github.mily260.recura.data.remote.CategoryRequestDto
import io.github.mily260.recura.data.remote.CreateApiTokenRequestDto
import io.github.mily260.recura.data.remote.CreateManualPaymentRecordRequestDto
import io.github.mily260.recura.data.remote.NotificationSummaryPreferencesDto
import io.github.mily260.recura.data.remote.PaymentMethodRequestDto
import io.github.mily260.recura.data.remote.SubscriptionRequestDto
import io.github.mily260.recura.data.remote.SubscriptionShareInputDto
import io.github.mily260.recura.data.remote.UpdateBudgetsRequestDto
import io.github.mily260.recura.data.remote.UpdateNotificationChannelRequestDto
import io.github.mily260.recura.data.remote.UpdatePaymentRecordRequestDto
import io.github.mily260.recura.data.remote.UpdateProfileRequestDto
import io.github.mily260.recura.data.remote.UpsertNotificationChannelRequestDto
import io.github.mily260.recura.data.remote.UpsertOidcProviderRequestDto
import io.github.mily260.recura.data.remote.UserProfileDto
import io.github.mily260.recura.domain.SubscriptionSort
import io.github.mily260.recura.ui.analytics.AnalyticsPeriodMode
import io.github.mily260.recura.ui.analytics.AnalyticsScreen
import io.github.mily260.recura.ui.analytics.AnalyticsUiState
import io.github.mily260.recura.ui.calendar.CalendarScreen
import io.github.mily260.recura.ui.calendar.CalendarUiState
import io.github.mily260.recura.ui.ledger.DashboardScreen
import io.github.mily260.recura.ui.ledger.LedgerUiState
import io.github.mily260.recura.ui.ledger.SubscriptionDetailScreen
import io.github.mily260.recura.ui.ledger.SubscriptionFormScreen
import io.github.mily260.recura.ui.ledger.SubscriptionsScreen
import io.github.mily260.recura.ui.settings.ApiTokensSettingsScreen
import io.github.mily260.recura.ui.settings.CategoriesSettingsScreen
import io.github.mily260.recura.ui.settings.DataPortabilitySettingsScreen
import io.github.mily260.recura.ui.settings.NotificationsSettingsScreen
import io.github.mily260.recura.ui.settings.OidcAdminSettingsScreen
import io.github.mily260.recura.ui.settings.PaymentMethodsSettingsScreen
import io.github.mily260.recura.ui.settings.ProfileSettingsScreen
import io.github.mily260.recura.ui.settings.SettingsDestination
import io.github.mily260.recura.ui.settings.SettingsHubScreen
import io.github.mily260.recura.ui.settings.SettingsUiState
import io.github.mily260.recura.ui.theme.RecuraTheme
import io.github.mily260.recura.ui.theme.ThemeMode
import java.io.InputStream
import java.time.LocalDate

enum class RecuraTab(
    @StringRes val labelRes: Int,
    @DrawableRes val iconRes: Int,
) {
    Dashboard(R.string.nav_dashboard, R.drawable.ic_tab_dashboard),
    Subscriptions(R.string.nav_subscriptions, R.drawable.ic_tab_subscriptions),
    Calendar(R.string.nav_calendar, R.drawable.ic_tab_calendar),
    Reports(R.string.nav_reports, R.drawable.ic_tab_reports),
    Settings(R.string.nav_settings, R.drawable.ic_tab_settings),
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun RecuraApp(
    user: UserProfileDto,
    serverUrl: String,
    themeMode: ThemeMode,
    privacyMode: Boolean,
    biometricAvailable: Boolean,
    biometricLockEnabled: Boolean,
    localRemindersEnabled: Boolean,
    ledgerState: LedgerUiState,
    calendarState: CalendarUiState,
    analyticsState: AnalyticsUiState,
    settingsState: SettingsUiState,
    onRefreshLedger: () -> Unit,
    onSearchQueryChange: (String) -> Unit,
    onStatusFilterChange: (String?) -> Unit,
    onCategoryFilterChange: (String?) -> Unit,
    onPaymentMethodFilterChange: (String?) -> Unit,
    onCurrencyFilterChange: (String?) -> Unit,
    onUnderReviewOnlyChange: (Boolean) -> Unit,
    onOpenUnderReviewFilter: () -> Unit,
    onSortChange: (SubscriptionSort) -> Unit,
    onToggleWhatIfMode: () -> Unit,
    onToggleWhatIfSelection: (String) -> Unit,
    onBulkFlagSelected: () -> Unit,
    onBulkCancelSelected: () -> Unit,
    onConfirmUsageCheck: (String) -> Unit,
    onToggleFlagged: (String, Boolean) -> Unit,
    onMarkSettlementPaid: (String, Boolean) -> Unit,
    onSaveSubscriptionShares: (String, List<SubscriptionShareInputDto>) -> Unit,
    onCreateManualPaymentRecord: (CreateManualPaymentRecordRequestDto) -> Unit,
    onUpdatePaymentRecord: (String, String, UpdatePaymentRecordRequestDto) -> Unit,
    onDeleteManualPaymentRecord: (String, String) -> Unit,
    onOpenSubscription: (String) -> Unit,
    onCloseSubscription: () -> Unit,
    onOpenCreateSubscription: () -> Unit,
    onOpenEditSubscription: () -> Unit,
    onCloseEditor: () -> Unit,
    onSaveSubscription: (SubscriptionRequestDto) -> Unit,
    onTogglePauseResume: () -> Unit,
    onDeleteSubscription: (String) -> Unit,
    onRefreshCalendar: () -> Unit,
    onPreviousMonth: () -> Unit,
    onNextMonth: () -> Unit,
    onSelectCalendarDate: (LocalDate?) -> Unit,
    onOpenFeedDialog: () -> Unit,
    onCloseFeedDialog: () -> Unit,
    onCreateOrRotateFeed: () -> Unit,
    onDisableFeed: () -> Unit,
    onAnalyticsModeChange: (AnalyticsPeriodMode) -> Unit,
    onAnalyticsPreviousPeriod: () -> Unit,
    onAnalyticsNextPeriod: () -> Unit,
    onRefreshAnalytics: () -> Unit,
    onSendWrappedNow: () -> Unit,
    onOpenSettingsDestination: (SettingsDestination) -> Unit,
    onBackToSettingsHub: () -> Unit,
    onSaveProfile: (UpdateProfileRequestDto, String, (UserProfileDto) -> Unit) -> Unit,
    onUserUpdated: (UserProfileDto) -> Unit,
    onSaveCategory: (String?, CategoryRequestDto) -> Unit,
    onDeleteCategory: (String) -> Unit,
    onSaveBudgets: (UpdateBudgetsRequestDto, String) -> Unit,
    onSavePaymentMethod: (String?, PaymentMethodRequestDto) -> Unit,
    onDeletePaymentMethod: (String) -> Unit,
    onUpdateSummaryPreferences: (NotificationSummaryPreferencesDto) -> Unit,
    onUpsertNotificationChannel: (UpsertNotificationChannelRequestDto) -> Unit,
    onUpdateNotificationChannel: (String, UpdateNotificationChannelRequestDto) -> Unit,
    onDeleteNotificationChannel: (String) -> Unit,
    onTestNotificationChannel: (String) -> Unit,
    onCreateApiToken: (CreateApiTokenRequestDto) -> Unit,
    onRevokeApiToken: (String) -> Unit,
    onSaveOidcProvider: (String?, UpsertOidcProviderRequestDto) -> Unit,
    onDeleteOidcProvider: (String) -> Unit,
    onExportJsonToUri: ((InputStream) -> Boolean, String, String) -> Unit,
    onExportCsvToUri: (String, (InputStream) -> Boolean, String, String) -> Unit,
    onImportJson: (String) -> Unit,
    onThemeModeChange: (ThemeMode) -> Unit,
    onPrivacyModeChange: (Boolean) -> Unit,
    onBiometricLockChange: (Boolean) -> Unit,
    onLocalRemindersChange: (Boolean) -> Unit,
    onSignOut: () -> Unit,
    onChangeServer: () -> Unit,
    modifier: Modifier = Modifier,
) {
    var currentTab by rememberSaveable { mutableStateOf(RecuraTab.Dashboard) }
    val settingsHubScrollState = rememberScrollState()
    val colors = RecuraTheme.colors
    val editorState = ledgerState.editor
    val selectedSubscription = ledgerState.selectedSubscription
    val detailState = ledgerState.detail
    val showingEditor = editorState != null
    val showingDetail = !showingEditor && selectedSubscription != null && detailState != null
    val showingSettingsSub = !showingEditor && !showingDetail &&
        currentTab == RecuraTab.Settings && settingsState.destination != SettingsDestination.Hub
    val showingSubScreen = showingEditor || showingDetail || showingSettingsSub

    when {
        showingEditor -> BackHandler(onBack = onCloseEditor)
        showingDetail -> BackHandler(onBack = onCloseSubscription)
        showingSettingsSub -> BackHandler(onBack = onBackToSettingsHub)
    }

    Scaffold(
        modifier = modifier.fillMaxSize(),
        containerColor = colors.background,
        topBar = {
            Column {
                TopAppBar(
                    colors = TopAppBarDefaults.topAppBarColors(
                        containerColor = colors.background,
                        titleContentColor = colors.text,
                        actionIconContentColor = colors.textSecondary,
                        navigationIconContentColor = colors.text,
                    ),
                    navigationIcon = {
                        if (showingSubScreen) {
                            IconButton(
                                onClick = {
                                    when {
                                        showingEditor -> onCloseEditor()
                                        showingDetail -> onCloseSubscription()
                                        showingSettingsSub -> onBackToSettingsHub()
                                    }
                                },
                            ) {
                                Icon(
                                    painter = painterResource(R.drawable.ic_back),
                                    contentDescription = stringResource(R.string.detail_back),
                                )
                            }
                        }
                    },
                    title = {
                        when {
                            editorState != null -> {
                                Text(
                                    text = stringResource(
                                        if (editorState.editingSubscription == null) {
                                            R.string.form_add_title
                                        } else {
                                            R.string.form_edit_title
                                        },
                                    ),
                                    style = MaterialTheme.typography.titleMedium,
                                    color = colors.text,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis,
                                )
                            }
                            selectedSubscription != null && detailState != null -> {
                                Text(
                                    text = selectedSubscription.name,
                                    style = MaterialTheme.typography.titleMedium,
                                    color = colors.text,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis,
                                )
                            }
                            showingSettingsSub -> {
                                Text(
                                    text = settingsDestinationTitle(settingsState.destination),
                                    style = MaterialTheme.typography.titleMedium,
                                    color = colors.text,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis,
                                )
                            }
                            else -> {
                                Row(verticalAlignment = Alignment.CenterVertically) {
                                    Box(
                                        modifier = Modifier
                                            .size(30.dp)
                                            .border(
                                                width = 1.dp,
                                                color = colors.accent.copy(alpha = 0.55f),
                                                shape = RoundedCornerShape(8.dp),
                                            )
                                            .background(
                                                color = colors.accentSoft,
                                                shape = RoundedCornerShape(8.dp),
                                            ),
                                        contentAlignment = Alignment.Center,
                                    ) {
                                        Icon(
                                            painter = painterResource(R.drawable.ic_recura_monogram),
                                            contentDescription = stringResource(R.string.cd_brand_logo),
                                            tint = colors.accent,
                                            modifier = Modifier.size(18.dp),
                                        )
                                    }
                                    Spacer(modifier = Modifier.width(10.dp))
                                    Text(
                                        text = stringResource(R.string.app_name),
                                        style = MaterialTheme.typography.headlineSmall,
                                        color = colors.text,
                                    )
                                }
                            }
                        }
                    },
                    actions = {
                        if (!showingEditor && !showingSettingsSub) {
                            IconButton(onClick = { onPrivacyModeChange(!privacyMode) }) {
                                Icon(
                                    painter = painterResource(
                                        if (privacyMode) R.drawable.ic_eye_off else R.drawable.ic_eye,
                                    ),
                                    contentDescription = stringResource(
                                        if (privacyMode) {
                                            R.string.action_privacy_mode_show
                                        } else {
                                            R.string.action_privacy_mode_hide
                                        },
                                    ),
                                )
                            }
                        }
                    },
                )
                HorizontalDivider(thickness = 1.dp, color = colors.border)
            }
        },
        floatingActionButton = {
            if (!showingSubScreen && (currentTab == RecuraTab.Dashboard || currentTab == RecuraTab.Subscriptions)) {
                FloatingActionButton(
                    onClick = onOpenCreateSubscription,
                    containerColor = colors.accent,
                    contentColor = MaterialTheme.colorScheme.onPrimary,
                    shape = RoundedCornerShape(16.dp),
                    elevation = FloatingActionButtonDefaults.elevation(
                        defaultElevation = 0.dp,
                        pressedElevation = 0.dp,
                    ),
                ) {
                    Icon(
                        painter = painterResource(R.drawable.ic_add),
                        contentDescription = stringResource(R.string.action_add_subscription),
                    )
                }
            }
        },
        bottomBar = {
            if (!showingSubScreen) {
                Column {
                    HorizontalDivider(thickness = 1.dp, color = colors.border)
                    NavigationBar(
                        containerColor = colors.surface,
                        tonalElevation = 0.dp,
                    ) {
                        RecuraTab.entries.forEach { tab ->
                            val selected = tab == currentTab
                            NavigationBarItem(
                                selected = selected,
                                onClick = { currentTab = tab },
                                icon = {
                                    Icon(
                                        painter = painterResource(tab.iconRes),
                                        contentDescription = stringResource(tab.labelRes),
                                        modifier = Modifier.size(22.dp),
                                    )
                                },
                                label = {
                                    Text(
                                        text = stringResource(tab.labelRes),
                                        style = MaterialTheme.typography.labelSmall,
                                        maxLines = 1,
                                        softWrap = false,
                                        overflow = TextOverflow.Ellipsis,
                                    )
                                },
                                colors = NavigationBarItemDefaults.colors(
                                    selectedIconColor = colors.accent,
                                    selectedTextColor = colors.accent,
                                    indicatorColor = colors.accentSoft,
                                    unselectedIconColor = colors.textSecondary,
                                    unselectedTextColor = colors.textSecondary,
                                ),
                            )
                        }
                    }
                }
            }
        },
    ) { innerPadding ->
        Box(
            modifier = Modifier
                .fillMaxSize()
                .padding(innerPadding),
        ) {
            when {
                editorState != null -> {
                    SubscriptionFormScreen(
                        editorState = editorState,
                        defaultCurrency = user.baseCurrency,
                        categories = ledgerState.categories,
                        paymentMethods = ledgerState.paymentMethods,
                        budgetSummary = ledgerState.dashboardBundle?.dashboard?.budgetSummary,
                        serverUrl = serverUrl,
                        onSave = onSaveSubscription,
                    )
                }
                selectedSubscription != null && detailState != null -> {
                    SubscriptionDetailScreen(
                        subscription = selectedSubscription,
                        detailState = detailState,
                        serverUrl = serverUrl,
                        privacyMode = privacyMode,
                        onEdit = onOpenEditSubscription,
                        onTogglePauseResume = onTogglePauseResume,
                        onConfirmUsageCheck = { onConfirmUsageCheck(selectedSubscription.id) },
                        onToggleFlagged = {
                            onToggleFlagged(selectedSubscription.id, !selectedSubscription.isUnderReview)
                        },
                        onMarkSettlementPaid = onMarkSettlementPaid,
                        onSaveShares = { shares -> onSaveSubscriptionShares(selectedSubscription.id, shares) },
                        onCreateManualPayment = onCreateManualPaymentRecord,
                        onUpdatePaymentRecord = { recordId, req ->
                            onUpdatePaymentRecord(recordId, selectedSubscription.id, req)
                        },
                        onDeletePaymentRecord = { recordId ->
                            onDeleteManualPaymentRecord(recordId, selectedSubscription.id)
                        },
                        onDeleteConfirmed = { onDeleteSubscription(selectedSubscription.id) },
                    )
                }
                else -> {
                    when (currentTab) {
                        RecuraTab.Dashboard -> DashboardScreen(
                            state = ledgerState,
                            baseCurrencyFallback = user.baseCurrency,
                            serverUrl = serverUrl,
                            privacyMode = privacyMode,
                            onRefresh = onRefreshLedger,
                            onOpenSubscription = onOpenSubscription,
                            onOpenUnderReviewSubscriptions = {
                                onOpenUnderReviewFilter()
                                currentTab = RecuraTab.Subscriptions
                            },
                            onMarkSettlementPaid = onMarkSettlementPaid,
                        )
                        RecuraTab.Subscriptions -> SubscriptionsScreen(
                            state = ledgerState,
                            serverUrl = serverUrl,
                            privacyMode = privacyMode,
                            onRefresh = onRefreshLedger,
                            onSearchQueryChange = onSearchQueryChange,
                            onStatusFilterChange = onStatusFilterChange,
                            onCategoryFilterChange = onCategoryFilterChange,
                            onPaymentMethodFilterChange = onPaymentMethodFilterChange,
                            onCurrencyFilterChange = onCurrencyFilterChange,
                            onUnderReviewOnlyChange = onUnderReviewOnlyChange,
                            onSortChange = onSortChange,
                            onToggleWhatIfMode = onToggleWhatIfMode,
                            onToggleWhatIfSelection = onToggleWhatIfSelection,
                            onBulkFlagSelected = onBulkFlagSelected,
                            onBulkCancelSelected = onBulkCancelSelected,
                            onConfirmUsageCheck = onConfirmUsageCheck,
                            onToggleFlagged = onToggleFlagged,
                            onOpenSubscription = onOpenSubscription,
                        )
                        RecuraTab.Calendar -> CalendarScreen(
                            state = calendarState,
                            baseCurrencyFallback = user.baseCurrency,
                            serverUrl = serverUrl,
                            privacyMode = privacyMode,
                            onRefreshAll = onRefreshCalendar,
                            onPreviousMonth = onPreviousMonth,
                            onNextMonth = onNextMonth,
                            onSelectDate = onSelectCalendarDate,
                            onOpenSubscription = onOpenSubscription,
                            onOpenFeedDialog = onOpenFeedDialog,
                            onCloseFeedDialog = onCloseFeedDialog,
                            onCreateOrRotateFeed = onCreateOrRotateFeed,
                            onDisableFeed = onDisableFeed,
                        )
                        RecuraTab.Reports -> AnalyticsScreen(
                            state = analyticsState,
                            privacyMode = privacyMode,
                            onModeChange = onAnalyticsModeChange,
                            onPreviousPeriod = onAnalyticsPreviousPeriod,
                            onNextPeriod = onAnalyticsNextPeriod,
                            onRefresh = onRefreshAnalytics,
                            onSendSummaryNow = onSendWrappedNow,
                            onOpenSubscription = onOpenSubscription,
                        )
                        RecuraTab.Settings -> when (settingsState.destination) {
                            SettingsDestination.Hub -> SettingsHubScreen(
                                userEmail = user.email,
                                isAdmin = user.isAdmin,
                                serverUrl = serverUrl,
                                categoriesCount = ledgerState.categories.size,
                                paymentMethodsCount = ledgerState.paymentMethods.size,
                                themeMode = themeMode,
                                biometricAvailable = biometricAvailable,
                                biometricLockEnabled = biometricLockEnabled,
                                onOpenDestination = onOpenSettingsDestination,
                                onThemeModeChange = onThemeModeChange,
                                onBiometricLockChange = onBiometricLockChange,
                                onSignOut = onSignOut,
                                onChangeServer = onChangeServer,
                                scrollState = settingsHubScrollState,
                            )
                            SettingsDestination.Profile -> ProfileSettingsScreen(
                                user = user,
                                state = settingsState,
                                onSave = onSaveProfile,
                                onUserUpdated = onUserUpdated,
                            )
                            SettingsDestination.Categories -> CategoriesSettingsScreen(
                                categories = ledgerState.categories,
                                defaultCurrency = user.baseCurrency,
                                state = settingsState,
                                onSave = onSaveCategory,
                                onDelete = onDeleteCategory,
                                onSaveBudgets = onSaveBudgets,
                            )
                            SettingsDestination.PaymentMethods -> PaymentMethodsSettingsScreen(
                                paymentMethods = ledgerState.paymentMethods,
                                state = settingsState,
                                onSave = onSavePaymentMethod,
                                onDelete = onDeletePaymentMethod,
                            )
                            SettingsDestination.Notifications -> NotificationsSettingsScreen(
                                state = settingsState,
                                localRemindersEnabled = localRemindersEnabled,
                                onLocalRemindersChange = onLocalRemindersChange,
                                onUpdateSummaryPreferences = onUpdateSummaryPreferences,
                                onUpsertChannel = onUpsertNotificationChannel,
                                onUpdateChannel = onUpdateNotificationChannel,
                                onDeleteChannel = onDeleteNotificationChannel,
                                onTestChannel = onTestNotificationChannel,
                            )
                            SettingsDestination.ApiTokens -> ApiTokensSettingsScreen(
                                state = settingsState,
                                onCreateToken = onCreateApiToken,
                                onRevokeToken = onRevokeApiToken,
                            )
                            SettingsDestination.OidcAdmin -> OidcAdminSettingsScreen(
                                serverUrl = serverUrl,
                                state = settingsState,
                                onSaveProvider = onSaveOidcProvider,
                                onDeleteProvider = onDeleteOidcProvider,
                            )
                            SettingsDestination.DataPortability -> DataPortabilitySettingsScreen(
                                state = settingsState,
                                onExportJsonToUri = onExportJsonToUri,
                                onExportCsvToUri = onExportCsvToUri,
                                onImportJson = onImportJson,
                            )
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun settingsDestinationTitle(destination: SettingsDestination): String = when (destination) {
    SettingsDestination.Hub -> stringResource(R.string.settings_empty_title)
    SettingsDestination.Profile -> stringResource(R.string.settings_item_profile)
    SettingsDestination.Categories -> stringResource(R.string.settings_item_categories)
    SettingsDestination.PaymentMethods -> stringResource(R.string.settings_item_payment_methods)
    SettingsDestination.Notifications -> stringResource(R.string.settings_item_notifications)
    SettingsDestination.ApiTokens -> stringResource(R.string.settings_item_api_tokens)
    SettingsDestination.OidcAdmin -> stringResource(R.string.settings_item_oidc_admin)
    SettingsDestination.DataPortability -> stringResource(R.string.settings_item_data)
}

private val PreviewUser = UserProfileDto(
    id = "preview-user",
    email = "user@example.com",
    baseCurrency = "PLN",
    timezone = "Europe/Warsaw",
    locale = "pl",
    notifyTimeLocal = "09:00:00",
    createdAt = "2026-01-01T00:00:00Z",
    updatedAt = "2026-01-01T00:00:00Z",
    isAdmin = true,
)

@Preview(name = "Warm Ledger Light", showBackground = true, widthDp = 390, heightDp = 844)
@Composable
private fun RecuraAppLightPreview() {
    RecuraTheme(themeMode = ThemeMode.Light) {
        RecuraApp(
            user = PreviewUser,
            serverUrl = "https://recura.mojdom.pl",
            themeMode = ThemeMode.Light,
            privacyMode = false,
            biometricAvailable = true,
            biometricLockEnabled = false,
            localRemindersEnabled = true,
            ledgerState = LedgerUiState(),
            calendarState = CalendarUiState(),
            analyticsState = AnalyticsUiState(),
            settingsState = SettingsUiState(),
            onRefreshLedger = {},
            onSearchQueryChange = {},
            onStatusFilterChange = {},
            onCategoryFilterChange = {},
            onPaymentMethodFilterChange = {},
            onCurrencyFilterChange = {},
            onUnderReviewOnlyChange = {},
            onOpenUnderReviewFilter = {},
            onSortChange = {},
            onToggleWhatIfMode = {},
            onToggleWhatIfSelection = {},
            onBulkFlagSelected = {},
            onBulkCancelSelected = {},
            onConfirmUsageCheck = {},
            onToggleFlagged = { _, _ -> },
            onMarkSettlementPaid = { _, _ -> },
            onSaveSubscriptionShares = { _, _ -> },
            onCreateManualPaymentRecord = {},
            onUpdatePaymentRecord = { _, _, _ -> },
            onDeleteManualPaymentRecord = { _, _ -> },
            onOpenSubscription = {},
            onCloseSubscription = {},
            onOpenCreateSubscription = {},
            onOpenEditSubscription = {},
            onCloseEditor = {},
            onSaveSubscription = {},
            onTogglePauseResume = {},
            onDeleteSubscription = {},
            onRefreshCalendar = {},
            onPreviousMonth = {},
            onNextMonth = {},
            onSelectCalendarDate = {},
            onOpenFeedDialog = {},
            onCloseFeedDialog = {},
            onCreateOrRotateFeed = {},
            onDisableFeed = {},
            onAnalyticsModeChange = {},
            onAnalyticsPreviousPeriod = {},
            onAnalyticsNextPeriod = {},
            onRefreshAnalytics = {},
            onSendWrappedNow = {},
            onOpenSettingsDestination = {},
            onBackToSettingsHub = {},
            onSaveProfile = { _, _, _ -> },
            onUserUpdated = {},
            onSaveCategory = { _, _ -> },
            onDeleteCategory = {},
            onSaveBudgets = { _, _ -> },
            onSavePaymentMethod = { _, _ -> },
            onDeletePaymentMethod = {},
            onUpdateSummaryPreferences = {},
            onUpsertNotificationChannel = {},
            onUpdateNotificationChannel = { _, _ -> },
            onDeleteNotificationChannel = {},
            onTestNotificationChannel = {},
            onCreateApiToken = {},
            onRevokeApiToken = {},
            onSaveOidcProvider = { _, _ -> },
            onDeleteOidcProvider = {},
            onExportJsonToUri = { _, _, _ -> },
            onExportCsvToUri = { _, _, _, _ -> },
            onImportJson = {},
            onThemeModeChange = {},
            onPrivacyModeChange = {},
            onBiometricLockChange = {},
            onLocalRemindersChange = {},
            onSignOut = {},
            onChangeServer = {},
        )
    }
}

@Preview(
    name = "Warm Ledger Dark",
    showBackground = true,
    widthDp = 390,
    heightDp = 844,
    uiMode = Configuration.UI_MODE_NIGHT_YES,
)
@Composable
private fun RecuraAppDarkPreview() {
    RecuraTheme(themeMode = ThemeMode.Dark) {
        RecuraApp(
            user = PreviewUser,
            serverUrl = "https://recura.mojdom.pl",
            themeMode = ThemeMode.Dark,
            privacyMode = false,
            biometricAvailable = true,
            biometricLockEnabled = true,
            localRemindersEnabled = false,
            ledgerState = LedgerUiState(),
            calendarState = CalendarUiState(),
            analyticsState = AnalyticsUiState(),
            settingsState = SettingsUiState(),
            onRefreshLedger = {},
            onSearchQueryChange = {},
            onStatusFilterChange = {},
            onCategoryFilterChange = {},
            onPaymentMethodFilterChange = {},
            onCurrencyFilterChange = {},
            onUnderReviewOnlyChange = {},
            onOpenUnderReviewFilter = {},
            onSortChange = {},
            onToggleWhatIfMode = {},
            onToggleWhatIfSelection = {},
            onBulkFlagSelected = {},
            onBulkCancelSelected = {},
            onConfirmUsageCheck = {},
            onToggleFlagged = { _, _ -> },
            onMarkSettlementPaid = { _, _ -> },
            onSaveSubscriptionShares = { _, _ -> },
            onCreateManualPaymentRecord = {},
            onUpdatePaymentRecord = { _, _, _ -> },
            onDeleteManualPaymentRecord = { _, _ -> },
            onOpenSubscription = {},
            onCloseSubscription = {},
            onOpenCreateSubscription = {},
            onOpenEditSubscription = {},
            onCloseEditor = {},
            onSaveSubscription = {},
            onTogglePauseResume = {},
            onDeleteSubscription = {},
            onRefreshCalendar = {},
            onPreviousMonth = {},
            onNextMonth = {},
            onSelectCalendarDate = {},
            onOpenFeedDialog = {},
            onCloseFeedDialog = {},
            onCreateOrRotateFeed = {},
            onDisableFeed = {},
            onAnalyticsModeChange = {},
            onAnalyticsPreviousPeriod = {},
            onAnalyticsNextPeriod = {},
            onRefreshAnalytics = {},
            onSendWrappedNow = {},
            onOpenSettingsDestination = {},
            onBackToSettingsHub = {},
            onSaveProfile = { _, _, _ -> },
            onUserUpdated = {},
            onSaveCategory = { _, _ -> },
            onDeleteCategory = {},
            onSaveBudgets = { _, _ -> },
            onSavePaymentMethod = { _, _ -> },
            onDeletePaymentMethod = {},
            onUpdateSummaryPreferences = {},
            onUpsertNotificationChannel = {},
            onUpdateNotificationChannel = { _, _ -> },
            onDeleteNotificationChannel = {},
            onTestNotificationChannel = {},
            onCreateApiToken = {},
            onRevokeApiToken = {},
            onSaveOidcProvider = { _, _ -> },
            onDeleteOidcProvider = {},
            onExportJsonToUri = { _, _, _ -> },
            onExportCsvToUri = { _, _, _, _ -> },
            onImportJson = {},
            onThemeModeChange = {},
            onPrivacyModeChange = {},
            onBiometricLockChange = {},
            onLocalRemindersChange = {},
            onSignOut = {},
            onChangeServer = {},
        )
    }
}
