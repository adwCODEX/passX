let activeTab = null;
let pageState = null;
let pendingSave = null;
let manualVisible = false;

const el = (id) => document.getElementById(id);

function sendNative(payload) {
  return chrome.runtime.sendMessage({ type: "PASSX_NATIVE_REQUEST", payload });
}

function showBanner(text, showRetry = false) {
  const banner = el("status-banner");
  const bannerText = el("status-banner-text");
  const retryBtn = el("retry-btn");
  if (!text) {
    banner.classList.add("hidden");
    bannerText.textContent = "";
    retryBtn.classList.add("hidden");
    return;
  }
  bannerText.textContent = text;
  retryBtn.classList.toggle("hidden", !showRetry);
  banner.classList.remove("hidden");
}

function setVaultPill(unlocked, resOrError) {
  const pill = el("vault-status");
  if (unlocked) {
    pill.textContent = "Unlocked";
    pill.className = "pill pill-ok";
    return;
  }

  const res = typeof resOrError === "object" && resOrError !== null
    ? resOrError
    : { errorCode: "vault_locked", error: resOrError };

  if (res.errorCode === "pipe_access_denied") {
    pill.textContent = "Access Denied";
    pill.className = "pill pill-err";
    showBanner(res.error || "Relaunch passX Desktop as your normal user (not Administrator), then click Retry.", true);
  } else if (res.errorCode === "desktop_not_running") {
    pill.textContent = "App Not Running";
    pill.className = "pill pill-warn";
    showBanner(res.error || "Start passX Desktop and unlock your vault, then click Retry.", true);
  } else if (res.errorCode === "native_host_error") {
    pill.textContent = "Host Error";
    pill.className = "pill pill-err";
    showBanner(res.error || "Native host error. Re-run install-native-host.ps1 with this extension ID.", true);
  } else {
    pill.textContent = "Vault Locked";
    pill.className = "pill pill-err";
    showBanner(res.error || "Unlock your .passx vault inside passX Desktop, then click Retry.", true);
  }
}

function renderMatches(matches) {
  const section = el("matches-section");
  const list = el("matches-list");
  list.innerHTML = "";
  if (!matches || matches.length === 0) {
    section.classList.add("hidden");
    return;
  }
  section.classList.remove("hidden");
  for (const m of matches) {
    const row = document.createElement("div");
    row.className = "suggestion-row";
    row.innerHTML = `
      <div class="row-between">
        <strong>${escapeHtml(m.title)}</strong>
        <button class="btn-primary" type="button">Fill</button>
      </div>
      <div class="muted">${escapeHtml(m.username || "(no username)")}</div>
    `;
    row.querySelector("button").addEventListener("click", async () => {
      if (activeTab?.id) {
        await chrome.tabs.sendMessage(activeTab.id, {
          type: "PASSX_FILL_CREDENTIALS",
          username: m.username,
          password: m.password
        });
      }
      showBanner(`Filled credentials for ${m.title}.`);
    });
    list.appendChild(row);
  }
}

function renderSuggestions(res) {
  const pill = el("confidence-pill");
  const rulesDiv = el("detected-rules");
  const warnDiv = el("rule-warnings");
  const list = el("suggestions-list");
  list.innerHTML = "";

  const conf = res.confidence || "ManualRequired";
  pill.textContent = conf;
  pill.className =
    conf === "AutoDetected" ? "pill pill-ok" :
    conf === "Partial" ? "pill pill-warn" : "pill pill-err";

  rulesDiv.textContent = (res.detectedRules && res.detectedRules.length > 0)
    ? `Detected: ${res.detectedRules.join(" • ")}`
    : "No page rules detected — using default strong policy (click Manual Rules / Entry to customize).";

  if (res.warnings && res.warnings.length > 0) {
    warnDiv.textContent = res.warnings.join(" ");
    warnDiv.classList.remove("hidden");
  } else {
    warnDiv.classList.add("hidden");
  }

  if (conf === "ManualRequired" && !manualVisible) {
    toggleManual(true);
  }

  for (const s of res.suggestions || []) {
    const card = document.createElement("div");
    card.className = "suggestion-row";
    card.innerHTML = `
      <div class="pw-mono">${escapeHtml(s.password)}</div>
      <div class="row-between">
        <span class="pill pill-muted">${Number(s.entropyBits).toFixed(1)} bits • ${escapeHtml(s.strength)}</span>
        <div class="row">
          <button class="btn-secondary copy-btn" type="button">Copy</button>
          <button class="btn-primary fill-btn" type="button">Fill &amp; Stage Save</button>
        </div>
      </div>
    `;
    card.querySelector(".copy-btn").addEventListener("click", async () => {
      try {
        await navigator.clipboard.writeText(s.password);
        showBanner("Password copied to clipboard.");
      } catch {
        showBanner("Clipboard copy blocked by browser; use Fill & Stage Save instead.");
      }
    });
    card.querySelector(".fill-btn").addEventListener("click", async () => {
      let filled = false;
      if (activeTab?.id) {
        try {
          const fillRes = await chrome.tabs.sendMessage(activeTab.id, {
            type: "PASSX_FILL_CREDENTIALS",
            username: el("s-user").value,
            password: s.password
          });
          filled = Boolean(fillRes?.ok);
        } catch {
          filled = false;
        }
      }
      try {
        await navigator.clipboard.writeText(s.password);
      } catch {
      }
      el("s-pass").value = s.password;
      toggleManual(true);
      showBanner(filled
        ? "Filled password into page and staged below — click Save to passX Vault when ready."
        : "Copied/staged password below (no visible password box matched) — paste with Ctrl+V.");
    });
    list.appendChild(card);
  }
}

