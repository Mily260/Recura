import SwiftUI
import UIKit
import WidgetKit

private struct RecuraWidgetEntry: TimelineEntry {
    let date: Date
    let snapshot: WidgetSnapshot?
}

private struct RecuraTimelineProvider: TimelineProvider {
    func placeholder(in context: Context) -> RecuraWidgetEntry {
        RecuraWidgetEntry(date: .now, snapshot: Self.sampleSnapshot)
    }

    func getSnapshot(in context: Context, completion: @escaping (RecuraWidgetEntry) -> Void) {
        let snapshot = WidgetSnapshotStore.load() ?? (context.isPreview ? Self.sampleSnapshot : nil)
        completion(RecuraWidgetEntry(date: .now, snapshot: snapshot))
    }

    func getTimeline(in context: Context, completion: @escaping (Timeline<RecuraWidgetEntry>) -> Void) {
        let snapshot = WidgetSnapshotStore.load()
        let entry = RecuraWidgetEntry(date: .now, snapshot: snapshot)
        let nextRefresh = Calendar.current.date(byAdding: .hour, value: 4, to: .now) ?? .now.addingTimeInterval(14_400)
        completion(Timeline(entries: [entry], policy: .after(nextRefresh)))
    }

    private static let sampleSnapshot = WidgetSnapshot(
        monthlyFormatted: "342,80 zł",
        yearlyFormatted: "4 113,60 zł",
        paidFormatted: "218,90 zł",
        remainingFormatted: "123,90 zł",
        paidProgress: 0.64,
        privacyMode: false,
        upcoming: [
            WidgetUpcomingItem(subscriptionId: "1", name: "Netflix", dueLabel: "28 gru", formattedAmount: "67,00 zł", isUrgent: true),
            WidgetUpcomingItem(subscriptionId: "2", name: "Spotify", dueLabel: "2 sty", formattedAmount: "23,99 zł", isUrgent: false),
            WidgetUpcomingItem(subscriptionId: "3", name: "iCloud+", dueLabel: "5 sty", formattedAmount: "14,99 zł", isUrgent: false),
        ],
        updatedAt: .now
    )
}

private enum WidgetPalette {
    static let background = adaptive(light: 0xFAF8F4, dark: 0x161513)
    static let surfaceLow = adaptive(light: 0xF5F2EC, dark: 0x1C1A18)
    static let border = adaptive(light: 0xDDD7CB, dark: 0x2F2B27)
    static let text = adaptive(light: 0x1E1D1B, dark: 0xEFE9DE)
    static let secondary = adaptive(light: 0x59554E, dark: 0xB5ADA0)
    static let muted = adaptive(light: 0x6D675F, dark: 0x948C80)
    static let accent = adaptive(light: 0x047857, dark: 0x4CC38A)
    static let warning = adaptive(light: 0x9A5B00, dark: 0xE5A93C)

    private static func adaptive(light: UInt32, dark: UInt32) -> Color {
        Color(uiColor: UIColor { traits in
            let hex = traits.userInterfaceStyle == .dark ? dark : light
            return UIColor(
                red: CGFloat((hex >> 16) & 0xFF) / 255.0,
                green: CGFloat((hex >> 8) & 0xFF) / 255.0,
                blue: CGFloat(hex & 0xFF) / 255.0,
                alpha: 1.0
            )
        })
    }
}

private struct RecuraWidgetEntryView: View {
    @Environment(\.widgetFamily) private var family
    @Environment(\.widgetRenderingMode) private var renderingMode
    let entry: RecuraWidgetEntry

    var body: some View {
        switch family {
        case .systemSmall:
            smallHomeView
        case .systemMedium:
            mediumHomeView
        case .accessoryRectangular:
            lockScreenRectangularView
        case .accessoryInline:
            lockScreenInlineView
        default:
            smallHomeView
        }
    }

    private var smallHomeView: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack {
                Text("Recura")
                    .font(.system(.caption, design: .serif, weight: .semibold))
                    .foregroundStyle(WidgetPalette.accent)
                    .widgetAccentable()
                Spacer()
                if entry.snapshot?.privacyMode == true {
                    Image(systemName: "eye.slash")
                        .font(.caption2)
                        .foregroundStyle(WidgetPalette.muted)
                }
            }

            if let snapshot = entry.snapshot {
                Text(displayAmount(snapshot.monthlyFormatted, isPrivate: snapshot.privacyMode))
                    .font(.system(size: 24, weight: .medium, design: .serif).monospacedDigit())
                    .foregroundStyle(WidgetPalette.text)
                    .minimumScaleFactor(0.7)
                    .lineLimit(1)

                Rectangle()
                    .fill(WidgetPalette.border)
                    .frame(height: 1)

                if let next = snapshot.upcoming.first {
                    VStack(alignment: .leading, spacing: 2) {
                        Text(next.name)
                            .font(.caption.weight(.medium))
                            .foregroundStyle(WidgetPalette.text)
                            .lineLimit(1)
                        HStack {
                            Text(next.dueLabel)
                                .font(.caption2)
                                .foregroundStyle(next.isUrgent ? WidgetPalette.warning : WidgetPalette.muted)
                            Spacer()
                            Text(displayAmount(next.formattedAmount, isPrivate: snapshot.privacyMode))
                                .font(.caption2.weight(.semibold).monospacedDigit())
                                .foregroundStyle(WidgetPalette.secondary)
                        }
                    }
                } else {
                    Text("—")
                        .font(.caption)
                        .foregroundStyle(WidgetPalette.muted)
                }
            } else {
                Spacer()
                Text("Open Recura to sync")
                    .font(.caption)
                    .foregroundStyle(WidgetPalette.secondary)
            }

