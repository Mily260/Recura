import SwiftUI

struct SubscriptionsView: View {
    @Bindable var store: LedgerStore
    let privacyMode: Bool
    var selectedSubscriptionId: String? = nil
    let onOpenSubscription: (String) -> Void
    var onSubscriptionDeleted: ((String) -> Void)? = nil

    @State private var pendingDelete: SubscriptionDTO?
    @State private var showBulkCancelConfirm = false

    private static let statuses = ["Active", "Trial", "Paused", "Cancelled"]

    var body: some View {
        let items = store.filteredSubscriptions
        let priceChanges = store.priceChangeBySubscriptionId

        VStack(spacing: 0) {
            if store.isOffline {
                OfflineBannerView(lastSyncedAt: store.lastSyncedAt)
                    .padding(.horizontal, 16)
                    .padding(.top, 8)
            }

            filterBar
                .padding(.vertical, 8)

            List {
                if items.isEmpty {
                    VStack(alignment: .leading, spacing: 8) {
                        Text(store.subscriptions.isEmpty ? "subscriptions_empty_title" : "subscriptions_no_matches_title")
                            .font(.headline)
                            .foregroundStyle(RecuraColors.text)
                        Text("subscriptions_empty_body")
                            .font(.subheadline)
                            .foregroundStyle(RecuraColors.textSecondary)
                    }
                    .padding(.vertical, 24)
                    .listRowSeparator(.hidden)
                    .listRowBackground(RecuraColors.background)
                } else {
                    ForEach(items) { sub in
                        let isActive = sub.status.caseInsensitiveCompare("Active") == .orderedSame
                        let isSelectedForSim = store.selectedForSimulation.contains(sub.id)
                        Button {
                            if store.isSimulationMode {
                                if isActive {
                                    store.toggleSimulationSelection(for: sub)
                                }
                            } else {
                                onOpenSubscription(sub.id)
                            }
                        } label: {
                            subscriptionRow(
                                sub,
                                priceChange: priceChanges[sub.id],
                                isActive: isActive,
                                isSelectedForSim: isSelectedForSim
                            )
                        }
                        .buttonStyle(.plain)
                        .disabled(store.isSimulationMode && !isActive)
                        .opacity(store.isSimulationMode && !isActive ? 0.5 : 1.0)
                        .listRowBackground(
                            (isSelectedForSim || selectedSubscriptionId == sub.id)
                                ? RecuraColors.accentSoft
                                : RecuraColors.background
                        )
                        .listRowSeparatorTint(RecuraColors.border)
                        .swipeActions(edge: .trailing, allowsFullSwipe: false) {
                            if !store.isSimulationMode {
                                Button(role: .destructive) {
                                    pendingDelete = sub
                                } label: {
                                    Label("action_delete", systemImage: "trash")
                                }
                            }
                        }
                        .swipeActions(edge: .leading, allowsFullSwipe: false) {
                            if !store.isSimulationMode, sub.status.caseInsensitiveCompare("Cancelled") != .orderedSame {
                                let isPaused = sub.status.caseInsensitiveCompare("Paused") == .orderedSame
                                Button {
                                    Task { _ = await store.togglePauseResume(sub) }
                                } label: {
                                    Label(
                                        isPaused ? "action_resume" : "action_pause",
                                        systemImage: isPaused ? "play.fill" : "pause.fill"
                                    )
                                }
                                .tint(RecuraColors.accent)

                                if sub.isUnderReview || SubscriptionFilter.isAuditDue(sub) {
                                    Button {
                                        Task { _ = await store.confirmSubscriptionUsage(id: sub.id) }
                                    } label: {
                                        Label("action_still_using", systemImage: "checkmark.seal")
                                    }
                                    .tint(RecuraColors.accent)
                                }

                                Button {
                                    Task { _ = await store.setSubscriptionReview(id: sub.id, isUnderReview: !sub.isUnderReview) }
                                } label: {
                                    Label(
                                        sub.isUnderReview ? "action_clear_review" : "action_flag_review",
                                        systemImage: sub.isUnderReview ? "flag.slash" : "flag"
                                    )
                                }
                                .tint(RecuraColors.warning)
                            }
                        }
                    }
                }
            }
            .listStyle(.plain)
            .scrollContentBackground(.hidden)
        }
        .safeAreaInset(edge: .bottom) {
            if store.isSimulationMode {
                whatIfBottomBar
                    .padding(.horizontal, 16)
                    .padding(.bottom, 10)
            }
        }
        .background(RecuraColors.background.ignoresSafeArea())
        .navigationBarTitleDisplayMode(.inline)
        .searchable(text: $store.criteria.query, prompt: Text("subscriptions_search_placeholder"))
        .refreshable {
            await store.refreshAll()
        }
        .alert(
            "confirm_bulk_cancel_title",
            isPresented: $showBulkCancelConfirm
        ) {
            Button("whatif_cancel_selected_button", role: .destructive) {
                Task { _ = await store.bulkCancelSelected() }
            }
            Button("action_cancel", role: .cancel) {}
        } message: {
            Text(String(format: String(localized: "confirm_bulk_cancel_message_format"), store.selectedForSimulation.count))
        }
        .alert(
            "confirm_delete_subscription_title",
            isPresented: Binding(
                get: { pendingDelete != nil },
                set: { if !$0 { pendingDelete = nil } }
            ),
            presenting: pendingDelete
        ) { sub in
            Button("action_delete", role: .destructive) {
                pendingDelete = nil
                Task {
                    if await store.deleteSubscription(id: sub.id) {
                        onSubscriptionDeleted?(sub.id)
                    }
                }
            }
            Button("action_cancel", role: .cancel) {
                pendingDelete = nil
            }
        } message: { sub in
            Text(String(format: String(localized: "confirm_delete_subscription_message"), sub.name))
        }
    }

