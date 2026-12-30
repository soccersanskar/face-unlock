// FaceNotch lock screen add-on (a Windows credential provider).
//
// It runs inside the Windows sign-in screen, so it does as little as possible: it starts
// FaceUnlock.exe --watch as soon as the PC locks, shows its messages, and hands Windows the saved
// password only after that program reports a match. Nobody has to pick or click anything. It never hides or changes the PIN and password options.
#ifndef UNICODE
#define UNICODE
#endif
#define WIN32_NO_STATUS
#include <windows.h>
#undef WIN32_NO_STATUS
#include <initguid.h>
#include <ntstatus.h>
#include <credentialprovider.h>
#include <propkey.h>
#include <dpapi.h>
#include <shlwapi.h>
#define SECURITY_WIN32
#include <security.h>
#include <ntsecapi.h>
#include <sddl.h>
#include <wtsapi32.h>
#include <stdio.h>
#include <atomic>
#include <mutex>
#include <new>
#include <string>
#include <vector>

// {7B0C6A52-3F0E-4C0B-9C55-6E2B5D0F8A41}
static const CLSID CLSID_FaceUnlock =
    {0x7b0c6a52, 0x3f0e, 0x4c0b, {0x9c, 0x55, 0x6e, 0x2b, 0x5d, 0x0f, 0x8a, 0x41}};

static const DWORD kMatchExitCode = 10;
static const ULONGLONG kMatchValidMs = 15000;
static const DWORD kMaxLoads = 5;
static const ULONGLONG kLiftFreshMs = 1500; // a lift this recent needn't be repeated at the match
static const ULONGLONG kSpaceAfterMs = 900; // not sooner, because it types a space into a password box
static const DWORD kClickFreshMs = 2000; // input this recent means a person chose something else
// The waits between asking the sign-in screen again after a match: quick at first, then slower.
static const DWORD kAskAgainMs[] = {200, 250, 250, 250, 250, 250, 700, 700, 700, 700};

// The "small logo" field type from Microsoft's shlguid.h, which mingw-w64 lacks.
static const GUID kLogoField = {0x2d837775, 0xf6cd, 0x464e, {0xa7, 0x45, 0x48, 0x2f, 0xd0, 0xb4, 0x74, 0x93}};

static HINSTANCE g_module;
static std::atomic<long> g_refs{0};

enum Field { F_ICON, F_TITLE, F_STATUS, F_AGAIN, F_COUNT };
struct FieldInfo { CREDENTIAL_PROVIDER_FIELD_TYPE type; const wchar_t* label; CREDENTIAL_PROVIDER_FIELD_STATE state; };
static const FieldInfo kFields[F_COUNT] = {
    {CPFT_TILE_IMAGE, L"FaceNotch", CPFS_DISPLAY_IN_BOTH},
    {CPFT_LARGE_TEXT, L"FaceNotch", CPFS_DISPLAY_IN_SELECTED_TILE},
    {CPFT_SMALL_TEXT, L"Status", CPFS_DISPLAY_IN_SELECTED_TILE},
    {CPFT_COMMAND_LINK, L"Scan again", CPFS_DISPLAY_IN_SELECTED_TILE},
};

template <class T> static void Release(T*& p) { if (p) { p->Release(); p = nullptr; } }

static std::wstring AppDir()
{
    wchar_t p[MAX_PATH] = {};
    DWORD n = GetModuleFileNameW(g_module, p, MAX_PATH);
    if (!n || n >= MAX_PATH) return L"";
    std::wstring s(p);
    return s.substr(0, s.find_last_of(L'\\'));
}

// A short diary of what happened on the lock screen, for finding out why a try failed. It never holds
// names, passwords or keys. The program writes to the same file (Store.Log).
static void Log(const std::wstring& text)
{
    const std::wstring path = AppDir() + L"\\data\\lock.log";
    HANDLE f = CreateFileW(path.c_str(), FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                           nullptr, OPEN_ALWAYS, 0, nullptr);
    if (f == INVALID_HANDLE_VALUE) return;
    SYSTEMTIME t;
    GetLocalTime(&t);
    wchar_t line[300];
    const int n = swprintf(line, 300, L"%02u-%02u %02u:%02u:%02u.%03u screen: %.200ls\r\n", t.wMonth, t.wDay, t.wHour, t.wMinute,
                           t.wSecond, t.wMilliseconds, text.c_str());
    char out[900];
    const int bytes = n > 0 ? WideCharToMultiByte(CP_UTF8, 0, line, n, out, sizeof out, nullptr, nullptr) : 0;
    DWORD done;
    if (bytes > 0) WriteFile(f, out, DWORD(bytes), &done, nullptr);
    CloseHandle(f);
}

static std::wstring DataFile(const std::wstring& sid, const wchar_t* ext) { return AppDir() + L"\\data\\" + sid + ext; }

// Crash guard. If the sign-in screen keeps loading this add-on without anyone getting in,
// something may be wrong with it, so it steps aside until the next PIN or password sign-in.
static const wchar_t kOwnKey[] = L"SOFTWARE\\FaceUnlock";
static DWORD ReadLoads()
{
    DWORD v = 0, cb = sizeof v;
    RegGetValueW(HKEY_LOCAL_MACHINE, kOwnKey, L"Loads", RRF_RT_REG_DWORD, nullptr, &v, &cb);
    return v;
}
static void WriteLoads(DWORD v)
{
    RegSetKeyValueW(HKEY_LOCAL_MACHINE, kOwnKey, L"Loads", REG_DWORD, &v, sizeof v);
}

