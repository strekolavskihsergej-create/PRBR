import RAPIER from '@dimforge/rapier3d-compat';
import { Game } from './Game';

async function main() {
  await RAPIER.init();
  const game = new Game();
  game.start();

  // Expose for debugging
  (window as unknown as Record<string, unknown>).__game = game;
}

main().catch((err) => {
  console.error('[Black Russia] Fatal error:', err);
  document.body.innerHTML = `<div style="color:#fff;padding:20px;font-family:sans-serif">
    <h2>Ошибка запуска игры</h2>
    <pre>${String(err)}</pre>
    <button onclick="location.reload()" style="margin-top:12px;padding:8px 16px">Перезагрузить</button>
  </div>`;
});
