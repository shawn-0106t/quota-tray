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
}

interface AppUpdateLike {
  current: string;
  latest?: string | null;
  updateAvailable: boolean;
  checkFailed: boolean;
  checked: boolean;
}

/** The Kimi CLI row's version cell (PLAN §5.1). */
export function cliVersionText(u: CliUpdateLike): string {
  return u.localVersion ?? 'Not detected';
}

/** The CLI row's `Update` badge: a newer release exists. */
export function cliBadgeVisible(u: CliUpdateLike): boolean {
  return u.updateAvailable;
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
