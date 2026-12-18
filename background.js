// Toggles Esi's Roblox Manager as a floating overlay right inside the active Roblox tab.
// Falls back to opening app.html in a tab if the user isn't currently on roblox.com.

let appTabId = null;

function isRobloxUrl(url) {
  return typeof url === "string" && /^https:\/\/([^/]+\.)?roblox\.com\//i.test(url);
}

async function openStandaloneTab() {
  const url = browser.runtime.getURL("app.html");

  if (appTabId !== null) {
    try {
      const existing = await browser.tabs.get(appTabId);
      if (existing && existing.url && existing.url.startsWith(url)) {
        await browser.tabs.update(appTabId, { active: true });
        if (existing.windowId !== undefined) {
          await browser.windows.update(existing.windowId, { focused: true });
        }
        return;
      }
    } catch {
      appTabId = null;
    }
  }

  const tab = await browser.tabs.create({ url });
  appTabId = tab.id;
}

async function toggleInTab(tab) {
  if (!tab || !tab.id || !isRobloxUrl(tab.url)) {
    await openStandaloneTab();
    return;
  }

  try {
    await browser.tabs.sendMessage(tab.id, { action: "toggle_overlay" });
  } catch {
    // Content script might not be injected yet if the tab was already open before install/reload.
    try {
      await browser.tabs.executeScript(tab.id, { file: "content-overlay.js" });
      await browser.tabs.sendMessage(tab.id, { action: "toggle_overlay" });
    } catch {
      await openStandaloneTab();
    }
  }
}

browser.browserAction.onClicked.addListener(toggleInTab);

browser.runtime.onInstalled.addListener(async () => {
  try {
    const tabs = await browser.tabs.query({ active: true, currentWindow: true });
    const active = tabs && tabs[0];
    if (active && isRobloxUrl(active.url)) {
      await toggleInTab(active);
    }
  } catch {
    // Ignore on startup if no active tab is available.
  }
});

browser.tabs.onRemoved.addListener((tabId) => {
  if (tabId === appTabId) {
    appTabId = null;
  }
});
