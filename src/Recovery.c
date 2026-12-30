// Win32-only guard. The idle path needs just Kernel32, without a C runtime.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>

static BOOL same_image(HANDLE process, const WCHAR *expected)
{
    WCHAR actual[MAX_PATH];
    DWORD size = MAX_PATH;
    return QueryFullProcessImageNameW(process, 0, actual, &size) &&
           CompareStringOrdinal(actual, size, expected, -1, TRUE) == CSTR_EQUAL;
}

// Explorer may already have restarted. Only undo a change to the exact
// desktop list that still bears this session's volatile window property.
static void restore_icons(const WCHAR *owner)
{
    HMODULE user = LoadLibraryExW(L"user32.dll", NULL, LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!user) return;
    HWND (WINAPI *shell)(void) = (void *)GetProcAddress(user, "GetShellWindow");
    HWND (WINAPI *find)(HWND,HWND,LPCWSTR,LPCWSTR) = (void *)GetProcAddress(user, "FindWindowExW");
    DWORD (WINAPI *pid_of)(HWND,LPDWORD) = (void *)GetProcAddress(user, "GetWindowThreadProcessId");
    HANDLE (WINAPI *prop)(HWND,LPCWSTR) = (void *)GetProcAddress(user, "GetPropW");
    HANDLE (WINAPI *remove)(HWND,LPCWSTR) = (void *)GetProcAddress(user, "RemovePropW");
    BOOL (WINAPI *show)(HWND,int) = (void *)GetProcAddress(user, "ShowWindowAsync");
    if (!shell || !find || !pid_of || !prop || !remove || !show) return;
    HWND root = shell(), worker = NULL;
    DWORD pid, current;
    if (!root || !pid_of(root, &pid) || !pid) return;
    WCHAR key[64];
    lstrcpyW(key, L"LumaDock.Icons.");
    lstrcatW(key, owner);
    for (; root; root = worker = find(NULL, worker, L"WorkerW", NULL)) {
        if (!pid_of(root, &current) || current != pid) continue;
        HWND view = find(root, NULL, L"SHELLDLL_DefView", NULL);
        if (!view || !pid_of(view, &current) || current != pid) continue;
        HWND list = find(view, NULL, L"SysListView32", NULL);
        if (!list || !pid_of(list, &current) || current != pid || !prop(list, key)) continue;
        HMODULE sh = LoadLibraryExW(L"shell32.dll", NULL, LOAD_LIBRARY_SEARCH_SYSTEM32);
        void (WINAPI *settings)(DWORD *,DWORD) = sh ? (void *)GetProcAddress(sh, "SHGetSettings") : NULL;
        DWORD flags = 0;
        if (settings) settings(&flags, 0x4000); // SSF_HIDEICONS
        if ((flags & 0x1000) || show(list, SW_SHOWNA)) remove(list, key);
        return;
    }
}

static BOOL restore_bar(void)
{
    // Load system User32 only if the parent died with its own marker present.
    HMODULE user = LoadLibraryExW(L"user32.dll", NULL, LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!user) return FALSE;
    HWND (WINAPI *find)(LPCWSTR,LPCWSTR) = (void *)GetProcAddress(user, "FindWindowW");
    BOOL (WINAPI *visible)(HWND) = (void *)GetProcAddress(user, "IsWindowVisible");
    DWORD (WINAPI *pid_of)(HWND,LPDWORD) = (void *)GetProcAddress(user, "GetWindowThreadProcessId");
    BOOL (WINAPI *show)(HWND,int) = (void *)GetProcAddress(user, "ShowWindowAsync");
    if (!find || !visible || !pid_of || !show) return FALSE;

    HWND bar = find(L"Shell_TrayWnd", NULL);
    if (!bar || visible(bar)) return TRUE;
    WCHAR path[MAX_PATH];
    UINT n = GetWindowsDirectoryW(path, MAX_PATH);
    DWORD pid;
    if (!n || n >= MAX_PATH - 14 || !pid_of(bar, &pid)) return FALSE;
    lstrcatW(path, L"\\explorer.exe");
    HANDLE explorer = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid);
    if (!explorer) return FALSE;
    BOOL verified = same_image(explorer, path);
    CloseHandle(explorer);
    if (!verified || find(L"Shell_TrayWnd", NULL) != bar) return FALSE;
    show(bar, SW_SHOWNA);
    for (int i = 0; i < 12 && !visible(bar); ++i) Sleep(15);
    return visible(bar);
}

static void restore(const WCHAR *path, const WCHAR *owner)
{
    // Hold the marker while checking and removing it to avoid deleting a replacement.
    HANDLE marker = CreateFileW(path, GENERIC_READ | DELETE, FILE_SHARE_READ, NULL,
                                OPEN_EXISTING, FILE_FLAG_OPEN_REPARSE_POINT, NULL);
    if (marker == INVALID_HANDLE_VALUE) return;
    char data[33];
    DWORD n;
    if (ReadFile(marker, data, sizeof data, &n, NULL) && n == 32) {
        DWORD i = 0;
        while (i < n && data[i] == owner[i]) ++i;
        if (i == n && restore_bar()) {
            FILE_DISPOSITION_INFO remove = { TRUE };
            SetFileInformationByHandle(marker, FileDispositionInfo, &remove, sizeof remove);
        }
    }
    CloseHandle(marker);
}

static DWORD run(void)
{
    // Process.Start appends: <decimal PID> <32 lowercase hex digits>.
    const WCHAR *p = GetCommandLineW();
    WCHAR delimiter = *p == '"' ? *p++ : ' ';
    while (*p && *p != delimiter) ++p;
    if (*p == '"') ++p;
    if (*p++ != ' ') return 1;
    ULONGLONG pid = 0;
    while (*p >= '0' && *p <= '9') {
        pid = pid * 10 + (*p++ - '0');
        if (pid > MAXDWORD) return 1;
    }
    if (!pid || *p++ != ' ' || lstrlenW(p) != 32) return 1;
    for (int i = 0; i < 32; ++i)
        if (!(p[i] >= '0' && p[i] <= '9') && !(p[i] >= 'a' && p[i] <= 'f')) return 1;

    WCHAR path[MAX_PATH];
    DWORD n = GetModuleFileNameW(NULL, path, MAX_PATH);
    if (!n || n >= MAX_PATH) return 2;
    while (n && path[n-1] != '\\') --n;
    if (!n || n >= MAX_PATH - 13) return 2;
    lstrcpyW(path + n, L"LumaDock.exe");
    HANDLE parent = OpenProcess(SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION, FALSE, (DWORD)pid);
    if (!parent || !same_image(parent, path)) return 2;
    n = GetEnvironmentVariableW(L"LOCALAPPDATA", path, MAX_PATH);
    if (!n || n >= MAX_PATH - 26) return 2;
    lstrcatW(path, L"\\LumaDock\\taskbar.hidden");

    WCHAR name[64];
    lstrcpyW(name, L"Local\\LumaDock.Ready2.");
    lstrcatW(name, p);
    HANDLE ready = OpenEventW(EVENT_MODIFY_STATE, FALSE, name);
    if (!ready || !SetEvent(ready)) return 3;
    CloseHandle(ready);
    if (WaitForSingleObject(parent, INFINITE) == WAIT_OBJECT_0) {
        restore_icons(p);
        restore(path, p);
    }
    CloseHandle(parent);
    return 0;
}

// The Zig PE linker expects the standard Windows TLS index even with no CRT.
DWORD _tls_index;
void WINAPI wWinMainCRTStartup(void)
{
    ExitProcess(run());
}
