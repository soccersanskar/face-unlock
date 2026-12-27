/* Brings Windows' taskbar back. While our dock is on, the notch hides the taskbar, and this small program waits beside it.
   When the notch ends, in whatever way, the taskbar is as it was before, within a moment. What it was is in taskbar.txt,
   which the notch writes before it touches anything, see notch/Taskbar.cs. DOCK-SAFETY.md tells about every case.

   --watch 1234   waits for the notch with that number
   --restore      only puts back what is still to be put back; the setup and the uninstaller use it */
#include <windows.h>
#include <shellapi.h>
#include <shlobj.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define PATIENCE 60000 /* ms it tries, as Explorer may just be starting again */
#define HUNG 5         /* so many looks, two seconds apart, until the notch counts as stuck */
#define BARS 16

static wchar_t file[MAX_PATH];

/* The tests bring their own taskbar, see tests/bar, because Wine has no real one. */
#ifdef FAKE
#define TASKBAR L"Fake_TrayWnd"
#define OTHERS L"Fake_SecondaryTrayWnd"
static UINT_PTR APPBAR(DWORD what, APPBARDATA *d)
{
    return SendMessageW(FindWindowW(TASKBAR, NULL), WM_APP + what, (WPARAM)d->hWnd, d->lParam);
}
#else
#define TASKBAR L"Shell_TrayWnd"
#define OTHERS L"Shell_SecondaryTrayWnd"
#define APPBAR SHAppBarMessage
#endif

typedef struct { int state, shown, bars; HWND bar[BARS]; } Kept;

/* "FNB1 state shown", then the windows of the dock that keep room for themselves. */
static int read_kept(Kept *k)
{
    char text[512];
    DWORD got = 0;
    HANDLE f = CreateFileW(file, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, NULL, OPEN_EXISTING, 0, NULL);
    if (f == INVALID_HANDLE_VALUE) return 0;
    if (!ReadFile(f, text, sizeof text - 1, &got, NULL)) got = 0;
    CloseHandle(f);
    text[got] = 0;
    memset(k, 0, sizeof *k);
    int used = 0;
    /* A broken file: the taskbar as Windows has it from the start is the best guess. */
    if (sscanf(text, "FNB1 %d %d%n", &k->state, &k->shown, &used) != 2) { k->state = ABS_ALWAYSONTOP; k->shown = 1; return 1; }
    k->state &= ABS_AUTOHIDE | ABS_ALWAYSONTOP;
    for (char *at = text + used, *end; k->bars < BARS; at = end) {
        long long n = strtoll(at, &end, 10);
        if (end == at) break;
        if (n) k->bar[k->bars++] = (HWND)(INT_PTR)n;
    }
    return 1;
}

static BOOL CALLBACK show_other(HWND w, LPARAM unused)
{
    wchar_t name[64];
    (void)unused;
    if (GetClassNameW(w, name, 64) && !wcscmp(name, OTHERS) && !IsWindowVisible(w)) ShowWindowAsync(w, SW_SHOWNA);
    return TRUE;
}

/* 1 when all is as it was, 0 to try again. */
static int put_back(int done)
{
    Kept k;
    DWORD_PTR answer;
    if (!read_kept(&k)) return 1;
    HWND bar = FindWindowW(TASKBAR, NULL);
    /* Explorer is gone or stuck. Asking it now would only make this one stuck too. */
    if (!bar || !SendMessageTimeoutW(bar, WM_NULL, 0, 0, SMTO_ABORTIFHUNG, 400, &answer)) return 0;
    APPBARDATA d = { .cbSize = sizeof d };
    if (done) for (int i = 0; i < k.bars; i++) { d.hWnd = k.bar[i]; if (!IsWindow(d.hWnd)) APPBAR(ABM_REMOVE, &d); }
    d.hWnd = bar;
    if ((int)APPBAR(ABM_GETSTATE, &d) != k.state) { d.lParam = k.state; APPBAR(ABM_SETSTATE, &d); }
    if (k.shown) { if (!IsWindowVisible(bar)) ShowWindowAsync(bar, SW_SHOWNA); EnumWindows(show_other, 0); }
    if (!done) return 1;
    Sleep(60);
    if ((int)APPBAR(ABM_GETSTATE, &d) != k.state || (k.shown && !IsWindowVisible(bar))) return 0;
    DeleteFileW(file); /* the last thing, so that whoever comes next can still do it if this was cut short */
    return 1;
}

static void put_back_soon(void)
{
    for (ULONGLONG from = GetTickCount64(); !put_back(1) && GetTickCount64() - from < PATIENCE;) Sleep(200);
}

