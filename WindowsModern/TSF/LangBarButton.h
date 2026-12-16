//
// LangBarButton.h
// Windows 11 taskbar system tray input mode indicator (GUID_LBI_INPUTMODE) & context menu.
//

#pragma once

#include "PopupMenuBuilder.h"

#include <msctf.h>
#include <string>
#include <vector>

namespace KeyKeyWin {

class KeyKeyTextService;

class KeyKeyLangBarButton final : public ITfLangBarItemButton, public ITfSource {
public:
    explicit KeyKeyLangBarButton(KeyKeyTextService* owner);
    ~KeyKeyLangBarButton();

    void notifyUpdate();
    void detachOwner();
    KeyKeyPopupMenuSnapshot captureMenuSnapshot() const;
    HMENU buildWin32PopupMenu(bool includeMiniMode = false, bool includeInputMethods = true) const;
    HMENU buildInputMethodPopupMenu() const;
    HRESULT executeMenuCommand(UINT wID);
    static bool IsPreferencesLaunchMenuId(UINT wID);

    // IUnknown
    STDMETHODIMP QueryInterface(REFIID riid, void** ppvObj) override;
    STDMETHODIMP_(ULONG) AddRef() override;
    STDMETHODIMP_(ULONG) Release() override;

    // ITfLangBarItem
    STDMETHODIMP GetInfo(TF_LANGBARITEMINFO* pInfo) override;
    STDMETHODIMP GetStatus(DWORD* pdwStatus) override;
    STDMETHODIMP Show(BOOL fShow) override;
    STDMETHODIMP GetTooltipString(BSTR* pbstrToolTip) override;

    // ITfLangBarItemButton
    STDMETHODIMP OnClick(TfLBIClick click, POINT pt, const RECT* prcArea) override;
    STDMETHODIMP InitMenu(ITfMenu* pMenu) override;
    STDMETHODIMP OnMenuSelect(UINT wID) override;
    STDMETHODIMP GetIcon(HICON* phIcon) override;
    STDMETHODIMP GetText(BSTR* pbstrText) override;

    // ITfSource
    STDMETHODIMP AdviseSink(REFIID riid, IUnknown* punk, DWORD* pdwCookie) override;
    STDMETHODIMP UnadviseSink(DWORD dwCookie) override;

    static HICON CreateModeGlyphIcon(const std::wstring& glyph, bool lightTaskbar);
    static HICON CreateModeGlyphIconForSize(const std::wstring& glyph, bool lightTaskbar, int iconSizePx);

private:
    std::vector<KeyKeyPopupMenuEntrySpec> buildMenuSpecs(bool includeMiniMode = false, bool includeInputMethods = true) const;

    volatile LONG m_refCount;
    KeyKeyTextService* m_owner;
    ITfLangBarItemSink* m_sink = nullptr;
    DWORD m_sinkCookie = 1;
};

} // namespace KeyKeyWin