function toggleManual(force) {
  manualVisible = typeof force === "boolean" ? force : !manualVisible;
  el("manual-section").classList.toggle("hidden", !manualVisible);
}

function escapeHtml(text) {
  return String(text || "")
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;");
}

async function requestAutoSuggestions() {
  const res = await sendNative({
    action: "suggest",
    origin: pageState?.origin || null,
    signals: pageState?.signals || null
  });
  if (!res.ok) {
    setVaultPill(false, res);
    return;
  }
  setVaultPill(true);
  showBanner("");
  renderSuggestions(res);
}

async function requestManualSuggestions() {
  const policy = {
    minLength: parseInt(el("m-min").value, 10) || 16,
    maxLength: parseInt(el("m-max").value, 10) || 24,
    allowUppercase: el("m-upper").checked,
    minUppercase: el("m-upper").checked ? 1 : 0,
    allowLowercase: el("m-lower").checked,
    minLowercase: el("m-lower").checked ? 1 : 0,
    allowDigits: el("m-digit").checked,
    minDigits: el("m-digit").checked ? 1 : 0,
    allowSymbols: el("m-symbol").checked,
    minSymbols: el("m-symbol").checked ? 1 : 0,
    allowedSymbols: el("m-symbols").value,
    excludeAmbiguous: el("m-ambig").checked
  };
  const res = await sendNative({ action: "suggest", manualPolicy: policy });
  if (!res.ok) {
    setVaultPill(false, res);
    return;
  }
  renderSuggestions(res);
}

async function saveCredential(title, url, username, password) {
  const res = await sendNative({
    action: "save",
    title,
    url,
    username,
    password,
    category: "Web"
  });
  if (!res.ok) {
    setVaultPill(false, res);
    return false;
  }
  showBanner(`Saved credentials for ${title || url} into passX vault.`);
  return true;
}

async function init() {
  showBanner("");
  const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
  activeTab = tab || null;

  if (activeTab?.id && /^https?:/i.test(activeTab.url || "")) {
    try {
      pageState = await chrome.tabs.sendMessage(activeTab.id, { type: "PASSX_GET_PAGE_STATE" });
    } catch {
      pageState = null;
    }

    const pendingRes = await chrome.runtime.sendMessage({
      type: "PASSX_GET_PENDING_SAVE",
      tabId: activeTab.id
    });
    pendingSave = pendingRes?.pendingSave || null;
  }

  el("s-title").value = pageState?.title || activeTab?.title || "";
  el("s-url").value = pageState?.url || activeTab?.url || "";
  el("s-user").value = pageState?.username || pendingSave?.username || "";
  el("s-pass").value = pageState?.password || pendingSave?.password || "";

  if (pendingSave && pendingSave.password) {
    el("pending-save-summary").textContent =
      `${pendingSave.title || pendingSave.url} (${pendingSave.username || "no username"})`;
    el("pending-save-card").classList.remove("hidden");
  }

  const statusRes = await sendNative({ action: "status" });
  if (!statusRes.ok || !statusRes.vaultUnlocked) {
    setVaultPill(false, statusRes);
    return;
  }
  setVaultPill(true);

  if (pageState?.origin) {
    const lookupRes = await sendNative({ action: "lookup", origin: pageState.origin });
    if (lookupRes.ok) renderMatches(lookupRes.matches);
  }

  await requestAutoSuggestions();
}

el("retry-btn").addEventListener("click", init);
el("toggle-manual-btn").addEventListener("click", () => toggleManual());
el("regen-auto-btn").addEventListener("click", requestAutoSuggestions);
el("gen-manual-btn").addEventListener("click", requestManualSuggestions);

el("save-manual-btn").addEventListener("click", async () => {
  await saveCredential(
    el("s-title").value,
    el("s-url").value,
    el("s-user").value,
    el("s-pass").value
  );
});

el("save-pending-btn").addEventListener("click", async () => {
  if (!pendingSave) return;
  const ok = await saveCredential(
    pendingSave.title,
    pendingSave.url,
    pendingSave.username,
    pendingSave.password
  );
  if (ok && activeTab?.id) {
    await chrome.runtime.sendMessage({ type: "PASSX_CLEAR_PENDING_SAVE", tabId: activeTab.id });
    el("pending-save-card").classList.add("hidden");
  }
});

el("dismiss-pending-btn").addEventListener("click", async () => {
  if (activeTab?.id) {
    await chrome.runtime.sendMessage({ type: "PASSX_CLEAR_PENDING_SAVE", tabId: activeTab.id });
  }
  el("pending-save-card").classList.add("hidden");
});

init();