static bool ReadPassword(const std::wstring& sid, std::vector<BYTE>& out)
{
    HANDLE f = CreateFileW(DataFile(sid, L".pw").c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, 0, nullptr);
    if (f == INVALID_HANDLE_VALUE) return false;
    BYTE enc[8192];
    DWORD n = 0;
    bool ok = ReadFile(f, enc, sizeof enc, &n, nullptr) && n > 0 && n < sizeof enc;
    CloseHandle(f);
    if (!ok) return false;
    DATA_BLOB in = {n, enc}, plain = {};
    if (!CryptUnprotectData(&in, nullptr, nullptr, nullptr, nullptr, CRYPTPROTECT_UI_FORBIDDEN, &plain)) return false;
    ok = plain.cbData > 0 && plain.cbData <= 1024 && plain.cbData % 2 == 0;
    if (ok) out.assign(plain.pbData, plain.pbData + plain.cbData);
    SecureZeroMemory(plain.pbData, plain.cbData);
    LocalFree(plain.pbData);
    return ok;
}

// Packs name and password the way Windows expects them: one block, with offsets for pointers.
static HRESULT Pack(CREDENTIAL_PROVIDER_USAGE_SCENARIO use, const std::wstring& domain, const std::wstring& user,
                    const std::vector<BYTE>& password, BYTE** out, DWORD* size)
{
    const size_t d = domain.size() * 2, u = user.size() * 2, p = password.size();
    if (d > 1024 || u > 1024 || p > 1024) return E_INVALIDARG;
    const DWORD total = DWORD(sizeof(KERB_INTERACTIVE_UNLOCK_LOGON) + d + u + p);
    BYTE* block = static_cast<BYTE*>(CoTaskMemAlloc(total));
    if (!block) return E_OUTOFMEMORY;
    ZeroMemory(block, total);
    auto* k = reinterpret_cast<KERB_INTERACTIVE_UNLOCK_LOGON*>(block);
    k->Logon.MessageType = use == CPUS_UNLOCK_WORKSTATION ? KerbWorkstationUnlockLogon : KerbInteractiveLogon;
    size_t at = sizeof(KERB_INTERACTIVE_UNLOCK_LOGON);
    auto put = [&](UNICODE_STRING& s, const void* data, size_t n) {
        memcpy(block + at, data, n);
        s.Length = s.MaximumLength = USHORT(n);
        s.Buffer = reinterpret_cast<PWSTR>(at);
        at += n;
    };
    put(k->Logon.LogonDomainName, domain.data(), d);
    put(k->Logon.UserName, user.data(), u);
    put(k->Logon.Password, password.data(), p);
    *out = block;
    *size = total;
    return S_OK;
}

// Remembers the face icon as this account's usual way to sign in, so that the sign-in screen opens on it.
// It's only a hint: every other way to sign in stays one click away.
static void PreferFace(const std::wstring& sid)
{
    wchar_t id[40] = {};
    StringFromGUID2(CLSID_FaceUnlock, id, 40);
    RegSetKeyValueW(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Authentication\\LogonUI\\UserTile",
                    sid.c_str(), REG_SZ, id, DWORD((wcslen(id) + 1) * sizeof(wchar_t)));
}

// Taps a key on whatever screen is in front, as a person would to lift the clock picture or wake the display.
// The clock can be on another desktop than the sign-in screen, so the thread moves there for a moment.
static void Tap(WORD key)
{
    const HDESK home = GetThreadDesktop(GetCurrentThreadId());
    const HDESK front = OpenInputDesktop(0, FALSE, GENERIC_ALL);
    wchar_t name[64] = L"unknown";
    DWORD n;
    if (front) GetUserObjectInformationW(front, UOI_NAME, name, sizeof name, &n);
    const bool moved = front && SetThreadDesktop(front);
    INPUT tap[2] = {};
    tap[0].type = tap[1].type = INPUT_KEYBOARD;
    tap[0].ki.wVk = tap[1].ki.wVk = key;
    tap[1].ki.dwFlags = KEYEVENTF_KEYUP;
    const UINT sent = SendInput(2, tap, sizeof(INPUT));
    if (moved) SetThreadDesktop(home);
    if (front) CloseDesktop(front);
    Log(std::wstring(L"lifting the clock on ") + name + (sent == 2 ? L", sent" : L", refused"));
}

static HRESULT NegotiatePackage(ULONG* id)
{
    HANDLE lsa;
    NTSTATUS st = LsaConnectUntrusted(&lsa);
    if (st < 0) return HRESULT_FROM_NT(st);
    char name[] = "Negotiate";
    LSA_STRING s = {USHORT(sizeof name - 1), USHORT(sizeof name), name};
    st = LsaLookupAuthenticationPackage(lsa, &s, id);
    LsaDeregisterLogonProcess(lsa);
    return st < 0 ? HRESULT_FROM_NT(st) : S_OK;
}

