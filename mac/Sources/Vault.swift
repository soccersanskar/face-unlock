import CryptoKit
import Foundation
import OpenDirectory
import Security
import ServiceManagement

enum Store {
    static let folder: URL = {
        let u = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent("Face Unlock")
        try? FileManager.default.createDirectory(at: u, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        return u
    }()
}

/// Keeps the Mac password and the learned faces. Both are encrypted with a key that this Mac's Secure Enclave
/// never lets out, and the encrypted password sits in the keychain, where other apps have to ask before reading it.
final class Vault {
    /// The edition with only the notch has its own, so it never has to open the one with the password.
    static let shared = Edition.face ? Vault() : Vault(service: "FaceNotch", folder: Store.folder.appendingPathComponent("notch"))
    private struct Secrets: Codable { var password: Data?; var faceKey: Data; var locks: Data? = nil }
    private struct Box: Codable { var enclave: Bool; var key: Data; var partner: Data; var sealed: Data }

    enum Problem: LocalizedError {
        case keychain(OSStatus), damaged, asks
        var errorDescription: String? {
            switch self {
            case .keychain(let s): return (SecCopyErrorMessageString(s, nil) as String?) ?? "Keychain error \(s)"
            case .damaged: return "The saved data can't be read on this Mac. Set it up again."
            case .asks: return "macOS wants to ask first."
            }
        }
    }

    private let service: String, facesFile: URL
    /// Still encrypted. Read once when the app starts, so a question from the keychain can't come up at the lock screen.
    private var box: Box? { didSet { known = nil } }
    /// Whether there is a password. Finding out takes the Secure Enclave a moment, and the notch wants to know each time it opens.
    private var known: Bool?
    private(set) var faces: [Templates] = []
    private(set) var trouble: String?
    private let lock = NSLock()

    init(service: String = "Face Unlock", folder: URL = Store.folder) {
        self.service = service
        facesFile = folder.appendingPathComponent("faces.dat")
        try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
    }

    var hasPassword: Bool {
        if let known { return known }
        let k = (try? open())??.password != nil
        known = k
        return k
    }

    /// macOS ties what's in the keychain to one exact copy of an app that isn't signed through Apple. So after every update
    /// it asks for the Mac password before the new copy may read it. That question can't be avoided, only explained.
    /// - Parameter explain: Called before macOS asks. False starts over without the saved data.
    func load(explain: () -> Bool = { false }) {
        do {
            do { box = try read() } catch Problem.asks {
                guard explain() else { Log.add("Started over instead of asking"); deleteAll(); return }
                box = try read(asking: true)
                own()
            }
            if box != nil, let s = try open(), let data = try? Data(contentsOf: facesFile) {
                faces = try JSONDecoder().decode([Templates].self, from: AES.GCM.open(.init(combined: data), using: SymmetricKey(data: s.faceKey)))
            }
            trouble = nil
        } catch {
            trouble = error.localizedDescription
            Log.add("Saved data didn't open: \(error.localizedDescription)")
        }
    }

    func setPassword(_ p: String) throws {
        var s = try open() ?? Secrets(password: nil, faceKey: SymmetricKey(size: .bits256).withUnsafeBytes { Data($0) })
        s.password = Data(p.utf8)
        try save(s)
    }

    /// Calls the body with the password and wipes that copy afterwards.
    func withPassword<T>(_ body: (Data) throws -> T) throws -> T? {
        guard let s = try open(), var p = s.password else { return nil }
        defer { p.resetBytes(in: 0..<p.count) }
        return try body(p)
    }

    /// Which apps are locked. It lies with the password, so no other app can change it unseen.
    var locks: Data? {
        guard let s = try? open() else { return nil }
        return s.locks
    }
    func setLocks(_ d: Data) throws {
        guard var s = try open() else { throw Problem.damaged }
        s.locks = d
        try save(s)
    }

    func setFaces(_ list: [Templates]) throws {
        var s = try open()
        if s == nil {
            s = Secrets(password: nil, faceKey: SymmetricKey(size: .bits256).withUnsafeBytes { Data($0) })
            try save(s!)
        }
        let data = try AES.GCM.seal(JSONEncoder().encode(list), using: SymmetricKey(data: s!.faceKey)).combined!
        try data.write(to: facesFile, options: .atomic)
        faces = list
    }

    /// For other private things, with the key of the faces.
    func seal(_ d: Data) throws -> Data? { try open().map { try AES.GCM.seal(d, using: SymmetricKey(data: $0.faceKey)).combined! } }
    func unseal(_ d: Data) throws -> Data? { try open().map { try AES.GCM.open(.init(combined: d), using: SymmetricKey(data: $0.faceKey)) } }

