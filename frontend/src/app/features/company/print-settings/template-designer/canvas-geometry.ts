/**
 * The document designer's geometry (module 01d), kept pure so it can be tested: snapping to the page and to other
 * elements with guide lines and equal-spacing marks, align and distribute, resizing a turned box from any handle, turning,
 * and fitting a design to another page size. All values are mm inside the page margins.
 */
import { CanvasElement, CanvasPage, contentHeight, contentWidth, isThermal } from './canvas.model';

export interface Rect {
  x: number;
  y: number;
  w: number;
  h: number;
}

/** A guide line: vertical (`x` set) or horizontal (`y` set), drawn from `from` to `to` along it. */
export interface Guide {
  axis: 'x' | 'y';
  at: number;
  from: number;
  to: number;
}

/** An equal-spacing mark: a gap of `size` mm between `from` and `to` on an axis, at `at` across it. */
export interface Spacing {
  axis: 'x' | 'y';
  from: number;
  to: number;
  at: number;
}

export interface SnapResult {
  dx: number;
  dy: number;
  guides: Guide[];
  spacings: Spacing[];
}

const round = (v: number) => Math.round(v * 100) / 100;

/** The box around several boxes. */
export function bounds(rects: Rect[]): Rect {
  if (!rects.length) return { x: 0, y: 0, w: 0, h: 0 };
  const x = Math.min(...rects.map((r) => r.x));
  const y = Math.min(...rects.map((r) => r.y));
  const r = Math.max(...rects.map((b) => b.x + b.w));
  const b = Math.max(...rects.map((b) => b.y + b.h));
  return { x, y, w: r - x, h: b - y };
}

/** The upright box a turned element covers. */
export function rotatedBounds(e: Rect & { rotation?: number }): Rect {
  const a = ((e.rotation ?? 0) * Math.PI) / 180;
  if (!a) return { x: e.x, y: e.y, w: e.w, h: e.h };
  const cos = Math.abs(Math.cos(a));
  const sin = Math.abs(Math.sin(a));
  const w = e.w * cos + e.h * sin;
  const h = e.w * sin + e.h * cos;
  const cx = e.x + e.w / 2;
  const cy = e.y + e.h / 2;
  return { x: cx - w / 2, y: cy - h / 2, w, h };
}

function axisSnap(moving: number[], targets: { v: number; rect: Rect | null }[], tolerance: number): { delta: number; hits: { v: number; rect: Rect | null }[] } | null {
  let best: number | null = null;
  for (const m of moving)
    for (const t of targets) {
      const d = t.v - m;
      if (Math.abs(d) <= tolerance && (best === null || Math.abs(d) < Math.abs(best))) best = d;
    }
  if (best === null) return null;
  const delta = best;
  const hits = targets.filter((t) => moving.some((m) => Math.abs(m + delta - t.v) < 0.01));
  return { delta, hits };
}

/**
 * Where a moved box should land: its edges or centre snap to the page's edges and centre and to the other elements' edges
 * and centres within `tolerance` mm, or to an equal gap between neighbours. Returns the correction and what to draw.
 */
export function snapMove(box: Rect, others: Rect[], width: number, height: number, tolerance: number): SnapResult {
  const page: Rect = { x: 0, y: 0, w: width, h: height };
  const xs = [
    ...[0, width / 2, width].map((v) => ({ v, rect: page })),
    ...others.flatMap((o) => [o.x, o.x + o.w / 2, o.x + o.w].map((v) => ({ v, rect: o }))),
  ];
  const ys = [
    ...[0, height / 2, height].map((v) => ({ v, rect: page })),
    ...others.flatMap((o) => [o.y, o.y + o.h / 2, o.y + o.h].map((v) => ({ v, rect: o }))),
  ];
  const sx = axisSnap([box.x, box.x + box.w / 2, box.x + box.w], xs, tolerance);
  const sy = axisSnap([box.y, box.y + box.h / 2, box.y + box.h], ys, tolerance);
  let dx = sx?.delta ?? 0;
  let dy = sy?.delta ?? 0;
  const spacings: Spacing[] = [];

  // equal gaps: between the nearest neighbours on each side, or the same gap as the next pair along
  const gx = equalGap(box, others, 'x', tolerance);
  if (gx && (!sx || Math.abs(gx.delta) < Math.abs(sx.delta))) {
    dx = gx.delta;
    spacings.push(...gx.marks);
  }
  const gy = equalGap(box, others, 'y', tolerance);
  if (gy && (!sy || Math.abs(gy.delta) < Math.abs(sy.delta))) {
    dy = gy.delta;
    spacings.push(...gy.marks);
  }

  const moved = { ...box, x: box.x + dx, y: box.y + dy };
  const guides: Guide[] = [];
  if (sx && dx === sx.delta)
    for (const v of new Set(sx.hits.map((h) => round(h.v)))) {
      const rects = sx.hits.filter((h) => round(h.v) === v).map((h) => h.rect!);
      const span = bounds([moved, ...rects.map((r) => (r === page ? { ...r, h: 0, y: moved.y } : r))]);
      guides.push({ axis: 'x', at: v, from: rects.includes(page) ? 0 : span.y, to: rects.includes(page) ? height : span.y + span.h });
    }
  if (sy && dy === sy.delta)
    for (const v of new Set(sy.hits.map((h) => round(h.v)))) {
      const rects = sy.hits.filter((h) => round(h.v) === v).map((h) => h.rect!);
      const span = bounds([moved, ...rects.map((r) => (r === page ? { ...r, w: 0, x: moved.x } : r))]);
      guides.push({ axis: 'y', at: v, from: rects.includes(page) ? 0 : span.x, to: rects.includes(page) ? width : span.x + span.w });
    }
  return { dx: round(dx), dy: round(dy), guides, spacings };
}

