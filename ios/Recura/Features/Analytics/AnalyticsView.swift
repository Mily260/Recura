import Charts
import SwiftUI

struct AnalyticsView: View {
    let store: AnalyticsStore
    let baseCurrencyFallback: String
    let privacyMode: Bool
    let onOpenSubscription: (String) -> Void

    @Environment(\.horizontalSizeClass) private var horizontalSizeClass

    var body: some View {
        Group {
            if horizontalSizeClass == .regular {
                regularLayout
            } else {
                compactLayout
            }
        }
        .background(RecuraColors.background.ignoresSafeArea())
        .navigationBarTitleDisplayMode(.inline)
        .task {
            await store.loadInitialIfNeeded()
        }
    }

    private var compactLayout: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 18) {
                headerControls
                statusBanners
                reportContent
            }
            .padding(20)
        }
        .refreshable {
            await store.refreshCurrent()
        }
    }

    private var regularLayout: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 20) {
                headerControls
                statusBanners

                switch store.periodKind {
                case .monthly:
                    if let report = store.monthlyReport {
                        HStack(alignment: .top, spacing: 28) {
                            VStack(alignment: .leading, spacing: 20) {
                                if !report.missingCurrencies.isEmpty {
                                    missingCurrenciesBanner(report.missingCurrencies)
                                }
                                monthlyHeroSection(report)
                                if !report.categoryBreakdown.isEmpty {
                                    HairlineDivider()
                                    categorySection(report.categoryBreakdown, baseCurrency: report.baseCurrency)
                                }
                            }
                            .frame(maxWidth: .infinity, alignment: .leading)

                            VerticalHairlineDivider()

                            VStack(alignment: .leading, spacing: 20) {
                                priceIncreasesSection(report.priceIncreases)
                                HairlineDivider()
                                cancelledSavingsSection(
                                    periodTitle: "reports_cancelled_month_label",
                                    periodSavings: report.cancelledSavingsThisMonth.value,
                                    annualizedSavings: nil,
                                    services: report.cancelledServices,
                                    baseCurrency: report.baseCurrency
                                )
                            }
                            .frame(maxWidth: .infinity, alignment: .leading)
                        }
                    } else {
                        reportPlaceholder
                    }

                case .yearly:
                    if let report = store.yearlyReport {
                        HStack(alignment: .top, spacing: 28) {
                            VStack(alignment: .leading, spacing: 20) {
                                if !report.missingCurrencies.isEmpty {
                                    missingCurrenciesBanner(report.missingCurrencies)
                                }
                                yearlyHeroSection(report)
                                if !report.monthlySpendSeries.isEmpty {
                                    HairlineDivider()
                                    monthBarChartSection(
                                        titleKey: "reports_monthly_spend_chart_title",
                                        items: report.monthlySpendSeries,
                                        heaviestMonth: report.heaviestPastMonth,
                                        heaviestAmount: report.heaviestPastMonthAmount.value,
                                        baseCurrency: report.baseCurrency
                                    )
                                }
                                if !report.upcomingYearHeatmap.isEmpty {
                                    HairlineDivider()
                                    monthBarChartSection(
                                        titleKey: "reports_upcoming_load_chart_title",
                                        subtitleText: String(format: String(localized: "reports_upcoming_year_format"), report.upcomingYear),
                                        items: report.upcomingYearHeatmap,
                                        heaviestMonth: report.heaviestUpcomingMonth,
                                        heaviestAmount: report.heaviestUpcomingMonthAmount.value,
                                        baseCurrency: report.baseCurrency
                                    )
                                }
                            }
                            .frame(maxWidth: .infinity, alignment: .leading)

                            VerticalHairlineDivider()

                            VStack(alignment: .leading, spacing: 20) {
                                if !report.categoryBreakdown.isEmpty {
                                    categorySection(report.categoryBreakdown, baseCurrency: report.baseCurrency)
                                    HairlineDivider()
                                }
                                priceIncreasesSection(report.topPriceIncreases)
                                HairlineDivider()
                                cancelledSavingsSection(
                                    periodTitle: "reports_cancelled_year_label",
                                    periodSavings: report.cancelledSavingsInYear.value,
                                    annualizedSavings: report.cancelledAnnualizedSavings.value,
                                    services: report.cancelledServices,
                                    baseCurrency: report.baseCurrency
                                )
                            }
                            .frame(maxWidth: .infinity, alignment: .leading)
                        }
                    } else {
                        reportPlaceholder
                    }
                }
            }
            .padding(24)
        }
        .refreshable {
            await store.refreshCurrent()
        }
    }

    private var headerControls: some View {
        VStack(alignment: .leading, spacing: 14) {
            Picker(
                "reports_period_picker",
                selection: Binding(
                    get: { store.periodKind },
                    set: { newKind in
                        Task { await store.selectPeriodKind(newKind) }
                    }
                )
            ) {
                Text("reports_period_monthly").tag(WrappedPeriodKind.monthly)
                Text("reports_period_yearly").tag(WrappedPeriodKind.yearly)
            }
            .pickerStyle(.segmented)

            HStack {
                Button {
                    Task { await store.previousPeriod() }
                } label: {
                    Image(systemName: "chevron.left")
                        .font(.subheadline.weight(.semibold))
                        .foregroundStyle(RecuraColors.text)
                        .frame(width: 34, height: 34)
                        .recuraGlassSurface(in: Circle(), interactive: true)
                }
                .buttonStyle(.plain)
                .accessibilityLabel(Text("reports_previous_period"))

                Spacer()

                Text(periodTitle)
                    .font(RecuraTypography.screenTitle)
                    .foregroundStyle(RecuraColors.text)

                Spacer()

                Button {
                    Task { await store.nextPeriod() }
                } label: {
                    Image(systemName: "chevron.right")
                        .font(.subheadline.weight(.semibold))
                        .foregroundStyle(RecuraColors.text)
                        .frame(width: 34, height: 34)
                        .recuraGlassSurface(in: Circle(), interactive: true)
                }
                .buttonStyle(.plain)
                .accessibilityLabel(Text("reports_next_period"))
            }

            Button {
                Task { await store.sendCurrentReport() }
            } label: {
                HStack(spacing: 8) {
                    if store.isSending {
                        ProgressView()
                            .controlSize(.small)
                    } else {
                        Image(systemName: "paperplane")
                    }
                    Text("reports_send_now_button")
                        .font(.subheadline.weight(.semibold))
                }
                .frame(maxWidth: .infinity)
                .padding(.vertical, 6)
            }
            .recuraGlassButtonStyle(prominent: false)
            .tint(RecuraColors.accent)
            .disabled(store.isSending)
        }
    }

    @ViewBuilder
    private var statusBanners: some View {
        if store.isOffline {
            OfflineBannerView(lastSyncedAt: store.lastSyncedAt)
        }
        if let error = store.errorMessage, !store.isOffline {
            Label(error, systemImage: "exclamationmark.triangle")
                .font(.footnote)
                .foregroundStyle(RecuraColors.danger)
        }
        if let status = store.sendStatusMessage {
            Label(status, systemImage: "checkmark.circle")
                .font(.footnote)
                .foregroundStyle(RecuraColors.accent)
                .padding(12)
                .frame(maxWidth: .infinity, alignment: .leading)
                .background(RecuraColors.accentSoft, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
        }
        if let sendError = store.sendErrorMessage {
            Label(sendError, systemImage: "exclamationmark.triangle")
                .font(.footnote)
                .foregroundStyle(RecuraColors.danger)
                .padding(12)
                .frame(maxWidth: .infinity, alignment: .leading)
                .background(RecuraColors.dangerSoft, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
        }
    }

    @ViewBuilder
    private var reportContent: some View {
        switch store.periodKind {
        case .monthly:
            if let report = store.monthlyReport {
                if !report.missingCurrencies.isEmpty {
                    missingCurrenciesBanner(report.missingCurrencies)
                }
                monthlyHeroSection(report)
                if !report.categoryBreakdown.isEmpty {
                    HairlineDivider()
                    categorySection(report.categoryBreakdown, baseCurrency: report.baseCurrency)
                }
                HairlineDivider()
                priceIncreasesSection(report.priceIncreases)
                HairlineDivider()
                cancelledSavingsSection(
                    periodTitle: "reports_cancelled_month_label",
                    periodSavings: report.cancelledSavingsThisMonth.value,
                    annualizedSavings: nil,
                    services: report.cancelledServices,
                    baseCurrency: report.baseCurrency
                )
            } else {
                reportPlaceholder
            }

        case .yearly:
            if let report = store.yearlyReport {
                if !report.missingCurrencies.isEmpty {
                    missingCurrenciesBanner(report.missingCurrencies)
                }
                yearlyHeroSection(report)
                if !report.monthlySpendSeries.isEmpty {
                    HairlineDivider()
                    monthBarChartSection(
                        titleKey: "reports_monthly_spend_chart_title",
                        items: report.monthlySpendSeries,
                        heaviestMonth: report.heaviestPastMonth,
                        heaviestAmount: report.heaviestPastMonthAmount.value,
                        baseCurrency: report.baseCurrency
                    )
                }
                if !report.upcomingYearHeatmap.isEmpty {
                    HairlineDivider()
                    monthBarChartSection(
                        titleKey: "reports_upcoming_load_chart_title",
                        subtitleText: String(format: String(localized: "reports_upcoming_year_format"), report.upcomingYear),
                        items: report.upcomingYearHeatmap,
                        heaviestMonth: report.heaviestUpcomingMonth,
                        heaviestAmount: report.heaviestUpcomingMonthAmount.value,
                        baseCurrency: report.baseCurrency
                    )
                }
                if !report.categoryBreakdown.isEmpty {
                    HairlineDivider()
                    categorySection(report.categoryBreakdown, baseCurrency: report.baseCurrency)
                }
                HairlineDivider()
                priceIncreasesSection(report.topPriceIncreases)
                HairlineDivider()
                cancelledSavingsSection(
                    periodTitle: "reports_cancelled_year_label",
                    periodSavings: report.cancelledSavingsInYear.value,
                    annualizedSavings: report.cancelledAnnualizedSavings.value,
                    services: report.cancelledServices,
                    baseCurrency: report.baseCurrency
                )
            } else {
                reportPlaceholder
            }
        }
    }

    @ViewBuilder
    private var reportPlaceholder: some View {
        if store.isLoading {
            ProgressView()
                .frame(maxWidth: .infinity, minHeight: 200)
        } else {
            VStack(alignment: .leading, spacing: 8) {
                Text("reports_empty_title")
                    .font(.headline)
                    .foregroundStyle(RecuraColors.text)
                Text("reports_empty_body")
                    .font(.subheadline)
                    .foregroundStyle(RecuraColors.textSecondary)
            }
            .padding(.vertical, 20)
        }
    }

    private func monthlyHeroSection(_ report: MonthlyWrappedResponseDTO) -> some View {
        VStack(alignment: .leading, spacing: 14) {
            VStack(alignment: .leading, spacing: 6) {
                Text("reports_total_spent_label")
                    .font(RecuraTypography.sectionHeader)
                    .foregroundStyle(RecuraColors.textSecondary)
                    .textCase(.uppercase)

                HStack(alignment: .firstTextBaseline, spacing: 10) {
                    MaskedMoneyText(
                        formattedAmount: MoneyFormatter.format(report.totalSpent.value, currencyCode: report.baseCurrency),
                        isPrivate: privacyMode,
                        font: RecuraTypography.heroAmount
                    )

                    if let delta = report.deltaPercent?.value {
                        StatusPill(
                            text: LocalizedStringKey(BillingFormatters.percentChange(delta)),
                            tone: delta > 0 ? .danger : (delta < 0 ? .accent : .neutral)
                        )
                    }
                }
            }

            LazyVGrid(columns: [GridItem(.flexible(), spacing: 10), GridItem(.flexible(), spacing: 10)], spacing: 10) {
                kpiTile(
                    label: "reports_projected_remaining_label",
                    money: MoneyFormatter.format(report.projectedRemaining.value, currencyCode: report.baseCurrency)
                )
                kpiTile(
                    label: "reports_previous_month_label",
                    money: MoneyFormatter.format(report.previousMonthSpent.value, currencyCode: report.baseCurrency)
                )
                kpiTile(
                    label: "reports_payments_count_label",
                    plainValue: "\(report.paymentCount)"
                )
                kpiTile(
                    label: "reports_active_subs_label",
                    plainValue: "\(report.activeSubscriptionCount)"
                )
            }

            if report.underReviewCount > 0 {
                underReviewPotentialCard(
                    count: report.underReviewCount,
                    amount: report.underReviewMonthlyPotential.value,
                    baseCurrency: report.baseCurrency,
                    periodSuffixKey: "reports_potential_monthly_suffix"
                )
            }
        }
    }

    private func yearlyHeroSection(_ report: YearlyWrappedResponseDTO) -> some View {
        VStack(alignment: .leading, spacing: 14) {
            VStack(alignment: .leading, spacing: 6) {
                Text("reports_total_spent_label")
                    .font(RecuraTypography.sectionHeader)
                    .foregroundStyle(RecuraColors.textSecondary)
                    .textCase(.uppercase)

                HStack(alignment: .firstTextBaseline, spacing: 10) {
                    MaskedMoneyText(
                        formattedAmount: MoneyFormatter.format(report.totalSpent.value, currencyCode: report.baseCurrency),
                        isPrivate: privacyMode,
                        font: RecuraTypography.heroAmount
                    )

                    if let delta = report.deltaPercent?.value {
                        StatusPill(
                            text: LocalizedStringKey(BillingFormatters.percentChange(delta)),
                            tone: delta > 0 ? .danger : (delta < 0 ? .accent : .neutral)
                        )
                    }
                }
            }

            LazyVGrid(columns: [GridItem(.flexible(), spacing: 10), GridItem(.flexible(), spacing: 10)], spacing: 10) {
                kpiTile(
                    label: "reports_avg_monthly_label",
                    money: MoneyFormatter.format(report.averageMonthlySpend.value, currencyCode: report.baseCurrency)
                )
                kpiTile(
                    label: "reports_previous_year_label",
                    money: MoneyFormatter.format(report.previousYearSpent.value, currencyCode: report.baseCurrency)
                )
                kpiTile(
                    label: "reports_payments_count_label",
                    plainValue: "\(report.paymentCount)"
                )
                kpiTile(
                    label: "reports_active_subs_label",
                    plainValue: "\(report.activeSubscriptionCount)"
                )
            }

            if report.underReviewCount > 0 {
                underReviewPotentialCard(
                    count: report.underReviewCount,
                    amount: report.underReviewYearlyPotential.value,
                    baseCurrency: report.baseCurrency,
                    periodSuffixKey: "reports_potential_yearly_suffix"
                )
            }
        }
    }

    private func monthBarChartSection(
        titleKey: LocalizedStringKey,
        subtitleText: String? = nil,
        items: [WrappedMonthLoadItemDTO],
        heaviestMonth: String?,
        heaviestAmount: Decimal,
        baseCurrency: String
    ) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack(alignment: .firstTextBaseline) {
                Text(titleKey)
                    .font(RecuraTypography.sectionHeader)
                    .foregroundStyle(RecuraColors.textSecondary)
                    .textCase(.uppercase)
                Spacer()
                if let subtitleText {
                    Text(subtitleText)
                        .font(.caption.monospacedDigit())
                        .foregroundStyle(RecuraColors.textMuted)
                }
            }

            if let heaviestMonth, heaviestAmount > 0 {
                HStack(spacing: 8) {
                    Image(systemName: "flame")
                        .font(.caption)
                        .foregroundStyle(RecuraColors.warning)
                    Text(String(format: String(localized: "reports_heaviest_month_format"), fullMonthLabel(heaviestMonth)))
                        .font(.caption.weight(.medium))
                        .foregroundStyle(RecuraColors.textSecondary)
                    Spacer()
                    MaskedMoneyText(
                        formattedAmount: MoneyFormatter.format(heaviestAmount, currencyCode: baseCurrency),
                        isPrivate: privacyMode,
                        font: .caption.weight(.semibold).monospacedDigit(),
                        color: RecuraColors.warning
                    )
                }
                .padding(.horizontal, 12)
                .padding(.vertical, 8)
                .background(RecuraColors.warningSoft, in: RoundedRectangle(cornerRadius: 10, style: .continuous))
            }

            if !privacyMode {
                Chart(items) { item in
                    BarMark(
                        x: .value("Month", shortMonthLabel(item.month)),
                        y: .value("Amount", item.amount.value)
                    )
                    .foregroundStyle(item.isHeaviest ? RecuraColors.warning : RecuraColors.accent)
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
                    .padding(.vertical, 12)
            }
        }
    }

    private func categorySection(_ categories: [WrappedCategoryItemDTO], baseCurrency: String) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            Text("dashboard_categories_section")
                .font(RecuraTypography.sectionHeader)
                .foregroundStyle(RecuraColors.textSecondary)
                .textCase(.uppercase)

            if !privacyMode {
                Chart(categories) { item in
                    BarMark(
                        x: .value("Amount", item.amount.value),
                        y: .value("Category", item.categoryName)
                    )
                    .foregroundStyle(RecuraColors.fromHex(item.colorHex))
                    .cornerRadius(4)
                }
                .chartXAxis(.hidden)
                .chartYAxis(.hidden)
                .frame(height: CGFloat(max(categories.count, 1)) * 22)
            }

            VStack(spacing: 10) {
                ForEach(categories) { item in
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
                            formattedAmount: MoneyFormatter.format(item.amount.value, currencyCode: baseCurrency),
                            isPrivate: privacyMode,
                            font: RecuraTypography.moneySecondary
                        )
                    }
                }
            }
        }
    }

    private func priceIncreasesSection(_ increases: [WrappedPriceIncreaseItemDTO]) -> some View {
        VStack(alignment: .leading, spacing: 10) {
            Text("reports_price_increases_section")
                .font(RecuraTypography.sectionHeader)
                .foregroundStyle(RecuraColors.textSecondary)
                .textCase(.uppercase)

            if increases.isEmpty {
                Text("reports_price_increases_empty")
                    .font(.subheadline)
                    .foregroundStyle(RecuraColors.textSecondary)
                    .padding(.vertical, 6)
            } else {
                VStack(spacing: 0) {
                    ForEach(Array(increases.enumerated()), id: \.element.id) { index, item in
                        Button {
                            onOpenSubscription(item.subscriptionId)
                        } label: {
                            HStack(spacing: 10) {
                                VStack(alignment: .leading, spacing: 2) {
                                    Text(item.subscriptionName)
                                        .font(.subheadline.weight(.medium))
                                        .foregroundStyle(RecuraColors.text)
                                    Text(BillingFormatters.shortDate(item.changedOn))
                                        .font(.caption)
                                        .foregroundStyle(RecuraColors.textMuted)
                                }
                                Spacer()
                                VStack(alignment: .trailing, spacing: 2) {
                                    MaskedMoneyText(
                                        formattedAmount: MoneyFormatter.format(item.currentAmount.value, currencyCode: item.currency),
                                        isPrivate: privacyMode,
                                        font: RecuraTypography.moneySecondary
                                    )
                                    MaskedMoneyText(
                                        formattedAmount: MoneyFormatter.format(item.previousAmount.value, currencyCode: item.currency),
                                        isPrivate: privacyMode,
                                        font: .caption2.monospacedDigit(),
                                        color: RecuraColors.textMuted
                                    )
                                    .strikethrough(!privacyMode)
                                }
                                StatusPill(
                                    text: LocalizedStringKey(BillingFormatters.percentChange(item.percentChange.value)),
                                    tone: item.percentChange.value > 0 ? .danger : .accent
                                )
                            }
                            .padding(.vertical, 10)
                            .contentShape(Rectangle())
                        }
                        .buttonStyle(.plain)

                        if index < increases.count - 1 {
                            HairlineDivider()
                        }
                    }
                }
            }
        }
    }

    private func cancelledSavingsSection(
        periodTitle: LocalizedStringKey,
        periodSavings: Decimal,
        annualizedSavings: Decimal?,
        services: [WrappedCancelledServiceItemDTO],
        baseCurrency: String
    ) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            Text("reports_cancelled_savings_section")
                .font(RecuraTypography.sectionHeader)
                .foregroundStyle(RecuraColors.textSecondary)
                .textCase(.uppercase)

            HStack(spacing: 12) {
                VStack(alignment: .leading, spacing: 2) {
                    Text(periodTitle)
                        .font(.caption)
                        .foregroundStyle(RecuraColors.textMuted)
                    MaskedMoneyText(
                        formattedAmount: MoneyFormatter.format(periodSavings, currencyCode: baseCurrency),
                        isPrivate: privacyMode,
                        font: .title3.weight(.semibold).monospacedDigit(),
                        color: RecuraColors.accent
                    )
                }

                if let annualizedSavings {
                    Spacer()
                    VStack(alignment: .trailing, spacing: 2) {
                        Text("reports_cancelled_annualized_label")
                            .font(.caption)
                            .foregroundStyle(RecuraColors.textMuted)
                        MaskedMoneyText(
                            formattedAmount: MoneyFormatter.format(annualizedSavings, currencyCode: baseCurrency),
                            isPrivate: privacyMode,
                            font: .title3.weight(.semibold).monospacedDigit(),
                            color: RecuraColors.accent
                        )
                    }
                }
            }

            if services.isEmpty {
                Text("reports_cancelled_empty")
                    .font(.subheadline)
                    .foregroundStyle(RecuraColors.textSecondary)
                    .padding(.vertical, 4)
            } else {
                VStack(spacing: 0) {
                    ForEach(Array(services.enumerated()), id: \.element.id) { index, svc in
                        HStack {
                            VStack(alignment: .leading, spacing: 2) {
                                Text(svc.name)
                                    .font(.subheadline.weight(.medium))
                                    .foregroundStyle(RecuraColors.text)
                                Text(BillingFormatters.shortDate(svc.cancelledOn))
                                    .font(.caption)
                                    .foregroundStyle(RecuraColors.textMuted)
                            }
                            Spacer()
                            VStack(alignment: .trailing, spacing: 2) {
                                MaskedMoneyText(
                                    formattedAmount: MoneyFormatter.format(svc.savedAmountInPeriod.value, currencyCode: baseCurrency),
                                    isPrivate: privacyMode,
                                    font: RecuraTypography.moneySecondary,
                                    color: RecuraColors.accent
                                )
                                MaskedMoneyText(
                                    formattedAmount: String(
                                        format: String(localized: "dashboard_per_year_format"),
                                        MoneyFormatter.format(svc.annualizedSavings.value, currencyCode: baseCurrency)
                                    ),
                                    isPrivate: privacyMode,
                                    font: .caption2.monospacedDigit(),
                                    color: RecuraColors.textMuted
                                )
                            }
                        }
                        .padding(.vertical, 8)

                        if index < services.count - 1 {
                            HairlineDivider()
                        }
                    }
                }
            }
        }
    }

    private func kpiTile(label: LocalizedStringKey, money: String) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(label)
                .font(.caption)
                .foregroundStyle(RecuraColors.textMuted)
                .lineLimit(1)
            MaskedMoneyText(
                formattedAmount: money,
                isPrivate: privacyMode,
                font: RecuraTypography.moneyPrimary
            )
        }
        .padding(12)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(RecuraColors.surface, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 12, style: .continuous)
                .stroke(RecuraColors.border, lineWidth: 1)
        )
    }

    private func kpiTile(label: LocalizedStringKey, plainValue: String) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(label)
                .font(.caption)
                .foregroundStyle(RecuraColors.textMuted)
                .lineLimit(1)
            Text(plainValue)
                .font(RecuraTypography.moneyPrimary)
                .foregroundStyle(RecuraColors.text)
        }
        .padding(12)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(RecuraColors.surface, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 12, style: .continuous)
                .stroke(RecuraColors.border, lineWidth: 1)
        )
    }

    private func underReviewPotentialCard(
        count: Int,
        amount: Decimal,
        baseCurrency: String,
        periodSuffixKey: LocalizedStringKey
    ) -> some View {
        HStack(spacing: 10) {
            Image(systemName: "magnifyingglass.circle")
                .font(.title3)
                .foregroundStyle(RecuraColors.warning)
            VStack(alignment: .leading, spacing: 2) {
                Text(String(format: String(localized: "dashboard_review_card_title_format"), count))
                    .font(.subheadline.weight(.medium))
                    .foregroundStyle(RecuraColors.text)
                HStack(spacing: 4) {
                    MaskedMoneyText(
                        formattedAmount: MoneyFormatter.format(amount, currencyCode: baseCurrency),
                        isPrivate: privacyMode,
                        font: .caption.weight(.semibold).monospacedDigit(),
                        color: RecuraColors.warning
                    )
                    Text(periodSuffixKey)
                        .font(.caption)
                        .foregroundStyle(RecuraColors.textSecondary)
                }
            }
            Spacer()
        }
        .padding(12)
        .background(RecuraColors.warningSoft, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
    }

    private func missingCurrenciesBanner(_ currencies: [String]) -> some View {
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

    private var periodTitle: String {
        switch store.periodKind {
        case .monthly:
            store.selectedMonth.localizedTitle()
        case .yearly:
            String(store.selectedYear)
        }
    }

    private func shortMonthLabel(_ ym: String) -> String {
        YearMonth(isoString: ym)?.shortMonthLabel() ?? ym
    }

    private func fullMonthLabel(_ ym: String) -> String {
        YearMonth(isoString: ym)?.localizedTitle() ?? ym
    }

    private func percentText(_ value: Decimal) -> String {
        let formatter = NumberFormatter()
        formatter.numberStyle = .decimal
        formatter.minimumFractionDigits = 0
        formatter.maximumFractionDigits = 1
        return "\(formatter.string(from: NSDecimalNumber(decimal: value)) ?? "\(value)")%"
    }
}
