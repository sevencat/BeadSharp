import { describe, expect, it } from 'vitest';

import { StatusIndex } from '../shared/model';
import { categoryFromStatusName, toStatusDef, toTypeDef } from '../shared/types';

/**
 * The dashboard decides "done" from the status *category*, never from the name.
 * A vocabulary that arrives without categories makes finished work render as open,
 * so both the modern object shape and the legacy bare-string shape must resolve.
 */
describe('status vocabulary', () => {
  it('reads categories from the modern {name, category} shape', () => {
    const index = new StatusIndex([
      toStatusDef({ name: 'open', category: 'active' } as never),
      toStatusDef({ name: 'closed', category: 'done' } as never),
    ]);

    expect(index.isDone('closed')).toBe(true);
    expect(index.isDone('open')).toBe(false);
  });

  it('infers bd\u2019s categories when the CLI emits bare strings', () => {
    const index = new StatusIndex(
      ['open', 'in_progress', 'blocked', 'deferred', 'closed'].map(toStatusDef),
    );

    expect(index.isDone('closed')).toBe(true);
    expect(index.category('closed')).toBe('done');
    expect(index.category('in_progress')).toBe('wip');
    expect(index.category('blocked')).toBe('wip');
    expect(index.category('deferred')).toBe('frozen');
    expect(index.category('open')).toBe('active');
  });

  it('keeps a done status out of the open list', () => {
    const index = new StatusIndex(['open', 'closed'].map(toStatusDef));

    const rows = [
      { id: 'a', status: 'open' } as never,
      { id: 'b', status: 'closed' } as never,
    ];
    expect(rows.filter((row) => !index.isDone((row as { status: string }).status)).map((r) => (r as { id: string }).id))
      .toEqual(['a']);
  });

  it('maps unknown names to unspecified rather than guessing done', () => {
    expect(categoryFromStatusName('triage')).toBe('unspecified');
    expect(toStatusDef('triage').category).toBe('unspecified');
  });

  it('accepts bare-string type rows', () => {
    expect(toTypeDef('task')).toEqual({ name: 'task' });
    expect(toTypeDef({ name: 'epic' } as never)).toEqual({ name: 'epic' });
  });
});
