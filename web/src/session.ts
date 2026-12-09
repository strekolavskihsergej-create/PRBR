const KEY = 'br_session';

export interface SavedSession {
  username: string;
  token: string;
  server: string;
}

export function loadSession(): SavedSession | null {
  try {
    const raw = localStorage.getItem(KEY);
    if (!raw) return null;
    const s = JSON.parse(raw) as Partial<SavedSession>;
    if (typeof s.username === 'string' && typeof s.token === 'string' && typeof s.server === 'string' && s.token) {
      return { username: s.username, token: s.token, server: s.server };
    }
  } catch {
    // storage unavailable or corrupted: behave as logged out
  }
  return null;
}

export function saveSession(session: SavedSession): void {
  try {
    localStorage.setItem(KEY, JSON.stringify(session));
  } catch {
    // ignore: the player just has to log in again next time
  }
}

export function clearSession(): void {
  try {
    localStorage.removeItem(KEY);
  } catch {
    // ignore
  }
}
