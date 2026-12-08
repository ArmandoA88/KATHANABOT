#include <windows.h>
#include <dwmapi.h>
#include <d3d11.h>
#include <windows.graphics.capture.interop.h>
#include <windows.graphics.directx.direct3d11.interop.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Graphics.Capture.h>
#include <winrt/Windows.Graphics.DirectX.Direct3D11.h>
#include <winrt/Windows.Graphics.Imaging.h>
#include <winrt/Windows.Media.Ocr.h>
#include <winrt/Windows.Globalization.h>
#include <winrt/Windows.Storage.Streams.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <algorithm>
#include <array>
#include <memory>
#include <string_view>
#include <vector>

using namespace winrt;
using namespace winrt::Windows::Graphics::Capture;
using namespace winrt::Windows::Graphics::DirectX;
using namespace winrt::Windows::Graphics::DirectX::Direct3D11;

namespace {
constexpr int maxPoints = 405; // Five rule slots plus up to four 100-point bars.
struct Capture {
    HWND hwnd{};
    DWORD pid{};
    com_ptr<ID3D11Device> gpu;
    com_ptr<ID3D11DeviceContext> context;
    com_ptr<ID3D11Texture2D> staging;
    IDirect3DDevice device{nullptr};
    GraphicsCaptureItem item{nullptr};
    Direct3D11CaptureFramePool pool{nullptr};
    GraphicsCaptureSession session{nullptr};
    winrt::Windows::Graphics::SizeInt32 poolSize{};

