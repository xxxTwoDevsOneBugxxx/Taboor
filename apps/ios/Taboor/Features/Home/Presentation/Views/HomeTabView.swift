import SwiftUI
import MapKit

// MARK: - Redesigned Native iOS 26 Home / Dashboard View

public struct HomeTabView: View {
    @Binding var selectedTab: TaboorTab
    public let onNavigateToQueue: () -> Void
    public let onNavigateToProfile: () -> Void
    public let onNavigateToAlerts: () -> Void

    @StateObject var dataService = QueueDataService.shared
    @ObservedObject var localization = LocalizationManager.shared
    @ObservedObject var locationService = UserLocationService.shared
    @Environment(\.colorScheme) var colorScheme

    @State var user: User? = AuthRepository.shared.getSavedUser()
    @State var searchQuery = ""
    @State var showQRScanner = false
    @State var qrBounce = false
    @State var selectedPlaceForDetails: ServicePlace? = nil
    @State var navigateToAllServicesWithCategory: ServiceCategory? = nil
    @State var isNavigatingToAllServices = false
    @State var selectedLocation: String = "المعادي، شارع النصر"
    @State var showLocationPickerSheet = false
    @State var showLiveTracking = false

    // Home Mini-Map Coordinates & Camera
    var homeUserCoord: CLLocationCoordinate2D {
        locationService.effectiveCoordinate
    }
    var homeDestinationCoord: CLLocationCoordinate2D {
        dataService.activeTicket?.destinationCoordinate ?? CLLocationCoordinate2D(latitude: 30.0585, longitude: 31.3465)
    }
    @State var homeRouteInfo: CalculatedRouteInfo? = nil
    var homeRouteCoords: [CLLocationCoordinate2D] {
        if let info = homeRouteInfo, !info.coordinates.isEmpty {
            return info.coordinates
        }
        return [homeUserCoord, homeDestinationCoord]
    }
    @State var homeMapCamera: MapCameraPosition = .automatic

    public init(
        selectedTab: Binding<TaboorTab> = .constant(.home),
        onNavigateToQueue: @escaping () -> Void,
        onNavigateToProfile: @escaping () -> Void = {},
        onNavigateToAlerts: @escaping () -> Void = {}
    ) {
        self._selectedTab = selectedTab
        self.onNavigateToQueue = onNavigateToQueue
        self.onNavigateToProfile = onNavigateToProfile
        self.onNavigateToAlerts = onNavigateToAlerts
    }

    var fastQueues: [ServicePlace] {
        let userCoord = locationService.effectiveCoordinate
        let localPlaces = dataService.places.filter { $0.isAvailableInLocalArea(around: userCoord) }
        let candidatePlaces = localPlaces.isEmpty ? dataService.places : localPlaces

        let lowWaiting = candidatePlaces.filter { $0.totalWaiting <= 5 }
        let placesToUse = lowWaiting.isEmpty ? candidatePlaces : lowWaiting

        return placesToUse
            .sorted { p1, p2 in
                if p1.totalWaiting != p2.totalWaiting {
                    return p1.totalWaiting < p2.totalWaiting
                }
                let d1 = p1.primaryBranch.map { locationService.distance(to: $0.coordinate) } ?? 999_999
                let d2 = p2.primaryBranch.map { locationService.distance(to: $0.coordinate) } ?? 999_999
                return d1 < d2
            }
            .prefix(6)
            .map { $0 }
    }

    var topRated: [ServicePlace] {
        let userCoord = locationService.effectiveCoordinate
        let localPlaces = dataService.places.filter { $0.isAvailableInLocalArea(around: userCoord) }
        let candidatePlaces = localPlaces.isEmpty ? dataService.places : localPlaces

        return candidatePlaces
            .sorted { $0.starRating > $1.starRating }
            .prefix(3)
            .map { $0 }
    }

