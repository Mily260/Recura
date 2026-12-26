package io.github.mily260.recura.ui.shell

import android.content.res.Configuration
import androidx.activity.compose.BackHandler
import androidx.annotation.DrawableRes
import androidx.annotation.StringRes
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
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
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Scaffold
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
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
import io.github.mily260.recura.data.remote.SubscriptionRequestDto
import io.github.mily260.recura.domain.SubscriptionSort
import io.github.mily260.recura.ui.calendar.CalendarScreen
import io.github.mily260.recura.ui.calendar.CalendarUiState
import io.github.mily260.recura.ui.ledger.DashboardScreen
import io.github.mily260.recura.ui.ledger.LedgerUiState
import io.github.mily260.recura.ui.ledger.SubscriptionDetailScreen
import io.github.mily260.recura.ui.ledger.SubscriptionFormScreen
import io.github.mily260.recura.ui.ledger.SubscriptionsScreen
import io.github.mily260.recura.ui.theme.RecuraMonoFont
import io.github.mily260.recura.ui.theme.RecuraTheme
import io.github.mily260.recura.ui.theme.ThemeMode
import java.time.LocalDate

enum class RecuraTab(
    @StringRes val labelRes: Int,
    @DrawableRes val iconRes: Int,
) {
    Dashboard(R.string.nav_dashboard, R.drawable.ic_tab_dashboard),
    Subscriptions(R.string.nav_subscriptions, R.drawable.ic_tab_subscriptions),
    Calendar(R.string.nav_calendar, R.drawable.ic_tab_calendar),
    Settings(R.string.nav_settings, R.drawable.ic_tab_settings),
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun RecuraApp(
    userEmail: String,
    baseCurrency: String,
    serverUrl: String,
    themeMode: ThemeMode,
    privacyMode: Boolean,
    biometricAvailable: Boolean,
    biometricLockEnabled: Boolean,
    ledgerState: LedgerUiState,
    calendarState: CalendarUiState,
    onRefreshLedger: () -> Unit,
    onSearchQueryChange: (String) -> Unit,
    onStatusFilterChange: (String?) -> Unit,
    onCategoryFilterChange: (String?) -> Unit,
    onPaymentMethodFilterChange: (String?) -> Unit,
    onCurrencyFilterChange: (String?) -> Unit,
    onSortChange: (SubscriptionSort) -> Unit,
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
    onThemeModeChange: (ThemeMode) -> Unit,
    onPrivacyModeChange: (Boolean) -> Unit,
    onBiometricLockChange: (Boolean) -> Unit,
    onSignOut: () -> Unit,
    onChangeServer: () -> Unit,
    modifier: Modifier = Modifier,
) {
    var currentTab by rememberSaveable { mutableStateOf(RecuraTab.Dashboard) }
    val colors = RecuraTheme.colors
    val editorState = ledgerState.editor
    val selectedSubscription = ledgerState.selectedSubscription
    val detailState = ledgerState.detail
    val showingEditor = editorState != null
    val showingDetail = !showingEditor && selectedSubscription != null && detailState != null
    val showingSubScreen = showingEditor || showingDetail

    if (showingEditor) {
        BackHandler(onBack = onCloseEditor)
    } else if (showingDetail) {
        BackHandler(onBack = onCloseSubscription)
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
                                    if (showingEditor) onCloseEditor() else onCloseSubscription()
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
                        if (!showingEditor) {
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
                        defaultCurrency = baseCurrency,
                        categories = ledgerState.categories,
                        paymentMethods = ledgerState.paymentMethods,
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
                        onDeleteConfirmed = { onDeleteSubscription(selectedSubscription.id) },
                    )
                }
                else -> {
                    when (currentTab) {
                        RecuraTab.Dashboard -> DashboardScreen(
                            state = ledgerState,
                            baseCurrencyFallback = baseCurrency,
                            serverUrl = serverUrl,
                            privacyMode = privacyMode,
                            onRefresh = onRefreshLedger,
                            onOpenSubscription = onOpenSubscription,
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
                            onSortChange = onSortChange,
                            onOpenSubscription = onOpenSubscription,
                        )
                        RecuraTab.Calendar -> CalendarScreen(
                            state = calendarState,
                            baseCurrencyFallback = baseCurrency,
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
                        RecuraTab.Settings -> SettingsShell(
                            userEmail = userEmail,
                            serverUrl = serverUrl,
                            themeMode = themeMode,
                            biometricAvailable = biometricAvailable,
                            biometricLockEnabled = biometricLockEnabled,
                            onThemeModeChange = onThemeModeChange,
                            onBiometricLockChange = onBiometricLockChange,
                            onSignOut = onSignOut,
                            onChangeServer = onChangeServer,
                            modifier = Modifier.padding(horizontal = 20.dp, vertical = 20.dp),
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun SettingsShell(
    userEmail: String,
    serverUrl: String,
    themeMode: ThemeMode,
    biometricAvailable: Boolean,
    biometricLockEnabled: Boolean,
    onThemeModeChange: (ThemeMode) -> Unit,
    onBiometricLockChange: (Boolean) -> Unit,
    onSignOut: () -> Unit,
    onChangeServer: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = RecuraTheme.colors
    val options = listOf(
        ThemeMode.System to R.string.theme_system,
        ThemeMode.Light to R.string.theme_light,
        ThemeMode.Dark to R.string.theme_dark,
    )

    Column(
        modifier = modifier
            .fillMaxWidth()
            .verticalScroll(rememberScrollState()),
        verticalArrangement = Arrangement.spacedBy(14.dp),
    ) {
        Text(
            text = stringResource(R.string.settings_empty_title),
            style = MaterialTheme.typography.headlineSmall,
            color = colors.text,
        )
        HorizontalDivider(thickness = 1.dp, color = colors.border)

        Text(
            text = stringResource(R.string.settings_account_section),
            style = MaterialTheme.typography.titleMedium,
            color = colors.text,
        )
        Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
            Text(
                text = stringResource(R.string.settings_signed_in_as),
                style = MaterialTheme.typography.labelMedium,
                color = colors.textMuted,
            )
            Text(
                text = userEmail,
                style = MaterialTheme.typography.bodyLarge,
                color = colors.text,
            )
            Spacer(modifier = Modifier.height(4.dp))
            Text(
                text = stringResource(R.string.settings_server_url_label),
                style = MaterialTheme.typography.labelMedium,
                color = colors.textMuted,
            )
            Text(
                text = serverUrl,
                fontFamily = RecuraMonoFont,
                style = MaterialTheme.typography.bodyMedium,
                color = colors.textSecondary,
            )
        }

        HorizontalDivider(thickness = 1.dp, color = colors.border)

        Text(
            text = stringResource(R.string.settings_theme_label),
            style = MaterialTheme.typography.titleMedium,
            color = colors.text,
        )
        SingleChoiceSegmentedButtonRow(modifier = Modifier.fillMaxWidth()) {
            options.forEachIndexed { index, (mode, labelRes) ->
                SegmentedButton(
                    selected = themeMode == mode,
                    onClick = { onThemeModeChange(mode) },
                    shape = SegmentedButtonDefaults.itemShape(index = index, count = options.size),
                    border = BorderStroke(1.dp, colors.borderStrong),
                    colors = SegmentedButtonDefaults.colors(
                        activeContainerColor = colors.accentSoft,
                        activeContentColor = colors.accent,
                        inactiveContainerColor = colors.surface,
                        inactiveContentColor = colors.textSecondary,
                    ),
                ) {
                    Text(
                        text = stringResource(labelRes),
                        style = MaterialTheme.typography.labelMedium,
                    )
                }
            }
        }

        HorizontalDivider(thickness = 1.dp, color = colors.border)

        Text(
            text = stringResource(R.string.settings_security_section),
            style = MaterialTheme.typography.titleMedium,
            color = colors.text,
        )
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.SpaceBetween,
        ) {
            Column(modifier = Modifier.weight(1f).padding(end = 12.dp)) {
                Text(
                    text = stringResource(R.string.settings_biometric_lock_title),
                    style = MaterialTheme.typography.bodyLarge,
                    color = colors.text,
                )
                Text(
                    text = stringResource(
                        if (biometricAvailable) {
                            R.string.settings_biometric_lock_subtitle
                        } else {
                            R.string.settings_biometric_unavailable
                        },
                    ),
                    style = MaterialTheme.typography.bodyMedium,
                    color = colors.textSecondary,
                )
            }
            Switch(
                checked = biometricLockEnabled && biometricAvailable,
                onCheckedChange = onBiometricLockChange,
                enabled = biometricAvailable,
                colors = SwitchDefaults.colors(checkedTrackColor = colors.accent),
            )
        }

        HorizontalDivider(thickness = 1.dp, color = colors.border)

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            OutlinedButton(
                onClick = onSignOut,
                border = BorderStroke(1.dp, colors.danger),
                shape = RoundedCornerShape(10.dp),
                modifier = Modifier
                    .weight(1f)
                    .height(48.dp),
            ) {
                Text(
                    text = stringResource(R.string.action_sign_out),
                    color = colors.danger,
                )
            }
            OutlinedButton(
                onClick = onChangeServer,
                border = BorderStroke(1.dp, colors.borderStrong),
                shape = RoundedCornerShape(10.dp),
                modifier = Modifier
                    .weight(1f)
                    .height(48.dp),
            ) {
                Text(
                    text = stringResource(R.string.action_change_server),
                    color = colors.text,
                )
            }
        }

        Text(
            text = stringResource(R.string.settings_empty_body),
            style = MaterialTheme.typography.bodyMedium,
            color = colors.textMuted,
        )
    }
}

@Preview(name = "Warm Ledger Light", showBackground = true, widthDp = 390, heightDp = 844)
@Composable
private fun RecuraAppLightPreview() {
    RecuraTheme(themeMode = ThemeMode.Light) {
        RecuraApp(
            userEmail = "user@example.com",
            baseCurrency = "PLN",
            serverUrl = "https://recura.mojdom.pl",
            themeMode = ThemeMode.Light,
            privacyMode = false,
            biometricAvailable = true,
            biometricLockEnabled = false,
            ledgerState = LedgerUiState(),
            calendarState = CalendarUiState(),
            onRefreshLedger = {},
            onSearchQueryChange = {},
            onStatusFilterChange = {},
            onCategoryFilterChange = {},
            onPaymentMethodFilterChange = {},
            onCurrencyFilterChange = {},
            onSortChange = {},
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
            onThemeModeChange = {},
            onPrivacyModeChange = {},
            onBiometricLockChange = {},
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
            userEmail = "user@example.com",
            baseCurrency = "PLN",
            serverUrl = "https://recura.mojdom.pl",
            themeMode = ThemeMode.Dark,
            privacyMode = false,
            biometricAvailable = true,
            biometricLockEnabled = true,
            ledgerState = LedgerUiState(),
            calendarState = CalendarUiState(),
            onRefreshLedger = {},
            onSearchQueryChange = {},
            onStatusFilterChange = {},
            onCategoryFilterChange = {},
            onPaymentMethodFilterChange = {},
            onCurrencyFilterChange = {},
            onSortChange = {},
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
            onThemeModeChange = {},
            onPrivacyModeChange = {},
            onBiometricLockChange = {},
            onSignOut = {},
            onChangeServer = {},
        )
    }
}
