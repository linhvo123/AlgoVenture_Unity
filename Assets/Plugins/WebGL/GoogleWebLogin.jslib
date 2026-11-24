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

  AV_GoogleRedirect: function (url, attempt) {
    try {
      sessionStorage.removeItem("algoventure.google.callback");
      sessionStorage.setItem("algoventure.google.attempt", UTF8ToString(attempt));
      location.assign(UTF8ToString(url));
      return 1;
    } catch (_) {
      return 0;
    }
  },
});
