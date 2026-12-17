import SwiftUI
import MapKit

// MARK: - Custom Map Pin Annotation View
public struct BranchMapAnnotationPin: View {
    public let place: ServicePlace
    public let branch: ServiceBranch
    public let isSelected: Bool
    public let isArabic: Bool
    public let onTap: () -> Void

    public var body: some View {
        Button(action: {
            UIImpactFeedbackGenerator(style: .light).impactOccurred()
            onTap()
        }) {
            VStack(spacing: 2) {
                // Floating branch title bubble if selected
                if isSelected {
                    HStack(spacing: 5) {
                        Text(branch.localizedLabel(isArabic: isArabic))
                            .font(.scaledSystem(size: 11, weight: .bold))
                            .foregroundColor(AppColors.textPrimary)

                        Text("•")
                            .foregroundColor(AppColors.textTertiary)

                        Text(isArabic ? "\(branch.waiting) بالانتظار" : "\(branch.waiting) wait")
                            .font(.scaledSystem(size: 10, weight: .semibold))
                            .foregroundColor(branch.waiting <= 2 ? AppColors.accentGreen : AppColors.amber)
                    }
                    .padding(.horizontal, 9)
                    .padding(.vertical, 4.5)
                    .background(Color.white)
                    .clipShape(Capsule())
                    .overlay(
                        Capsule().strokeBorder(AppColors.cardBorder, lineWidth: 0.8)
                    )
                    .shadow(color: Color.black.opacity(0.12), radius: 4, y: 2)
                    .fixedSize()
                }

                // Pin Body (Rock-solid, stationary, no repeating layout jitter)
                ZStack {
                    if isSelected {
                        Circle()
                            .fill(place.color.opacity(0.20))
                            .frame(width: 44, height: 44)
                    }

                    Circle()
                        .fill(isSelected ? place.color : Color.white)
                        .frame(width: isSelected ? 34 : 26, height: isSelected ? 34 : 26)
                        .overlay(
                            Circle().strokeBorder(Color.white, lineWidth: isSelected ? 2 : 1.5)
                        )
                        .shadow(color: Color.black.opacity(0.18), radius: isSelected ? 5 : 2.5, y: 2)

                    Image(systemName: place.iconName)
                        .font(.system(size: isSelected ? 15 : 12, weight: .bold))
                        .foregroundColor(isSelected ? .white : place.color)
                }
                .frame(width: 44, height: 44)

                // Pin Point Triangle
                Triangle()
                    .fill(isSelected ? place.color : Color.white)
                    .frame(width: 10, height: 6)
                    .offset(y: -2)
            }
            .fixedSize()
        }
        .buttonStyle(.plain)
    }
}

// MARK: - Helper Shape for Pin Pointer
struct Triangle: Shape {
    func path(in rect: CGRect) -> Path {
        var path = Path()
        path.move(to: CGPoint(x: rect.minX, y: rect.minY))
        path.addLine(to: CGPoint(x: rect.maxX, y: rect.minY))
        path.addLine(to: CGPoint(x: rect.midX, y: rect.maxY))
        path.closeSubpath()
        return path
    }
}
