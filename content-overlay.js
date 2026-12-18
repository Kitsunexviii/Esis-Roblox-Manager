// Floating in-tab drawer overlay for Esi's Roblox Manager on roblox.com pages.
// Hosts app.html inside an extension-origin iframe so full API permissions & cookies stay intact.

(function () {
  "use strict";

  if (window.__esiRobloxManagerLoaded) return;
  window.__esiRobloxManagerLoaded = true;

  const PANEL_ID = "esi-roblox-manager-panel";
  const FAB_ID = "esi-roblox-manager-fab";

  let panelEl = null;
  let fabEl = null;
  let isOpen = false;
  let isMinimized = false;

  function createOverlay() {
    if (panelEl) return;

    const iconUrl = browser.runtime.getURL("icons/icon-96.png");
    const appUrl = browser.runtime.getURL("app.html?embedded=1");

    // Main floating panel
    panelEl = document.createElement("div");
    panelEl.id = PANEL_ID;
    Object.assign(panelEl.style, {
      position: "fixed",
      top: "16px",
      right: "16px",
      width: "min(600px, calc(100vw - 32px))",
      height: "min(820px, calc(100vh - 32px))",
      zIndex: "2147483647",
      display: "none",
      flexDirection: "column",
      background: "#0f1115",
      border: "1px solid #2b313e",
      borderRadius: "16px",
      boxShadow: "0 20px 60px rgba(0, 0, 0, 0.55)",
      overflow: "hidden",
      fontFamily: 'system-ui, -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif'
    });

    // Header bar
    const header = document.createElement("div");
    Object.assign(header.style, {
      display: "flex",
      alignItems: "center",
      justifyContent: "space-between",
      gap: "10px",
      padding: "10px 14px",
      background: "#171a21",
      borderBottom: "1px solid #2b313e",
      userSelect: "none",
      flexShrink: "0"
    });

    const titleWrap = document.createElement("div");
    Object.assign(titleWrap.style, {
      display: "flex",
      alignItems: "center",
      gap: "10px",
      minWidth: "0"
    });

    const icon = document.createElement("img");
    icon.src = iconUrl;
    icon.alt = "";
    Object.assign(icon.style, {
      width: "26px",
      height: "26px",
      borderRadius: "7px",
      objectFit: "cover",
      flexShrink: "0"
    });

    const title = document.createElement("span");
    title.textContent = "Esi's Roblox Manager";
    Object.assign(title.style, {
      color: "#f4f5f7",
      fontSize: "14px",
      fontWeight: "700",
      whiteSpace: "nowrap",
      overflow: "hidden",
      textOverflow: "ellipsis"
    });

    titleWrap.appendChild(icon);
    titleWrap.appendChild(title);

    const btnWrap = document.createElement("div");
    Object.assign(btnWrap.style, {
      display: "flex",
      alignItems: "center",
      gap: "6px"
    });

    const makeHeaderBtn = (text, label, onClick) => {
      const btn = document.createElement("button");
      btn.type = "button";
      btn.textContent = text;
      btn.title = label;
      btn.setAttribute("aria-label", label);
      Object.assign(btn.style, {
        width: "28px",
        height: "28px",
        borderRadius: "8px",
        border: "1px solid #2b313e",
        background: "#1e222b",
        color: "#f4f5f7",
        fontSize: "16px",
        lineHeight: "1",
        cursor: "pointer",
        display: "inline-flex",
        alignItems: "center",
        justifyContent: "center",
        padding: "0"
      });
      btn.addEventListener("mouseenter", () => {
        btn.style.background = "#2a303d";
      });
      btn.addEventListener("mouseleave", () => {
        btn.style.background = "#1e222b";
      });
      btn.addEventListener("click", onClick);
      return btn;
    };

    const minBtn = makeHeaderBtn("−", "Minimize", minimizeOverlay);
    const closeBtn = makeHeaderBtn("×", "Hide", hideOverlay);

    btnWrap.appendChild(minBtn);
    btnWrap.appendChild(closeBtn);
    header.appendChild(titleWrap);
    header.appendChild(btnWrap);

    // Embedded extension iframe
    const iframe = document.createElement("iframe");
    iframe.src = appUrl;
    iframe.title = "Esi's Roblox Manager";
    Object.assign(iframe.style, {
      width: "100%",
      flex: "1",
      border: "none",
      background: "#0f1115"
    });

    panelEl.appendChild(header);
    panelEl.appendChild(iframe);
    document.documentElement.appendChild(panelEl);

    // Minimized corner pill
    fabEl = document.createElement("button");
    fabEl.id = FAB_ID;
    fabEl.type = "button";
    fabEl.title = "Open Esi's Roblox Manager";
    Object.assign(fabEl.style, {
      position: "fixed",
      right: "18px",
      bottom: "18px",
      zIndex: "2147483647",
      display: "none",
      alignItems: "center",
      gap: "8px",
      padding: "8px 14px 8px 8px",
      borderRadius: "999px",
      border: "1px solid #2b313e",
      background: "#171a21",
      color: "#f4f5f7",
      fontSize: "13px",
      fontWeight: "600",
      boxShadow: "0 12px 32px rgba(0, 0, 0, 0.45)",
      cursor: "pointer",
      fontFamily: 'system-ui, -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif'
    });

    const fabIcon = document.createElement("img");
    fabIcon.src = iconUrl;
    fabIcon.alt = "";
    Object.assign(fabIcon.style, {
      width: "26px",
      height: "26px",
      borderRadius: "50%",
      objectFit: "cover"
    });

    const fabText = document.createElement("span");
    fabText.textContent = "Esi's Manager";

    fabEl.appendChild(fabIcon);
    fabEl.appendChild(fabText);
    fabEl.addEventListener("click", openOverlay);
    document.documentElement.appendChild(fabEl);
  }

  function openOverlay() {
    createOverlay();
    isOpen = true;
    isMinimized = false;
    panelEl.style.display = "flex";
    fabEl.style.display = "none";
  }

  function minimizeOverlay() {
    if (!panelEl) return;
    isOpen = false;
    isMinimized = true;
    panelEl.style.display = "none";
    fabEl.style.display = "inline-flex";
  }

  function hideOverlay() {
    if (!panelEl) return;
    isOpen = false;
    isMinimized = false;
    panelEl.style.display = "none";
    fabEl.style.display = "none";
  }

  function toggleOverlay() {
    if (!panelEl || (!isOpen && !isMinimized) || isMinimized) {
      openOverlay();
    } else {
      hideOverlay();
    }
  }

  browser.runtime.onMessage.addListener((msg) => {
    if (msg && msg.action === "toggle_overlay") {
      toggleOverlay();
    } else if (msg && msg.action === "open_overlay") {
      openOverlay();
    }
  });
})();
