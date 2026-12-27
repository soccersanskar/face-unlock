// The setup's own screens, drawn like the notch: a black panel that drops from the top of the screen.
// ui.exe /current:N   asks which version; ends with 10 + N, or 0 when the person closes it.
// ui.exe /progress    shows that something is going on, until the setup that started it ends it or ends.
// ui.exe /shot:file   (with either) draws the finished panel into a .bmp and ends, for tests.
#include <windows.h>
#include <windowsx.h>
#include <tlhelp32.h>
#include <gdiplus.h>
#include <math.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>
using namespace Gdiplus;

static const wchar_t *NAMES[5] = {L"Full", L"Full, no AI features", L"Only notch", L"Only notch, no AI features", L"Only face unlock"};
static const wchar_t *ABOUT[5] = {L"The notch, face unlock and the AI features.", L"The notch and face unlock, nothing to do with AI.",
  L"No face unlock. AI features are there, switched off.", L"Just the notch. The smallest one.", L"Look at your PC and it unlocks. No notch."};

static const int WIDE = 480, EAR = 10;
static bool progress;
static int high, pick, hot = -1;  // hot: 0..4 rows, 5 Install, 6 Cancel
static double grown, speed, scale = 1;
static ULONGLONG started;
static const wchar_t *shot;

static void Round(GraphicsPath &p, REAL x, REAL y, REAL w, REAL h, REAL r) {
  p.AddArc(x, y, 2 * r, 2 * r, 180, 90); p.AddArc(x + w - 2 * r, y, 2 * r, 2 * r, 270, 90);
  p.AddArc(x + w - 2 * r, y + h - 2 * r, 2 * r, 2 * r, 0, 90); p.AddArc(x, y + h - 2 * r, 2 * r, 2 * r, 90, 90);
  p.CloseFigure();
}
// The panel: flat against the top of the screen, with the two small curves of a notch, round below.
static void Panel(GraphicsPath &p, REAL x, REAL w, REAL h, REAL r) {
  REAL e = EAR;
  p.AddArc(x - e, 0.f, 2 * e, 2 * e, 270, 90);
  p.AddArc(x + e, h - 2 * r, 2 * r, 2 * r, 180, -90);
  p.AddArc(x + w - e - 2 * r, h - 2 * r, 2 * r, 2 * r, 90, -90);
  p.AddArc(x + w - e, 0.f, 2 * e, 2 * e, 180, 90);
  p.CloseFigure();
}
static void Words(Graphics &g, const wchar_t *text, REAL x, REAL y, REAL w, REAL size, bool bold, BYTE alpha, StringAlignment at = StringAlignmentNear) {
  FontFamily *family = new FontFamily(bold ? L"Segoe UI Semibold" : L"Segoe UI");
  if (!family->IsAvailable()) { delete family; family = FontFamily::GenericSansSerif()->Clone(); }
  Font font(family, size, FontStyleRegular, UnitPixel);
  SolidBrush ink(Color(alpha, 255, 255, 255));
  StringFormat format; format.SetAlignment(at); format.SetFormatFlags(StringFormatFlagsNoWrap); format.SetTrimming(StringTrimmingEllipsisCharacter);
  g.DrawString(text, -1, &font, RectF(x, y, w, size * 1.5f), &format, &ink);
  delete family;
}

static RectF Row(int i) { return RectF(28, 96 + i * 62.f, WIDE - 56.f, 56); }
static RectF Install() { return RectF(28, 96 + 5 * 62 + 14.f, WIDE - 56.f, 46); }
static RectF Cancel() { return RectF(WIDE / 2 - 50.f, 96 + 5 * 62 + 66.f, 100, 30); }

