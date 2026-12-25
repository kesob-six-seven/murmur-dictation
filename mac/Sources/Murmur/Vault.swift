import CryptoKit
import Foundation
import MurmurCore
import Security

/// The profile is encrypted with AES-GCM. The random key lives in the login keychain.
struct Vault {
    let url: URL
    static var local: Vault {
        let dir = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
            .appendingPathComponent("Murmur")
        return Vault(url: dir.appendingPathComponent("profile.dat"))
    }

    private func key(create: Bool) throws -> SymmetricKey {
        var query: [String: Any] = [kSecClass as String: kSecClassGenericPassword,
                                    kSecAttrService as String: "com.kesob.murmur",
                                    kSecAttrAccount as String: "profile-key"]
        var result: AnyObject?
        query[kSecReturnData as String] = true
        let status = SecItemCopyMatching(query as CFDictionary, &result)
        if status == errSecSuccess, let data = result as? Data { return SymmetricKey(data: data) }
        // Never replace a key that exists but could not be read.
        guard status == errSecItemNotFound, create else { throw UserError("Could not read the Murmur keychain item.") }
        let key = SymmetricKey(size: .bits256)
        query[kSecReturnData as String] = nil
        query[kSecValueData as String] = key.withUnsafeBytes { Data($0) }
        guard SecItemAdd(query as CFDictionary, nil) == errSecSuccess else {
            throw UserError("Could not save to the keychain.")
        }
        return key
    }

    func load() throws -> Profile {
        guard FileManager.default.fileExists(atPath: url.path) else { return Profile() }
        let box = try AES.GCM.SealedBox(combined: Data(contentsOf: url))
        var profile = try JSONDecoder().decode(Profile.self, from: AES.GCM.open(box, using: key(create: false)))
        profile.prune(Date())
        return profile
    }

    func save(_ profile: Profile) throws {
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        let sealed = try AES.GCM.seal(JSONEncoder().encode(profile), using: key(create: true))
        try sealed.combined!.write(to: url, options: .atomic)
    }
}
