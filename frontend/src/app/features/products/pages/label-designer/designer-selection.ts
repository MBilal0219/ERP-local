/** Multi-select on the label designer canvas (module 06b): drag a box over elements, move several together. */

export interface Box {
  x: number;
  y: number;
  w: number;
  h: number;
}

/** The box from two corners in any order. */
export function boxFrom(x0: number, y0: number, x1: number, y1: number): Box {
  return { x: Math.min(x0, x1), y: Math.min(y0, y1), w: Math.abs(x1 - x0), h: Math.abs(y1 - y0) };
}

/** Elements the drawn box touches (a line, with no height, counts when the box crosses it). */
export function hitsInBox<T extends Box & { id: string }>(elements: T[], box: Box): string[] {
  return elements
    .filter((e) => e.x <= box.x + box.w && e.x + e.w >= box.x && e.y <= box.y + box.h && e.y + e.h >= box.y)
    .map((e) => e.id);
}

/** How far a group can move: the asked step, cut so no element leaves the label. */
export function clampGroupMove(group: Box[], dx: number, dy: number, widthMm: number, heightMm: number): [number, number] {
  if (!group.length) return [0, 0];
  const minDx = Math.max(...group.map((e) => -e.x));
  const maxDx = Math.min(...group.map((e) => widthMm - e.w - e.x));
  const minDy = Math.max(...group.map((e) => -e.y));
  const maxDy = Math.min(...group.map((e) => heightMm - e.h - e.y));
  return [Math.min(Math.max(dx, minDx), maxDx), Math.min(Math.max(dy, minDy), maxDy)];
}
