#include <windows.h>
#include <dwmapi.h>
#include <d3d11.h>
#include <windows.graphics.capture.interop.h>
#include <windows.graphics.directx.direct3d11.interop.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Graphics.Capture.h>
#include <winrt/Windows.Graphics.DirectX.Direct3D11.h>
#include <array>
#include <memory>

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
    bool read(SIZE logicalSize, const POINT* points, int count, int* colors) {
        if (!available() || count < 1 || count > maxPoints) return false;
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
