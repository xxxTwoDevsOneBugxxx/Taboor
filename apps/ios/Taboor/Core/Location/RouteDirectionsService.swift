import Foundation
import CoreLocation
import MapKit

// MARK: - Calculated Driving Route Info (Real Turn-by-Turn Apple Maps Data)

public struct CalculatedRouteInfo: Equatable {
    public let coordinates: [CLLocationCoordinate2D]
    public let distanceMeters: CLLocationDistance
    public let travelTimeSeconds: TimeInterval
    public let primaryInstruction: String?
    public let stepDistanceMeters: CLLocationDistance?

    public init(
        coordinates: [CLLocationCoordinate2D],
        distanceMeters: CLLocationDistance,
        travelTimeSeconds: TimeInterval,
        primaryInstruction: String? = nil,
        stepDistanceMeters: CLLocationDistance? = nil
    ) {
        self.coordinates = coordinates
        self.distanceMeters = distanceMeters
        self.travelTimeSeconds = travelTimeSeconds
        self.primaryInstruction = primaryInstruction
        self.stepDistanceMeters = stepDistanceMeters
    }

    public func formattedDistance(isArabic: Bool) -> String {
        if distanceMeters < 1000 {
            let rounded = Int(distanceMeters / 50.0) * 50
            return isArabic ? "\(max(50, rounded)) متر" : "\(max(50, rounded))m"
        } else {
            let km = distanceMeters / 1000.0
            let formatted = String(format: "%.1f", km)
            return isArabic ? "\(formatted) كم" : "\(formatted) km"
        }
    }

    public func formattedDuration(isArabic: Bool) -> String {
        let minutes = max(1, Int(ceil(travelTimeSeconds / 60.0)))
        return UserLocationService.shared.formattedDriveTime(minutes: minutes, isArabic: isArabic)
    }

    public static func == (lhs: CalculatedRouteInfo, rhs: CalculatedRouteInfo) -> Bool {
        lhs.distanceMeters == rhs.distanceMeters &&
        lhs.travelTimeSeconds == rhs.travelTimeSeconds &&
        lhs.coordinates.count == rhs.coordinates.count
    }
}

// MARK: - Route Directions Service (Apple MKDirections Integration)

public actor RouteDirectionsService {
    public static let shared = RouteDirectionsService()

    private struct CacheEntry {
        let route: CalculatedRouteInfo
        let timestamp: Date
        var lastAccessed: Date
    }

    private var cache: [String: CacheEntry] = [:]
    private var inFlight: [String: Task<CalculatedRouteInfo?, Never>] = [:]
    private let cacheTtl: TimeInterval = 120.0 // Cache valid for 2 minutes
    private let maximumCacheEntries = 64
    private let routeCalculator: ((CLLocationCoordinate2D, CLLocationCoordinate2D) async -> CalculatedRouteInfo?)?

    init(routeCalculator: ((CLLocationCoordinate2D, CLLocationCoordinate2D) async -> CalculatedRouteInfo?)? = nil) {
        self.routeCalculator = routeCalculator
    }

    /// Calculates real driving directions along streets & bridges using Apple Maps
    public func fetchRoute(
        from start: CLLocationCoordinate2D,
        to destination: CLLocationCoordinate2D
    ) async -> CalculatedRouteInfo? {
        guard !Task.isCancelled else { return nil }
        let key = "\(String(format: "%.4f", start.latitude)),\(String(format: "%.4f", start.longitude))->\(String(format: "%.4f", destination.latitude)),\(String(format: "%.4f", destination.longitude))"

        let now = Date()
        cache = cache.filter { now.timeIntervalSince($0.value.timestamp) < cacheTtl }

        if var cached = cache[key] {
            cached.lastAccessed = now
            cache[key] = cached
            return cached.route
        }

        if let task = inFlight[key] {
            let route = await task.value
            return Task.isCancelled ? nil : route
        }

        let task = Task {
            if let routeCalculator = self.routeCalculator {
                return await routeCalculator(start, destination)
            }
            return await self.calculateAndCacheRoute(from: start, to: destination, key: key)
        }
        inFlight[key] = task
        let route = await task.value
        inFlight[key] = nil
        return Task.isCancelled ? nil : route
    }

    private func calculateAndCacheRoute(
        from start: CLLocationCoordinate2D,
        to destination: CLLocationCoordinate2D,
        key: String
    ) async -> CalculatedRouteInfo? {
        let request = MKDirections.Request()
        request.source = MKMapItem(
            location: CLLocation(latitude: start.latitude, longitude: start.longitude),
            address: nil
        )
        request.destination = MKMapItem(
            location: CLLocation(latitude: destination.latitude, longitude: destination.longitude),
            address: nil
        )
        request.transportType = .automobile

        let directions = MKDirections(request: request)
        do {
            let response = try await directions.calculate()
            if let mkRoute = response.routes.first {
                var coords = [CLLocationCoordinate2D](repeating: kCLLocationCoordinate2DInvalid, count: mkRoute.polyline.pointCount)
                mkRoute.polyline.getCoordinates(&coords, range: NSRange(location: 0, length: mkRoute.polyline.pointCount))

                var firstInstruction: String? = nil
                var firstStepDist: CLLocationDistance? = nil
                for step in mkRoute.steps {
                    let text = step.instructions.trimmingCharacters(in: .whitespacesAndNewlines)
                    if !text.isEmpty {
                        firstInstruction = text
                        firstStepDist = step.distance
                        break
                    }
                }

                let info = CalculatedRouteInfo(
                    coordinates: coords,
                    distanceMeters: mkRoute.distance,
                    travelTimeSeconds: mkRoute.expectedTravelTime,
                    primaryInstruction: firstInstruction,
                    stepDistanceMeters: firstStepDist
                )

                store(info, for: key)
                return info
            }
        } catch {
            if Task.isCancelled { return nil }
            print("[RouteDirectionsService] MKDirections error: \(error.localizedDescription)")
        }

        // Fallback: If network/Apple Maps fails, return a smooth fallback route
        let fallback = fallbackRoute(from: start, to: destination)
        store(fallback, for: key)
        return fallback
    }

    private func store(_ route: CalculatedRouteInfo, for key: String) {
        let now = Date()
        if cache[key] == nil, cache.count >= maximumCacheEntries,
           let oldestKey = cache.min(by: { $0.value.lastAccessed < $1.value.lastAccessed })?.key {
            cache[oldestKey] = nil
        }
        cache[key] = CacheEntry(route: route, timestamp: now, lastAccessed: now)
    }

    private func fallbackRoute(
        from start: CLLocationCoordinate2D,
        to destination: CLLocationCoordinate2D
    ) -> CalculatedRouteInfo {
        let userLoc = CLLocation(latitude: start.latitude, longitude: start.longitude)
        let destLoc = CLLocation(latitude: destination.latitude, longitude: destination.longitude)
        let straightMeters = userLoc.distance(from: destLoc)
        // Realistic city driving factor: ~1.35x road distance vs straight line
        let estimatedRoadMeters = straightMeters * 1.35
        let km = estimatedRoadMeters / 1000.0
        let seconds = (km * 2.5 + 2.0) * 60.0

        return CalculatedRouteInfo(
            coordinates: [start, destination],
            distanceMeters: estimatedRoadMeters,
            travelTimeSeconds: seconds,
            primaryInstruction: nil,
            stepDistanceMeters: nil
        )
    }
}
