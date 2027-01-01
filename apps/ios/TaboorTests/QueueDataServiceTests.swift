import XCTest
import SwiftUI
@testable import Taboor

@MainActor
final class QueueDataServiceTests: XCTestCase {
    func testEmptyResponsesClearPreviouslyLoadedCollections() async {
        let places = StubPlacesRepository()
        let queue = StubQueueRepository()
        let alerts = StubAlertsRepository()
        let service = QueueDataService(
            placesRepository: places,
            queueRepository: queue,
            alertsRepository: alerts,
            seedInitialState: false,
            startInitialRefresh: false
        )
        service.places = [makePlace("old-place")]
        service.activeTickets = [UserTicket(id: "old-ticket")]
        service.alerts = [makeAlert("old-alert")]
        service.history = [makeHistory("old-history")]

        await service.refreshAll()

        XCTAssertTrue(service.places.isEmpty)
        XCTAssertTrue(service.activeTickets.isEmpty)
        XCTAssertTrue(service.alerts.isEmpty)
        XCTAssertTrue(service.history.isEmpty)
    }

    func testOneEndpointFailureDoesNotBlockOtherCollections() async {
        let places = StubPlacesRepository()
        places.shouldFail = true
        let queue = StubQueueRepository()
        queue.tickets = [UserTicket(id: "fresh-ticket")]
        queue.history = [makeHistory("fresh-history")]
        let alerts = StubAlertsRepository()
        alerts.alerts = [makeAlert("fresh-alert")]
        let service = QueueDataService(
            placesRepository: places,
            queueRepository: queue,
            alertsRepository: alerts,
            seedInitialState: false,
            startInitialRefresh: false
        )
        service.places = [makePlace("preserved-place")]

        await service.refreshAll()

        XCTAssertEqual(service.places.map(\.id), ["preserved-place"])
        XCTAssertEqual(service.activeTickets.map(\.id), ["fresh-ticket"])
        XCTAssertEqual(service.alerts.map(\.id), ["fresh-alert"])
        XCTAssertEqual(service.history.map(\.id), ["fresh-history"])
    }

    func testFavoritesAreIsolatedAndPersistedPerAccount() {
        let suiteName = "QueueDataServiceTests.\(UUID().uuidString)"
        let defaults = UserDefaults(suiteName: suiteName)!
        defer { defaults.removePersistentDomain(forName: suiteName) }
        let service = QueueDataService(
            placesRepository: StubPlacesRepository(),
            queueRepository: StubQueueRepository(),
            alertsRepository: StubAlertsRepository(),
            userDefaults: defaults,
            seedInitialState: false,
            startInitialRefresh: false
        )

        service.activateFavoriteAccount(userID: "account-a")
        service.toggleFavorite(placeId: "place-a")
        service.activateFavoriteAccount(userID: "account-b")
        XCTAssertFalse(service.isFavorite(placeId: "place-a"))
        service.toggleFavorite(placeId: "place-b")
        service.activateFavoriteAccount(userID: "account-a")
        XCTAssertTrue(service.isFavorite(placeId: "place-a"))
        XCTAssertFalse(service.isFavorite(placeId: "place-b"))
        service.activateFavoriteAccount(userID: "account-b")
        XCTAssertTrue(service.isFavorite(placeId: "place-b"))
    }

    private func makePlace(_ id: String) -> ServicePlace {
        ServicePlace(
            id: id,
            name: id,
            nameAr: id,
            iconName: "building.2",
            color: .blue,
            category: .clinics,
            about: "",
            aboutAr: "",
            workingHours: "",
            workingHoursAr: "",
            branches: []
        )
    }

    private func makeAlert(_ id: String) -> AppAlertItem {
        AppAlertItem(
            id: id,
            type: .join,
            titleAr: "",
            titleEn: "",
            descAr: "",
            descEn: "",
            timeAgoAr: "",
            timeAgoEn: ""
        )
    }

    private func makeHistory(_ id: String) -> TicketHistoryItem {
        TicketHistoryItem(
            id: id,
            ticketNumber: "A-1",
            serviceName: "Service",
            serviceNameAr: "خدمة",
            branchLabel: "Branch",
            branchLabelAr: "فرع",
            dateString: "Today"
        )
    }
}

private final class StubPlacesRepository: PlacesRepositoryProtocol {
    var places: [ServicePlace] = []
    var shouldFail = false

    func getPlaces() async throws -> [ServicePlace] {
        if shouldFail { throw StubError.expected }
        return places
    }

    func getPlace(id: String) async throws -> ServicePlace? { places.first { $0.id == id } }
    func toggleFavorite(placeId: String) async throws {}
}

private final class StubQueueRepository: QueueRepositoryProtocol {
    var tickets: [UserTicket] = []
    var history: [TicketHistoryItem] = []

    func getActiveTickets() async throws -> [UserTicket] { tickets }
    func joinQueue(placeId: String, branchId: String, counterId: String?) async throws -> UserTicket { UserTicket() }
    func bookAppointment(placeId: String, branchId: String, date: String, timeSlot: String, doctorName: String?) async throws -> UserTicket { UserTicket() }
    func delayTicket(id: String, minutes: Int) async throws {}
    func cancelTicket(id: String) async throws {}
    func getHistory() async throws -> [TicketHistoryItem] { history }
}

private final class StubAlertsRepository: AlertsRepositoryProtocol {
    var alerts: [AppAlertItem] = []

    func getAlerts() async throws -> [AppAlertItem] { alerts }
    func markAsRead(alertId: String) async throws {}
    func markAllAsRead() async throws {}
}

private enum StubError: Error { case expected }
