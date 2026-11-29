import { invoke } from '@tauri-apps/api/core';
import { listen } from '@tauri-apps/api/event';
import './theme.css';
import './skills.css';
import { initTheme } from './common';

// Mirrors skills::SkillInfo (camelCase)
interface SkillInfo {
  id: string;
  name: string;
  description: string;
  source: string; // "Kimi Code" | "Agents" | "Plugin: <name>"
}

function el<T extends HTMLElement>(id: string): T {
  return document.getElementById(id) as T;
}

/** Render the grouped list. All user-controlled text goes through
    textContent — never innerHTML. */
function render(skills: SkillInfo[]): void {
  const list = el('list');
  list.replaceChildren();
  el('summary-text').textContent = skills.length ? `${skills.length} skills` : 'No skills found';

  let lastSource = '';
  for (const s of skills) {
    if (s.source !== lastSource) {
      lastSource = s.source;
      const group = document.createElement('div');
      group.className = 'group-title';
      group.textContent = s.source;
      list.appendChild(group);
    }
    const item = document.createElement('div');
    item.className = 'skill';

    const head = document.createElement('div');
    head.className = 'skill-head';
    const name = document.createElement('span');
    name.className = 'skill-name';
    name.textContent = s.name;
    head.appendChild(name);

    const desc = document.createElement('div');
    desc.className = 'skill-desc';
    desc.textContent = s.description || '(no description)';
    if (s.description) item.title = s.description;

    item.appendChild(head);
    item.appendChild(desc);
    list.appendChild(item);
  }
}

/** A scan is in flight: a second Refresh would run a second `skills::scan` and
    the last resolver would win both the list and the backend cache. */
let loading = false;
/** A Refresh clicked while a scan was running; served when that scan lands. */
let pendingRefresh = false;

/** Load from the backend cache; refresh=true forces a rescan (SPEC 21.2). */
async function load(refresh: boolean): Promise<void> {
  if (loading) {
    // Dropping the click made the Refresh button a no-op for the whole first
    // scan; remember it instead and run it once.
    if (refresh) pendingRefresh = true;
    return;
  }
  loading = true;
  try {
    render(await invoke<SkillInfo[]>('get_skills', { refresh }));
  } catch {
    // The rows on screen belong to the previous successful load; leaving them
    // under a failure banner reads as "this is the current list".
    el('list').replaceChildren();
    el('summary-text').textContent = 'Failed to load skills';
  } finally {
    loading = false;
  }
  if (pendingRefresh) {
    pendingRefresh = false;
    load(true).catch(() => undefined);
  }
}

window.addEventListener('DOMContentLoaded', async () => {
  // Event-driven only: the window page loads hidden at app start, so the scan
  // must NOT run here — it runs when open_skills emits 'skills-show'
  // (SPEC 21.2: zero cost until the window is actually opened).
  // Registered BEFORE initTheme's await so an early 'skills-show' (e.g. from
  // --test-ui or a fast tray-menu open) can never be missed. NOT awaited:
  // registration must never block the rest of the init.
  listen('skills-show', () => {
    load(false).catch(() => undefined);
  }).catch(() => undefined);

  try {
    await initTheme();
  } catch {
    /* backend unavailable: keep default theme */
  }

  el('btn-refresh').addEventListener('click', () => {
    load(true).catch(() => undefined);
  });
  el('btn-close').addEventListener('click', () => {
    invoke('close_skills').catch(() => undefined);
  });

  // Custom title bar drag (same pattern as settings.ts)
  el('titlebar').addEventListener('mousedown', (e) => {
    if (e.button !== 0) return;
    if ((e.target as HTMLElement).closest('.chrome-close')) return;
    invoke('start_drag').catch(() => undefined);
  });
});
