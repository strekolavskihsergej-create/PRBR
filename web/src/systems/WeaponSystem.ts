import { type PerspectiveCamera, Raycaster, Vector2 } from 'three';
import type { WeaponAmmo } from '../protocol';

/** Anything a bullet can hit: pedestrians, police officers... Returns how many it hit. */
export interface Hittable {
  checkHit(raycaster: Raycaster, damage: number): number;
}

export type WeaponType = 'fist' | 'pistol' | 'uzi';

interface WeaponDef {
  nameLong: string;
  emoji: string;
  damage: number;
  range: number;
  fireRate: number;
  ammoMax: number;
  reloadTime: number;
}

const DEFS: Record<WeaponType, WeaponDef> = {
  fist:   { nameLong: 'Кулаки',   emoji: '✊', damage: 15,  range: 2.5, fireRate: 2,  ammoMax: Infinity, reloadTime: 0 },
  pistol: { nameLong: 'Пистолет', emoji: '🔫', damage: 35,  range: 55,  fireRate: 2,  ammoMax: 12,       reloadTime: 1.5 },
  uzi:    { nameLong: 'УЗИ',      emoji: '⚡', damage: 18,  range: 35,  fireRate: 10, ammoMax: 30,       reloadTime: 2.0 },
};

export class WeaponSystem {
  current: WeaponType = 'fist';
  ammo: Record<WeaponType, number> = { fist: Infinity, pistol: 0, uzi: 0 };
  private fireCooldown = 0;
  private isReloading = false;
  private reloadTimer = 0;
  private raycaster = new Raycaster();
  private center = new Vector2(0, 0);

  give(type: WeaponType, amount: number): void {
    if (type === 'fist') return;
    this.ammo[type] = Math.min(this.ammo[type] + amount, DEFS[type].ammoMax * 5);
    this.current = type;
  }

  switchTo(type: WeaponType): void { this.current = type; }

  snapshot(): { weapons: WeaponAmmo; currentWeapon: WeaponType } {
    return { weapons: { pistol: this.ammo.pistol, uzi: this.ammo.uzi }, currentWeapon: this.current };
  }

  restore(weapons: WeaponAmmo, current: WeaponType): void {
    this.ammo.pistol = weapons.pistol;
    this.ammo.uzi = weapons.uzi;
    this.current = current !== 'fist' && this.ammo[current] <= 0 ? 'fist' : current;
  }

  reload(): void {
    if (this.isReloading || this.current === 'fist') return;
    this.isReloading = true;
    this.reloadTimer = DEFS[this.current].reloadTime;
  }

  fire(camera: PerspectiveCamera, targets: Hittable[] = []): boolean {
    if (this.fireCooldown > 0 || this.isReloading) return false;
    const def = DEFS[this.current];
    if (this.current !== 'fist' && this.ammo[this.current] <= 0) {
      this.reload();
      return false;
    }

    this.fireCooldown = 1 / def.fireRate;
    if (this.current !== 'fist') {
      this.ammo[this.current] = Math.max(0, this.ammo[this.current] - 1);
      if (this.ammo[this.current] === 0) this.reload();
    }

    if (this.current !== 'fist') {
      this.raycaster.setFromCamera(this.center, camera);
      this.raycaster.far = def.range;
      for (const t of targets) t.checkHit(this.raycaster, def.damage);
    }
    return true;
  }

  update(dt: number): void {
    this.fireCooldown = Math.max(0, this.fireCooldown - dt);
    if (this.isReloading) {
      this.reloadTimer -= dt;
      if (this.reloadTimer <= 0) this.isReloading = false;
    }
  }

  getDef(): WeaponDef { return DEFS[this.current]; }
  getCurrentAmmo(): number { return this.ammo[this.current]; }
  getIsReloading(): boolean { return this.isReloading; }
  getReloadProgress(): number {
    if (!this.isReloading) return 1;
    return Math.max(0, 1 - this.reloadTimer / DEFS[this.current].reloadTime);
  }
}