    private var filterBar: some View {
        ScrollView(.horizontal, showsIndicators: false) {
            RecuraGlassGroup(spacing: 8) {
                HStack(spacing: 8) {
                    // What-If simulator toggle chip
                    Button {
                        store.toggleSimulationMode()
                    } label: {
                        HStack(spacing: 5) {
                            Image(systemName: store.isSimulationMode ? "checkmark.circle.fill" : "sparkles")
                                .font(.caption2.weight(.semibold))
                            Text("whatif_toggle_button")
                                .font(.caption.weight(.medium))
                                .lineLimit(1)
                        }
                        .foregroundStyle(store.isSimulationMode ? RecuraColors.accent : RecuraColors.text)
                        .padding(.horizontal, 12)
                        .padding(.vertical, 7)
                        .recuraGlassSurface(in: Capsule(), tint: store.isSimulationMode ? RecuraColors.accent : nil, interactive: true)
                    }

                    // Under review filter chip
                    Button {
                        store.criteria.underReviewOnly.toggle()
                    } label: {
                        let count = store.underReviewCount
                        let label = count > 0
                            ? "\(String(localized: "filter_under_review")) (\(count))"
                            : String(localized: "filter_under_review")
                        HStack(spacing: 5) {
                            Image(systemName: store.criteria.underReviewOnly ? "flag.fill" : "flag")
                                .font(.caption2.weight(.semibold))
                            Text(label)
                                .font(.caption.weight(.medium))
                                .lineLimit(1)
                        }
                        .foregroundStyle(store.criteria.underReviewOnly ? RecuraColors.warning : RecuraColors.text)
                        .padding(.horizontal, 12)
                        .padding(.vertical, 7)
                        .recuraGlassSurface(in: Capsule(), tint: store.criteria.underReviewOnly ? RecuraColors.warning : nil, interactive: true)
                    }

                    // Status menu
                    Menu {
                        Button("filter_all") { store.criteria.status = nil }
                        ForEach(Self.statuses, id: \.self) { status in
                            Button(statusTitleKey(status)) { store.criteria.status = status }
                        }
                    } label: {
                        filterPillLabel(
                            title: store.criteria.status.map { String(localized: statusLocalizationResource($0)) }
                                ?? String(localized: "filter_status"),
                            active: store.criteria.status != nil
                        )
                    }

                    // Category menu
                    if !store.categories.isEmpty {
                        Menu {
                            Button("filter_all") { store.criteria.categoryId = nil }
                            ForEach(store.categories) { cat in
                                Button(cat.name) { store.criteria.categoryId = cat.id }
                            }
                        } label: {
                            let activeName = store.categories.first { $0.id == store.criteria.categoryId }?.name
                            filterPillLabel(
                                title: activeName ?? String(localized: "filter_category"),
                                active: store.criteria.categoryId != nil
                            )
                        }
                    }

                    // Payment method menu
                    if !store.paymentMethods.isEmpty {
                        Menu {
                            Button("filter_all") { store.criteria.paymentMethodId = nil }
                            ForEach(store.paymentMethods) { pm in
                                Button(pm.name) { store.criteria.paymentMethodId = pm.id }
                            }
                        } label: {
                            let activeName = store.paymentMethods.first { $0.id == store.criteria.paymentMethodId }?.name
                            filterPillLabel(
                                title: activeName ?? String(localized: "filter_payment_method"),
                                active: store.criteria.paymentMethodId != nil
                            )
                        }
                    }

                    // Currency menu
                    if store.availableCurrencies.count > 1 {
                        Menu {
                            Button("filter_all") { store.criteria.currency = nil }
                            ForEach(store.availableCurrencies, id: \.self) { code in
                                Button(code) { store.criteria.currency = code }
                            }
                        } label: {
                            filterPillLabel(
                                title: store.criteria.currency ?? String(localized: "filter_currency"),
                                active: store.criteria.currency != nil
                            )
                        }
                    }

                    // Sort menu
                    Menu {
                        ForEach(SubscriptionSort.allCases) { option in
                            Button {
                                store.criteria.sort = option
                            } label: {
                                if store.criteria.sort == option {
                                    Label(option.titleKey, systemImage: "checkmark")
                                } else {
                                    Text(option.titleKey)
                                }
                            }
                        }
                    } label: {
                        filterPillLabel(
                            title: String(localized: "filter_sort"),
                            systemImage: "arrow.up.arrow.down",
                            active: store.criteria.sort != .nextBilling
                        )
                    }

                    if store.criteria.hasActiveFilters {
                        Button {
                            store.resetFilters()
                        } label: {
                            Image(systemName: "xmark")
                                .font(.caption.weight(.semibold))
                                .foregroundStyle(RecuraColors.textSecondary)
                                .padding(.horizontal, 10)
                                .padding(.vertical, 7)
                                .recuraGlassSurface(in: Capsule(), interactive: true)
                        }
                        .accessibilityLabel(Text("filter_reset"))
                    }
                }
                .padding(.horizontal, 16)
                .padding(.vertical, 2)
                .buttonStyle(.plain)
            }
        }
    }

