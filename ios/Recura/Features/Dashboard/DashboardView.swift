import Charts
import SwiftUI

struct DashboardView: View {
    let store: LedgerStore
    let baseCurrencyFallback: String
    let privacyMode: Bool
    let onOpenSubscription: (String) -> Void
    var onOpenUnderReview: (() -> Void)? = nil

    @Environment(\.horizontalSizeClass) private var horizontalSizeClass
    @State private var upcomingHorizon: UpcomingHorizon = .days7

    private enum UpcomingHorizon: String, CaseIterable, Identifiable {
        case days7
        case days30
        var id: String { rawValue }
    }

    var body: some View {
        Group {
            if horizontalSizeClass == .regular, let dashboard = store.dashboard {
                regularTwoColumnLayout(dashboard)
            } else {
                compactSingleColumnLayout
            }
        }
        .background(RecuraColors.background.ignoresSafeArea())
        .navigationBarTitleDisplayMode(.inline)
    }

    private var compactSingleColumnLayout: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 18) {
                statusBanners

                if let dashboard = store.dashboard {
                    if !dashboard.missingCurrencies.isEmpty {
                        missingCurrencyBanner(dashboard.missingCurrencies)
                    }

                    heroSpendSection(dashboard)
                    if dashboard.underReviewCount > 0 {
                        underReviewCard(dashboard)
                    }
                    HairlineDivider()
                    monthlyProgressSection(dashboard)

                    if !dashboard.categoryBreakdown.isEmpty {
                        HairlineDivider()
                        categoryBreakdownSection(dashboard)
                    }

                    HairlineDivider()
                    upcomingPaymentsSection(dashboard)

                    if !store.priceChanges.isEmpty {
                        HairlineDivider()
                        recentPriceChangesSection
                    }
                } else if store.isLoading {
                    ProgressView()
                        .frame(maxWidth: .infinity, minHeight: 220)
                } else {
                    emptyDashboardSection
                }
            }
            .padding(20)
        }
        .refreshable {
            await store.refreshAll()
        }
    }

    private func regularTwoColumnLayout(_ dashboard: DashboardDTO) -> some View {
        HStack(alignment: .top, spacing: 0) {
            ScrollView {
                VStack(alignment: .leading, spacing: 20) {
                    statusBanners
                    if !dashboard.missingCurrencies.isEmpty {
                        missingCurrencyBanner(dashboard.missingCurrencies)
                    }

                    heroSpendSection(dashboard)
                    if dashboard.underReviewCount > 0 {
                        underReviewCard(dashboard)
                    }
                    HairlineDivider()
                    monthlyProgressSection(dashboard)

                    if !dashboard.categoryBreakdown.isEmpty {
                        HairlineDivider()
                        categoryBreakdownSection(dashboard)
                    }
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
                    upcomingPaymentsSection(dashboard)

                    if !store.priceChanges.isEmpty {
                        HairlineDivider()
                        recentPriceChangesSection
                    }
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

    private func heroSpendSection(_ dashboard: DashboardDTO) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("dashboard_monthly_label")
                .font(RecuraTypography.sectionHeader)
                .foregroundStyle(RecuraColors.textSecondary)
                .textCase(.uppercase)

            HStack(alignment: .firstTextBaseline, spacing: 6) {
                MaskedMoneyText(
                    formattedAmount: MoneyFormatter.format(
                        dashboard.normalizedMonthlyTotal.value,
                        currencyCode: dashboard.baseCurrency
                    ),
                    isPrivate: privacyMode,
                    font: RecuraTypography.heroAmount
                )
                Text("dashboard_per_month")
                    .font(.subheadline)
                    .foregroundStyle(RecuraColors.textSecondary)
            }

            HStack(spacing: 12) {
                MaskedMoneyText(
                    formattedAmount: String(
                        format: String(localized: "dashboard_per_year_format"),
                        MoneyFormatter.format(
                            dashboard.normalizedYearlyTotal.value,
                            currencyCode: dashboard.baseCurrency
                        )
                    ),
                    isPrivate: privacyMode,
                    font: RecuraTypography.moneySecondary,
                    color: RecuraColors.textSecondary
                )

                Spacer()

                StatusPill(
                    text: "\(dashboard.activeSubscriptionsCount) \(Text("dashboard_active_count_suffix"))",
                    tone: .accent
                )
                if dashboard.trialSubscriptionsCount > 0 {
                    StatusPill(
                        text: "\(dashboard.trialSubscriptionsCount) \(Text("status_trial"))",
                        tone: .warning
                    )
                }
            }
        }
    }

    private func monthlyProgressSection(_ dashboard: DashboardDTO) -> some View {
        let spent = dashboard.currentMonthSpent.value
        let remaining = dashboard.currentMonthRemaining.value
        let total = spent + remaining
        let ratio = progressRatio(spent: spent, total: total)

        return VStack(alignment: .leading, spacing: 10) {
            Text("dashboard_this_month_section")
                .font(RecuraTypography.sectionHeader)
                .foregroundStyle(RecuraColors.textSecondary)
                .textCase(.uppercase)

            GeometryReader { geo in
                ZStack(alignment: .leading) {
                    Capsule()
                        .fill(RecuraColors.surfaceLow)
                    Capsule()
                        .fill(RecuraColors.accent)
                        .frame(width: max(0, geo.size.width * ratio))
                }
            }
            .frame(height: 8)

            HStack {
                VStack(alignment: .leading, spacing: 2) {
                    Text("dashboard_paid_label")
                        .font(.caption)
                        .foregroundStyle(RecuraColors.textMuted)
                    MaskedMoneyText(
                        formattedAmount: MoneyFormatter.format(spent, currencyCode: dashboard.baseCurrency),
                        isPrivate: privacyMode,
                        font: RecuraTypography.moneyPrimary
                    )
                }

                Spacer()

                VStack(alignment: .trailing, spacing: 2) {
                    Text("dashboard_remaining_label")
                        .font(.caption)
                        .foregroundStyle(RecuraColors.textMuted)
                    MaskedMoneyText(
                        formattedAmount: MoneyFormatter.format(remaining, currencyCode: dashboard.baseCurrency),
                        isPrivate: privacyMode,
                        font: RecuraTypography.moneyPrimary,
                        color: RecuraColors.textSecondary
                    )
                }
            }
        }
    }

    private func categoryBreakdownSection(_ dashboard: DashboardDTO) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            Text("dashboard_categories_section")
                .font(RecuraTypography.sectionHeader)
                .foregroundStyle(RecuraColors.textSecondary)
                .textCase(.uppercase)

            Chart(dashboard.categoryBreakdown) { item in
                BarMark(
                    x: .value("Amount", item.monthlyAmount.value),
                    y: .value("Category", item.categoryName)
                )
                .foregroundStyle(RecuraColors.fromHex(item.colorHex))
                .cornerRadius(4)
            }
            .chartXAxis(.hidden)
            .chartYAxis(.hidden)
            .frame(height: CGFloat(max(dashboard.categoryBreakdown.count, 1)) * 22)

            VStack(spacing: 10) {
                ForEach(dashboard.categoryBreakdown) { item in
                    HStack(spacing: 10) {
                        Circle()
                            .fill(RecuraColors.fromHex(item.colorHex))
                            .frame(width: 9, height: 9)

                        Text(item.categoryName)
                            .font(.subheadline)
                            .foregroundStyle(RecuraColors.text)
                            .lineLimit(1)

                        Spacer()

                        Text(percentText(item.percentage.value))
                            .font(.caption.monospacedDigit())
                            .foregroundStyle(RecuraColors.textMuted)

                        MaskedMoneyText(
                            formattedAmount: MoneyFormatter.format(
                                item.monthlyAmount.value,
                                currencyCode: dashboard.baseCurrency
                            ),
                            isPrivate: privacyMode,
                            font: RecuraTypography.moneySecondary
                        )
                    }
                }
            }
        }
    }

    private func upcomingPaymentsSection(_ dashboard: DashboardDTO) -> some View {
        let items = upcomingHorizon == .days7 ? dashboard.upcoming7Days : dashboard.upcoming30Days
        let priceChanges = store.priceChangeBySubscriptionId

        return VStack(alignment: .leading, spacing: 12) {
            HStack {
                Text("dashboard_upcoming_section")
                    .font(RecuraTypography.sectionHeader)
                    .foregroundStyle(RecuraColors.textSecondary)
                    .textCase(.uppercase)

                Spacer()

                Picker("dashboard_upcoming_section", selection: $upcomingHorizon) {
                    Text("dashboard_horizon_7d").tag(UpcomingHorizon.days7)
                    Text("dashboard_horizon_30d").tag(UpcomingHorizon.days30)
                }
                .pickerStyle(.segmented)
                .frame(width: 150)
            }

            if items.isEmpty {
                Text("dashboard_upcoming_empty")
                    .font(.subheadline)
                    .foregroundStyle(RecuraColors.textSecondary)
                    .padding(.vertical, 8)
            } else {
                VStack(spacing: 0) {
                    ForEach(Array(items.enumerated()), id: \.element.id) { index, item in
                        Button {
                            onOpenSubscription(item.subscriptionId)
                        } label: {
                            upcomingRow(
                                item,
                                baseCurrency: dashboard.baseCurrency,
                                priceChange: priceChanges[item.subscriptionId]
                            )
                        }
                        .buttonStyle(.plain)

                        if index < items.count - 1 {
                            HairlineDivider()
                        }
                    }
                }
            }
        }
    }

    private func upcomingRow(
        _ item: UpcomingPaymentItemDTO,
        baseCurrency: String,
        priceChange: PriceChangeSummaryDTO?
    ) -> some View {
        HStack(spacing: 12) {
            ServiceIconView(icon: item.icon, fallbackName: item.name, size: 36)

            VStack(alignment: .leading, spacing: 3) {
                HStack(spacing: 6) {
                    Text(item.name)
                        .font(.body.weight(.medium))
                        .foregroundStyle(RecuraColors.text)
                        .lineLimit(1)

                    if item.isTrialEnding {
                        StatusPill(text: "status_trial", tone: .warning)
                    } else if let change = priceChange, change.percentChange.value != 0 {
                        StatusPill(
                            text: LocalizedStringKey(BillingFormatters.percentChange(change.percentChange.value)),
                            tone: change.percentChange.value > 0 ? .danger : .accent
                        )
                    }
                }

                HStack(spacing: 6) {
                    Text(dueLabel(daysUntilDue: item.daysUntilDue, dueDate: item.dueDate))
                        .font(.caption.monospacedDigit())
                        .foregroundStyle(item.daysUntilDue == 0 ? RecuraColors.warning : RecuraColors.textSecondary)
                }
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
        .padding(.vertical, 12)
        .contentShape(Rectangle())
    }

    private var recentPriceChangesSection: some View {
        VStack(alignment: .leading, spacing: 10) {
            Text("dashboard_price_changes_section")
                .font(RecuraTypography.sectionHeader)
                .foregroundStyle(RecuraColors.textSecondary)
                .textCase(.uppercase)

            VStack(spacing: 0) {
                ForEach(Array(store.priceChanges.prefix(5).enumerated()), id: \.element.id) { index, change in
                    Button {
                        onOpenSubscription(change.subscriptionId)
                    } label: {
                        HStack(spacing: 10) {
                            VStack(alignment: .leading, spacing: 2) {
                                Text(change.subscriptionName)
                                    .font(.subheadline.weight(.medium))
                                    .foregroundStyle(RecuraColors.text)
                                Text(BillingFormatters.shortDate(change.changedOn))
                                    .font(.caption)
                                    .foregroundStyle(RecuraColors.textMuted)
                            }
                            Spacer()
                            MaskedMoneyText(
                                formattedAmount: MoneyFormatter.format(
                                    change.currentAmount.value,
                                    currencyCode: change.currency
                                ),
                                isPrivate: privacyMode,
                                font: RecuraTypography.moneySecondary
                            )
                            StatusPill(
                                text: LocalizedStringKey(BillingFormatters.percentChange(change.percentChange.value)),
                                tone: change.percentChange.value > 0 ? .danger : .accent
                            )
                        }
                        .padding(.vertical, 10)
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)

                    if index < min(store.priceChanges.count, 5) - 1 {
                        HairlineDivider()
                    }
                }
            }
        }
    }

    private var emptyDashboardSection: some View {
        VStack(alignment: .leading, spacing: 10) {
            Text("dashboard_monthly_label")
                .font(RecuraTypography.sectionHeader)
                .foregroundStyle(RecuraColors.textSecondary)
                .textCase(.uppercase)
            MaskedMoneyText(
                formattedAmount: MoneyFormatter.format(0, currencyCode: baseCurrencyFallback),
                isPrivate: privacyMode,
                font: RecuraTypography.heroAmount
            )
            Text("subscriptions_empty_body")
                .font(.subheadline)
                .foregroundStyle(RecuraColors.textSecondary)
        }
    }

    private func underReviewCard(_ dashboard: DashboardDTO) -> some View {
        Button {
            onOpenUnderReview?()
        } label: {
            HStack(spacing: 12) {
                Image(systemName: "magnifyingglass.circle")
                    .font(.title3)
                    .foregroundStyle(RecuraColors.warning)

                VStack(alignment: .leading, spacing: 2) {
                    Text(String(format: String(localized: "dashboard_review_card_title_format"), dashboard.underReviewCount))
                        .font(.subheadline.weight(.semibold))
                        .foregroundStyle(RecuraColors.text)
                    HStack(spacing: 4) {
                        Text("dashboard_review_card_potential_label")
                            .font(.caption)
                            .foregroundStyle(RecuraColors.textSecondary)
                        MaskedMoneyText(
                            formattedAmount: MoneyFormatter.format(
                                dashboard.underReviewMonthlyTotal.value,
                                currencyCode: dashboard.baseCurrency
                            ),
                            isPrivate: privacyMode,
                            font: .caption.weight(.semibold).monospacedDigit(),
                            color: RecuraColors.warning
                        )
                    }
                }

                Spacer(minLength: 8)

                Image(systemName: "chevron.right")
                    .font(.caption.weight(.semibold))
                    .foregroundStyle(RecuraColors.textMuted)
            }
            .padding(14)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(RecuraColors.surface, in: RoundedRectangle(cornerRadius: 14, style: .continuous))
            .overlay(
                RoundedRectangle(cornerRadius: 14, style: .continuous)
                    .stroke(RecuraColors.warning.opacity(0.45), lineWidth: 1)
            )
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
    }

    private func missingCurrencyBanner(_ currencies: [String]) -> some View {
        Label(
            String(format: String(localized: "dashboard_missing_fx_format"), currencies.joined(separator: ", ")),
            systemImage: "exclamationmark.triangle"
        )
        .font(.footnote)
        .foregroundStyle(RecuraColors.warning)
        .padding(12)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(RecuraColors.warningSoft, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
    }

    private func dueLabel(daysUntilDue: Int, dueDate: CalendarDate) -> String {
        switch daysUntilDue {
        case 0: return String(localized: "due_today")
        case 1: return String(localized: "due_tomorrow")
        default: return "\(BillingFormatters.shortDate(dueDate)) · \(String(format: String(localized: "due_in_days_format"), daysUntilDue))"
        }
    }

    private func progressRatio(spent: Decimal, total: Decimal) -> CGFloat {
        guard total > 0 else { return 0 }
        let quotient = NSDecimalNumber(decimal: spent).dividing(by: NSDecimalNumber(decimal: total))
        return CGFloat(min(max(quotient.doubleValue, 0), 1))
    }

    private func percentText(_ value: Decimal) -> String {
        let formatter = NumberFormatter()
        formatter.numberStyle = .decimal
        formatter.minimumFractionDigits = 0
        formatter.maximumFractionDigits = 1
        return "\(formatter.string(from: NSDecimalNumber(decimal: value)) ?? "\(value)")%"
    }
}

struct OfflineBannerView: View {
    let lastSyncedAt: Date?

    var body: some View {
        HStack(spacing: 8) {
            Image(systemName: "wifi.slash")
                .foregroundStyle(RecuraColors.warning)
            VStack(alignment: .leading, spacing: 2) {
                Text("offline_banner_title")
                    .font(.footnote.weight(.semibold))
                    .foregroundStyle(RecuraColors.text)
                if let lastSyncedAt {
                    Text(String(format: String(localized: "offline_banner_synced_format"), lastSyncedAt.formatted(date: .abbreviated, time: .shortened)))
                        .font(.caption)
                        .foregroundStyle(RecuraColors.textSecondary)
                } else {
                    Text("offline_banner_message")
                        .font(.caption)
                        .foregroundStyle(RecuraColors.textSecondary)
                }
            }
            Spacer()
        }
        .padding(12)
        .background(RecuraColors.warningSoft, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
    }
}
