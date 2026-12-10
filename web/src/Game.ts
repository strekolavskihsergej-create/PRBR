import { SKIN_PRICE, Wardrobe } from './systems/Wardrobe';
import { Weather, WEATHER_LABEL } from './systems/Weather';
import {
  ACESFilmicToneMapping,
  Clock,
  PerspectiveCamera,
  Scene,
  SRGBColorSpace,
  WebGLRenderer,
} from 'three';
import RAPIER from '@dimforge/rapier3d-compat';
import { City } from './world/City';
import { Player } from './entities/Player';
import { Camera } from './systems/Camera';
import { Network } from './systems/Network';
import { Economy } from './systems/Economy';
import { Wanted } from './systems/Wanted';
import { Traffic } from './systems/Traffic';
import { Jobs } from './systems/Jobs';
import { AudioSystem } from './systems/Audio';
import { DayNight } from './systems/DayNight';
import { NPCSystem } from './systems/NPC';
import { WeaponSystem } from './systems/WeaponSystem';
import { Shops } from './systems/Shops';
import { Hall } from './systems/Hall';
import { PoliceSystem } from './systems/Police';
import { Input } from './input/Input';
import { HUD } from './ui/HUD';
import { preloadModels } from './assets/Models';
import { CHARACTER_MODELS } from './entities/Character';
import { CAR_MODELS } from './entities/Vehicle';
import { Physics } from './physics/Physics';
import { FACTIONS, type FactionId, HALL_POS, isFaction, skinFor } from './factions';
import type { Profile } from './protocol';
import { clearSession, loadSession, saveSession } from './session';
import { GRAVITY } from './constants';

export class Game {
  renderer: WebGLRenderer;
  scene: Scene;
  camera: PerspectiveCamera;
  clock: Clock;
  physics: Physics;

  city!: City;
  player!: Player;
  cameraSystem!: Camera;
  network!: Network;
  economy!: Economy;
  wanted!: Wanted;
  traffic!: Traffic;
  jobs!: Jobs;
  audio!: AudioSystem;
  weather!: Weather;
  wardrobe!: Wardrobe;
  /** Saved civilian look ('' = never changed). */
  private skin = '';
  private gang = '';
  dayNight!: DayNight;
  npcSystem!: NPCSystem;
  weapons!: WeaponSystem;
  shops!: Shops;
  hall!: Hall;
  police!: PoliceSystem;
  input!: Input;
  hud!: HUD;
  private _prevMoney = 0;
  private _saveTimer = 0;
  faction: FactionId = 'civilian';
  private username = '';
  private bustGrace = 0;

  constructor() {
    const canvas = document.getElementById('game') as HTMLCanvasElement;

    this.renderer = new WebGLRenderer({ canvas, antialias: false, powerPreference: 'high-performance' });
    this.renderer.setPixelRatio(Math.min(devicePixelRatio, 1.5));
    this.renderer.toneMapping = ACESFilmicToneMapping;
    this.renderer.toneMappingExposure = 1.0;
    this.renderer.outputColorSpace = SRGBColorSpace;
    this.renderer.shadowMap.enabled = true;

    this.scene = new Scene();
    this.camera = new PerspectiveCamera(70, 1, 0.5, 1200);
    this.clock = new Clock();

    const rapierWorld = new RAPIER.World({ x: 0, y: GRAVITY, z: 0 });
    this.physics = new Physics(rapierWorld);

    this.handleResize();
    window.addEventListener('resize', () => this.handleResize());
  }

