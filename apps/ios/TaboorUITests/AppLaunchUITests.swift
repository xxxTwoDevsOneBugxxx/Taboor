import XCTest

final class AppLaunchUITests: XCTestCase {
    func testAppLaunchesIntoAnAccessibleWindow() {
        let app = XCUIApplication()
        app.launch()
        XCTAssertTrue(app.windows.firstMatch.waitForExistence(timeout: 10))
    }
}
