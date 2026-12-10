import type { FactionId } from './factions';
import type { WeaponType } from './systems/WeaponSystem';

export interface Vec3 {
  x: number;
  y: number;
  z: number;
}

export interface WeaponAmmo {
  pistol: number;
  uzi: number;
}

export interface Profile {
  username: string;
  money: number;
  health: number;
  armor: number;
  position: Vec3 | null;
  weapons: WeaponAmmo;
  currentWeapon: WeaponType;
  faction: FactionId;
  /** Chosen civilian look (a letter from CIVILIAN_LETTERS), '' for the default one. */
  skin: string;
  /** Gang name, '' when not in one. */
  gang: string;
  stats: { jobsDone: number; arrests: number };
}

export interface SaveState {
  money: number;
  health: number;
  armor: number;
  position: Vec3;
  weapons: WeaponAmmo;
  currentWeapon: WeaponType;
}

export type AuthRequest =
  | { mode: 'login' | 'register'; username: string; password: string }
  | { mode: 'token'; username: string; token: string };

export type AuthResult =
  | { ok: true; token: string | null; profile: Profile }
  | { ok: false; code: string; message: string };

export type ChatChannel = 'global' | 'local' | 'me' | 'do' | 'gang';

export interface ChatMessage {
  channel: ChatChannel;
  from: string;
  text: string;
}

export type FactionResult = { ok: true; faction: FactionId } | { ok: false; code: string; message: string };

export type SkinResult = { ok: true; skin: string } | { ok: false; code: string; message: string };

export interface BoardRow { username: string; value: number }
export interface Leaderboard { money: BoardRow[]; jobs: BoardRow[]; arrests: BoardRow[] }
export type BoardResult = { ok: true; board: Leaderboard } | { ok: false; code: string; message: string };
