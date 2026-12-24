// Copyright (c) 2026 SQR11211
// SPDX-License-Identifier: GPL-3.0-or-later
#pragma once
#include "raster.h"
#ifdef BRIDGE_GPU_TEST
bool gpu_released(void);
extern Surface *gpu_capture; // Optional readback for window tests.
#endif
bool gpu_prepare(HWND hwnd, int width, int height, int rows);
bool gpu_present(const Surface *sheet, RECT dirty, int left, int right, int offset,
                 const RECT *thumb, Color color);
void gpu_close(void);
