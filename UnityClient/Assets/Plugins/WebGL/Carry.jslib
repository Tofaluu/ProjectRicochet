// What carry.js brought along from the game's old address, once ("" if nothing).
mergeInto(LibraryManager.library, {
  Ricochet_TakeCarried: function () {
    var text = window.rocadeCarried || '';
    window.rocadeCarried = '';
    var size = lengthBytesUTF8(text) + 1, pointer = _malloc(size);
    stringToUTF8(text, pointer, size);
    return pointer;
  }
});
