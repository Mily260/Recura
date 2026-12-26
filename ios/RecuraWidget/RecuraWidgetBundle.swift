import SwiftUI
import WidgetKit

// shortcut: minimal WidgetKit shell for Step 9.1 target wiring; full Warm Ledger Home & Lock Screen widget lands in Step 9.6.
private struct ShellEntry: TimelineEntry {
    let date: Date
}

private struct ShellProvider: TimelineProvider {
    func placeholder(in context: Context) -> ShellEntry {
        ShellEntry(date: .now)
    }

    func getSnapshot(in context: Context, completion: @escaping (ShellEntry) -> Void) {
        completion(ShellEntry(date: .now))
    }

    func getTimeline(in context: Context, completion: @escaping (Timeline<ShellEntry>) -> Void) {
        completion(Timeline(entries: [ShellEntry(date: .now)], policy: .never))
    }
}

private struct RecuraShellWidget: Widget {
    let kind = "RecuraUpcomingSpendWidget"

    var body: some WidgetConfiguration {
        StaticConfiguration(kind: kind, provider: ShellProvider()) { _ in
            VStack(alignment: .leading, spacing: 4) {
                Text("Recura")
                    .font(.system(.headline, design: .serif))
                Text("—")
                    .font(.title3.monospacedDigit())
            }
            .containerBackground(.fill.tertiary, for: .widget)
        }
        .configurationDisplayName("Recura")
        .description("Monthly subscription spend overview.")
        .supportedFamilies([.systemSmall, .systemMedium])
    }
}

@main
struct RecuraWidgetBundle: WidgetBundle {
    var body: some Widget {
        RecuraShellWidget()
    }
}
