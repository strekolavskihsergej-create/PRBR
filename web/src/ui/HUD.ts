import type { Input } from '../input/Input';
import type { JobType } from '../systems/Jobs';
import type { Player } from '../entities/Player';
import type { Economy } from '../systems/Economy';
import type { Wanted } from '../systems/Wanted';
import { MINIMAP_RANGE, MINIMAP_SIZE } from '../constants';

type NotifKind = 'info' | 'success' | 'error' | 'money';

interface Notif {
  el: HTMLElement;
  expires: number;
}

export class HUD {
  private root: HTMLElement;
  private healthFill!: HTMLElement;
  private moneyEl!: HTMLElement;
  private onlineEl!: HTMLElement;
  private minimapCanvas!: HTMLCanvasElement;
  private minimapCtx!: CanvasRenderingContext2D;
  private notifContainer!: HTMLElement;
  private loginOverlay!: HTMLElement;
  private jobPanel!: HTMLElement;
  private jobObjectiveEl!: HTMLElement;
  private jobProgressWrap!: HTMLElement;
  private jobProgressFill!: HTMLElement;
  private weaponNameEl!: HTMLElement;
  private weaponAmmoEl!: HTMLElement;
  private weaponReloadFill!: HTMLElement;
  private timeEl!: HTMLElement;
  private shopOverlay!: HTMLElement;
  private shopHint!: HTMLElement;
  onJobSelect: ((type: JobType) => void) | null = null;
  private notifications: Notif[] = [];

  constructor() {
    this.root = document.getElementById('ui')!;
    this.build();
  }

