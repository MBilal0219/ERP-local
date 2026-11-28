// Full-page loader animation (runs before Angular boots; external file so the CSP stays "script-src 'self'").
// If public/splash/loader.json (a Lottie animation) exists, it replaces the built-in logo animation and is re-tinted to the
// app's --primary color: hue and saturation come from the theme, each shape keeps its own lightness. Greys stay grey.
(function () {
  var host = document.getElementById('app-splash-animation');
  if (!host || !window.fetch) return;

  function toHsl(r, g, b) {
    var max = Math.max(r, g, b), min = Math.min(r, g, b), l = (max + min) / 2, d = max - min, h = 0, s = 0;
    if (d) {
      s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
      h = max === r ? (g - b) / d + (g < b ? 6 : 0) : max === g ? (b - r) / d + 2 : (r - g) / d + 4;
      h /= 6;
    }
    return [h, s, l];
  }
  function channel(p, q, t) {
    t = (t + 1) % 1;
    return t < 1 / 6 ? p + (q - p) * 6 * t : t < 1 / 2 ? q : t < 2 / 3 ? p + (q - p) * (2 / 3 - t) * 6 : p;
  }
  function toRgb(h, s, l) {
    if (!s) return [l, l, l];
    var q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
    return [channel(p, q, h + 1 / 3), channel(p, q, h), channel(p, q, h - 1 / 3)];
  }
  function themeColor() {
    var probe = document.createElement('span');
    probe.style.color = 'var(--primary)';
    document.body.appendChild(probe);
    var rgb = (getComputedStyle(probe).color.match(/[\d.]+/g) || [15, 118, 110]).map(Number);
    probe.remove();
    return toHsl(rgb[0] / 255, rgb[1] / 255, rgb[2] / 255);
  }

  var theme;
  function tint(c, at) {   // c[at..at+2] = r, g, b in 0..1
    var hsl = toHsl(c[at], c[at + 1], c[at + 2]);
    if (hsl[1] < 0.08) return;
    var rgb = toRgb(theme[0], Math.min(hsl[1], theme[1]), hsl[2]);
    c[at] = rgb[0]; c[at + 1] = rgb[1]; c[at + 2] = rgb[2];
  }
  function tintValue(k, stops) {   // static value, or keyframes with s / e arrays
    if (!Array.isArray(k)) return;
    if (typeof k[0] === 'number') {
      if (stops) for (var i = 0; i < stops; i++) tint(k, i * 4 + 1);
      else tint(k, 0);
      return;
    }
    k.forEach(function (frame) { if (frame) { tintValue(frame.s, stops); tintValue(frame.e, stops); } });
  }
  function walk(node) {
    if (Array.isArray(node)) return node.forEach(walk);
    if (!node || typeof node !== 'object') return;
    if ((node.ty === 'fl' || node.ty === 'st') && node.c) tintValue(node.c.k);
    if ((node.ty === 'gf' || node.ty === 'gs') && node.g && node.g.k) tintValue(node.g.k.k, node.g.p);
    for (var key in node) walk(node[key]);
  }

  fetch('splash/loader.json')
    .then(function (r) { return r.ok && /json/.test(r.headers.get('content-type') || '') ? r.json() : null; })   // missing file → SPA fallback (html)
    .then(function (data) {
      if (!data || !data.layers || !document.getElementById('app-splash')) return;
      var player = document.createElement('script');
      player.src = 'vendor/lottie_light.min.js';
      player.onload = function () {
        if (!window.lottie || !document.getElementById('app-splash')) return;
        theme = themeColor();
        walk(data);
        host.textContent = '';
        window.easSplash = window.lottie.loadAnimation({ container: host, renderer: 'svg', loop: true, autoplay: true, animationData: data });
      };
      document.head.appendChild(player);
    })
    .catch(function () { /* keep the built-in animation */ });
})();