static LRESULT CALLBACK said(HWND w, UINT what, WPARAM a, LPARAM b)
{
    if (what == WM_QUERYENDSESSION) return TRUE;
    /* Signing out or shutting down. This one is told before Explorer, which still has time to remember it. */
    if (what == WM_ENDSESSION) { if (a) { put_back(1); PostQuitMessage(0); } return 0; }
    if (what == WM_CLOSE) return 0; /* a polite taskkill is meant for the notch, and that ending is what counts here */
    return DefWindowProcW(w, what, a, b);
}

/* Started once more and let go of, so that ending the notch with everything it started doesn't end this too. */
static int let_go(DWORD notch)
{
    wchar_t me[MAX_PATH], line[MAX_PATH + 64];
    DWORD n = GetModuleFileNameW(NULL, me, MAX_PATH);
    if (!n || n >= MAX_PATH) return 1;
    swprintf(line, MAX_PATH + 64, L"\"%ls\" --stay %lu", me, notch);
    STARTUPINFOW info = { .cb = sizeof info };
    PROCESS_INFORMATION p;
    if (!CreateProcessW(me, line, NULL, NULL, FALSE, CREATE_BREAKAWAY_FROM_JOB, NULL, NULL, &info, &p)
        && !CreateProcessW(me, line, NULL, NULL, FALSE, 0, NULL, NULL, &info, &p)) return 1;
    CloseHandle(p.hThread);
    CloseHandle(p.hProcess);
    return 0;
}

/* Only after a crash, whose code has the highest bit set. Task Manager and taskkill end it with 1, and that was wanted.
   Not twice within five minutes: something that breaks at every start must not go round and round. */
static void start_again(HANDLE notch)
{
    DWORD code = 0, n = MAX_PATH;
    wchar_t exe[MAX_PATH], line[MAX_PATH + 32], mark[MAX_PATH];
    if (!GetExitCodeProcess(notch, &code) || code < 0x80000000u || code == 0xFFFFFFFFu) return;
    if (!QueryFullProcessImageNameW(notch, 0, exe, &n)) return;
    wcscpy(mark, file);
    wcscpy(wcsrchr(mark, L'\\') + 1, L"restart.txt");
    WIN32_FILE_ATTRIBUTE_DATA was;
    FILETIME now;
    GetSystemTimeAsFileTime(&now);
    if (GetFileAttributesExW(mark, GetFileExInfoStandard, &was)) {
        ULARGE_INTEGER a = { .LowPart = was.ftLastWriteTime.dwLowDateTime, .HighPart = was.ftLastWriteTime.dwHighDateTime };
        ULARGE_INTEGER b = { .LowPart = now.dwLowDateTime, .HighPart = now.dwHighDateTime };
        if (b.QuadPart - a.QuadPart < 3000000000ull) return;
    }
    HANDLE f = CreateFileW(mark, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);
    if (f == INVALID_HANDLE_VALUE) return;
    DWORD wrote;
    WriteFile(f, "1", 1, &wrote, NULL);
    CloseHandle(f);
    swprintf(line, MAX_PATH + 32, L"\"%ls\" --restart", exe);
    STARTUPINFOW info = { .cb = sizeof info };
    PROCESS_INFORMATION p;
    if (!CreateProcessW(exe, line, NULL, NULL, FALSE, 0, NULL, NULL, &info, &p)) return;
    CloseHandle(p.hThread);
    CloseHandle(p.hProcess);
}

static int stay(HINSTANCE self, DWORD id)
{
    wchar_t name[64];
    HANDLE notch = OpenProcess(SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION, FALSE, id);
    if (!notch) { put_back_soon(); return 1; }
    /* Windows tells the highest first, and Explorer is lower. */
    SetProcessShutdownParameters(0x3FF, 0);
    WNDCLASSW c = { .lpfnWndProc = said, .hInstance = self, .lpszClassName = L"FaceNotchBar" };
    RegisterClassW(&c);
    /* Never shown. It has to be an ordinary window, as only those are told that the session ends. */
    CreateWindowExW(WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, c.lpszClassName, L"FaceNotch taskbar", WS_POPUP, 0, 0, 0, 0, NULL, NULL, self, NULL);

    /* While this is held the notch knows that someone watches. */
    swprintf(name, 64, L"Local\\FaceNotchBar-%lu", id);
    HANDLE mine = CreateMutexW(NULL, TRUE, name);
    swprintf(name, 64, L"Local\\FaceNotchBarReady-%lu", id);
    HANDLE ready = CreateEventW(NULL, TRUE, FALSE, name);
    swprintf(name, 64, L"Local\\FaceNotchBarOver-%lu", id);
    HANDLE over = CreateEventW(NULL, TRUE, FALSE, name);
    /* One at a time: the one before may still be putting things back. */
    HANDLE turn = CreateMutexW(NULL, FALSE, L"Local\\FaceNotchBar");
    int have = 0, stuck = 0, ended = 0;
    if (!ready || !over) { put_back_soon(); return 1; }
    if (!turn) { have = 1; SetEvent(ready); }
    while (!ended) {
        HANDLE all[3] = { notch, over, turn };
        DWORD n = have ? 2 : 3, r = MsgWaitForMultipleObjects(n, all, FALSE, 2000, QS_ALLINPUT);
        if (r == WAIT_OBJECT_0 || r == WAIT_OBJECT_0 + 1 || r == WAIT_FAILED) break;
        if (!have && (r == WAIT_OBJECT_0 + 2 || r == WAIT_ABANDONED_0 + 2)) { have = 1; SetEvent(ready); }
        for (MSG m; PeekMessageW(&m, NULL, 0, 0, PM_REMOVE);) { if (m.message == WM_QUIT) { ended = 1; break; } DispatchMessageW(&m); }
        if (r != WAIT_TIMEOUT) continue;
        /* A notch that is stuck has no dock either. The taskbar comes, and the notch hides it again if it ever goes on. */
        DWORD whose = 0;
        HWND w = FindWindowW(L"FaceUnlockNotch", NULL);
        if (w) GetWindowThreadProcessId(w, &whose);
        stuck = w && whose == id && IsHungAppWindow(w) ? stuck + 1 : 0;
        if (stuck >= HUNG) put_back(0);
    }
    if (!ended) {
        if (!have) WaitForSingleObject(turn, 5000);
        put_back_soon();
    }
    if (turn) ReleaseMutex(turn);
    if (mine) ReleaseMutex(mine);
    if (!ended) start_again(notch);
    return 0;
}

