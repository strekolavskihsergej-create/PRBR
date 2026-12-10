import type { HUD } from '../ui/HUD';
import { WANTED_DECAY_TIME } from '../constants';

export class Wanted {
  level = 0;
  /** Police officers are never wanted by the law. */
  enabled = true;
  private decayTimer = 0;
  private hud: HUD;

  constructor(hud: HUD) {
    this.hud = hud;
  }

  addStar() {
    if (this.enabled && this.level < 5) {
      this.level++;
      this.decayTimer = WANTED_DECAY_TIME;
      this.hud.showNotification(
        `Уровень розыска: ${'★'.repeat(this.level)}`,
        'error',
      );
    }
  }

  setEnabled(on: boolean) {
    this.enabled = on;
    if (!on) this.level = 0;
  }

  /** Drops the level without a notification (e.g. after an arrest, which has its own message). */
  reset() {
    this.level = 0;
    this.decayTimer = 0;
  }

  clear() {
    if (this.level > 0) {
      this.level = 0;
      this.hud.showNotification('Розыск снят', 'success');
    }
  }

  update(dt: number) {
    if (this.level === 0) return;
    this.decayTimer -= dt;
    if (this.decayTimer <= 0) {
      this.level = Math.max(0, this.level - 1);
      this.decayTimer = WANTED_DECAY_TIME;
    }
  }
}
