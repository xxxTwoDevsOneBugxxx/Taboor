import SwiftUI
import MapKit

// MARK: - Service Details Screen with Real Interactive Apple Map, Branch Selection, and Queue Joining

public struct ServiceDetailsView: View {
    public let place: ServicePlace
    public let onQueueJoined: () -> Void

    @StateObject var dataService = QueueDataService.shared
    @ObservedObject var localization = LocalizationManager.shared
    @ObservedObject var userLocationService = UserLocationService.shared
    @Environment(\.dismiss) var dismiss
    @Environment(\.colorScheme) var colorScheme

    @State private var selectedBranchIndex: Int = 0
    @State var isJoining: Bool = false
    @State var showSuccessModal: Bool = false
    @State var issuedTicketNumber: String = ""
    @State private var showNavigationAppDialog: Bool = false
    @State private var cameraPosition: MapCameraPosition
    @State private var routeCoordinates: [CLLocationCoordinate2D]
    @State private var calculatedRouteInfo: CalculatedRouteInfo? = nil
    @State private var isCalculatingRoute: Bool = false

    // Booking Mode & Slot Selection
    @State var bookingMode: TicketBookingType = .liveQueue
    @State var selectedDayIndex: Int = 0
    @State var selectedSlot: AppointmentSlot? = nil
    @State var showAlreadyBookedAlert: Bool = false
    @State var showMaxTicketsAlert: Bool = false

    func slots(for day: Int) -> [AppointmentSlot] {
        switch day {
        case 0: // اليوم (Today)
            return [
                AppointmentSlot(time: "03:30 م", timeEn: "03:30 PM", isBooked: true),
                AppointmentSlot(time: "04:00 م", timeEn: "04:00 PM", isBooked: true),
                AppointmentSlot(time: "04:30 م", timeEn: "04:30 PM", isBooked: true),
                AppointmentSlot(time: "05:00 م", timeEn: "05:00 PM", isBooked: false, isRecommended: true),
                AppointmentSlot(time: "05:30 م", timeEn: "05:30 PM", isBooked: false),
                AppointmentSlot(time: "06:00 م", timeEn: "06:00 PM", isBooked: false),
                AppointmentSlot(time: "06:30 م", timeEn: "06:30 PM", isBooked: false),
                AppointmentSlot(time: "07:00 م", timeEn: "07:00 PM", isBooked: false)
            ]
        case 1: // غداً (Tomorrow)
            return [
                AppointmentSlot(time: "11:00 ص", timeEn: "11:00 AM", isBooked: false, isRecommended: true),
                AppointmentSlot(time: "12:00 م", timeEn: "12:00 PM", isBooked: true),
                AppointmentSlot(time: "01:30 م", timeEn: "01:30 PM", isBooked: false),
                AppointmentSlot(time: "03:00 م", timeEn: "03:00 PM", isBooked: true),
                AppointmentSlot(time: "04:00 م", timeEn: "04:00 PM", isBooked: false),
                AppointmentSlot(time: "05:00 م", timeEn: "05:00 PM", isBooked: false),
                AppointmentSlot(time: "06:30 م", timeEn: "06:30 PM", isBooked: false),
                AppointmentSlot(time: "08:00 م", timeEn: "08:00 PM", isBooked: false)
            ]
        default: // بعد غد (Day after tomorrow)
            return [
                AppointmentSlot(time: "10:30 ص", timeEn: "10:30 AM", isBooked: false, isRecommended: true),
                AppointmentSlot(time: "11:30 ص", timeEn: "11:30 AM", isBooked: false),
                AppointmentSlot(time: "01:00 م", timeEn: "01:00 PM", isBooked: false),
                AppointmentSlot(time: "02:30 م", timeEn: "02:30 PM", isBooked: false),
                AppointmentSlot(time: "04:00 م", timeEn: "04:00 PM", isBooked: false),
                AppointmentSlot(time: "05:30 م", timeEn: "05:30 PM", isBooked: false),
                AppointmentSlot(time: "07:00 م", timeEn: "07:00 PM", isBooked: false),
                AppointmentSlot(time: "08:30 م", timeEn: "08:30 PM", isBooked: false)
            ]
        }
    }

