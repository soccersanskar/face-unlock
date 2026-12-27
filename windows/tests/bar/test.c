/* A taskbar that only pretends, a notch that only sleeps, and everything that can happen to them. See run.sh. */
#include <windows.h>
#include <shlobj.h>
#include <stdio.h>
#include <wchar.h>

static wchar_t file[MAX_PATH], me[MAX_PATH];
static int failed, state = 2, removed;

static void check(const char *what, int ok, int ms)
{
    if (!ok) failed++;
    printf("%s %s", ok ? "ok  " : "FAIL", what);
    if (ms >= 0) printf(" (%d ms)", ms);
    printf("\n");
    fflush(stdout);
}

/* ---- the taskbar ---- */
static LRESULT CALLBACK bar(HWND w, UINT m, WPARAM a, LPARAM b)
{
    if (m == WM_APP + 4) return state;                 /* ABM_GETSTATE */
    if (m == WM_APP + 10) { state = (int)b; return 1; } /* ABM_SETSTATE */
    if (m == WM_APP + 1) { removed++; return 1; }       /* ABM_REMOVE */
    if (m == WM_APP + 50) return removed;
    if (m == WM_APP + 51) { Sleep((DWORD)a); return 0; }
    return DefWindowProcW(w, m, a, b);
}

static int explorer(int from)
{
    state = from;
    WNDCLASSW c = { .lpfnWndProc = bar, .hInstance = GetModuleHandleW(NULL), .lpszClassName = L"Fake_TrayWnd" };
    RegisterClassW(&c);
    c.lpszClassName = L"Fake_SecondaryTrayWnd";
    RegisterClassW(&c);
    CreateWindowExW(WS_EX_TOOLWINDOW, L"Fake_TrayWnd", L"", WS_POPUP | WS_VISIBLE, 0, 700, 600, 20, NULL, NULL, c.hInstance, NULL);
    CreateWindowExW(WS_EX_TOOLWINDOW, L"Fake_SecondaryTrayWnd", L"", WS_POPUP | WS_VISIBLE, 600, 700, 600, 20, NULL, NULL, c.hInstance, NULL);
    for (MSG m; GetMessageW(&m, NULL, 0, 0) > 0;) DispatchMessageW(&m);
    return 0;
}

/* ---- the notch ---- */
static int notch(int stuck)
{
    WNDCLASSW c = { .lpfnWndProc = DefWindowProcW, .hInstance = GetModuleHandleW(NULL), .lpszClassName = L"FaceUnlockNotch" };
    RegisterClassW(&c);
    CreateWindowExW(WS_EX_TOOLWINDOW, c.lpszClassName, L"", WS_POPUP | WS_VISIBLE, 0, 0, 100, 20, NULL, NULL, c.hInstance, NULL);
    if (stuck) Sleep(60000);
    for (MSG m; GetMessageW(&m, NULL, 0, 0) > 0;) DispatchMessageW(&m);
    return 0;
}

static HANDLE start(const wchar_t *program, const wchar_t *with, DWORD *id)
{
    wchar_t line[600];
    swprintf(line, 600, L"\"%ls\" %ls", program, with);
    STARTUPINFOW i = { .cb = sizeof i };
    PROCESS_INFORMATION p;
    if (!CreateProcessW(NULL, line, NULL, NULL, FALSE, 0, NULL, NULL, &i, &p)) { printf("FAIL start %ls\n", line); exit(1); }
    CloseHandle(p.hThread);
    if (id) *id = p.dwProcessId;
    return p.hProcess;
}

static HWND tray(void) { return FindWindowW(L"Fake_TrayWnd", NULL); }
static HWND other(void) { return FindWindowW(L"Fake_SecondaryTrayWnd", NULL); }
static int is_file(void) { return GetFileAttributesW(file) != INVALID_FILE_ATTRIBUTES; }
static void write_file(const char *text)
{
    FILE *f = _wfopen(file, L"wb");
    if (f) { fputs(text, f); fclose(f); }
}

static HANDLE new_explorer(int from)
{
    wchar_t with[32];
    swprintf(with, 32, L"explorer %d", from);
    HANDLE h = start(me, with, NULL);
    for (int i = 0; i < 100 && !other(); i++) Sleep(50);
    Sleep(100);
    return h;
}

