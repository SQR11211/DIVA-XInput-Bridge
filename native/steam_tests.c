// Copyright (c) 2026 SQR11211
// SPDX-License-Identifier: GPL-3.0-or-later
#include "steam.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define CHECK(x)                                                                                   \
    do {                                                                                           \
        if (!(x)) {                                                                                \
            fprintf(stderr, "Steam test line %d: %s\n", __LINE__, #x);                             \
            exit(1);                                                                               \
        }                                                                                          \
    } while (0)
static wchar_t path[MAX_PATH];
static void put(const char *s) {
    FILE *f = _wfopen(path, L"wb");
    CHECK(f && fwrite(s, 1, strlen(s), f) == strlen(s) && !fclose(f));
}
static void expect(const char *s) {
    char data[1024];
    FILE *f = _wfopen(path, L"rb");
    CHECK(f && fread(data, 1, sizeof data, f) == strlen(s) && !memcmp(data, s, strlen(s)) &&
          !fclose(f));
}
#define HEAD "\"InstallConfigStore\"\r\n{\r\n"
#define KEY "\t\"controller_blacklist\"\t\t"
#define END "\r\n}\r\n"
#define NEST "\t\"Nested\" { \"controller_blacklist\" \"057e/2009\" \"x\" \"\\\"}\" }\r\n"
int main(void) {
    wchar_t dir[MAX_PATH];
    DWORD size = GetTempPathW(MAX_PATH, dir);
    CHECK(size && size < MAX_PATH - 14 && GetTempFileNameW(dir, L"dvs", 0, path));
    put(HEAD NEST "}\r\n");
    CHECK(steam_file(path, SteamQuery) == SteamAllowed);
    CHECK(steam_file(path, SteamBlocked) == SteamBlocked);
    CHECK(steam_file(path, SteamBlocked) == SteamBlocked);
    expect(HEAD NEST KEY "\"057e/2009\"" END);
    CHECK(steam_file(path, SteamQuery) == SteamBlocked);
    CHECK(steam_file(path, SteamAllowed) == SteamAllowed);
    expect(HEAD NEST KEY "\"\"" END);
    put(HEAD KEY "\"045e/028e,57E/2009,1234/5678,057e/2009\"" END);
    CHECK(steam_file(path, SteamAllowed) == SteamAllowed);
    expect(HEAD KEY "\"045e/028e,1234/5678\"" END);
    CHECK(steam_file(path, SteamBlocked) == SteamBlocked);
    expect(HEAD KEY "\"045e/028e,1234/5678,057e/2009\"" END);
    HANDLE lock = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
    CHECK(lock != INVALID_HANDLE_VALUE);
    CHECK(steam_file(path, SteamAllowed) == SteamUnavailable);
    CHECK(CloseHandle(lock));
    expect(HEAD KEY "\"045e/028e,1234/5678,057e/2009\"" END);
    const char *invalid[] = {"", HEAD KEY "\"\"", HEAD KEY "\"\"" KEY "\"\"" END, HEAD KEY "{}" END,
                             "\"Other\" {}"};
    for (unsigned i = 0; i < ARRAYSIZE(invalid); i++) {
        put(invalid[i]);
        CHECK(steam_file(path, SteamBlocked) == SteamUnavailable);
        expect(invalid[i]);
    }
    CHECK(DeleteFileW(path));
    puts("Steam filter: add, remove, duplicates, other controllers and malformed VDF passed");
    return 0;
}