function equalGap(box: Rect, others: Rect[], axis: 'x' | 'y', tolerance: number): { delta: number; marks: Spacing[] } | null {
  const pos = (r: Rect) => (axis === 'x' ? r.x : r.y);
  const size = (r: Rect) => (axis === 'x' ? r.w : r.h);
  const crossPos = (r: Rect) => (axis === 'x' ? r.y : r.x);
  const crossSize = (r: Rect) => (axis === 'x' ? r.h : r.w);
  // only boxes in the same row (x) or column (y)
  const row = others.filter((o) => crossPos(o) < crossPos(box) + crossSize(box) && crossPos(o) + crossSize(o) > crossPos(box));
  const before = row.filter((o) => pos(o) + size(o) <= pos(box) + tolerance).sort((a, b) => pos(b) + size(b) - (pos(a) + size(a)));
  const after = row.filter((o) => pos(o) >= pos(box) + size(box) - tolerance).sort((a, b) => pos(a) - pos(b));
  const at = (a: Rect, b: Rect) => {
    const top = Math.max(crossPos(a), crossPos(b));
    const bottom = Math.min(crossPos(a) + crossSize(a), crossPos(b) + crossSize(b));
    return top < bottom ? (top + bottom) / 2 : (crossPos(a) + crossSize(a) / 2 + crossPos(b) + crossSize(b) / 2) / 2;
  };
  const candidates: { delta: number; marks: Spacing[] }[] = [];
  const a = before[0];
  const b = after[0];
  if (a && b) {
    const target = (pos(a) + size(a) + pos(b) - size(box)) / 2;
    const delta = target - pos(box);
    const start = target;
    candidates.push({
      delta,
      marks: [
        { axis, from: pos(a) + size(a), to: start, at: at(a, box) },
        { axis, from: start + size(box), to: pos(b), at: at(box, b) },
      ],
    });
  }
  if (a && before[1]) {
    const gap = pos(a) - (pos(before[1]) + size(before[1]));
    if (gap > 0) {
      const target = pos(a) + size(a) + gap;
      candidates.push({
        delta: target - pos(box),
        marks: [
          { axis, from: pos(before[1]) + size(before[1]), to: pos(a), at: at(before[1], a) },
          { axis, from: pos(a) + size(a), to: target, at: at(a, box) },
        ],
      });
    }
  }
  if (b && after[1]) {
    const gap = pos(after[1]) - (pos(b) + size(b));
    if (gap > 0) {
      const target = pos(b) - gap - size(box);
      candidates.push({
        delta: target - pos(box),
        marks: [
          { axis, from: target + size(box), to: pos(b), at: at(box, b) },
          { axis, from: pos(b) + size(b), to: pos(after[1]), at: at(b, after[1]) },
        ],
      });
    }
  }
  const best = candidates.filter((c) => Math.abs(c.delta) <= tolerance).sort((p, q) => Math.abs(p.delta) - Math.abs(q.delta))[0];
  return best ?? null;
}

/** Snaps one value (a resized edge) to the page and other elements; returns the snapped value and its guide. */
export function snapEdge(value: number, axis: 'x' | 'y', others: Rect[], width: number, height: number, tolerance: number): { value: number; guide: Guide | null } {
  const limit = axis === 'x' ? width : height;
  const targets = [0, limit / 2, limit, ...others.flatMap((o) => (axis === 'x' ? [o.x, o.x + o.w / 2, o.x + o.w] : [o.y, o.y + o.h / 2, o.y + o.h]))];
  let best: number | null = null;
  for (const t of targets) if (Math.abs(t - value) <= tolerance && (best === null || Math.abs(t - value) < Math.abs(best - value))) best = t;
  if (best === null) return { value, guide: null };
  return { value: best, guide: { axis, at: best, from: 0, to: axis === 'x' ? height : width } };
}

