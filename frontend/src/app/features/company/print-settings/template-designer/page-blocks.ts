import { BLOCK_KEYS, BlockKey, BlockStyle, defaultOrder, PrintDesign } from '../print-settings.api';

/** A part of the page body as the design has it (its defaults when the design says nothing). */
export function blockStyle(d: PrintDesign, key: BlockKey): BlockStyle {
  return d.blocks?.find((b) => b.key === key) ?? { key, hidden: false, scale: 100, order: defaultOrder(key) };
}

/** Only the parts that differ from their defaults are kept, so an untouched page stays as it ships. */
function tidy(blocks: BlockStyle[]): BlockStyle[] | null {
  const kept = blocks.filter((b) => b.hidden || b.scale !== 100 || b.order !== defaultOrder(b.key));
  return kept.length ? kept : null;
}

export function patchBlock(d: PrintDesign, key: BlockKey, change: Partial<Omit<BlockStyle, 'key'>>): PrintDesign {
  const all = BLOCK_KEYS.map((k) => (k === key ? { ...blockStyle(d, k), ...change } : blockStyle(d, k)));
  return { ...d, blocks: tidy(all) };
}

/** The parts in the order they print. */
export function orderedKeys(d: PrintDesign): BlockKey[] {
  return [...BLOCK_KEYS].sort((a, b) => blockStyle(d, a).order - blockStyle(d, b).order || BLOCK_KEYS.indexOf(a) - BLOCK_KEYS.indexOf(b));
}

/**
 * Swaps a part with its neighbour on the page (the next one up or down that this document shows); the other parts keep
 * their places. Orders are renumbered 0, 2, 4… so they stay inside what the server takes.
 */
export function swapBlocks(d: PrintDesign, key: BlockKey, neighbour: BlockKey): PrintDesign {
  const keys = orderedKeys(d);
  const a = keys.indexOf(key);
  const b = keys.indexOf(neighbour);
  if (a < 0 || b < 0) return d;
  [keys[a], keys[b]] = [keys[b], keys[a]];
  const all = keys.map((k, i) => ({ ...blockStyle(d, k), order: i * 2 }));
  return { ...d, blocks: tidy(all) };
}