/* The notch gave Windows' volume pop-up an empty outline, see notch/Flyout.Shell.cs. This gives it back. */
static void flyout_back(void)
{
    const wchar_t *types[2] = { L"XamlExplorerHostIslandWindow", L"NativeHWNDHost" };
    for (int t = 0; t < 2; t++)
        for (HWND w = NULL; (w = FindWindowExW(NULL, w, types[t], L"")) != NULL;) {
            LONG kind = GetWindowLongW(w, GWL_EXSTYLE);
            if (t == 1 || ((kind & 0x08000088) == 0x08000088 && !(kind & 0x80020))) SetWindowRgn(w, NULL, TRUE);
        }
}

/* Waits in a copy of its own, as let_go does, for the notch to end. */
static int flyout(const wchar_t *how, DWORD notch)
{
    if (!wcscmp(how, L"--flyout")) {
        wchar_t me[MAX_PATH], line[MAX_PATH + 64];
        DWORD n = GetModuleFileNameW(NULL, me, MAX_PATH);
        if (!n || n >= MAX_PATH) return 1;
        swprintf(line, MAX_PATH + 64, L"\"%ls\" --flyout-stay %lu", me, notch);
        STARTUPINFOW info = { .cb = sizeof info };
        PROCESS_INFORMATION p;
        if (!CreateProcessW(me, line, NULL, NULL, FALSE, CREATE_BREAKAWAY_FROM_JOB, NULL, NULL, &info, &p)
            && !CreateProcessW(me, line, NULL, NULL, FALSE, 0, NULL, NULL, &info, &p)) return 1;
        CloseHandle(p.hThread);
        CloseHandle(p.hProcess);
        return 0;
    }
    HANDLE ends = OpenProcess(SYNCHRONIZE, FALSE, notch);
    if (ends) WaitForSingleObject(ends, INFINITE);
    flyout_back();
    return 0;
}

int WINAPI wWinMain(HINSTANCE self, HINSTANCE before, PWSTR line, int how)
{
    (void)before; (void)how;
    if (!wcsncmp(line, L"--flyout ", 9)) return flyout(L"--flyout", wcstoul(line + 9, NULL, 10));
    if (!wcsncmp(line, L"--flyout-stay ", 14)) return flyout(L"--flyout-stay", wcstoul(line + 14, NULL, 10));
    if (!wcscmp(line, L"--restore")) flyout_back();
    if (FAILED(SHGetFolderPathW(NULL, CSIDL_APPDATA, NULL, 0, file)) || wcslen(file) > MAX_PATH - 32) return 1;
    wcscat(file, L"\\FaceUnlock\\taskbar.txt");
    if (!wcsncmp(line, L"--watch ", 8)) return let_go(wcstoul(line + 8, NULL, 10));
    if (!wcsncmp(line, L"--stay ", 7)) return stay(self, wcstoul(line + 7, NULL, 10));
    if (wcscmp(line, L"--restore")) return 1;
    /* The one that watches is quicker, and may be the only one that finds the file, as a setup can run as someone else. */
    HANDLE turn = OpenMutexW(SYNCHRONIZE, FALSE, L"Local\\FaceNotchBar");
    if (turn) WaitForSingleObject(turn, 4000);
    for (int i = 0; i < 25 && !put_back(1); i++) Sleep(200);
    return 0;
}
