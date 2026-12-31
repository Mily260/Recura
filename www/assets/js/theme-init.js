/* Runs synchronously in <head> to prevent light/dark flash on load (dark default). */
(function () {
  var saved = null;
  try {
    saved = window.localStorage.getItem('recura-theme');
  } catch (e) {
    /* Storage unavailable (private mode / strict settings). */
  }
  var theme = saved === 'light' ? 'light' : 'dark';
  document.documentElement.setAttribute('data-theme', theme);
  document.documentElement.style.colorScheme = theme;
  var meta = document.querySelector('meta[name="theme-color"]');
  if (meta) {
    meta.setAttribute('content', theme === 'light' ? '#FAF8F4' : '#161513');
  }
})();
