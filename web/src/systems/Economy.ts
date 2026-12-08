import type { HUD } from '../ui/HUD';
import { MONEY_START } from '../constants';

export class Economy {
  money: number;
  private hud: HUD;

  constructor(hud: HUD) {
    this.hud = hud;
    this.money = MONEY_START;
  }

  add(amount: number, reason?: string) {
    this.money += amount;
    if (amount > 0 && reason) {
      this.hud.showNotification(`+₽${amount.toLocaleString('ru-RU')} — ${reason}`, 'money');
    }
  }

  spend(amount: number, reason?: string): boolean {
    if (this.money < amount) {
      this.hud.showNotification('Недостаточно денег!', 'error');
      return false;
    }
    this.money -= amount;
    if (reason) {
      this.hud.showNotification(`-₽${amount.toLocaleString('ru-RU')} — ${reason}`, 'info');
    }
    return true;
  }
}
