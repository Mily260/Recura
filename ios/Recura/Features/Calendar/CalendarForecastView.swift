import Charts
import SwiftUI
import UIKit

struct CalendarForecastView: View {
    let store: CalendarStore
    let baseCurrencyFallback: String
    let serverBaseUrl: String
    let privacyMode: Bool
    let onOpenSubscription: (String) -> Void

    @Environment(\.horizontalSizeClass) private var horizontalSizeClass
    @State private var mode: ViewMode = .calendar
    @State private var showFeedSheet = false

    private enum ViewMode: String, CaseIterable, Identifiable {
        case calendar
        case forecast
        var id: String { rawValue }
    }

    var body: some View {
        Group {
            if horizontalSizeClass == .regular {
                regularTwoColumnLayout
            } else {
                compactLayout
            }
        }
        .background(RecuraColors.background.ignoresSafeArea())
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .topBarTrailing) {
                Button {
                    showFeedSheet = true
                } label: {
                    Image(systemName: "calendar.badge.plus")
                }
                .accessibilityLabel(Text("ical_feed_title"))
            }
        }
        .sheet(isPresented: $showFeedSheet) {
            ICalFeedSheet(store: store, serverBaseUrl: serverBaseUrl)
                .presentationDetents([.medium, .large])
        }
        .task {
            await store.loadInitialIfNeeded()
        }
    }

    private var compactLayout: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 18) {
                statusBanners

                Picker("calendar_mode_picker", selection: $mode) {
                    Text("calendar_tab_calendar").tag(ViewMode.calendar)
                    Text("calendar_tab_forecast").tag(ViewMode.forecast)
                }
                .pickerStyle(.segmented)

                switch mode {
                case .calendar:
                    calendarSection
                case .forecast:
                    forecastSection
                }
            }
            .padding(20)
        }
        .refreshable {
            await store.refreshAll()
        }
    }

    private var regularTwoColumnLayout: some View {
        let items = store.calendar?.items ?? []
        let itemsByDate = Dictionary(grouping: items, by: \.date)
        let displayedItems: [CalendarItemDTO] = if let selected = store.selectedDate {
            itemsByDate[selected] ?? []
        } else {
            items.sorted { $0.date < $1.date }
        }
        let currency = store.calendar?.baseCurrency ?? baseCurrencyFallback

        return HStack(alignment: .top, spacing: 0) {
            ScrollView {
                VStack(alignment: .leading, spacing: 18) {
                    statusBanners
                    monthHeader
                    monthGrid(itemsByDate: itemsByDate)
                }
                .padding(24)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .refreshable {
                await store.refreshAll()
            }

            VerticalHairlineDivider()

            ScrollView {
                VStack(alignment: .leading, spacing: 20) {
                    chargesSection(displayedItems: displayedItems, currency: currency)
                    HairlineDivider()
                    forecastSection
                }
                .padding(24)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .refreshable {
                await store.refreshAll()
            }
        }
    }

    @ViewBuilder
    private var statusBanners: some View {
        if store.isOffline {
            OfflineBannerView(lastSyncedAt: store.lastSyncedAt)
        }

        if let errorMessage = store.errorMessage, !store.isOffline {
            Label(errorMessage, systemImage: "exclamationmark.triangle")
                .font(.footnote)
                .foregroundStyle(RecuraColors.danger)
        }
    }

    private var calendarSection: some View {
        let items = store.calendar?.items ?? []
        let itemsByDate = Dictionary(grouping: items, by: \.date)
        let displayedItems: [CalendarItemDTO]
        if let selected = store.selectedDate {
            displayedItems = itemsByDate[selected] ?? []
        } else {
            displayedItems = items.sorted { $0.date < $1.date }
        }
        let currency = store.calendar?.baseCurrency ?? baseCurrencyFallback

        return VStack(alignment: .leading, spacing: 18) {
            monthHeader
            monthGrid(itemsByDate: itemsByDate)
            HairlineDivider()
            chargesSection(displayedItems: displayedItems, currency: currency)
        }
    }

    private var monthHeader: some View {
        HStack {
            Button {
                Task { await store.previousMonth() }
            } label: {
                Image(systemName: "chevron.left")
                    .font(.subheadline.weight(.semibold))
                    .foregroundStyle(RecuraColors.text)
                    .frame(width: 34, height: 34)
                    .recuraGlassSurface(in: Circle(), interactive: true)
            }
            .buttonStyle(.plain)
            .accessibilityLabel(Text("calendar_previous_month"))

            Spacer()

            Text(store.selectedMonth.localizedTitle())
                .font(RecuraTypography.screenTitle)
                .foregroundStyle(RecuraColors.text)

            Spacer()

            Button {
                Task { await store.nextMonth() }
            } label: {
                Image(systemName: "chevron.right")
                    .font(.subheadline.weight(.semibold))
                    .foregroundStyle(RecuraColors.text)
                    .frame(width: 34, height: 34)
                    .recuraGlassSurface(in: Circle(), interactive: true)
            }
            .buttonStyle(.plain)
            .accessibilityLabel(Text("calendar_next_month"))
        }
    }

    private func chargesSection(displayedItems: [CalendarItemDTO], currency: String) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                if let selected = store.selectedDate {
                    Text(BillingFormatters.shortDate(selected))
                        .font(RecuraTypography.sectionHeader)
                        .foregroundStyle(RecuraColors.textSecondary)
                        .textCase(.uppercase)
                    Spacer()
                    Button("calendar_show_whole_month") {
                        store.selectedDate = nil
                    }
                    .font(.caption.weight(.medium))
                    .foregroundStyle(RecuraColors.accent)
                } else {
                    Text("calendar_month_charges_header")
                        .font(RecuraTypography.sectionHeader)
                        .foregroundStyle(RecuraColors.textSecondary)
                        .textCase(.uppercase)
                    Spacer()
                }
            }

            if store.isLoading && store.calendar == nil {
                ProgressView()
                    .frame(maxWidth: .infinity, alignment: .center)
                    .padding(.vertical, 20)
            } else if displayedItems.isEmpty {
                Text(store.selectedDate == nil ? "calendar_empty_body" : "calendar_day_empty")
                    .font(.subheadline)
                    .foregroundStyle(RecuraColors.textSecondary)
                    .padding(.vertical, 8)
            } else {
                VStack(spacing: 0) {
                    ForEach(Array(displayedItems.enumerated()), id: \.element.id) { index, item in
                        Button {
                            onOpenSubscription(item.subscriptionId)
                        } label: {
                            calendarItemRow(item, baseCurrency: currency)
                        }
                        .buttonStyle(.plain)

                        if index < displayedItems.count - 1 {
                            HairlineDivider()
                        }
                    }
                }
            }
        }
    }

    private func monthGrid(itemsByDate: [CalendarDate: [CalendarItemDTO]]) -> some View {
        let weekdayHeaders = mondayFirstWeekdaySymbols()
        let leading = store.selectedMonth.leadingMondayOffset
        let days = store.selectedMonth.daysInMonth
        let today = CalendarDate.today()
        let columns = Array(repeating: GridItem(.flexible(), spacing: 4), count: 7)

        return VStack(spacing: 8) {
            LazyVGrid(columns: columns, spacing: 4) {
                ForEach(Array(weekdayHeaders.enumerated()), id: \.offset) { _, label in
                    Text(label)
                        .font(.caption2.weight(.semibold))
                        .foregroundStyle(RecuraColors.textMuted)
                        .frame(maxWidth: .infinity)
                }
            }

            LazyVGrid(columns: columns, spacing: 6) {
                ForEach(0..<leading, id: \.self) { offset in
                    Color.clear
                        .frame(height: 40)
                        .id("empty-\(offset)")
                }

                ForEach(1...days, id: \.self) { day in
                    if let date = CalendarDate(year: store.selectedMonth.year, month: store.selectedMonth.month, day: day) {
                        let hasCharges = !(itemsByDate[date]?.isEmpty ?? true)
                        let isSelected = store.selectedDate == date
                        let isToday = date == today

                        Button {
                            store.toggleDate(date)
                        } label: {
                            VStack(spacing: 3) {
                                Text("\(day)")
                                    .font(.subheadline.weight(isSelected || isToday ? .semibold : .regular).monospacedDigit())
                                    .foregroundStyle(isSelected ? RecuraColors.accent : RecuraColors.text)

                                Circle()
                                    .fill(hasCharges ? RecuraColors.accent : .clear)
                                    .frame(width: 5, height: 5)
                            }
                            .frame(maxWidth: .infinity)
                            .frame(height: 40)
                            .background(
                                RoundedRectangle(cornerRadius: 10, style: .continuous)
                                    .fill(isSelected ? RecuraColors.accentSoft : .clear)
                            )
                            .overlay(
                                RoundedRectangle(cornerRadius: 10, style: .continuous)
                                    .stroke(
                                        isSelected ? RecuraColors.accent : (isToday ? RecuraColors.borderStrong : .clear),
                                        lineWidth: 1
                                    )
                            )
                        }
                        .buttonStyle(.plain)
                    }
                }
            }
        }
    }

    private func calendarItemRow(_ item: CalendarItemDTO, baseCurrency: String) -> some View {
        HStack(spacing: 12) {
            ServiceIconView(icon: item.icon, fallbackName: item.name, size: 36)

            VStack(alignment: .leading, spacing: 3) {
                HStack(spacing: 6) {
                    Text(item.name)
                        .font(.body.weight(.medium))
                        .foregroundStyle(RecuraColors.text)
                        .lineLimit(1)
                    if item.kind.caseInsensitiveCompare("Paid") == .orderedSame {
                        StatusPill(text: "calendar_kind_paid", tone: .accent)
                    }
                }
                Text(BillingFormatters.shortDate(item.date))
                    .font(.caption.monospacedDigit())
                    .foregroundStyle(RecuraColors.textSecondary)
            }

            Spacer(minLength: 8)

            VStack(alignment: .trailing, spacing: 2) {
                MaskedMoneyText(
                    formattedAmount: MoneyFormatter.format(
                        item.amountOriginal.value,
                        currencyCode: item.currencyOriginal
                    ),
                    isPrivate: privacyMode,
                    font: RecuraTypography.moneyPrimary
                )
                if let amountBase = item.amountBase?.value,
                   item.currencyOriginal.caseInsensitiveCompare(baseCurrency) != .orderedSame {
                    MaskedMoneyText(
                        formattedAmount: MoneyFormatter.format(amountBase, currencyCode: baseCurrency),
                        isPrivate: privacyMode,
                        font: .caption.monospacedDigit(),
                        color: RecuraColors.textMuted
                    )
                }
            }
        }
        .padding(.vertical, 10)
        .contentShape(Rectangle())
    }

    private var forecastSection: some View {
        VStack(alignment: .leading, spacing: 18) {
            if let forecast = store.forecast, !forecast.months.isEmpty {
                let total12 = forecast.months.reduce(Decimal(0)) { $0 + $1.totalBase.value }

                VStack(alignment: .leading, spacing: 4) {
                    Text("forecast_total_label")
                        .font(RecuraTypography.sectionHeader)
                        .foregroundStyle(RecuraColors.textSecondary)
                        .textCase(.uppercase)

                    MaskedMoneyText(
                        formattedAmount: MoneyFormatter.format(total12, currencyCode: forecast.baseCurrency),
                        isPrivate: privacyMode,
                        font: RecuraTypography.heroAmount
                    )
                }

                if !privacyMode {
                    Chart(forecast.months) { item in
                        BarMark(
                            x: .value("Month", shortForecastLabel(item.month)),
                            y: .value("Total", item.totalBase.value)
                        )
                        .foregroundStyle(RecuraColors.accent)
                        .cornerRadius(4)
                    }
                    .chartYAxis {
                        AxisMarks(position: .leading)
                    }
                    .frame(height: 190)
                } else {
                    Text("forecast_chart_hidden_privacy")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.textMuted)
                }

                HairlineDivider()

                VStack(spacing: 0) {
                    ForEach(Array(forecast.months.enumerated()), id: \.element.id) { index, month in
                        HStack {
                            Text(fullForecastLabel(month.month))
                                .font(.subheadline)
                                .foregroundStyle(RecuraColors.text)
                            Spacer()
                            MaskedMoneyText(
                                formattedAmount: MoneyFormatter.format(
                                    month.totalBase.value,
                                    currencyCode: forecast.baseCurrency
                                ),
                                isPrivate: privacyMode,
                                font: RecuraTypography.moneySecondary
                            )
                        }
                        .padding(.vertical, 10)

                        if index < forecast.months.count - 1 {
                            HairlineDivider()
                        }
                    }
                }
            } else {
                Text("forecast_empty_body")
                    .font(.subheadline)
                    .foregroundStyle(RecuraColors.textSecondary)
                    .padding(.vertical, 16)
            }
        }
    }

    private func mondayFirstWeekdaySymbols() -> [String] {
        var cal = Calendar(identifier: .gregorian)
        cal.locale = .current
        let symbols = cal.veryShortWeekdaySymbols // Sun=0, Mon=1...Sat=6
        guard symbols.count == 7 else { return symbols }
        return Array(symbols[1...6]) + [symbols[0]]
    }

    private func shortForecastLabel(_ ym: String) -> String {
        YearMonth(isoString: ym)?.shortMonthLabel() ?? ym
    }

    private func fullForecastLabel(_ ym: String) -> String {
        YearMonth(isoString: ym)?.localizedTitle() ?? ym
    }
}

