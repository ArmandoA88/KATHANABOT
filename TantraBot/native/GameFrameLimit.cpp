// NVIDIA's public NVAPI DRS ABI (nvapi.h, nvapi_interface.h and
// NvApiDriverSettings.h). Resolve it from the installed x64 driver only.
// No SDK, driver installation or change to a game's rendering code is required.
#include <windows.h>
#include <algorithm>
#include <cstdint>
#include <set>
#include <string>

namespace {
using Handle = void*;
using U32 = uint32_t;
using Query = void* (__cdecl *)(U32);
constexpr int unavailable = -10001, protectedProfile = -10002, verificationFailed = -10003;
constexpr int noProfile = -163, noApplication = -166;
constexpr U32 maxFrameRate = 0x10835002; // FRL_FPS_ID, DWORD, frames per second.

struct Profile {
    U32 version = sizeof(Profile) | (1u << 16);
    wchar_t name[2048]{};
    U32 gpu{}, predefined{}, apps{}, settings{};
};
struct Application {
    U32 version = sizeof(Application) | (2u << 16);
    U32 predefined{};
    wchar_t name[2048]{}, friendly[2048]{}, launcher[2048]{}, fileInFolder[2048]{};
};
struct Setting {
    U32 version = sizeof(Setting) | (1u << 16);
    wchar_t name[2048]{};
    U32 id = maxFrameRate, type{}, location{}, predefined{}, valid{};
    // The two NVDRS_SETTING_V1 unions each have room for a length and 4096 bytes.
    U32 original[1025]{}, value{}, padding[1024]{};
};
static_assert(sizeof(Profile) == 4116 && sizeof(Application) == 16392 && sizeof(Setting) == 12320);
static_assert(offsetof(Setting, value) == 8220);

struct Driver {
    HMODULE module = LoadLibraryExW(L"nvapi64.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
    Query query = module ? reinterpret_cast<Query>(GetProcAddress(module, "nvapi_QueryInterface")) : nullptr;
    Handle session{};
    bool initialized{};

    template<class... Args> int call(U32 id, Args... args) const {
        auto fn = query ? reinterpret_cast<int(__cdecl*)(Args...)>(query(id)) : nullptr;
        return fn ? fn(args...) : unavailable;
    }
    int open() {
        int result = call(0x0150e828); // Initialize
        if (result) return result;
        initialized = true;
        result = call(0x0694d52e, &session); // CreateSession
        return result ? result : call(0x375dbd6b, session); // LoadSettings
    }
    ~Driver() {
        if (session) call(0xdad9cff8, session); // DestroySession
        if (initialized) call(0xd22bdd7e); // Unload
        if (module) FreeLibrary(module);
    }
};

std::wstring normalized(std::wstring path) {
    std::replace(path.begin(), path.end(), L'\\', L'/');
    CharLowerBuffW(path.data(), static_cast<DWORD>(path.size()));
    return path;
}

bool numberedCopy(const std::wstring& exe, const std::wstring& prefix) {
    if (exe.compare(0, prefix.size(), prefix) != 0 || exe.size() <= prefix.size() + 4) return false;
    const auto digits = exe.substr(prefix.size(), exe.size() - prefix.size() - 4);
    return digits.front() != L'0' && digits.find_first_not_of(L"0123456789") == std::wstring::npos &&
           exe.compare(exe.size() - 4, 4, L".exe") == 0;
}

// One private profile for this installation. Never edit a global profile or
// take an association from another program. All changes share one DRS save.
int configure(const wchar_t* key, const wchar_t* directory, const int64_t* slots, int count, U32 fps) {
    if (!key || !*key || !directory || !*directory || count < 0 || (count && !slots) ||
        (fps && (fps < 30 || fps > 60))) return protectedProfile;
    const auto prefix = normalized(directory) + L"/htlauncher-";
    const auto name = std::wstring(L"MANCO-BOT - Imperio FPS ") + key;
    if (prefix.size() > 2020 || name.size() >= 2048) return protectedProfile;
    std::set<std::wstring> wanted;
    for (int i = 0; fps && i < count; ++i) {
        if (slots[i] <= 0) return protectedProfile;
        wanted.insert(prefix + std::to_wstring(slots[i]) + L".exe");
    }

    Driver d;
    int result = d.open();
    if (result) return result;
    auto s = d.session;
    Handle p{};
    result = d.call(0x7e4a9a0b, s, name.c_str(), &p); // FindProfileByName
    if (result == noProfile) p = nullptr;
    else if (result) return result;

    bool changed = false;
    Setting limit;
    auto pending = wanted;
    if (p) {
        Profile info;
        result = d.call(0x61cd6fd6, s, p, &info); // GetProfileInfo
        if (result) return result;
        if (info.predefined || info.settings != 1 || !info.apps ||
            d.call(0x73bf8338, s, p, maxFrameRate, &limit) || limit.location || limit.type ||
            limit.value < 30 || limit.value > 60) return protectedProfile;
        // Walk backwards so removing an obsolete slot cannot shift a later index.
        for (U32 i = info.apps; i > 0; --i) {
            Application app;
            U32 one = 1;
            result = d.call(0x7fa2173a, s, p, i - 1, &one, &app); // EnumApplications
            if (result) return result;
            const auto path = normalized(app.name);
            if (one != 1 || app.predefined || *app.launcher || *app.fileInFolder ||
                !numberedCopy(path, prefix)) return protectedProfile;
            if (pending.erase(path) || wanted.empty()) continue;
            result = d.call(0xc5ea85a1, s, p, &app); // DeleteApplicationEx
            if (result) return result;
            changed = true;
        }
    }

    for (const auto& path : pending) {
        Handle existing{};
        Application app;
        result = d.call(0xeee566b2, s, path.c_str(), &existing, &app); // FindApplicationByName
        if (!result) {
            wanted.erase(path); // Respect a user's existing driver profile.
            continue;
        }
        if (result != noApplication) return result;
        if (!p) {
            Profile profile;
            wcscpy_s(profile.name, name.c_str());
            result = d.call(0xcc176068, s, &profile, &p); // CreateProfile
            if (result) return result;
        }
        Application add;
        wcscpy_s(add.name, path.c_str());
        result = d.call(0x4347a9de, s, p, &add); // CreateApplication
        if (result) return result;
        changed = true;
    }
    if (!p) return 0;
    if (wanted.empty()) {
        result = d.call(0x17093206, s, p); // DeleteProfile, after the ownership checks above
        if (result) return result;
        changed = true;
    } else if (limit.value != fps) {
        Setting next;
        next.value = fps;
        result = d.call(0x577dd202, s, p, &next); // SetSetting
        if (result) return result;
        changed = true;
    }
    if (changed) {
        result = d.call(0xfcbc7e14, s); // SaveSettings
        if (result) return result;
        result = d.call(0x375dbd6b, s); // Reload before reporting success
        if (result) return result;
    }
    result = d.call(0x7e4a9a0b, s, name.c_str(), &p);
    if (wanted.empty()) return result == noProfile ? 0 : verificationFailed;
    Setting verified;
    if (result || d.call(0x73bf8338, s, p, maxFrameRate, &verified) ||
        verified.location || verified.type || verified.value != fps) return verificationFailed;
    for (const auto& path : wanted) {
        Handle matched{};
        Application app;
        if (d.call(0xeee566b2, s, path.c_str(), &matched, &app) || matched != p ||
            normalized(app.name) != path) return verificationFailed;
    }
    return static_cast<int>(wanted.size());
}
}

extern "C" __declspec(dllexport) int __stdcall ConfigureGameFps(
    const wchar_t* key, const wchar_t* directory, const int64_t* slots, int count, uint32_t fps) noexcept {
    try {
        return configure(key, directory, slots, count, fps);
    } catch (...) {
        return unavailable;
    }
}