    ~Capture() {
        try { if (session) session.Close(); } catch (...) {}
        try { if (pool) pool.Close(); } catch (...) {}
    }
    bool available() const {
        DWORD actual{};
        return GetWindowThreadProcessId(hwnd, &actual) && actual == pid &&
               IsWindowVisible(hwnd) && !IsIconic(hwnd);
    }
    void start() {
        auto result = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr,
            D3D11_CREATE_DEVICE_BGRA_SUPPORT, nullptr, 0, D3D11_SDK_VERSION,
            gpu.put(), nullptr, context.put());
        if (FAILED(result))
            check_hresult(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_WARP, nullptr,
                D3D11_CREATE_DEVICE_BGRA_SUPPORT, nullptr, 0, D3D11_SDK_VERSION,
                gpu.put(), nullptr, context.put()));
        com_ptr<IInspectable> inspectable;
        check_hresult(CreateDirect3D11DeviceFromDXGIDevice(gpu.as<IDXGIDevice>().get(), inspectable.put()));
        device = inspectable.as<IDirect3DDevice>();
        auto factory = get_activation_factory<GraphicsCaptureItem, IGraphicsCaptureItemInterop>();
        check_hresult(factory->CreateForWindow(hwnd, guid_of<GraphicsCaptureItem>(), put_abi(item)));
        poolSize = item.Size();
        pool = Direct3D11CaptureFramePool::CreateFreeThreaded(device,
            DirectXPixelFormat::B8G8R8A8UIntNormalized, 2, poolSize);
        session = pool.CreateCaptureSession(item);
        if (auto options = session.try_as<IGraphicsCaptureSession2>()) options.IsCursorCaptureEnabled(false);
        D3D11_TEXTURE2D_DESC desc{};
        desc.Width = maxPoints + 6; desc.Height = desc.MipLevels = desc.ArraySize = desc.SampleDesc.Count = 1;
        desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
        desc.Usage = D3D11_USAGE_STAGING; desc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        check_hresult(gpu->CreateTexture2D(&desc, nullptr, staging.put()));
        session.StartCapture();
    }
    bool read(SIZE logicalSize, const POINT* points, int count, int* colors, const RECT* crop = nullptr, DWORD* output = nullptr) {
        if (!available() || (!crop && count < 1) || count > maxPoints) return false;
        auto frame = pool.TryGetNextFrame();
        if (!frame) return false;
        if (auto newer = pool.TryGetNextFrame()) frame = std::move(newer);
        const auto size = frame.ContentSize();
        if (size.Width <= 0 || size.Height <= 0) return false;
        if (size.Width != poolSize.Width || size.Height != poolSize.Height) {
            frame.Close();
            pool.Recreate(device, DirectXPixelFormat::B8G8R8A8UIntNormalized, 2, size);
            poolSize = size;
            return false;
        }
        LARGE_INTEGER now{}, frequency{};
        QueryPerformanceCounter(&now); QueryPerformanceFrequency(&frequency);
        auto age = static_cast<double>(now.QuadPart) / frequency.QuadPart -
                   frame.SystemRelativeTime().count() / 1.0e7;
        if (age > 1.5 || age < -0.1) return false;

        // DWM frame bounds and capture textures use physical pixels. The VB
        // client coordinates may be DPI-virtualized on a second monitor.
        RECT client{}, bounds{};
        POINT origin{};
        if (!GetClientRect(hwnd, &client) || !ClientToScreen(hwnd, &origin) ||
            FAILED(DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, &bounds, sizeof(bounds)))) return false;
        auto matchesFrame = [&]() {
            return bounds.right - bounds.left == size.Width && bounds.bottom - bounds.top == size.Height;
        };
        if (!matchesFrame() && (!GetWindowRect(hwnd, &bounds) || !matchesFrame())) return false;
        const LONG x = origin.x - bounds.left, y = origin.y - bounds.top;
        if (logicalSize.cx <= 0 || logicalSize.cy <= 0 || client.right <= 0 || client.bottom <= 0 ||
            x < 0 || y < 0 || x + client.right > size.Width || y + client.bottom > size.Height) return false;

        com_ptr<ID3D11Texture2D> texture;
        check_hresult(frame.Surface().as<::Windows::Graphics::DirectX::Direct3D11::IDirect3DDxgiInterfaceAccess>()->
            GetInterface(__uuidof(ID3D11Texture2D), texture.put_void()));
        auto copy = [&](int slot, LONG px, LONG py) {
            const UINT sx = static_cast<UINT>(x + px), sy = static_cast<UINT>(y + py);
            D3D11_BOX box{sx, sy, 0, sx + 1, sy + 1, 1};
            context->CopySubresourceRegion(staging.get(), 0, slot, 0, 0, texture.get(), 0, &box);
        };
        std::array<bool, maxPoints> valid{};
        for (int i = 0; i < count; ++i) {
            auto p = points[i];
            if (p.x < 0 || p.y < 0 || p.x >= logicalSize.cx || p.y >= logicalSize.cy) continue;
            valid[i] = true;
            copy(i, LONG(LONGLONG(p.x) * client.right / logicalSize.cx),
                    LONG(LONGLONG(p.y) * client.bottom / logicalSize.cy));
        }
        // Capture-blocked games can return black textures. Sample six other
        // client points before interpreting two black bars as depleted.
        for (int i = 0; i < 6; ++i)
            copy(i + count, (client.right - 1) * (1 + i % 3 * 3) / 8,
                        (client.bottom - 1) * (1 + i / 3 * 4) / 8);
        D3D11_MAPPED_SUBRESOURCE mapped{};
        check_hresult(context->Map(staging.get(), 0, D3D11_MAP_READ, 0, &mapped));
        std::array<DWORD, maxPoints + 6> pixels{};
        memcpy(pixels.data(), mapped.pData, (count + 6) * sizeof(DWORD));
        context->Unmap(staging.get(), 0);
        bool readable = false;
        for (int i = 0; i < count + 6; ++i) {
            if (i < count && !valid[i]) continue;
            if ((pixels[i] >> 24) && (pixels[i] & 0xffffff)) readable = true;
        }
        if (crop) {
            if (crop->left < 0 || crop->top < 0 || crop->right > logicalSize.cx || crop->bottom > logicalSize.cy) return false;
            const LONG w = crop->right - crop->left, h = crop->bottom - crop->top;
            if (w < 1 || h < 1 || LONGLONG(w) * h > 2048LL * 1024) return false;
            auto physical = [](LONG coordinate, LONG extent, LONG logical) { return LONG(LONGLONG(coordinate) * extent / logical); };
            const UINT left = x + physical(crop->left, client.right, logicalSize.cx);
            const UINT top = y + physical(crop->top, client.bottom, logicalSize.cy);
            const UINT right = x + physical(crop->right, client.right, logicalSize.cx);
            const UINT bottom = y + physical(crop->bottom, client.bottom, logicalSize.cy);
            if (right <= left || bottom <= top) return false;
            D3D11_TEXTURE2D_DESC desc{};
            staging->GetDesc(&desc);
            desc.Width = right - left; desc.Height = bottom - top;
            com_ptr<ID3D11Texture2D> region;
            check_hresult(gpu->CreateTexture2D(&desc, nullptr, region.put()));
            D3D11_BOX box{left, top, 0, right, bottom, 1};
            context->CopySubresourceRegion(region.get(), 0, 0, 0, 0, texture.get(), 0, &box);
            check_hresult(context->Map(region.get(), 0, D3D11_MAP_READ, 0, &mapped));
            for (LONG row = 0; row < h; ++row) {
                auto src = reinterpret_cast<const DWORD*>(static_cast<const BYTE*>(mapped.pData) + size_t(row * desc.Height / h) * mapped.RowPitch);
                for (LONG col = 0; col < w; ++col) {
                    auto pixel = src[col * desc.Width / w];
                    output[row * w + col] = pixel;
                    if ((pixel >> 24) && (pixel & 0xffffff)) readable = true;
                }
            }
            context->Unmap(region.get(), 0);
        }
        if (!readable || !available()) return false;
        for (int i = 0; i < count; ++i)
            if (valid[i] && (pixels[i] >> 24)) colors[i] = pixels[i] & 0xffffff;
        return true;
    }
};
}

