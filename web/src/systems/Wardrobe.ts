import { BoxGeometry, CylinderGeometry, Group, Mesh, MeshLambertMaterial, type Scene } from 'three';
import { CIVILIAN_LETTERS, WARDROBE_POS } from '../factions';
import type { Player } from '../entities/Player';
import type { HUD } from '../ui/HUD';
import type { Input } from '../input/Input';

const INTERACT_DIST = 5;
const COLOR = 0xb060ff;
export const SKIN_PRICE = 300;


/** Clothing store: pick one of the civilian looks. The first change is free. */
export class Wardrobe {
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
    g.position.set(WARDROBE_POS.x, 0, WARDROBE_POS.z);
    scene.add(g);
  }

  /** `currentSkin` is the saved look ('' = default); `firstFree` when the player never customised. */
  update(player: Player, currentSkin: string, firstFree: boolean, hud: HUD, input: Input, busy: boolean, onSelect: (letter: string) => void) {
    if (busy || player.isInVehicle || hud.isShopOpen()) {
      this.hideHint(hud);
      return;
    }
    const near = Math.hypot(player.position.x - WARDROBE_POS.x, player.position.z - WARDROBE_POS.z) < INTERACT_DIST;
    if (!near) {
      this.hideHint(hud);
      return;
    }
    if (!this.hintShown) {
      hud.showShopHint('E — 👕 Магазин одежды');
      this.hintShown = true;
    }
    if (input.justPressed('action')) {
      this.hideHint(hud);
      const items = CIVILIAN_LETTERS.map((letter, i) => ({
        name: `👕 Образ ${i + 1}`,
        price: null,
        note: letter === currentSkin ? 'Сейчас на вас' : firstFree ? 'Бесплатно' : `₽${SKIN_PRICE}`,
        label: letter === currentSkin ? 'Надето' : 'Надеть',
        disabled: letter === currentSkin,
      }));
      hud.showShopModal('👕 Магазин одежды', items, (idx) => {
        hud.hideShopModal();
        onSelect(CIVILIAN_LETTERS[idx]);
      });
    }
  }

  private hideHint(hud: HUD) {
    if (!this.hintShown) return;
    hud.hideShopHint();
    this.hintShown = false;
  }

  getMarker(): { x: number; z: number; color: string } {
    return { x: WARDROBE_POS.x, z: WARDROBE_POS.z, color: '#b060ff' };
  }
}
