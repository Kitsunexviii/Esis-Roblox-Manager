// Defensive Roblox Avatar API client for Firefox extension pages.
// Uses cookies from the user's logged-in Firefox session (credentials: "include")
// and automatically handles X-CSRF-Token rotation and HTTP 429 rate-limit backoff.

(function () {
  "use strict";

  const STATE_CHANGING_METHODS = new Set(["POST", "PUT", "PATCH", "DELETE"]);
  let cachedCsrfToken = null;
  let winningPatchStrategy = null;

  function sleep(ms) {
    return new Promise((resolve) => setTimeout(resolve, ms));
  }

  function deepClone(value) {
    return value === undefined ? undefined : JSON.parse(JSON.stringify(value));
  }

  function parseAssetId(rawInput) {
    const text = String(rawInput || "").trim();
    if (!text) {
      return { ok: false, error: "Please enter an accessory ID or Roblox catalog link." };
    }

    if (/^\d+$/.test(text)) {
      const id = Number(text);
      if (!Number.isSafeInteger(id) || id <= 0) {
        return { ok: false, error: "That doesn't look like a valid numeric ID." };
      }
      return { ok: true, assetId: id };
    }

    if (/\/bundles\/(\d+)/i.test(text)) {
      return {
        ok: false,
        error: "That's a bundle link. Please enter the individual accessory's item ID (from its catalog page)."
      };
    }

    const match =
      text.match(/roblox\.com\/(?:[a-z]{2}(?:-[a-z]{2})?\/)?catalog\/(\d+)/i) ||
      text.match(/[?&]id=(\d+)/i);

    if (match) {
      const id = Number(match[1]);
      if (Number.isSafeInteger(id) && id > 0) {
        return { ok: true, assetId: id };
      }
    }

    return {
      ok: false,
      error: "Could not find an item ID. Paste a number (e.g. 123456789) or a roblox.com/catalog/... URL."
    };
  }

  async function extractErrorMessage(res) {
    try {
      const data = await res.json();
      if (data && Array.isArray(data.errors) && data.errors.length > 0) {
        return data.errors
          .map((e) => e.message || e.userFacingMessage || JSON.stringify(e))
          .join("; ");
      }
      if (data && data.message) return data.message;
      return JSON.stringify(data);
    } catch {
      try {
        const txt = await res.text();
        return txt.slice(0, 200) || `HTTP ${res.status}`;
      } catch {
        return `HTTP ${res.status}`;
      }
    }
  }

  async function fetchWithRetry(url, options = {}, hooks = {}) {
    const method = (options.method || "GET").toUpperCase();
    const needsCsrf = STATE_CHANGING_METHODS.has(method);
    let csrfRetried = false;
    let rateLimitAttempts = 0;
    let serverErrorAttempts = 0;

    while (true) {
      const headers = new Headers(options.headers || {});
      if (options.body && !headers.has("Content-Type")) {
        headers.set("Content-Type", "application/json");
      }
      if (needsCsrf && cachedCsrfToken) {
        headers.set("X-CSRF-Token", cachedCsrfToken);
      }

      const res = await fetch(url, {
        ...options,
        method,
        headers,
        credentials: "include",
        cache: "no-store"
      });

      const newToken = res.headers.get("x-csrf-token");
      if (newToken) {
        cachedCsrfToken = newToken;
      }

      if (res.status === 403 && needsCsrf && newToken && !csrfRetried) {
        csrfRetried = true;
        continue;
      }

      if (res.status === 429 && rateLimitAttempts < 4) {
        rateLimitAttempts += 1;
        const retryAfterHeader = res.headers.get("retry-after");
        const parsedAfter = retryAfterHeader ? Number(retryAfterHeader) * 1000 : 0;
        const waitMs = parsedAfter > 0 ? Math.min(parsedAfter, 60000) : Math.min(4000 * Math.pow(2, rateLimitAttempts - 1), 32000);
        if (typeof hooks.onRateLimit === "function") {
          hooks.onRateLimit(waitMs, rateLimitAttempts);
        }
        await sleep(waitMs);
        continue;
      }

      if (res.status >= 500 && res.status <= 504 && serverErrorAttempts < 2) {
        serverErrorAttempts += 1;
        await sleep(1500 * serverErrorAttempts);
        continue;
      }

      return res;
    }
  }

  async function getAuthenticatedUser() {
    const res = await fetchWithRetry("https://users.roblox.com/v1/users/authenticated");
    if (res.status === 401) {
      const err = new Error("You are not logged in to Roblox in Firefox. Log in at roblox.com and click Retry.");
      err.code = "UNAUTHENTICATED";
      throw err;
    }
    if (!res.ok) {
      throw new Error(`Could not check Roblox login (${res.status}): ${await extractErrorMessage(res)}`);
    }
    return res.json();
  }

  async function getAssetInfo(assetId) {
    const detailsRes = await fetchWithRetry(`https://economy.roblox.com/v2/assets/${assetId}/details`);
    if (!detailsRes.ok) {
      throw new Error(`Could not load item ${assetId} (${detailsRes.status}): ${await extractErrorMessage(detailsRes)}`);
    }
    const details = await detailsRes.json();

    let thumbnailUrl = null;
    try {
      const thumbRes = await fetchWithRetry(
        `https://thumbnails.roblox.com/v1/assets?assetIds=${assetId}&size=150x150&format=Png&isCircular=false`
      );
      if (thumbRes.ok) {
        const thumbData = await thumbRes.json();
        const entry = thumbData && Array.isArray(thumbData.data) ? thumbData.data[0] : null;
        if (entry && entry.state === "Completed" && entry.imageUrl) {
          thumbnailUrl = entry.imageUrl;
        }
      }
    } catch {
      // Non-fatal: thumbnail is purely visual.
    }

    return {
      assetId: Number(details.AssetId || assetId),
      name: details.Name || `Item ${assetId}`,
      assetTypeId: details.AssetTypeId,
      creatorName: details.Creator && details.Creator.Name ? details.Creator.Name : "",
      thumbnailUrl
    };
  }

  async function getAllEditableOutfits(userId, hooks = {}) {
    const outfits = [];
    const seenIds = new Set();
    const seenTokens = new Set();
    let paginationToken = null;
    let page = 0;

    while (true) {
      page += 1;
      const params = new URLSearchParams({
        itemsPerPage: "50",
        isEditable: "true"
      });
      if (paginationToken) {
        params.set("paginationToken", paginationToken);
      }

      const url = `https://avatar.roblox.com/v2/avatar/users/${userId}/outfits?${params.toString()}`;
      const res = await fetchWithRetry(url, {}, hooks);
      if (!res.ok) {
        throw new Error(`Could not list outfits (${res.status}): ${await extractErrorMessage(res)}`);
      }

      const data = await res.json();
      const batch = Array.isArray(data.data) ? data.data : [];

      for (const item of batch) {
        if (!item || seenIds.has(item.id)) continue;
        seenIds.add(item.id);
        outfits.push(item);
      }

      if (typeof hooks.onPage === "function") {
        hooks.onPage(page, outfits.length);
      }

      const nextToken = data.paginationToken || null;
      if (!nextToken || seenTokens.has(nextToken) || batch.length === 0) {
        break;
      }
      seenTokens.add(nextToken);
      paginationToken = nextToken;
      await sleep(250);
    }

    return outfits;
  }

  async function getOutfitThumbnails(outfitIds) {
    const map = new Map();
    const chunkSize = 50;

    for (let i = 0; i < outfitIds.length; i += chunkSize) {
      const chunk = outfitIds.slice(i, i + chunkSize);
      try {
        const res = await fetchWithRetry(
          `https://thumbnails.roblox.com/v1/users/outfits?userOutfitIds=${chunk.join(",")}&size=150x150&format=Png&isCircular=false`
        );
        if (res.ok) {
          const data = await res.json();
          const list = Array.isArray(data.data) ? data.data : [];
          for (const entry of list) {
            if (entry && entry.targetId && entry.imageUrl) {
              map.set(Number(entry.targetId), entry.imageUrl);
            }
          }
        }
      } catch {
        // Non-fatal: thumbnails are purely visual.
      }
      if (i + chunkSize < outfitIds.length) {
        await sleep(200);
      }
    }

    return map;
  }

  async function getOutfitDetails(outfitId, hooks = {}) {
    const v4Url = `https://avatar.roblox.com/v4/outfits/${outfitId}/details`;
    const resV4 = await fetchWithRetry(v4Url, {}, hooks);
    if (resV4.ok) {
      return { details: await resV4.json(), apiVersion: "v4" };
    }

    // Fall back to v3 only if v4 endpoint is unavailable.
    if (resV4.status === 404 || resV4.status === 405 || resV4.status === 410) {
      const v3Url = `https://avatar.roblox.com/v3/outfits/${outfitId}/details`;
      const resV3 = await fetchWithRetry(v3Url, {}, hooks);
      if (resV3.ok) {
        return { details: await resV3.json(), apiVersion: "v3" };
      }
      throw new Error(`Could not load outfit ${outfitId} (${resV3.status}): ${await extractErrorMessage(resV3)}`);
    }

    throw new Error(`Could not load outfit ${outfitId} (${resV4.status}): ${await extractErrorMessage(resV4)}`);
  }

  function unwrapOutfitModel(details) {
    if (details && typeof details === "object" && details.outfitModel && typeof details.outfitModel === "object") {
      return details.outfitModel;
    }
    return details || {};
  }

  function getAssetNumericId(asset) {
    if (!asset || typeof asset !== "object") return NaN;
    if (asset.id !== undefined) return Number(asset.id);
    if (asset.assetId !== undefined) return Number(asset.assetId);
    return NaN;
  }

  function sanitizeAssetEntry(asset) {
    const clean = { id: getAssetNumericId(asset) };
    if (asset.meta && typeof asset.meta === "object") {
      clean.meta = deepClone(asset.meta);
    }
    return clean;
  }

  function buildPayloadFromDetails(details, removeAssetId = null) {
    const model = unwrapOutfitModel(details);
    const originalAssets = Array.isArray(model.assets) ? model.assets : [];
    let removedCount = 0;

    const filteredAssets = [];
    for (const asset of originalAssets) {
      if (removeAssetId !== null && getAssetNumericId(asset) === Number(removeAssetId)) {
        removedCount += 1;
        continue;
      }
      filteredAssets.push(sanitizeAssetEntry(asset));
    }

    const payload = {
      assets: filteredAssets
    };

    if (typeof model.name === "string") {
      payload.name = model.name;
    }
    if (typeof model.playerAvatarType === "string") {
      payload.playerAvatarType = model.playerAvatarType;
    }
    if (typeof model.outfitType === "string") {
      payload.outfitType = model.outfitType;
    }
    if (model.scale && typeof model.scale === "object") {
      payload.scale = deepClone(model.scale);
    }
    if (model.scales && typeof model.scales === "object") {
      payload.scales = deepClone(model.scales);
    }
    if (model.bodyColor3s && typeof model.bodyColor3s === "object") {
      payload.bodyColor3s = deepClone(model.bodyColor3s);
    }
    if (model.bodyColors && typeof model.bodyColors === "object") {
      payload.bodyColors = deepClone(model.bodyColors);
    }

    return {
      payload,
      beforeCount: originalAssets.length,
      afterCount: filteredAssets.length,
      removedCount
    };
  }

  function buildPatchStrategies(outfitId, apiVersion, payload) {
    if (apiVersion === "v3") {
      return [
        {
          id: "v3-full",
          url: `https://avatar.roblox.com/v3/outfits/${outfitId}`,
          body: payload
        }
      ];
    }

    const v4Base = `https://avatar.roblox.com/v4/outfits/${outfitId}`;
    return [
      {
        id: "v4-query-fieldMask-assets",
        url: `${v4Base}?fieldMask=assets`,
        body: { assets: payload.assets }
      },
      {
        id: "v4-query-updateMask-assets",
        url: `${v4Base}?updateMask=assets`,
        body: { assets: payload.assets }
      },
      {
        id: "v4-query-fieldMask-outfitModel-assets",
        url: `${v4Base}?fieldMask=outfitModel.assets`,
        body: { outfitModel: { assets: payload.assets } }
      },
      {
        id: "v4-body-fieldMask-string",
        url: v4Base,
        body: { fieldMask: "assets", assets: payload.assets }
      },
      {
        id: "v4-body-fieldMask-outfitModel",
        url: v4Base,
        body: { fieldMask: "assets", outfitModel: { assets: payload.assets } }
      },
      {
        id: "v4-body-fieldMask-paths",
        url: v4Base,
        body: { fieldMask: { paths: ["assets"] }, outfitModel: { assets: payload.assets } }
      },
      {
        id: "v3-fallback-full",
        url: `https://avatar.roblox.com/v3/outfits/${outfitId}`,
        body: payload
      }
    ];
  }

  async function patchOutfit(outfitId, apiVersion, payload, hooks = {}) {
    const allStrategies = buildPatchStrategies(outfitId, apiVersion, payload);
    const ordered = winningPatchStrategy
      ? [
          ...allStrategies.filter((s) => s.id === winningPatchStrategy),
          ...allStrategies.filter((s) => s.id !== winningPatchStrategy)
        ]
      : allStrategies;

    const errors = [];

    for (const strategy of ordered) {
      const res = await fetchWithRetry(
        strategy.url,
        {
          method: "PATCH",
          body: JSON.stringify(strategy.body)
        },
        hooks
      );

      if (res.ok) {
        if (winningPatchStrategy !== strategy.id) {
          winningPatchStrategy = strategy.id;
          if (typeof hooks.onStrategySelected === "function") {
            hooks.onStrategySelected(strategy.id);
          }
        }
        try {
          return await res.json();
        } catch {
          return { success: true };
        }
      }

      const msg = await extractErrorMessage(res);
      errors.push(`[${strategy.id}] ${res.status}: ${msg}`);

      // Only try alternate payload shapes when the server explicitly rejected the format (400/404/405/410/415/422).
      const isFormatError =
        res.status === 400 ||
        res.status === 404 ||
        res.status === 405 ||
        res.status === 410 ||
        res.status === 415 ||
        res.status === 422;

      if (!isFormatError) {
        throw new Error(`Update failed (${res.status}): ${msg}`);
      }
    }

    throw new Error(`All update formats rejected: ${errors.join(" | ")}`);
  }

  function compareNumericObjects(a, b, label, issues) {
    if (!a && !b) return;
    if (!a || !b) {
      issues.push(`${label} was ${a ? "present before but missing after" : "missing before but present after"}.`);
      return;
    }
    const keys = new Set([...Object.keys(a), ...Object.keys(b)]);
    for (const key of keys) {
      const av = Number(a[key]);
      const bv = Number(b[key]);
      if (Number.isFinite(av) && Number.isFinite(bv)) {
        if (Math.abs(av - bv) > 1e-3) {
          issues.push(`${label}.${key} changed from ${av} to ${bv}.`);
        }
      } else if (a[key] !== b[key]) {
        issues.push(`${label}.${key} changed from ${String(a[key])} to ${String(b[key])}.`);
      }
    }
  }

  function compareColorObjects(a, b, label, issues) {
    if (!a && !b) return;
    if (!a || !b) {
      issues.push(`${label} was ${a ? "present before but missing after" : "missing before but present after"}.`);
      return;
    }
    const keys = new Set([...Object.keys(a), ...Object.keys(b)]);
    for (const key of keys) {
      const av = String(a[key] ?? "").toLowerCase().replace(/^#/, "");
      const bv = String(b[key] ?? "").toLowerCase().replace(/^#/, "");
      if (av !== bv) {
        issues.push(`${label}.${key} changed from "${a[key]}" to "${b[key]}".`);
      }
    }
  }

  function verifyOutfit(beforeDetails, afterDetails, removedAssetId = null) {
    const beforeModel = unwrapOutfitModel(beforeDetails);
    const afterModel = unwrapOutfitModel(afterDetails);
    const issues = [];

    const beforeIds = (Array.isArray(beforeModel.assets) ? beforeModel.assets : [])
      .map((a) => getAssetNumericId(a));
    const expectedIds = removedAssetId === null
      ? [...beforeIds]
      : beforeIds.filter((id) => id !== Number(removedAssetId));
    const afterIds = (Array.isArray(afterModel.assets) ? afterModel.assets : [])
      .map((a) => getAssetNumericId(a));

    if (removedAssetId !== null && afterIds.includes(Number(removedAssetId))) {
      issues.push(`Target item ${removedAssetId} is still equipped.`);
    }

    const sortedExpected = [...expectedIds].sort((x, y) => x - y);
    const sortedAfter = [...afterIds].sort((x, y) => x - y);

    if (sortedExpected.length !== sortedAfter.length) {
      issues.push(`Asset count mismatch: expected ${sortedExpected.length}, got ${sortedAfter.length}.`);
    } else {
      for (let i = 0; i < sortedExpected.length; i++) {
        if (sortedExpected[i] !== sortedAfter[i]) {
          issues.push(`Asset ID mismatch: expected ${sortedExpected[i]}, got ${sortedAfter[i]}.`);
          break;
        }
      }
    }

    if (beforeModel.name && afterModel.name && beforeModel.name !== afterModel.name) {
      issues.push(`Name changed from "${beforeModel.name}" to "${afterModel.name}".`);
    }

    if (
      beforeModel.playerAvatarType &&
      afterModel.playerAvatarType &&
      beforeModel.playerAvatarType !== afterModel.playerAvatarType
    ) {
      issues.push(`Avatar type changed from ${beforeModel.playerAvatarType} to ${afterModel.playerAvatarType}.`);
    }

    compareNumericObjects(beforeModel.scale, afterModel.scale, "scale", issues);
    compareNumericObjects(beforeModel.scales, afterModel.scales, "scales", issues);
    compareColorObjects(beforeModel.bodyColor3s, afterModel.bodyColor3s, "bodyColor3s", issues);
    compareColorObjects(beforeModel.bodyColors, afterModel.bodyColors, "bodyColors", issues);

    return {
      ok: issues.length === 0,
      issues
    };
  }

  window.RobloxOutfitAPI = {
    sleep,
    parseAssetId,
    unwrapOutfitModel,
    getAuthenticatedUser,
    getAssetInfo,
    getAllEditableOutfits,
    getOutfitThumbnails,
    getOutfitDetails,
    buildPayloadFromDetails,
    patchOutfit,
    verifyOutfit
  };
})();