// Who this screen's own session belongs to: the person who locked it. Empty on a fresh sign-in screen,
// such as after starting the PC, signing out or "Switch user".
static std::wstring SessionUser()
{
    std::wstring sid;
    DWORD session = 0, cb = 0;
    HANDLE token = nullptr;
    if (!ProcessIdToSessionId(GetCurrentProcessId(), &session) || !WTSQueryUserToken(session, &token)) return sid;
    BYTE buf[sizeof(TOKEN_USER) + SECURITY_MAX_SID_SIZE];
    LPWSTR text = nullptr;
    if (GetTokenInformation(token, TokenUser, buf, sizeof buf, &cb)
        && ConvertSidToStringSidW(reinterpret_cast<TOKEN_USER*>(buf)->User.Sid, &text)) { sid = text; LocalFree(text); }
    CloseHandle(token);
    return sid;
}

// Whether somebody is signed in elsewhere on this PC, in a session that isn't this screen's.
static bool SignedInElsewhere()
{
    DWORD mine = 0, n = 0;
    ProcessIdToSessionId(GetCurrentProcessId(), &mine);
    PWTS_SESSION_INFOW list = nullptr;
    if (!WTSEnumerateSessionsW(WTS_CURRENT_SERVER_HANDLE, 0, 1, &list, &n)) return false;
    bool found = false;
    for (DWORD i = 0; i < n && !found; i++)
    {
        LPWSTR name = nullptr;
        DWORD cb = 0;
        if (list[i].SessionId != mine && WTSQuerySessionInformationW(WTS_CURRENT_SERVER_HANDLE, list[i].SessionId, WTSUserName, &name, &cb))
        {
            found = name && *name;
            WTSFreeMemory(name);
        }
    }
    WTSFreeMemory(list);
    return found;
}

static bool JustPressed()
{
    LASTINPUTINFO last = {sizeof last, 0};
    return GetLastInputInfo(&last) && GetTickCount() - last.dwTime < kClickFreshMs;
}

class Credential;
struct Owner { virtual void Matched() = 0; virtual void Picked(Credential* who) = 0; };

class Credential final : public ICredentialProviderCredential2
{
    std::atomic<long> _ref{1};
    const CREDENTIAL_PROVIDER_USAGE_SCENARIO _use;
    const std::wstring _sid, _domain, _user;
    std::mutex _lock; // guards everything below; never held while calling into Windows' sign-in screen
    Owner* _owner;
    ICredentialProviderCredentialEvents* _events = nullptr;
    std::wstring _status = L"Look at the camera";
    HANDLE _job = nullptr, _nudge = nullptr; // _nudge is the write end of the program's input
    unsigned _scan = 0;
    ULONGLONG _matchedAt = 0, _liftedAt = 0; // _liftedAt is when this scan lifted the clock picture early
    bool _off = false, _auto = false, _running = false;
    bool _shared = false; // the screen offers more than one account
    bool _hold = false;   // don't watch until it's picked by hand

    ~Credential() { StopScan(); ::Release(_events); --g_refs; }

    void Say(const std::wstring& text, unsigned scan)
    {
        ICredentialProviderCredentialEvents* e;
        {
            std::lock_guard<std::mutex> g(_lock);
            if (scan && scan != _scan) return;
            _status = text;
            e = _events;
            if (e) e->AddRef();
        }
        if (e) { e->SetFieldString(this, F_STATUS, text.c_str()); e->Release(); }
    }

    void StopScan()
    {
        std::lock_guard<std::mutex> g(_lock);
        ++_scan;
        _running = false;
        if (_job) { TerminateJobObject(_job, 0); CloseHandle(_job); _job = nullptr; }
        if (_nudge) { CloseHandle(_nudge); _nudge = nullptr; }
    }

    // The program sees a face and is still checking it, so the clock picture can start moving now.
    // This only saves time. It says nothing about who it is, and never counts as a match.
    void Lift(unsigned scan)
    {
        {
            std::lock_guard<std::mutex> g(_lock);
            if (scan != _scan || _off || _liftedAt) return; // once per scan, and never for a stopped one
            _liftedAt = GetTickCount64();
        }
        Tap(VK_CONTROL);
    }

    struct Work { Credential* self; HANDLE pipe, process; unsigned scan; };

    static DWORD WINAPI Watch(void* arg)
    {
        Work w = *static_cast<Work*>(arg);
        delete static_cast<Work*>(arg);
        std::string line;
        char buf[256];
        DWORD n;
        while (ReadFile(w.pipe, buf, sizeof buf, &n, nullptr) && n)
            for (DWORD i = 0; i < n; i++)
            {
                if (buf[i] == '\n')
                {
                    // Lines that start with byte 1 are signals for this add-on, not messages to show.
                    if (line[0] == '\x01')
                    {
                        if (line.compare(1, std::string::npos, "lift") == 0) w.self->Lift(w.scan);
                    }
                    else
                    {
                        wchar_t text[256];
                        int len = MultiByteToWideChar(CP_UTF8, 0, line.data(), int(line.size()), text, 255);
                        if (len > 0) w.self->Say(std::wstring(text, len), w.scan);
                    }
                    line.clear();
                }
                else if (buf[i] != '\r' && line.size() < 200) line += buf[i];
            }
        WaitForSingleObject(w.process, INFINITE);
        DWORD code = 0;
        GetExitCodeProcess(w.process, &code);
        CloseHandle(w.process);
        CloseHandle(w.pipe);
        w.self->Finished(w.scan, code);
        w.self->Release();
        FreeLibraryAndExitThread(g_module, 0);
    }

