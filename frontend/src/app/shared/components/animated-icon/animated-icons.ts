/**
 * Animated Lucide icons, ported from Animate UI (https://animate-ui.com, registry
 * `https://animate-ui.com/r/icons-lucide-<name>.json`, "default" animation; see LICENSE.md here) the way
 * nexa-bee uses them. Animate UI is React + motion, so each icon here is its drawing with a class on every
 * part that moves; the motion itself is CSS in `src/animated-icons.css`. `lucideMonitor` is nexa-bee's own
 * (Animate UI has no computer icon).
 *
 * Keyed by the ng-icons name. A name not listed here still plays a small pop (the fallback), so every icon
 * marked `animate` responds the same way.
 */
export const ANIMATED_ICONS: Record<string, string> = {
  lucideArrowLeft: `<g class="ai-arrow-left"><path d="M19 12H5"/><path d="m12 19-7-7 7-7"/></g>`,
  lucideArrowRight: `<g class="ai-arrow-right"><path d="M5 12h14"/><path d="m12 5 7 7-7 7"/></g>`,
  lucideBookOpen:
    `<path d="M12 5v16"/>` +
    `<path d="M12 5A5 5 0 0 0 8 3H4A2 2 0 0 0 2 5V17A2 2 0 0 0 3.999 19H8A5 5 0 0 1 12 21"/>` +
    `<path d="M12 5A5 5 0 0 1 16 3.002L20.001 3A2 2 0 0 1 22 5V17A2 2 0 0 1 20.001 19H16A5 5 0 0 0 12 21"/>` +
    `<path class="ai-book-leaf" d="M12 5A5 5 0 0 1 16 3.002L20.001 3A2 2 0 0 1 22 5V17A2 2 0 0 1 20.001 19H16A5 5 0 0 0 12 21V5Z"/>` +
    `<path class="ai-book-line1" pathLength="1" d="M6 8h2"/>` +
    `<path class="ai-book-line2" pathLength="1" d="M6 12h2"/>`,
  lucideCalendar:
    `<path class="ai-cal-ring1" d="M8 2v3"/><path class="ai-cal-ring2" d="M16 2v3"/>` +
    `<rect x="3" y="3" width="18" height="18" rx="2"/><path d="M3 9h18"/>`,
  lucideChartLine: `<path d="M3 3v16a2 2 0 0 0 2 2h16"/><path class="ai-draw-line" pathLength="1" d="m19 9-5 5-4-4-3 3"/>`,
  lucideCopy:
    `<rect class="ai-copy-front" width="14" height="14" x="8" y="8" rx="2" ry="2"/>` +
    `<path class="ai-copy-back" d="M4 16c-1.1 0-2-.9-2-2V4c0-1.1.9-2 2-2h10c1.1 0 2 .9 2 2"/>`,
  lucideFileText:
    `<path d="M6 22a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h8a2.4 2.4 0 0 1 1.704.706l3.588 3.588A2.4 2.4 0 0 1 20 8v12a2 2 0 0 1-2 2z"/>` +
    `<path d="M14 2v5a1 1 0 0 0 1 1h5"/>` +
    `<path class="ai-file-line1" pathLength="1" d="M8 9h2"/>` +
    `<path class="ai-file-line2" pathLength="1" d="M8 13h8"/>` +
    `<path class="ai-file-line3" pathLength="1" d="M8 17h8"/>`,
  lucideLayers:
    `<path class="ai-layers-top" d="M12.83 2.18a2 2 0 0 0-1.66 0L2.6 6.08a1 1 0 0 0 0 1.83l8.58 3.91a2 2 0 0 0 1.66 0l8.58-3.9a1 1 0 0 0 0-1.83z"/>` +
    `<path d="M2 12a1 1 0 0 0 .58.91l8.6 3.91a2 2 0 0 0 1.65 0l8.58-3.9A1 1 0 0 0 22 12"/>` +
    `<path class="ai-layers-bottom" d="M2 17a1 1 0 0 0 .58.91l8.6 3.91a2 2 0 0 0 1.65 0l8.58-3.9A1 1 0 0 0 22 17"/>`,
  lucideLayoutDashboard:
    `<rect class="ai-dash-1" width="7" height="9" x="3" y="3" rx="1" ry="1"/>` +
    `<rect class="ai-dash-2" width="7" height="5" x="14" y="3" rx="1" ry="1"/>` +
    `<rect class="ai-dash-3" width="7" height="9" x="14" y="12" rx="1" ry="1"/>` +
    `<rect class="ai-dash-4" width="7" height="5" x="3" y="16" rx="1" ry="1"/>`,
  lucideLogOut:
    `<g class="ai-logout-arrow"><path d="m16 17 5-5-5-5"/><path d="M21 12H9"/></g>` +
    `<path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4"/>`,
  lucideMonitor:
    `<rect class="ai-monitor-screen" pathLength="1" width="20" height="14" x="2" y="3" rx="2"/>` +
    `<line class="ai-monitor-neck" x1="12" y1="17" x2="12" y2="21"/>` +
    `<line class="ai-monitor-base" x1="8" y1="21" x2="16" y2="21"/>`,
  lucideMoon:
    `<path class="ai-moon" d="M20.985 12.486a9 9 0 1 1-9.473-9.472c.405-.022.617.46.402.803a6 6 0 0 0 8.268 8.268c.344-.215.825-.004.803.401"/>`,
  lucidePanelLeft: `<rect width="18" height="18" x="3" y="3" rx="2" ry="2"/><line class="ai-panel-line" x1="9" y1="3" x2="9" y2="21"/>`,
  lucidePencil:
    `<g class="ai-pencil"><path d="M21.174 6.812a1 1 0 0 0-3.986-3.987L3.842 16.174a2 2 0 0 0-.5.83l-1.321 4.352a.5.5 0 0 0 .623.622l4.353-1.32a2 2 0 0 0 .83-.497z"/><path d="m15 5 4 4"/></g>`,
  lucidePlus: `<line class="ai-plus-1" x1="12" y1="19" x2="12" y2="5"/><line class="ai-plus-2" x1="5" y1="12" x2="19" y2="12"/>`,
  lucidePrinter:
    `<g class="ai-printer-body"><path d="M6 18H4a2 2 0 0 1-2-2v-5a2 2 0 0 1 2-2h16a2 2 0 0 1 2 2v5a2 2 0 0 1-2 2h-2"/><path d="M6 9V3a1 1 0 0 1 1-1h10a1 1 0 0 1 1 1v6"/></g>` +
    `<rect class="ai-printer-sheet" x="6" y="14" width="12" height="8" rx="1"/>`,
  lucideRefreshCw:
    `<g class="ai-refresh"><path d="M3 12a9 9 0 0 1 9-9 9.75 9.75 0 0 1 6.74 2.74L21 8"/><path d="M21 3v5h-5"/>` +
    `<path d="M21 12a9 9 0 0 1-9 9 9.75 9.75 0 0 1-6.74-2.74L3 16"/><path d="M8 16H3v5"/></g>`,
  lucideSave:
    `<g class="ai-pop"><path d="M15.2 3a2 2 0 0 1 1.4.6l3.8 3.8a2 2 0 0 1 .6 1.4V19a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z"/>` +
    `<path d="M17 21v-7a1 1 0 0 0-1-1H8a1 1 0 0 0-1 1v7"/><path d="M7 3v4a1 1 0 0 0 1 1h7"/></g>`,
  lucideSearch: `<g class="ai-search"><path d="m21 21-4.34-4.34"/><circle cx="11" cy="11" r="8"/></g>`,
  lucideSettings:
    `<g class="ai-settings"><path d="M12.22 2h-.44a2 2 0 0 0-2 2v.18a2 2 0 0 1-1 1.73l-.43.25a2 2 0 0 1-2 0l-.15-.08a2 2 0 0 0-2.73.73l-.22.38a2 2 0 0 0 .73 2.73l.15.1a2 2 0 0 1 1 1.72v.51a2 2 0 0 1-1 1.74l-.15.09a2 2 0 0 0-.73 2.73l.22.38a2 2 0 0 0 2.73.73l.15-.08a2 2 0 0 1 2 0l.43.25a2 2 0 0 1 1 1.73V20a2 2 0 0 0 2 2h.44a2 2 0 0 0 2-2v-.18a2 2 0 0 1 1-1.73l.43-.25a2 2 0 0 1 2 0l.15.08a2 2 0 0 0 2.73-.73l.22-.39a2 2 0 0 0-.73-2.73l-.15-.08a2 2 0 0 1-1-1.74v-.5a2 2 0 0 1 1-1.74l.15-.09a2 2 0 0 0 .73-2.73l-.22-.38a2 2 0 0 0-2.73-.73l-.15.08a2 2 0 0 1-2 0l-.43-.25a2 2 0 0 1-1-1.73V4a2 2 0 0 0-2-2z"/>` +
    `<circle cx="12" cy="12" r="3"/></g>`,
  lucideShapes:
    `<path class="ai-shapes-1" d="M8.3 10a.7.7 0 0 1-.626-1.079L11.4 3a.7.7 0 0 1 1.198-.043L16.3 8.9a.7.7 0 0 1-.572 1.1Z"/>` +
    `<rect class="ai-shapes-2" x="3" y="14" width="7" height="7" rx="1"/>` +
    `<circle class="ai-shapes-3" cx="17.5" cy="17.5" r="3.5"/>`,
  lucideShieldCheck:
    `<g class="ai-shield"><path d="M20 13c0 5-3.5 7.5-7.66 8.95a1 1 0 0 1-.67-.01C7.5 20.5 4 18 4 13V6a1 1 0 0 1 1-1c2 0 4.5-1.2 6.24-2.72a1.17 1.17 0 0 1 1.52 0C14.51 3.81 17 5 19 5a1 1 0 0 1 1 1z"/>` +
    `<path class="ai-shield-check" pathLength="1" d="m9 12 2 2 4-4"/></g>`,
  // Lines as paths: a line's end points are not CSS properties, a path's `d` is.
  lucideSlidersHorizontal:
    `<path class="ai-sl-1" d="M3 5H10"/><path class="ai-sl-2" d="M14 3V7"/><path class="ai-sl-3" d="M14 5H21"/>` +
    `<path class="ai-sl-4" d="M3 12H8"/><path class="ai-sl-5" d="M8 10V14"/><path class="ai-sl-6" d="M12 12H21"/>` +
    `<path class="ai-sl-7" d="M3 19H12"/><path class="ai-sl-8" d="M16 17V21"/><path class="ai-sl-9" d="M16 19H21"/>`,
  lucideSun:
    `<circle cx="12" cy="12" r="4"/>` +
    `<line class="ai-sun-1" pathLength="1" x1="12" y1="4" x2="12" y2="2"/>` +
    `<line class="ai-sun-2" pathLength="1" x1="17.7" y1="6.3" x2="19.1" y2="4.9"/>` +
    `<line class="ai-sun-3" pathLength="1" x1="20" y1="12" x2="22" y2="12"/>` +
    `<line class="ai-sun-4" pathLength="1" x1="17.7" y1="17.7" x2="19.1" y2="19.1"/>` +
    `<line class="ai-sun-5" pathLength="1" x1="12" y1="20" x2="12" y2="22"/>` +
    `<line class="ai-sun-6" pathLength="1" x1="6.3" y1="17.7" x2="4.9" y2="19.1"/>` +
    `<line class="ai-sun-7" pathLength="1" x1="4" y1="12" x2="2" y2="12"/>` +
    `<line class="ai-sun-8" pathLength="1" x1="6.3" y1="6.3" x2="4.9" y2="4.9"/>`,
  lucideTrash2:
    `<g class="ai-trash-lid"><path d="M8 6V4c0-1 1-2 2-2h4c1 0 2 1 2 2v2"/><path d="M3 6h18"/></g>` +
    `<path class="ai-trash-can" d="M19 6v14c0 1-1 2-2 2H7c-1 0-2-1-2-2V6"/>` +
    `<line class="ai-trash-line" x1="10" x2="10" y1="11" y2="17"/><line class="ai-trash-line" x1="14" x2="14" y1="11" y2="17"/>`,
  lucideUserCog:
    `<path class="ai-user-body" d="M10 15H6a4 4 0 0 0-4 4v2"/><circle class="ai-user-head" cx="9" cy="7" r="4"/>` +
    `<g class="ai-user-cog"><path d="m14.305 16.53.923-.382"/><path d="m15.228 13.852-.923-.383"/><path d="m16.852 12.228-.383-.923"/>` +
    `<path d="m16.852 17.772-.383.924"/><path d="m19.148 12.228.383-.923"/><path d="m19.53 18.696-.382-.924"/>` +
    `<path d="m20.772 13.852.924-.383"/><path d="m20.772 16.148.924.383"/><circle cx="18" cy="15" r="3"/></g>`,
  lucideUsers:
    `<path class="ai-users-1" d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2"/>` +
    `<path class="ai-users-2" d="M16 3.128a4 4 0 0 1 0 7.744"/>` +
    `<path class="ai-users-3" d="M22 21v-2a4 4 0 0 0-3-3.87"/>` +
    `<circle class="ai-users-4" cx="9" cy="7" r="4"/>`,
  lucideWallet:
    `<g class="ai-pop"><path d="M19 7V4a1 1 0 0 0-1-1H5a2 2 0 0 0 0 4h15a1 1 0 0 1 1 1v4h-3a2 2 0 0 0 0 4h3a1 1 0 0 0 1-1v-2a1 1 0 0 0-1-1"/>` +
    `<path d="M3 5v14a2 2 0 0 0 2 2h15a1 1 0 0 0 1-1v-4"/></g>`,
};