extern "C" __declspec(dllexport) HRESULT OpenWindowPixels(HWND hwnd, DWORD pid, Capture** handle) noexcept {
    try {
        auto capture = std::make_unique<Capture>();
        capture->hwnd = hwnd; capture->pid = pid;
        if (!capture->available()) return E_HANDLE;
        capture->start();
        *handle = capture.release();
        return S_OK;
    } catch (...) { return to_hresult(); }
}
extern "C" __declspec(dllexport) HRESULT ReadWindowSampleBatch(Capture* capture, SIZE size, const POINT* points, int count, int* colors) noexcept {
    auto previous = SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    HRESULT result;
    try { result = capture->read(size, points, count, colors) ? S_OK : S_FALSE; }
    catch (...) { result = to_hresult(); }
    if (previous) SetThreadDpiAwarenessContext(previous);
    return result;
}
extern "C" __declspec(dllexport) void CloseWindowPixels(Capture* capture) noexcept { delete capture; }

extern "C" __declspec(dllexport) HRESULT ReadWindowTextArea(Capture* capture, SIZE size, RECT rect, DWORD* pixels) noexcept {
    auto previous = SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    HRESULT result;
    try { result = capture->read(size, nullptr, 0, nullptr, &rect, pixels) ? S_OK : S_FALSE; }
    catch (...) { result = to_hresult(); }
    if (previous) SetThreadDpiAwarenessContext(previous);
    return result;
}