static void Draw(Graphics &g) {
  double t = grown;
  REAL w = (REAL)(190 + (WIDE - 190) * t), h = (REAL)(34 + (high - 34) * t), x = (WIDE + 2 * EAR - w) / 2;
  if (w > WIDE) { w = WIDE; x = EAR; }
  GraphicsPath shape; Panel(shape, x, w, h, (REAL)(14 + 22 * fmin(1.0, t)));
  SolidBrush black(Color(255, 0, 0, 0)); g.FillPath(&black, &shape);
  double show = (t - 0.6) / 0.4; show = show < 0 ? 0 : show > 1 ? 1 : show;
  if (show <= 0) return;
  g.SetClip(&shape);
  g.TranslateTransform((REAL)EAR, (REAL)((1 - show) * -8));
  BYTE full = (BYTE)(255 * show), soft = (BYTE)(150 * show);
  if (progress) {
    Words(g, L"Installing FaceNotch", 20, 36, WIDE - 40.f, 20, true, full, StringAlignmentCenter);
    Words(g, L"It opens by itself in a moment.", 20, 68, WIDE - 40.f, 13, false, soft, StringAlignmentCenter);
    REAL left = 120, long_ = WIDE - 240.f;
    GraphicsPath track; Round(track, left, 108, long_, 5, 2.5f);
    SolidBrush under(Color((BYTE)(36 * show), 255, 255, 255)); g.FillPath(&under, &track);
    double at = fmod((GetTickCount64() - started) / 1400.0, 1.0), ease = at * at * (3 - 2 * at);
    REAL part = 80, from = (REAL)(left - part + (long_ + part) * ease), a = from > left ? from : left, b = from + part < left + long_ ? from + part : left + long_;
    if (b - a > 5) { GraphicsPath bar; Round(bar, a, 108, b - a, 5, 2.5f); SolidBrush white(Color(full, 255, 255, 255)); g.FillPath(&white, &bar); }
    return;
  }
  Words(g, L"Which FaceNotch do you want?", 20, 30, WIDE - 40.f, 21, true, full, StringAlignmentCenter);
  Words(g, L"You can change it later by running this setup again.", 20, 62, WIDE - 40.f, 13, false, soft, StringAlignmentCenter);
  Words(g, L"Your face and password stay on this PC. Permissions can be skipped.", 20, 78, WIDE - 40.f, 12, false, soft, StringAlignmentCenter);
  for (int i = 0; i < 5; i++) {
    RectF r = Row(i);
    GraphicsPath row; Round(row, r.X, r.Y, r.Width, r.Height, 14);
    SolidBrush back(Color((BYTE)((i == pick ? 44 : hot == i ? 30 : 18) * show), 255, 255, 255)); g.FillPath(&back, &row);
    Words(g, NAMES[i], r.X + 16, r.Y + 8, r.Width - 60, 15, true, full);
    Words(g, ABOUT[i], r.X + 16, r.Y + 30, r.Width - 56, 12.5f, false, soft);
    REAL cx = r.X + r.Width - 26, cy = r.Y + r.Height / 2;
    Pen edge(Color((BYTE)(90 * show), 255, 255, 255), 1.5f);
    if (i != pick) g.DrawEllipse(&edge, cx - 9, cy - 9, 18.f, 18.f);
    else {
      SolidBrush white(Color(full, 255, 255, 255)); g.FillEllipse(&white, cx - 10, cy - 10, 20.f, 20.f);
      Pen tick(Color(full, 0, 0, 0), 2.2f); tick.SetStartCap(LineCapRound); tick.SetEndCap(LineCapRound); tick.SetLineJoin(LineJoinRound);
      PointF points[3] = {PointF(cx - 4.5f, cy), PointF(cx - 1, cy + 3.5f), PointF(cx + 5, cy - 3.5f)};
      g.DrawLines(&tick, points, 3);
    }
  }
  RectF b = Install();
  GraphicsPath button; Round(button, b.X, b.Y, b.Width, b.Height, 13);
  SolidBrush paper(Color(full, hot == 5 ? 255 : 238, hot == 5 ? 255 : 239, hot == 5 ? 255 : 242)); g.FillPath(&paper, &button);
  StringFormat middle; middle.SetAlignment(StringAlignmentCenter); middle.SetLineAlignment(StringAlignmentCenter);
  FontFamily family(L"Segoe UI"); Font bold(family.IsAvailable() ? &family : FontFamily::GenericSansSerif(), 15.5f, FontStyleBold, UnitPixel);
  SolidBrush ink(Color(full, 0, 0, 0)); g.DrawString(L"Install", -1, &bold, b, &middle, &ink);
  RectF c = Cancel();
  Words(g, L"Cancel", c.X, c.Y + 6, c.Width, 13.5f, false, (BYTE)((hot == 6 ? 220 : 130) * show), StringAlignmentCenter);
}