  async init() {
    // HUD (must be first so systems can call showNotification)
    this.hud = new HUD();

    // Lighting & day-night
    this.dayNight = new DayNight(this.scene);

    // Audio (context starts suspended until user gesture)
    this.audio = new AudioSystem();
    this.audio.init();
    this.weather = new Weather(this.scene, this.camera, this.dayNight, this.audio);
    const resumeAudio = () => this.audio.resume();
    document.addEventListener('touchstart', resumeAudio, { once: true });
    document.addEventListener('click', resumeAudio, { once: true });

    // Input
    this.input = new Input();
    this.hud.registerInput(this.input);

    // Economy & wanted
    this.economy = new Economy(this.hud);
    this.wanted = new Wanted(this.hud);

    // City
    this.hud.showNotification('Генерация города…', 'info', 1500);
    this.city = new City(this.scene, this.physics);
    await this.city.build();

    // 3D models must be in memory before the first car / person is built (missing ones fall back to blocks)
    await preloadModels([...CAR_MODELS, ...CHARACTER_MODELS]);

    // Player
    const spawn = this.city.getSpawnPoint(0);
    this.player = new Player(this.scene, this.physics);
    this.player.body.setNextKinematicTranslation({ x: spawn.x, y: spawn.y, z: spawn.z });
    this.player.position.copy(spawn);

    // Camera
    this.cameraSystem = new Camera(this.camera, this.player, this.input);

    // Traffic
    this.traffic = new Traffic(this.scene, this.physics);

    // Jobs
    this.jobs = new Jobs(this.scene);
    this.hud.onJobSelect = (type) => this.jobs.start(type, this.hud, this.player);

    // Network
    this.network = new Network(this.player, this.scene, this.hud);
    this.network.onChat = (msg) => this.hud.addChatMessage(msg);
    this.network.onSessionLost = () => {
      clearSession();
      this.network.logout();
      this.promptLogin();
    };
    this.hud.onChatSend = (text, channel) => this.network.sendChat(text, channel);
    this.network.wantedLevel = () => this.wanted.level;
    this.network.onArrested = (by, fine) => this.bust(fine, `вас задержал ${by}`, true);
    this.network.onArrestOk = (target, reward) => {
      this.economy.add(reward, `Задержание: ${target}`);
      this.hud.showNotification(`👮 ${target} задержан`, 'success');
    };
    this.jobs.onComplete = (type, reward) => this.network.reportJob(type, reward);
    this.network.onGangState = (gang) => {
      this.gang = gang;
      this.refreshRoleLabel();
    };
    this.hud.onBoardOpen = () => void this.openBoard();
    this.jobs.rewardBonus = (type) => (type === 'taxi' && this.faction === 'taxi' ? 1.5 : type === 'robbery' && this.faction === 'gang' ? 1.3 : 1);

    // NPC, weapons, shops
    this.npcSystem = new NPCSystem(this.scene);
    this.weapons = new WeaponSystem();
    this.shops = new Shops(this.scene);
    this.hall = new Hall(this.scene);
    this.wardrobe = new Wardrobe(this.scene);
    this.police = new PoliceSystem(this.scene);
    this._prevMoney = this.economy.money;

    // Progress is flushed when the app goes to the background, not only on the timer.
    document.addEventListener('visibilitychange', () => {
      if (document.visibilityState === 'hidden') this.saveProgress();
    });
    window.addEventListener('pagehide', () => this.saveProgress());

    this.hud.showNotification('Город готов!', 'success', 2000);
    void this.beginSession();
  }

  private async beginSession() {
    const saved = loadSession();
    if (saved) {
      this.hud.showLoginBusy('Вход в аккаунт…');
      this.network.connect(saved.server);
      const res = await this.network.authenticate({ mode: 'token', username: saved.username, token: saved.token });
      if (res.ok) {
        this.onAuthed(res.profile);
        return;
      }
      // Keep the token across plain network failures; only a rejected token is final.
      if (res.code === 'invalid_token' || res.code === 'invalid_username') clearSession();
      else this.hud.showNotification(res.message, 'error', 4000);
    }
    this.promptLogin();
  }

  private promptLogin() {
    this.hud.setChatEnabled(false);
    const saved = loadSession();
    this.hud.showLoginForm(
      async (mode, username, password, serverUrl) => {
        this.network.connect(serverUrl);
        const res = await this.network.authenticate({ mode, username, password });
        if (!res.ok) return res.message;
        saveSession({ username: res.profile.username, token: this.network.getSessionToken() ?? '', server: serverUrl });
        this.onAuthed(res.profile);
        return null;
      },
      { username: saved?.username, server: saved?.server },
    );
  }

  private onAuthed(profile: Profile) {
    this.applyProfile(profile);
    this.hud.hideLogin();
    this.hud.setChatEnabled(true);
    this.hud.showNotification(`Добро пожаловать, ${profile.username}!`, 'success');
    this._saveTimer = 0;
  }

  private applyProfile(p: Profile) {
    this.username = p.username;
    this.skin = p.skin ?? '';
    this.gang = p.gang ?? '';
    this.applyFaction(isFaction(p.faction) ? p.faction : 'civilian', false);
    this.economy.money = p.money;
    this._prevMoney = this.economy.money;
    this.player.health = p.health;
    this.player.armor = p.armor;
    this.weapons.restore(p.weapons, p.currentWeapon);
    if (p.position) {
      const { x, y, z } = p.position;
      this.player.body.setNextKinematicTranslation({ x, y: y + 0.3, z });
      this.player.position.set(x, y + 0.3, z);
    }
  }