    void Finished(unsigned scan, DWORD code)
    {
        bool matched, lifted;
        const ULONGLONG now = GetTickCount64();
        {
            std::lock_guard<std::mutex> g(_lock);
            if (scan != _scan) return; // a stopped scan never unlocks
            _running = false;
            if (_nudge) { CloseHandle(_nudge); _nudge = nullptr; }
            matched = code == kMatchExitCode && !_off;
            // After a match the sign at the top of the screen still shows its check mark. Closing the job would end it.
            // It goes with the next scan or with this screen, whichever comes first.
            if (!matched && _job) { CloseHandle(_job); _job = nullptr; }
            if (matched) _matchedAt = now;
            lifted = _liftedAt && now - _liftedAt < kLiftFreshMs;
        }
        Log(L"scan ended with code " + std::to_wstring(code));
        if (!matched) return;
        // Lifts the clock picture if it's up, and wakes the display if it's off. Usually already on its way.
        if (!lifted) Tap(VK_CONTROL);
        { OwnerCall c(this); if (c.owner) c.owner->Matched(); }
        // Until the sign-in screen takes the match, keep asking, and once try a key that types something.
        bool spaced = false;
        for (const DWORD wait : kAskAgainMs)
        {
            if (!StillWaiting(scan, GetTickCount64() + wait)) return;
            if (lifted) { Tap(VK_CONTROL); lifted = false; } // the early lift may have come too soon
            if (!spaced && GetTickCount64() - now >= kSpaceAfterMs) { Tap(VK_SPACE); spaced = true; }
            OwnerCall c(this);
            if (c.owner) c.owner->Matched();
        }
        // Still not used, so the match runs out. Watch again rather than leaving the person stuck.
        if (!StillWaiting(scan, now + kMatchValidMs)) return;
        bool again;
        { std::lock_guard<std::mutex> g(_lock); again = _auto; }
        if (again) StartScan();
    }

    // Waits until the given tick count, and says whether this match is still unused by then. Ends early once it's used or the screen closes.
    bool StillWaiting(unsigned scan, ULONGLONG end)
    {
        for (;;)
        {
            {
                std::lock_guard<std::mutex> g(_lock);
                if (scan != _scan || !_matchedAt || _off) return false;
            }
            const ULONGLONG now = GetTickCount64();
            if (now >= end) return true;
            Sleep(end - now < 50 ? DWORD(end - now) : 50);
        }
    }

    // Keeps the provider alive while it is told about a match.
    struct OwnerCall
    {
        Owner* owner; IUnknown* hold;
        explicit OwnerCall(Credential* c)
        {
            std::lock_guard<std::mutex> g(c->_lock);
            owner = c->_owner;
            hold = c->_ownerUnknown;
            if (hold) hold->AddRef();
        }
        ~OwnerCall() { if (hold) hold->Release(); }
    };
    IUnknown* _ownerUnknown;

    // Whether there is a match that may still be used. Call it with _lock held.
    bool Usable() const { return !_off && _matchedAt && GetTickCount64() - _matchedAt < kMatchValidMs; }

    void StartScan()
    {
        StopScan();
        {
            std::lock_guard<std::mutex> g(_lock);
            if (_off) return;
            _matchedAt = _liftedAt = 0;
        }
        const std::wstring dir = AppDir(), exe = dir + L"\\FaceUnlock.exe";
        std::wstring cmd = L"\"" + exe + L"\" --watch " + _sid;
        SECURITY_ATTRIBUTES sa = {sizeof sa, nullptr, TRUE};
        HANDLE rd = nullptr, wr = nullptr, inRd = nullptr, inWr = nullptr, job = CreateJobObjectW(nullptr, nullptr);
        JOBOBJECT_EXTENDED_LIMIT_INFORMATION lim = {};
        lim.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
        PROCESS_INFORMATION pi = {};
        bool ok = job && SetInformationJobObject(job, JobObjectExtendedLimitInformation, &lim, sizeof lim)
                  && CreatePipe(&rd, &wr, &sa, 0) && SetHandleInformation(rd, HANDLE_FLAG_INHERIT, 0)
                  && CreatePipe(&inRd, &inWr, &sa, 0) && SetHandleInformation(inWr, HANDLE_FLAG_INHERIT, 0);
        if (ok)
        {
            STARTUPINFOW si = {};
            si.cb = sizeof si;
            si.dwFlags = STARTF_USESTDHANDLES;
            si.hStdOutput = wr;
            si.hStdInput = inRd;
            ok = CreateProcessW(exe.c_str(), &cmd[0], nullptr, nullptr, TRUE, CREATE_NO_WINDOW | CREATE_SUSPENDED,
                                nullptr, dir.c_str(), &si, &pi);
        }
        if (!ok) Log(L"could not start the program, error " + std::to_wstring(GetLastError()));
        if (wr) CloseHandle(wr);
        if (inRd) CloseHandle(inRd);
        if (ok && !AssignProcessToJobObject(job, pi.hProcess)) { TerminateProcess(pi.hProcess, 0); ok = false; }
        if (ok)
        {
            unsigned id;
            {
                std::lock_guard<std::mutex> g(_lock);
                _job = job;
                _nudge = inWr;
                _running = true;
                id = ++_scan;
            }
            HMODULE pin; // keeps this DLL loaded until the thread ends
            GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS, reinterpret_cast<LPCWSTR>(&CLSID_FaceUnlock), &pin);
            AddRef();
            HANDLE t = CreateThread(nullptr, 0, Watch, new Work{this, rd, pi.hProcess, id}, 0, nullptr);
            if (t) CloseHandle(t);
            ResumeThread(pi.hThread);
            CloseHandle(pi.hThread);
            Log(L"the program was started");
            return;
        }
        if (pi.hThread) { CloseHandle(pi.hThread); CloseHandle(pi.hProcess); }
        if (rd) CloseHandle(rd);
        if (inWr) CloseHandle(inWr);
        if (job) CloseHandle(job);
        Say(L"FaceNotch could not start", 0);
    }

