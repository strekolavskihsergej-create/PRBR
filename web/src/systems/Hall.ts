import { BoxGeometry, CylinderGeometry, Group, Mesh, MeshLambertMaterial, type Scene } from 'three';
import { FACTION_IDS, FACTIONS, type FactionId, HALL_POS } from '../factions';
import type { Player } from '../entities/Player';
import type { HUD } from '../ui/HUD';
import type { Input } from '../input/Input';

const INTERACT_DIST = 5;
const COLOR = 0x4d8dff;

/** The city hall: where a player picks a role. The server enforces the switch cooldown. */
export class Hall {
  private hintShown = false;

  constructor(scene: Scene) {
    const g = new Group();
    const mat = new MeshLambertMaterial({ color: COLOR });
    const glow = new MeshLambertMaterial({ color: COLOR, emissive: COLOR, emissiveIntensity: 0.45 });

    const base = new Mesh(new CylinderGeometry(0.9, 0.9, 0.3, 10), mat);
    base.position.y = 0.15;
    const pole = new Mesh(new CylinderGeometry(0.08, 0.08, 3.2, 6), mat);
    pole.position.y = 1.8;
    const sign = new Mesh(new BoxGeometry(1.6, 0.6, 0.15), glow);
    sign.position.y = 3.6;
    g.add(base, pole, sign);
    g.position.set(HALL_POS.x, 0, HALL_POS.z);
    scene.add(g);
  }

  /** `busy`: E is already taken by something more urgent (e.g. arresting a suspect). */
  update(player: Player, current: FactionId, hud: HUD, input: Input, busy: boolean, onSelect: (id: FactionId) => void) {
    if (busy || player.isInVehicle || hud.isShopOpen()) {
      this.hideHint(hud);
      return;
    }

    const near = Math.hypot(player.position.x - HALL_POS.x, player.position.z - HALL_POS.z) < INTERACT_DIST;
    if (!near) {
      this.hideHint(hud);
      return;
    }

    if (!this.hintShown) {
      hud.showShopHint('E — 🏛 Мэрия: выбор роли');
      this.hintShown = true;
    }
    if (input.justPressed('action')) {
      this.hideHint(hud);
      this.open(current, hud, onSelect);
    }
  }

  private open(current: FactionId, hud: HUD, onSelect: (id: FactionId) => void) {
    const items = FACTION_IDS.map((id) => {
      const def = FACTIONS[id];
      return {
        name: `${def.emoji} ${def.name}`,
        price: null,
        note: def.perk,
        label: id === current ? 'Ваша роль' : 'Выбрать',
        disabled: id === current,
      };
    });
    hud.showShopModal('🏛 Мэрия — выбор роли', items, (idx) => {
      hud.hideShopModal();
      onSelect(FACTION_IDS[idx]);
    });
  }

  private hideHint(hud: HUD) {
    if (!this.hintShown) return;
    hud.hideShopHint();
    this.hintShown = false;
  }

  getMarker(): { x: number; z: number; color: string } {
    return { x: HALL_POS.x, z: HALL_POS.z, color: '#4d8dff' };
  }
}