    public var body: some View {
        NavigationStack {
            ZStack(alignment: .bottom) {
                ScrollView(showsIndicators: false) {
                    VStack(spacing: 18) {
                        // 1. Unified Premium Header Bar (Avatar + Greeting + Location + Action Buttons)
                        topHeaderBar

                        // 2. Interactive Search Bar Card
                        searchBarCard

                        // 3. Dynamic Live Ticket Hero or Booking Invitation
                        ticketHeroCard

                        // 4. Categories Grid
                        categoriesSection

                        // 5. "أسرع الطوابير بالقرب منك" (Fast Queues Near You)
                        fastQueuesSection

                        // 6. "الأعلى تقييماً" (Top Rated Providers)
                        topRatedSection

                        Spacer().frame(height: 130)
                    }
                    .padding(.horizontal, 20)
                    .padding(.top, 12)
                }
                .background(AppColors.screenBackground.ignoresSafeArea())
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .background(AppColors.screenBackground.ignoresSafeArea())
            .toolbar(.hidden, for: .navigationBar)
            .refreshable {
                await dataService.refreshAll()
            }
            .sheet(isPresented: $showQRScanner) {
                QRScannerView(onQueueJoined: {
                    onNavigateToQueue()
                })
            }
            .sheet(item: $selectedPlaceForDetails) { place in
                NavigationStack {
                    ServiceDetailsView(place: place, onQueueJoined: {
                        selectedPlaceForDetails = nil
                        isNavigatingToAllServices = false
                        dataService.isTabBarHidden = false
                        onNavigateToQueue()
                    })
                }
            }
            .sheet(isPresented: $showLocationPickerSheet) {
                LocationPickerSheetView(selectedLocation: $selectedLocation)
            }
            .fullScreenCover(isPresented: $showLiveTracking) {
                LiveQueueTrackingView()
            }
            .navigationDestination(isPresented: $isNavigatingToAllServices) {
                AllServicesView(initialCategory: navigateToAllServicesWithCategory) { place in
                    selectedPlaceForDetails = place
                }
                .onDisappear {
                    dataService.isTabBarHidden = false
                }
            }
            .onChange(of: dataService.shouldNavigateToQueueTab) { _, shouldNavigate in
                if shouldNavigate {
                    selectedPlaceForDetails = nil
                    isNavigatingToAllServices = false
                    showQRScanner = false
                    showLocationPickerSheet = false
                    dataService.isTabBarHidden = false
                    showLiveTracking = true
                    dataService.shouldNavigateToQueueTab = false
                }
            }
            .onChange(of: dataService.showAllServicesScreen) { _, show in
                if show {
                    dataService.isTabBarHidden = true
                    navigateToAllServicesWithCategory = nil
                    isNavigatingToAllServices = true
                    dataService.showAllServicesScreen = false
                }
            }
            .onAppear {
                user = AuthRepository.shared.getSavedUser()
                locationService.requestPermission()
                if locationService.isManualOverride {
                    selectedLocation = locationService.effectiveAddress
                } else if locationService.isAuthorized && locationService.userCoordinate != nil {
                    selectedLocation = locationService.currentAddress
                }
            }
            .onChange(of: locationService.effectiveAddress) { _, newAddr in
                if !newAddr.isEmpty {
                    selectedLocation = newAddr
                }
            }
            .task(id: "\(locationService.effectiveCoordinate.latitude),\(locationService.effectiveCoordinate.longitude),\(dataService.activeTicket?.destinationCoordinate.latitude ?? 0),\(dataService.activeTicket?.destinationCoordinate.longitude ?? 0)") {
                do {
                    try await Task.sleep(nanoseconds: 400_000_000)
                } catch {
                    return
                }
                guard !Task.isCancelled else { return }
                if let ticket = dataService.activeTicket {
                    let start = locationService.effectiveCoordinate
                    let dest = ticket.destinationCoordinate
                    let info = await RouteDirectionsService.shared.fetchRoute(from: start, to: dest)
                    guard !Task.isCancelled else { return }
                    await MainActor.run {
                        self.homeRouteInfo = info
                        if let coords = info?.coordinates, !coords.isEmpty {
                            var mapRect = MKMapRect.null
                            for coord in coords {
                                let point = MKMapPoint(coord)
                                mapRect = mapRect.union(MKMapRect(x: point.x, y: point.y, width: 0, height: 0))
                            }
                            let padded = mapRect.insetBy(dx: -max(mapRect.size.width * 0.35, 1200), dy: -max(mapRect.size.height * 0.45, 1800))
                            withAnimation(.easeInOut(duration: 0.6)) {
                                self.homeMapCamera = .rect(padded)
                            }
                        }
                    }
                }
            }
        }
        .background(AppColors.screenBackground.ignoresSafeArea())
        .environment(\.layoutDirection, localization.layoutDirection)
    }

    // MARK: - 1. Brand & Location Header (Matching HTML Native Redesign)
    var topHeaderBar: some View {
        HStack(alignment: .center, spacing: 10) {
            // Brand Side (Logo + taboor. + Location Picker)
            HStack(spacing: 10) {
                // Taboor Squircles Logo with official "T & ط" SVG vector mark
                TaboorLogoIcon(size: 38)

                VStack(alignment: .leading, spacing: 2) {
                    // Brand Wordmark strictly LTR: "taboor." with Inter Bold font and amber dot
                    HStack(spacing: 0) {
                        Text("taboor")
                            .font(.inter(19, .bold))
                            .tracking(-0.8)
                            .foregroundColor(AppColors.ink)
                        Text(".")
                            .font(.inter(19, .bold))
                            .tracking(-0.8)
                            .foregroundColor(AppColors.amber)
                    }
                    .environment(\.layoutDirection, .leftToRight)

                    Button(action: {
                        UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        showLocationPickerSheet = true
                    }) {
                        HStack(spacing: 3) {
                            Image(systemName: "mappin.and.ellipse")
                                .font(.system(size: 10, weight: .bold))
                                .foregroundColor(AppColors.teal)

                            Text(selectedLocation)
                                .font(.app(11.5, .medium, isArabic: localization.isArabic))
                                .foregroundColor(AppColors.textSecondary)
                                .lineLimit(2)
                                .fixedSize(horizontal: false, vertical: true)

                            Image(systemName: "chevron.down")
                                .font(.system(size: 8, weight: .bold))
                                .foregroundColor(AppColors.teal)
                        }
                    }
                    .buttonStyle(.plain)
                }
            }

            Spacer()

            // Actions: QR Scanner & Profile / Notifications
            HStack(spacing: 8) {
                // QR Scanner
                Button(action: {
                    UIImpactFeedbackGenerator(style: .light).impactOccurred()
                    showQRScanner = true
                }) {
                    Image(systemName: "qrcode.viewfinder")
                        .font(.system(size: 15, weight: .semibold))
                        .foregroundColor(AppColors.ink)
                        .frame(width: 38, height: 38)
                        .background(AppColors.cardBackground)
                        .clipShape(RoundedRectangle(cornerRadius: 11, style: .continuous))
                        .overlay(
                            RoundedRectangle(cornerRadius: 11, style: .continuous)
                                .strokeBorder(AppColors.cardBorder, lineWidth: 1)
                        )
                        .shadow(color: Color.black.opacity(0.04), radius: 4, y: 1.5)
                }
                .buttonStyle(ScaleButtonStyle(scale: 0.94, pressedOpacity: 0.85))

                // Notifications / Alerts
                Button(action: {
                    UIImpactFeedbackGenerator(style: .light).impactOccurred()
                    withAnimation(.spring(response: 0.32, dampingFraction: 0.8)) {
                        selectedTab = .alerts
                    }
                    onNavigateToAlerts()
                }) {
                    ZStack(alignment: .topTrailing) {
                        Image(systemName: "bell.fill")
                            .font(.system(size: 14, weight: .semibold))
                            .foregroundColor(AppColors.ink)
                            .frame(width: 38, height: 38)
                            .background(AppColors.cardBackground)
                            .clipShape(RoundedRectangle(cornerRadius: 11, style: .continuous))
                            .overlay(
                                RoundedRectangle(cornerRadius: 11, style: .continuous)
                                    .strokeBorder(AppColors.cardBorder, lineWidth: 1)
                            )
                            .shadow(color: Color.black.opacity(0.04), radius: 4, y: 1.5)

                        if dataService.unreadAlertsCount > 0 {
                            Circle()
                                .fill(AppColors.amber)
                                .frame(width: 8, height: 8)
                                .offset(x: -6, y: 6)
                        }
                    }
                }
                .buttonStyle(ScaleButtonStyle(scale: 0.94, pressedOpacity: 0.85))
            }
        }
        .padding(.vertical, 4)
    }

    func navigateToServices(category: ServiceCategory? = nil) {
        dataService.isTabBarHidden = true
        navigateToAllServicesWithCategory = category
        isNavigatingToAllServices = true
    }

    // MARK: - 2. Quick Search Card (Option 2: Native White with Filter Pill)
    var searchBarCard: some View {
        Button(action: {
            UIImpactFeedbackGenerator(style: .light).impactOccurred()
            navigateToServices()
        }) {
            HStack(spacing: 10) {
                Image(systemName: "magnifyingglass")
                    .font(.system(size: 15, weight: .semibold))
                    .foregroundColor(AppColors.teal)

                Text(localization.isArabic ? "ابحث عن دكتور، عيادة، صالون، خدمة..." : "Search clinic, doctor, salon, service...")
                    .font(.app(13, .regular, isArabic: localization.isArabic))
                    .foregroundColor(AppColors.textSecondary)

                Spacer()

                Image(systemName: "slider.horizontal.3")
                    .font(.system(size: 12, weight: .bold))
                    .foregroundColor(AppColors.teal)
                    .frame(width: 28, height: 28)
                    .background(AppColors.softTeal)
                    .clipShape(RoundedRectangle(cornerRadius: 8, style: .continuous))
            }
            .padding(.horizontal, 14)
            .frame(height: 46)
            .background(AppColors.cardBackground)
            .clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
            .overlay(
                RoundedRectangle(cornerRadius: 14, style: .continuous)
                    .strokeBorder(AppColors.cardBorder, lineWidth: 1)
            )
            .shadow(color: Color.black.opacity(0.03), radius: 6, y: 2)
        }
        .buttonStyle(ScaleButtonStyle(scale: 0.99, pressedOpacity: 0.95))
    }

    // MARK: - 3. Dynamic Live Ticket Hero Card
    @ViewBuilder
    var ticketHeroCard: some View {
        if let ticket = dataService.activeTicket {
            activeTicketCard(ticket)
        } else {
            emptyQueueHeroCard
        }
    }

    // Active Ticket Card (Option 2: Uber Trip Tray with Live Route Map)
    func activeTicketCard(_ ticket: UserTicket) -> some View {
        VStack(spacing: 0) {
            // 1. Top Wide Map View (Tapping opens the full-screen live tracking view!)
            Button(action: {
                UIImpactFeedbackGenerator(style: .medium).impactOccurred()
                showLiveTracking = true
            }) {
                uberMapHeaderView(ticket: ticket)
            }
            .buttonStyle(ScaleButtonStyle(scale: 0.99, pressedOpacity: 0.95))

            // Subtle separator line
            Divider()
                .opacity(colorScheme == .dark ? 0.3 : 0.15)

            // 2. Bottom Ticket Tray
            VStack(spacing: 12) {
                // Info row: Clinic info full-width & Ticket pill
                Button(action: {
                    UIImpactFeedbackGenerator(style: .medium).impactOccurred()
                    showLiveTracking = true
                }) {
                    VStack(alignment: .leading, spacing: 6) {
                        // Title Full Width (Takes 100% of Card Width)
                        Text(ticket.localizedServiceName(isArabic: localization.isArabic))
                            .font(.app(16.5, .extraBold, isArabic: localization.isArabic))
                            .foregroundColor(AppColors.textPrimary)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .lineLimit(1)
                            .minimumScaleFactor(0.85)

                        // Subtitle & Ticket Pill Row
                        HStack(alignment: .center, spacing: 10) {
                            Text("\(ticket.localizedBranch(isArabic: localization.isArabic)) • \(ticket.localizedCounter(isArabic: localization.isArabic))")
                                .font(.app(12, .medium, isArabic: localization.isArabic))
                                .foregroundColor(AppColors.textSecondary)
                                .lineLimit(1)

                            Spacer(minLength: 4)

                            // Compact Ticket Pill
                            HStack(spacing: 4) {
                                Text(localization.isArabic ? "تذكرتك" : "Ticket")
                                    .font(.app(10, .medium, isArabic: localization.isArabic))
                                    .foregroundColor(AppColors.textSecondary)

                                Text(ticket.ticketNumber)
                                    .font(.scaledSystem(size: 13.5, weight: .black, design: .rounded))
                                    .foregroundColor(AppColors.teal)
                            }
                            .padding(.horizontal, 10)
                            .padding(.vertical, 4)
                            .background(AppColors.teal.opacity(colorScheme == .dark ? 0.22 : 0.10))
                            .clipShape(Capsule())
                        }
                    }
                }
                .buttonStyle(.plain)

                // Progress Bar
                ProgressView(value: ticket.progress)
                    .tint(AppColors.teal)

                // Stats & CTA Row
                HStack {
                    HStack(spacing: 5) {
                        Circle()
                            .fill(AppColors.amber)
                            .frame(width: 6, height: 6)
                        Text(localization.isArabic
                             ? "أمامك \(ticket.waitingAhead) في الانتظار"
                             : "\(ticket.waitingAhead) ahead of you")
                            .font(.app(12, .bold, isArabic: localization.isArabic))
                            .foregroundColor(AppColors.amber)
                    }

                    Spacer()

                    // Primary Live Tracking CTA
                    Button(action: {
                        UIImpactFeedbackGenerator(style: .medium).impactOccurred()
                        showLiveTracking = true
                    }) {
                        HStack(spacing: 5) {
                            Image(systemName: "location.fill")
                                .font(.system(size: 11, weight: .bold))
                            Text(localization.isArabic ? "تتبع مباشر" : "Live Track")
                                .font(.app(12.5, .bold, isArabic: localization.isArabic))
                            Image(systemName: localization.isArabic ? "chevron.left" : "chevron.right")
                                .font(.system(size: 9.5, weight: .bold))
                        }
                        .foregroundColor(.white)
                        .padding(.horizontal, 12)
                        .padding(.vertical, 6.5)
                        .background(
                            LinearGradient(
                                colors: [AppColors.teal, AppColors.deepTeal],
                                startPoint: .leading,
                                endPoint: .trailing
                            )
                        )
                        .clipShape(Capsule())
                        .shadow(color: AppColors.teal.opacity(0.3), radius: 4, y: 2)
                    }
                    .buttonStyle(ScaleButtonStyle(scale: 0.96, pressedOpacity: 0.85))
                }
            }
            .padding(14)
            .background(AppColors.cardBackground)
        }
        .clipShape(RoundedRectangle(cornerRadius: 22, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 22, style: .continuous)
                .strokeBorder(AppColors.teal.opacity(colorScheme == .dark ? 0.35 : 0.25), lineWidth: 1.2)
        )
        .shadow(color: Color.black.opacity(colorScheme == .dark ? 0.25 : 0.06), radius: 10, y: 4)
    }

    // Top Wide Map View for Active Ticket (Real Apple Maps MapKit)
    func uberMapHeaderView(ticket: UserTicket) -> some View {
        ZStack {
            // 1. Real Native Apple Map
            Map(position: $homeMapCamera) {
                // Real Route Polyline
                MapPolyline(coordinates: homeRouteCoords)
                    .stroke(
                        AppColors.teal,
                        style: StrokeStyle(lineWidth: 5, lineCap: .round, lineJoin: .round)
                    )

                // User Location Pin
                Annotation(localization.isArabic ? "موقعك" : "You", coordinate: homeUserCoord) {
                    ZStack {
                        Circle()
                            .fill(AppColors.teal.opacity(0.30))
                            .frame(width: 24, height: 24)
                        Circle()
                            .fill(AppColors.teal)
                            .frame(width: 12, height: 12)
                        Circle()
                            .fill(Color.white)
                            .frame(width: 4, height: 4)
                    }
                }

                // Clinic Destination Pin
                Annotation(ticket.localizedServiceName(isArabic: localization.isArabic), coordinate: homeDestinationCoord) {
                    VStack(spacing: 0) {
                        ZStack {
                            Circle()
                                .fill(AppColors.deepTeal)
                                .frame(width: 28, height: 28)
                                .overlay(Circle().stroke(Color.white, lineWidth: 2))
                                .shadow(color: Color.black.opacity(0.25), radius: 4, y: 2)

                            Image(systemName: "cross.fill")
                                .font(.system(size: 11, weight: .bold))
                                .foregroundColor(.white)
                        }

                        Image(systemName: "arrowtriangle.down.fill")
                            .font(.system(size: 8))
                            .foregroundColor(AppColors.deepTeal)
                            .offset(y: -2)
                    }
                }
            }
            .mapStyle(.standard(elevation: .realistic))
            .disabled(true) // Allows smooth scrolling of the parent ScrollView without intercepting touch
            .overlay(
                // Subtle gradient overlay for depth
                LinearGradient(
                    colors: [Color.clear, Color.black.opacity(0.08)],
                    startPoint: .top,
                    endPoint: .bottom
                )
            )

            // 2. Floating Live ETA Badge & Expand CTA
            VStack {
                HStack {
                    // Live Status Floating Badge
                    HStack(spacing: 6) {
                        Circle()
                            .fill(AppColors.accentGreen)
                            .frame(width: 7, height: 7)
                            .symbolEffect(.pulse)

                        let durationText = homeRouteInfo?.formattedDuration(isArabic: localization.isArabic) ?? "~\(ticket.estMinutes) " + (localization.isArabic ? "د" : "m")
                        let distanceText = homeRouteInfo?.formattedDistance(isArabic: localization.isArabic) ?? ""
                        Text(distanceText.isEmpty ? "\(durationText)" : "\(distanceText) • \(durationText)")
                            .font(.app(11.5, .bold, isArabic: localization.isArabic))
                            .foregroundColor(AppColors.textPrimary)
                    }
                    .padding(.horizontal, 10)
                    .padding(.vertical, 5)
                    .background(.ultraThinMaterial)
                    .clipShape(Capsule())
                    .overlay(
                        Capsule().strokeBorder(Color.white.opacity(colorScheme == .dark ? 0.2 : 0.8), lineWidth: 0.8)
                    )
                    .shadow(color: Color.black.opacity(0.08), radius: 4, y: 2)

                    Spacer()

                    // Expand / Live Tracking Hint Button
                    HStack(spacing: 4) {
                        Image(systemName: "map.fill")
                            .font(.system(size: 9.5, weight: .bold))
                        Text(localization.isArabic ? "تتبع مباشر" : "Live Map")
                            .font(.app(11, .bold, isArabic: localization.isArabic))
                    }
                    .foregroundColor(AppColors.teal)
                    .padding(.horizontal, 9)
                    .padding(.vertical, 5)
                    .background(AppColors.cardBackground.opacity(0.92))
                    .clipShape(Capsule())
                    .overlay(
                        Capsule().strokeBorder(AppColors.teal.opacity(0.25), lineWidth: 0.8)
                    )
                    .shadow(color: Color.black.opacity(0.06), radius: 3, y: 1.5)
                }
                .padding(.horizontal, 12)
                .padding(.top, 10)

                Spacer()
            }
        }
        .frame(height: 120)
    }

    // MARK: - Refined Apple HIG Promo & Hero Card (When No Ticket is Active)
    var emptyQueueHeroCard: some View {
        Button(action: {
            UIImpactFeedbackGenerator(style: .medium).impactOccurred()
            navigateToServices()
        }) {
            VStack(alignment: .leading, spacing: 10) {
                // 1. Radar Live Tag
                HStack(spacing: 6) {
                    Circle()
                        .fill(AppColors.teal)
                        .frame(width: 6, height: 6)
                        .overlay(
                            Circle()
                                .stroke(AppColors.teal.opacity(0.4), lineWidth: 1.5)
                                .scaleEffect(1.6)
                        )
                    
                    Text(localization.isArabic ? "طوابير سريعة بالقرب منك • \(selectedLocation)" : "Fast queues near you • \(selectedLocation)")
                        .font(.app(11, .bold, isArabic: localization.isArabic))
                        .foregroundColor(AppColors.teal)
                }
                .padding(.horizontal, 9)
                .padding(.vertical, 4)
                .background(AppColors.teal.opacity(0.10))
                .clipShape(Capsule())

                // 2. Main Row: Title/Description & Radar Vector
                HStack(alignment: .center, spacing: 12) {
                    VStack(alignment: .leading, spacing: 4) {
                        Text(localization.isArabic ? "احجز دورك قبل ما توصل" : "Reserve your spot ahead")
                            .font(.app(16, .bold, isArabic: localization.isArabic))
                            .foregroundColor(AppColors.textPrimary)
                            .lineLimit(1)

                        Text(localization.isArabic ? "انضم لطابورك عن بُعد، وتابع دورك في الطريق بدون انتظار على الكراسي" : "Join remotely & track your turn on the go without waiting in lines")
                            .font(.app(11.5, .regular, isArabic: localization.isArabic))
                            .foregroundColor(AppColors.textSecondary)
                            .lineLimit(2)
                            .lineSpacing(2)

                        // Clean CTA Button
                        HStack(spacing: 5) {
                            Text(localization.isArabic ? "استكشف الطوابير" : "Explore Queues")
                                .font(.app(12, .bold, isArabic: localization.isArabic))
                            Image(systemName: localization.isArabic ? "chevron.left" : "chevron.right")
                                .font(.system(size: 9.5, weight: .bold))
                        }
                        .foregroundColor(.white)
                        .padding(.horizontal, 14)
                        .padding(.vertical, 7)
                        .background(
                            LinearGradient(
                                colors: [AppColors.teal, AppColors.deepTeal],
                                startPoint: .leading,
                                endPoint: .trailing
                            )
                        )
                        .clipShape(Capsule())
                        .shadow(color: AppColors.teal.opacity(0.3), radius: 5, y: 2)
                        .padding(.top, 4)
                    }

                    Spacer(minLength: 4)

                    // 3. Crisp Vector Radar Visual
                    radarVectorIllustration
                        .frame(width: 78, height: 78)
                }

                // 4. Integrated Quick Utility Shortcuts Strip
                Divider().opacity(0.15)
                    .padding(.top, 2)

                HStack(spacing: 8) {
                    // Shortcut 1: Scan QR
                    Button(action: {
                        UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        showQRScanner = true
                    }) {
                        HStack(spacing: 4) {
                            Image(systemName: "qrcode.viewfinder")
                                .font(.system(size: 11, weight: .semibold))
                            Text(localization.isArabic ? "مسح QR الشباك" : "Scan QR")
                                .font(.app(10.5, .bold, isArabic: localization.isArabic))
                        }
                        .foregroundColor(AppColors.textPrimary)
                        .padding(.horizontal, 8)
                        .padding(.vertical, 6)
                        .frame(maxWidth: .infinity)
                        .background(AppColors.screenBackground)
                        .clipShape(RoundedRectangle(cornerRadius: 8, style: .continuous))
                        .overlay(
                            RoundedRectangle(cornerRadius: 8, style: .continuous)
                                .strokeBorder(AppColors.cardBorder, lineWidth: 0.8)
                        )
                    }
                    .buttonStyle(.plain)

                    // Shortcut 2: Fast wait time shortcut
                    Button(action: {
                        UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        if let fastest = fastQueues.first {
                            selectedPlaceForDetails = fastest
                        }
                    }) {
                        HStack(spacing: 4) {
                            Image(systemName: "bolt.fill")
                                .font(.system(size: 10, weight: .bold))
                                .foregroundColor(AppColors.amber)
                            Text(localization.isArabic ? "أقل انتظار: 3 د" : "Min wait: 3m")
                                .font(.app(10.5, .bold, isArabic: localization.isArabic))
                        }
                        .foregroundColor(AppColors.textPrimary)
                        .padding(.horizontal, 8)
                        .padding(.vertical, 6)
                        .frame(maxWidth: .infinity)
                        .background(AppColors.screenBackground)
                        .clipShape(RoundedRectangle(cornerRadius: 8, style: .continuous))
                        .overlay(
                            RoundedRectangle(cornerRadius: 8, style: .continuous)
                                .strokeBorder(AppColors.cardBorder, lineWidth: 0.8)
                        )
                    }
                    .buttonStyle(.plain)

                    // Shortcut 3: Favorites / Map
                    Button(action: {
                        UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        showLocationPickerSheet = true
                    }) {
                        HStack(spacing: 4) {
                            Image(systemName: "map.fill")
                                .font(.system(size: 10, weight: .semibold))
                                .foregroundColor(AppColors.teal)
                            Text(localization.isArabic ? "خريطة الطوابير" : "Map Radar")
                                .font(.app(10.5, .bold, isArabic: localization.isArabic))
                        }
                        .foregroundColor(AppColors.textPrimary)
                        .padding(.horizontal, 8)
                        .padding(.vertical, 6)
                        .frame(maxWidth: .infinity)
                        .background(AppColors.screenBackground)
                        .clipShape(RoundedRectangle(cornerRadius: 8, style: .continuous))
                        .overlay(
                            RoundedRectangle(cornerRadius: 8, style: .continuous)
                                .strokeBorder(AppColors.cardBorder, lineWidth: 0.8)
                        )
                    }
                    .buttonStyle(.plain)
                }
            }
            .padding(14)
            .background(AppColors.cardBackground)
            .clipShape(RoundedRectangle(cornerRadius: 20, style: .continuous))
            .overlay(
                RoundedRectangle(cornerRadius: 20, style: .continuous)
                    .strokeBorder(AppColors.teal.opacity(0.20), lineWidth: 1)
            )
            .shadow(color: Color.black.opacity(0.04), radius: 8, y: 3)
        }
        .buttonStyle(ScaleButtonStyle(scale: 0.98, pressedOpacity: 0.96))
    }

    // Vector Radar Graphic (Clean Apple SVG Style)
    var radarVectorIllustration: some View {
        ZStack {
            // Outer dashed orbit
            Circle()
                .strokeBorder(AppColors.teal.opacity(0.22), style: StrokeStyle(lineWidth: 1.2, dash: [4, 4]))
                .frame(width: 74, height: 74)

            // Mid circle
            Circle()
                .fill(AppColors.teal.opacity(0.05))
                .frame(width: 52, height: 52)
                .overlay(Circle().stroke(AppColors.teal.opacity(0.25), lineWidth: 1))

            // Inner core
            Circle()
                .fill(AppColors.teal.opacity(0.12))
                .frame(width: 28, height: 28)
                .overlay(Circle().stroke(AppColors.teal, lineWidth: 1.5))

            // Center User Pin
            Circle()
                .fill(AppColors.ink)
                .frame(width: 10, height: 10)
                .overlay(Circle().fill(Color.white).frame(width: 4, height: 4))

            // Nearby Place 1 (Teal Clinic Pin)
            ZStack {
                Circle()
                    .fill(AppColors.teal)
                    .frame(width: 16, height: 16)
                    .shadow(color: AppColors.teal.opacity(0.3), radius: 2)
                Image(systemName: "cross.fill")
                    .font(.system(size: 7, weight: .bold))
                    .foregroundColor(.white)
            }
            .offset(x: -22, y: -16)

            // Nearby Place 2 (Amber Salon Pin)
            ZStack {
                Circle()
                    .fill(AppColors.amber)
                    .frame(width: 14, height: 14)
                    .shadow(color: AppColors.amber.opacity(0.3), radius: 2)
                Circle()
                    .fill(Color.white)
                    .frame(width: 4, height: 4)
            }
            .offset(x: 22, y: 18)
        }
    }

}
