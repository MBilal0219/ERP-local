/**
 * Undo / redo for the label designer: snapshots of the draft (as JSON), newest last. A drag, a run of arrow-key nudges
 * or typing in one box is merged into one step, so Ctrl+Z takes back the whole move, not every pixel of it.
 */
export class DesignerHistory {
  private past: string[] = [];
  private future: string[] = [];
  private current: string | null = null;

  constructor(private readonly limit = 100) {}

  get canUndo(): boolean {
    return this.past.length > 0;
  }

  get canRedo(): boolean {
    return this.future.length > 0;
  }

  /** Starts over from this state (a template opened). */
  reset(state: string): void {
    this.past = [];
    this.future = [];
    this.current = state;
  }

  /** Takes this state as the present without a step (the saved copy the server sent back). */
  rebase(state: string): void {
    this.current = state;
  }

  /** A change. `merge` folds it into the last step (still dragging, still typing). */
  record(state: string, merge: boolean): boolean {
    if (state === this.current) return false;
    if (this.current !== null && !(merge && this.past.length)) {
      this.past.push(this.current);
      if (this.past.length > this.limit) this.past.shift();
    }
    this.future = [];
    this.current = state;
    return true;
  }

  undo(): string | null {
    const previous = this.past.pop();
    if (previous === undefined || this.current === null) return null;
    this.future.push(this.current);
    this.current = previous;
    return previous;
  }

  redo(): string | null {
    const next = this.future.pop();
    if (next === undefined || this.current === null) return null;
    this.past.push(this.current);
    this.current = next;
    return next;
  }
}