static void Paint(HWND hwnd) {
  int w = (int)((WIDE + 2 * EAR) * scale), h = (int)((high + 14) * scale);
  BITMAPINFO info = {{sizeof(BITMAPINFOHEADER), w, -h, 1, 32, BI_RGB}};
  void *bits; HDC screen = GetDC(NULL), dc = CreateCompatibleDC(screen);
  HBITMAP image = CreateDIBSection(screen, &info, DIB_RGB_COLORS, &bits, NULL, 0); HGDIOBJ old = SelectObject(dc, image);
  memset(bits, 0, (size_t)w * h * 4);
  {
    Bitmap on(w, h, w * 4, PixelFormat32bppPARGB, (BYTE *)bits);
    Graphics g(&on);
    g.SetSmoothingMode(SmoothingModeAntiAlias); g.SetTextRenderingHint(TextRenderingHintAntiAliasGridFit);
    g.ScaleTransform((REAL)scale, (REAL)scale);
    Draw(g);
  }
  if (shot) {
    BITMAPFILEHEADER file = {0x4D42, (DWORD)(sizeof file + sizeof info.bmiHeader + (size_t)w * h * 4), 0, 0, sizeof file + sizeof info.bmiHeader};
    HANDLE f = CreateFileW(shot, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL); DWORD n;
    WriteFile(f, &file, sizeof file, &n, NULL); WriteFile(f, &info.bmiHeader, sizeof info.bmiHeader, &n, NULL); WriteFile(f, bits, w * h * 4, &n, NULL);
    CloseHandle(f);
  }
  POINT from = {0, 0}, to = {(GetSystemMetrics(SM_CXSCREEN) - w) / 2, 0}; SIZE size = {w, h};
  BLENDFUNCTION blend = {AC_SRC_OVER, 0, 255, AC_SRC_ALPHA};
  UpdateLayeredWindow(hwnd, screen, &to, &size, dc, &from, 0, &blend, ULW_ALPHA);
  SelectObject(dc, old); DeleteObject(image); DeleteDC(dc); ReleaseDC(NULL, screen);
}

static int Under(LPARAM l) {
  REAL x = (REAL)(GET_X_LPARAM(l) / scale) - EAR, y = (REAL)(GET_Y_LPARAM(l) / scale);
  if (progress) return -1;
  for (int i = 0; i < 5; i++) if (Row(i).Contains(x, y)) return i;
  return Install().Contains(x, y) ? 5 : Cancel().Contains(x, y) ? 6 : -1;
}