  private build() {
    this.root.innerHTML = '';

    // ── HUD CSS ──────────────────────────────────────────────────────────
    const style = document.createElement('style');
    style.textContent = `
      :root { --accent: #2a7fff; --danger: #e53333; --safe: #33cc66; --warn: #ffaa22; }
      #hud-top { position:absolute;top:env(safe-area-inset-top,12px);left:0;right:0;
        display:flex;justify-content:space-between;align-items:flex-start;
        padding:8px 12px;pointer-events:none; }
      #hud-health { display:flex;flex-direction:column;gap:4px; }
      #health-bar { width:120px;height:12px;background:#333;border-radius:6px;overflow:hidden; }
      #health-fill { height:100%;background:#33cc66;transition:width .15s; }
      #hud-money { font:700 20px/1 'Arial',sans-serif;color:#fff;
        text-shadow:0 0 8px #000,0 0 2px #000; }
      #hud-wanted { display:flex;gap:4px; }
      .star { width:18px;height:18px;font-size:14px;line-height:18px;text-align:center;opacity:.3;transition:opacity .2s; }
      .star.on { opacity:1; }
      #hud-online { font:400 11px/1 'Arial',sans-serif;color:#aaa;margin-top:2px;
        text-shadow:0 0 4px #000; }

      /* Minimap */
      #minimap { position:absolute;top:env(safe-area-inset-top,12px);right:12px;
        border-radius:50%;overflow:hidden;border:2px solid rgba(255,255,255,.25);
        box-shadow:0 2px 8px rgba(0,0,0,.5); }

      /* Notifications */
      #notif-container { position:absolute;top:50%;left:50%;transform:translateX(-50%);
        display:flex;flex-direction:column;gap:6px;align-items:center;pointer-events:none; }
      .notif { padding:8px 18px;border-radius:20px;font:600 13px/1.3 'Arial',sans-serif;
        color:#fff;text-align:center;max-width:260px;
        animation:notifIn .2s ease;box-shadow:0 2px 8px rgba(0,0,0,.5); }
      .notif.info    { background:rgba(42,127,255,.85); }
      .notif.success { background:rgba(51,204,102,.85); }
      .notif.error   { background:rgba(229,51,51,.85); }
      .notif.money   { background:rgba(50,180,50,.9);font-size:16px; }
      @keyframes notifIn { from{opacity:0;transform:translateY(-8px)} to{opacity:1;transform:none} }

      /* Virtual joystick */
      #joystick-zone { position:absolute;bottom:env(safe-area-inset-bottom,20px);left:20px;
        width:130px;height:130px;border-radius:50%;
        background:rgba(255,255,255,.1);border:2px solid rgba(255,255,255,.2);
        touch-action:none; }
      #joystick-knob { position:absolute;width:52px;height:52px;border-radius:50%;
        background:rgba(255,255,255,.35);border:2px solid rgba(255,255,255,.5);
        left:39px;top:39px;pointer-events:none;transition:none; }

      /* Action buttons */
      #btn-action { position:absolute;bottom:calc(env(safe-area-inset-bottom,20px)+70px);right:24px;
        width:64px;height:64px;border-radius:50%;
        background:rgba(42,127,255,.75);border:2px solid rgba(255,255,255,.4);
        display:flex;align-items:center;justify-content:center;
        font:700 13px 'Arial',sans-serif;color:#fff;touch-action:none;
        box-shadow:0 2px 8px rgba(0,0,0,.4); }
      #btn-sprint { position:absolute;bottom:calc(env(safe-area-inset-bottom,20px)+10px);right:calc(24px+74px);
        width:52px;height:52px;border-radius:50%;
        background:rgba(255,170,34,.7);border:2px solid rgba(255,255,255,.3);
        display:flex;align-items:center;justify-content:center;
        font:700 11px 'Arial',sans-serif;color:#fff;touch-action:none; }
      #btn-brake { position:absolute;bottom:calc(env(safe-area-inset-bottom,20px)+10px);right:24px;
        width:52px;height:52px;border-radius:50%;
        background:rgba(229,51,51,.7);border:2px solid rgba(255,255,255,.3);
        display:flex;align-items:center;justify-content:center;
        font:700 11px 'Arial',sans-serif;color:#fff;touch-action:none; }

      /* Login overlay */
      #login-overlay { position:absolute;inset:0;display:flex;align-items:center;justify-content:center;
        background:rgba(10,10,20,.92);z-index:100; }
      #login-box { background:#1a1a2e;border-radius:16px;padding:28px 24px;
        display:flex;flex-direction:column;gap:14px;width:300px;max-width:90vw;
        box-shadow:0 8px 32px rgba(0,0,0,.7); }
      #login-box h2 { color:#fff;font:700 22px 'Arial',sans-serif;text-align:center;margin:0; }
      #login-box p { color:#888;font:400 12px 'Arial',sans-serif;text-align:center;margin:0; }
      .login-input { background:#262640;border:1px solid #444;border-radius:8px;
        color:#fff;font:400 15px 'Arial',sans-serif;padding:10px 12px;outline:none;
        transition:border .15s; }
      .login-input:focus { border-color:var(--accent); }
      .login-input::placeholder { color:#555; }
      .login-btn { background:var(--accent);color:#fff;border:none;border-radius:8px;
        font:700 15px 'Arial',sans-serif;padding:12px;cursor:pointer;
        transition:opacity .15s; }
      .login-btn:hover { opacity:.85; }
      .login-btn:disabled { opacity:.5;cursor:default; }
      .login-label { color:#aaa;font:400 11px 'Arial',sans-serif; }
      #job-panel { position:absolute;bottom:calc(env(safe-area-inset-bottom,20px) + 155px);left:20px;
        background:rgba(0,0,0,.62);border-radius:10px;padding:6px 8px;
        display:flex;flex-direction:column;gap:5px;pointer-events:auto; }
      #job-panel span { color:#aaa;font:600 9px Arial,sans-serif;text-transform:uppercase; }
      .job-btn { border:none;border-radius:7px;font:700 11px Arial,sans-serif;padding:6px 10px;
        cursor:pointer;text-align:left;color:#fff; }
      .job-taxi    { background:rgba(200,160,0,.9);color:#111; }
      .job-courier { background:rgba(40,120,220,.9); }
      .job-robbery { background:rgba(220,40,40,.9); }
      #job-objective { position:absolute;top:calc(env(safe-area-inset-top,12px) + 68px);
        left:50%;transform:translateX(-50%);white-space:nowrap;
        background:rgba(0,0,0,.7);color:#fff;padding:5px 16px;border-radius:20px;
        font:600 12px Arial,sans-serif;display:none;pointer-events:none; }
      #job-progress-wrap { position:absolute;top:calc(env(safe-area-inset-top,12px) + 96px);
        left:50%;transform:translateX(-50%);width:180px;height:8px;
        background:rgba(0,0,0,.5);border-radius:4px;overflow:hidden;display:none; }
      #job-progress-fill { height:100%;background:#dd2222;width:0%;transition:width .1s; }

      /* Weapon HUD */
      #weapon-hud { position:absolute;bottom:calc(env(safe-area-inset-bottom,20px)+90px);right:24px;
        background:rgba(0,0,0,.62);border-radius:10px;padding:5px 10px;min-width:70px;text-align:right;
        pointer-events:none;display:flex;flex-direction:column;align-items:flex-end; }
      #weapon-name { color:#fff;font:600 11px Arial,sans-serif; }
      #weapon-ammo { color:#88ccff;font:700 15px Arial,sans-serif; }
      #weapon-reload-wrap { width:60px;height:3px;background:rgba(255,255,255,.25);border-radius:2px;
        margin-top:3px;overflow:hidden;display:none; }
      #weapon-reload-fill { height:100%;background:#ff8833;width:0%;transition:width .08s; }

      /* Clock */
      #time-clock { position:absolute;top:env(safe-area-inset-top,12px);left:50%;transform:translateX(-50%);
        background:rgba(0,0,0,.55);border-radius:8px;padding:3px 10px;
        color:#fff;font:700 13px Arial,sans-serif;pointer-events:none;white-space:nowrap; }

      /* Attack button */
      #btn-attack { position:absolute;bottom:calc(env(safe-area-inset-bottom,20px)+155px);right:24px;
        width:52px;height:52px;border-radius:50%;
        background:rgba(220,40,40,.78);border:2px solid rgba(255,255,255,.3);
        display:flex;align-items:center;justify-content:center;
        font:700 20px Arial,sans-serif;color:#fff;touch-action:none;
        box-shadow:0 2px 8px rgba(0,0,0,.4); }

      /* Shop hint */
      #shop-hint { position:absolute;bottom:calc(env(safe-area-inset-bottom,20px)+280px);left:50%;
        transform:translateX(-50%);white-space:nowrap;
        background:rgba(0,0,0,.78);color:#fff;padding:5px 16px;border-radius:20px;
        font:600 12px Arial,sans-serif;display:none;pointer-events:none; }

      /* Shop overlay */
      #shop-overlay { position:absolute;inset:0;display:none;align-items:center;justify-content:center;
        background:rgba(0,0,0,.85);z-index:90; }
      #shop-overlay.active { display:flex; }
      #shop-box { background:#1a1a2e;border-radius:16px;padding:20px;width:300px;max-width:90vw;
        display:flex;flex-direction:column;gap:8px;max-height:72vh;overflow-y:auto; }
      #shop-title { color:#fff;font:700 18px Arial,sans-serif;text-align:center;
        padding-bottom:8px;border-bottom:1px solid #333; }
      .shop-item { background:#262640;border-radius:8px;padding:9px 11px;
        display:flex;justify-content:space-between;align-items:center;gap:8px; }
      .shop-item-info { flex:1; }
      .shop-item-name { color:#ddd;font:400 12px Arial,sans-serif; }
      .shop-item-price { color:#ffcc44;font:700 12px Arial,sans-serif;margin-top:2px; }
      .shop-buy-btn { background:#2a7fff;color:#fff;border:none;border-radius:6px;
        font:700 11px Arial,sans-serif;padding:6px 10px;cursor:pointer;white-space:nowrap; }
      .shop-buy-btn:hover { background:#1a6fee; }
      .shop-buy-btn:disabled { background:#444;cursor:default; }
      #shop-close { background:rgba(255,255,255,.1);color:#ccc;border:1px solid #444;border-radius:8px;
        font:600 13px Arial,sans-serif;padding:10px;cursor:pointer;margin-top:2px; }
      #shop-close:hover { background:rgba(255,255,255,.18); }
    `;
    document.head.appendChild(style);

    // ── TOP HUD ──────────────────────────────────────────────────────────
    const top = document.createElement('div');
    top.id = 'hud-top';
    top.innerHTML = `
      <div id="hud-health">
        <div id="hud-money">₽ 5 000</div>
        <div id="health-bar"><div id="health-fill" style="width:100%"></div></div>
        <div id="hud-online">0 онлайн</div>
      </div>
      <div>
        <div id="hud-wanted">
          ${[1,2,3,4,5].map(i => `<div class="star" id="star-${i}">★</div>`).join('')}
        </div>
      </div>
    `;
    top.style.pointerEvents = 'none';
    this.root.appendChild(top);

    this.healthFill = document.getElementById('health-fill')!;
    this.moneyEl = document.getElementById('hud-money')!;
    this.onlineEl = document.getElementById('hud-online')!;

    // ── MINIMAP ──────────────────────────────────────────────────────────
    const mapWrap = document.createElement('div');
    mapWrap.id = 'minimap';
    mapWrap.style.width = `${MINIMAP_SIZE}px`;
    mapWrap.style.height = `${MINIMAP_SIZE}px`;
    this.minimapCanvas = document.createElement('canvas');
    this.minimapCanvas.width = MINIMAP_SIZE;
    this.minimapCanvas.height = MINIMAP_SIZE;
    this.minimapCtx = this.minimapCanvas.getContext('2d')!;
    mapWrap.appendChild(this.minimapCanvas);
    this.root.appendChild(mapWrap);

    // ── NOTIFICATIONS ────────────────────────────────────────────────────
    this.notifContainer = document.createElement('div');
    this.notifContainer.id = 'notif-container';
    this.notifContainer.style.pointerEvents = 'none';
    this.root.appendChild(this.notifContainer);

    // ── JOYSTICK ─────────────────────────────────────────────────────────
    this.buildJoystick();

    // ── BUTTONS ──────────────────────────────────────────────────────────
    this.buildButtons();

    // ── LOGIN ────────────────────────────────────────────────────────────
    this.loginOverlay = document.createElement('div');
    this.loginOverlay.id = 'login-overlay';
    this.root.appendChild(this.loginOverlay);
    // ── JOB PANEL ────────────────────────────────────────────────────────
    this.jobPanel = document.createElement('div');
    this.jobPanel.id = 'job-panel';
    this.jobPanel.innerHTML = `
      <span>Работы</span>
      <button class="job-btn job-taxi"    id="jb-taxi">🚕 Таксист</button>
      <button class="job-btn job-courier" id="jb-courier">📦 Курьер</button>
      <button class="job-btn job-robbery" id="jb-robbery">🔫 Ограбление</button>
    `;
    this.root.appendChild(this.jobPanel);
    ['taxi','courier','robbery'].forEach((t) => {
      document.getElementById(`jb-${t}`)!.addEventListener('click', () => {
        if (this.onJobSelect) this.onJobSelect(t as JobType);
        this.jobPanel.style.display = 'none';
      });
    });

    // ── JOB OBJECTIVE ────────────────────────────────────────────────────
    this.jobObjectiveEl = document.createElement('div');
    this.jobObjectiveEl.id = 'job-objective';
    this.root.appendChild(this.jobObjectiveEl);

    this.jobProgressWrap = document.createElement('div');
    this.jobProgressWrap.id = 'job-progress-wrap';
    this.jobProgressFill = document.createElement('div');
    this.jobProgressFill.id = 'job-progress-fill';
    this.jobProgressWrap.appendChild(this.jobProgressFill);
    this.root.appendChild(this.jobProgressWrap);

    // ── WEAPON HUD ───────────────────────────────────────────────────────
    const wHud = document.createElement('div');
    wHud.id = 'weapon-hud';
    wHud.innerHTML = `
      <div id="weapon-name">✊ Кулаки</div>
      <div id="weapon-ammo">∞</div>
      <div id="weapon-reload-wrap"><div id="weapon-reload-fill"></div></div>
    `;
    this.root.appendChild(wHud);
    this.weaponNameEl = document.getElementById('weapon-name')!;
    this.weaponAmmoEl = document.getElementById('weapon-ammo')!;
    this.weaponReloadFill = document.getElementById('weapon-reload-fill')!;

    // ── CLOCK ────────────────────────────────────────────────────────────
    this.timeEl = document.createElement('div');
    this.timeEl.id = 'time-clock';
    this.timeEl.textContent = '12:00';
    this.root.appendChild(this.timeEl);

    // ── SHOP HINT ────────────────────────────────────────────────────────
    this.shopHint = document.createElement('div');
    this.shopHint.id = 'shop-hint';
    this.root.appendChild(this.shopHint);

    // ── SHOP OVERLAY ─────────────────────────────────────────────────────
    this.shopOverlay = document.createElement('div');
    this.shopOverlay.id = 'shop-overlay';
    this.shopOverlay.innerHTML = `<div id="shop-box"><div id="shop-title">Магазин</div></div>`;
    this.root.appendChild(this.shopOverlay);
  }

