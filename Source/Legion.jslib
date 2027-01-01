mergeInto(LibraryManager.library, {
  LegionPriorWork: function () { return window.legionPriorWork || 0; },
  LegionFrame: function (ptr) {
    if(window.LegionReceive)window.LegionReceive(UTF8ToString(ptr), HEAPU8.byteLength);
  }
});
