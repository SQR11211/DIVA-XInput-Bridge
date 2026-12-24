// Copyright (c) 2026 SQR11211
// SPDX-License-Identifier: GPL-3.0-or-later
#define COBJMACROS
#include "gpu.h"
#include <d3d11.h>

// All COM objects belong to the UI thread. Never select a software adapter.
static ID3D11Device *device;
static ID3D11DeviceContext *context;
static IDXGISwapChain *chain;
static ID3D11Texture2D *back, *atlas, *bar;
static ID3D11RenderTargetView *barView;
static int width, height, rows;
static bool disabled, fresh;
static Color previous;
#ifdef BRIDGE_GPU_TEST
Surface *gpu_capture;
bool gpu_released(void) {
    return !device && !context && !chain && !back && !atlas && !bar && !barView;
}
// Read back the composed back buffer before Present discards its contents.
static bool capture_frame(Surface *dst) {
    if (dst->width != width || dst->height != height)
        return false;
    D3D11_TEXTURE2D_DESC desc;
    ID3D11Texture2D_GetDesc(back, &desc);
    desc.Usage = D3D11_USAGE_STAGING;
    desc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    desc.BindFlags = desc.MiscFlags = 0;
    ID3D11Texture2D *staging = NULL;
    if (FAILED(ID3D11Device_CreateTexture2D(device, &desc, NULL, &staging)))
        return false;
    ID3D11Resource *resource = (ID3D11Resource *)staging;
    ID3D11DeviceContext_CopyResource(context, resource, (ID3D11Resource *)back);
    D3D11_MAPPED_SUBRESOURCE data;
    HRESULT hr = ID3D11DeviceContext_Map(context, resource, 0, D3D11_MAP_READ, 0, &data);
    if (SUCCEEDED(hr)) {
        for (int y = 0; y < height; y++)
            memcpy(dst->pixels + y * width, (BYTE *)data.pData + (size_t)y * data.RowPitch,
                   (size_t)width * 4);
        ID3D11DeviceContext_Unmap(context, resource, 0);
    }
    ID3D11Texture2D_Release(staging);
    return SUCCEEDED(hr);
}
#endif

#define DROP(type, object)                                                                         \
    do {                                                                                           \
        if (object) {                                                                              \
            type##_Release(object);                                                                \
            object = NULL;                                                                         \
        }                                                                                          \
    } while (0)