public:
    Credential(Owner* owner, IUnknown* ownerUnknown, CREDENTIAL_PROVIDER_USAGE_SCENARIO use,
               std::wstring sid, std::wstring domain, std::wstring user)
        : _use(use), _sid(std::move(sid)), _domain(std::move(domain)), _user(std::move(user)),
          _owner(owner), _ownerUnknown(ownerUnknown) { ++g_refs; }

    // Starts watching without being picked. Safe to call every time the screen looks at the tiles.
    void AutoStart()
    {
        {
            std::lock_guard<std::mutex> g(_lock);
            if (_auto) return;
            _auto = true;
        }
        Log(L"watching starts by itself");
        StartScan();
    }

    const std::wstring& Sid() const { return _sid; }

    void Share(bool shared, bool hold)
    {
        std::lock_guard<std::mutex> g(_lock);
        _shared = shared;
        _hold = hold;
        if (hold) _status = L"Choose Scan again to use your face";
    }

    // Another account was picked: stop watching, and drop a match nobody used.
    void Quit()
    {
        StopScan();
        std::lock_guard<std::mutex> g(_lock);
        _matchedAt = 0;
    }

    void Detach()
    {
        StopScan();
        std::lock_guard<std::mutex> g(_lock);
        _owner = nullptr;
        _ownerUnknown = nullptr;
    }

    bool Ready()
    {
        std::lock_guard<std::mutex> g(_lock);
        return Usable();
    }

    IFACEMETHODIMP QueryInterface(REFIID id, void** out) override
    {
        if (!out) return E_POINTER;
        if (id == IID_IUnknown || id == IID_ICredentialProviderCredential || id == IID_ICredentialProviderCredential2)
        {
            *out = static_cast<ICredentialProviderCredential2*>(this);
            AddRef();
            return S_OK;
        }
        *out = nullptr;
        return E_NOINTERFACE;
    }
    IFACEMETHODIMP_(ULONG) AddRef() override { return ++_ref; }
    IFACEMETHODIMP_(ULONG) Release() override { long n = --_ref; if (!n) delete this; return n; }

    IFACEMETHODIMP Advise(ICredentialProviderCredentialEvents* e) override
    {
        if (e) e->AddRef();
        std::lock_guard<std::mutex> g(_lock);
        std::swap(_events, e);
        ::Release(e);
        return S_OK;
    }
    IFACEMETHODIMP UnAdvise() override
    {
        ICredentialProviderCredentialEvents* e = nullptr;
        { std::lock_guard<std::mutex> g(_lock); std::swap(_events, e); }
        ::Release(e);
        return S_OK;
    }
    IFACEMETHODIMP SetSelected(BOOL* autoLogon) override
    {
        *autoLogon = Ready();
        Owner* owner;
        bool running, hold;
        {
            std::lock_guard<std::mutex> g(_lock);
            owner = _owner;
            hold = _hold;
            _hold = false; // the screen selects this one by itself the first time only
        }
        // One camera and one account at a time: never leave a scan running for somebody else.
        if (owner) owner->Picked(this);
        if (hold && !*autoLogon) { Log(L"waiting to be picked, another account is signed in"); return S_OK; }
        {
            // Already watching: say that someone is here, which wakes the camera if it was resting.
            std::lock_guard<std::mutex> g(_lock);
            running = _running || _matchedAt;
            DWORD n;
            if (_running && _nudge) WriteFile(_nudge, "!", 1, &n, nullptr);
        }
        Log(*autoLogon ? L"face option chosen, signing in" : running ? L"face option chosen, already watching" : L"face option chosen");
        if (!*autoLogon && !running) StartScan();
        return S_OK;
    }
    IFACEMETHODIMP SetDeselected() override
    {
        // Someone choosing the PIN may still be recognised first, like with Windows Hello.
        bool stay;
        { std::lock_guard<std::mutex> g(_lock); stay = _auto; }
        // With several accounts, a click away may mean another person's account. Their tile may have no
        // face unlock, so this is the only sign of it, and watching on would sign the wrong account in.
        bool left;
        { std::lock_guard<std::mutex> g(_lock); left = _shared && !Usable() && JustPressed(); }
        if (!stay || left) StopScan();
        return S_OK;
    }

    IFACEMETHODIMP GetFieldState(DWORD f, CREDENTIAL_PROVIDER_FIELD_STATE* s, CREDENTIAL_PROVIDER_FIELD_INTERACTIVE_STATE* i) override
    {
        if (f >= F_COUNT) return E_INVALIDARG;
        *s = kFields[f].state;
        *i = CPFIS_NONE;
        return S_OK;
    }
    IFACEMETHODIMP GetStringValue(DWORD f, LPWSTR* out) override
    {
        if (f >= F_COUNT || f == F_ICON) return E_INVALIDARG;
        std::lock_guard<std::mutex> g(_lock);
        return SHStrDupW(f == F_STATUS ? _status.c_str() : kFields[f].label, out);
    }
    IFACEMETHODIMP GetBitmapValue(DWORD f, HBITMAP* out) override
    {
        if (f != F_ICON) return E_INVALIDARG;
        *out = LoadBitmapW(g_module, MAKEINTRESOURCEW(101));
        return *out ? S_OK : HRESULT_FROM_WIN32(GetLastError());
    }
    IFACEMETHODIMP CommandLinkClicked(DWORD f) override
    {
        if (f != F_AGAIN) return E_INVALIDARG;
        if (Ready()) return S_OK; // about to sign in anyway
        StartScan();
        return S_OK;
    }
    IFACEMETHODIMP GetCheckboxValue(DWORD, BOOL*, LPWSTR*) override { return E_NOTIMPL; }
    IFACEMETHODIMP GetSubmitButtonValue(DWORD, DWORD*) override { return E_NOTIMPL; }
    IFACEMETHODIMP GetComboBoxValueCount(DWORD, DWORD*, DWORD*) override { return E_NOTIMPL; }
    IFACEMETHODIMP GetComboBoxValueAt(DWORD, DWORD, LPWSTR*) override { return E_NOTIMPL; }
    IFACEMETHODIMP SetStringValue(DWORD, LPCWSTR) override { return E_NOTIMPL; }
    IFACEMETHODIMP SetCheckboxValue(DWORD, BOOL) override { return E_NOTIMPL; }
    IFACEMETHODIMP SetComboBoxSelectedValue(DWORD, DWORD) override { return E_NOTIMPL; }
    IFACEMETHODIMP GetUserSid(LPWSTR* sid) override { return SHStrDupW(_sid.c_str(), sid); }

    IFACEMETHODIMP GetSerialization(CREDENTIAL_PROVIDER_GET_SERIALIZATION_RESPONSE* response,
                                    CREDENTIAL_PROVIDER_CREDENTIAL_SERIALIZATION* out, LPWSTR* text,
                                    CREDENTIAL_PROVIDER_STATUS_ICON* icon) override
    {
        *response = CPGSR_NO_CREDENTIAL_NOT_FINISHED;
        *text = nullptr;
        *icon = CPSI_NONE;
        ZeroMemory(out, sizeof *out);
        bool ready;
        ULONGLONG matchedAt;
        {
            std::lock_guard<std::mutex> g(_lock);
            ready = Usable();
            matchedAt = _matchedAt;
            _matchedAt = 0; // one match, one sign-in
        }
        if (!ready) return S_OK;

        std::vector<BYTE> password;
        if (!ReadPassword(_sid, password))
        {
            Say(L"No saved password. Use your PIN, then open FaceNotch", 0);
            return S_OK;
        }
        HRESULT hr = Pack(_use, _domain, _user, password, &out->rgbSerialization, &out->cbSerialization);
        SecureZeroMemory(password.data(), password.size());
        if (SUCCEEDED(hr)) hr = NegotiatePackage(&out->ulAuthenticationPackage);
        if (FAILED(hr))
        {
            if (out->rgbSerialization) SecureZeroMemory(out->rgbSerialization, out->cbSerialization);
            CoTaskMemFree(out->rgbSerialization);
            ZeroMemory(out, sizeof *out);
            return hr;
        }
        out->clsidCredentialProvider = CLSID_FaceUnlock;
        Log(L"password handed to Windows, " + std::to_wstring(GetTickCount64() - matchedAt) + L" ms after the match");
        *response = CPGSR_RETURN_CREDENTIAL_FINISHED;
        return S_OK;
    }

    IFACEMETHODIMP ReportResult(NTSTATUS status, NTSTATUS, LPWSTR* text, CREDENTIAL_PROVIDER_STATUS_ICON* icon) override
    {
        *text = nullptr;
        *icon = CPSI_NONE;
        wchar_t code[40];
        swprintf(code, 40, L"Windows answered %08lx", static_cast<unsigned long>(status));
        Log(code);
        if (status >= 0) return S_OK;
        // Never retry by itself: repeating a wrong password could lock the Windows account.
        { std::lock_guard<std::mutex> g(_lock); _off = true; _matchedAt = 0; }
        StopScan();
        // Scans start by themselves, so remember this even if the sign-in screen restarts. The next
        // PIN or password sign-in clears it.
        WriteLoads(kMaxLoads + 1);
        const wchar_t* why = L"Windows refused the sign-in. Use your PIN or password";
        if (status == STATUS_LOGON_FAILURE || status == STATUS_WRONG_PASSWORD)
        {
            DeleteFileW(DataFile(_sid, L".pw").c_str());
            why = L"Your Windows password has changed. Sign in with it, then save it again in FaceNotch";
        }
        Say(why, 0);
        *icon = CPSI_WARNING;
        return SHStrDupW(why, text);
    }
};

