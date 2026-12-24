(function () {
  try {
    var saved = localStorage.getItem('recura.theme');
    var meta = document.querySelector('meta[name="color-scheme"]');
    if (meta && (saved === 'light' || saved === 'dark')) {
      meta.setAttribute('content', saved);
    }
  } catch {
    /* Ignore storage errors. */
  }
})();
