/** Roles a player can hold. The server owns the value (persisted, rate limited); the client only displays it. */
export type FactionId = 'civilian' | 'police' | 'gang' | 'taxi';

export interface FactionDef {
  id: FactionId;
  name: string;
  emoji: string;
  /** Nametag / minimap colour. */
  color: string;
  /** Kenney skin letter reserved for this role (null: the civilian pool). */
  skin: string | null;
  perk: string;
}

export const FACTIONS: Record<FactionId, FactionDef> = {
  civilian: { id: 'civilian', name: 'Гражданский', emoji: '🙂', color: '#ffffff', skin: null, perk: 'Без обязательств' },
  police: {
    id: 'police', name: 'Полиция', emoji: '👮', color: '#4d8dff', skin: 'j',
    perk: 'Задерживайте игроков в розыске за награду, стрельба не даёт розыск, выдают пистолет',
  },
  gang: { id: 'gang', name: 'Банда', emoji: '🕶️', color: '#ff5555', skin: 'q', perk: 'Ограбления приносят на 30% больше' },
  taxi: { id: 'taxi', name: 'Таксист', emoji: '🚕', color: '#ffcc00', skin: 'd', perk: 'Заказы такси оплачиваются в 1,5 раза выше' },
};

export const FACTION_IDS = Object.keys(FACTIONS) as FactionId[];

export function isFaction(v: unknown): v is FactionId {
  return typeof v === 'string' && v in FACTIONS;
}

const skinPath = (letter: string) => `characters/character-${letter}.glb`;

/** Skins that look like regular people: the role skins and the fantasy ones (robots, orcs...) are excluded. */
export const CIVILIAN_LETTERS = ['a', 'b', 'c', 'e', 'f', 'i', 'k', 'm', 'p'];
export const CIVILIAN_SKINS = CIVILIAN_LETTERS.map(skinPath);

function hash(seed: string | number): number {
  let h = 0;
  const str = String(seed);
  for (let i = 0; i < str.length; i++) h = (h * 31 + str.charCodeAt(i)) >>> 0;
  return h;
}

export function civilianSkin(seed: string | number): string {
  return CIVILIAN_SKINS[hash(seed) % CIVILIAN_SKINS.length];
}

/** The model for a person with this role; civilians get a stable skin from their name. */
export function skinFor(faction: FactionId, seed: string | number, custom = ''): string {
  const def = FACTIONS[faction];
  if (def.skin) return skinPath(def.skin);
  return CIVILIAN_LETTERS.includes(custom) ? skinPath(custom) : civilianSkin(seed);
}

export const POLICE_SKIN = skinPath(FACTIONS.police.skin!);

/** Where the city hall (role office) and the police station stand. */
export const HALL_POS = { x: -92, z: 14 };
/** The clothing store, a few steps from the hall. */
export const WARDROBE_POS = { x: -74, z: 14 };
