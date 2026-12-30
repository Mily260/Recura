import Charts
import SafariServices
import SwiftUI

struct SubscriptionDetailView: View {
    let subscriptionId: String
    let store: LedgerStore
    let privacyMode: Bool
    var onDeleted: (() -> Void)? = nil

    @Environment(\.dismiss) private var dismiss
    @State private var detail: SubscriptionDetailBundle?
    @State private var isLoadingDetail = true
    @State private var safariURL: IdentifiableURL?
    @State private var showDeleteConfirm = false
    @State private var showEditSheet = false

    private var subscription: SubscriptionDTO? {
        store.subscription(byId: subscriptionId)
    }

    var body: some View {
        Group {
            if let sub = subscription {
                ScrollView {
                    VStack(alignment: .leading, spacing: 22) {
                        headerSection(sub)
                        HairlineDivider()
                        billingDetailsSection(sub)
                        HairlineDivider()
                        priceHistorySection(sub)

                        if let records = detail?.paymentRecords, !records.isEmpty {
                            HairlineDivider()
                            paymentRecordsSection(records)
                        }

                        HairlineDivider()
                        actionsSection(sub)
                    }
                    .padding(20)
                }
                .background(RecuraColors.background.ignoresSafeArea())
                .navigationTitle(sub.name)
                .navigationBarTitleDisplayMode(.inline)
                .toolbar {
                    ToolbarItem(placement: .topBarTrailing) {
                        Button("action_edit") {
                            showEditSheet = true
                        }
                    }
                }
                .sheet(isPresented: $showEditSheet) {
                    SubscriptionFormView(
                        store: store,
                        defaultCurrency: sub.currency,
                        editing: sub
                    )
                }
                .sheet(item: $safariURL) { item in
                    SafariSheetView(url: item.url)
                        .ignoresSafeArea()
                }
                .confirmationDialog(
                    "confirm_delete_subscription_title",
                    isPresented: $showDeleteConfirm,
                    titleVisibility: .visible
                ) {
                    Button("action_delete", role: .destructive) {
                        Task {
                            if await store.deleteSubscription(id: sub.id) {
                                if let onDeleted {
                                    onDeleted()
                                } else {
                                    dismiss()
                                }
                            }
                        }
                    }
                    Button("action_cancel", role: .cancel) {}
                } message: {
                    Text(String(format: String(localized: "confirm_delete_subscription_message"), sub.name))
                }
            } else {
                ContentUnavailableView("detail_not_found", systemImage: "doc.questionmark")
                    .background(RecuraColors.background.ignoresSafeArea())
            }
        }
        .task(id: subscriptionId) {
            isLoadingDetail = true
            detail = await store.loadSubscriptionDetail(subscriptionId: subscriptionId)
            isLoadingDetail = false
        }
    }

    private func headerSection(_ sub: SubscriptionDTO) -> some View {
        let promoActive = SubscriptionFilter.isPromoActive(sub)
        let effective = SubscriptionFilter.effectiveAmount(sub)

        return VStack(alignment: .leading, spacing: 14) {
            HStack(spacing: 14) {
                ServiceIconView(icon: sub.icon ?? sub.catalogSlug, fallbackName: sub.name, size: 52)
                VStack(alignment: .leading, spacing: 4) {
                    Text(sub.name)
                        .font(RecuraTypography.screenTitle)
                        .foregroundStyle(RecuraColors.text)
                    HStack(spacing: 6) {
                        StatusPill(text: statusTitleKey(sub.status), tone: statusTone(sub.status))
                        if sub.isUnderReview {
                            StatusPill(text: "badge_under_review", tone: .warning)
                        } else if SubscriptionFilter.isAuditDue(sub) {
                            StatusPill(text: "badge_audit_due", tone: .warning)
                        }
                        if promoActive {
                            StatusPill(text: "badge_promo", tone: .warning)
                        }
                    }
                }
            }

            VStack(alignment: .leading, spacing: 4) {
                HStack(alignment: .firstTextBaseline, spacing: 8) {
                    MaskedMoneyText(
                        formattedAmount: MoneyFormatter.format(effective, currencyCode: sub.currency),
                        isPrivate: privacyMode,
                        font: RecuraTypography.heroAmount
                    )
                    Text(BillingFormatters.cadence(unit: sub.intervalUnit, count: sub.intervalCount))
                        .font(.subheadline)
                        .foregroundStyle(RecuraColors.textSecondary)
                }

                if promoActive, let endsOn = sub.promoEndsOn {
                    Text(
                        String(
                            format: String(localized: "detail_promo_until_format"),
                            BillingFormatters.shortDate(endsOn),
                            MoneyFormatter.format(sub.amount.value, currencyCode: sub.currency)
                        )
                    )
                    .font(.footnote)
                    .foregroundStyle(RecuraColors.warning)
                }
            }
        }
    }

