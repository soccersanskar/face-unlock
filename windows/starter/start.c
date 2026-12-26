/* Runs at sign-in. It starts the notch, and shows a picture of it until the notch itself is on screen, because .NET takes
   a while when everything starts at once. The notch makes the picture itself, see notch/First.cs. Without a picture that
   fits this only starts the notch. */
#include <windows.h>
#include <math.h>
#include <shlobj.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define SIGNS 11
#define PATIENCE 90000 /* ms until it gives up on the notch */

static wchar_t here[MAX_PATH], folder[MAX_PATH];

/* ---- reading ahead ---- */

static wchar_t *names[1024];
static LONG count, next_file;

/* The notch needs its files one after the other, and each is checked for viruses when it's first opened. Several at once are ready sooner. */
static DWORD WINAPI read_ahead(void *unused)
{
    (void)unused;
    char *part = malloc(1 << 18);
    if (!part) return 0;
    for (;;) {
        LONG i = InterlockedIncrement(&next_file) - 1;
        if (i >= count) { free(part); return 0; }
        wchar_t path[MAX_PATH];
        if (wcslen(here) + wcslen(names[i]) >= MAX_PATH) continue;
        wcscpy(path, here); wcscat(path, names[i]);
        HANDLE f = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_DELETE, NULL, OPEN_EXISTING, FILE_FLAG_SEQUENTIAL_SCAN, NULL);
        if (f == INVALID_HANDLE_VALUE) continue;
        DWORD got;
        while (ReadFile(f, part, 1 << 18, &got, NULL) && got) { }
        CloseHandle(f);
    }
}

static BYTE *load(const wchar_t *name, DWORD *size)
{
    wchar_t path[MAX_PATH];
    if (wcslen(folder) + wcslen(name) >= MAX_PATH) return NULL;
    wcscpy(path, folder); wcscat(path, name);
    HANDLE f = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_DELETE, NULL, OPEN_EXISTING, 0, NULL);
    if (f == INVALID_HANDLE_VALUE) return NULL;
    LARGE_INTEGER all;
    BYTE *data = NULL;
    *size = 0;
    if (GetFileSizeEx(f, &all) && all.QuadPart > 0 && all.QuadPart < 64 << 20 && (data = malloc((size_t)all.QuadPart + 2))) {
        DWORD got = 0;
        if (!ReadFile(f, data, (DWORD)all.QuadPart, &got, NULL) || got != (DWORD)all.QuadPart) { free(data); data = NULL; }
        else { *size = got; data[got] = data[got + 1] = 0; }
    }
    CloseHandle(f);
    return data;
}

static void start_reading(void)
{
    DWORD size;
    wchar_t *list = (wchar_t *)load(L"first.txt", &size);
    if (!list) return;
    for (wchar_t *at = list; *at && count < 1024;) {
        wchar_t *end = wcschr(at, L'\n');
        if (end) *end = 0;
        if (*at && !wcspbrk(at, L"\\/:")) names[count++] = at;
        if (!end) break;
        at = end + 1;
    }
    for (int i = 0; i < 6; i++) { HANDLE t = CreateThread(NULL, 0, read_ahead, NULL, 0, NULL); if (t) CloseHandle(t); }
}

/* ---- the picture ---- */

typedef struct { int32_t left, top, right, bottom, dpi, clock, cell, high, pad, cell_top; float wide[SIGNS]; } Head;
typedef struct { int32_t date, wide, high, left, way; float x; } Day;

static Head head;
static Day day;
static const uint32_t *signs, *back;
static uint32_t *dots;
static HDC dc;
static HWND window;