    func deleteAll() {
        SecItemDelete(query as CFDictionary)
        try? FileManager.default.removeItem(at: facesFile)
        box = nil; faces = []; trouble = nil
    }

    /// Puts it into the keychain anew, as this copy's own, so macOS doesn't ask again before the next update.
    private func own() {
        guard let b = box, let raw = try? JSONEncoder().encode(b), SecItemDelete(query as CFDictionary) == errSecSuccess else { return }
        for _ in 0..<3 where add(raw) == errSecSuccess { return }
        Log.add("The saved data couldn't be put back")
    }

    // MARK: The encryption

    private func open() throws -> Secrets? {
        lock.lock(); defer { lock.unlock() }
        guard let b = box else { return nil }
        do {
            let partner = try P256.KeyAgreement.PublicKey(x963Representation: b.partner), shared: SharedSecret
            if b.enclave { shared = try SecureEnclave.P256.KeyAgreement.PrivateKey(dataRepresentation: b.key).sharedSecretFromKeyAgreement(with: partner) }
            else { shared = try P256.KeyAgreement.PrivateKey(rawRepresentation: b.key).sharedSecretFromKeyAgreement(with: partner) }
            return try JSONDecoder().decode(Secrets.self, from: AES.GCM.open(.init(combined: b.sealed), using: Self.key(shared)))
        } catch { throw Problem.damaged }
    }

    private static func key(_ s: SharedSecret) -> SymmetricKey {
        s.hkdfDerivedSymmetricKey(using: SHA256.self, salt: Data(), sharedInfo: Data("Face Unlock vault 1".utf8), outputByteCount: 32)
    }

    private func save(_ s: Secrets) throws {
        let once = P256.KeyAgreement.PrivateKey(), partner = once.publicKey, new: Box
        let data = try JSONEncoder().encode(s)
        if SecureEnclave.isAvailable {
            var e: Unmanaged<CFError>?
            // It has to work while the screen is locked, so the key can't be tied to an unlocked screen.
            guard let access = SecAccessControlCreateWithFlags(nil, kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly, .privateKeyUsage, &e) else { throw Problem.damaged }
            let mine = try SecureEnclave.P256.KeyAgreement.PrivateKey(accessControl: access)
            let k = Self.key(try once.sharedSecretFromKeyAgreement(with: mine.publicKey))
            new = Box(enclave: true, key: mine.dataRepresentation, partner: partner.x963Representation, sealed: try AES.GCM.seal(data, using: k).combined!)
        } else {
            // Macs from before 2018 have no Secure Enclave. The keychain still protects it there.
            let mine = P256.KeyAgreement.PrivateKey(), k = Self.key(try once.sharedSecretFromKeyAgreement(with: mine.publicKey))
            new = Box(enclave: false, key: mine.rawRepresentation, partner: partner.x963Representation, sealed: try AES.GCM.seal(data, using: k).combined!)
        }
        let raw = try JSONEncoder().encode(new)
        // One that couldn't be opened makes way without another question.
        lock.lock(); let first = box == nil; lock.unlock()
        if first { SecItemDelete(query as CFDictionary) }
        var status = SecItemUpdate(query as CFDictionary, [kSecValueData as String: raw] as CFDictionary)
        if status == errSecItemNotFound {
            status = add(raw)
        }
        guard status == errSecSuccess else { throw Problem.keychain(status) }
        lock.lock(); box = new; lock.unlock()
    }

    private var query: [String: Any] {
        [kSecClass as String: kSecClassGenericPassword, kSecAttrService as String: service, kSecAttrAccount as String: NSUserName()]
    }

    private func add(_ raw: Data) -> OSStatus {
        var q = query
        q[kSecValueData as String] = raw
        q[kSecAttrLabel as String] = service
        return SecItemAdd(q as CFDictionary, nil)
    }

    private func read(asking: Bool = false) throws -> Box? {
        var q = query, item: CFTypeRef?
        q[kSecReturnData as String] = true
        SecKeychainSetUserInteractionAllowed(asking)
        defer { SecKeychainSetUserInteractionAllowed(true) }
        let status = SecItemCopyMatching(q as CFDictionary, &item)
        if status == errSecItemNotFound { return nil }
        if !asking, status == errSecInteractionNotAllowed || status == errSecAuthFailed || status == errSecInteractionRequired { throw Problem.asks }
        guard status == errSecSuccess, let data = item as? Data else { throw Problem.keychain(status) }
        return try JSONDecoder().decode(Box.self, from: data)
    }