static void release_buffers(void) {
    DROP(ID3D11Texture2D, back);
    DROP(ID3D11RenderTargetView, barView);
    DROP(ID3D11Texture2D, bar);
    DROP(ID3D11Texture2D, atlas);
    width = height = rows = 0;
}
void gpu_close(void) {
    release_buffers();
    DROP(IDXGISwapChain, chain);
    DROP(ID3D11DeviceContext, context);
    DROP(ID3D11Device, device);
}
static bool fallback(void) {
    gpu_close();
    disabled = true;
    return false;
}
bool gpu_prepare(HWND hwnd, int w, int h, int n) {
    if (disabled || w <= 0 || h <= 0 || n < h || w > 16384 || n > 16384 ||
        (int64_t)w * n > 16777216)
        return false;
    if (!device) {
        // Blit-model swap chains allow the diagnostic page's child EDIT and GDI fallback.
        DXGI_SWAP_CHAIN_DESC desc = {
            .BufferDesc = {.Width = w, .Height = h, .Format = DXGI_FORMAT_B8G8R8A8_UNORM},
            .SampleDesc = {1, 0},
            .BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT,
            .BufferCount = 1,
            .OutputWindow = hwnd,
            .Windowed = TRUE,
            .SwapEffect = DXGI_SWAP_EFFECT_DISCARD};
        if (FAILED(D3D11CreateDeviceAndSwapChain(
                NULL, D3D_DRIVER_TYPE_HARDWARE, NULL, D3D11_CREATE_DEVICE_BGRA_SUPPORT, NULL, 0,
                D3D11_SDK_VERSION, &desc, &chain, &device, NULL, &context)))
            return fallback();
        IDXGIFactory *factory = NULL;
        if (SUCCEEDED(IDXGISwapChain_GetParent(chain, &IID_IDXGIFactory, (void **)&factory))) {
            IDXGIFactory_MakeWindowAssociation(factory, hwnd, DXGI_MWA_NO_ALT_ENTER);
            IDXGIFactory_Release(factory);
        }
    }
    if (width != w || height != h) {
        bool resize = back != NULL;
        release_buffers();
        if (resize) {
            ID3D11DeviceContext_ClearState(context);
            ID3D11DeviceContext_Flush(context);
            if (FAILED(IDXGISwapChain_ResizeBuffers(chain, 1, w, h, DXGI_FORMAT_UNKNOWN, 0)))
                return fallback();
        }
        if (FAILED(IDXGISwapChain_GetBuffer(chain, 0, &IID_ID3D11Texture2D, (void **)&back)))
            return fallback();
        width = w;
        height = h;
    }
    if (rows != n) {
        DROP(ID3D11Texture2D, atlas);
        D3D11_TEXTURE2D_DESC desc = {.Width = w,
                                     .Height = n,
                                     .MipLevels = 1,
                                     .ArraySize = 1,
                                     .Format = DXGI_FORMAT_B8G8R8A8_UNORM,
                                     .SampleDesc = {1, 0}};
        if (FAILED(ID3D11Device_CreateTexture2D(device, &desc, NULL, &atlas)))
            return fallback();
        rows = n;
        fresh = true;
    }
    return true;
}
static void copy_area(ID3D11Texture2D *src, int x, int y, int w, int h, int dx, int dy) {
    D3D11_BOX area = {x, y, 0, x + w, y + h, 1};
    ID3D11DeviceContext_CopySubresourceRegion(context, (ID3D11Resource *)back, 0, dx, dy, 0,
                                              (ID3D11Resource *)src, 0, &area);
}
bool gpu_present(const Surface *s, RECT r, int left, int right, int offset, const RECT *thumb,
                 Color color) {
    if (!atlas || s->width != width || s->height != rows || left < 0 || right <= left ||
        right > width || offset < 0 || offset > rows - height)
        return fallback();
    RECT bounds = {0, 0, width, rows};
    if (fresh)
        r = bounds;
    if (IntersectRect(&r, &bounds, &r)) {
        GdiFlush();
        D3D11_BOX area = {r.left, r.top, 0, r.right, r.bottom, 1};
        ID3D11DeviceContext_UpdateSubresource(context, (ID3D11Resource *)atlas, 0, &area,
                                              s->pixels + r.top * width + r.left, width * 4, 0);
        fresh = false;
    }
    if (!offset)
        copy_area(atlas, 0, 0, width, height, 0, 0);
    else {
        copy_area(atlas, 0, 0, left, height, 0, 0);
        copy_area(atlas, left, offset, right - left, height, left, 0);
        copy_area(atlas, right, 0, width - right, height, right, 0);
    }
    if (thumb) {
        int w = thumb->right - thumb->left, h = thumb->bottom - thumb->top;
        if (w <= 0 || w > 128 || h <= 0 || thumb->top < 0 || thumb->bottom > height ||
            thumb->left < right || thumb->right > width)
            return fallback();
        if (!bar) {
            D3D11_TEXTURE2D_DESC desc = {.Width = 128,
                                         .Height = height,
                                         .MipLevels = 1,
                                         .ArraySize = 1,
                                         .Format = DXGI_FORMAT_B8G8R8A8_UNORM,
                                         .SampleDesc = {1, 0},
                                         .BindFlags = D3D11_BIND_RENDER_TARGET};
            if (FAILED(ID3D11Device_CreateTexture2D(device, &desc, NULL, &bar)) ||
                FAILED(ID3D11Device_CreateRenderTargetView(device, (ID3D11Resource *)bar, NULL,
                                                           &barView)))
                return fallback();
            previous = ~color;
        }
        if (previous != color) {
            FLOAT rgba[] = {((color >> 16) & 255) / 255.f, ((color >> 8) & 255) / 255.f,
                            (color & 255) / 255.f, 1.f};
            ID3D11DeviceContext_ClearRenderTargetView(context, barView, rgba);
            previous = color;
        }
        copy_area(bar, 0, 0, w, h, thumb->left, thumb->top);
    }
#ifdef BRIDGE_GPU_TEST
    if (gpu_capture && !capture_frame(gpu_capture))
        return fallback();
#endif
    if (FAILED(IDXGISwapChain_Present(chain, 0, 0)))
        return fallback();
    return true;
}