  showLogin(onJoin: (username: string, serverUrl: string) => void) {
    this.loginOverlay.innerHTML = `
      <div id="login-box">
        <h2>🏙️ Black Russia</h2>
        <p>Мобильная онлайн RP-игра</p>
        <label class="login-label">Ник</label>
        <input id="inp-nick" class="login-input" placeholder="Например: Zahar" maxlength="20" autocomplete="off" />
        <label class="login-label">Адрес сервера</label>
        <input id="inp-srv" class="login-input" placeholder="192.168.0.10:3000" autocomplete="off" />
        <div id="login-err" style="color:#e53;font:400 12px Arial,sans-serif;min-height:14px"></div>
        <button id="btn-join" class="login-btn">Войти в игру</button>
      </div>
    `;
    this.loginOverlay.style.display = 'flex';

    const nickInp = document.getElementById('inp-nick') as HTMLInputElement;
    const srvInp = document.getElementById('inp-srv') as HTMLInputElement;
    const btn = document.getElementById('btn-join') as HTMLButtonElement;
    const err = document.getElementById('login-err')!;

    btn.addEventListener('click', () => {
      const nick = nickInp.value.trim();
      const srv = srvInp.value.trim();
      if (nick.length < 3) { err.textContent = 'Ник: минимум 3 символа'; return; }
      err.textContent = '';
      btn.disabled = true;
      btn.textContent = 'Подключение…';
      this.loginOverlay.style.display = 'none';
      onJoin(nick, srv);
    });
  }

