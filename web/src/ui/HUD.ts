import type { Input } from '../input/Input';
import type { JobType } from '../systems/Jobs';
import type { Player } from '../entities/Player';
import type { Economy } from '../systems/Economy';
import type { Wanted } from '../systems/Wanted';
import type { ChatMessage } from '../protocol';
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
  private actionHint!: HTMLElement;
  private roleEl!: HTMLElement;
  private chatEl!: HTMLElement;
  private chatLog!: HTMLElement;
  private chatInput!: HTMLInputElement;
  private chatChannel: 'global' | 'local' = 'global';
  private chatEnabled = false;
  onBoardOpen: (() => void) | null = null;
  onChatSend: ((text: string, channel: 'global' | 'local') => void) | null = null;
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
      #btn-action { position:absolute;bottom:calc(env(safe-area-inset-bottom,20px) + 70px);right:24px;
        width:64px;height:64px;border-radius:50%;
        background:rgba(42,127,255,.75);border:2px solid rgba(255,255,255,.4);
        display:flex;align-items:center;justify-content:center;
        font:700 13px 'Arial',sans-serif;color:#fff;touch-action:none;
        box-shadow:0 2px 8px rgba(0,0,0,.4); }
      #btn-sprint { position:absolute;bottom:calc(env(safe-area-inset-bottom,20px) + 10px);right:calc(24px + 74px);
        width:52px;height:52px;border-radius:50%;
        background:rgba(255,170,34,.7);border:2px solid rgba(255,255,255,.3);
        display:flex;align-items:center;justify-content:center;
        font:700 11px 'Arial',sans-serif;color:#fff;touch-action:none; }
      #btn-brake { position:absolute;bottom:calc(env(safe-area-inset-bottom,20px) + 10px);right:24px;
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
      #job-panel { position:absolute;bottom:calc(env(safe-area-inset-bottom,20px) + 155px);left:20px;max-width:230px;
        background:rgba(0,0,0,.62);border-radius:10px;padding:6px 8px;
        display:grid;grid-template-columns:1fr 1fr;gap:5px;pointer-events:auto; }
      #job-panel span { grid-column:1 / -1;color:#aaa;font:600 9px Arial,sans-serif;text-transform:uppercase; }
      .job-btn { border:none;border-radius:7px;font:700 11px Arial,sans-serif;padding:6px 10px;
        cursor:pointer;text-align:left;color:#fff; }
      .job-taxi    { background:rgba(200,160,0,.9);color:#111; }
      .job-courier { background:rgba(40,120,220,.9); }
      .job-robbery { background:rgba(220,40,40,.9); }
      .job-trucker { background:rgba(150,100,40,.95); }
      .job-mechanic { background:rgba(240,130,0,.95);color:#111; }
      .job-race    { background:rgba(170,60,230,.95); }
      #job-objective { position:absolute;top:calc(env(safe-area-inset-top,12px) + 68px);
        left:50%;transform:translateX(-50%);white-space:nowrap;
        background:rgba(0,0,0,.7);color:#fff;padding:5px 16px;border-radius:20px;
        font:600 12px Arial,sans-serif;display:none;pointer-events:none; }
      #job-progress-wrap { position:absolute;top:calc(env(safe-area-inset-top,12px) + 96px);
        left:50%;transform:translateX(-50%);width:180px;height:8px;
        background:rgba(0,0,0,.5);border-radius:4px;overflow:hidden;display:none; }
      #job-progress-fill { height:100%;background:#dd2222;width:0%;transition:width .1s; }

      /* Weapon HUD */
      #weapon-hud { position:absolute;top:calc(env(safe-area-inset-top,12px) + 158px);right:12px;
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
      #btn-attack { position:absolute;bottom:calc(env(safe-area-inset-bottom,20px) + 155px);right:24px;
        width:52px;height:52px;border-radius:50%;
        background:rgba(220,40,40,.78);border:2px solid rgba(255,255,255,.3);
        display:flex;align-items:center;justify-content:center;
        font:700 20px Arial,sans-serif;color:#fff;touch-action:none;
        box-shadow:0 2px 8px rgba(0,0,0,.4); }

      /* Shop hint */
      #shop-hint { position:absolute;bottom:calc(env(safe-area-inset-bottom,20px) + 280px);left:50%;
        transform:translateX(-50%);white-space:nowrap;
        background:rgba(0,0,0,.78);color:#fff;padding:5px 16px;border-radius:20px;
        font:600 12px Arial,sans-serif;display:none;pointer-events:none; }

      #action-hint { position:absolute;bottom:calc(env(safe-area-inset-bottom,20px) + 320px);left:50%;
        transform:translateX(-50%);white-space:nowrap;
        background:rgba(20,40,90,.88);color:#fff;padding:5px 16px;border-radius:20px;
        font:700 12px Arial,sans-serif;display:none;pointer-events:none; }
      #hud-role { font:700 11px/1 Arial,sans-serif;margin-top:2px;text-shadow:0 1px 3px rgba(0,0,0,.8); }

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
      .shop-item-note { color:#9aa;font:400 11px Arial,sans-serif;margin-top:2px;line-height:1.3; }
      .shop-buy-btn { background:#2a7fff;color:#fff;border:none;border-radius:6px;
        font:700 11px Arial,sans-serif;padding:6px 10px;cursor:pointer;white-space:nowrap; }
      .shop-buy-btn:hover { background:#1a6fee; }
      .shop-buy-btn:disabled { background:#444;cursor:default; }
      #shop-close { background:rgba(255,255,255,.1);color:#ccc;border:1px solid #444;border-radius:8px;
        font:600 13px Arial,sans-serif;padding:10px;cursor:pointer;margin-top:2px; }
      #shop-close:hover { background:rgba(255,255,255,.18); }

      /* Login extras */
      #login-tabs { display:flex;gap:6px; }
      .login-tab { flex:1;background:#262640;color:#aaa;border:1px solid #444;border-radius:8px;
        font:700 13px Arial,sans-serif;padding:8px;cursor:pointer; }
      .login-tab.active { background:var(--accent);color:#fff;border-color:var(--accent); }
      #login-err { color:#ee5533;font:400 12px Arial,sans-serif;min-height:14px; }
      #login-adv summary { color:#888;font:400 12px Arial,sans-serif;cursor:pointer;margin-bottom:6px; }
      #login-adv .login-input { width:100%; }
      #login-busy { color:#ccc;font:400 14px Arial,sans-serif;text-align:center; }

      /* Chat */
      #chat { position:absolute;top:calc(env(safe-area-inset-top,12px) + 84px);left:12px;
        width:min(320px,56vw);display:flex;flex-direction:column;gap:4px;pointer-events:none;z-index:20; }
      #chat-log { display:flex;flex-direction:column;justify-content:flex-end;max-height:150px;overflow:hidden; }
      #chat.open #chat-log { max-height:38vh;overflow-y:auto;pointer-events:auto; }
      .chat-line { font:12px/1.35 Arial,sans-serif;color:#fff;background:rgba(0,0,0,.32);
        text-shadow:0 0 3px #000;padding:1px 6px;border-radius:4px;margin-top:2px;word-break:break-word; }
      .chat-line.old { display:none; }
      #chat.open .chat-line.old { display:block;opacity:.85; }
      .chat-line.global .chat-tag { color:#7fd1ff; }
      .chat-line.local { color:#e3edf7; }
      .chat-line.local .chat-tag { color:#9be39b; }
      .chat-line.me { color:#d3a6ff;font-style:italic; }
      .chat-line.do { color:#ffc27a;font-style:italic; }
      .chat-line.gang { color:#ff9a9a; }
      #hud-board { pointer-events:auto;margin-top:4px;background:rgba(0,0,0,.55);color:#fff;border:1px solid rgba(255,255,255,.25);
        border-radius:8px;font:700 12px Arial,sans-serif;padding:3px 8px;cursor:pointer; }
      .board-tabs { display:flex;gap:4px;margin-bottom:8px; }
      .board-tab { flex:1;background:#262640;color:#aab;border:none;border-radius:7px;font:700 11px Arial,sans-serif;padding:6px 2px;cursor:pointer; }
      .board-tab.on { background:#3a6bff;color:#fff; }
      .board-row { display:flex;gap:8px;align-items:center;background:#262640;border-radius:8px;padding:7px 10px;margin-bottom:5px;
        color:#ddd;font:400 12px Arial,sans-serif; }
      .board-row.me { outline:1px solid #ffcc44; }
      .board-pos { width:22px;color:#ffcc44;font-weight:700; }
      .board-name { flex:1;overflow:hidden;text-overflow:ellipsis;white-space:nowrap; }
      .board-val { color:#9fd; font-weight:700; }
      .board-empty { color:#889;font:400 12px Arial,sans-serif;text-align:center;padding:14px 0; }
      #chat-bar { display:none;gap:4px;pointer-events:auto; }
      #chat.open #chat-bar { display:flex; }
      #chat.open #chat-open { display:none; }
      #chat-input { flex:1;min-width:0;background:rgba(0,0,0,.72);border:1px solid #556;border-radius:8px;
        color:#fff;font:15px Arial,sans-serif;padding:6px 8px;outline:none; }
      #chat-bar button,#chat-open { background:rgba(0,0,0,.65);color:#fff;border:1px solid rgba(255,255,255,.25);
        border-radius:8px;font:700 12px Arial,sans-serif;padding:6px 9px;cursor:pointer;pointer-events:auto; }
      #chat-open { align-self:flex-start;font-size:16px; }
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
        <div id="hud-role"></div>
        <button type="button" id="hud-board">🏆 Рейтинг</button>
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
    this.roleEl = document.getElementById('hud-role')!;
    document.getElementById('hud-board')!.addEventListener('click', () => this.onBoardOpen?.());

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
      <button class="job-btn job-trucker" id="jb-trucker">🚚 Дальнобой</button>
      <button class="job-btn job-mechanic" id="jb-mechanic">🔧 Механик</button>
      <button class="job-btn job-race"    id="jb-race">🏁 Гонка</button>
    `;
    this.root.appendChild(this.jobPanel);
    ['taxi','courier','robbery','trucker','mechanic','race'].forEach((t) => {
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

    this.actionHint = document.createElement('div');
    this.actionHint.id = 'action-hint';
    this.root.appendChild(this.actionHint);

    // ── SHOP OVERLAY ─────────────────────────────────────────────────────
    this.shopOverlay = document.createElement('div');
    this.shopOverlay.id = 'shop-overlay';
    this.shopOverlay.innerHTML = `<div id="shop-box"><div id="shop-title">Магазин</div></div>`;
    this.root.appendChild(this.shopOverlay);

    this.buildChat();
  }

  showLoginBusy(text: string) {
    this.loginOverlay.innerHTML = `
      <div id="login-box">
        <h2>🏙️ Black Russia</h2>
        <p id="login-busy"></p>
      </div>
    `;
    document.getElementById('login-busy')!.textContent = text;
    this.loginOverlay.style.display = 'flex';
  }

  showLoginForm(
    onSubmit: (mode: 'login' | 'register', username: string, password: string, serverUrl: string) => Promise<string | null>,
    prefill: { username?: string; server?: string } = {},
  ) {
    this.loginOverlay.innerHTML = `
      <div id="login-box">
        <h2>🏙️ Black Russia</h2>
        <p>Мобильная онлайн RP-игра</p>
        <div id="login-tabs">
          <button type="button" id="tab-login" class="login-tab active">Вход</button>
          <button type="button" id="tab-register" class="login-tab">Регистрация</button>
        </div>
        <label class="login-label" for="inp-nick">Ник</label>
        <input id="inp-nick" class="login-input" placeholder="Например: Zahar" maxlength="20"
          autocomplete="username" autocapitalize="off" spellcheck="false" />
        <label class="login-label" for="inp-pass">Пароль</label>
        <input id="inp-pass" type="password" class="login-input" placeholder="Минимум 6 символов" maxlength="64"
          autocomplete="current-password" />
        <details id="login-adv">
          <summary>Дополнительно</summary>
          <input id="inp-srv" class="login-input" placeholder="Адрес сервера (по умолчанию основной)"
            autocomplete="off" autocapitalize="off" spellcheck="false" />
        </details>
        <div id="login-err"></div>
        <button type="button" id="btn-join" class="login-btn">Войти в игру</button>
      </div>
    `;
    this.loginOverlay.style.display = 'flex';

    const nickInp = document.getElementById('inp-nick') as HTMLInputElement;
    const passInp = document.getElementById('inp-pass') as HTMLInputElement;
    const srvInp = document.getElementById('inp-srv') as HTMLInputElement;
    const btn = document.getElementById('btn-join') as HTMLButtonElement;
    const err = document.getElementById('login-err')!;
    const tabLogin = document.getElementById('tab-login')!;
    const tabRegister = document.getElementById('tab-register')!;
    nickInp.value = prefill.username ?? '';
    srvInp.value = prefill.server ?? '';

    let mode: 'login' | 'register' = 'login';
    const setMode = (m: 'login' | 'register') => {
      mode = m;
      tabLogin.classList.toggle('active', m === 'login');
      tabRegister.classList.toggle('active', m === 'register');
      btn.textContent = m === 'login' ? 'Войти в игру' : 'Создать аккаунт';
      passInp.autocomplete = m === 'login' ? 'current-password' : 'new-password';
      err.textContent = '';
    };
    tabLogin.addEventListener('click', () => setMode('login'));
    tabRegister.addEventListener('click', () => setMode('register'));

    const submit = async () => {
      if (btn.disabled) return;
      const nick = nickInp.value.trim();
      const pass = passInp.value;
      if (nick.length < 3) { err.textContent = 'Ник: минимум 3 символа'; return; }
      if (mode === 'register' && pass.length < 6) { err.textContent = 'Пароль: минимум 6 символов'; return; }
      if (!pass) { err.textContent = 'Введите пароль'; return; }
      err.textContent = '';
      btn.disabled = true;
      const label = btn.textContent;
      btn.textContent = 'Подключение…';
      const error = await onSubmit(mode, nick, pass, srvInp.value.trim());
      if (error === null) {
        this.hideLogin();
      } else {
        err.textContent = error;
        btn.disabled = false;
        btn.textContent = label;
      }
    };
    btn.addEventListener('click', () => void submit());
    passInp.addEventListener('keydown', (e) => { if (e.key === 'Enter') void submit(); });
  }

  hideLogin() {
    this.loginOverlay.style.display = 'none';
  }

  // ── Chat ───────────────────────────────────────────────────────────────

  setChatEnabled(enabled: boolean) {
    this.chatEnabled = enabled;
    this.chatEl.style.display = enabled ? 'flex' : 'none';
    if (!enabled) this.closeChat();
  }

  addChatMessage(msg: ChatMessage) {
    const line = document.createElement('div');
    line.className = `chat-line ${msg.channel}`;
    if (msg.channel === 'me') {
      line.textContent = `* ${msg.from} ${msg.text}`;
    } else if (msg.channel === 'do') {
      line.textContent = `* ${msg.text} (${msg.from})`;
    } else {
      const tag = document.createElement('span');
      tag.className = 'chat-tag';
      tag.textContent = msg.channel === 'global' ? '[Общий] ' : msg.channel === 'gang' ? '[Банда] ' : '[Рядом] ';
      line.append(tag, document.createTextNode(`${msg.from}: ${msg.text}`));
    }
    this.chatLog.appendChild(line);
    while (this.chatLog.childElementCount > 60) this.chatLog.firstElementChild!.remove();
    this.chatLog.scrollTop = this.chatLog.scrollHeight;
    setTimeout(() => line.classList.add('old'), 12000);
  }

  openChat() {
    if (!this.chatEnabled) return;
    this.chatEl.classList.add('open');
    document.exitPointerLock?.();
    this.chatLog.scrollTop = this.chatLog.scrollHeight;
    setTimeout(() => this.chatInput.focus(), 0);
  }

  closeChat() {
    this.chatEl.classList.remove('open');
    this.chatInput.blur();
  }

  private submitChat() {
    const text = this.chatInput.value.trim();
    this.chatInput.value = '';
    if (text) this.onChatSend?.(text, this.chatChannel);
    this.closeChat();
  }

  private buildChat() {
    this.chatEl = document.createElement('div');
    this.chatEl.id = 'chat';
    this.chatEl.style.display = 'none';
    this.chatEl.innerHTML = `
      <div id="chat-log"></div>
      <div id="chat-bar">
        <button type="button" id="chat-channel">Общий</button>
        <input id="chat-input" maxlength="200" placeholder="Сообщение… (/me /do /gc /gang)" autocomplete="off" />
        <button type="button" id="chat-send">➤</button>
        <button type="button" id="chat-close">✕</button>
      </div>
      <button type="button" id="chat-open">💬</button>
    `;
    this.root.appendChild(this.chatEl);
    this.chatLog = document.getElementById('chat-log')!;
    this.chatInput = document.getElementById('chat-input') as HTMLInputElement;
    const channelBtn = document.getElementById('chat-channel')!;

    channelBtn.addEventListener('click', () => {
      this.chatChannel = this.chatChannel === 'global' ? 'local' : 'global';
      channelBtn.textContent = this.chatChannel === 'global' ? 'Общий' : 'Рядом';
      this.chatInput.focus();
    });
    document.getElementById('chat-open')!.addEventListener('click', () => this.openChat());
    document.getElementById('chat-close')!.addEventListener('click', () => this.closeChat());
    document.getElementById('chat-send')!.addEventListener('click', () => this.submitChat());
    this.chatInput.addEventListener('keydown', (e) => {
      // Stop here: the window-level Enter shortcut would otherwise reopen the chat we just closed.
      if (e.key === 'Enter') { e.preventDefault(); e.stopPropagation(); this.submitChat(); }
      else if (e.key === 'Escape') { e.stopPropagation(); this.closeChat(); }
    });

    window.addEventListener('keydown', (e) => {
      if (e.code !== 'Enter' || !this.chatEnabled || this.chatEl.classList.contains('open')) return;
      const active = document.activeElement as HTMLElement | null;
      if (active && (active.tagName === 'INPUT' || active.tagName === 'TEXTAREA')) return;
      e.preventDefault();
      this.openChat();
    });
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
    remotePlayers: Array<{ x: number; z: number; color?: string }>,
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
      ctx.fillStyle = rp.color ?? '#ff6633';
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
      this.jobPanel.style.display = 'grid';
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

  /** A second, higher hint line (e.g. "arrest a suspect") that doesn't fight with the shop hint. */
  showActionHint(text: string): void {
    if (this.actionHint.textContent !== text) this.actionHint.textContent = text;
    this.actionHint.style.display = 'block';
  }

  hideActionHint(): void { this.actionHint.style.display = 'none'; }

  setRole(label: string, color: string): void {
    this.roleEl.textContent = label;
    this.roleEl.style.color = color;
  }

  /** A `price` of null hides the price line and shows `note` instead; `label` replaces "Купить". */
  showShopModal(
    title: string,
    items: { name: string; price: number | null; note?: string; label?: string; disabled?: boolean }[],
    onBuy: (idx: number) => void,
  ): void {
    const box = this.shopOverlay.querySelector('#shop-box')!;
    box.innerHTML = `<div id="shop-title">${title}</div>`;
    items.forEach((item, idx) => {
      const row = document.createElement('div');
      row.className = 'shop-item';
      row.innerHTML = `
        <div class="shop-item-info">
          <div class="shop-item-name">${item.name}</div>
          ${item.price === null
            ? `<div class="shop-item-note">${item.note ?? ''}</div>`
            : `<div class="shop-item-price">₽ ${item.price.toLocaleString('ru-RU')}</div>`}
        </div>
        <button class="shop-buy-btn">${item.label ?? 'Купить'}</button>
      `;
      const btn = row.querySelector('.shop-buy-btn') as HTMLButtonElement;
      if (item.disabled) btn.disabled = true;
      btn.addEventListener('click', () => {
        btn.disabled = true;
        onBuy(idx);
        setTimeout(() => { btn.disabled = !!item.disabled; }, 500);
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

  /** Rankings window: one tab per list, `me` is highlighted. */
  showBoard(
    tabs: { label: string; rows: { username: string; value: string }[] }[],
    me: string,
    active = 0,
  ): void {
    const box = this.shopOverlay.querySelector('#shop-box')!;
    box.innerHTML = '<div id="shop-title">🏆 Рейтинг</div>';
    const bar = document.createElement('div');
    bar.className = 'board-tabs';
    tabs.forEach((t, i) => {
      const b = document.createElement('button');
      b.type = 'button';
      b.className = 'board-tab' + (i === active ? ' on' : '');
      b.textContent = t.label;
      b.addEventListener('click', () => this.showBoard(tabs, me, i));
      bar.appendChild(b);
    });
    box.appendChild(bar);
    const rows = tabs[active].rows;
    if (!rows.length) {
      const e = document.createElement('div');
      e.className = 'board-empty';
      e.textContent = 'Пока пусто';
      box.appendChild(e);
    }
    rows.forEach((r, i) => {
      const row = document.createElement('div');
      row.className = 'board-row' + (r.username === me ? ' me' : '');
      const pos = document.createElement('span');
      pos.className = 'board-pos';
      pos.textContent = String(i + 1);
      const name = document.createElement('span');
      name.className = 'board-name';
      name.textContent = r.username; // textContent: names are user input
      const val = document.createElement('span');
      val.className = 'board-val';
      val.textContent = r.value;
      row.append(pos, name, val);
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
