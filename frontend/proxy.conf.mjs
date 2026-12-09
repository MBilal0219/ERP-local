// Dev proxy to the API. A JS config (not JSON) so a dropped connection — a closed tab while the live
// (SignalR) websocket is open — is logged instead of crashing `ng serve` with an unhandled ECONNRESET.
const target = 'http://localhost:5185';

const quiet = (proxy) => {
  proxy.on('error', (err) => console.warn(`[proxy] ${err.code ?? err.message}`));
  proxy.on('proxyReqWs', (_req, socket) => socket.on('error', () => {}));
  proxy.on('open', (socket) => socket.on('error', () => {}));
};

export default {
  // ws: the live hub (/api/hubs/live) is a websocket; without it the upgrade is never passed on and the badge
  // stays on "Connecting".
  '/api': { target, secure: false, changeOrigin: false, ws: true, configure: quiet },
  '/jobs': { target, secure: false, changeOrigin: false, configure: quiet },
};
