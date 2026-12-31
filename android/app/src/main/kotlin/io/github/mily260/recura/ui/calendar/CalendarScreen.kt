package io.github.mily260.recura.ui.calendar

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import io.github.mily260.recura.R
import io.github.mily260.recura.data.remote.CalendarItemDto
import io.github.mily260.recura.data.remote.ForecastDto
import io.github.mily260.recura.data.remote.ForecastMonthDto
import io.github.mily260.recura.domain.MoneyFormat
import io.github.mily260.recura.domain.SubscriptionFormValidator
import io.github.mily260.recura.ui.ledger.OfflineCacheBanner
import io.github.mily260.recura.ui.ledger.ServiceAvatar
import io.github.mily260.recura.ui.ledger.copySensitiveText
import io.github.mily260.recura.ui.ledger.formatShortDate
import io.github.mily260.recura.ui.settings.ConfirmDestructiveDialog
import io.github.mily260.recura.ui.theme.RecuraMonoFont
import io.github.mily260.recura.ui.theme.RecuraTheme
import java.math.BigDecimal
import java.math.RoundingMode
import java.time.DayOfWeek
import java.time.LocalDate
import java.time.YearMonth
import java.time.format.DateTimeFormatter
import java.time.format.TextStyle
import java.util.Locale

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun CalendarScreen(
    state: CalendarUiState,
    baseCurrencyFallback: String,
    serverUrl: String,
    privacyMode: Boolean,
    onRefreshAll: () -> Unit,
    onPreviousMonth: () -> Unit,
    onNextMonth: () -> Unit,
    onSelectDate: (LocalDate?) -> Unit,
    onOpenSubscription: (String) -> Unit,
    onOpenFeedDialog: () -> Unit,
    onCloseFeedDialog: () -> Unit,
    onCreateOrRotateFeed: () -> Unit,
    onDisableFeed: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = RecuraTheme.colors
    var activeSegment by rememberSaveable { mutableIntStateOf(0) } // 0 = Calendar, 1 = 12-mo Forecast

    LaunchedEffect(Unit) {
        if (state.calendarBundle == null && !state.isRefreshing) {
            onRefreshAll()
        }
    }

    if (state.feedDialog != null) {
        CalendarFeedDialog(
            state = state.feedDialog,
            serverUrl = serverUrl,
            onDismiss = onCloseFeedDialog,
            onCreateOrRotate = onCreateOrRotateFeed,
            onDisable = onDisableFeed,
        )
    }

    val calendar = state.calendarBundle?.calendar
    val itemsByDate = remember(calendar) {
        calendar?.items.orEmpty().groupBy { it.date }
    }
    val visibleItems = remember(calendar, state.selectedDate) {
        val all = calendar?.items.orEmpty()
        val chosen = state.selectedDate
        if (chosen == null || YearMonth.from(chosen) != state.selectedMonth) {
            all
        } else {
            all.filter { it.date == chosen }
        }
    }
    val monthTotalBase = remember(calendar) {
        calendar?.items.orEmpty()
            .mapNotNull { it.amountBase }
            .fold(BigDecimal.ZERO, BigDecimal::add)
    }

    PullToRefreshBox(
        isRefreshing = state.isRefreshing || state.isLoadingForecast,
        onRefresh = onRefreshAll,
        modifier = modifier.fillMaxSize(),
    ) {
        LazyColumn(
            modifier = Modifier.fillMaxSize(),
            contentPadding = PaddingValues(horizontal = 20.dp, vertical = 16.dp),
            verticalArrangement = Arrangement.spacedBy(14.dp),
        ) {
            if (state.isOffline) {
                item(key = "calendar_offline") {
                    OfflineCacheBanner(syncedAtEpochMs = state.calendarBundle?.syncedAtEpochMs)
                }
            }

            if (state.syncError != null) {
                item(key = "calendar_error") {
                    Text(
                        text = stringResource(R.string.sync_error_format, state.syncError),
                        style = MaterialTheme.typography.bodyMedium,
                        color = colors.danger,
                    )
                }
            }

            item(key = "calendar_controls") {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(10.dp),
                ) {
                    val labels = listOf(R.string.calendar_tab_calendar, R.string.calendar_tab_forecast)
                    SingleChoiceSegmentedButtonRow(modifier = Modifier.weight(1f)) {
                        labels.forEachIndexed { idx, labelRes ->
                            SegmentedButton(
                                selected = activeSegment == idx,
                                onClick = { activeSegment = idx },
                                shape = SegmentedButtonDefaults.itemShape(idx, labels.size),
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
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis,
                                )
                            }
                        }
                    }

                    OutlinedButton(
                        onClick = onOpenFeedDialog,
                        border = BorderStroke(1.dp, colors.borderStrong),
                        shape = RoundedCornerShape(10.dp),
                        contentPadding = PaddingValues(horizontal = 12.dp, vertical = 8.dp),
                    ) {
                        Icon(
                            painter = painterResource(R.drawable.ic_link),
                            contentDescription = null,
                            tint = colors.accent,
                            modifier = Modifier.size(16.dp),
                        )
                        Spacer(modifier = Modifier.width(6.dp))
                        Text(
                            text = stringResource(R.string.ical_button),
                            style = MaterialTheme.typography.labelMedium,
                            color = colors.text,
                        )
                    }
                }
            }

            if (activeSegment == 0) {
                item(key = "month_nav") {
                    val monthTitle = remember(state.selectedMonth) {
                        val fmt = DateTimeFormatter.ofPattern("LLLL yyyy", Locale.getDefault())
                        state.selectedMonth.format(fmt).replaceFirstChar { it.titlecase(Locale.getDefault()) }
                    }
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween,
                    ) {
                        IconButton(onClick = onPreviousMonth) {
                            Icon(
                                painter = painterResource(R.drawable.ic_back),
                                contentDescription = stringResource(R.string.calendar_prev_month),
                                tint = colors.text,
                            )
                        }
                        Column(horizontalAlignment = Alignment.CenterHorizontally) {
                            Text(
                                text = monthTitle,
                                style = MaterialTheme.typography.titleMedium,
                                color = colors.text,
                            )
                            Text(
                                text = "${stringResource(R.string.calendar_month_total_label)}: ${
                                    MoneyFormat.format(
                                        monthTotalBase,
                                        calendar?.baseCurrency ?: baseCurrencyFallback,
                                        privacyMode = privacyMode,
                                    )
                                }",
                                style = MaterialTheme.typography.labelMedium,
                                color = colors.textMuted,
                            )
                        }
                        IconButton(onClick = onNextMonth) {
                            Icon(
                                painter = painterResource(R.drawable.ic_chevron_right),
                                contentDescription = stringResource(R.string.calendar_next_month),
                                tint = colors.text,
                            )
                        }
                    }
                }

                item(key = "month_grid") {
                    CalendarMonthGrid(
                        yearMonth = state.selectedMonth,
                        selectedDate = state.selectedDate,
                        itemsByDate = itemsByDate,
                        onSelectDate = onSelectDate,
                    )
                }

                item(key = "calendar_items_divider") {
                    HorizontalDivider(thickness = 1.dp, color = colors.border)
                }

                if (state.selectedDate != null && YearMonth.from(state.selectedDate) == state.selectedMonth) {
                    item(key = "selected_day_header") {
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.SpaceBetween,
                        ) {
                            Text(
                                text = formatShortDate(state.selectedDate),
                                style = MaterialTheme.typography.titleMedium,
                                color = colors.text,
                            )
                            TextButton(onClick = { onSelectDate(null) }) {
                                Text(
                                    text = stringResource(R.string.calendar_show_all_month),
                                    style = MaterialTheme.typography.labelMedium,
                                    color = colors.accent,
                                )
                            }
                        }
                    }
                }

                if (visibleItems.isEmpty()) {
                    item(key = "calendar_empty") {
                        Text(
                            text = if (state.selectedDate != null) {
                                stringResource(R.string.calendar_day_empty)
                            } else {
                                stringResource(R.string.calendar_empty_body)
                            },
                            style = MaterialTheme.typography.bodyMedium,
                            color = colors.textMuted,
                        )
                    }
                } else {
                    items(
                        items = visibleItems,
                        key = { "${it.subscriptionId}_${it.date}_${it.kind}" },
                    ) { item ->
                        CalendarItemRow(
                            item = item,
                            serverUrl = serverUrl,
                            privacyMode = privacyMode,
                            onClick = { onOpenSubscription(item.subscriptionId) },
                        )
                    }
                }
            } else {
                // 12-month forecast view
                item(key = "forecast_section") {
                    ForecastSection(
                        forecast = state.forecast,
                        isLoading = state.isLoadingForecast,
                        isOffline = state.isOffline,
                        privacyMode = privacyMode,
                    )
                }
            }

            item(key = "calendar_bottom_spacer") {
                Spacer(modifier = Modifier.height(24.dp))
            }
        }
    }
}

