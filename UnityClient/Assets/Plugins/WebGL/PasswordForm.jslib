mergeInto(LibraryManager.library, {
  Ricochet_ShowPassword: function (statePtr, callback) {
    window.ricochetPassword.show(JSON.parse(UTF8ToString(statePtr)), function (values) {
      var json = JSON.stringify(values);
      var size = lengthBytesUTF8(json) + 1;
      var ptr = _malloc(size);
      stringToUTF8(json, ptr, size);
      try {
        {{{ makeDynCall('vi', 'callback') }}}(ptr);
      } finally {
        HEAPU8.fill(0, ptr, ptr + size);
        _free(ptr);
      }
    });
  },

  Ricochet_ClosePassword: function () {
    window.ricochetPassword.close();
  }
});