class Provider final : public ICredentialProvider, public ICredentialProviderSetUserArray, Owner
{
    std::atomic<long> _ref{1};
    CREDENTIAL_PROVIDER_USAGE_SCENARIO _use = CPUS_INVALID;
    std::vector<Credential*> _creds;
    std::mutex _lock;
    ICredentialProviderEvents* _events = nullptr;
    UINT_PTR _context = 0;
    bool _counted = false, _asked = false;
    std::wstring _mine;          // whose screen it is, when the session has an owner
    DWORD _accounts = 0;         // accounts on the screen, with or without face unlock
    bool _switching = false;     // a fresh sign-in screen while somebody else is signed in ("Switch user")

    ~Provider()
    {
        Clear();
        ::Release(_events);
        if (_counted) if (DWORD n = ReadLoads(); n && n <= kMaxLoads) WriteLoads(n - 1); // closed normally, so not a crash
        --g_refs;
    }
    void Clear()
    {
        for (auto* c : _creds) { c->Detach(); c->Release(); }
        _creds.clear();
    }
    // Only one account can use the camera at a time: the one that locked this screen, or else the one that
    // used this PC last. With several accounts, a face is never looked for on behalf of anyone else.
    void AutoStart()
    {
        const DWORD i = Usual();
        if (i != CREDENTIAL_PROVIDER_NO_DEFAULT && !_switching) _creds[i]->AutoStart();
    }
    DWORD Usual()
    {
        if (_creds.empty()) return CREDENTIAL_PROVIDER_NO_DEFAULT;
        std::wstring want = _mine;
        if (want.empty())
        {
            wchar_t last[200] = {};
            DWORD cb = sizeof last;
            RegGetValueW(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Authentication\\LogonUI",
                         L"LastLoggedOnUserSID", RRF_RT_REG_SZ, nullptr, last, &cb);
            want = last;
        }
        for (DWORD i = 0; i < _creds.size(); i++) if (_creds[i]->Sid() == want) return i;
        return _accounts > 1 ? CREDENTIAL_PROVIDER_NO_DEFAULT : 0;
    }
    void Picked(Credential* who) override
    {
        for (auto* c : _creds) if (c != who) c->Quit();
    }
    void Matched() override
    {
        ICredentialProviderEvents* e;
        UINT_PTR ctx;
        {
            std::lock_guard<std::mutex> g(_lock);
            e = _events;
            ctx = _context;
            if (e) e->AddRef();
        }
        // Asks the sign-in screen to look again, which then finds a credential that is ready.
        if (e) { e->CredentialsChanged(ctx); e->Release(); }
    }

public:
    Provider() { ++g_refs; }

