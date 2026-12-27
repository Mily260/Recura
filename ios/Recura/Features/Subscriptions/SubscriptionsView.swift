import SwiftUI

struct SubscriptionsView: View {
    @Bindable var store: LedgerStore
    let privacyMode: Bool
    var selectedSubscriptionId: String? = nil
    let onOpenSubscription: (String) -> Void
    var onSubscriptionDeleted: ((String) -> Void)? = nil

    @State private var pendingDelete: SubscriptionDTO?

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
                        Button {
                            onOpenSubscription(sub.id)
                        } label: {
                            subscriptionRow(sub, priceChange: priceChanges[sub.id])
                        }
                        .buttonStyle(.plain)
                        .listRowBackground(
                            selectedSubscriptionId == sub.id ? RecuraColors.accentSoft : RecuraColors.background
                        )
                        .listRowSeparatorTint(RecuraColors.border)
                        .swipeActions(edge: .trailing, allowsFullSwipe: false) {
                            Button(role: .destructive) {
                                pendingDelete = sub
                            } label: {
                                Label("action_delete", systemImage: "trash")
                            }
                        }
                        .swipeActions(edge: .leading, allowsFullSwipe: false) {
                            if sub.status.caseInsensitiveCompare("Cancelled") != .orderedSame {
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
                            }
                        }
                    }
                }
            }
            .listStyle(.plain)
            .scrollContentBackground(.hidden)
        }
        .background(RecuraColors.background.ignoresSafeArea())
        .navigationBarTitleDisplayMode(.inline)
        .searchable(text: $store.criteria.query, prompt: Text("subscriptions_search_placeholder"))
        .refreshable {
            await store.refreshAll()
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

    private func subscriptionRow(_ sub: SubscriptionDTO, priceChange: PriceChangeSummaryDTO?) -> some View {
        let promoActive = SubscriptionFilter.isPromoActive(sub)
        let effective = SubscriptionFilter.effectiveAmount(sub)

        return HStack(spacing: 12) {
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

                    if promoActive {
                        StatusPill(text: "badge_promo", tone: .warning)
                    }

                    if let change = priceChange, change.percentChange.value != 0 {
                        StatusPill(
                            text: LocalizedStringKey(BillingFormatters.percentChange(change.percentChange.value)),
                            tone: change.percentChange.value > 0 ? .danger : .accent
                        )
                    }
                }

                HStack(spacing: 6) {
                    Text(BillingFormatters.cadence(unit: sub.intervalUnit, count: sub.intervalCount))
                    Text("·")
                    Text(BillingFormatters.shortDate(sub.nextBillingDate))
                }
                .font(.caption.monospacedDigit())
                .foregroundStyle(RecuraColors.textSecondary)
            }

            Spacer(minLength: 8)

            VStack(alignment: .trailing, spacing: 2) {
                MaskedMoneyText(
                    formattedAmount: MoneyFormatter.format(effective, currencyCode: sub.currency),
                    isPrivate: privacyMode,
                    font: RecuraTypography.moneyPrimary
                )
                if promoActive {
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
