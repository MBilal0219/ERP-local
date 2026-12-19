import { DesignerHistory } from './designer-history';
import { uniqueName } from './label-designer';

describe('DesignerHistory', () => {
  it('undoes and redoes step by step', () => {
    const h = new DesignerHistory();
    h.reset('a');
    h.record('b', false);
    h.record('c', false);
    expect(h.undo()).toBe('b');
    expect(h.undo()).toBe('a');
    expect(h.undo()).toBeNull();
    expect(h.redo()).toBe('b');
    expect(h.redo()).toBe('c');
    expect(h.redo()).toBeNull();
  });

  it('merges a drag into one step', () => {
    const h = new DesignerHistory();
    h.reset('start');
    h.record('x1', false);
    h.record('x2', true);
    h.record('x3', true);
    expect(h.undo()).toBe('start');
    expect(h.canUndo).toBe(false);
  });

  it('a new change after undo drops the redo steps', () => {
    const h = new DesignerHistory();
    h.reset('a');
    h.record('b', false);
    h.undo();
    h.record('z', false);
    expect(h.canRedo).toBe(false);
    expect(h.undo()).toBe('a');
  });

  it('ignores the same state and a rebase is not a step', () => {
    const h = new DesignerHistory();
    h.reset('a');
    expect(h.record('a', false)).toBe(false);
    h.record('b', false);
    h.rebase('b-saved');
    expect(h.undo()).toBe('a');
    expect(h.redo()).toBe('b-saved');
  });

  it('keeps at most the limit', () => {
    const h = new DesignerHistory(3);
    h.reset('0');
    for (let i = 1; i <= 6; i++) h.record(String(i), false);
    let steps = 0;
    while (h.undo() !== null) steps++;
    expect(steps).toBe(3);
  });
});

describe('uniqueName', () => {
  it('numbers a name that is taken', () => {
    expect(uniqueName('New label', [])).toBe('New label');
    expect(uniqueName('New label', ['new label'])).toBe('New label 2');
    expect(uniqueName('New label', ['New label', 'New label 2'])).toBe('New label 3');
  });
});