  private async chooseFaction(id: FactionId) {
    if (id === this.faction) return;
    const res = await this.network.setFaction(id);
    if (!res.ok) {
      this.hud.showNotification(res.message, 'error', 4000);
      return;
    }
    this.applyFaction(res.faction, true);
  }

  private refreshRoleLabel() {
    const def = FACTIONS[this.faction];
    this.hud.setRole(`${def.emoji} ${def.name}${this.gang ? ` · [${this.gang}]` : ''}`, def.color);
  }

  private async openBoard() {
    const res = await this.network.getLeaderboard();
    if (!res.ok) {
      this.hud.showNotification(res.message, 'error', 3000);
      return;
    }
    const b = res.board;
    const fmt = (rows: { username: string; value: number }[], unit: string) =>
      rows.map((r) => ({ username: r.username, value: `${unit === '₽' ? '₽' : ''}${r.value.toLocaleString('ru-RU')}${unit === '₽' ? '' : ' ' + unit}` }));
    this.hud.showBoard(
      [
        { label: '💰 Богатые', rows: fmt(b.money, '₽') },
        { label: '💼 Работы', rows: fmt(b.jobs, 'раз') },
        { label: '👮 Аресты', rows: fmt(b.arrests, 'раз') },
      ],
      this.username,
    );
  }

  private async chooseSkin(letter: string) {
    if (letter === this.skin) return;
    const cost = this.skin === '' ? 0 : SKIN_PRICE;
    if (cost > 0 && this.economy.money < cost) {
      this.hud.showNotification('Недостаточно денег!', 'error');
      return;
    }
    const res = await this.network.setSkin(letter);
    if (!res.ok) {
      this.hud.showNotification(res.message, 'error', 4000);
      return;
    }
    if (cost > 0) this.economy.spend(cost, 'Новая одежда');
    this.skin = res.skin;
    this.player.setSkin(skinFor(this.faction, this.username, this.skin));
    this.hud.showNotification(
      this.faction === 'civilian' ? '👕 Новый образ!' : '👕 Образ сохранён — он будет виден, когда вы снова станете гражданским',
      'success',
      3500,
    );
  }

  /** Puts the role on: uniform, HUD label and rules. `announce` is false when it is merely restored at login. */
  private applyFaction(id: FactionId, announce: boolean) {
    const def = FACTIONS[id];
    this.faction = id;
    this.player.setSkin(skinFor(id, this.username, this.skin));
    this.refreshRoleLabel();
    this.wanted.setEnabled(id !== 'police');
    this.police.clear();
    if (!announce) return;

    this.hud.showNotification(`Ваша роль: ${def.emoji} ${def.name}`, 'success', 4000);
    if (id === 'police' && this.weapons.ammo.pistol < 12) this.weapons.give('pistol', 12 - this.weapons.ammo.pistol);
  }

  /** Arrest: a fine, the wanted level is wiped and the player is taken to the station by the city hall. */
  private bust(fine: number, reason: string, force = false) {
    // The grace period only stops a patrol from re-arresting right after release; a player arrest is already
    // rate limited by the server.
    if (this.bustGrace > 0 && !force) return;
    this.bustGrace = 8;
    if (this.player.isInVehicle) this.player.exitVehicle();

    const paid = Math.min(Math.floor(this.economy.money), Math.max(0, Math.floor(fine)));
    this.economy.money -= paid;
    this.wanted.reset();
    this.police.clear();
    this.player.teleport(HALL_POS.x + 6, 1.2, HALL_POS.z + 6);
    this.player.health = Math.max(this.player.health, 50);
    this.hud.showNotification(`🚔 ${reason[0].toUpperCase()}${reason.slice(1)}. Штраф ₽${paid.toLocaleString('ru-RU')}`, 'error', 6000);
  }

  /** Police players: walk up to a wanted player and press E. */
  private updateArrestPrompt(): boolean {
    const near = this.faction === 'police' && !this.player.isInVehicle && !this.hud.isShopOpen()
      ? this.network.getRemotePlayers()
          .filter((r) => r.wanted > 0 && Math.hypot(r.position.x - this.player.position.x, r.position.z - this.player.position.z) < 3)
          .sort((a, b) => b.wanted - a.wanted)[0]
      : undefined;
    if (!near) {
      this.hud.hideActionHint();
      return false;
    }
    this.hud.showActionHint(`E — Арестовать ${near.username} ${'★'.repeat(near.wanted)}`);
    if (this.input.justPressed('action')) this.network.sendArrest(near.id);
    return true;
  }

