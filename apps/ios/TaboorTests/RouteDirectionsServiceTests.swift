import XCTest
import CoreLocation
@testable import Taboor

final class RouteDirectionsServiceTests: XCTestCase {
    func testCancelledRouteRequestDoesNotReturnAStaleRoute() async {
        let service = RouteDirectionsService { _, _ in
            try? await Task.sleep(for: .milliseconds(150))
            return CalculatedRouteInfo(
                coordinates: [CLLocationCoordinate2D(latitude: 30, longitude: 31)],
                distanceMeters: 100,
                travelTimeSeconds: 60
            )
        }
        let start = CLLocationCoordinate2D(latitude: 30.1, longitude: 31.1)
        let destination = CLLocationCoordinate2D(latitude: 30.2, longitude: 31.2)

        let request = Task { await service.fetchRoute(from: start, to: destination) }
        try? await Task.sleep(for: .milliseconds(20))
        request.cancel()

        let route = await request.value
        XCTAssertNil(route)
    }
}
