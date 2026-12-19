import { PrintDesign } from '../print-settings.api';
import { blockStyle, orderedKeys, patchBlock, swapBlocks } from './page-blocks';

describe('page blocks', () => {
  const design = { blocks: null } as unknown as PrintDesign;

  it('reads defaults until a part is changed, and keeps only changed parts', () => {
    expect(blockStyle(design, 'terms')).toEqual({ key: 'terms', hidden: false, scale: 100, order: 18 });
    const bigger = patchBlock(design, 'lines', { scale: 120 });
    expect(bigger.blocks).toEqual([{ key: 'lines', hidden: false, scale: 120, order: 8 }]);
    expect(patchBlock(bigger, 'lines', { scale: 100 }).blocks).toBeNull();
  });

  it('swaps a part with its neighbour and leaves the rest in place', () => {
    const moved = swapBlocks(design, 'parties', 'facts');
    expect(orderedKeys(moved).slice(0, 4)).toEqual(['head', 'parties', 'facts', 'note']);
    expect(moved.blocks?.map((b) => b.key).sort()).toEqual(['facts', 'parties']);
    // back again = as it ships
    expect(swapBlocks(moved, 'parties', 'facts').blocks).toBeNull();
  });
});
