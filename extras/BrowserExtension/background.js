const NATIVE_HOST_NAME = "com.passx.host";

function sendNative(payload) {
  return new Promise((resolve) => {
    chrome.runtime.sendNativeMessage(NATIVE_HOST_NAME, payload, (response) => {
      if (chrome.runtime.lastError) {
        resolve({
          ok: false,
          errorCode: "native_host_error",
          error: chrome.runtime.lastError.message || "Could not reach passX Native Messaging host."
        });
        return;
      }
      resolve(response || { ok: false, errorCode: "empty_response", error: "No response from passX." });
    });
  });
}

chrome.runtime.onMessage.addListener((message, sender, sendResponse) => {
  if (!message || !message.type) {
    return false;
  }

  if (message.type === "PASSX_NATIVE_REQUEST") {
    sendNative(message.payload).then(sendResponse);
    return true;
  }

  if (message.type === "PASSX_SET_PENDING_SAVE") {
    const tabId = sender.tab?.id ?? "global";
    const key = `pendingSave_${tabId}`;
    chrome.storage.session.set({
      [key]: {
        ...message.payload,
        capturedAt: Date.now()
      }
    }).then(() => sendResponse({ ok: true }));
    return true;
  }

  if (message.type === "PASSX_GET_PENDING_SAVE") {
    const key = `pendingSave_${message.tabId ?? "global"}`;
    chrome.storage.session.get([key]).then((data) => {
      sendResponse({ pendingSave: data[key] || null });
    });
    return true;
  }

  if (message.type === "PASSX_CLEAR_PENDING_SAVE") {
    const key = `pendingSave_${message.tabId ?? "global"}`;
    chrome.storage.session.remove([key]).then(() => sendResponse({ ok: true }));
    return true;
  }

  return false;
});