  hideLogin() {
    this.loginOverlay.style.display = 'none';
  }

  update(player: Player, economy: Economy, wanted: Wanted) {
    // Health
    const hp = Math.max(0, player.health);
    this.healthFill.style.width = `${hp}%`;
    this.healthFill.style.background = hp > 50 ? '#33cc66' : hp > 25 ? '#ffaa22' : '#e53333';

    // Money
    this.moneyEl.textContent = `₽ ${economy.money.toLocaleString('ru-RU')}`;

    // Wanted
    const stars = wanted.level;
    for (let i = 1; i <= 5; i++) {
      document.getElementById(`star-${i}`)?.classList.toggle('on', i <= stars);
    }

    // Notifications cleanup
    const now = performance.now();
    this.notifications = this.notifications.filter((n) => {
      if (now > n.expires) {
        n.el.remove();
        return false;
      }
      return true;
    });
  }

  updateOnline(count: number) {
    this.onlineEl.textContent = `${count} онлайн`;
  }

  drawMinimap(
    playerPos: { x: number; z: number },
    playerYaw: number,
    remotePlayers: Array<{ x: number; z: number }>,
    markers: Array<{ x: number; z: number; color: string }> = [],
  ) {
    const ctx = this.minimapCtx;
    const s = MINIMAP_SIZE;
    const half = s / 2;
    const scale = s / (MINIMAP_RANGE * 2);

    ctx.clearRect(0, 0, s, s);

    // Background
    ctx.fillStyle = '#1a2a1a';
    ctx.beginPath();
    ctx.arc(half, half, half, 0, Math.PI * 2);
    ctx.fill();

    // Clip to circle
    ctx.save();
    ctx.beginPath();
    ctx.arc(half, half, half - 1, 0, Math.PI * 2);
    ctx.clip();

    // Grid lines (roads approximation)
    ctx.strokeStyle = '#334433';
    ctx.lineWidth = 1;
    const cell = 92; // BLOCK_SIZE + ROAD_WIDTH in world units -> pixels
    const cellPx = cell * scale;
    const offX = ((-playerPos.x % cell) + cell) % cell * scale;
    const offZ = ((-playerPos.z % cell) + cell) % cell * scale;
    for (let x = offX - cellPx; x < s; x += cellPx) {
      ctx.beginPath(); ctx.moveTo(x, 0); ctx.lineTo(x, s); ctx.stroke();
    }
    for (let y = offZ - cellPx; y < s; y += cellPx) {
      ctx.beginPath(); ctx.moveTo(0, y); ctx.lineTo(s, y); ctx.stroke();
    }

    // Remote players
    for (const rp of remotePlayers) {
      const dx = (rp.x - playerPos.x) * scale;
      const dz = (rp.z - playerPos.z) * scale;
      const px = half + dx;
      const pz = half + dz;
      if (px < 0 || px > s || pz < 0 || pz > s) continue;
      ctx.fillStyle = '#ff6633';
      ctx.beginPath();
      ctx.arc(px, pz, 4, 0, Math.PI * 2);
      ctx.fill();
    }


    // Job markers
    for (const mk of markers) {
      const dx = (mk.x - playerPos.x) * scale;
      const dz = (mk.z - playerPos.z) * scale;
      const px = half + dx;
      const pz = half + dz;
      ctx.fillStyle = mk.color;
      ctx.beginPath();
      if (px < 0 || px > s || pz < 0 || pz > s) {
        // Clamp to edge as small square
        const cx2 = Math.max(4, Math.min(s - 4, px));
        const cz2 = Math.max(4, Math.min(s - 4, pz));
        ctx.rect(cx2 - 3, cz2 - 3, 6, 6);
      } else {
        ctx.arc(px, pz, 5, 0, Math.PI * 2);
      }
      ctx.fill();
    }
    // Player (center, arrow)
    ctx.save();
    ctx.translate(half, half);
    ctx.rotate(-playerYaw);
    ctx.fillStyle = '#2a7fff';
    ctx.beginPath();
    ctx.moveTo(0, -8);
    ctx.lineTo(-5, 6);
    ctx.lineTo(5, 6);
    ctx.closePath();
    ctx.fill();
    ctx.restore();

    ctx.restore();

    // Border
    ctx.strokeStyle = 'rgba(255,255,255,.2)';
    ctx.lineWidth = 1.5;
    ctx.beginPath();
    ctx.arc(half, half, half - 1, 0, Math.PI * 2);
    ctx.stroke();
  }