static HRESULT recognizeText(const DWORD* pixels, int w, int h, int filters, wchar_t* output, int capacity, POINT* accept, bool knownButton = false) noexcept {
    using namespace winrt::Windows::Graphics::Imaging;
    using namespace winrt::Windows::Media::Ocr;
    try {
        if (!pixels || w < 1 || h < 1 || w > 2048 || h > 1024 || capacity < 1) return E_INVALIDARG;
        auto engine = OcrEngine::TryCreateFromUserProfileLanguages();
        if (!engine) {
            auto langs = OcrEngine::AvailableRecognizerLanguages();
            if (langs.Size()) engine = OcrEngine::TryCreateFromLanguage(langs.GetAt(0));
            if (!engine) return HRESULT_FROM_WIN32(ERROR_NOT_FOUND);
        }
        const int limit = int(OcrEngine::MaxImageDimension());
        const int scale = (std::min)({4, (limit - 16) / w, (limit - 16) / h, (w * h > 200000 ? 1 : 4)});
        if (scale < 1) return E_INVALIDARG;
        const int width = w * scale + 16, height = h * scale + 16;
        winrt::Windows::Storage::Streams::Buffer buffer(width * height);
        buffer.Length(width * height);
        auto dest = buffer.data();
        memset(dest, 255, buffer.Length());
        unsigned long long total = 0;
        auto gray = [](DWORD p) { return (77 * ((p >> 16) & 255) + 150 * ((p >> 8) & 255) + 29 * (p & 255)) >> 8; };
        // Separate yellow/orange ink from the HUD and its coloured antialiasing fringe.
        auto goldStrength = [](DWORD p) { return int((std::min)((p >> 16) & 255, (p >> 8) & 255)) - int(p & 255); };
        auto greenStrength = [](DWORD p) {
            int r = (p >> 16) & 255, g = (p >> 8) & 255, b = p & 255;
            // The warning ink is sage (#7AC475). Its blue component distinguishes it
            // from the green subpixel fringes on gold glyphs.
            if (b < 55 || std::abs(r - b) > 48) return 0;
            return g - (std::max)(r, b);
        };
        const bool gold = (filters & 1) != 0, green = (filters & 2) != 0;
        int peakGold = 0, peakGreen = 0;
        for (int i = 0; i < w*h; ++i) {
            total += gray(pixels[i]);
            if (gold) peakGold = (std::max)(peakGold, goldStrength(pixels[i]));
            if (green) peakGreen = (std::max)(peakGreen, greenStrength(pixels[i]));
        }
        const int goldThreshold = std::clamp(peakGold / 2, 30, 90);
        const int greenThreshold = std::clamp(peakGreen / 2, 24, 60);
        const bool dark = total < 128ULL * w * h;
        // Keep antialiased edges around green glyphs. Hard thresholding can
        // split strokes in small warning text even when the ink color is correct.
        std::vector<BYTE> greenMask;
        if (green && !gold && dark) {
            greenMask.resize(w*h);
            for (int y = 0; y < h; ++y) for (int x = 0; x < w; ++x) {
                if (greenStrength(pixels[y*w+x]) <= greenThreshold) continue;
                for (int j = (std::max)(0, y-1); j <= (std::min)(h-1, y+1); ++j)
                    std::fill(greenMask.begin()+j*w+(std::max)(0,x-1),
                              greenMask.begin()+j*w+(std::min)(w,x+2), BYTE{1});
            }
        }
        for (int y = 0; y < h; ++y) {
            auto row = dest + (8 + y*scale)*width + 8;
            for (int x = 0; x < w; ++x) {
                DWORD p = pixels[y*w+x];
                bool ink = (gold && goldStrength(p) > goldThreshold) || (green && greenStrength(p) > greenThreshold);
                int value = (gold || green) ? (ink ? 0 : 255) : int(dark ? 255-gray(p) : gray(p));
                if (!greenMask.empty()) value = greenMask[y*w+x] ? 255 - int(gray(p)) : 255;
                if (filters & 4) value = (std::min)({(p >> 16) & 255, (p >> 8) & 255, p & 255}) > 105 ? 0 : 255;
                if (filters & 8) {
                    // The game's gray lettering sits on a textured bronze button.
                    // Brightness alone also picks up reflections in that texture.
                    int r = (p >> 16) & 255, g = (p >> 8) & 255, b = p & 255;
                    int low = (std::min)({r, g, b});
                    value = low >= 120 && (std::max)({r, g, b}) - low < 25 ? 0 : 255;
                }
                memset(row + x*scale, value, scale);
            }
            for (int j = 1; j < scale; ++j) memcpy(row + j*width, row, w*scale);
        }
        auto bitmap = SoftwareBitmap::CreateCopyFromBuffer(buffer, BitmapPixelFormat::Gray8, width, height);
        auto result = engine.RecognizeAsync(bitmap).get();
        std::wstring text;
        int buttons = knownButton ? 1 : 0;
        for (auto const& line : result.Lines()) {
            if (!text.empty()) text += L'\n';
            text += line.Text();
            if (accept && !knownButton) for (auto const& word : line.Words()) {
                // OCR can attach the lower edge of the frame to the word ("Aceptar_").
                const auto label = word.Text();
                std::wstring_view token(label.c_str(), label.size());
                auto last = token.find_last_not_of(L"_|");
                if (last == std::wstring_view::npos || CompareStringEx(LOCALE_NAME_INVARIANT, NORM_IGNORECASE | NORM_IGNORENONSPACE,
                    token.data(), int(last + 1), L"Aceptar", 7, nullptr, nullptr, 0) != CSTR_EQUAL) continue;
                const auto box = word.BoundingRect();
                accept->x = LONG((box.X + box.Width / 2 - 8) / scale);
                accept->y = LONG((box.Y + box.Height / 2 - 8) / scale);
                ++buttons;
            }
        }
        if (accept) {
            if (buttons != 1) {
                *accept = {-1, -1};
            } else {
                // Only message lines immediately above this button can authorize a click.
                text.clear();
                for (auto const& line : result.Lines()) {
                    auto words = line.Words();
                    if (!words.Size()) continue;
                    const auto first = words.GetAt(0).BoundingRect();
                    const auto last = words.GetAt(words.Size()-1).BoundingRect();
                    const float above = accept->y - (first.Y + first.Height / 2 - 8) / scale;
                    if (above < 5 || above > 160 || (first.X-8)/scale > accept->x + 40 ||
                        (last.X + last.Width-8)/scale < accept->x - 320) continue;
                    if (!text.empty()) text += L'\n';
                    text += line.Text();
                }
            }
        }
        if (text.size() >= static_cast<unsigned>(capacity)) return HRESULT_FROM_WIN32(ERROR_INSUFFICIENT_BUFFER);
        memcpy(output, text.c_str(), (text.size()+1)*sizeof(wchar_t));
        return S_OK;
    } catch (...) { return to_hresult(); }
}

extern "C" __declspec(dllexport) HRESULT RecognizeWindowText(const DWORD* pixels, int w, int h, int filters, wchar_t* output, int capacity) noexcept {
    return recognizeText(pixels, w, h, filters, output, capacity, nullptr);
}

extern "C" __declspec(dllexport) HRESULT ReadGameDialog(const DWORD* pixels, int w, int h, wchar_t* output, int capacity, POINT* accept, int pass) noexcept {
    int filter = pass == 3 ? 8 : (pass == 1 ? 4 : 0);
    return recognizeText(pixels, w, h, filter, output, capacity, accept, pass == 2);
}