static void end(HANDLE h) { TerminateProcess(h, 1); WaitForSingleObject(h, 5000); CloseHandle(h); }

/* What the notch does: the file first, then the taskbar goes. */
static void hide(const char *text)
{
    write_file(text);
    SendMessageW(tray(), WM_APP + 10, 0, 3);
    ShowWindow(tray(), SW_HIDE);
    ShowWindow(other(), SW_HIDE);
}

static int shown(int as) { return tray() && IsWindowVisible(tray()) && IsWindowVisible(other()) && SendMessageW(tray(), WM_APP + 4, 0, 0) == as; }
static int until(int as, int no_file, int ms)
{
    ULONGLONG from = GetTickCount64();
    while (GetTickCount64() - from < (ULONGLONG)ms) { if (shown(as) && (!no_file || !is_file())) return (int)(GetTickCount64() - from); Sleep(5); }
    return -1;
}

static HANDLE named(int event, const wchar_t *what, DWORD id)
{
    wchar_t n[80];
    swprintf(n, 80, L"Local\\FaceNotchBar%ls-%lu", what, id);
    return event ? OpenEventW(SYNCHRONIZE | EVENT_MODIFY_STATE, FALSE, n) : OpenMutexW(SYNCHRONIZE, FALSE, n);
}

static int watch(DWORD id)
{
    wchar_t with[40];
    ULONGLONG from = GetTickCount64();
    swprintf(with, 40, L"--watch %lu", id);
    CloseHandle(start(L"bar.exe", with, NULL));
    for (int i = 0; i < 400; i++, Sleep(10)) {
        HANDLE e = named(1, L"Ready", id);
        if (!e) continue;
        DWORD r = WaitForSingleObject(e, 4000);
        CloseHandle(e);
        return r ? -1 : (int)(GetTickCount64() - from);
    }
    return -1;
}

static int gone(DWORD id)
{
    for (int i = 0; i < 400; i++, Sleep(10)) { HANDLE m = named(0, L"", id); if (!m) return 1; CloseHandle(m); }
    return 0;
}