  showNotification(text: string, kind: NotifKind = 'info', duration = 3000) {
    const el = document.createElement('div');
    el.className = `notif ${kind}`;
    el.textContent = text;
    this.notifContainer.appendChild(el);
    this.notifications.push({ el, expires: performance.now() + duration });
  }

  private buildJoystick() {
    const zone = document.createElement('div');
    zone.id = 'joystick-zone';
    const knob = document.createElement('div');
    knob.id = 'joystick-knob';
    zone.appendChild(knob);
    this.root.appendChild(zone);

    const zoneR = 65;
    const knobR = 26;
    let touchId: number | null = null;
    let cx = 0, cy = 0;

    const getCenter = () => {
      const r = zone.getBoundingClientRect();
      return { x: r.left + r.width / 2, y: r.top + r.height / 2 };
    };

    zone.addEventListener('touchstart', (e) => {
      e.preventDefault();
      if (touchId !== null) return;
      const t = e.changedTouches[0];
      touchId = t.identifier;
      const c = getCenter();
      cx = c.x; cy = c.y;
    }, { passive: false });

    zone.addEventListener('touchmove', (e) => {
      e.preventDefault();
      for (const t of Array.from(e.changedTouches)) {
        if (t.identifier !== touchId) continue;
        const dx = t.clientX - cx;
        const dy = t.clientY - cy;
        const dist = Math.min(Math.hypot(dx, dy), zoneR);
        const angle = Math.atan2(dy, dx);
        const nx = Math.cos(angle) * dist;
        const ny = Math.sin(angle) * dist;
        knob.style.left = `${zoneR - knobR + nx}px`;
        knob.style.top  = `${zoneR - knobR + ny}px`;
        // Expose to Input via global (injected below)
        const joyInput = (window as unknown as Record<string, unknown>).__joyInput as Input | undefined;
        if (joyInput) joyInput.setMove(nx / zoneR, ny / zoneR);
      }
    }, { passive: false });

    const reset = (e: TouchEvent) => {
      for (const t of Array.from(e.changedTouches)) {
        if (t.identifier === touchId) {
          touchId = null;
          knob.style.left = `${zoneR - knobR}px`;
          knob.style.top  = `${zoneR - knobR}px`;
          const joyInput = (window as unknown as Record<string, unknown>).__joyInput as Input | undefined;
          if (joyInput) joyInput.setMove(0, 0);
        }
      }
    };
    zone.addEventListener('touchend', reset, { passive: true });
    zone.addEventListener('touchcancel', reset, { passive: true });
  }