/* Finds the picture of today, and checks that the file is whole. */
static int read_picture(void)
{
    DWORD size;
    BYTE *data = load(L"first.bin", &size), *at = data, *end = data ? data + size : NULL;
    int32_t days;
    if (!data || size < 4 + sizeof head || memcmp(at, "FNF1", 4)) return 0;
    memcpy(&head, at += 4, sizeof head);
    at += sizeof head;
    if (head.cell < 1 || head.cell > 512 || head.high < 1 || head.high > 512 || head.pad < 0 || head.cell_top < 0) return 0;
    size_t all = (size_t)head.cell * head.high * 4 * SIGNS;
    if ((size_t)(end - at) < all + 4) return 0;
    signs = (const uint32_t *)at;
    at += all;
    memcpy(&days, at, 4);
    at += 4;
    SYSTEMTIME now;
    GetLocalTime(&now);
    int32_t today = now.wYear * 10000 + now.wMonth * 100 + now.wDay;
    for (int i = 0; i < days && i < 64; i++) {
        Day d;
        if ((size_t)(end - at) < sizeof d) return 0;
        memcpy(&d, at, sizeof d);
        at += sizeof d;
        if (d.wide < 1 || d.wide > 8192 || d.high < 1 || d.high > 2048 || (size_t)(end - at) < (size_t)d.wide * d.high * 4) return 0;
        if (d.date == today || d.date == 0) { day = d; back = (const uint32_t *)at; return 1; }
        at += (size_t)d.wide * d.high * 4;
    }
    return 0;
}

/* The same screen in the same size has to be there. */
static int screen_fits(void)
{
    RECT r = { head.left, head.top, head.right, head.bottom };
    HMONITOR m = MonitorFromRect(&r, MONITOR_DEFAULTTONULL);
    MONITORINFO info = { .cbSize = sizeof info };
    return m && GetMonitorInfoW(m, &info) && EqualRect(&info.rcMonitor, &r);
}

static uint32_t over(uint32_t top, uint32_t under)
{
    uint32_t rest = 255 - (top >> 24), sum = 0;
    for (int s = 0; s < 32; s += 8) {
        uint32_t v = ((top >> s) & 255) + (((under >> s) & 255) * rest + 127) / 255;
        sum |= (v > 255 ? 255 : v) << s;
    }
    return sum;
}

static void write_time(void)
{
    SYSTEMTIME now;
    GetLocalTime(&now);
    memcpy(dots, back, (size_t)day.wide * day.high * 4);
    if (day.way < 0) return;
    int what[8], n = 0, hour = head.clock & 1 ? now.wHour : (now.wHour + 11) % 12 + 1;
    if (hour > 9 || head.clock & 1) what[n++] = hour / 10;
    what[n++] = hour % 10;
    what[n++] = 10; what[n++] = now.wMinute / 10; what[n++] = now.wMinute % 10;
    if (head.clock & 2) { what[n++] = 10; what[n++] = now.wSecond / 10; what[n++] = now.wSecond % 10; }
    float all = 0;
    for (int i = 0; i < n; i++) all += head.wide[what[i]];
    float x = day.x - (day.way == 1 ? all / 2 : day.way == 2 ? all : 0);
    for (int i = 0; i < n; i++, x += head.wide[what[i - 1]]) {
        const uint32_t *sign = signs + (size_t)what[i] * head.cell * head.high;
        int left = (int)floorf(x + 0.5f) - head.pad;
        for (int row = 0; row < head.high && head.cell_top + row < day.high; row++)
            for (int col = 0; col < head.cell; col++) {
                uint32_t ink = sign[row * head.cell + col];
                if (!ink || left + col < 0 || left + col >= day.wide) continue;
                uint32_t *dot = dots + (size_t)(head.cell_top + row) * day.wide + left + col;
                *dot = over(ink, *dot);
            }
    }
}

/* It slides down from the edge of the screen. */
static void show(double part)
{
    int high = (int)ceil(day.high * part);
    if (high < 1) high = 1;
    POINT at = { day.left, head.top }, from = { 0, day.high - high };
    SIZE size = { day.wide, high };
    BLENDFUNCTION blend = { AC_SRC_OVER, 0, 255, AC_SRC_ALPHA };
    UpdateLayeredWindow(window, NULL, &at, &size, dc, &from, 0, &blend, ULW_ALPHA);
}