// ---- Resize and turn ----

/** A handle: -1 / 0 / 1 on each axis (left / middle / right, top / middle / bottom). */
export interface Handle {
  sx: -1 | 0 | 1;
  sy: -1 | 0 | 1;
}

export const HANDLES: (Handle & { key: string; cursor: string })[] = [
  { key: 'nw', sx: -1, sy: -1, cursor: 'nwse-resize' }, { key: 'n', sx: 0, sy: -1, cursor: 'ns-resize' }, { key: 'ne', sx: 1, sy: -1, cursor: 'nesw-resize' },
  { key: 'e', sx: 1, sy: 0, cursor: 'ew-resize' }, { key: 'se', sx: 1, sy: 1, cursor: 'nwse-resize' }, { key: 's', sx: 0, sy: 1, cursor: 'ns-resize' },
  { key: 'sw', sx: -1, sy: 1, cursor: 'nesw-resize' }, { key: 'w', sx: -1, sy: 0, cursor: 'ew-resize' },
];

/**
 * A box resized by dragging a handle by (dx, dy) on the page: the opposite side stays put, also when the box is turned.
 * `keepRatio` (Shift on a corner) keeps its proportions. Never smaller than `min` mm.
 */
export function resize(start: Rect, rotation: number, h: Handle, dx: number, dy: number, keepRatio = false, min = 1): Rect {
  const a = (rotation * Math.PI) / 180;
  const cos = Math.cos(a);
  const sin = Math.sin(a);
  // the pointer's move in the box's own axes
  const lx = dx * cos + dy * sin;
  const ly = -dx * sin + dy * cos;
  let w = h.sx ? Math.max(min, start.w + h.sx * lx) : start.w;
  let hh = h.sy ? Math.max(min, start.h + h.sy * ly) : start.h;
  if (keepRatio && h.sx && h.sy && start.w > 0 && start.h > 0) {
    const k = Math.max(w / start.w, hh / start.h);
    w = Math.max(min, start.w * k);
    hh = Math.max(min, start.h * k);
  }
  const dw = w - start.w;
  const dh = hh - start.h;
  // the centre moves half the growth towards the dragged side, turned back onto the page
  const cxl = (h.sx * dw) / 2;
  const cyl = (h.sy * dh) / 2;
  const cx = start.x + start.w / 2 + cxl * cos - cyl * sin;
  const cy = start.y + start.h / 2 + cxl * sin + cyl * cos;
  return { x: round(cx - w / 2), y: round(cy - hh / 2), w: round(w), h: round(hh) };
}

/** The turn (degrees, -180..180) that points the box's top at the pointer; Shift steps by 15°, else it sticks to right angles. */
export function angleTo(cx: number, cy: number, px: number, py: number, step: boolean): number {
  let deg = (Math.atan2(py - cy, px - cx) * 180) / Math.PI + 90;
  if (step) deg = Math.round(deg / 15) * 15;
  else for (const right of [-180, -90, 0, 90, 180, 270]) if (Math.abs(deg - right) < 3) deg = right;
  return normalizeAngle(deg);
}

export function normalizeAngle(deg: number): number {
  let d = deg % 360;
  if (d > 180) d -= 360;
  if (d <= -180) d += 360;
  return round(d);
}

// ---- Align and distribute ----

export type AlignTo = 'left' | 'center' | 'right' | 'top' | 'middle' | 'bottom';

/** Lines the boxes up: on each other (several) or on the page (one). Returns the new positions by id. */
export function align<T extends Rect & { id: string }>(items: T[], to: AlignTo, width: number, height: number): Map<string, { x: number; y: number }> {
  const area = items.length > 1 ? bounds(items) : { x: 0, y: 0, w: width, h: height };
  const out = new Map<string, { x: number; y: number }>();
  for (const e of items) {
    let { x, y } = e;
    if (to === 'left') x = area.x;
    if (to === 'center') x = area.x + (area.w - e.w) / 2;
    if (to === 'right') x = area.x + area.w - e.w;
    if (to === 'top') y = area.y;
    if (to === 'middle') y = area.y + (area.h - e.h) / 2;
    if (to === 'bottom') y = area.y + area.h - e.h;
    out.set(e.id, { x: round(x), y: round(y) });
  }
  return out;
}