static LRESULT CALLBACK On(HWND hwnd, UINT m, WPARAM w, LPARAM l) {
  switch (m) {
    case WM_TIMER: {
      // A spring that hardly overshoots.
      for (int i = 0; i < 4; i++) { speed += (260 * (1 - grown) - 27 * speed) * 0.004; grown += speed * 0.004; }
      bool still = fabs(1 - grown) < 0.001 && fabs(speed) < 0.01;
      if (still) grown = 1;
      if (!still || progress) Paint(hwnd);
      return 0;
    }
    case WM_MOUSEMOVE: { int u = Under(l); if (u != hot) { hot = u; Paint(hwnd); } SetCursor(LoadCursor(NULL, u < 0 ? IDC_ARROW : IDC_HAND)); return 0; }
    case WM_LBUTTONUP: {
      int u = Under(l);
      if (u >= 0 && u < 5) { pick = u; Paint(hwnd); }
      else if (u == 5) { PostQuitMessage(10 + pick); }
      else if (u == 6) PostQuitMessage(0);
      return 0;
    }
    case WM_KEYDOWN:
      if (progress) return 0;
      if (w == VK_UP || w == VK_DOWN) { pick = (pick + (w == VK_UP ? 4 : 1)) % 5; Paint(hwnd); }
      else if (w == VK_RETURN) PostQuitMessage(10 + pick);
      else if (w == VK_ESCAPE) PostQuitMessage(0);
      return 0;
    case WM_CLOSE: PostQuitMessage(0); return 0;
  }
  return DefWindowProcW(hwnd, m, w, l);
}

// The process that started this one, so that the panel never outlives a setup that failed.
static HANDLE Parent() {
  DWORD me = GetCurrentProcessId(), parent = 0;
  HANDLE all = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
  PROCESSENTRY32W p = {sizeof p};
  if (Process32FirstW(all, &p)) do if (p.th32ProcessID == me) parent = p.th32ParentProcessID; while (Process32NextW(all, &p));
  CloseHandle(all);
  return parent ? OpenProcess(SYNCHRONIZE, FALSE, parent) : NULL;
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE, LPWSTR line, int) {
  if (wcsstr(line, L"/progress")) progress = true;
  if (const wchar_t *c = wcsstr(line, L"/current:")) { pick = _wtoi(c + 9); if (pick < 0 || pick > 4) pick = 0; }
  static wchar_t path[MAX_PATH];
  if (const wchar_t *s = wcsstr(line, L"/shot:")) { wcsncpy(path, s + 6, MAX_PATH - 1); shot = path; grown = 1; }
  SetProcessDPIAware();
  HDC screen = GetDC(NULL); scale = GetDeviceCaps(screen, LOGPIXELSY) / 96.0; ReleaseDC(NULL, screen);
  high = progress ? 140 : 96 + 5 * 62 + 108;
  // On a small screen everything gets smaller rather than leaving it.
  double fit = (GetSystemMetrics(SM_CYSCREEN) - 60) / (double)high;
  if (scale > fit) scale = fit;
  ULONG_PTR token; GdiplusStartupInput input; GdiplusStartup(&token, &input, NULL);
  WNDCLASSW c = {}; c.lpfnWndProc = On; c.hInstance = instance; c.lpszClassName = L"FaceNotchSetupUI"; c.hCursor = LoadCursor(NULL, IDC_ARROW); c.hIcon = LoadIconW(instance, MAKEINTRESOURCEW(1));
  RegisterClassW(&c);
  HWND hwnd = CreateWindowExW(WS_EX_LAYERED | WS_EX_TOPMOST, c.lpszClassName, L"FaceNotch Setup", WS_POPUP, 0, 0, 1, 1, NULL, NULL, instance, NULL);
  started = GetTickCount64();
  Paint(hwnd);
  if (shot) return 0;
  ShowWindow(hwnd, SW_SHOW); SetForegroundWindow(hwnd); SetTimer(hwnd, 1, 15, NULL);
  HANDLE parent = progress ? Parent() : NULL;
  int code = 0;
  for (bool running = true; running;) {
    if (MsgWaitForMultipleObjects(parent ? 1 : 0, &parent, FALSE, INFINITE, QS_ALLINPUT) == WAIT_OBJECT_0 && parent) break;
    for (MSG m; PeekMessageW(&m, NULL, 0, 0, PM_REMOVE);) {
      if (m.message == WM_QUIT) { code = (int)m.wParam; running = false; break; }
      TranslateMessage(&m); DispatchMessageW(&m);
    }
  }
  DestroyWindow(hwnd);
  return code;
}
