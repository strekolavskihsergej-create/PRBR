import {
  BoxGeometry,
  CylinderGeometry,
  Group,
  Mesh,
  MeshLambertMaterial,
  Scene,
  Vector3,
} from 'three';
import type { Player } from '../entities/Player';
import type { Economy } from './Economy';
import type { Wanted } from './Wanted';
import type { WeaponSystem, WeaponType } from './WeaponSystem';
import type { HUD } from '../ui/HUD';
import type { Input } from '../input/Input';

interface ShopItem { name: string; price: number; action: string; }
interface ShopDef {
  id: string; name: string;
  pos: Vector3; color: number;
  items: ShopItem[];
  marker?: Group;
}

const SHOP_DEFS: Omit<ShopDef, 'marker'>[] = [
  {
    id: 'arsenal', name: '🔫 Арсенал', color: 0xff4422,
    pos: new Vector3(184, 0, 184),
    items: [
      { name: 'Пистолет + 12 патрон', price: 1500, action: 'weapon:pistol:12' },
      { name: 'Патроны к пистолету ×12', price: 500, action: 'ammo:pistol:12' },
      { name: 'УЗИ + 30 патрон', price: 4000, action: 'weapon:uzi:30' },
      { name: 'Патроны к УЗИ ×30', price: 1200, action: 'ammo:uzi:30' },
    ],
  },
  {
    id: 'pharmacy', name: '💊 Аптека', color: 0x33cc55,
    pos: new Vector3(-46, 0, 92),
    items: [
      { name: 'Аптечка (+30 HP)', price: 300, action: 'health:30' },
      { name: 'Аптечка Плюс (+60 HP)', price: 600, action: 'health:60' },
      { name: 'Бронежилет (+50 брони)', price: 2000, action: 'armor:50' },
    ],
  },
  {
    id: 'carservice', name: '🔧 Автосервис', color: 0x4488ff,
    pos: new Vector3(-184, 0, -184),
    items: [
      { name: 'Снять 1 звезду розыска', price: 2000, action: 'wanted:1' },
      { name: 'Снять весь розыск', price: 8000, action: 'wanted:all' },
    ],
  },
];

const INTERACT_DIST = 5;

export class Shops {
  private shops: ShopDef[];
  private activeShopId: string | null = null;
  private hintShopId: string | null = null;

  constructor(scene: Scene) {
    this.shops = SHOP_DEFS.map(def => ({ ...def, marker: this.buildMarker(def.color, scene, def.pos) }));
  }

  private buildMarker(color: number, scene: Scene, pos: Vector3): Group {
    const g = new Group();
    const mat = new MeshLambertMaterial({ color });
    const emMat = new MeshLambertMaterial({ color, emissive: color, emissiveIntensity: 0.4 });

    const base = new Mesh(new CylinderGeometry(0.8, 0.8, 0.3, 8), mat);
    base.position.y = 0.15;
    g.add(base);

    const pole = new Mesh(new CylinderGeometry(0.07, 0.07, 2.8, 6), mat);
    pole.position.y = 1.6;
    g.add(pole);

    const sign = new Mesh(new BoxGeometry(1.2, 0.5, 0.15), emMat);
    sign.position.y = 3.2;
    g.add(sign);

    g.position.copy(pos);
    scene.add(g);
    return g;
  }

  update(
    _dt: number,
    player: Player,
    economy: Economy,
    wanted: Wanted,
    weapons: WeaponSystem,
    hud: HUD,
    input: Input,
  ): void {
    if (player.isInVehicle) {
      if (this.hintShopId) { hud.hideShopHint(); this.hintShopId = null; }
      return;
    }

    if (hud.isShopOpen()) {
      if (input.justPressed('action')) hud.hideShopModal();
      return;
    }

    let nearestShop: ShopDef | null = null;
    let nearestDist = INTERACT_DIST;
    for (const shop of this.shops) {
      const dist = new Vector3(player.position.x, 0, player.position.z).distanceTo(shop.pos);
      if (dist < nearestDist) { nearestDist = dist; nearestShop = shop; }
    }

    if (nearestShop) {
      if (this.hintShopId !== nearestShop.id) {
        hud.showShopHint(`E — ${nearestShop.name}`);
        this.hintShopId = nearestShop.id;
      }
      if (input.justPressed('action')) {
        this.openShop(nearestShop, player, economy, wanted, weapons, hud);
      }
    } else {
      if (this.hintShopId) { hud.hideShopHint(); this.hintShopId = null; }
    }
  }

  private openShop(
    shop: ShopDef,
    player: Player,
    economy: Economy,
    wanted: Wanted,
    weapons: WeaponSystem,
    hud: HUD,
  ): void {
    this.activeShopId = shop.id;
    hud.hideShopHint();
    hud.showShopModal(shop.name, shop.items, (idx) => {
      const item = shop.items[idx];
      if (!economy.spend(item.price, item.name)) return;
      this.applyAction(item.action, player, wanted, weapons, hud);
    });
  }

  private applyAction(action: string, player: Player, wanted: Wanted, weapons: WeaponSystem, hud: HUD): void {
    const [type, ...args] = action.split(':');
    switch (type) {
      case 'weapon': {
        const wt = args[0] as WeaponType;
        const amt = parseInt(args[1], 10);
        weapons.give(wt, amt);
        hud.showNotification(`Получено: ${weapons.getDef().nameLong}`, 'success');
        break;
      }
      case 'ammo': {
        const wt = args[0] as WeaponType;
        const amt = parseInt(args[1], 10);
        weapons.give(wt, amt);
        hud.showNotification(`Патроны пополнены`, 'success');
        break;
      }
      case 'health': {
        const hp = parseInt(args[0], 10);
        player.health = Math.min(100, player.health + hp);
        hud.showNotification(`Здоровье восстановлено (+${hp} HP)`, 'success');
        break;
      }
      case 'armor': {
        const ar = parseInt(args[0], 10);
        player.armor = Math.min(100, player.armor + ar);
        hud.showNotification(`Бронежилет надет (+${ar})`, 'success');
        break;
      }
      case 'wanted': {
        if (args[0] === 'all') {
          wanted.clear();
        } else {
          const n = parseInt(args[0], 10);
          for (let i = 0; i < n; i++) wanted.level = Math.max(0, wanted.level - 1);
          if (wanted.level === 0) hud.showNotification('Розыск снят', 'success');
          else hud.showNotification(`Розыск снижен до ${'★'.repeat(wanted.level)}`, 'info');
        }
        break;
      }
    }
  }

  getMarkers(): Array<{ x: number; z: number; color: string }> {
    return this.shops.map(s => ({
      x: s.pos.x,
      z: s.pos.z,
      color: `#${s.color.toString(16).padStart(6, '0')}`,
    }));
  }

  get activeShop(): string | null { return this.activeShopId; }
}
