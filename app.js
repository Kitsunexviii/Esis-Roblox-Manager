(function () {
  "use strict";

  const api = window.RobloxOutfitAPI;

  const state = {
    user: null,
    targetAsset: null,
    scannedCount: 0,
    allScannedOutfits: [], // { outfitId, name, thumbnailUrl, apiVersion, details }
    matchedOutfits: [], // { outfitId, name, thumbnailUrl, apiVersion, details, removedCount, beforeCount, afterCount, selected, status, statusMessage }
    isScanning: false,
    stopScanRequested: false,
    isApplying: false,
    stopApplyRequested: false,
    isRestoring: false,
    stopRestoreRequested: false,
    loadedBackup: null,
    logEntries: []
  };

  // DOM helpers
  const el = (id) => document.getElementById(id);

  const accountPill = el("account-pill");
  const accountText = el("account-text");
  const retryLoginBtn = el("retry-login-btn");

  const scanForm = el("scan-form");
  const assetInput = el("asset-input");
  const scanBtn = el("scan-btn");
  const stopScanBtn = el("stop-scan-btn");
  const inputError = el("input-error");

  const scanProgressWrap = el("scan-progress-wrap");
  const scanProgressLabel = el("scan-progress-label");
  const scanProgressCount = el("scan-progress-count");
  const scanProgressFill = el("scan-progress-fill");

  const resultsSection = el("results-section");
  const assetThumb = el("asset-thumb");
  const assetThumbFallback = el("asset-thumb-fallback");
  const assetName = el("asset-name");
  const assetMeta = el("asset-meta");
  const statTotal = el("stat-total");
  const statMatched = el("stat-matched");
  const statUnaffected = el("stat-unaffected");
  const noMatchesBanner = el("no-matches-banner");
  const commonItemsSection = el("common-items-section");
  const commonItemsList = el("common-items-list");
  const actionsArea = el("actions-area");

  const backupBtn = el("backup-btn");
  const testOneBtn = el("test-one-btn");
  const applyBtn = el("apply-btn");
  const stopApplyBtn = el("stop-apply-btn");
  const selectAllBtn = el("select-all-btn");
  const selectNoneBtn = el("select-none-btn");

  const applyProgressWrap = el("apply-progress-wrap");
  const applyProgressLabel = el("apply-progress-label");
  const applyProgressCount = el("apply-progress-count");
  const applyProgressFill = el("apply-progress-fill");
  const applyBanner = el("apply-banner");
  const outfitList = el("outfit-list");

  const restoreFileInput = el("restore-file-input");
  const restoreSummary = el("restore-summary");
  const restoreRunBtn = el("restore-run-btn");
  const restoreStopBtn = el("restore-stop-btn");
  const restoreBanner = el("restore-banner");

  const logCount = el("log-count");
  const logOutput = el("log-output");

  function addLog(message) {
    const time = new Date().toLocaleTimeString();
    state.logEntries.push(`[${time}] ${message}`);
    logCount.textContent = `(${state.logEntries.length})`;
    logOutput.textContent = state.logEntries.join("\n");
    logOutput.scrollTop = logOutput.scrollHeight;
  }

  function setBanner(node, type, message) {
    if (!message) {
      node.className = "alert hidden";
      node.textContent = "";
      return;
    }
    node.className = `alert alert-${type}`;
    node.textContent = message;
  }

  function updateButtons() {
    const busy = state.isScanning || state.isApplying || state.isRestoring;
    const selectedPending = state.matchedOutfits.filter(
      (o) => o.selected && o.status !== "verified"
    );

    scanBtn.disabled = busy || !state.user;
    assetInput.disabled = busy;
    backupBtn.disabled = state.matchedOutfits.length === 0;
    testOneBtn.disabled = busy || selectedPending.length === 0;
    applyBtn.disabled = busy || selectedPending.length === 0;
    applyBtn.textContent = `Remove from Selected (${selectedPending.length})`;
    selectAllBtn.disabled = busy;
    selectNoneBtn.disabled = busy;
    restoreRunBtn.disabled = busy || !state.loadedBackup || !state.user;
  }

  async function checkLogin() {
    accountPill.className = "account-pill loading";
    accountText.textContent = "Checking Roblox login...";
    retryLoginBtn.classList.add("hidden");

    try {
      const user = await api.getAuthenticatedUser();
      state.user = user;
      accountPill.className = "account-pill ok";
      accountText.textContent = `Signed in as ${user.displayName || user.name} (@${user.name})`;
      addLog(`Detected Roblox account: ${user.name} (ID ${user.id})`);
    } catch (err) {
      state.user = null;
      accountPill.className = "account-pill error";
      accountText.textContent = err.code === "UNAUTHENTICATED" ? "Not logged in to Roblox" : "Login check failed";
      retryLoginBtn.classList.remove("hidden");
      addLog(`Login check error: ${err.message}`);
    }

    updateButtons();
  }

  function renderAssetSummary() {
    if (!state.targetAsset) return;
    assetName.textContent = state.targetAsset.name;
    assetMeta.textContent = `Asset ID: ${state.targetAsset.assetId}${state.targetAsset.creatorName ? ` • By ${state.targetAsset.creatorName}` : ""}`;

    if (state.targetAsset.thumbnailUrl) {
      assetThumb.src = state.targetAsset.thumbnailUrl;
      assetThumb.classList.remove("hidden");
      assetThumbFallback.classList.add("hidden");
    } else {
      assetThumb.classList.add("hidden");
      assetThumbFallback.classList.remove("hidden");
    }

    statTotal.textContent = String(state.scannedCount);
    statMatched.textContent = String(state.matchedOutfits.length);
    statUnaffected.textContent = String(Math.max(0, state.scannedCount - state.matchedOutfits.length));
  }

  function statusBadgeInfo(item) {
    switch (item.status) {
      case "working":
        return { cls: "working", label: item.statusMessage || "Updating…" };
      case "verified":
        return { cls: "verified", label: item.statusMessage || "Removed & verified" };
      case "failed":
        return { cls: "failed", label: item.statusMessage || "Failed" };
      case "empty_warning":
        return { cls: "warn", label: item.statusMessage || "Would leave 0 items" };
      default:
        return { cls: "", label: item.afterCount === 0 ? "Will leave 0 items" : "Ready" };
    }
  }

  function renderOutfitList() {
    outfitList.textContent = "";

    for (const item of state.matchedOutfits) {
      const card = document.createElement("div");
      card.className = `outfit-item status-${item.status}`;
      card.dataset.outfitId = String(item.outfitId);

      const checkbox = document.createElement("input");
      checkbox.type = "checkbox";
      checkbox.checked = item.selected;
      checkbox.disabled = state.isApplying || state.isRestoring || item.status === "verified";
      checkbox.addEventListener("change", () => {
        item.selected = checkbox.checked;
        updateButtons();
      });

      const thumb = document.createElement("img");
      thumb.className = "outfit-thumb";
      thumb.alt = item.name;
      thumb.src = item.thumbnailUrl || "icons/icon-96.png";

      const body = document.createElement("div");
      body.className = "outfit-body";

      const title = document.createElement("div");
      title.className = "outfit-name";
      title.title = item.name;
      title.textContent = item.name;

      const sub = document.createElement("div");
      sub.className = "outfit-sub";
      const rig = api.unwrapOutfitModel(item.details).playerAvatarType || "Avatar";
      sub.textContent = `${rig} • ${item.beforeCount} → ${item.afterCount} items (ID ${item.outfitId})`;

      const badgeInfo = statusBadgeInfo(item);
      const badge = document.createElement("span");
      badge.className = `badge ${badgeInfo.cls}`;
      badge.textContent = badgeInfo.label;

      body.appendChild(title);
      body.appendChild(sub);
      body.appendChild(badge);

      card.appendChild(checkbox);
      card.appendChild(thumb);
      card.appendChild(body);
      outfitList.appendChild(card);
    }

    updateButtons();
  }

  function downloadBackup() {
    if (state.matchedOutfits.length === 0) return;

    const backup = {
      schemaVersion: 1,
      exportedAt: new Date().toISOString(),
      user: state.user ? { id: state.user.id, name: state.user.name } : null,
      removedAsset: state.targetAsset
        ? { assetId: state.targetAsset.assetId, name: state.targetAsset.name }
        : null,
      outfits: state.matchedOutfits.map((item) => ({
        outfitId: item.outfitId,
        name: item.name,
        apiVersion: item.apiVersion,
        details: item.details
      }))
    };

    const blob = new Blob([JSON.stringify(backup, null, 2)], { type: "application/json" });
    const url = URL.createObjectURL(blob);
    const stamp = new Date().toISOString().replace(/[:.]/g, "-").slice(0, 19);
    const a = document.createElement("a");
    a.href = url;
    a.download = `roblox-outfit-backup-${state.targetAsset.assetId}-${stamp}.json`;
    document.body.appendChild(a);
    a.click();
    a.remove();
    setTimeout(() => URL.revokeObjectURL(url), 5000);

    addLog(`Downloaded backup JSON for ${backup.outfits.length} outfit(s).`);
  }

  function applyFilterFromCache(assetInfo) {
    state.targetAsset = assetInfo;
    state.matchedOutfits = [];

    for (const cached of state.allScannedOutfits) {
      const preview = api.buildPayloadFromDetails(cached.details, assetInfo.assetId);
      if (preview.removedCount > 0) {
        state.matchedOutfits.push({
          outfitId: cached.outfitId,
          name: cached.name,
          thumbnailUrl: cached.thumbnailUrl,
          apiVersion: cached.apiVersion,
          details: cached.details,
          beforeCount: preview.beforeCount,
          afterCount: preview.afterCount,
          removedCount: preview.removedCount,
          selected: true,
          status: "ready",
          statusMessage: ""
        });
      }
    }

    resultsSection.classList.remove("hidden");
    renderAssetSummary();

    if (state.matchedOutfits.length === 0) {
      noMatchesBanner.classList.remove("hidden");
      actionsArea.classList.add("hidden");
      renderCommonItems(true);
    } else {
      noMatchesBanner.classList.add("hidden");
      commonItemsSection.classList.add("hidden");
      actionsArea.classList.remove("hidden");
      renderOutfitList();
    }
  }

  function renderCommonItems(showSection) {
    commonItemsList.textContent = "";
    if (!showSection || state.allScannedOutfits.length === 0) {
      commonItemsSection.classList.add("hidden");
      return;
    }

    const counts = new Map();
    for (const cached of state.allScannedOutfits) {
      const model = api.unwrapOutfitModel(cached.details);
      const assets = Array.isArray(model && model.assets) ? model.assets : [];
      const seenInOutfit = new Set();
      for (const a of assets) {
        const id = Number(a.id !== undefined ? a.id : a.assetId);
        if (!Number.isFinite(id) || seenInOutfit.has(id)) continue;
        seenInOutfit.add(id);
        const existing = counts.get(id);
        if (existing) {
          existing.count += 1;
        } else {
          counts.set(id, {
            id,
            name: a.name || `Item ${id}`,
            typeName: a.assetType && a.assetType.name ? a.assetType.name : "",
            count: 1
          });
        }
      }
    }

    const searchWords = state.targetAsset && state.targetAsset.name
      ? state.targetAsset.name.toLowerCase().split(/[^a-z0-9]+/).filter((w) => w.length >= 3)
      : [];

    const isRelevant = (item) => {
      const hay = `${item.name} ${item.typeName}`.toLowerCase();
      if (/neck|bff|chain|choker|pendant|locket/.test(hay)) return true;
      return searchWords.some((w) => hay.includes(w));
    };

    const sorted = Array.from(counts.values()).sort((a, b) => {
      const ra = isRelevant(a) ? 1 : 0;
      const rb = isRelevant(b) ? 1 : 0;
      if (ra !== rb) return rb - ra;
      return b.count - a.count;
    });

    const top = sorted.slice(0, 30);
    if (top.length === 0) {
      commonItemsSection.classList.add("hidden");
      return;
    }

    commonItemsSection.classList.remove("hidden");

    for (const item of top) {
      const btn = document.createElement("button");
      btn.type = "button";
      btn.className = `common-item-btn${isRelevant(item) ? " highlight" : ""}`;

      const left = document.createElement("div");
      left.className = "common-item-left";

      const nameEl = document.createElement("div");
      nameEl.className = "common-item-name";
      nameEl.title = item.name;
      nameEl.textContent = item.name;

      const idEl = document.createElement("div");
      idEl.className = "common-item-id";
      idEl.textContent = `ID ${item.id}${item.typeName ? ` • ${item.typeName}` : ""}`;

      const countEl = document.createElement("span");
      countEl.className = "common-item-count";
      countEl.textContent = `${item.count} outfits`;

      left.appendChild(nameEl);
      left.appendChild(idEl);
      btn.appendChild(left);
      btn.appendChild(countEl);

      btn.addEventListener("click", async () => {
        assetInput.value = String(item.id);
        addLog(`Switched target to "${item.name}" (ID ${item.id}) from scanned outfits.`);
        let info = {
          assetId: item.id,
          name: item.name,
          creatorName: item.typeName || "",
          thumbnailUrl: null
        };
        try {
          info = await api.getAssetInfo(item.id);
        } catch {
          // Keep basic info from outfit scan.
        }
        applyFilterFromCache(info);
      });

      commonItemsList.appendChild(btn);
    }
  }

  async function handleScan(event) {
    event.preventDefault();
    if (!state.user) {
      setBanner(inputError, "error", "Please log in to Roblox in Firefox first, then click Retry.");
      return;
    }

    const parsed = api.parseAssetId(assetInput.value);
    if (!parsed.ok) {
      setBanner(inputError, "error", parsed.error);
      return;
    }

    setBanner(inputError, "", "");
    setBanner(applyBanner, "", "");
    state.isScanning = true;
    state.stopScanRequested = false;
    state.allScannedOutfits = [];
    state.matchedOutfits = [];
    state.scannedCount = 0;

    scanBtn.classList.add("hidden");
    stopScanBtn.classList.remove("hidden");
    scanProgressWrap.classList.remove("hidden");
    scanProgressFill.style.width = "0%";
    scanProgressLabel.textContent = "Loading accessory info…";
    scanProgressCount.textContent = "";
    resultsSection.classList.add("hidden");
    updateButtons();

    try {
      const assetInfo = await api.getAssetInfo(parsed.assetId);
      state.targetAsset = assetInfo;
      addLog(`Target accessory: "${assetInfo.name}" (ID ${assetInfo.assetId})`);

      scanProgressLabel.textContent = "Listing your saved editable outfits…";
      const allOutfits = await api.getAllEditableOutfits(state.user.id, {
        onPage: (page, count) => {
          scanProgressLabel.textContent = `Found ${count} editable outfit(s) (page ${page})…`;
        },
        onRateLimit: (waitMs) => {
          scanProgressLabel.textContent = `Rate limited by Roblox — waiting ${Math.round(waitMs / 1000)}s…`;
          addLog(`Rate limited while listing outfits; waiting ${Math.round(waitMs / 1000)}s.`);
        }
      });

      addLog(`Found ${allOutfits.length} editable outfit(s) to scan.`);
      if (allOutfits.length === 0) {
        resultsSection.classList.remove("hidden");
        renderAssetSummary();
        noMatchesBanner.classList.remove("hidden");
        commonItemsSection.classList.add("hidden");
        actionsArea.classList.add("hidden");
        return;
      }

      const thumbMap = await api.getOutfitThumbnails(allOutfits.map((o) => o.id));
      let loggedShape = false;

      for (let i = 0; i < allOutfits.length; i++) {
        if (state.stopScanRequested) {
          addLog(`Scan stopped by user after ${i} / ${allOutfits.length} outfits.`);
          break;
        }

        const outfit = allOutfits[i];
        scanProgressLabel.textContent = `Scanning "${outfit.name}"…`;
        scanProgressCount.textContent = `${i + 1} / ${allOutfits.length}`;
        scanProgressFill.style.width = `${Math.round(((i + 1) / allOutfits.length) * 100)}%`;

        try {
          const { details, apiVersion } = await api.getOutfitDetails(outfit.id, {
            onRateLimit: (waitMs) => {
              scanProgressLabel.textContent = `Rate limited — waiting ${Math.round(waitMs / 1000)}s…`;
              addLog(`Rate limited while scanning "${outfit.name}"; waiting ${Math.round(waitMs / 1000)}s.`);
            }
          });

          if (!loggedShape) {
            loggedShape = true;
            const model = api.unwrapOutfitModel(details);
            const keys = model && typeof model === "object" ? Object.keys(model).join(", ") : String(typeof model);
            const assetLen = Array.isArray(model && model.assets) ? model.assets.length : "none";
            addLog(`Sample outfit (${apiVersion}): modelKeys=[${keys}], assets=${assetLen}`);
          }

          state.scannedCount += 1;
          const model = api.unwrapOutfitModel(details);
          state.allScannedOutfits.push({
            outfitId: outfit.id,
            name: model.name || outfit.name,
            thumbnailUrl: thumbMap.get(Number(outfit.id)) || null,
            apiVersion,
            details
          });
        } catch (err) {
          addLog(`Skipped outfit "${outfit.name}" (${outfit.id}): ${err.message}`);
        }

        // Polite spacing to stay well under Roblox rate limits.
        if (i + 1 < allOutfits.length && !state.stopScanRequested) {
          await api.sleep(280);
        }
      }

      applyFilterFromCache(assetInfo);

      addLog(`Scan complete: ${state.matchedOutfits.length} match(es) out of ${state.scannedCount} scanned outfit(s).`);
    } catch (err) {
      setBanner(inputError, "error", err.message);
      addLog(`Scan error: ${err.message}`);
    } finally {
      state.isScanning = false;
      scanBtn.classList.remove("hidden");
      stopScanBtn.classList.add("hidden");
      scanProgressWrap.classList.add("hidden");
      updateButtons();
    }
  }

  async function runRemoval(onlyOne) {
    const queue = state.matchedOutfits.filter(
      (o) => o.selected && o.status !== "verified"
    );
    if (queue.length === 0) return;

    const targets = onlyOne ? [queue[0]] : queue;

    if (!onlyOne) {
      const confirmed = window.confirm(
        `Remove "${state.targetAsset.name}" (ID ${state.targetAsset.assetId}) from ${targets.length} outfit(s)?\n\nTip: Download a backup JSON first if you haven't already.`
      );
      if (!confirmed) return;
    }

    state.isApplying = true;
    state.stopApplyRequested = false;
    setBanner(applyBanner, "", "");
    stopApplyBtn.classList.remove("hidden");
    applyProgressWrap.classList.remove("hidden");
    applyProgressFill.style.width = "0%";
    renderOutfitList();

    let verifiedCount = 0;
    let failedCount = 0;
    let abortedReason = "";

    try {
      for (let i = 0; i < targets.length; i++) {
        if (state.stopApplyRequested) {
          abortedReason = `Stopped by user after ${verifiedCount} updated outfit(s).`;
          break;
        }

        const item = targets[i];
        item.status = "working";
        item.statusMessage = "Updating…";
        applyProgressLabel.textContent = `Updating "${item.name}"…`;
        applyProgressCount.textContent = `${i + 1} / ${targets.length}`;
        applyProgressFill.style.width = `${Math.round(((i + 1) / targets.length) * 100)}%`;
        renderOutfitList();

        try {
          const { payload } = api.buildPayloadFromDetails(item.details, state.targetAsset.assetId);
          await api.patchOutfit(item.outfitId, item.apiVersion, payload, {
            onStrategySelected: (strategyId) => {
              addLog(`Using Roblox update format: ${strategyId}`);
            },
            onRateLimit: (waitMs) => {
              item.statusMessage = `Waiting ${Math.round(waitMs / 1000)}s…`;
              applyProgressLabel.textContent = `Rate limited by Roblox — waiting ${Math.round(waitMs / 1000)}s…`;
              addLog(`Rate limited on "${item.name}"; waiting ${Math.round(waitMs / 1000)}s.`);
              renderOutfitList();
            }
          });

          // Strict post-update verification
          item.statusMessage = "Verifying…";
          renderOutfitList();
          await api.sleep(250);

          const { details: afterDetails } = await api.getOutfitDetails(item.outfitId);
          const check = api.verifyOutfit(item.details, afterDetails, state.targetAsset.assetId);

          if (!check.ok) {
            item.status = "failed";
            item.statusMessage = "Verify mismatch";
            failedCount += 1;
            const detailMsg = check.issues.join(" ");
            addLog(`VERIFICATION FAILED for "${item.name}" (${item.outfitId}): ${detailMsg}`);
            abortedReason = `Paused for safety: verification detected an unexpected change on "${item.name}": ${detailMsg}`;
            renderOutfitList();
            break;
          }

          item.status = "verified";
          item.statusMessage = "Removed & verified";
          item.details = afterDetails;
          verifiedCount += 1;
          addLog(`✓ Updated & verified "${item.name}" (${item.outfitId}).`);
        } catch (err) {
          item.status = "failed";
          item.statusMessage = "Failed";
          failedCount += 1;
          addLog(`✗ Failed "${item.name}" (${item.outfitId}): ${err.message}`);

          if (onlyOne || (verifiedCount === 0 && failedCount >= 1)) {
            abortedReason = `Stopped on "${item.name}" so nothing else is touched: ${err.message}`;
            break;
          }
        }

        renderOutfitList();

        if (i + 1 < targets.length && !state.stopApplyRequested) {
          await api.sleep(550);
        }
      }

      if (abortedReason) {
        setBanner(applyBanner, "error", abortedReason);
      } else if (onlyOne) {
        setBanner(
          applyBanner,
          "success",
          `Test passed! "${targets[0].name}" was updated and verified — all other accessories, body colors, scales, and avatar type matched. You can now run the remaining outfits!`
        );
      } else if (failedCount === 0) {
        setBanner(
          applyBanner,
          "success",
          `Done! Successfully removed "${state.targetAsset.name}" from ${verifiedCount} outfit(s) and verified every one.`
        );
      } else {
        setBanner(
          applyBanner,
          "info",
          `Finished: ${verifiedCount} updated & verified, ${failedCount} failed. Check the activity log for details.`
        );
      }
    } finally {
      state.isApplying = false;
      stopApplyBtn.classList.add("hidden");
      applyProgressWrap.classList.add("hidden");
      renderOutfitList();
    }
  }

  async function handleRestoreFile(event) {
    const file = event.target.files && event.target.files[0];
    if (!file) return;

    setBanner(restoreBanner, "", "");
    try {
      const text = await file.text();
      const parsed = JSON.parse(text);
      if (!parsed || !Array.isArray(parsed.outfits) || parsed.outfits.length === 0) {
        throw new Error("This file doesn't look like a valid outfit backup created by this extension.");
      }
      state.loadedBackup = parsed;
      restoreSummary.textContent = `Loaded backup: ${parsed.outfits.length} outfit(s) from ${parsed.exportedAt ? new Date(parsed.exportedAt).toLocaleString() : file.name}`;
      restoreRunBtn.classList.remove("hidden");
      addLog(`Loaded backup file "${file.name}" (${parsed.outfits.length} outfits).`);
    } catch (err) {
      state.loadedBackup = null;
      restoreSummary.textContent = "No backup file loaded.";
      restoreRunBtn.classList.add("hidden");
      setBanner(restoreBanner, "error", err.message);
    }

    updateButtons();
  }

  async function runRestore() {
    if (!state.loadedBackup || !state.user) return;
    const outfits = state.loadedBackup.outfits;

    const confirmed = window.confirm(
      `Restore ${outfits.length} outfit(s) back to the exact state stored in your backup file?`
    );
    if (!confirmed) return;

    state.isRestoring = true;
    state.stopRestoreRequested = false;
    restoreStopBtn.classList.remove("hidden");
    setBanner(restoreBanner, "info", `Restoring 0 / ${outfits.length}…`);
    updateButtons();

    let okCount = 0;
    let failCount = 0;

    try {
      for (let i = 0; i < outfits.length; i++) {
        if (state.stopRestoreRequested) break;
        const entry = outfits[i];
        setBanner(restoreBanner, "info", `Restoring "${entry.name}" (${i + 1} / ${outfits.length})…`);

        try {
          const { payload } = api.buildPayloadFromDetails(entry.details, null);
          await api.patchOutfit(entry.outfitId, entry.apiVersion || "v4", payload, {
            onRateLimit: (waitMs) => {
              addLog(`Rate limited while restoring "${entry.name}"; waiting ${Math.round(waitMs / 1000)}s.`);
            }
          });
          okCount += 1;
          addLog(`↺ Restored "${entry.name}" (${entry.outfitId}).`);
        } catch (err) {
          failCount += 1;
          addLog(`✗ Restore failed for "${entry.name}" (${entry.outfitId}): ${err.message}`);
        }

        if (i + 1 < outfits.length && !state.stopRestoreRequested) {
          await api.sleep(550);
        }
      }

      setBanner(
        restoreBanner,
        failCount === 0 ? "success" : "info",
        `Restore complete: ${okCount} restored, ${failCount} failed.`
      );
    } finally {
      state.isRestoring = false;
      restoreStopBtn.classList.add("hidden");
      updateButtons();
    }
  }

  // Event wiring
  retryLoginBtn.addEventListener("click", checkLogin);
  scanForm.addEventListener("submit", handleScan);
  stopScanBtn.addEventListener("click", () => {
    state.stopScanRequested = true;
  });

  backupBtn.addEventListener("click", downloadBackup);
  testOneBtn.addEventListener("click", () => runRemoval(true));
  applyBtn.addEventListener("click", () => runRemoval(false));
  stopApplyBtn.addEventListener("click", () => {
    state.stopApplyRequested = true;
  });

  selectAllBtn.addEventListener("click", () => {
    for (const item of state.matchedOutfits) {
      if (item.status !== "verified") item.selected = true;
    }
    renderOutfitList();
  });

  selectNoneBtn.addEventListener("click", () => {
    for (const item of state.matchedOutfits) {
      item.selected = false;
    }
    renderOutfitList();
  });

  restoreFileInput.addEventListener("change", handleRestoreFile);
  restoreRunBtn.addEventListener("click", runRestore);
  restoreStopBtn.addEventListener("click", () => {
    state.stopRestoreRequested = true;
  });

  // Compact layout when displayed inside the Roblox tab overlay
  if (new URLSearchParams(window.location.search).get("embedded") === "1") {
    document.body.classList.add("embedded");
  }

  // Boot
  checkLogin();
})();