    /// Asks macOS whether this is the password of the account. Nothing leaves the Mac.
    static func isRight(_ password: String) -> Bool? {
        do {
            let node = try ODNode(session: ODSession.default(), type: ODNodeType(kODNodeTypeAuthentication))
            let me = try node.record(withRecordType: kODRecordTypeUsers, name: NSUserName(), attributes: nil)
            do { try me.verifyPassword(password); return true } catch { return false }
        } catch { return nil }
    }
}

enum Prefs {
    private static let d = UserDefaults.standard
    static func start() { d.register(defaults: ["face": true, "loud": 100, "closed": 0, "copies": true, "discord": true, "callSign": true, "haptics": true, "visitors": true, "tapeSound": true, "claudeAnswers": true, "doneSound": true, "updates": true,
                                                 "quickAsk": true, "pasteOnClick": true, "hideFull": true, "menuIcon": true, "openKeys": true, "copyKeys": true, "wordKeys": true, "tapeKeys": true, "colorKeys": true, "askKeys": true, "followApps": true])
        #if NOTCHONLY && !NOAI
        ai = startsWithAI(d.object(forKey: "ai") as? Bool, connected: claude || codex, away: claudeAway)
        #endif
    }
    /// Only in the edition with just the notch. Off, unless it was already in use in another edition.
    static var ai: Bool { get { d.bool(forKey: "ai") } set { d.set(newValue, forKey: "ai") } }
    static func startsWithAI(_ chosen: Bool?, connected: Bool, away: Bool) -> Bool { connected && !away || chosen == true }
    static var face: Bool { get { d.bool(forKey: "face") } set { d.set(newValue, forKey: "face") } }
    /// The camera chosen for face unlock and the mirror, by macOS' own id.
    static var camera: String? { get { d.string(forKey: "camera") } set { d.set(newValue, forKey: "camera") } }
    /// Which kind of FaceNotch was chosen at the very start.
    static var picked: Bool { get { d.bool(forKey: "picked") } set { d.set(newValue, forKey: "picked") } }
    static var careful: Bool { get { d.bool(forKey: "careful") } set { d.set(newValue, forKey: "careful") } }
    static var setUp: Bool { get { d.bool(forKey: "setUp") } set { d.set(newValue, forKey: "setUp") } }
    /// The first time, the app also opens at sign-in from then on. The switch for that is in its window.
    static func finish() { if !setUp { try? SMAppService.mainApp.register() }; setUp = true }
    static var visitors: Bool { get { d.bool(forKey: "visitors") } set { d.set(newValue, forKey: "visitors") } }
    static var tapeSound: Bool { get { d.bool(forKey: "tapeSound") } set { d.set(newValue, forKey: "tapeSound") } }
    static var copies: Bool { get { d.bool(forKey: "copies") } set { d.set(newValue, forKey: "copies") } }
    /// Its row in the controls, while it runs.
    static var callSign: Bool { get { d.bool(forKey: "callSign") } set { d.set(newValue, forKey: "callSign") } }
    static var discord: Bool { get { d.bool(forKey: "discord") } set { d.set(newValue, forKey: "discord") } }
    static var haptics: Bool { get { d.bool(forKey: "haptics") } set { d.set(newValue, forKey: "haptics") } }
    static var claude: Bool { get { d.bool(forKey: "claude") } set { d.set(newValue, forKey: "claude") } }
    static var claudeLimits: Bool { get { d.bool(forKey: "claudeLimits") } set { d.set(newValue, forKey: "claudeLimits") } }
    static var claudeAnswers: Bool { get { d.bool(forKey: "claudeAnswers") } set { d.set(newValue, forKey: "claudeAnswers") } }
    /// The edition without AI has disconnected Claude Code, which was connected before.
    static var claudeAway: Bool { get { d.bool(forKey: "claudeAway") } set { d.set(newValue, forKey: "claudeAway") } }
    static var codex: Bool { get { d.bool(forKey: "codex") } set { d.set(newValue, forKey: "codex") } }
    static var doneSound: Bool { get { d.bool(forKey: "doneSound") } set { d.set(newValue, forKey: "doneSound") } }
    static var updates: Bool { get { d.bool(forKey: "updates") } set { d.set(newValue, forKey: "updates") } }
    /// When a newer version last came up by itself in the edition without a notch.
    static var offered: Date { get { d.object(forKey: "offered") as? Date ?? .distantPast } set { d.set(newValue, forKey: "offered") } }
    /// How loud the sounds of the notch are, in percent.
    static var loud: Int { get { d.integer(forKey: "loud") } set { d.set(newValue, forKey: "loud") } }
    static var tone: Int { get { d.integer(forKey: "tone") } set { d.set(newValue, forKey: "tone") } }
    static var model: Int { get { d.integer(forKey: "model") } set { d.set(newValue, forKey: "model") } }
    /// Ask Claude in the search box.
    static var quickAsk: Bool { get { d.bool(forKey: "quickAsk") } set { d.set(newValue, forKey: "quickAsk") } }
    static var lyrics: Bool { get { d.bool(forKey: "lyrics") } set { d.set(newValue, forKey: "lyrics") } }
    static var macCalendar: Bool { get { d.bool(forKey: "macCalendar") } set { d.set(newValue, forKey: "macCalendar") } }
    static var pasteOnClick: Bool { get { d.bool(forKey: "pasteOnClick") } set { d.set(newValue, forKey: "pasteOnClick") } }
    /// Opens by a click instead of pointing.
    static var byClick: Bool { get { d.bool(forKey: "byClick") } set { d.set(newValue, forKey: "byClick") } }
    /// Which screen the notch is on: 0 the main one, 1 the second, 2 all of them, 3 the one with the pointer. Up to 1.5 there was only a switch for the last one.
    static var screen: Int { get { d.object(forKey: "screen") as? Int ?? (d.bool(forKey: "followPointer") ? 3 : 0) } set { d.set(newValue, forKey: "screen") } }
    /// Out of the way of films and games in full screen.
    static var hideFull: Bool { get { d.bool(forKey: "hideFull") } set { d.set(newValue, forKey: "hideFull") } }
    static var menuIcon: Bool { get { d.bool(forKey: "menuIcon") } set { d.set(newValue, forKey: "menuIcon") } }
    static var openKeys: Bool { get { d.bool(forKey: "openKeys") } set { d.set(newValue, forKey: "openKeys") } }
    static var copyKeys: Bool { get { d.bool(forKey: "copyKeys") } set { d.set(newValue, forKey: "copyKeys") } }
    static var wordKeys: Bool { get { d.bool(forKey: "wordKeys") } set { d.set(newValue, forKey: "wordKeys") } }
    static var tapeKeys: Bool { get { d.bool(forKey: "tapeKeys") } set { d.set(newValue, forKey: "tapeKeys") } }
    static var colorKeys: Bool { get { d.bool(forKey: "colorKeys") } set { d.set(newValue, forKey: "colorKeys") } }
    static var askKeys: Bool { get { d.bool(forKey: "askKeys") } set { d.set(newValue, forKey: "askKeys") } }
    static var pageKeys: Bool { get { d.bool(forKey: "pageKeys") } set { d.set(newValue, forKey: "pageKeys") } }
    static var micKeys: Bool { get { d.bool(forKey: "micKeys") } set { d.set(newValue, forKey: "micKeys") } }
    /// The version that ran last, and the one that was there before the last update.
    static var known: String? { get { d.string(forKey: "known") } set { d.set(newValue, forKey: "known") } }
    static var since: String { get { d.string(forKey: "since") ?? "1.5" } set { d.set(newValue, forKey: "since") } }
    /// The last edition of the page of permissions that was seen, and where it was when the app had to start again for one of them.
    static var permits: Int { get { d.integer(forKey: "permits") } set { d.set(newValue, forKey: "permits") } }
    static var permitPlace: String? { get { d.string(forKey: "permitPlace") } set { d.set(newValue, forKey: "permitPlace") } }
    static var permitAt: Date { get { d.object(forKey: "permitAt") as? Date ?? .distantPast } set { d.set(newValue, forKey: "permitAt") } }
    /// macOS was asked for these before. It doesn't say so itself.
    static var askedTyping: Bool { get { d.bool(forKey: "askedTyping") } set { d.set(newValue, forKey: "askedTyping") } }
    static var askedScreen: Bool { get { d.bool(forKey: "askedScreen") } set { d.set(newValue, forKey: "askedScreen") } }
    static var toured: Bool { get { d.bool(forKey: "toured") } set { d.set(newValue, forKey: "toured") } }
    /// How a picked color is copied: HEX, RGB or HSL.
    static var colorAs: Int { get { d.integer(forKey: "colorAs") } set { d.set(newValue, forKey: "colorAs") } }
    static var fails: Int { get { d.integer(forKey: "fails") } set { d.set(newValue, forKey: "fails") } }
}
