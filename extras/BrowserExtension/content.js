(() => {
  const MAX_HELPER_TEXT_CHARS = 2500;
  let lastFocusedPasswordInput = null;
  let overlayHost = null;

  function findPasswordInputs(root = document) {
    return Array.from(root.querySelectorAll('input[type="password"]'))
      .filter((el) => !el.disabled && !el.readOnly && (el.offsetParent !== null || el.getClientRects().length > 0));
  }

  function pickPrimaryPasswordInput() {
    if (lastFocusedPasswordInput && document.contains(lastFocusedPasswordInput)) {
      return lastFocusedPasswordInput;
    }
    const inputs = findPasswordInputs();
    if (inputs.length === 0) return null;

    const newPassword = inputs.find((i) => (i.autocomplete || "").toLowerCase().includes("new-password"));
    return newPassword || inputs[0];
  }

  function findUsernameInput(pwInput) {
    const scope = pwInput?.form || document;
    const candidates = Array.from(scope.querySelectorAll(
      'input[autocomplete="username"], input[type="email"], input[name*="user" i], input[name*="email" i], input[type="text"]'
    )).filter((el) => el !== pwInput && !el.disabled && (el.offsetParent !== null || el.getClientRects().length > 0));

    return candidates.find((el) => el.value && el.value.trim().length > 0) || candidates[0] || null;
  }

  function collectHelperText(pwInput) {
    if (!pwInput) return "";
    const parts = [];
    const seen = new Set();

    const addText = (text) => {
      const cleaned = (text || "").replace(/\s+/g, " ").trim();
      if (cleaned && !seen.has(cleaned)) {
        seen.add(cleaned);
        parts.push(cleaned);
      }
    };

    const describedBy = pwInput.getAttribute("aria-describedby");
    if (describedBy) {
      for (const id of describedBy.split(/\s+/)) {
        const el = document.getElementById(id);
        if (el) addText(el.innerText || el.textContent);
      }
    }

    if (pwInput.id) {
      const label = document.querySelector(`label[for="${CSS.escape(pwInput.id)}"]`);
      if (label) addText(label.innerText || label.textContent);
    }

    const container = pwInput.closest("form, fieldset, section, div") || pwInput.parentElement;
    if (container) {
      const hintElements = container.querySelectorAll("small, p, li, span, div[class*='hint' i], div[class*='rule' i], ul[class*='req' i]");
      for (const el of hintElements) {
        if (el.contains(pwInput)) continue;
        const txt = (el.innerText || el.textContent || "").trim();
        if (txt.length >= 6 && txt.length <= 400 &&
            /(char|character|upper|lower|digit|number|symbol|special|password|length|ambiguous)/i.test(txt)) {
          addText(txt);
        }
      }
    }

    return parts.join(" | ").slice(0, MAX_HELPER_TEXT_CHARS);
  }

  function buildSignalsFor(pwInput) {
    const minAttr = pwInput.getAttribute("minlength");
    const maxAttr = pwInput.getAttribute("maxlength");
    return {
      htmlMinLength: minAttr && /^\d+$/.test(minAttr) ? parseInt(minAttr, 10) : null,
      htmlMaxLength: maxAttr && /^\d+$/.test(maxAttr) ? parseInt(maxAttr, 10) : null,
      htmlPattern: pwInput.getAttribute("pattern") || null,
      passwordRulesAttribute: pwInput.getAttribute("passwordrules") || null,
      helperText: collectHelperText(pwInput) || null,
      sourceHint: window.location.hostname
    };
  }

  function captureSignals() {
    const pwInput = pickPrimaryPasswordInput();
    const userInput = findUsernameInput(pwInput);

    if (!pwInput) {
      return {
        hasPasswordField: false,
        origin: window.location.origin,
        url: window.location.href,
        title: document.title || window.location.hostname,
        username: userInput?.value || "",
        password: "",
        signals: null
      };
    }

    return {
      hasPasswordField: true,
      origin: window.location.origin,
      url: window.location.href,
      title: document.title || window.location.hostname,
      username: userInput?.value || "",
      password: pwInput.value || "",
      signals: buildSignalsFor(pwInput)
    };
  }

  function setNativeInputValue(input, value) {
    input.focus();
    const lastValue = input.value;
    const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value")?.set;
    if (setter) {
      setter.call(input, value);
    } else {
      input.value = value;
    }

    const tracker = input._valueTracker;
    if (tracker) {
      tracker.setValue(lastValue === value ? "" : lastValue);
    }

    try {
      input.dispatchEvent(new InputEvent("input", {
        bubbles: true,
        cancelable: true,
        data: value,
        inputType: "insertText"
      }));
    } catch {
      input.dispatchEvent(new Event("input", { bubbles: true }));
    }
    input.dispatchEvent(new Event("change", { bubbles: true }));
  }

  function fillCredentials(username, password, explicitPwInput = null) {
    const pwInputs = findPasswordInputs();
    const primaryPw = explicitPwInput && document.contains(explicitPwInput)
      ? explicitPwInput
      : (pickPrimaryPasswordInput() || pwInputs[0]);

    if (!primaryPw) {
      return false;
    }

    if (password) {
      const form = primaryPw.form;
      const targets = form
        ? pwInputs.filter((p) => p.form === form)
        : [primaryPw];

      if (!targets.includes(primaryPw)) {
        targets.unshift(primaryPw);
      }

      for (const pw of targets) {
        setNativeInputValue(pw, password);
      }
    }

    if (username) {
      const userInput = findUsernameInput(primaryPw);
      if (userInput) {
        setNativeInputValue(userInput, username);
      }
    }

    return true;
  }

  function removeInlineWidget() {
    if (overlayHost) {
      overlayHost.remove();
      overlayHost = null;
    }
  }

  async function loadSingleSuggestion(pwInput, body) {
    body.textContent = "Capturing rules & generating password...";
    const res = await chrome.runtime.sendMessage({
      type: "PASSX_NATIVE_REQUEST",
      payload: {
        action: "suggest",
        origin: window.location.origin,
        signals: buildSignalsFor(pwInput)
      }
    });

    if (!res || !res.ok || !res.suggestions || res.suggestions.length === 0) {
      body.textContent = res?.error || "Unlock passX Desktop first (or use the passX toolbar icon).";
      return;
    }

    const s = res.suggestions[0];
    body.innerHTML = "";

    const conf = document.createElement("div");
    conf.className = "muted";
    conf.textContent = `${res.confidence} • ${Number(s.entropyBits).toFixed(1)} bits (${s.strength})`;
    body.appendChild(conf);

    const item = document.createElement("div");
    item.className = "pw";
    item.textContent = s.password;
    body.appendChild(item);

    const actions = document.createElement("div");
    actions.className = "row";
    actions.style.marginTop = "4px";

    const fillBtn = document.createElement("button");
    fillBtn.className = "btn btn-p";
    fillBtn.type = "button";
    fillBtn.textContent = "Fill & Save";
    fillBtn.addEventListener("mousedown", (e) => e.preventDefault());
    fillBtn.addEventListener("click", async () => {
      const userInput = findUsernameInput(pwInput);
      fillCredentials(userInput?.value || "", s.password, pwInput);
      try {
        await navigator.clipboard.writeText(s.password);
      } catch {
      }
      await chrome.runtime.sendMessage({
        type: "PASSX_NATIVE_REQUEST",
        payload: {
          action: "save",
          title: window.location.hostname,
          url: window.location.href,
          username: userInput?.value || "",
          password: s.password,
          category: "Web"
        }
      });
      removeInlineWidget();
    });

    const regenBtn = document.createElement("button");
    regenBtn.className = "btn btn-s";
    regenBtn.type = "button";
    regenBtn.textContent = "Regenerate";
    regenBtn.addEventListener("mousedown", (e) => e.preventDefault());
    regenBtn.addEventListener("click", () => loadSingleSuggestion(pwInput, body));

    actions.appendChild(fillBtn);
    actions.appendChild(regenBtn);
    body.appendChild(actions);
  }

  async function showInlineSuggestChip(pwInput) {
    removeInlineWidget();

    const rect = pwInput.getBoundingClientRect();
    if (rect.width === 0 || rect.height === 0) return;

    overlayHost = document.createElement("div");
    overlayHost.style.position = "fixed";
    overlayHost.style.left = `${Math.max(8, Math.min(window.innerWidth - 330, rect.left))}px`;
    overlayHost.style.top = `${Math.min(window.innerHeight - 130, rect.bottom + 6)}px`;
    overlayHost.style.zIndex = "2147483647";

    const shadow = overlayHost.attachShadow({ mode: "closed" });
    shadow.innerHTML = `
      <style>
        .box { font-family: "Segoe UI", system-ui, sans-serif; font-size: 12px; background: #141821; color: #e5e7eb;
               border: 1px solid #334155; border-radius: 8px; padding: 8px 10px; box-shadow: 0 8px 24px rgba(0,0,0,0.45);
               width: 316px; display: flex; flex-direction: column; gap: 6px; }
        .row { display: flex; justify-content: space-between; align-items: center; gap: 6px; }
        .btn { cursor: pointer; border: none; border-radius: 5px; padding: 5px 9px; font-size: 11px; font-weight: 600; }
        .btn-p { background: #2563eb; color: #fff; }
        .btn-s { background: #2b3242; color: #e5e7eb; }
        .pw { font-family: Consolas, monospace; font-size: 12px; word-break: break-all; background: #0b0e14;
              padding: 6px; border-radius: 5px; border: 1px solid #262e3d; user-select: all; }
        .muted { color: #94a3b8; font-size: 11px; }
      </style>
      <div class="box">
        <div class="row">
          <strong>passX</strong>
          <button id="px-close" class="btn btn-s" type="button">×</button>
        </div>
        <div id="px-body" class="muted"></div>
      </div>
    `;

    document.documentElement.appendChild(overlayHost);

    const body = shadow.getElementById("px-body");
    shadow.getElementById("px-close").addEventListener("click", removeInlineWidget);
    await loadSingleSuggestion(pwInput, body);
  }

  function attachSubmitWatcher(form) {
    if (!form || form.dataset.passxWatched) return;
    form.dataset.passxWatched = "1";

    form.addEventListener("submit", () => {
      const pwInputs = findPasswordInputs(form);
      if (pwInputs.length === 0) return;

      const primaryPw = pwInputs[0];
      if (!primaryPw.value) return;

      const userInput = findUsernameInput(primaryPw);
      chrome.runtime.sendMessage({
        type: "PASSX_SET_PENDING_SAVE",
        payload: {
          origin: window.location.origin,
          url: window.location.href,
          title: window.location.hostname,
          username: userInput?.value || "",
          password: primaryPw.value
        }
      });
    }, true);
  }

  function scanAndAttach() {
    for (const pw of findPasswordInputs()) {
      if (!pw.dataset.passxFocus) {
        pw.dataset.passxFocus = "1";
        pw.addEventListener("focus", () => {
          lastFocusedPasswordInput = pw;
          showInlineSuggestChip(pw);
        });
      }
      if (pw.form) {
        attachSubmitWatcher(pw.form);
      }
    }
  }

  scanAndAttach();
  const observer = new MutationObserver(() => scanAndAttach());
  observer.observe(document.documentElement, { childList: true, subtree: true });

  chrome.runtime.onMessage.addListener((message, _sender, sendResponse) => {
    if (!message || !message.type) return false;

    if (message.type === "PASSX_GET_PAGE_STATE") {
      if (findPasswordInputs().length === 0 && window !== window.top) {
        return false;
      }
      sendResponse(captureSignals());
      return true;
    }

    if (message.type === "PASSX_FILL_CREDENTIALS") {
      if (findPasswordInputs().length === 0) {
        return false;
      }
      const ok = fillCredentials(message.username || "", message.password || "");
      sendResponse({ ok });
      return true;
    }

    return false;
  });
})();
