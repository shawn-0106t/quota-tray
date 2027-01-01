// Pure label predicates for the version rows (PLAN §5.1 / §5.4).
//
// The renderers in `main.ts` and `settings.ts` only assign text and `hidden`
// properties; the decisions — which version string, whether a badge exists,
// which note to show — live here so `node --test` can cover them without a
// browser or Tauri IPC. Deliberately imports nothing: a narrow structural type
// is all these functions need, and it keeps `common.ts`'s re-export free of a
// module cycle.

interface CliUpdateLike {
  localVersion?: string | null;
  updateAvailable: boolean;
  checking?: boolean;
}

interface AppUpdateLike {
  current: string;
  latest?: string | null;
  updateAvailable: boolean;
  checkFailed: boolean;
  checked: boolean;
}

// ---- Kimi quota windows (PLAN §5.1) ----
//
// The backend sends only the windows the plan actually returned, already in
// five_hour → weekly → monthly order. The decisions that belong to the panel
// (which cards exist, their fixed labels, and how they are arranged) live here
// so node:test can cover every layout without a DOM.

export type QuotaWindowKind = 'five_hour' | 'weekly' | 'monthly';

export interface QuotaWindow {
  kind: QuotaWindowKind;
  percent: number;
  resetAt?: string | null;
}

export interface QuotaCard {
  kind: QuotaWindowKind;
  label: string;
}

export interface QuotaLayout {
  /** One entry per readout row. Rows after the first are compact, full-width
      secondary cards (only a Weekly on a plan that also reports Monthly). */
  rows: QuotaCard[][];
  /** No window at all: render one neutral `--` placeholder instead of cards. */
  placeholder: boolean;
}

const QUOTA_CARD_LABELS: Record<QuotaWindowKind, string> = {
  five_hour: '5-hour',
  weekly: 'Weekly',
  monthly: 'Monthly',
};

const QUOTA_KINDS: QuotaWindowKind[] = ['five_hour', 'weekly', 'monthly'];

/** Which Kimi quota cards are drawn, in which order, with their fixed labels.
 *
 *  - No windows: one neutral `--` placeholder (no empty labelled cards).
 *  - A Monthly plan puts 5-hour on the left and Monthly on the right.
 *  - Without Monthly, the old Weekly + 5-hour row keeps its original order.
 *  - Weekly alongside Monthly is a compact full-width secondary row below the
 *    top pair. Missing kinds never reserve an empty column or card. */
export function quotaLayout(
  windows?: ReadonlyArray<Pick<QuotaWindow, 'kind'>> | null,
): QuotaLayout {
  const present = new Set<QuotaWindowKind>();
  for (const window of windows ?? []) {
    if (QUOTA_KINDS.includes(window.kind)) present.add(window.kind);
  }
  const five = present.has('five_hour');
  const weekly = present.has('weekly');
  const monthly = present.has('monthly');
  if (!five && !weekly && !monthly) return { rows: [], placeholder: true };

  const card = (kind: QuotaWindowKind): QuotaCard => ({ kind, label: QUOTA_CARD_LABELS[kind] });
  if (!monthly) {
    const row: QuotaCard[] = [];
    if (weekly) row.push(card('weekly'));
    if (five) row.push(card('five_hour'));
    return { rows: [row], placeholder: false };
  }

  const top: QuotaCard[] = [];
  if (five) top.push(card('five_hour'));
  top.push(card('monthly'));
  const rows: QuotaCard[][] = [top];
  if (weekly) rows.push([card('weekly')]);
  return { rows, placeholder: false };
}

/** The Kimi CLI row's version cell (PLAN §5.1). */
export function cliVersionText(u: CliUpdateLike): string {
  if (u.checking) return 'Checking…';
  return u.localVersion ?? 'Not detected';
}

/** The CLI row's `Update` badge: a newer release exists. */
export function cliBadgeVisible(u: CliUpdateLike): boolean {
  return !u.checking && u.updateAvailable;
}

/** The panel header badge (PLAN §5.4). It needs a known version: an
    "available" verdict without one names nothing, so it stays hidden. */
export function panelUpdateBadge(u: AppUpdateLike): { visible: boolean; title: string } {
  const latest = u.updateAvailable ? u.latest : null;
  return latest
    ? { visible: true, title: `Quota Tray ${latest} is available — opens the release page` }
    : { visible: false, title: '' };
}

/** The settings `App` row: `1.0.4 → 1.0.5` when a newer release is known. */
export function appVersionText(s: AppUpdateLike): string {
  return s.updateAvailable && s.latest ? `${s.current} → ${s.latest}` : s.current;
}

/** Shared by the note and by `settings.ts`'s IPC-rejection branch: one copy of
    a user-visible sentence, so the two paths cannot drift. */
export const UPDATE_CHECK_FAILED = 'Check failed — click Check for updates to retry';

/** The settings `App` note. `null` means "hide the row": no answer has landed
    yet, and "Up to date." would answer a question nobody asked. A failed check
    is muted guidance, not a failure (PLAN §3.5). */
export function appUpdateNote(s: AppUpdateLike): string | null {
  if (!s.checked) return null;
  if (s.checkFailed) return UPDATE_CHECK_FAILED;
  if (s.updateAvailable) return 'A newer version is available. Download it over this exe.';
  return 'Up to date.';
}

/** The release-page button is useful only when a newer release is known. */
export function appReleaseButtonVisible(s: AppUpdateLike): boolean {
  return s.updateAvailable;
}
