import SwiftUI

struct CatalogPickerView: View {
    let store: LedgerStore
    let onSelect: (CatalogServiceDTO, CatalogPlanDTO?) -> Void

    @Environment(\.dismiss) private var dismiss
    @State private var query = ""
    @State private var expandedSlug: String?
    @State private var isLoading = false

    private var filteredServices: [CatalogServiceDTO] {
        SubscriptionFormValidator.filterCatalog(store.catalogServices, query: query)
    }

    var body: some View {
        NavigationStack {
            Group {
                if isLoading && store.catalogServices.isEmpty {
                    ProgressView()
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                        .background(RecuraColors.background.ignoresSafeArea())
                } else if filteredServices.isEmpty {
                    ContentUnavailableView("catalog_empty_title", systemImage: "magnifyingglass")
                        .background(RecuraColors.background.ignoresSafeArea())
                } else {
                    List {
                        ForEach(filteredServices) { service in
                            VStack(alignment: .leading, spacing: 10) {
                                Button {
                                    if service.plans.isEmpty {
                                        onSelect(service, nil)
                                        dismiss()
                                    } else {
                                        expandedSlug = (expandedSlug == service.slug) ? nil : service.slug
                                    }
                                } label: {
                                    HStack(spacing: 12) {
                                        ServiceIconView(icon: service.icon, fallbackName: service.name, size: 36)
                                        VStack(alignment: .leading, spacing: 2) {
                                            Text(service.name)
                                                .font(.body.weight(.medium))
                                                .foregroundStyle(RecuraColors.text)
                                            Text(service.category)
                                                .font(.caption)
                                                .foregroundStyle(RecuraColors.textSecondary)
                                        }
                                        Spacer()
                                        if !service.plans.isEmpty {
                                            Image(systemName: expandedSlug == service.slug ? "chevron.up" : "chevron.down")
                                                .font(.caption.weight(.semibold))
                                                .foregroundStyle(RecuraColors.textMuted)
                                        }
                                    }
                                    .contentShape(Rectangle())
                                }
                                .buttonStyle(.plain)

                                if expandedSlug == service.slug {
                                    VStack(spacing: 6) {
                                        ForEach(service.plans) { plan in
                                            Button {
                                                onSelect(service, plan)
                                                dismiss()
                                            } label: {
                                                HStack {
                                                    Text(plan.name)
                                                        .font(.subheadline.weight(.medium))
                                                        .foregroundStyle(RecuraColors.text)
                                                    Spacer()
                                                    Text(
                                                        "\(MoneyFormatter.format(plan.price.value, currencyCode: service.defaultCurrency)) · \(BillingFormatters.cadence(unit: plan.intervalUnit, count: plan.intervalCount))"
                                                    )
                                                    .font(.caption.monospacedDigit())
                                                    .foregroundStyle(RecuraColors.textSecondary)
                                                }
                                                .padding(.horizontal, 12)
                                                .padding(.vertical, 8)
                                                .background(RecuraColors.surfaceLow, in: RoundedRectangle(cornerRadius: 8, style: .continuous))
                                            }
                                            .buttonStyle(.plain)
                                        }

                                        Button {
                                            onSelect(service, nil)
                                            dismiss()
                                        } label: {
                                            Text("catalog_custom_plan")
                                                .font(.footnote.weight(.medium))
                                                .foregroundStyle(RecuraColors.accent)
                                                .frame(maxWidth: .infinity, alignment: .leading)
                                                .padding(.horizontal, 12)
                                                .padding(.vertical, 6)
                                        }
                                        .buttonStyle(.plain)
                                    }
                                }
                            }
                            .listRowBackground(RecuraColors.background)
                            .listRowSeparatorTint(RecuraColors.border)
                        }
                    }
                    .listStyle(.plain)
                    .scrollContentBackground(.hidden)
                    .background(RecuraColors.background.ignoresSafeArea())
                }
            }
            .navigationTitle("catalog_title")
            .navigationBarTitleDisplayMode(.inline)
            .searchable(text: $query, prompt: Text("catalog_search_placeholder"))
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("action_cancel") { dismiss() }
                }
            }
            .task {
                isLoading = true
                await store.loadCatalogIfNeeded()
                isLoading = false
            }
        }
    }
}