    var availableSlots: [AppointmentSlot] {
        slots(for: selectedDayIndex)
    }

    // User Location (Dynamic from CoreLocation GPS)
    var userLocation: CLLocationCoordinate2D {
        userLocationService.effectiveCoordinate
    }

    var estimatedDriveMinutes: Int {
        if let calculatedRouteInfo {
            return max(1, Int(ceil(calculatedRouteInfo.travelTimeSeconds / 60.0)))
        }
        return currentBranch.realEstimatedDriveMinutes
    }

    var displayDistanceString: String {
        if let calculatedRouteInfo {
            return calculatedRouteInfo.formattedDistance(isArabic: localization.isArabic)
        }
        return currentBranch.realDistanceFormatted(isArabic: localization.isArabic)
    }

    public init(place: ServicePlace, onQueueJoined: @escaping () -> Void) {
        self.place = place
        self.onQueueJoined = onQueueJoined

        let userCoord = UserLocationService.shared.effectiveCoordinate
        let initialBranch = place.nearestBranch(to: userCoord) ?? place.branches.first
        let initialIndex = place.branches.firstIndex(where: { $0.id == initialBranch?.id }) ?? 0

        _selectedBranchIndex = State(initialValue: initialIndex)
        if let branch = initialBranch {
            _routeCoordinates = State(initialValue: [userCoord, branch.coordinate])
            let midLat = (userCoord.latitude + branch.lat) / 2
            let midLng = (userCoord.longitude + branch.lng) / 2
            let span = max(abs(userCoord.latitude - branch.lat), abs(userCoord.longitude - branch.lng)) * 1.5 + 0.04
            _cameraPosition = State(initialValue: .region(MKCoordinateRegion(
                center: CLLocationCoordinate2D(latitude: midLat, longitude: midLng),
                span: MKCoordinateSpan(latitudeDelta: max(0.04, span), longitudeDelta: max(0.04, span))
            )))
        } else {
            _routeCoordinates = State(initialValue: [])
            _cameraPosition = State(initialValue: .automatic)
        }
    }

    var currentBranch: ServiceBranch {
        if selectedBranchIndex < place.branches.count {
            return place.branches[selectedBranchIndex]
        }
        return place.branches.first ?? ServiceBranch(
            label: "Main",
            labelAr: "الرئيسي",
            distanceKm: "1.0",
            waiting: 0,
            address: "",
            addressAr: "",
            lat: 30.0525,
            lng: 31.2408
        )
    }