    private func billingDetailsSection(_ sub: SubscriptionDTO) -> some View {
        VStack(alignment: .leading, spacing: 10) {
            Text("detail_billing_section")
                .font(RecuraTypography.sectionHeader)
                .foregroundStyle(RecuraColors.textSecondary)
                .textCase(.uppercase)

            detailRow(label: "detail_next_billing", value: BillingFormatters.shortDate(sub.nextBillingDate))
            detailRow(label: "detail_anchor_date", value: BillingFormatters.shortDate(sub.billingAnchorDate))

            if let trialEnd = sub.trialEndDate {
                detailRow(label: "detail_trial_end", value: BillingFormatters.shortDate(trialEnd))
            }

            if let categoryName = sub.categoryName {
                HStack {
                    Text("filter_category")
                        .font(.subheadline)
                        .foregroundStyle(RecuraColors.textSecondary)
                    Spacer()
                    HStack(spacing: 6) {
                        Circle()
                            .fill(RecuraColors.fromHex(sub.categoryColorHex))
                            .frame(width: 8, height: 8)
                        Text(categoryName)
                            .font(.subheadline.weight(.medium))
                            .foregroundStyle(RecuraColors.text)
                    }
                }
            }

            if let pmName = sub.paymentMethodName {
                detailRow(label: "filter_payment_method", value: pmName)
            }

            detailRow(
                label: "detail_reminder_label",
                value: String(format: String(localized: "detail_reminder_days_format"), sub.notifyDaysBefore)
            )

            if let auditMonths = sub.auditIntervalMonths {
                detailRow(
                    label: "form_audit_interval_label",
                    value: String(format: String(localized: "audit_cycle_months_format"), auditMonths)
                )
            }

            if let nextAudit = sub.nextAuditDate {
                detailRow(label: "detail_next_audit", value: BillingFormatters.shortDate(nextAudit))
            }

            if let notes = sub.notes, !notes.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                VStack(alignment: .leading, spacing: 4) {
                    Text("detail_notes_label")
                        .font(.subheadline)
                        .foregroundStyle(RecuraColors.textSecondary)
                    Text(notes)
                        .font(.subheadline)
                        .foregroundStyle(RecuraColors.text)
                }
                .padding(.top, 4)
            }
        }
    }

    private func priceHistorySection(_ sub: SubscriptionDTO) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            Text("detail_price_history_section")
                .font(RecuraTypography.sectionHeader)
                .foregroundStyle(RecuraColors.textSecondary)
                .textCase(.uppercase)

            if isLoadingDetail {
                ProgressView()
                    .frame(maxWidth: .infinity, alignment: .center)
                    .padding(.vertical, 12)
            } else if let history = detail?.priceHistory {
                HStack {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("detail_lifetime_spend")
                            .font(.caption)
                            .foregroundStyle(RecuraColors.textMuted)
                        MaskedMoneyText(
                            formattedAmount: MoneyFormatter.format(
                                history.lifetimeSpendBase.value,
                                currencyCode: history.baseCurrency
                            ),
                            isPrivate: privacyMode,
                            font: .title3.weight(.semibold).monospacedDigit()
                        )
                    }
                    Spacer()
                    StatusPill(
                        text: "\(history.paymentCount) \(Text("detail_payments_count_suffix"))",
                        tone: .neutral
                    )
                }

                if history.points.count >= 2 && !privacyMode {
                    Chart(history.points) { point in
                        LineMark(
                            x: .value("Date", point.billingDate.toDate() ?? Date()),
                            y: .value("Amount", point.amountOriginal.value)
                        )
                        .interpolationMethod(.stepEnd)
                        .foregroundStyle(RecuraColors.accent)
                        .lineStyle(StrokeStyle(lineWidth: 2))

                        PointMark(
                            x: .value("Date", point.billingDate.toDate() ?? Date()),
                            y: .value("Amount", point.amountOriginal.value)
                        )
                        .foregroundStyle(RecuraColors.accent)
                    }
                    .chartYAxis {
                        AxisMarks(position: .leading)
                    }
                    .frame(height: 160)
                } else if privacyMode && history.points.count >= 2 {
                    Text("detail_chart_hidden_privacy")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.textMuted)
                } else {
                    Text("detail_price_history_empty")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.textSecondary)
                }
            } else if detail?.isOffline == true {
                Text("offline_banner_message")
                    .font(.footnote)
                    .foregroundStyle(RecuraColors.textSecondary)
            } else {
                Text("detail_price_history_empty")
                    .font(.footnote)
                    .foregroundStyle(RecuraColors.textSecondary)
            }
        }
    }

    private func paymentRecordsSection(_ records: [PaymentRecordDTO]) -> some View {
        VStack(alignment: .leading, spacing: 10) {
            Text("detail_payment_records_section")
                .font(RecuraTypography.sectionHeader)
                .foregroundStyle(RecuraColors.textSecondary)
                .textCase(.uppercase)

            VStack(spacing: 0) {
                ForEach(Array(records.prefix(12).enumerated()), id: \.element.id) { index, rec in
                    HStack {
                        Text(BillingFormatters.shortDate(rec.billingDate))
                            .font(.subheadline.monospacedDigit())
                            .foregroundStyle(RecuraColors.text)
                        Spacer()
                        VStack(alignment: .trailing, spacing: 1) {
                            MaskedMoneyText(
                                formattedAmount: MoneyFormatter.format(
                                    rec.amountOriginal.value,
                                    currencyCode: rec.currencyOriginal
                                ),
                                isPrivate: privacyMode,
                                font: RecuraTypography.moneySecondary
                            )
                            if rec.currencyOriginal.caseInsensitiveCompare(rec.currencyBase) != .orderedSame {
                                MaskedMoneyText(
                                    formattedAmount: MoneyFormatter.format(
                                        rec.amountBase.value,
                                        currencyCode: rec.currencyBase
                                    ),
                                    isPrivate: privacyMode,
                                    font: .caption2.monospacedDigit(),
                                    color: RecuraColors.textMuted
                                )
                            }
                        }
                    }
                    .padding(.vertical, 8)

                    if index < min(records.count, 12) - 1 {
                        HairlineDivider()
                    }
                }
            }
        }
    }

    private func actionsSection(_ sub: SubscriptionDTO) -> some View {
        VStack(spacing: 10) {
            if let rawCancel = sub.cancelUrl,
               let url = URL(string: rawCancel),
               let scheme = url.scheme?.lowercased(),
               scheme == "https" || scheme == "http" {
                Button {
                    safariURL = IdentifiableURL(url: url)
                } label: {
                    Label("detail_open_cancel_url", systemImage: "safari")
                        .font(.body.weight(.medium))
                        .frame(maxWidth: .infinity)
                        .padding(.vertical, 6)
                }
                .recuraGlassButtonStyle(prominent: false)
                .tint(RecuraColors.text)
            }

            if sub.status.caseInsensitiveCompare("Cancelled") != .orderedSame {
                if sub.isUnderReview || SubscriptionFilter.isAuditDue(sub) || sub.auditIntervalMonths != nil {
                    Button {
                        Task { _ = await store.confirmSubscriptionUsage(id: sub.id) }
                    } label: {
                        Label("action_still_using", systemImage: "checkmark.seal")
                            .font(.body.weight(.medium))
                            .frame(maxWidth: .infinity)
                            .padding(.vertical, 6)
                    }
                    .recuraGlassButtonStyle(prominent: true)
                    .tint(RecuraColors.accent)
                    .disabled(store.isMutating)
                }

                Button {
                    Task { _ = await store.setSubscriptionReview(id: sub.id, isUnderReview: !sub.isUnderReview) }
                } label: {
                    Label(
                        sub.isUnderReview ? "action_clear_review" : "action_flag_review",
                        systemImage: sub.isUnderReview ? "flag.slash" : "flag"
                    )
                    .font(.body.weight(.medium))
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 6)
                }
                .recuraGlassButtonStyle(prominent: false)
                .tint(RecuraColors.warning)
                .disabled(store.isMutating)

                let isPaused = sub.status.caseInsensitiveCompare("Paused") == .orderedSame
                Button {
                    Task { _ = await store.togglePauseResume(sub) }
                } label: {
                    Label(
                        isPaused ? "action_resume" : "action_pause",
                        systemImage: isPaused ? "play.fill" : "pause.fill"
                    )
                    .font(.body.weight(.medium))
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 6)
                }
                .recuraGlassButtonStyle(prominent: false)
                .tint(RecuraColors.accent)
                .disabled(store.isMutating)
            }

            Button(role: .destructive) {
                showDeleteConfirm = true
            } label: {
                Label("action_delete", systemImage: "trash")
                    .font(.body.weight(.medium))
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 6)
            }
            .recuraGlassButtonStyle(prominent: false)
            .tint(RecuraColors.danger)
            .disabled(store.isMutating)
        }
    }

    private func detailRow(label: LocalizedStringKey, value: String) -> some View {
        HStack {
            Text(label)
                .font(.subheadline)
                .foregroundStyle(RecuraColors.textSecondary)
            Spacer()
            Text(value)
                .font(.subheadline.weight(.medium).monospacedDigit())
                .foregroundStyle(RecuraColors.text)
        }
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
}

private struct IdentifiableURL: Identifiable {
    let url: URL
    var id: String { url.absoluteString }
}

private struct SafariSheetView: UIViewControllerRepresentable {
    let url: URL

    func makeUIViewController(context: Context) -> SFSafariViewController {
        SFSafariViewController(url: url)
    }

    func updateUIViewController(_ uiViewController: SFSafariViewController, context: Context) {}
}