    IFACEMETHODIMP QueryInterface(REFIID id, void** out) override
    {
        if (!out) return E_POINTER;
        if (id == IID_IUnknown || id == IID_ICredentialProvider) *out = static_cast<ICredentialProvider*>(this);
        else if (id == IID_ICredentialProviderSetUserArray) *out = static_cast<ICredentialProviderSetUserArray*>(this);
        else { *out = nullptr; return E_NOINTERFACE; }
        AddRef();
        return S_OK;
    }
    IFACEMETHODIMP_(ULONG) AddRef() override { return ++_ref; }
    IFACEMETHODIMP_(ULONG) Release() override { long n = --_ref; if (!n) delete this; return n; }

    IFACEMETHODIMP SetUsageScenario(CREDENTIAL_PROVIDER_USAGE_SCENARIO use, DWORD) override
    {
        // Only the sign-in and lock screens. Not for admin prompts, and not over Remote Desktop.
        if (use != CPUS_LOGON && use != CPUS_UNLOCK_WORKSTATION) return E_NOTIMPL;
        if (GetSystemMetrics(SM_REMOTESESSION)) return E_NOTIMPL;
        if (!_counted)
        {
            const DWORD loads = ReadLoads();
            if (loads >= kMaxLoads) { Log(L"stepping aside until the next sign-in"); return E_NOTIMPL; }
            WriteLoads(loads + 1);
            _counted = true;
        }
        _use = use;
        Log(use == CPUS_LOGON ? L"loaded for sign-in" : L"loaded for unlock");
        return S_OK;
    }
    IFACEMETHODIMP SetUserArray(ICredentialProviderUserArray* users) override
    {
        Clear();
        DWORD n = 0;
        if (!users || FAILED(users->GetCount(&n))) return S_OK;
        _accounts = n;
        _mine = SessionUser();
        _switching = n > 1 && _mine.empty() && SignedInElsewhere();
        for (DWORD i = 0; i < n; i++)
        {
            ICredentialProviderUser* u = nullptr;
            if (FAILED(users->GetAt(i, &u)) || !u) continue;
            LPWSTR sid = nullptr, name = nullptr;
            if (SUCCEEDED(u->GetSid(&sid)) && sid && SUCCEEDED(u->GetStringValue(PKEY_Identity_QualifiedUserName, &name)) && name
                && GetFileAttributesW(DataFile(sid, L".pw").c_str()) != INVALID_FILE_ATTRIBUTES
                && GetFileAttributesW(DataFile(sid, L".face").c_str()) != INVALID_FILE_ATTRIBUTES)
            {
                std::wstring full(name);
                size_t slash = full.find(L'\\');
                std::wstring domain = slash == std::wstring::npos ? L"" : full.substr(0, slash);
                std::wstring user = slash == std::wstring::npos ? full : full.substr(slash + 1);
                PreferFace(sid);
                _creds.push_back(new Credential(this, static_cast<ICredentialProvider*>(this), _use, sid, domain, user));
            }
            CoTaskMemFree(sid);
            CoTaskMemFree(name);
            u->Release();
        }
        const DWORD usual = Usual();
        for (DWORD i = 0; i < _creds.size(); i++) _creds[i]->Share(n > 1, _switching && i == usual);
        // The screen may hand over the accounts again without asking for the options afresh.
        if (_asked) AutoStart();
        return S_OK;
    }
    IFACEMETHODIMP SetSerialization(const CREDENTIAL_PROVIDER_CREDENTIAL_SERIALIZATION*) override { return E_NOTIMPL; }
    IFACEMETHODIMP Advise(ICredentialProviderEvents* e, UINT_PTR ctx) override
    {
        if (e) e->AddRef();
        { std::lock_guard<std::mutex> g(_lock); std::swap(_events, e); _context = ctx; }
        ::Release(e);
        return S_OK;
    }
    IFACEMETHODIMP UnAdvise() override
    {
        ICredentialProviderEvents* e = nullptr;
        { std::lock_guard<std::mutex> g(_lock); std::swap(_events, e); }
        ::Release(e);
        return S_OK;
    }
    IFACEMETHODIMP GetFieldDescriptorCount(DWORD* n) override { *n = F_COUNT; return S_OK; }
    IFACEMETHODIMP GetFieldDescriptorAt(DWORD i, CREDENTIAL_PROVIDER_FIELD_DESCRIPTOR** out) override
    {
        if (i >= F_COUNT) return E_INVALIDARG;
        auto* d = static_cast<CREDENTIAL_PROVIDER_FIELD_DESCRIPTOR*>(CoTaskMemAlloc(sizeof(CREDENTIAL_PROVIDER_FIELD_DESCRIPTOR)));
        if (!d) return E_OUTOFMEMORY;
        ZeroMemory(d, sizeof *d);
        d->dwFieldID = i;
        d->cpft = kFields[i].type;
        if (i == F_ICON) d->guidFieldType = kLogoField;
        HRESULT hr = SHStrDupW(kFields[i].label, &d->pszLabel);
        if (FAILED(hr)) { CoTaskMemFree(d); return hr; }
        *out = d;
        return S_OK;
    }
    IFACEMETHODIMP GetCredentialCount(DWORD* n, DWORD* def, BOOL* autoLogon) override
    {
        _asked = true;
        *n = DWORD(_creds.size());
        *def = CREDENTIAL_PROVIDER_NO_DEFAULT;
        *autoLogon = FALSE;
        for (DWORD i = 0; i < *n; i++)
            if (_creds[i]->Ready()) { *def = i; *autoLogon = TRUE; break; }
        if (*autoLogon) return S_OK;
        AutoStart();
        *def = Usual(); // open on the face option, so that nobody has to look for it
        return S_OK;
    }
    IFACEMETHODIMP GetCredentialAt(DWORD i, ICredentialProviderCredential** out) override
    {
        if (i >= _creds.size()) return E_INVALIDARG;
        return _creds[i]->QueryInterface(IID_ICredentialProviderCredential, reinterpret_cast<void**>(out));
    }
};