@Composable
private fun CalendarMonthGrid(
    yearMonth: YearMonth,
    selectedDate: LocalDate?,
    itemsByDate: Map<LocalDate, List<CalendarItemDto>>,
    onSelectDate: (LocalDate?) -> Unit,
) {
    val colors = RecuraTheme.colors
    val locale = Locale.getDefault()
    val today = remember { LocalDate.now() }
    val firstDay = yearMonth.atDay(1)
    val leadingBlanks = (firstDay.dayOfWeek.value - DayOfWeek.MONDAY.value + 7) % 7
    val totalDays = yearMonth.lengthOfMonth()
    val totalCells = leadingBlanks + totalDays
    val rows = (totalCells + 6) / 7

    Column(
        modifier = Modifier
            .fillMaxWidth()
            .border(BorderStroke(1.dp, colors.border), RoundedCornerShape(10.dp))
            .background(colors.surface, RoundedCornerShape(10.dp))
            .padding(10.dp),
        verticalArrangement = Arrangement.spacedBy(4.dp),
    ) {
        // Weekday header (Mon..Sun)
        Row(modifier = Modifier.fillMaxWidth()) {
            DayOfWeek.entries.forEach { day ->
                Text(
                    text = day.getDisplayName(TextStyle.NARROW, locale),
                    style = MaterialTheme.typography.labelSmall,
                    color = colors.textMuted,
                    textAlign = TextAlign.Center,
                    modifier = Modifier.weight(1f),
                )
            }
        }

        for (row in 0 until rows) {
            Row(modifier = Modifier.fillMaxWidth()) {
                for (col in 0 until 7) {
                    val cellIdx = row * 7 + col
                    val dayNum = cellIdx - leadingBlanks + 1
                    if (dayNum !in 1..totalDays) {
                        Spacer(modifier = Modifier.weight(1f).aspectRatio(1f))
                    } else {
                        val date = yearMonth.atDay(dayNum)
                        val dayItems = itemsByDate[date].orEmpty()
                        val isSelected = selectedDate == date
                        val isToday = date == today
                        val hasTrialEnd = dayItems.any { it.kind.equals("TrialEnd", ignoreCase = true) }

                        Box(
                            modifier = Modifier
                                .weight(1f)
                                .aspectRatio(1f)
                                .padding(2.dp)
                                .clip(RoundedCornerShape(8.dp))
                                .background(
                                    when {
                                        isSelected -> colors.accentSoft
                                        else -> colors.surface
                                    },
                                )
                                .then(
                                    if (isSelected) {
                                        Modifier.border(1.dp, colors.accent, RoundedCornerShape(8.dp))
                                    } else if (isToday) {
                                        Modifier.border(1.dp, colors.borderStrong, RoundedCornerShape(8.dp))
                                    } else {
                                        Modifier
                                    },
                                )
                                .clickable { onSelectDate(date) },
                            contentAlignment = Alignment.Center,
                        ) {
                            Column(horizontalAlignment = Alignment.CenterHorizontally) {
                                Text(
                                    text = dayNum.toString(),
                                    style = MaterialTheme.typography.labelMedium,
                                    fontWeight = if (isSelected || isToday) FontWeight.SemiBold else FontWeight.Normal,
                                    color = if (isSelected) colors.accent else colors.text,
                                )
                                if (dayItems.isNotEmpty()) {
                                    Spacer(modifier = Modifier.height(2.dp))
                                    Box(
                                        modifier = Modifier
                                            .size(5.dp)
                                            .background(
                                                if (hasTrialEnd) colors.warning else colors.accent,
                                                CircleShape,
                                            ),
                                    )
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun CalendarItemRow(
    item: CalendarItemDto,
    serverUrl: String,
    privacyMode: Boolean,
    onClick: () -> Unit,
) {
    val colors = RecuraTheme.colors
    val kindLabel = when (item.kind.lowercase(Locale.ROOT)) {
        "paid" -> stringResource(R.string.calendar_kind_paid)
        "trialend" -> stringResource(R.string.calendar_kind_trial_end)
        else -> stringResource(R.string.calendar_kind_upcoming)
    }
    val kindColor = when (item.kind.lowercase(Locale.ROOT)) {
        "trialend" -> colors.warning
        "paid" -> colors.textMuted
        else -> colors.accent
    }

    Column {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .clickable(onClick = onClick)
                .padding(vertical = 8.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            ServiceAvatar(
                name = item.name,
                icon = item.icon,
                serverUrl = serverUrl,
            )
            Spacer(modifier = Modifier.width(12.dp))
            Column(modifier = Modifier.weight(1f)) {
                Text(
                    text = item.name,
                    style = MaterialTheme.typography.bodyLarge,
                    color = colors.text,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                )
                Text(
                    text = "${formatShortDate(item.date)} • $kindLabel",
                    style = MaterialTheme.typography.labelMedium,
                    color = kindColor,
                )
            }
            Spacer(modifier = Modifier.width(8.dp))
            Text(
                text = MoneyFormat.format(item.amountOriginal, item.currencyOriginal, privacyMode = privacyMode),
                style = MaterialTheme.typography.bodyLarge,
                color = colors.text,
            )
        }
        HorizontalDivider(thickness = 1.dp, color = colors.border)
    }
}

@Composable
private fun ForecastSection(
    forecast: ForecastDto?,
    isLoading: Boolean,
    isOffline: Boolean,
    privacyMode: Boolean,
) {
    val colors = RecuraTheme.colors
    Column(
        modifier = Modifier.fillMaxWidth(),
        verticalArrangement = Arrangement.spacedBy(14.dp),
    ) {
        when {
            isLoading && forecast == null -> {
                CircularProgressIndicator(
                    modifier = Modifier.size(24.dp),
                    strokeWidth = 2.dp,
                    color = colors.accent,
                )
            }
            forecast == null -> {
                Text(
                    text = stringResource(
                        if (isOffline) R.string.forecast_offline else R.string.calendar_empty_body,
                    ),
                    style = MaterialTheme.typography.bodyMedium,
                    color = colors.textMuted,
                )
            }
            else -> {
                val total12m = forecast.months.fold(BigDecimal.ZERO) { acc, m -> acc + m.totalBase }
                Text(
                    text = stringResource(R.string.forecast_total_12m_label),
                    style = MaterialTheme.typography.bodyMedium,
                    color = colors.textSecondary,
                )
                Text(
                    text = MoneyFormat.format(total12m, forecast.baseCurrency, privacyMode = privacyMode),
                    style = MaterialTheme.typography.displaySmall,
                    color = colors.text,
                )

                if (forecast.missingCurrencies.isNotEmpty()) {
                    Text(
                        text = stringResource(
                            R.string.dashboard_missing_rates_format,
                            forecast.missingCurrencies.joinToString(", "),
                        ),
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.warning,
                    )
                }

                if (forecast.months.isNotEmpty()) {
                    ForecastBarChart(months = forecast.months)
                }

                HorizontalDivider(thickness = 1.dp, color = colors.border)

                Column(verticalArrangement = Arrangement.spacedBy(2.dp)) {
                    forecast.months.forEach { monthItem ->
                        val label = formatYearMonthLabel(monthItem.month)
                        Row(
                            modifier = Modifier
                                .fillMaxWidth()
                                .padding(vertical = 8.dp),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically,
                        ) {
                            Text(
                                text = label,
                                style = MaterialTheme.typography.bodyMedium,
                                color = colors.textSecondary,
                            )
                            Text(
                                text = MoneyFormat.format(
                                    monthItem.totalBase,
                                    forecast.baseCurrency,
                                    privacyMode = privacyMode,
                                ),
                                style = MaterialTheme.typography.bodyMedium,
                                color = colors.text,
                            )
                        }
                        HorizontalDivider(thickness = 1.dp, color = colors.border)
                    }
                }
            }
        }
    }
}

@Composable
private fun ForecastBarChart(months: List<ForecastMonthDto>) {
    val colors = RecuraTheme.colors
    val maxVal = months.maxOfOrNull { it.totalBase } ?: BigDecimal.ZERO
    val barColor = colors.accent
    val trackColor = colors.raised

    Column(
        modifier = Modifier
            .fillMaxWidth()
            .border(BorderStroke(1.dp, colors.border), RoundedCornerShape(10.dp))
            .background(colors.surfaceLow, RoundedCornerShape(10.dp))
            .padding(14.dp),
        verticalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        Canvas(
            modifier = Modifier
                .fillMaxWidth()
                .height(110.dp),
        ) {
            val count = months.size.coerceAtLeast(1)
            val gap = 6.dp.toPx()
            val barWidth = ((size.width - gap * (count - 1)) / count).coerceAtLeast(4f)
            val radius = CornerRadius(3.dp.toPx(), 3.dp.toPx())

            months.forEachIndexed { idx, m ->
                val left = idx * (barWidth + gap)
                drawRoundRect(
                    color = trackColor,
                    topLeft = Offset(left, 0f),
                    size = Size(barWidth, size.height),
                    cornerRadius = radius,
                )
                val ratio = if (maxVal > BigDecimal.ZERO) {
                    m.totalBase.divide(maxVal, 4, RoundingMode.HALF_UP)
                        .toPlainString()
                        .toFloat()
                        .coerceIn(0f, 1f)
                } else {
                    0f
                }
                val barHeight = (size.height * ratio).coerceAtLeast(if (ratio > 0f) 4.dp.toPx() else 0f)
                if (barHeight > 0f) {
                    drawRoundRect(
                        color = barColor,
                        topLeft = Offset(left, size.height - barHeight),
                        size = Size(barWidth, barHeight),
                        cornerRadius = radius,
                    )
                }
            }
        }

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween,
        ) {
            Text(
                text = months.first().month,
                style = MaterialTheme.typography.labelSmall,
                color = colors.textMuted,
            )
            Text(
                text = months.last().month,
                style = MaterialTheme.typography.labelSmall,
                color = colors.textMuted,
            )
        }
    }
}

@Composable
private fun CalendarFeedDialog(
    state: CalendarFeedDialogState,
    serverUrl: String,
    onDismiss: () -> Unit,
    onCreateOrRotate: () -> Unit,
    onDisable: () -> Unit,
) {
    val colors = RecuraTheme.colors
    val context = LocalContext.current
    var copied by remember(state.newlyCreatedRawUrl) { mutableStateOf(false) }
    var showRotateConfirm by remember { mutableStateOf(false) }
    var showDisableConfirm by remember { mutableStateOf(false) }

    val fullUrl = state.newlyCreatedRawUrl?.let {
        SubscriptionFormValidator.resolveFullFeedUrl(it, serverUrl)
    }

    if (showRotateConfirm) {
        ConfirmDestructiveDialog(
            title = stringResource(R.string.ical_rotate_confirm_title),
            body = stringResource(R.string.ical_rotate_confirm_body),
            confirmLabel = stringResource(R.string.ical_action_rotate),
            onDismiss = { showRotateConfirm = false },
            onConfirm = {
                showRotateConfirm = false
                onCreateOrRotate()
            },
        )
    }

    if (showDisableConfirm) {
        ConfirmDestructiveDialog(
            title = stringResource(R.string.ical_disable_confirm_title),
            body = stringResource(R.string.ical_disable_confirm_body),
            confirmLabel = stringResource(R.string.ical_action_disable),
            onDismiss = { showDisableConfirm = false },
            onConfirm = {
                showDisableConfirm = false
                onDisable()
            },
        )
    }

    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = colors.surface,
        title = {
            Text(
                text = stringResource(R.string.ical_dialog_title),
                color = colors.text,
            )
        },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                Text(
                    text = stringResource(R.string.ical_dialog_description),
                    style = MaterialTheme.typography.bodyMedium,
                    color = colors.textSecondary,
                )

                when {
                    state.isLoading -> CircularProgressIndicator(
                        modifier = Modifier.size(22.dp),
                        strokeWidth = 2.dp,
                        color = colors.accent,
                    )
                    state.isOffline -> Text(
                        text = stringResource(R.string.action_requires_network),
                        style = MaterialTheme.typography.bodyMedium,
                        color = colors.warning,
                    )
                    state.errorMessage != null -> Text(
                        text = state.errorMessage,
                        style = MaterialTheme.typography.bodyMedium,
                        color = colors.danger,
                    )
                    else -> {
                        Text(
                            text = stringResource(
                                if (state.isEnabled) R.string.ical_status_enabled else R.string.ical_status_disabled,
                            ),
                            style = MaterialTheme.typography.labelMedium,
                            color = if (state.isEnabled) colors.accent else colors.textMuted,
                        )

                        if (fullUrl != null) {
                            Text(
                                text = stringResource(R.string.ical_one_time_warning),
                                style = MaterialTheme.typography.labelMedium,
                                color = colors.warning,
                            )
                            Text(
                                text = fullUrl,
                                fontFamily = RecuraMonoFont,
                                style = MaterialTheme.typography.labelSmall,
                                color = colors.text,
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .border(1.dp, colors.border, RoundedCornerShape(8.dp))
                                    .background(colors.surfaceLow, RoundedCornerShape(8.dp))
                                    .padding(10.dp),
                            )
                            OutlinedButton(
                                onClick = {
                                    copySensitiveText(context, "Recura iCal", fullUrl)
                                    copied = true
                                },
                                border = BorderStroke(1.dp, colors.accent),
                                shape = RoundedCornerShape(8.dp),
                                modifier = Modifier.fillMaxWidth(),
                            ) {
                                Text(
                                    text = stringResource(R.string.ical_action_copy),
                                    color = colors.accent,
                                )
                            }
                            if (copied) {
                                Text(
                                    text = stringResource(R.string.ical_copied_notice),
                                    style = MaterialTheme.typography.labelMedium,
                                    color = colors.accent,
                                )
                            }
                        }

                        Button(
                            onClick = {
                                if (state.isEnabled) {
                                    showRotateConfirm = true
                                } else {
                                    onCreateOrRotate()
                                }
                            },
                            colors = ButtonDefaults.buttonColors(
                                containerColor = colors.accent,
                                contentColor = MaterialTheme.colorScheme.onPrimary,
                            ),
                            shape = RoundedCornerShape(8.dp),
                            modifier = Modifier.fillMaxWidth(),
                        ) {
                            Text(
                                text = stringResource(
                                    if (state.isEnabled) R.string.ical_action_rotate else R.string.ical_action_enable,
                                ),
                            )
                        }

                        if (state.isEnabled) {
                            OutlinedButton(
                                onClick = { showDisableConfirm = true },
                                border = BorderStroke(1.dp, colors.danger),
                                shape = RoundedCornerShape(8.dp),
                                modifier = Modifier.fillMaxWidth(),
                            ) {
                                Text(
                                    text = stringResource(R.string.ical_action_disable),
                                    color = colors.danger,
                                )
                            }
                        }
                    }
                }
            }
        },
        confirmButton = {
            TextButton(onClick = onDismiss) {
                Text(stringResource(R.string.action_close), color = colors.textSecondary)
            }
        },
    )
}

private fun formatYearMonthLabel(rawMonth: String): String {
    val parsed = runCatching { YearMonth.parse(rawMonth) }.getOrNull() ?: return rawMonth
    val locale = Locale.getDefault()
    val fmt = DateTimeFormatter.ofPattern("LLLL yyyy", locale)
    return parsed.format(fmt).replaceFirstChar { it.titlecase(locale) }
}