            Spacer(minLength: 0)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .containerBackground(for: .widget) {
            if renderingMode == .fullColor {
                WidgetPalette.background
            } else {
                Color.clear
            }
        }
    }

    private var mediumHomeView: some View {
        VStack(alignment: .leading, spacing: 8) {
            if let snapshot = entry.snapshot {
                HStack(alignment: .firstTextBaseline) {
                    Text("Recura")
                        .font(.system(.caption, design: .serif, weight: .semibold))
                        .foregroundStyle(WidgetPalette.accent)
                        .widgetAccentable()
                    Spacer()
                    Text(displayAmount(snapshot.monthlyFormatted, isPrivate: snapshot.privacyMode))
                        .font(.system(size: 20, weight: .medium, design: .serif).monospacedDigit())
                        .foregroundStyle(WidgetPalette.text)
                }

                GeometryReader { geo in
                    ZStack(alignment: .leading) {
                        Capsule().fill(WidgetPalette.surfaceLow)
                        Capsule()
                            .fill(WidgetPalette.accent)
                            .widgetAccentable()
                            .frame(width: max(0, geo.size.width * min(max(snapshot.paidProgress, 0), 1)))
                    }
                }
                .frame(height: 5)

                Rectangle()
                    .fill(WidgetPalette.border)
                    .frame(height: 1)

                if snapshot.upcoming.isEmpty {
                    Text("—")
                        .font(.caption)
                        .foregroundStyle(WidgetPalette.muted)
                } else {
                    VStack(spacing: 5) {
                        ForEach(snapshot.upcoming.prefix(3)) { item in
                            if let url = URL(string: "recura://subscription/\(item.subscriptionId)") {
                                Link(destination: url) {
                                    upcomingRow(item, isPrivate: snapshot.privacyMode)
                                }
                            } else {
                                upcomingRow(item, isPrivate: snapshot.privacyMode)
                            }
                        }
                    }
                }
            } else {
                Text("Recura")
                    .font(.system(.headline, design: .serif, weight: .semibold))
                    .foregroundStyle(WidgetPalette.accent)
                    .widgetAccentable()
                Spacer()
                Text("Open Recura to sync")
                    .font(.subheadline)
                    .foregroundStyle(WidgetPalette.secondary)
                Spacer()
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .containerBackground(for: .widget) {
            if renderingMode == .fullColor {
                WidgetPalette.background
            } else {
                Color.clear
            }
        }
    }

    private func upcomingRow(_ item: WidgetUpcomingItem, isPrivate: Bool) -> some View {
        HStack(spacing: 8) {
            Text(item.name)
                .font(.caption.weight(.medium))
                .foregroundStyle(WidgetPalette.text)
                .lineLimit(1)
            Spacer()
            Text(item.dueLabel)
                .font(.caption2)
                .foregroundStyle(item.isUrgent ? WidgetPalette.warning : WidgetPalette.muted)
            Text(displayAmount(item.formattedAmount, isPrivate: isPrivate))
                .font(.caption.weight(.semibold).monospacedDigit())
                .foregroundStyle(WidgetPalette.text)
        }
    }

    private var lockScreenRectangularView: some View {
        VStack(alignment: .leading, spacing: 2) {
            Text("Recura")
                .font(.caption2.weight(.semibold))
                .widgetAccentable()

            if let snapshot = entry.snapshot {
                Text(displayAmount(snapshot.monthlyFormatted, isPrivate: snapshot.privacyMode))
                    .font(.headline.monospacedDigit())
                    .lineLimit(1)
                if let next = snapshot.upcoming.first {
                    Text("\(next.name) · \(next.dueLabel)")
                        .font(.caption2)
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                }
            } else {
                Text("—")
                    .font(.headline)
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .containerBackground(.clear, for: .widget)
    }

    private var lockScreenInlineView: some View {
        if let snapshot = entry.snapshot {
            Text("Recura · \(displayAmount(snapshot.monthlyFormatted, isPrivate: snapshot.privacyMode))")
                .monospacedDigit()
        } else {
            Text("Recura")
        }
    }

    private func displayAmount(_ formatted: String, isPrivate: Bool) -> String {
        isPrivate ? "••••" : formatted
    }
}

struct UpcomingSpendWidget: Widget {
    let kind = "RecuraUpcomingSpendWidget"

    var body: some WidgetConfiguration {
        StaticConfiguration(kind: kind, provider: RecuraTimelineProvider()) { entry in
            RecuraWidgetEntryView(entry: entry)
        }
        .configurationDisplayName("Recura")
        .description("Monthly subscription spend and upcoming charges.")
        .supportedFamilies([.systemSmall, .systemMedium, .accessoryRectangular, .accessoryInline])
    }
}

@main
struct RecuraWidgetBundle: WidgetBundle {
    var body: some Widget {
        UpcomingSpendWidget()
    }
}