int wmain(int n, wchar_t **a)
{
    GetModuleFileNameW(NULL, me, MAX_PATH);
    if (n > 2 && !wcscmp(a[1], L"explorer")) return explorer(_wtoi(a[2]));
    if (n > 2 && !wcscmp(a[1], L"notch")) return notch(_wtoi(a[2]));
    SHGetFolderPathW(NULL, CSIDL_APPDATA, NULL, 0, file);
    wcscat(file, L"\\FaceUnlock");
    CreateDirectoryW(file, NULL);
    wcscat(file, L"\\taskbar.txt");
    DWORD id, id2;
    int ms;
    HANDLE x = new_explorer(2), p = start(me, L"notch 0", &id);

    ms = watch(id);
    check("the watcher is there", ms >= 0, ms);
    hide("FNB1 2 1");
    Sleep(2500);
    check("it leaves the hidden taskbar alone while the notch runs", !IsWindowVisible(tray()) && is_file(), -1);
    end(p);
    ms = until(2, 1, 4000);
    check("the notch is ended by force: the taskbar is back", ms >= 0 && ms < 2000, ms);
    check("and the watcher ends too", gone(id), -1);

    p = start(me, L"notch 0", &id); watch(id);
    hide("FNB1 3 1 123456 654321");
    int before = (int)SendMessageW(tray(), WM_APP + 50, 0, 0);
    end(p);
    ms = until(3, 1, 4000);
    check("a taskbar that hid by itself before does so again", ms >= 0 && ms < 2000, ms);
    check("and the room of two dead docks is given back", SendMessageW(tray(), WM_APP + 50, 0, 0) - before == 2, -1);

    p = start(me, L"notch 0", &id); watch(id);
    hide("FNB1 2 1");
    HANDLE over = named(1, L"Over", id);
    SetEvent(over); CloseHandle(over);
    ms = until(2, 1, 4000);
    check("the dock is switched off: the taskbar is back while the notch goes on", ms >= 0 && ms < 2000 && gone(id), ms);
    ms = watch(id);
    check("and it can be switched on again", ms >= 0, ms);
    hide("nonsense");
    end(p);
    ms = until(2, 1, 4000);
    check("a broken file: Windows' own way", ms >= 0 && ms < 2000, ms);

    p = start(me, L"notch 0", &id); watch(id);
    hide("FNB1 2 1");
    end(x);
    end(p);
    Sleep(1500);
    check("Explorer is away: nothing is lost", is_file(), -1);
    x = new_explorer(3);
    ms = until(2, 1, 4000);
    check("Explorer is back: the taskbar is as it was", ms >= 0 && ms < 2000, ms);

    p = start(me, L"notch 0", &id); watch(id);
    hide("FNB1 2 1");
    PostMessageW(tray(), WM_APP + 51, 3000, 0);
    Sleep(50);
    end(p);
    ms = until(2, 1, 9000);
    check("Explorer is stuck for three seconds: the taskbar comes right after", ms >= 0 && ms < 4500, ms);

    p = start(me, L"notch 0", &id); watch(id);
    hide("FNB1 2 1");
    HANDLE p2 = start(me, L"notch 0", &id2);
    end(p);
    ms = watch(id2);
    check("a notch that starts again right away waits for its turn", ms >= 0 && !is_file() && shown(2), ms);
    hide("FNB1 2 1");
    HWND w = FindWindowW(L"FaceNotchBar", NULL);
    PostMessageW(w, WM_CLOSE, 0, 0);
    Sleep(300);
    HANDLE m = named(0, L"", id2);
    check("a friendly request to close doesn't end the watcher", m != NULL, -1);
    CloseHandle(m);
    SendMessageW(w, WM_QUERYENDSESSION, 0, 0);
    SendMessageW(w, WM_ENDSESSION, FALSE, 0);
    check("signing out was called off: nothing happens", !IsWindowVisible(tray()), -1);
    SendMessageW(w, WM_ENDSESSION, TRUE, 0);
    ms = until(2, 1, 1000);
    check("signing out: the taskbar is back before Windows goes on", ms >= 0 && ms < 100, ms);
    check("and the watcher ends", gone(id2), -1);
    end(p2);

    hide("FNB1 2 1");
    HANDLE r = start(L"bar.exe", L"--restore", NULL);
    ms = until(2, 1, 4000);
    check("nobody was watching: --restore does it", ms >= 0 && ms < 2000, ms);
    check("and it ends", WaitForSingleObject(r, 3000) == 0, -1);
    ShowWindow(tray(), SW_HIDE);
    r = start(L"bar.exe", L"--restore", NULL);
    WaitForSingleObject(r, 6000);
    check("without a file it touches nothing", !IsWindowVisible(tray()), -1);
    ShowWindow(tray(), SW_SHOWNA);

    /* Everything that the notch started is ended with it, as "End process tree" does. */
    HANDLE job = CreateJobObjectW(NULL, NULL);
    JOBOBJECT_EXTENDED_LIMIT_INFORMATION l = { 0 };
    l.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE | JOB_OBJECT_LIMIT_BREAKAWAY_OK;
    SetInformationJobObject(job, JobObjectExtendedLimitInformation, &l, sizeof l);
    p = start(me, L"notch 0", &id);
    AssignProcessToJobObject(job, p);
    AssignProcessToJobObject(job, GetCurrentProcess()); /* so what is started from here is in it as well */
    l.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_BREAKAWAY_OK;
    SetInformationJobObject(job, JobObjectExtendedLimitInformation, &l, sizeof l);
    watch(id);
    BOOL in = TRUE;
    DWORD whose = 0;
    GetWindowThreadProcessId(FindWindowW(L"FaceNotchBar", NULL), &whose);
    HANDLE q = OpenProcess(PROCESS_QUERY_INFORMATION | SYNCHRONIZE, FALSE, whose);
    IsProcessInJob(q, job, &in);
    check("the watcher is outside of the notch's job", !in, -1);
    end(p);
    gone(id);

    p = start(me, L"notch 1", &id); watch(id);
    hide("FNB1 2 1");
    ms = until(2, 0, 30000);
    check("a stuck notch: the taskbar comes too, and the file stays", ms >= 0 && is_file(), ms);
    end(p);
    ms = until(2, 1, 4000);
    check("until it ends", ms >= 0 && ms < 2000, ms);

    end(x);
    printf(failed ? "%d FAILED\n" : "all ok\n", failed);
    return failed;
}
