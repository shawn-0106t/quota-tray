// Kimi quota card layout (PLAN §5.1). The renderer in main.ts only builds a
// node for each card this function names, so these cases pin both the labels
// and the fact that an absent window never reserves an empty card/column.

import test from 'node:test';
import assert from 'node:assert/strict';
import { quotaLayout } from '../../src/view.ts';

const labels = (windows: Array<{ kind: 'five_hour' | 'weekly' | 'monthly' }>) => {
  const layout = quotaLayout(windows);
  return { ...layout, rows: layout.rows.map((row) => row.map((card) => card.label)) };
};

test('a Monthly plan puts 5-hour on the left and Monthly on the right', () => {
  assert.deepEqual(labels([{ kind: 'five_hour' }, { kind: 'monthly' }]), {
    rows: [['5-hour', 'Monthly']],
    placeholder: false,
  });
  const cards = quotaLayout([{ kind: 'five_hour' }, { kind: 'monthly' }]).rows.flat();
  assert.deepEqual(cards, [
    { kind: 'five_hour', label: '5-hour' },
    { kind: 'monthly', label: 'Monthly' },
  ]);
});

test('a plan with no Monthly keeps the original Weekly + 5-hour order', () => {
  assert.deepEqual(labels([{ kind: 'five_hour' }, { kind: 'weekly' }]), {
    rows: [['Weekly', '5-hour']],
    placeholder: false,
  });
});

test('Weekly beside Monthly is one compact full-width row below 5-hour + Monthly', () => {
  assert.deepEqual(labels([{ kind: 'five_hour' }, { kind: 'weekly' }, { kind: 'monthly' }]), {
    rows: [['5-hour', 'Monthly'], ['Weekly']],
    placeholder: false,
  });
  // Input order is the backend's canonical order, but the layout must not
  // depend on it: a shuffled list still renders 5-hour then Monthly on top.
  assert.deepEqual(labels([{ kind: 'monthly' }, { kind: 'weekly' }, { kind: 'five_hour' }]), {
    rows: [['5-hour', 'Monthly'], ['Weekly']],
    placeholder: false,
  });
});

test('absent windows produce no card nodes and never invent an empty column', () => {
  for (const empty of [[], null, undefined]) {
    const layout = quotaLayout(empty);
    assert.deepEqual(layout, { rows: [], placeholder: true });
    assert.deepEqual(layout.rows.flat(), []);
  }
  // One missing partner leaves one card, not a labelled placeholder card.
  assert.deepEqual(labels([{ kind: 'five_hour' }]), { rows: [['5-hour']], placeholder: false });
  assert.deepEqual(labels([{ kind: 'monthly' }]), { rows: [['Monthly']], placeholder: false });
  assert.deepEqual(labels([{ kind: 'weekly' }]), { rows: [['Weekly']], placeholder: false });
  assert.deepEqual(labels([{ kind: 'weekly' }, { kind: 'monthly' }]), {
    rows: [['Monthly'], ['Weekly']],
    placeholder: false,
  });
});

test('unknown kinds are ignored and a kind is never drawn twice', () => {
  assert.deepEqual(quotaLayout([{ kind: 'bonus' } as never]), { rows: [], placeholder: true });
  assert.deepEqual(
    labels([{ kind: 'monthly' }, { kind: 'monthly' }, { kind: 'monthly' }]),
    { rows: [['Monthly']], placeholder: false },
  );
});
