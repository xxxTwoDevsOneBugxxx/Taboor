import Foundation

struct FavoritePlacesStore {
    private let userDefaults: UserDefaults

    init(userDefaults: UserDefaults) {
        self.userDefaults = userDefaults
    }

    func load(for userID: String?) -> Set<String> {
        guard let userID, !userID.isEmpty else { return [] }
        return Set(userDefaults.stringArray(forKey: Self.key(for: userID)) ?? [])
    }

    func save(_ placeIDs: Set<String>, for userID: String?) {
        guard let userID, !userID.isEmpty else { return }
        userDefaults.set(Array(placeIDs).sorted(), forKey: Self.key(for: userID))
    }

    static func key(for userID: String) -> String {
        "taboor_favorite_places.\(userID)"
    }
}
