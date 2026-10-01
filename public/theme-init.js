// Runs before Angular boots (no flash of the wrong theme / direction).
// External file, not inline, so the CSP can stay "script-src 'self'".
(function () {
  try {
    var root = document.documentElement;
    var mode = localStorage.getItem('theme') || 'system';
    var dark = mode === 'dark' || (mode === 'system' && window.matchMedia('(prefers-color-scheme: dark)').matches);
    if (dark) root.classList.add('dark');
    var dir = localStorage.getItem('dir');
    if (dir === 'rtl' || dir === 'ltr') root.setAttribute('dir', dir);
  } catch (e) {
    /* storage blocked — defaults apply */
  }
})();