static int make_window(HINSTANCE self)
{
    WNDCLASSW c = { .lpfnWndProc = DefWindowProcW, .hInstance = self, .lpszClassName = L"FaceNotchFirst" };
    if (!RegisterClassW(&c)) return 0;
    window = CreateWindowExW(WS_EX_LAYERED | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT, c.lpszClassName, L"FaceNotch", WS_POPUP, 0, 0, 1, 1, NULL, NULL, self, NULL);
    BITMAPINFO info = { .bmiHeader = { .biSize = sizeof(BITMAPINFOHEADER), .biWidth = day.wide, .biHeight = -day.high, .biPlanes = 1, .biBitCount = 32 } };
    dc = CreateCompatibleDC(NULL);
    HBITMAP map = CreateDIBSection(dc, &info, DIB_RGB_COLORS, (void **)&dots, NULL, 0);
    if (!window || !dc || !map) return 0;
    SelectObject(dc, map);
    return 1;
}

static int there(void)
{
    HWND w = FindWindowW(L"FaceUnlockNotch", NULL);
    return w && IsWindowVisible(w);
}

/* Switched off in Windows' own list of startup apps. */
static int refused(void)
{
    BYTE value[64];
    DWORD size = sizeof value;
    return RegGetValueW(HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\Run", L"FaceNotch", RRF_RT_REG_BINARY, NULL, value, &size) == ERROR_SUCCESS && size && value[0] & 1;
}

/* On a thread of its own, because Windows may check the whole program for viruses before this returns. */
static DWORD WINAPI start_notch(void *made)
{
    wchar_t notch[MAX_PATH + 32];
    swprintf(notch, MAX_PATH + 32, L"%lsFaceUnlockNotch.exe", here);
    STARTUPINFOW info = { .cb = sizeof info };
    PROCESS_INFORMATION p;
    if (!CreateProcessW(notch, NULL, NULL, NULL, FALSE, 0, NULL, here, &info, &p)) return 1;
    CloseHandle(p.hThread);
    InterlockedExchangePointer((void **)made, p.hProcess);
    return 0;
}

int WINAPI wWinMain(HINSTANCE self, HINSTANCE before, PWSTR line, int how)
{
    (void)before; (void)line; (void)how;
    if (refused()) return 0;
    DWORD n = GetModuleFileNameW(NULL, here, MAX_PATH);
    if (!n || n >= MAX_PATH) return 1;
    wcsrchr(here, L'\\')[1] = 0;
    if (FindWindowW(L"FaceUnlockNotch", NULL)) return 0;

    if (FAILED(SHGetFolderPathW(NULL, CSIDL_APPDATA, NULL, 0, folder)) || wcslen(folder) > MAX_PATH - 32) folder[0] = 0;
    else wcscat(folder, L"\\FaceUnlock\\");
    int picture = folder[0] && read_picture() && screen_fits() && make_window(self);
    ULONGLONG from = GetTickCount64();
    static HANDLE notch;
    HANDLE starting = CreateThread(NULL, 0, start_notch, &notch, 0, NULL);
    if (!starting) return 1;
    if (picture) {
        BOOL moves = TRUE;
        SystemParametersInfoW(SPI_GETCLIENTAREAANIMATION, 0, &moves, 0);
        write_time();
        show(moves ? 0.02 : 1);
        ShowWindow(window, SW_SHOWNOACTIVATE);
        start_reading();
        for (double t; moves && (t = (GetTickCount64() - from) / 320.0) < 1; Sleep(8)) show(1 - pow(1 - t, 3));
        show(1);
    } else start_reading();
    /* Until the notch is on screen, has ended, or takes far too long. */
    for (ULONGLONG wrote = GetTickCount64(); GetTickCount64() - from < PATIENCE && !there();) {
        Sleep(30);
        DWORD ended;
        if (notch ? WaitForSingleObject(notch, 0) == WAIT_OBJECT_0 : GetExitCodeThread(starting, &ended) && ended == 1) break;
        for (MSG m; PeekMessageW(&m, NULL, 0, 0, PM_REMOVE);) DispatchMessageW(&m);
        if (picture && GetTickCount64() - wrote >= 250) { wrote = GetTickCount64(); write_time(); show(1); }
    }
    if (picture) { Sleep(50); DestroyWindow(window); } /* the notch lies over it by now */
    return 0;
}
