mergeInto(LibraryManager.library, {
  LegionFrame: function (ptr) {
    if(window.LegionReceive)window.LegionReceive(UTF8ToString(ptr));
  }
});