/** Equal gaps between three or more boxes, the first and last staying put. */
export function distribute<T extends Rect & { id: string }>(items: T[], axis: 'x' | 'y'): Map<string, { x: number; y: number }> {
  const out = new Map<string, { x: number; y: number }>();
  if (items.length < 3) return out;
  const pos = (r: Rect) => (axis === 'x' ? r.x : r.y);
  const size = (r: Rect) => (axis === 'x' ? r.w : r.h);
  const sorted = [...items].sort((a, b) => pos(a) - pos(b));
  const first = sorted[0];
  const last = sorted[sorted.length - 1];
  const total = pos(last) + size(last) - pos(first);
  const gap = (total - sorted.reduce((s, r) => s + size(r), 0)) / (sorted.length - 1);
  let at = pos(first);
  for (const e of sorted) {
    out.set(e.id, axis === 'x' ? { x: round(at), y: e.y } : { x: e.x, y: round(at) });
    at += size(e) + gap;
  }
  return out;
}

// ---- Keeping things on the page ----

/** Keeps a box inside the printable area (a roll has no fixed length to keep to below). */
export function keepOnPage(r: Rect, width: number, height: number | null): Rect {
  const w = Math.min(r.w, width);
  const x = Math.min(Math.max(r.x, 0), width - w);
  if (height === null) return { ...r, w, x: round(x), y: round(Math.max(r.y, 0)) };
  const h = Math.min(r.h, height);
  const y = Math.min(Math.max(r.y, 0), height - h);
  return { x: round(x), y: round(y), w: round(w), h: round(h) };
}

/** How far a group may move so none of it leaves the printable area. */
export function clampMove(group: Rect[], dx: number, dy: number, width: number, height: number | null): [number, number] {
  if (!group.length) return [0, 0];
  const minDx = Math.max(...group.map((e) => -e.x));
  const maxDx = Math.min(...group.map((e) => width - e.w - e.x));
  const minDy = Math.max(...group.map((e) => -e.y));
  const maxDy = height === null ? Infinity : Math.min(...group.map((e) => height - e.h - e.y));
  return [Math.min(Math.max(dx, minDx), maxDx), Math.min(Math.max(dy, minDy), maxDy)];
}

/**
 * The design moved to another page: positions and sizes follow the printable area (across and down), text and tables
 * shrink or grow by the smaller of the two, so text still fits the boxes it was placed in and nothing overlaps.
 * A roll keeps its length; elements follow its width.
 */
export function fitToPage(elements: CanvasElement[], from: CanvasPage, to: CanvasPage): CanvasElement[] {
  const kx = contentWidth(to) / contentWidth(from);
  const ky = isThermal(to.format) || isThermal(from.format) ? kx : contentHeight(to) / contentHeight(from);
  const k = Math.min(kx, ky);
  const font = k;
  const r2 = (v: number) => Math.round(v * 100) / 100;
  return elements.map((e) => ({
    ...e,
    x: r2(e.x * kx),
    y: r2(e.y * ky),
    w: r2(Math.max(1, e.w * kx)),
    h: r2(Math.max(1, e.type === 'Line' ? e.h : e.type === 'Qr' || e.type === 'Image' ? e.h * k : e.h * ky)),
    style: { ...e.style, fontSize: r2(Math.max(4, e.style.fontSize * font)), padding: r2(e.style.padding * k), radius: r2(e.style.radius * k) },
    table: e.table
      ? {
          ...e.table, headerSize: r2(Math.max(4, e.table.headerSize * font)), bodySize: r2(Math.max(4, e.table.bodySize * font)),
          padding: r2(e.table.padding * k), columns: e.table.columns.map((c) => ({ ...c, width: r2(Math.max(2, c.width * kx)) })),
        }
      : e.table,
  }));
}

/** Moves the boundary after column `index` by `dx` mm (of the table's width), keeping the table as wide as it is. */
export function resizeColumns(widths: number[], tableWidth: number, index: number, dx: number, min = 4): number[] {
  const total = widths.reduce((s, w) => s + w, 0);
  if (index < 0 || index >= widths.length - 1 || total <= 0) return widths;
  const k = total / tableWidth; // column units per mm on the page
  const d = dx * k;
  const minUnits = min * k;
  const a = widths[index];
  const b = widths[index + 1];
  const move = Math.min(Math.max(d, minUnits - a), b - minUnits);
  const out = [...widths];
  out[index] = Math.round((a + move) * 100) / 100;
  out[index + 1] = Math.round((b - move) * 100) / 100;
  return out;
}
