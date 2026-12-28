// Copyright (c) 2026 SQR11211
// SPDX-License-Identifier: GPL-3.0-or-later
#include "steam.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <tlhelp32.h>

#define STEAM_ID "057e/2009"
#define STEAM_KEY "controller_blacklist"
enum { VdfLimit = 4 * 1024 * 1024 };

static char *skip(char *p) {
    for (;;) {
        p += strspn(p, " \r\n\t");
        if (p[0] != '/' || p[1] != '/')
            return p;
        p += strcspn(p, "\r\n");
    }
}
static char *quoted_end(char *p) {
    if (*p != '"')
        return NULL;
    for (++p; *p; p++) {
        if (*p == '"')
            return p;
        if (*p == '\\' && p[1])
            p++;
    }
    return NULL;
}
static bool equal_key(char *p, char *end, const char *key) {
    return (size_t)(end - p - 1) == strlen(key) && !_strnicmp(p + 1, key, strlen(key));
}
// Find only the top-level value. Reject ambiguous or incomplete files instead
// of serializing unrelated settings, which can include sign-in data.
static bool locate(char *data, char **begin, char **end) {
    if (!strncmp(data, "\xef\xbb\xbf", 3))
        data += 3;
    char *p = skip(data), *q = quoted_end(p);
    if (!q || !equal_key(p, q, "InstallConfigStore"))
        return false;
    p = skip(q + 1);
    if (*p != '{')
        return false;
    int depth = 1;
    for (p = skip(p + 1); *p; p = skip(q + 1)) {
        if (*p == '}') {
            if (!--depth) {
                if (!*begin)
                    *begin = *end = p;
                return !*skip(p + 1);
            }
            q = p;
            continue;
        }
        q = quoted_end(p);
        if (!q)
            return false;
        bool key = depth == 1 && equal_key(p, q, STEAM_KEY);
        p = skip(q + 1);
        if (*p == '{') {
            if (key)
                return false;
            depth++;
            q = p;
            continue;
        }
        q = quoted_end(p);
        if (!q)
            return false;
        if (key) {
            if (*begin)
                return false;
            *begin = p + 1;
            *end = q;
        }
    }
    return false;
}
static bool is_pro(const char *p, const char *end) {
    while (p < end && (*p == ' ' || *p == '\t'))
        p++;
    while (p < end && p[0] == '0')
        p++;
    while (end > p && (end[-1] == ' ' || end[-1] == '\t'))
        end--;
    return end - p == 8 && !_strnicmp(p, "57e/2009", 8);
}
static bool replace_file(const wchar_t *path, HANDLE *original, const char *data, DWORD bytes) {
    wchar_t tmp[MAX_PATH + 32];
    if (swprintf(tmp, MAX_PATH + 32, L"%ls.%lu.tmp", path, GetCurrentProcessId()) < 0)
        return false;
    HANDLE f = CreateFileW(tmp, GENERIC_WRITE, 0, NULL, CREATE_NEW, FILE_ATTRIBUTE_NORMAL, NULL);
    if (f == INVALID_HANDLE_VALUE)
        return false;
    DWORD wrote = 0;
    bool ok = WriteFile(f, data, bytes, &wrote, NULL) && wrote == bytes && FlushFileBuffers(f);
    CloseHandle(f);
    // Keep the original locked against writers until the replacement is complete.
    CloseHandle(*original);
    *original = INVALID_HANDLE_VALUE;
    if (ok && MoveFileExW(tmp, path, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH))
        return true;
    DeleteFileW(tmp);
    return false;
}
enum SteamState steam_file(const wchar_t *path, int desired) {
    if (desired != SteamQuery && desired != SteamAllowed && desired != SteamBlocked)
        return SteamUnavailable;
    enum SteamState state = SteamUnavailable;
    HANDLE f = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING,
                           FILE_ATTRIBUTE_NORMAL, NULL);
    if (f == INVALID_HANDLE_VALUE)
        return state;
    LARGE_INTEGER size;
    char *data = NULL;
    if (!GetFileSizeEx(f, &size) || size.QuadPart <= 0 || size.QuadPart > VdfLimit)
        goto done;
    DWORD n = size.LowPart, got = 0;
    data = malloc((size_t)n + 128);
    if (!data || !ReadFile(f, data, n, &got, NULL) || got != n || memchr(data, 0, n))
        goto done;
    data[n] = 0;
    char *begin = NULL, *end = NULL;
    if (!locate(data, &begin, &end))
        goto done;
    bool missing = begin == end && *end == '}', found = false;
    char *out = begin;
    for (char *p = begin; p < end;) {
        char *comma = memchr(p, ',', (size_t)(end - p));
        char *stop = comma ? comma : end;
        if (is_pro(p, stop))
            found = true;
        else if (desired == SteamAllowed && stop > p) {
            if (out != begin)
                *out++ = ',';
            memmove(out, p, (size_t)(stop - p));
            out += stop - p;
        }
        p = comma ? comma + 1 : end;
    }
    state = found ? SteamBlocked : SteamAllowed;
    if (desired == SteamQuery || state == desired)
        goto done;
    if (desired == SteamBlocked) {
        const char *line = strstr(data, "\r\n") ? "\t\"" STEAM_KEY "\"\t\t\"" STEAM_ID "\"\r\n"
                                                : "\t\"" STEAM_KEY "\"\t\t\"" STEAM_ID "\"\n";
        const char *insert = missing                          ? line
                             : begin == end || end[-1] == ',' ? STEAM_ID
                                                              : "," STEAM_ID;
        size_t len = strlen(insert);
        memmove(end + len, end, (size_t)(data + n - end));
        memcpy(end, insert, len);
        n += (DWORD)len;
    } else {
        memmove(out, end, (size_t)(data + n - end));
        n -= (DWORD)(end - out);
    }
    state = replace_file(path, &f, data, n) ? (enum SteamState)desired : SteamUnavailable;
done:
    free(data);
    if (f != INVALID_HANDLE_VALUE)
        CloseHandle(f);
    return state;
}
static bool steam_running(void) {
    HANDLE list = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
    if (list == INVALID_HANDLE_VALUE)
        return true;
    PROCESSENTRY32W entry = {.dwSize = sizeof entry};
    BOOL more = Process32FirstW(list, &entry);
    while (more && _wcsicmp(entry.szExeFile, L"steam.exe"))
        more = Process32NextW(list, &entry);
    bool busy = more || GetLastError() != ERROR_NO_MORE_FILES;
    CloseHandle(list);
    return busy;
}
enum SteamState steam_filter(int desired) {
    wchar_t path[MAX_PATH];
    DWORD bytes = sizeof path;
    const wchar_t suffix[] = L"\\config\\config.vdf";
    if (RegGetValueW(HKEY_CURRENT_USER, L"Software\\Valve\\Steam", L"SteamPath", RRF_RT_REG_SZ,
                     NULL, path, &bytes) != ERROR_SUCCESS ||
        !*path || wcslen(path) + ARRAYSIZE(suffix) > MAX_PATH)
        return SteamUnavailable;
    wcscat(path, suffix);
    if (desired != SteamQuery && steam_running())
        return SteamBusy;
    return steam_file(path, desired);
}