  private buildButtons() {
    const makeBtn = (id: string, label: string, action: string) => {
      const btn = document.createElement('div');
      btn.id = id;
      btn.textContent = label;
      btn.dataset['action'] = action;
      this.root.appendChild(btn);

      btn.addEventListener('touchstart', (e) => {
        e.preventDefault();
        const joyInput = (window as unknown as Record<string, unknown>).__joyInput as Input | undefined;
        if (joyInput) joyInput.pressAction(action as Parameters<Input['pressAction']>[0]);
        btn.style.opacity = '0.6';
      }, { passive: false });

      const up = (e: TouchEvent) => {
        e.preventDefault();
        const joyInput = (window as unknown as Record<string, unknown>).__joyInput as Input | undefined;
        if (joyInput) joyInput.releaseAction(action as Parameters<Input['releaseAction']>[0]);
        btn.style.opacity = '1';
      };
      btn.addEventListener('touchend', up, { passive: false });
      btn.addEventListener('touchcancel', up, { passive: false });
    };

    makeBtn('btn-action', 'E', 'action');
    makeBtn('btn-sprint', '⚡', 'sprint');
    makeBtn('btn-brake', '🛑', 'brake');
    makeBtn('btn-attack', '🎯', 'attack');
  }

  setJobObjective(text: string) {
    if (text) {
      this.jobObjectiveEl.textContent = text;
      this.jobObjectiveEl.style.display = 'block';
    } else {
      this.jobObjectiveEl.style.display = 'none';
      this.jobPanel.style.display = 'flex';
    }
  }