    private func filterPillLabel(title: String, systemImage: String? = nil, active: Bool) -> some View {
        HStack(spacing: 4) {
            if let systemImage {
                Image(systemName: systemImage)
                    .font(.caption2.weight(.semibold))
            }
            Text(title)
                .font(.caption.weight(.medium))
                .lineLimit(1)
            Image(systemName: "chevron.down")
                .font(.caption2)
        }
        .foregroundStyle(active ? RecuraColors.accent : RecuraColors.text)
        .padding(.horizontal, 12)
        .padding(.vertical, 7)
        .recuraGlassSurface(in: Capsule(), tint: active ? RecuraColors.accent : nil, interactive: true)
    }

    private var whatIfBottomBar: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 8) {
                Text(String(format: String(localized: "whatif_selected_count_format"), store.selectedForSimulation.count))
                    .font(.caption.weight(.semibold))
                    .foregroundStyle(RecuraColors.text)

                if store.isComputingWhatIf {
                    ProgressView()
                        .controlSize(.mini)
                }

                Spacer()

                Button("whatif_done_button") {
                    store.toggleSimulationMode()
                }
                .font(.caption.weight(.semibold))
                .foregroundStyle(RecuraColors.textSecondary)
            }

            if let error = store.whatIfErrorMessage {
                Text(error)
                    .font(.caption)
                    .foregroundStyle(RecuraColors.danger)
            } else if let result = store.whatIfResult, !store.selectedForSimulation.isEmpty {
                HStack(spacing: 12) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("whatif_monthly_savings_label")
                            .font(.caption2)
                            .foregroundStyle(RecuraColors.textMuted)
                        MaskedMoneyText(
                            formattedAmount: MoneyFormatter.format(result.savingsMonthly.value, currencyCode: result.baseCurrency),
                            isPrivate: privacyMode,
                            font: .subheadline.weight(.semibold).monospacedDigit(),
                            color: RecuraColors.accent
                        )
                    }

                    VStack(alignment: .leading, spacing: 2) {
                        Text("whatif_yearly_savings_label")
                            .font(.caption2)
                            .foregroundStyle(RecuraColors.textMuted)
                        MaskedMoneyText(
                            formattedAmount: MoneyFormatter.format(result.savingsYearly.value, currencyCode: result.baseCurrency),
                            isPrivate: privacyMode,
                            font: .subheadline.weight(.semibold).monospacedDigit(),
                            color: RecuraColors.accent
                        )
                    }

                    Spacer(minLength: 4)

                    VStack(alignment: .trailing, spacing: 2) {
                        Text("whatif_projected_label")
                            .font(.caption2)
                            .foregroundStyle(RecuraColors.textMuted)
                        MaskedMoneyText(
                            formattedAmount: MoneyFormatter.format(result.projectedMonthlyTotal.value, currencyCode: result.baseCurrency),
                            isPrivate: privacyMode,
                            font: .subheadline.weight(.semibold).monospacedDigit()
                        )
                    }

                    if !privacyMode {
                        StatusPill(
                            text: LocalizedStringKey("-\(percentText(result.savingsPercent.value))"),
                            tone: .accent
                        )
                    }
                }

                if !result.missingCurrencies.isEmpty {
                    Text(String(format: String(localized: "dashboard_missing_fx_format"), result.missingCurrencies.joined(separator: ", ")))
                        .font(.caption2)
                        .foregroundStyle(RecuraColors.warning)
                }
            } else {
                Text("whatif_hint_select_active")
                    .font(.caption)
                    .foregroundStyle(RecuraColors.textSecondary)
            }

            if !store.selectedForSimulation.isEmpty {
                HStack(spacing: 10) {
                    Button {
                        Task { _ = await store.bulkFlagSelectedForReview() }
                    } label: {
                        Label("whatif_flag_review_button", systemImage: "flag")
                            .font(.caption.weight(.semibold))
                            .frame(maxWidth: .infinity)
                            .padding(.vertical, 4)
                    }
                    .recuraGlassButtonStyle(prominent: false)
                    .tint(RecuraColors.warning)
                    .disabled(store.isMutating)

                    Button(role: .destructive) {
                        showBulkCancelConfirm = true
                    } label: {
                        Label("whatif_cancel_selected_button", systemImage: "xmark.circle")
                            .font(.caption.weight(.semibold))
                            .frame(maxWidth: .infinity)
                            .padding(.vertical, 4)
                    }
                    .recuraGlassButtonStyle(prominent: false)
                    .tint(RecuraColors.danger)
                    .disabled(store.isMutating)
                }
            }
        }
        .padding(14)
        .recuraGlassSurface(in: RoundedRectangle(cornerRadius: 18, style: .continuous))
    }

    private func subscriptionRow(
        _ sub: SubscriptionDTO,
        priceChange: PriceChangeSummaryDTO?,
        isActive: Bool,
        isSelectedForSim: Bool
    ) -> some View {
        let promoActive = SubscriptionFilter.isPromoActive(sub)
        let effective = SubscriptionFilter.effectiveAmount(sub)
        let auditDue = SubscriptionFilter.isAuditDue(sub)

        return HStack(spacing: 12) {
            if store.isSimulationMode {
                Image(systemName: isSelectedForSim ? "checkmark.circle.fill" : "circle")
                    .font(.title3)
                    .foregroundStyle(isSelectedForSim ? RecuraColors.accent : (isActive ? RecuraColors.textMuted : RecuraColors.border))
            }

            ServiceIconView(icon: sub.icon ?? sub.catalogSlug, fallbackName: sub.name, size: 38)

            VStack(alignment: .leading, spacing: 4) {
                HStack(spacing: 6) {
                    Text(sub.name)
                        .font(.body.weight(.medium))
                        .foregroundStyle(RecuraColors.text)
                        .lineLimit(1)

                    if sub.status.caseInsensitiveCompare("Active") != .orderedSame {
                        StatusPill(text: statusTitleKey(sub.status), tone: statusTone(sub.status))
                    }

                    if sub.isUnderReview {
                        StatusPill(text: "badge_under_review", tone: .warning)
                    } else if auditDue {
                        StatusPill(text: "badge_audit_due", tone: .warning)
                    }

                    if promoActive {
                        StatusPill(text: "badge_promo", tone: .warning)
                    }

                    if let change = priceChange, change.percentChange.value != 0 {
                        StatusPill(
                            text: LocalizedStringKey(BillingFormatters.percentChange(change.percentChange.value)),
                            tone: change.percentChange.value > 0 ? .danger : .accent
                        )
                    }

                    if sub.activeSharesCount > 0 {
                        StatusPill(text: "badge_shared", tone: .neutral)
                    }
                }

                HStack(spacing: 6) {
                    Text(BillingFormatters.cadence(unit: sub.intervalUnit, count: sub.intervalCount))
                    Text("·")
                    Text(BillingFormatters.shortDate(sub.nextBillingDate))
                }
                .font(.caption.monospacedDigit())
                .foregroundStyle(RecuraColors.textSecondary)

                if let deadline = sub.cancellationDeadline {
                    let daysLeft = CalendarDate.today().days(until: deadline)
                    let toneColor = daysLeft <= 14 ? RecuraColors.warning : RecuraColors.textMuted
                    Text(
                        String(
                            format: String(localized: "dashboard_contract_cancel_by_format"),
                            BillingFormatters.shortDate(deadline)
                        )
                    )
                    .font(.caption2.weight(.medium).monospacedDigit())
                    .foregroundStyle(toneColor)
                }
            }

            Spacer(minLength: 8)

            VStack(alignment: .trailing, spacing: 2) {
                MaskedMoneyText(
                    formattedAmount: MoneyFormatter.format(effective, currencyCode: sub.currency),
                    isPrivate: privacyMode,
                    font: RecuraTypography.moneyPrimary
                )
                if sub.activeSharesCount > 0, let ownerAmt = sub.ownerAmountOriginal?.value {
                    MaskedMoneyText(
                        formattedAmount: String(
                            format: String(localized: "subscription_owner_share_short_format"),
                            MoneyFormatter.format(ownerAmt, currencyCode: sub.currency)
                        ),
                        isPrivate: privacyMode,
                        font: .caption2.monospacedDigit(),
                        color: RecuraColors.accent
                    )
                } else if promoActive {
                    MaskedMoneyText(
                        formattedAmount: MoneyFormatter.format(sub.amount.value, currencyCode: sub.currency),
                        isPrivate: privacyMode,
                        font: .caption.monospacedDigit(),
                        color: RecuraColors.textMuted
                    )
                    .strikethrough(!privacyMode)
                }
            }
        }
        .padding(.vertical, 6)
        .contentShape(Rectangle())
    }

    private func percentText(_ value: Decimal) -> String {
        let formatter = NumberFormatter()
        formatter.numberStyle = .decimal
        formatter.minimumFractionDigits = 0
        formatter.maximumFractionDigits = 1
        return "\(formatter.string(from: NSDecimalNumber(decimal: value)) ?? "\(value)")%"
    }

    private func statusTone(_ status: String) -> StatusPill.Tone {
        switch status.lowercased() {
        case "active": .accent
        case "trial": .warning
        case "cancelled": .danger
        default: .neutral
        }
    }

    private func statusTitleKey(_ status: String) -> LocalizedStringKey {
        switch status.lowercased() {
        case "active": "status_active"
        case "trial": "status_trial"
        case "paused": "status_paused"
        case "cancelled": "status_cancelled"
        default: LocalizedStringKey(status)
        }
    }

    private func statusLocalizationResource(_ status: String) -> String.LocalizationValue {
        switch status.lowercased() {
        case "active": "status_active"
        case "trial": "status_trial"
        case "paused": "status_paused"
        case "cancelled": "status_cancelled"
        default: String.LocalizationValue(status)
        }
    }
}
