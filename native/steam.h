// Copyright (c) 2026 SQR11211
// SPDX-License-Identifier: GPL-3.0-or-later
#pragma once
#include <stdbool.h>
#include <windows.h>

enum SteamState { SteamQuery = -2, SteamUnavailable, SteamAllowed, SteamBlocked, SteamBusy };
enum SteamState steam_filter(int desired);
enum SteamState steam_file(const wchar_t *path, int desired);