class Factory final : public IClassFactory
{
public:
    IFACEMETHODIMP QueryInterface(REFIID id, void** out) override
    {
        if (id != IID_IUnknown && id != IID_IClassFactory) { *out = nullptr; return E_NOINTERFACE; }
        *out = this;
        return S_OK;
    }
    IFACEMETHODIMP_(ULONG) AddRef() override { return 2; }
    IFACEMETHODIMP_(ULONG) Release() override { return 1; }
    IFACEMETHODIMP CreateInstance(IUnknown* outer, REFIID id, void** out) override
    {
        *out = nullptr;
        if (outer) return CLASS_E_NOAGGREGATION;
        auto* p = new (std::nothrow) Provider();
        if (!p) return E_OUTOFMEMORY;
        HRESULT hr = p->QueryInterface(id, out);
        p->Release();
        return hr;
    }
    IFACEMETHODIMP LockServer(BOOL on) override { on ? ++g_refs : --g_refs; return S_OK; }
};
static Factory g_factory;

extern "C" HRESULT WINAPI DllGetClassObject(REFCLSID clsid, REFIID id, void** out)
{
    if (clsid != CLSID_FaceUnlock) { *out = nullptr; return CLASS_E_CLASSNOTAVAILABLE; }
    return g_factory.QueryInterface(id, out);
}
extern "C" HRESULT WINAPI DllCanUnloadNow() { return g_refs == 0 ? S_OK : S_FALSE; }

BOOL WINAPI DllMain(HINSTANCE h, DWORD why, void*)
{
    if (why == DLL_PROCESS_ATTACH) { g_module = h; DisableThreadLibraryCalls(h); }
    return TRUE;
}
