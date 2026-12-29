mergeInto(LibraryManager.library, {
  LegionFrame: function (ptr) {
    if(window.LegionReceive)window.LegionReceive(UTF8ToString(ptr), HEAPU8.byteLength);
  }
});
