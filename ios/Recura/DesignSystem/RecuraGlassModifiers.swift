import SwiftUI

/// Single compatibility layer for iOS 26+ Liquid Glass with Warm Ledger flat fallback on iOS 18–25.
/// Apply glass strictly to chrome/controls floating over Warm Ledger content — never inside list rows.
extension View {
    @ViewBuilder
    func recuraGlassSurface<S: Shape>(
        in shape: S,
        tint: Color? = nil,
        interactive: Bool = false
    ) -> some View {
        if #available(iOS 26.0, *) {
            if let tint {
                self.glassEffect(
                    interactive ? .regular.tint(tint.opacity(0.22)).interactive() : .regular.tint(tint.opacity(0.22)),
                    in: shape
                )
            } else {
                self.glassEffect(
                    interactive ? .regular.interactive() : .regular,
                    in: shape
                )
            }
        } else {
            self
                .background(tint?.opacity(0.14) ?? RecuraColors.surface, in: shape)
                .overlay(shape.stroke(RecuraColors.border, lineWidth: 1))
        }
    }

    @ViewBuilder
    func recuraGlassButtonStyle(prominent: Bool = false) -> some View {
        if #available(iOS 26.0, *) {
            if prominent {
                self.buttonStyle(.glassProminent)
            } else {
                self.buttonStyle(.glass)
            }
        } else {
            if prominent {
                self.buttonStyle(.borderedProminent)
            } else {
                self.buttonStyle(.bordered)
            }
        }
    }

    @ViewBuilder
    func recuraTabBarMinimizeOnScroll() -> some View {
        if #available(iOS 26.0, *) {
            self.tabBarMinimizeBehavior(.onScrollDown)
        } else {
            self
        }
    }

    /// Constrains content to a comfortable reading column on wide unfolded displays (e.g. iPhone Duo 951pt).
    func recuraReadableColumn(maxWidth: CGFloat = 520) -> some View {
        self
            .frame(maxWidth: maxWidth)
            .frame(maxWidth: .infinity)
    }
}

struct VerticalHairlineDivider: View {
    var body: some View {
        Rectangle()
            .fill(RecuraColors.border)
            .frame(width: 1)
    }
}

struct RecuraGlassGroup<Content: View>: View {
    private let spacing: CGFloat?
    private let content: () -> Content

    init(spacing: CGFloat? = nil, @ViewBuilder content: @escaping () -> Content) {
        self.spacing = spacing
        self.content = content
    }

    var body: some View {
        if #available(iOS 26.0, *) {
            GlassEffectContainer(spacing: spacing) {
                content()
            }
        } else {
            content()
        }
    }
}

/// Non-interactive brand header in the navigation bar without iOS 26's circular Liquid Glass button pill.
struct RecuraBrandToolbarItem: ToolbarContent {
    var body: some ToolbarContent {
        if #available(iOS 26.0, *) {
            ToolbarItem(placement: .topBarLeading) {
                brandLockup
            }
            .sharedBackgroundVisibility(.hidden)
        } else {
            ToolbarItem(placement: .topBarLeading) {
                brandLockup
            }
        }
    }

    private var brandLockup: some View {
        HStack(spacing: 8) {
            RecuraMonogramBadge(size: 28)
            Text("app_name")
                .font(RecuraTypography.brandTitle)
                .foregroundStyle(RecuraColors.text)
                .lineLimit(1)
        }
        .fixedSize(horizontal: true, vertical: false)
    }
}