    public var body: some View {
        ZStack(alignment: .bottom) {
            ScrollView(showsIndicators: false) {
                VStack(spacing: 18) {
                    // 1. Real Interactive Apple Map at the Top
                    heroMapSection

                    // 2. Service Header & Rating Identity Card
                    serviceHeaderCard

                    // 3. Quick Real-Time Metrics Strip
                    quickMetricsStrip

                    // 4. Branch Selector Section with Live Queue Counts
                    branchSelectorSection

                    // 4.5. Booking Mode (Live Queue vs Scheduled Appointment Slots)
                    bookingModeSection

                    // 5. About Service Card
                    aboutSection

                    // 6. Working Hours & Open Status Banner
                    workingHoursSection

                    // Bottom Spacing for Floating Glass CTA Bar
                    Spacer().frame(height: 100)
                }
                .padding(.horizontal, 16)
                .padding(.top, 10)
            }

            // Floating Bottom Glass Action Bar
            bottomActionBar
        }
        .background(AppColors.screenBackground.ignoresSafeArea())
        .navigationTitle(place.localizedName(isArabic: localization.isArabic))
        .navigationBarTitleDisplayMode(.inline)
        .toolbarBackground(.ultraThinMaterial, for: .navigationBar)
        .toolbarBackground(.visible, for: .navigationBar)
        .toolbar {
            ToolbarItem(placement: .topBarLeading) {
                Button(action: {
                    UIImpactFeedbackGenerator(style: .medium).impactOccurred()
                    withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                        dataService.toggleFavorite(placeId: place.id)
                    }
                }) {
                    Image(systemName: dataService.isFavorite(placeId: place.id) ? "heart.fill" : "heart")
                        .foregroundColor(dataService.isFavorite(placeId: place.id) ? .pink : AppColors.ink)
                        .font(.system(size: 16, weight: .semibold))
                        .frame(minWidth: 44, minHeight: 44)
                }
                .accessibilityLabel(
                    dataService.isFavorite(placeId: place.id)
                        ? (localization.isArabic ? "إزالة من المفضلة" : "Remove from favorites")
                        : (localization.isArabic ? "إضافة إلى المفضلة" : "Add to favorites")
                )
            }

            ToolbarItem(placement: .topBarTrailing) {
                Button(action: {
                    UIImpactFeedbackGenerator(style: .light).impactOccurred()
                    dismiss()
                }) {
                    Image(systemName: "xmark")
                        .frame(minWidth: 44, minHeight: 44)
                }
                .accessibilityLabel(localization.isArabic ? "إغلاق" : "Close")
            }
        }
        .onChange(of: place.id) { _, _ in
            let userCoord = userLocationService.effectiveCoordinate
            let nearest = place.nearestBranch(to: userCoord) ?? place.branches.first
            selectedBranchIndex = place.branches.firstIndex(where: { $0.id == nearest?.id }) ?? 0
        }
        .alert(
            localization.isArabic ? "اختر تطبيق الملاحة والخرائط" : "Choose Navigation App",
            isPresented: $showNavigationAppDialog
        ) {
            Button(localization.isArabic ? "خرائط آبل (Apple Maps)" : "Apple Maps") {
                let name = place.localizedName(isArabic: localization.isArabic)
                NavigationLauncher.shared.open(app: .appleMaps, latitude: currentBranch.lat, longitude: currentBranch.lng, destinationName: name)
            }

            Button(localization.isArabic ? "خرائط جوجل (Google Maps)" : "Google Maps") {
                let name = place.localizedName(isArabic: localization.isArabic)
                NavigationLauncher.shared.open(app: .googleMaps, latitude: currentBranch.lat, longitude: currentBranch.lng, destinationName: name)
            }

            Button(localization.isArabic ? "إلغاء" : "Cancel", role: .cancel) {}
        } message: {
            let msg = localization.isArabic
                 ? "اختر التطبيق لبدء التوجيه الصوتي المباشر بالـ GPS."
                 : "Select an app for turn-by-turn voice GPS navigation."
            Text(msg)
        }
        .alert(
            localization.isArabic ? "لديك تذكرة نشطة بالفعل" : "Active Ticket Exists",
            isPresented: $showAlreadyBookedAlert
        ) {
            Button(localization.isArabic ? "عرض تذكرتي" : "View My Ticket") {
                dismiss()
                onQueueJoined()
                dataService.navigateToQueueTab()
            }
            Button(localization.isArabic ? "حسناً" : "OK", role: .cancel) {}
        } message: {
            Text(localization.isArabic
                 ? "أنت مسجل حالياً في طابور \(place.nameAr). لا يمكن حجز أكثر من دور لنفس المكان في وقت واحد."
                 : "You already have an active ticket at \(place.name). You cannot book multiple tickets for the same place.")
        }
        .alert(
            localization.isArabic ? "وصلت للحد الأقصى من الطوابير" : "Maximum Active Queues",
            isPresented: $showMaxTicketsAlert
        ) {
            Button(localization.isArabic ? "إدارة طوابيري" : "Manage Queues") {
                dismiss()
                onQueueJoined()
                dataService.navigateToQueueTab()
            }
            Button(localization.isArabic ? "حسناً" : "OK", role: .cancel) {}
        } message: {
            Text(localization.isArabic
                 ? "لديك 3 طوابير/مواعيد نشطة حالياً. يرجى إتمام أو إلغاء أحدها قبل إضافة حجز جديد."
                 : "You have reached the maximum limit of 3 active queues/appointments. Please complete or cancel one before booking.")
        }
        .sheet(isPresented: $showSuccessModal) {
            ticketSuccessSheet
        }
        .task(id: "\(place.id),\(currentBranch.id),\(userLocation.latitude),\(userLocation.longitude)") {
            do {
                try await Task.sleep(nanoseconds: 400_000_000)
            } catch {
                return
            }
            guard !Task.isCancelled else { return }
            await fetchRouteForCurrentBranch()
        }
    }

    // MARK: - 1. Real Interactive Apple Map Section
    var heroMapSection: some View {
        ZStack(alignment: .topTrailing) {
            Map(position: $cameraPosition) {
                // Real Turn-by-Turn Driving Route along Bridges & Streets
                if !routeCoordinates.isEmpty {
                    MapPolyline(coordinates: routeCoordinates)
                        .stroke(
                            AppColors.teal,
                            style: StrokeStyle(lineWidth: 5.5, lineCap: .round, lineJoin: .round)
                        )
                }

                // User Location Annotation (Fixed Center Anchor)
                Annotation(localization.isArabic ? "موقعك" : "You", coordinate: userLocation, anchor: .center) {
                    ZStack {
                        Circle()
                            .fill(AppColors.teal.opacity(0.20))
                            .frame(width: 26, height: 26)
                        Circle()
                            .fill(Color.white)
                            .frame(width: 14, height: 14)
                            .shadow(color: Color.black.opacity(0.15), radius: 3, y: 1)
                        Circle()
                            .fill(AppColors.teal)
                            .frame(width: 10, height: 10)
                    }
                }

                // Place Branches Annotations (Fixed Bottom Anchor to Pin Pointer Tip)
                ForEach(Array(place.branches.enumerated()), id: \.element.id) { index, branch in
                    Annotation(
                        branch.localizedLabel(isArabic: localization.isArabic),
                        coordinate: CLLocationCoordinate2D(latitude: branch.lat, longitude: branch.lng),
                        anchor: .bottom
                    ) {
                        BranchMapAnnotationPin(
                            place: place,
                            branch: branch,
                            isSelected: selectedBranchIndex == index,
                            isArabic: localization.isArabic,
                            onTap: {
                                selectBranch(at: index)
                            }
                        )
                    }
                }
            }
            .mapStyle(.standard(elevation: .flat))
            .mapControlVisibility(.hidden)
            .frame(height: 265)
            .clipShape(RoundedRectangle(cornerRadius: 22, style: .continuous))
            .overlay(
                // Subtle bottom vignette for depth
                LinearGradient(
                    colors: [Color.clear, Color.black.opacity(0.10)],
                    startPoint: .top,
                    endPoint: .bottom
                )
                .allowsHitTesting(false)
            )

            // Floating Glass Controls (Apple Maps directions, ETA, & Recenter)
            VStack(spacing: 8) {
                HStack(spacing: 8) {
                    // Open in Navigation Apps
                    Button(action: {
                        UIImpactFeedbackGenerator(style: .medium).impactOccurred()
                        showNavigationAppDialog = true
                    }) {
                        HStack(spacing: 5) {
                            Image(systemName: "arrow.triangle.turn.up.right.circle.fill")
                                .font(.system(size: 13, weight: .bold))
                            Text(localization.isArabic ? "الاتجاهات والملاحة" : "Directions")
                                .font(.app(11, .bold, isArabic: localization.isArabic))
                        }
                        .foregroundColor(AppColors.teal)
                        .padding(.horizontal, 10)
                        .padding(.vertical, 6)
                        .background(.ultraThinMaterial)
                        .clipShape(Capsule())
                        .shadow(color: Color.black.opacity(0.12), radius: 6, y: 2)
                    }

                    // ETA Driving Badge
                    HStack(spacing: 5) {
                        Circle()
                            .fill(AppColors.accentGreen)
                            .frame(width: 6, height: 6)

                        Image(systemName: "car.fill")
                            .font(.system(size: 10, weight: .bold))
                            .foregroundColor(AppColors.teal)

                        Text(localization.isArabic ? "~\(estimatedDriveMinutes) د بالسيارة" : "~\(estimatedDriveMinutes)m drive")
                            .font(.app(11, .bold, isArabic: localization.isArabic))
                            .foregroundColor(AppColors.textPrimary)
                    }
                    .padding(.horizontal, 9)
                    .padding(.vertical, 6)
                    .background(.ultraThinMaterial)
                    .clipShape(Capsule())
                    .shadow(color: Color.black.opacity(0.12), radius: 6, y: 2)

                    Spacer()

                    // Recenter Button
                    Button(action: {
                        UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        recenterCamera()
                    }) {
                        Image(systemName: "location.fill")
                            .font(.system(size: 12, weight: .bold))
                            .foregroundColor(AppColors.teal)
                            .frame(width: 32, height: 32)
                            .background(.ultraThinMaterial)
                            .clipShape(Circle())
                            .shadow(color: Color.black.opacity(0.12), radius: 6, y: 2)
                    }
                }
                .padding(10)

                Spacer()

                // Address & Distance Glass Pill at the bottom of the map
                HStack(spacing: 8) {
                    Image(systemName: "mappin.circle.fill")
                        .font(.system(size: 14))
                        .foregroundColor(AppColors.teal)

                    Text(currentBranch.localizedAddress(isArabic: localization.isArabic))
                        .font(.app(11.5, .medium, isArabic: localization.isArabic))
                        .foregroundColor(AppColors.textPrimary)
                        .lineLimit(1)

                    Spacer()

                    Text(displayDistanceString)
                        .font(.scaledSystem(size: 11.5, weight: .bold, design: .rounded))
                        .foregroundColor(AppColors.textSecondary)
                }
                .padding(.horizontal, 12)
                .padding(.vertical, 7)
                .background(.ultraThinMaterial)
                .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
                .padding(10)
            }
        }
        .clipShape(RoundedRectangle(cornerRadius: 22, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 22, style: .continuous)
                .strokeBorder(AppColors.cardBorder, lineWidth: 1)
        )
        .shadow(color: Color.black.opacity(colorScheme == .dark ? 0.3 : 0.05), radius: 10, y: 3)
    }

    // MARK: - Real Driving Route & Camera Positioning via RouteDirectionsService
    @MainActor
    func fetchRouteForCurrentBranch() async {
        isCalculatingRoute = true
        let start = userLocation
        let dest = currentBranch.coordinate

        if let route = await RouteDirectionsService.shared.fetchRoute(from: start, to: dest) {
            guard !Task.isCancelled else { return }
            self.routeCoordinates = route.coordinates
            self.calculatedRouteInfo = route
            self.isCalculatingRoute = false

            if !route.coordinates.isEmpty {
                var mapRect = MKMapRect.null
                for coord in route.coordinates {
                    let point = MKMapPoint(coord)
                    mapRect = mapRect.union(MKMapRect(x: point.x, y: point.y, width: 0, height: 0))
                }
                let padded = mapRect.insetBy(dx: -max(mapRect.size.width * 0.35, 1500), dy: -max(mapRect.size.height * 0.55, 2200))
                withAnimation(.easeInOut(duration: 0.6)) {
                    self.cameraPosition = .rect(padded)
                }
            }
        } else {
            guard !Task.isCancelled else { return }
            self.routeCoordinates = [start, dest]
            self.calculatedRouteInfo = nil
            self.isCalculatingRoute = false
            recenterCamera()
        }
    }

    @MainActor
    func recenterCamera() {
        let start = userLocation
        let dest = currentBranch.coordinate
        var mapRect = MKMapRect.null
        let p1 = MKMapPoint(start)
        let p2 = MKMapPoint(dest)
        mapRect = mapRect.union(MKMapRect(x: p1.x, y: p1.y, width: 0, height: 0))
        mapRect = mapRect.union(MKMapRect(x: p2.x, y: p2.y, width: 0, height: 0))
        for coord in routeCoordinates {
            let p = MKMapPoint(coord)
            mapRect = mapRect.union(MKMapRect(x: p.x, y: p.y, width: 0, height: 0))
        }
        let padded = mapRect.insetBy(dx: -max(mapRect.size.width * 0.35, 1500), dy: -max(mapRect.size.height * 0.55, 2200))
        withAnimation(.easeInOut(duration: 0.5)) {
            cameraPosition = .rect(padded)
        }
    }

    // MARK: - 2. Service Header & Rating Identity Card
    var serviceHeaderCard: some View {
        VStack(spacing: 14) {
            HStack(spacing: 14) {
                ZStack {
                    RoundedRectangle(cornerRadius: 18, style: .continuous)
                        .fill(place.color.opacity(colorScheme == .dark ? 0.25 : 0.12))
                        .frame(width: 58, height: 58)

                    Image(systemName: place.iconName)
                        .font(.system(size: 26, weight: .semibold))
                        .foregroundColor(place.color)
                }

                VStack(alignment: .leading, spacing: 4) {
                    HStack(spacing: 6) {
                        Text(place.localizedName(isArabic: localization.isArabic))
                            .font(.app(17, .bold, isArabic: localization.isArabic))
                            .foregroundColor(AppColors.textPrimary)
                            .lineLimit(2)

                        Image(systemName: "checkmark.seal.fill")
                            .font(.system(size: 14))
                            .foregroundColor(AppColors.teal)
                    }

                    HStack(spacing: 8) {
                        // Category Pill
                        Text(place.category.title(isArabic: localization.isArabic))
                            .font(.app(11, .medium, isArabic: localization.isArabic))
                            .foregroundColor(place.color)
                            .padding(.horizontal, 8)
                            .padding(.vertical, 3)
                            .background(place.color.opacity(0.12))
                            .clipShape(Capsule())

                        // Star Rating
                        HStack(spacing: 3) {
                            Image(systemName: "star.fill")
                                .font(.system(size: 11))
                                .foregroundColor(AppColors.amber)
                            Text(String(format: "%.1f", place.starRating))
                                .font(.scaledSystem(size: 12, weight: .bold, design: .rounded))
                                .foregroundColor(AppColors.textPrimary)
                            Text("(\(place.reviewCount))")
                                .font(.app(11, .regular, isArabic: localization.isArabic))
                                .foregroundColor(AppColors.textTertiary)
                        }
                    }
                }

                Spacer()
            }
        }
        .padding(14)
        .background(AppColors.cardBackground)
        .clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 18, style: .continuous)
                .strokeBorder(AppColors.cardBorder, lineWidth: 1)
        )
    }

    // MARK: - 3. Quick Real-Time Metrics Strip
    var quickMetricsStrip: some View {
        HStack(spacing: 0) {
            metricItem(
                titleAr: "الانتظار المتوقع",
                titleEn: "Est. Wait",
                value: "~\(currentBranch.estWaitMinutes) \(localization.isArabic ? "د" : "min")",
                icon: "timer",
                color: AppColors.teal
            )

            Divider()
                .frame(height: 28)

            metricItem(
                titleAr: "أمامك بالدور",
                titleEn: "Ahead of You",
                value: "\(currentBranch.waiting) \(localization.isArabic ? "عملاء" : "ahead")",
                icon: "person.2.fill",
                color: currentBranch.waiting <= 2 ? AppColors.accentGreen : AppColors.amber
            )

            Divider()
                .frame(height: 28)

            metricItem(
                titleAr: "الحالة الآن",
                titleEn: "Status",
                value: currentBranch.isOpen ? (localization.isArabic ? "مفتوح" : "Open") : (localization.isArabic ? "مغلق" : "Closed"),
                icon: currentBranch.isOpen ? "checkmark.circle.fill" : "moon.fill",
                color: currentBranch.isOpen ? AppColors.accentGreen : AppColors.accentRed
            )
        }
        .padding(.vertical, 10)
        .background(AppColors.cardBackground)
        .clipShape(RoundedRectangle(cornerRadius: 16, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 16, style: .continuous)
                .strokeBorder(AppColors.cardBorder, lineWidth: 1)
        )
    }

    func metricItem(titleAr: String, titleEn: String, value: String, icon: String, color: Color) -> some View {
        VStack(spacing: 3) {
            HStack(spacing: 4) {
                Image(systemName: icon)
                    .font(.system(size: 10))
                    .foregroundColor(color)

                Text(localization.isArabic ? titleAr : titleEn)
                    .font(.app(10, .regular, isArabic: localization.isArabic))
                    .foregroundColor(AppColors.textSecondary)
            }

            Text(value)
                .font(.app(13, .bold, isArabic: localization.isArabic))
                .foregroundColor(AppColors.textPrimary)
        }
        .frame(maxWidth: .infinity)
    }

    func selectBranch(at index: Int) {
        guard index < place.branches.count else { return }
        UIImpactFeedbackGenerator(style: .light).impactOccurred()
        withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
            selectedBranchIndex = index
        }
    }

    // MARK: - 4. Branch Selector Section with Live Queue Counts
    var branchSelectorSection: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Label {
                    Text(localization.isArabic ? "اختر الفرع المطلوب" : "Select Branch")
                        .font(.app(14, .bold, isArabic: localization.isArabic))
                        .foregroundColor(AppColors.textPrimary)
                } icon: {
                    Image(systemName: "building.2.crop.circle.fill")
                        .foregroundColor(AppColors.indigo)
                }

                Spacer()

                Text("\(selectedBranchIndex + 1) / \(place.branches.count)")
                    .font(.app(11, .bold, isArabic: localization.isArabic))
                    .foregroundColor(AppColors.textSecondary)
                    .padding(.horizontal, 8)
                    .padding(.vertical, 3)
                    .background(AppColors.subtleFill)
                    .clipShape(Capsule())
            }

            VStack(spacing: 10) {
                ForEach(Array(place.branches.enumerated()), id: \.element.id) { index, branch in
                    let isSelected = selectedBranchIndex == index
                    Button(action: {
                        selectBranch(at: index)
                    }) {
                        HStack(spacing: 12) {
                            // Radio Indicator
                            ZStack {
                                Circle()
                                    .strokeBorder(isSelected ? AppColors.teal : AppColors.cardBorder, lineWidth: 2)
                                    .frame(width: 22, height: 22)

                                if isSelected {
                                    Circle()
                                        .fill(AppColors.teal)
                                        .frame(width: 12, height: 12)
                                }
                            }

                            VStack(alignment: .leading, spacing: 3) {
                                Text(branch.localizedLabel(isArabic: localization.isArabic))
                                    .font(.app(14, isSelected ? .bold : .medium, isArabic: localization.isArabic))
                                    .foregroundColor(AppColors.textPrimary)

                                Text(branch.localizedAddress(isArabic: localization.isArabic))
                                    .font(.app(12, .regular, isArabic: localization.isArabic))
                                    .foregroundColor(AppColors.textSecondary)
                                    .lineLimit(1)
                            }

                            Spacer()

                            VStack(alignment: .trailing, spacing: 2) {
                                HStack(spacing: 4) {
                                    Circle()
                                        .fill(branch.waiting <= 2 ? AppColors.accentGreen : AppColors.amber)
                                        .frame(width: 7, height: 7)
                                    Text(localization.isArabic ? "\(branch.waiting) انتظار" : "\(branch.waiting) in line")
                                        .font(.app(11, .bold, isArabic: localization.isArabic))
                                        .foregroundColor(branch.waiting <= 2 ? AppColors.accentGreen : AppColors.amber)
                                }

                                Text(branch.realDistanceFormatted(isArabic: localization.isArabic))
                                    .font(.app(11, .regular, isArabic: localization.isArabic))
                                    .foregroundColor(AppColors.textTertiary)
                            }
                        }
                        .padding(13)
                        .background(
                            isSelected
                                ? AppColors.teal.opacity(colorScheme == .dark ? 0.15 : 0.06)
                                : AppColors.cardBackground
                        )
                        .clipShape(RoundedRectangle(cornerRadius: 16, style: .continuous))
                        .overlay(
                            RoundedRectangle(cornerRadius: 16, style: .continuous)
                                .strokeBorder(
                                    isSelected ? AppColors.teal : AppColors.cardBorder,
                                    lineWidth: isSelected ? 1.5 : 1
                                )
                        )
                    }
                    .buttonStyle(ScaleButtonStyle(scale: 0.98, pressedOpacity: 0.9))
                }
            }
        }
        .padding(15)
        .background(AppColors.cardBackground)
        .clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 18, style: .continuous)
                .strokeBorder(AppColors.cardBorder, lineWidth: 1)
        )
    }

    // MARK: - 5. About Section
    var aboutSection: some View {
        VStack(alignment: .leading, spacing: 10) {
            Label {
                Text(localization.isArabic ? "عن الخدمة" : "About Service")
                    .font(.app(14, .bold, isArabic: localization.isArabic))
                    .foregroundColor(AppColors.textPrimary)
            } icon: {
                Image(systemName: "info.circle.fill")
                    .foregroundColor(AppColors.teal)
            }

            Text(place.localizedAbout(isArabic: localization.isArabic))
                .font(.app(13, .regular, isArabic: localization.isArabic))
                .foregroundColor(AppColors.textSecondary)
                .lineSpacing(4)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(15)
        .background(AppColors.cardBackground)
        .clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 18, style: .continuous)
                .strokeBorder(AppColors.cardBorder, lineWidth: 1)
        )
    }

    // MARK: - 6. Working Hours Section
    var workingHoursSection: some View {
        HStack(spacing: 12) {
            ZStack {
                Circle()
                    .fill(AppColors.amber.opacity(colorScheme == .dark ? 0.20 : 0.12))
                    .frame(width: 40, height: 40)
                Image(systemName: "clock.badge.checkmark.fill")
                    .foregroundColor(AppColors.amber)
                    .font(.system(size: 18))
            }

            VStack(alignment: .leading, spacing: 2) {
                Text(localization.isArabic ? "مواعيد العمل الرسمية" : "Official Working Hours")
                    .font(.app(11, .medium, isArabic: localization.isArabic))
                    .foregroundColor(AppColors.textSecondary)

                Text(place.localizedWorkingHours(isArabic: localization.isArabic))
                    .font(.app(13, .bold, isArabic: localization.isArabic))
                    .foregroundColor(AppColors.textPrimary)
            }

            Spacer()

            Text(currentBranch.isOpen
                 ? (localization.isArabic ? "مفتوح الآن" : "Open Now")
                 : (localization.isArabic ? "مغلق" : "Closed"))
                .font(.app(11, .bold, isArabic: localization.isArabic))
                .foregroundColor(currentBranch.isOpen ? AppColors.accentGreen : AppColors.accentRed)
                .padding(.horizontal, 8)
                .padding(.vertical, 4)
                .background(
                    (currentBranch.isOpen ? AppColors.accentGreen : AppColors.accentRed)
                        .opacity(colorScheme == .dark ? 0.2 : 0.1)
                )
                .clipShape(Capsule())
        }
        .padding(14)
        .background(AppColors.cardBackground)
        .clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 18, style: .continuous)
                .strokeBorder(AppColors.cardBorder, lineWidth: 1)
        )
    }

}