  setJobProgress(t: number) {
    if (t < 0) {
      this.jobProgressWrap.style.display = 'none';
    } else {
      this.jobProgressWrap.style.display = 'block';
      this.jobProgressFill.style.width = `${Math.min(t * 100, 100)}%`;
    }
  }
  registerInput(input: Input) {
    (window as unknown as Record<string, unknown>).__joyInput = input;
  }

  updateWeapon(name: string, ammo: number | null, isReloading: boolean, reloadProgress: number): void {
    this.weaponNameEl.textContent = name;
    this.weaponAmmoEl.textContent = ammo === null ? '∞' : ammo.toString();
    const wrap = document.getElementById('weapon-reload-wrap');
    if (wrap) wrap.style.display = isReloading ? 'block' : 'none';
    this.weaponReloadFill.style.width = `${Math.round(reloadProgress * 100)}%`;
  }

  updateTime(timeStr: string): void {
    this.timeEl.textContent = timeStr;
  }

  showShopHint(text: string): void {
    this.shopHint.textContent = text;
    this.shopHint.style.display = 'block';
  }

  hideShopHint(): void { this.shopHint.style.display = 'none'; }

  showShopModal(title: string, items: { name: string; price: number }[], onBuy: (idx: number) => void): void {
    const box = this.shopOverlay.querySelector('#shop-box')!;
    box.innerHTML = `<div id="shop-title">${title}</div>`;
    items.forEach((item, idx) => {
      const row = document.createElement('div');
      row.className = 'shop-item';
      row.innerHTML = `
        <div class="shop-item-info">
          <div class="shop-item-name">${item.name}</div>
          <div class="shop-item-price">₽ ${item.price.toLocaleString('ru-RU')}</div>
        </div>
        <button class="shop-buy-btn">Купить</button>
      `;
      const btn = row.querySelector('.shop-buy-btn') as HTMLButtonElement;
      btn.addEventListener('click', () => {
        btn.disabled = true;
        onBuy(idx);
        setTimeout(() => { btn.disabled = false; }, 500);
      });
      box.appendChild(row);
    });
    const closeBtn = document.createElement('button');
    closeBtn.id = 'shop-close';
    closeBtn.textContent = 'Закрыть';
    closeBtn.addEventListener('click', () => this.hideShopModal());
    box.appendChild(closeBtn);
    this.shopOverlay.classList.add('active');
  }

  hideShopModal(): void { this.shopOverlay.classList.remove('active'); }
  isShopOpen(): boolean { return this.shopOverlay.classList.contains('active'); }
}
