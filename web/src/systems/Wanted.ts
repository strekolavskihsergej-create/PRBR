import type { HUD } from '../ui/HUD';
import { WANTED_DECAY_TIME } from '../constants';

export class Wanted {
  level = 0;
  private decayTimer = 0;
  private hud: HUD;

  constructor(hud: HUD) {
    this.hud = hud;
  }

  addStar() {
    if (this.level < 5) {
      this.level++;
      this.decayTimer = WANTED_DECAY_TIME;
      this.hud.showNotification(
        `Уровень розыска: ${'★'.repeat(this.level)}`,
        'error',
      );
    }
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
