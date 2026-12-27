// Native Windows 11 File Explorer IExplorerCommand Shell Extension for Unitoy Image Resizer
// Build x64:   cl /LD /MT /O2 UnitoyShellExtension.cpp /link ole32.lib shell32.lib shlwapi.lib /OUT:Unitoy.ShellExtension.dll
#include <windows.h>
#include <shobjidl.h>
#include <shlwapi.h>
#include <string>
#include <vector>

static const CLSID CLSID_UnitoyResizeCommand =
    { 0x9b7c4a12, 0x3e81, 0x4b94, { 0xa1, 0x22, 0x77, 0x5c, 0x90, 0x11, 0xaa, 0x01 } };

static HMODULE g_hModule = nullptr;
static long g_refCount = 0;

class UnitoyResizeCommand final : public IExplorerCommand
{
    long m_ref = 1;
public:
    UnitoyResizeCommand() { InterlockedIncrement(&g_refCount); }
    ~UnitoyResizeCommand() { InterlockedDecrement(&g_refCount); }

    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** ppv) override
    {
        if (riid == IID_IUnknown || riid == IID_IExplorerCommand)
        {
            *ppv = static_cast<IExplorerCommand*>(this);
            AddRef();
            return S_OK;
        }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { return InterlockedIncrement(&m_ref); }
    ULONG STDMETHODCALLTYPE Release() override
    {
        ULONG r = InterlockedDecrement(&m_ref);
        if (r == 0) delete this;
        return r;
    }

    HRESULT STDMETHODCALLTYPE GetTitle(IShellItemArray*, LPWSTR* ppszName) override
    {
        return SHStrDupW(L"Resize with Unitoy", ppszName);
    }
    HRESULT STDMETHODCALLTYPE GetIcon(IShellItemArray*, LPWSTR* ppszIcon) override
    {
        wchar_t path[MAX_PATH]{};
        GetModuleFileNameW(g_hModule, path, MAX_PATH);
        PathRemoveFileSpecW(path);
        std::wstring exe = std::wstring(path) + L"\\Unitoy.App.exe,0";
        return SHStrDupW(exe.c_str(), ppszIcon);
    }
    HRESULT STDMETHODCALLTYPE GetToolTip(IShellItemArray*, LPWSTR* ppszInfotip) override
    {
        return SHStrDupW(L"Batch resize selected images with Unitoy", ppszInfotip);
    }
    HRESULT STDMETHODCALLTYPE GetCanonicalName(GUID* pguidCommandName) override
    {
        *pguidCommandName = CLSID_UnitoyResizeCommand;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE GetState(IShellItemArray*, BOOL, EXPCMDSTATE* pCmdState) override
    {
        *pCmdState = ECS_ENABLED;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE Invoke(IShellItemArray* psiItemArray, IBindCtx*) override
    {
        if (!psiItemArray) return S_OK;
        DWORD count = 0;
        psiItemArray->GetCount(&count);
        std::wstring args = L"--resize";
        for (DWORD i = 0; i < count; ++i)
        {
            IShellItem* item = nullptr;
            if (SUCCEEDED(psiItemArray->GetItemAt(i, &item)))
            {
                PWSTR path = nullptr;
                if (SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &path)))
                {
                    args += L" \"";
                    args += path;
                    args += L"\"";
                    CoTaskMemFree(path);
                }
                item->Release();
            }
        }
        wchar_t dir[MAX_PATH]{};
        GetModuleFileNameW(g_hModule, dir, MAX_PATH);
        PathRemoveFileSpecW(dir);
        std::wstring exe = std::wstring(dir) + L"\\Unitoy.App.exe";
        ShellExecuteW(nullptr, L"open", exe.c_str(), args.c_str(), dir, SW_SHOWNORMAL);
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE GetFlags(EXPCMDFLAGS* pFlags) override
    {
        *pFlags = ECF_DEFAULT;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE EnumSubCommands(IEnumExplorerCommand** ppEnum) override
    {
        *ppEnum = nullptr;
        return E_NOTIMPL;
    }
};

class UnitoyClassFactory final : public IClassFactory
{
    long m_ref = 1;
public:
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** ppv) override
    {
        if (riid == IID_IUnknown || riid == IID_IClassFactory)
        {
            *ppv = static_cast<IClassFactory*>(this);
            AddRef();
            return S_OK;
        }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { return InterlockedIncrement(&m_ref); }
    ULONG STDMETHODCALLTYPE Release() override
    {
        ULONG r = InterlockedDecrement(&m_ref);
        if (r == 0) delete this;
        return r;
    }
    HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* pUnkOuter, REFIID riid, void** ppv) override
    {
        if (pUnkOuter) return CLASS_E_NOAGGREGATION;
        auto* cmd = new UnitoyResizeCommand();
        HRESULT hr = cmd->QueryInterface(riid, ppv);
        cmd->Release();
        return hr;
    }
    HRESULT STDMETHODCALLTYPE LockServer(BOOL fLock) override
    {
        if (fLock) InterlockedIncrement(&g_refCount);
        else InterlockedDecrement(&g_refCount);
        return S_OK;
    }
};

BOOL APIENTRY DllMain(HMODULE hModule, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH) g_hModule = hModule;
    return TRUE;
}

STDAPI DllGetClassObject(REFCLSID rclsid, REFIID riid, void** ppv)
{
    if (rclsid != CLSID_UnitoyResizeCommand) return CLASS_E_CLASSNOTAVAILABLE;
    auto* factory = new UnitoyClassFactory();
    HRESULT hr = factory->QueryInterface(riid, ppv);
    factory->Release();
    return hr;
}

STDAPI DllCanUnloadNow()
{
    return g_refCount == 0 ? S_OK : S_FALSE;
}
