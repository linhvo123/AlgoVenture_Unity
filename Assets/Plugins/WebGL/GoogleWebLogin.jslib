mergeInto(LibraryManager.library, {
  AV_GoogleHasCallback: function () {
    try {
      return sessionStorage.getItem("algoventure.google.callback") === null ? 0 : 1;
    } catch (_) {
      return 0;
    }
  },

  AV_GoogleTakeCallback: function () {
    try {
      var key = "algoventure.google.callback";
      var value = sessionStorage.getItem(key);
      sessionStorage.removeItem(key);
      if (value === null || JSON.parse(value).expiresAt <= Date.now()) return 0;
      var size = lengthBytesUTF8(value) + 1;
      var pointer = _malloc(size);
      stringToUTF8(value, pointer, size);
      return pointer;
    } catch (_) {
      return 0;
    }
  },

  AV_GoogleRandomSecret: function () {
    try {
      var bytes = crypto.getRandomValues(new Uint8Array(32));
      var value = btoa(String.fromCharCode.apply(null, bytes))
        .replace(/=+$/, "").replace(/\+/g, "-").replace(/\//g, "_");
      var pointer = _malloc(44);
      stringToUTF8(value, pointer, 44);
      return pointer;
    } catch (_) {
      return 0;
    }
  },

  $AVGooglePopup: {
    handle: null,
    state: null,
    reply: null,
    closedAt: 0,
    receive: function (event) {
      var data = event.data;
      if (event.origin !== location.origin || event.source !== AVGooglePopup.handle ||
          !AVGooglePopup.state || AVGooglePopup.reply || !data ||
          data.type !== "algoventure.google.popup" || data.state !== AVGooglePopup.state) return;
      if (typeof data.code === "string" && data.code.length > 0 && data.code.length <= 2048 &&
          data.error === undefined) {
        AVGooglePopup.reply = { code: data.code };
      } else if (data.code === undefined &&
                 ["access_denied", "invalid_response", "connection_failed", "not_configured"].indexOf(data.error) !== -1) {
        AVGooglePopup.reply = { error: data.error };
      }
    },
    clear: function () {
      window.removeEventListener("message", AVGooglePopup.receive);
      window.removeEventListener("pagehide", AVGooglePopup.clear);
      try { if (AVGooglePopup.handle) AVGooglePopup.handle.close(); } catch (_) { }
      AVGooglePopup.handle = null;
      AVGooglePopup.state = null;
      AVGooglePopup.reply = null;
      AVGooglePopup.closedAt = 0;
    }
  },

  AV_GoogleOpenPopup__deps: ["$AVGooglePopup"],
  AV_GoogleOpenPopup: function (url, state) {
    AVGooglePopup.clear();
    try {
      var popup = window.open(UTF8ToString(url), "_blank", "popup,width=500,height=640,resizable=yes,scrollbars=yes");
      if (!popup) return 0;
      AVGooglePopup.handle = popup;
      AVGooglePopup.state = UTF8ToString(state);
      window.addEventListener("message", AVGooglePopup.receive);
      window.addEventListener("pagehide", AVGooglePopup.clear);
      return 1;
    } catch (_) {
      AVGooglePopup.clear();
      return 0;
    }
  },

  AV_GooglePollPopup__deps: ["$AVGooglePopup"],
  AV_GooglePollPopup: function () {
    if (!AVGooglePopup.reply && AVGooglePopup.handle && AVGooglePopup.handle.closed) {
      // Cửa sổ callback có thể đóng ngay sau khi gửi thông điệp. Chờ hàng đợi xử lý hết thông điệp.
      if (!AVGooglePopup.closedAt) AVGooglePopup.closedAt = Date.now();
      else if (Date.now() - AVGooglePopup.closedAt >= 500) AVGooglePopup.reply = { cancelled: true };
    }
    if (!AVGooglePopup.reply) return 0;
    var value = JSON.stringify(AVGooglePopup.reply);
    var size = lengthBytesUTF8(value) + 1;
    var pointer = _malloc(size);
    stringToUTF8(value, pointer, size);
    return pointer;
  },

  AV_GoogleClosePopup__deps: ["$AVGooglePopup"],
  AV_GoogleClosePopup: function () {
    AVGooglePopup.clear();
  },

  AV_GoogleShowButton: function (left, top, width, height, label, activate) {
    var canvas = Module["canvas"];
    var button = document.getElementById("algoventure-google-sign-in");
    if (!button) {
      button = document.createElement("button");
      button.id = "algoventure-google-sign-in";
      button.type = "button";
      button.style.cssText = "position:absolute;background:transparent;border:0;padding:0;border-radius:8px;cursor:pointer;touch-action:manipulation;";
      button.onclick = function (event) {
        if (!event.isTrusted) return;
        var bounds = canvas.getBoundingClientRect();
        var point = button.getBoundingClientRect();
        var x = event.detail ? event.clientX : point.left + point.width / 2;
        var y = event.detail ? event.clientY : point.top + point.height / 2;
        {{{ makeDynCall('vff', 'activate') }}}((x - bounds.left) / bounds.width, 1 - (y - bounds.top) / bounds.height);
      };
      // Unity bắt sự kiện bàn phím của trang, nên thao tác bấm mặc định của nút có thể bị chặn.
      button.onkeydown = function (event) {
        if (!event.isTrusted || (event.key !== "Enter" && event.key !== " ")) return;
        event.preventDefault();
        event.stopPropagation();
        if (!event.repeat) button.onclick(event);
      };
      canvas.parentNode.appendChild(button);
    }
    button.setAttribute("aria-label", UTF8ToString(label));
    button.style.left = left * 100 + "%";
    button.style.top = top * 100 + "%";
    button.style.width = width * 100 + "%";
    button.style.height = height * 100 + "%";
  },

  AV_GoogleHideButton: function () {
    var button = document.getElementById("algoventure-google-sign-in");
    if (button) button.remove();
  },
});
