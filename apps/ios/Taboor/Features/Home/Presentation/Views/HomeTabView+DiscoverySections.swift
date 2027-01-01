import SwiftUI

extension HomeTabView {
// MARK: - 3. Categories Section
    var categoriesSection: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Text(localization.isArabic ? "التصنيفات الرئيسية" : "Main Categories")
                    .font(.app(16, .bold, isArabic: localization.isArabic))
                    .foregroundColor(AppColors.textPrimary)

                Spacer()

                Button(action: {
                    navigateToServices()
                }) {
                    Text(localization.isArabic ? "عرض الكل" : "See all")
                        .font(.app(13, .bold, isArabic: localization.isArabic))
                        .foregroundColor(AppColors.teal)
                }
            }

            LazyVGrid(columns: [GridItem(.flexible()), GridItem(.flexible())], spacing: 10) {
                ForEach(ServiceCategory.allCases) { category in
                    Button(action: {
                        navigateToServices(category: category)
                    }) {
                        HStack(spacing: 10) {
                            ZStack {
                                RoundedRectangle(cornerRadius: 12, style: .continuous)
                                    .fill(AppColors.softTeal)
                                    .frame(width: 38, height: 38)

                                Image(systemName: category.iconName)
                                    .font(.system(size: 17, weight: .semibold))
                                    .foregroundColor(AppColors.ink)
                            }

                            VStack(alignment: .leading, spacing: 2) {
                                Text(category.title(isArabic: localization.isArabic))
                                    .font(.app(13, .bold, isArabic: localization.isArabic))
                                    .foregroundColor(AppColors.textPrimary)
                                    .lineLimit(2)
                                    .fixedSize(horizontal: false, vertical: true)
                                    .minimumScaleFactor(0.85)

                                let localPlacesForCat = dataService.places.filter { $0.category == category && $0.isAvailableInLocalArea(around: locationService.effectiveCoordinate) }
                                let count = localPlacesForCat.isEmpty
                                    ? dataService.places.filter { $0.category == category }.count
                                    : localPlacesForCat.count
                                Text(localization.isArabic ? "\(count) أماكن" : "\(count) places")
                                    .font(.app(11, .regular, isArabic: localization.isArabic))
                                    .foregroundColor(AppColors.textSecondary)
                            }

                            Spacer(minLength: 0)
                        }
                        .padding(.horizontal, 10)
                        .padding(.vertical, 10)
                        .frame(maxWidth: .infinity, minHeight: 62, alignment: .leading)
                        .background(AppColors.cardBackground)
                        .clipShape(RoundedRectangle(cornerRadius: 16, style: .continuous))
                        .overlay(
                            RoundedRectangle(cornerRadius: 16, style: .continuous)
                                .strokeBorder(AppColors.cardBorder, lineWidth: 1)
                        )
                    }
                    .buttonStyle(ScaleButtonStyle(scale: 0.97, pressedOpacity: 0.9))
                }
            }
        }
    }

    // MARK: - 4. "Fast Moving Queues" Live Highlights (Horizontal Carousel matching Android)
    var fastQueuesSection: some View {
        VStack(alignment: .leading, spacing: 12) {
            // Header Row
            HStack(spacing: 8) {
                // Green Bolt Icon in Rounded Badge
                ZStack {
                    RoundedRectangle(cornerRadius: 9, style: .continuous)
                        .fill(AppColors.accentGreen.opacity(0.12))
                        .frame(width: 28, height: 28)

                    Image(systemName: "bolt.fill")
                        .font(.system(size: 13, weight: .bold))
                        .foregroundColor(AppColors.accentGreen)
                }

                Text(localization.isArabic ? "طوابير سريعة الآن" : "Fast Queues Right Now")
                    .font(.app(16, .bold, isArabic: localization.isArabic))
                    .foregroundColor(AppColors.textPrimary)

                Spacer()

                if fastQueues.contains(where: { ($0.primaryBranch?.estWaitMinutes ?? Int.max) < 10 }) {
                    HStack(spacing: 5) {
                        Circle()
                            .fill(AppColors.accentGreen)
                            .frame(width: 6, height: 6)

                        Text(localization.isArabic ? "تقديري <10 د" : "Est. <10 min")
                            .font(.app(11, .bold, isArabic: localization.isArabic))
                            .foregroundColor(AppColors.accentGreen)
                    }
                    .padding(.horizontal, 9)
                    .padding(.vertical, 4.5)
                    .background(AppColors.accentGreen.opacity(0.12))
                    .clipShape(Capsule())
                }
            }

            // Horizontal Carousel of Fast Queues Cards
            ScrollViewReader { scrollProxy in
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 12) {
                        ForEach(fastQueues) { place in
                            fastQueueCard(place: place)
                                .id(place.id)
                        }
                    }
                    .padding(.horizontal, 20)
                    .padding(.vertical, 2)
                }
                .defaultScrollAnchor(.leading)
                .onAppear {
                    if let firstPlaceId = fastQueues.first?.id {
                        scrollProxy.scrollTo(firstPlaceId, anchor: .leading)
                    }
                }
                .onChange(of: localization.currentLanguage) { _, _ in
                    if let firstPlaceId = fastQueues.first?.id {
                        scrollProxy.scrollTo(firstPlaceId, anchor: .leading)
                    }
                }
            }
            .padding(.horizontal, -20)
        }
        .environment(\.layoutDirection, localization.layoutDirection)
    }

    func fastQueueCard(place: ServicePlace) -> some View {
        let branch = place.primaryBranch
        let estimatedWaitMinutes = branch?.estWaitMinutes

        return Button(action: {
            UIImpactFeedbackGenerator(style: .light).impactOccurred()
            selectedPlaceForDetails = place
        }) {
            VStack(alignment: .leading, spacing: 10) {
                // Top row: Category icon + Name + Star & Distance
                HStack(alignment: .top, spacing: 10) {
                    ZStack {
                        RoundedRectangle(cornerRadius: 12, style: .continuous)
                            .fill(place.color.opacity(0.12))
                            .frame(width: 42, height: 42)

                        Image(systemName: place.iconName)
                            .font(.system(size: 19, weight: .semibold))
                            .foregroundColor(place.color)
                    }

                    VStack(alignment: .leading, spacing: 3) {
                        Text(place.localizedName(isArabic: localization.isArabic))
                            .font(.app(13.5, .bold, isArabic: localization.isArabic))
                            .foregroundColor(AppColors.textPrimary)
                            .lineLimit(2)
                            .lineSpacing(2)
                            .fixedSize(horizontal: false, vertical: true)
                            .multilineTextAlignment(.leading)

                        HStack(spacing: 4) {
                            Image(systemName: "star.fill")
                                .font(.system(size: 10))
                                .foregroundColor(AppColors.amber)

                            Text(String(format: "%.1f", place.starRating))
                                .font(.scaledSystem(size: 11, weight: .bold))
                                .foregroundColor(AppColors.textPrimary)

                            if let branch = branch {
                                Text("•")
                                    .font(.scaledSystem(size: 8))
                                    .foregroundColor(AppColors.textTertiary)

                                Text(branch.realDistanceFormatted(isArabic: localization.isArabic))
                                    .font(.app(11, .medium, isArabic: localization.isArabic))
                                    .foregroundColor(AppColors.textSecondary)
                                    .lineLimit(1)
                            }
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                }

                // Bottom Row: Live wait pill + Quick Join CTA button
                HStack(alignment: .center) {
                    // Green Status Badge
                    HStack(spacing: 3) {
                        Image(systemName: "bolt.fill")
                            .font(.system(size: 10, weight: .bold))
                        Text(waitEstimateText(minutes: estimatedWaitMinutes, peopleAhead: place.totalWaiting))
                            .font(.app(11, .bold, isArabic: localization.isArabic))
                    }
                    .foregroundColor(AppColors.accentGreen)
                    .padding(.horizontal, 8)
                    .padding(.vertical, 4)
                    .background(AppColors.accentGreen.opacity(0.10))
                    .clipShape(RoundedRectangle(cornerRadius: 8, style: .continuous))

                    Spacer(minLength: 6)

                    // Quick Join Pill Button
                    HStack(spacing: 3) {
                        Text(localization.isArabic ? "احجز دورك" : "Join")
                            .font(.app(11.5, .bold, isArabic: localization.isArabic))

                        Image(systemName: localization.isArabic ? "chevron.left" : "chevron.right")
                            .font(.system(size: 8.5, weight: .bold))
                    }
                    .foregroundColor(.white)
                    .padding(.horizontal, 10)
                    .padding(.vertical, 5)
                    .background(AppColors.teal)
                    .clipShape(Capsule())
                }
            }
            .padding(12)
            .frame(width: 260, alignment: .leading)
            .background(AppColors.cardBackground)
            .clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
            .overlay(
                RoundedRectangle(cornerRadius: 18, style: .continuous)
                    .strokeBorder(AppColors.cardBorder, lineWidth: 1)
            )
            .shadow(color: Color.black.opacity(0.04), radius: 6, y: 2)
        }
        .buttonStyle(ScaleButtonStyle(scale: 0.97, pressedOpacity: 0.92))
        .environment(\.layoutDirection, localization.layoutDirection)
    }

    func waitEstimateText(minutes: Int?, peopleAhead: Int) -> String {
        guard let minutes else {
            return localization.isArabic ? "\(peopleAhead) قبلك" : "\(peopleAhead) ahead"
        }
        return localization.isArabic
            ? "~\(minutes) د • \(peopleAhead) قبلك"
            : "~\(minutes)m • \(peopleAhead) ahead"
    }

    // MARK: - 5. Top Rated Section (Refined Apple HIG Standard)
    var topRatedSection: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                HStack(spacing: 6) {
                    Image(systemName: "star.fill")
                        .font(.system(size: 13, weight: .bold))
                        .foregroundColor(AppColors.amber)

                    Text(localization.isArabic ? "الأعلى تقييماً" : "Top Rated")
                        .font(.app(16, .bold, isArabic: localization.isArabic))
                        .foregroundColor(AppColors.textPrimary)
                }

                Spacer()

                Button(action: {
                    navigateToServices()
                }) {
                    Text(localization.isArabic ? "عرض الكل" : "See all")
                        .font(.app(13, .bold, isArabic: localization.isArabic))
                        .foregroundColor(AppColors.teal)
                }
            }

            VStack(spacing: 12) {
                ForEach(topRated) { place in
                    topRatedCard(place: place)
                }
            }
        }
    }

    func topRatedCard(place: ServicePlace) -> some View {
        Button(action: {
            UIImpactFeedbackGenerator(style: .light).impactOccurred()
            selectedPlaceForDetails = place
        }) {
            VStack(alignment: .leading, spacing: 10) {
                // Top Row: Place Icon + Full Title & Verified Seal
                HStack(alignment: .top, spacing: 12) {
                    // Vector Thumbnail (Soft Teal Background)
                    ZStack {
                        RoundedRectangle(cornerRadius: 14, style: .continuous)
                            .fill(AppColors.softTeal)
                            .frame(width: 50, height: 50)
                        Image(systemName: place.iconName)
                            .font(.system(size: 20, weight: .semibold))
                            .foregroundColor(AppColors.ink)
                    }

                    // Place Details (No Truncation)
                    VStack(alignment: .leading, spacing: 4) {
                        HStack(alignment: .top, spacing: 6) {
                            Text(place.localizedName(isArabic: localization.isArabic))
                                .font(.app(14.5, .bold, isArabic: localization.isArabic))
                                .foregroundColor(AppColors.textPrimary)
                                .lineLimit(2)
                                .lineSpacing(2)
                                .fixedSize(horizontal: false, vertical: true)
                                .multilineTextAlignment(.leading)

                            Spacer(minLength: 4)

                            // Verified Seal
                            Image(systemName: "checkmark.seal.fill")
                                .font(.system(size: 13, weight: .semibold))
                                .foregroundColor(AppColors.teal)
                        }

                        if let branch = place.primaryBranch {
                            Text("\(branch.localizedLabel(isArabic: localization.isArabic)) • \(branch.realDistanceFormatted(isArabic: localization.isArabic))")
                                .font(.app(12, .medium, isArabic: localization.isArabic))
                                .foregroundColor(AppColors.textSecondary)
                                .lineLimit(1)
                        }
                    }
                }

                Divider().opacity(0.15)

                // Bottom Row: Rating Badge + Live Wait Pill + Quick Book Button
                HStack(alignment: .center) {
                    // Golden Star Rating
                    HStack(spacing: 3) {
                        Image(systemName: "star.fill")
                            .font(.system(size: 10))
                            .foregroundColor(AppColors.amber)

                        Text(String(format: "%.1f", place.starRating))
                            .font(.scaledSystem(size: 11.5, weight: .bold))
                            .foregroundColor(AppColors.textPrimary)

                        Text(localization.isArabic ? "(ممتاز)" : "(Top)")
                            .font(.app(10.5, .medium, isArabic: localization.isArabic))
                            .foregroundColor(AppColors.amber)
                    }
                    .padding(.horizontal, 8)
                    .padding(.vertical, 4)
                    .background(AppColors.amber.opacity(0.12))
                    .clipShape(Capsule())

                    // Live Wait Status
                    HStack(spacing: 4) {
                        Circle()
                            .fill(place.totalWaiting <= 2 ? AppColors.accentGreen : AppColors.amber)
                            .frame(width: 6, height: 6)

                        Text(localization.isArabic ? "\(place.totalWaiting) انتظار" : "\(place.totalWaiting) in line")
                            .font(.app(11, .bold, isArabic: localization.isArabic))
                            .foregroundColor(place.totalWaiting <= 2 ? AppColors.accentGreen : AppColors.amber)
                    }
                    .padding(.horizontal, 8)
                    .padding(.vertical, 4)
                    .background(AppColors.softTeal)
                    .clipShape(Capsule())

                    Spacer()

                    // Quick CTA Pill
                    HStack(spacing: 4) {
                        Text(localization.isArabic ? "حجز دور" : "Join")
                            .font(.app(11.5, .bold, isArabic: localization.isArabic))
                        Image(systemName: localization.isArabic ? "chevron.left" : "chevron.right")
                            .font(.system(size: 9, weight: .bold))
                    }
                    .foregroundColor(AppColors.teal)
                    .padding(.horizontal, 10)
                    .padding(.vertical, 5)
                    .background(AppColors.teal.opacity(0.10))
                    .clipShape(Capsule())
                }
            }
            .padding(14)
            .background(AppColors.cardBackground)
            .clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
            .overlay(
                RoundedRectangle(cornerRadius: 18, style: .continuous)
                    .strokeBorder(AppColors.cardBorder, lineWidth: 1)
            )
            .shadow(color: Color.black.opacity(0.03), radius: 6, y: 2)
        }
        .buttonStyle(ScaleButtonStyle(scale: 0.98, pressedOpacity: 0.94))
    }
}