private struct ICalFeedSheet: View {
    let store: CalendarStore
    let serverBaseUrl: String

    @Environment(\.dismiss) private var dismiss
    @Environment(\.openURL) private var openURL
    @State private var copied = false
    @State private var showDisableConfirm = false

    var body: some View {
        NavigationStack {
            VStack(alignment: .leading, spacing: 18) {
                HStack {
                    Text("ical_feed_status_label")
                        .font(.subheadline)
                        .foregroundStyle(RecuraColors.textSecondary)
                    Spacer()
                    StatusPill(
                        text: store.isFeedEnabled ? "ical_status_enabled" : "ical_status_disabled",
                        tone: store.isFeedEnabled ? .accent : .neutral
                    )
                }

                Text("ical_feed_description")
                    .font(.footnote)
                    .foregroundStyle(RecuraColors.textSecondary)

                if let error = store.feedErrorMessage {
                    Label(error, systemImage: "exclamationmark.triangle")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.danger)
                }

                if let rawUrl = store.createdFeedRawUrl {
                    let fullUrl = SubscriptionFormValidator.resolveFullFeedUrl(
                        rawUrl: rawUrl,
                        serverBaseUrl: serverBaseUrl
                    )

                    VStack(alignment: .leading, spacing: 10) {
                        Text("ical_feed_once_warning")
                            .font(.caption)
                            .foregroundStyle(RecuraColors.warning)

                        Text(fullUrl)
                            .font(RecuraTypography.monoTechnical)
                            .foregroundStyle(RecuraColors.text)
                            .textSelection(.enabled)
                            .padding(10)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .background(RecuraColors.surface, in: RoundedRectangle(cornerRadius: 10, style: .continuous))
                            .overlay(
                                RoundedRectangle(cornerRadius: 10, style: .continuous)
                                    .stroke(RecuraColors.border, lineWidth: 1)
                            )

                        HStack(spacing: 10) {
                            Button {
                                UIPasteboard.general.setItems(
                                    [["public.utf8-plain-text": fullUrl]],
                                    options: [
                                        .localOnly: true,
                                        .expirationDate: Date().addingTimeInterval(120),
                                    ]
                                )
                                copied = true
                            } label: {
                                Label(copied ? "action_copied" : "action_copy_url", systemImage: copied ? "checkmark" : "doc.on.doc")
                                    .font(.footnote.weight(.semibold))
                                    .frame(maxWidth: .infinity)
                            }
                            .recuraGlassButtonStyle(prominent: false)

                            if let webcalURL = SubscriptionFormValidator.toWebcalURL(fullFeedUrl: fullUrl) {
                                Button {
                                    openURL(webcalURL)
                                } label: {
                                    Label("ical_subscribe_apple_calendar", systemImage: "calendar.badge.plus")
                                        .font(.footnote.weight(.semibold))
                                        .frame(maxWidth: .infinity)
                                }
                                .recuraGlassButtonStyle(prominent: true)
                                .tint(RecuraColors.accent)
                            }
                        }
                    }
                }

                Button {
                    copied = false
                    Task { await store.createOrRotateFeed() }
                } label: {
                    HStack(spacing: 8) {
                        if store.isFeedLoading { ProgressView().tint(.white) }
                        Text(store.isFeedEnabled ? "ical_rotate_button" : "ical_create_button")
                            .font(.body.weight(.semibold))
                    }
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 6)
                }
                .recuraGlassButtonStyle(prominent: true)
                .tint(RecuraColors.accent)
                .disabled(store.isFeedLoading)

                if store.isFeedEnabled {
                    Button(role: .destructive) {
                        showDisableConfirm = true
                    } label: {
                        Text("ical_disable_button")
                            .font(.body.weight(.medium))
                            .frame(maxWidth: .infinity)
                            .padding(.vertical, 6)
                    }
                    .recuraGlassButtonStyle(prominent: false)
                    .tint(RecuraColors.danger)
                    .disabled(store.isFeedLoading)
                }

                Spacer()
            }
            .padding(20)
            .recuraReadableColumn()
            .background(RecuraColors.background.ignoresSafeArea())
            .navigationTitle("ical_feed_title")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("action_close") { dismiss() }
                }
            }
            .task {
                await store.loadFeedStatus()
            }
            .alert("ical_disable_confirm_title", isPresented: $showDisableConfirm) {
                Button("ical_disable_button", role: .destructive) {
                    Task { await store.disableFeed() }
                }
                Button("action_cancel", role: .cancel) {}
            } message: {
                Text("ical_disable_confirm_message")
            }
        }
    }
}