  private saveProgress() {
    if (!this.network?.isAuthed) return;
    const p = this.player.position;
    this.network.saveState({
      money: Math.floor(this.economy.money),
      health: this.player.health,
      armor: this.player.armor,
      position: { x: p.x, y: p.y, z: p.z },
      ...this.weapons.snapshot(),
    });
  }

  start() {
    this.init().then(() => {
      this.loop();
    }).catch((err: unknown) => {
      console.error('[Game] Init failed', err);
      this.hud?.showNotification('Ошибка инициализации игры', 'error', 10000);
    });
  }

  private loop() {
    requestAnimationFrame(() => this.loop());

    const rawDt = this.clock.getDelta();
    const dt = Math.min(rawDt, 0.05);

    // Physics
    this.physics.step(dt);

    // Systems
    this.weather.update(dt);
    this.dayNight.update(dt, this.player.position);
    this.wanted.update(dt);
    this.player.update(dt, this.input, this.traffic.getVehicles());
    this.cameraSystem.update(dt);
    this.traffic.update(dt);
    this.jobs.update(dt, this.player, this.economy, this.wanted, this.hud, this.input);
    this.npcSystem.update(dt, this.player, this.wanted);
    this.bustGrace = Math.max(0, this.bustGrace - dt);
    if (this.police.update(dt, this.player, this.wanted.level) && this.bustGrace === 0) {
      this.bust(200 + 300 * this.wanted.level, 'вас задержал патруль');
    }
    for (let i = this.police.takeKilled(); i > 0; i--) this.wanted.addStar();
    const arresting = this.updateArrestPrompt();
    this.weapons.update(dt);
    this.shops.update(dt, this.player, this.economy, this.wanted, this.weapons, this.hud, this.input);
    // After the shops: they close an open modal on E, which would otherwise swallow the press that opened ours.
    this.hall.update(this.player, this.faction, this.hud, this.input, arresting, (id) => void this.chooseFaction(id));
    this.wardrobe.update(this.player, this.skin, this.skin === '', this.hud, this.input, arresting, (l) => void this.chooseSkin(l));
    this.network.update(dt);

    // Attack input
    if (!this.player.isInVehicle) {
      const fireInput = this.input.isHeld('attack') || this.input.justPressed('attack');
      if (fireInput && this.weapons.fire(this.camera, [this.npcSystem, this.police])) {
        if (this.weapons.current === 'fist') {
          this.audio.playPunch();
        } else {
          this.audio.playGunshot();
          this.wanted.addStar();
        }
      }
    }

    // Audio: footsteps + engine
    const mv = this.input.getMove();
    const isMoving = !this.player.isInVehicle && (Math.abs(mv.x) > 0.1 || Math.abs(mv.y) > 0.1);
    this.audio.updateFootstep(dt, isMoving, this.player.isInVehicle);
    this.audio.setEngineSpeed(this.player.vehicle?.currentSpeed ?? 0, this.player.isInVehicle);

    // Money sound
    if (this.economy.money > this._prevMoney) this.audio.playMoney();
    this._prevMoney = this.economy.money;

    // Autosave
    this._saveTimer += dt;
    if (this._saveTimer >= 30) {
      this._saveTimer = 0;
      this.saveProgress();
    }

    // HUD
    this.hud.update(this.player, this.economy, this.wanted);
    this.hud.updateOnline(this.network.getPlayerCount());
    this.hud.updateTime(`${WEATHER_LABEL[this.weather.current]} ${this.dayNight.getTimeString()}`);
    const def = this.weapons.getDef();
    this.hud.updateWeapon(
      `${def.emoji} ${def.nameLong}`,
      this.weapons.current === 'fist' ? null : this.weapons.getCurrentAmmo(),
      this.weapons.getIsReloading(),
      this.weapons.getReloadProgress(),
    );
    this.hud.drawMinimap(
      { x: this.player.position.x, z: this.player.position.z },
      this.player.yaw,
      this.network.getRemotePlayers().map((r) => ({
        x: r.position.x,
        z: r.position.z,
        color: r.wanted > 0 && this.faction === 'police' ? '#ff3333' : FACTIONS[r.faction].color,
      })),
      [...this.jobs.getMarkers(), ...this.shops.getMarkers(), this.hall.getMarker(), this.wardrobe.getMarker()],
    );

    // Input flush
    this.input.flush();

    // Render
    this.renderer.render(this.scene, this.camera);
  }

  private handleResize() {
    const w = window.innerWidth;
    const h = window.innerHeight;
    this.renderer.setSize(w, h, false);
    this.camera.aspect = w / h;
    this.camera.updateProjectionMatrix();
  }
}
