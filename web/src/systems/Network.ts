import { io, type Socket } from 'socket.io-client';
import {
  BoxGeometry,
  CanvasTexture,
  Group,
  Mesh,
  MeshLambertMaterial,
  Scene,
  Sprite,
  SpriteMaterial,
  Vector3,
} from 'three';
import { Character } from '../entities/Character';
import { FACTIONS, type FactionId, isFaction, skinFor } from '../factions';
import type { Player } from '../entities/Player';
import type { HUD } from '../ui/HUD';
import type { AuthRequest, AuthResult, ChatChannel, ChatMessage, BoardResult, FactionResult, SaveState, SkinResult } from '../protocol';
import { NETWORK_SYNC_HZ, PLAYER_HEIGHT, SERVER_DEFAULT } from '../constants';

interface RemotePlayerData {
  id: string;
  username: string;
  position: { x: number; y: number; z: number };
  yaw?: number;
  faction?: FactionId;
  skin?: string;
  gang?: string;
  wanted?: number;
}

export interface RemoteInfo {
  id: string;
  username: string;
  position: Vector3;
  faction: FactionId;
  wanted: number;
}

const AUTH_TIMEOUT_MS = 15000;
const TERMINAL_AUTH_CODES = new Set(['invalid_token', 'invalid_username']);

/** The floating name above a person: role icon + name in the role colour, red stars while wanted. */
class NameTag {
  readonly sprite: Sprite;
  private canvas = document.createElement('canvas');
  private texture: CanvasTexture;
  private key = '';

  constructor(private name: string) {
    this.canvas.width = 256;
    this.canvas.height = 96;
    this.texture = new CanvasTexture(this.canvas);
    this.sprite = new Sprite(new SpriteMaterial({ map: this.texture, transparent: true }));
    this.sprite.scale.set(3, 1.125, 1);
    this.sprite.position.y = 2.4;
    this.draw('civilian', 0);
  }

  draw(faction: FactionId, wanted: number, gang = '') {
    const key = faction + ':' + wanted + ':' + gang;
    if (key === this.key) return;
    this.key = key;
    const def = FACTIONS[faction];
    const ctx = this.canvas.getContext('2d')!;
    ctx.clearRect(0, 0, 256, 96);
    ctx.fillStyle = 'rgba(0,0,0,0.55)';
    ctx.fillRect(4, 28, 248, 48);
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.font = '700 28px Arial, sans-serif';
    ctx.fillStyle = def.color;
    const label = (gang ? `[${gang}] ` : '') + (faction === 'civilian' ? this.name : `${def.emoji} ${this.name}`);
    ctx.fillText(label, 128, 53, 232);
    if (wanted > 0) {
      ctx.font = '700 22px Arial, sans-serif';
      ctx.fillStyle = '#ff3b3b';
      ctx.fillText('★'.repeat(wanted), 128, 14);
    }
    this.texture.needsUpdate = true;
  }

  dispose() {
    this.texture.dispose();
    this.sprite.material.dispose();
  }
}

class RemotePlayer {
  mesh: Group;
  position = new Vector3();
  targetPosition = new Vector3();
  username: string;
  faction: FactionId = 'civilian';
  skin = '';
  gang = '';
  wanted = 0;
  private character: Character | null;
  private tag: NameTag;
  private yaw = 0;
  private speed = 0;

  constructor(username: string, scene: Scene) {
    this.username = username;
    this.tag = new NameTag(username);
    this.character = Character.create(skinFor('civilian', username));
    this.mesh = this.character ? this.buildPerson(this.character) : this.build();
    scene.add(this.mesh);
  }

  private buildPerson(character: Character): Group {
    // The label must not turn with the person, so it is a sibling of the model rather than a child.
    const g = new Group();
    g.add(character.root, this.tag.sprite);
    return g;
  }

  /** Server yaw follows the local player convention; the model faces +Z. */
  setYaw(yaw: number) {
    this.yaw = yaw;
    if (this.character) this.character.root.rotation.y = yaw + Math.PI;
    else this.mesh.rotation.y = yaw;
  }

  setRole(faction: FactionId, wanted: number) {
    const roleChanged = faction !== this.faction;
    this.faction = faction;
    this.wanted = wanted;
    this.tag.draw(faction, wanted, this.gang);
    if (!roleChanged || !this.character) return;

    // New uniform: swap the model, keep the pose of the old one.
    this.refreshModel();
  }

  setGang(gang: string) {
    if (gang === this.gang) return;
    this.gang = gang;
    this.tag.draw(this.faction, this.wanted, gang);
  }

  setLook(skin: string) {
    if (skin === this.skin) return;
    this.skin = skin;
    this.refreshModel();
  }

  private refreshModel() {
    if (!this.character) return;
    const next = Character.create(skinFor(this.faction, this.username, this.skin));
    if (!next) return;
    this.mesh.remove(this.character.root);
    this.character = next;
    this.mesh.add(next.root);
    this.setYaw(this.yaw);
  }

  private build(): Group {
    const g = new Group();
    const bodyMat = new MeshLambertMaterial({ color: 0xaa3322 });
    const body = new Mesh(new BoxGeometry(0.6, 0.9, 0.3), bodyMat);
    body.position.y = 0.6;
    g.add(body);
    const headMat = new MeshLambertMaterial({ color: 0xd4a574 });
    const head = new Mesh(new BoxGeometry(0.42, 0.42, 0.42), headMat);
    head.position.y = 1.2;
    g.add(head);
    const legMat = new MeshLambertMaterial({ color: 0x442222 });
    for (const sx of [-0.17, 0.17]) {
      const leg = new Mesh(new BoxGeometry(0.22, 0.6, 0.22), legMat);
      leg.position.set(sx, 0.1, 0);
      g.add(leg);
    }
    g.add(this.tag.sprite);
    return g;
  }

  update(dt: number) {
    const px = this.position.x;
    const pz = this.position.z;
    this.position.lerp(this.targetPosition, Math.min(1, 10 * dt));

    if (this.character) {
      // Animate from how fast the person is actually moving on screen.
      const inst = dt > 0 ? Math.hypot(this.position.x - px, this.position.z - pz) / dt : 0;
      this.speed += (inst - this.speed) * Math.min(1, 8 * dt);
      this.mesh.position.set(this.position.x, this.position.y - PLAYER_HEIGHT / 2, this.position.z);
      this.character.locomote(this.speed);
      this.character.update(dt);
    } else {
      this.mesh.position.copy(this.position);
    }
  }

  dispose(scene: Scene) {
    scene.remove(this.mesh);
    // Model geometry and materials are shared between instances, so only the box fallback owns its own.
    const ownsMeshes = !this.character;
    this.mesh.traverse((obj) => {
      if (obj instanceof Mesh && ownsMeshes) {
        obj.geometry.dispose();
        (obj.material as MeshLambertMaterial).dispose();
      }
    });
    this.tag.dispose();
  }
}

export class Network {
  private socket: Socket | null = null;
  private url = '';
  private session: { username: string; token: string } | null = null;
  private reauthing = false;
  private lastErrorNotice = 0;
  private remotePlayers = new Map<string, RemotePlayer>();
  private player: Player;
  private scene: Scene;
  private hud: HUD;
  private syncTimer = 0;
  private syncInterval = 1 / NETWORK_SYNC_HZ;
  username = '';
  isAuthed = false;
  onChat: ((msg: ChatMessage) => void) | null = null;
  onSessionLost: (() => void) | null = null;
  onArrested: ((by: string, fine: number) => void) | null = null;
  onGangState: ((gang: string) => void) | null = null;
  onArrestOk: ((target: string, reward: number) => void) | null = null;
  /** Current wanted level, sent along with the position so police can see who to chase. */
  wantedLevel: () => number = () => 0;

  constructor(player: Player, scene: Scene, hud: HUD) {
    this.player = player;
    this.scene = scene;
    this.hud = hud;
  }

  connect(rawUrl: string) {
    const url = this.normalizeUrl(rawUrl);
    if (this.socket && this.url === url) return;
    this.teardownSocket();
    this.url = url;

    const socket = io(url, {
      transports: ['websocket'],
      timeout: 10000,
      reconnection: true,
      reconnectionDelay: 3000,
      reconnectionDelayMax: 10000,
    });
    this.socket = socket;

    socket.on('connect', () => {
      if (this.session && !this.isAuthed && !this.reauthing) void this.reauth();
    });

    socket.on('connect_error', () => {
      const now = performance.now();
      if (now - this.lastErrorNotice > 10000) {
        this.lastErrorNotice = now;
        this.hud.showNotification('Нет связи с сервером, повтор…', 'error');
      }
    });

    socket.on('disconnect', (reason) => {
      const wasAuthed = this.isAuthed;
      this.isAuthed = false;
      this.clearRemotePlayers();
      if (wasAuthed && reason !== 'io client disconnect' && reason !== 'io server disconnect') {
        this.hud.showNotification('Соединение потеряно', 'error');
      }
    });

    socket.on('players_list', (list: RemotePlayerData[]) => {
      this.clearRemotePlayers();
      for (const p of list) this.addRemotePlayer(p);
    });

    socket.on('player_joined', (p: RemotePlayerData) => {
      this.addRemotePlayer(p);
      this.hud.showNotification(`${p.username} вошёл в игру`, 'info');
    });

    socket.on('player_moved', (p: RemotePlayerData) => {
      const rp = this.remotePlayers.get(p.id);
      if (!rp) return;
      rp.targetPosition.set(p.position.x, p.position.y, p.position.z);
      if (p.yaw !== undefined) rp.setYaw(p.yaw);
      if (typeof p.skin === 'string') rp.setLook(p.skin);
      if (typeof p.gang === 'string') rp.setGang(p.gang);
      if (isFaction(p.faction)) rp.setRole(p.faction, p.wanted ?? 0);
    });

    socket.on('player_gang', (p: { id: string; gang: string }) => {
      this.remotePlayers.get(p.id)?.setGang(typeof p.gang === 'string' ? p.gang : '');
    });

    socket.on('gang_state', (p: { gang: string }) => this.onGangState?.(typeof p.gang === 'string' ? p.gang : ''));

    socket.on('player_skin', (p: { id: string; skin: string }) => {
      this.remotePlayers.get(p.id)?.setLook(typeof p.skin === 'string' ? p.skin : '');
    });

    socket.on('player_faction', (p: { id: string; faction: FactionId }) => {
      const rp = this.remotePlayers.get(p.id);
      if (rp && isFaction(p.faction)) rp.setRole(p.faction, 0);
    });

    socket.on('arrested', (p: { by: string; fine: number }) => this.onArrested?.(p.by, p.fine));
    socket.on('arrest_ok', (p: { target: string; reward: number }) => this.onArrestOk?.(p.target, p.reward));

    socket.on('player_left', (p: { id: string }) => {
      const rp = this.remotePlayers.get(p.id);
      if (!rp) return;
      rp.dispose(this.scene);
      this.remotePlayers.delete(p.id);
      this.hud.showNotification(`${rp.username} вышел из игры`, 'info');
    });

    socket.on('chat_message', (msg: ChatMessage) => this.onChat?.(msg));

    socket.on('kicked', (data: { message?: string }) => {
      this.session = null;
      this.hud.showNotification(data?.message ?? 'Сессия завершена', 'error', 6000);
      this.onSessionLost?.();
    });

    socket.on('error_message', (err: { message?: string }) => {
      this.hud.showNotification(err?.message ?? 'Ошибка сервера', 'error');
    });
  }

  async authenticate(req: AuthRequest): Promise<AuthResult> {
    const socket = this.socket;
    if (!socket) return { ok: false, code: 'no_socket', message: 'Нет подключения к серверу' };

    if (!socket.connected && !(await this.waitConnected(socket, AUTH_TIMEOUT_MS))) {
      return { ok: false, code: 'timeout', message: 'Не удалось подключиться к серверу' };
    }

    const res = await new Promise<AuthResult>((resolve) => {
      const timer = setTimeout(
        () => resolve({ ok: false, code: 'timeout', message: 'Сервер не отвечает' }),
        AUTH_TIMEOUT_MS,
      );
      socket.emit('auth', req, (r: AuthResult) => {
        clearTimeout(timer);
        resolve(r);
      });
    });

    if (res.ok) {
      this.isAuthed = true;
      this.username = res.profile.username;
      const token = res.token ?? (req.mode === 'token' ? req.token : '');
      this.session = { username: res.profile.username, token };
    } else if (res.code === 'timeout') {
      // The server may still finish this login late and then refuse a retry on the same socket.
      this.teardownSocket();
    }
    return res;
  }

  getSessionToken(): string | null {
    return this.session?.token ?? null;
  }

  logout() {
    this.session = null;
    this.teardownSocket();
    this.username = '';
  }

  sendChat(text: string, channel: ChatChannel) {
    if (!this.socket || !this.isAuthed) return;
    this.socket.emit('chat', { channel, text });
  }

  async setFaction(faction: FactionId): Promise<FactionResult> {
    const socket = this.socket;
    if (!socket || !this.isAuthed) return { ok: false, code: 'offline', message: 'Нет связи с сервером' };
    return new Promise<FactionResult>((resolve) => {
      const timer = setTimeout(() => resolve({ ok: false, code: 'timeout', message: 'Сервер не отвечает' }), 8000);
      socket.emit('set_faction', { faction }, (r: FactionResult) => {
        clearTimeout(timer);
        resolve(r);
      });
    });
  }

  sendArrest(targetId: string) {
    if (this.socket && this.isAuthed) this.socket.emit('arrest', { targetId });
  }

  /** Other players with their role and wanted level, for the minimap and arrest prompts. */
  getRemotePlayers(): RemoteInfo[] {
    return Array.from(this.remotePlayers, ([id, rp]) => ({
      id, username: rp.username, position: rp.position, faction: rp.faction, wanted: rp.wanted,
    }));
  }

  saveState(state: SaveState) {
    if (!this.socket || !this.isAuthed) return;
    this.socket.emit('save_state', state);
  }

  update(dt: number) {
    for (const [, rp] of this.remotePlayers) rp.update(dt);

    if (!this.socket || !this.isAuthed) return;
    this.syncTimer -= dt;
    if (this.syncTimer > 0) return;
    this.syncTimer = this.syncInterval;

    const p = this.player.position;
    this.socket.emit('player_move', {
      position: { x: p.x, y: p.y, z: p.z },
      yaw: this.player.yaw,
      wanted: this.wantedLevel(),
    });
  }

  getPlayerCount(): number {
    return this.remotePlayers.size + (this.isAuthed ? 1 : 0);
  }

  private async reauth() {
    const session = this.session;
    if (!session) return;
    this.reauthing = true;
    const res = await this.authenticate({ mode: 'token', username: session.username, token: session.token });
    this.reauthing = false;

    if (res.ok) {
      this.hud.showNotification('Соединение восстановлено', 'success');
      return;
    }
    if (TERMINAL_AUTH_CODES.has(res.code)) {
      this.session = null;
      this.hud.showNotification(res.message, 'error', 5000);
      this.onSessionLost?.();
      return;
    }
    setTimeout(() => {
      if (!this.session || this.isAuthed) return;
      if (!this.socket) this.connect(this.url);
      else if (this.socket.connected && !this.reauthing) void this.reauth();
    }, 3000);
  }

  private waitConnected(socket: Socket, ms: number): Promise<boolean> {
    return new Promise((resolve) => {
      const timer = setTimeout(() => {
        socket.off('connect', onConnect);
        resolve(false);
      }, ms);
      const onConnect = () => {
        clearTimeout(timer);
        resolve(true);
      };
      socket.once('connect', onConnect);
    });
  }

  private teardownSocket() {
    if (this.socket) {
      this.socket.removeAllListeners();
      this.socket.disconnect();
      this.socket = null;
    }
    this.isAuthed = false;
    this.reauthing = false;
    this.clearRemotePlayers();
  }

  /** Tells the server a job was finished (for the rankings; the payout itself is local). */
  reportJob(type: string, reward: number) {
    if (!this.socket || !this.isAuthed) return;
    this.socket.emit('job_done', { type, reward });
  }

  async getLeaderboard(): Promise<BoardResult> {
    const socket = this.socket;
    if (!socket || !this.isAuthed) return { ok: false, code: 'offline', message: 'Нет связи с сервером' };
    return new Promise<BoardResult>((resolve) => {
      const timer = setTimeout(() => resolve({ ok: false, code: 'timeout', message: 'Сервер не отвечает' }), 8000);
      socket.emit('leaderboard', {}, (r: BoardResult) => {
        clearTimeout(timer);
        resolve(r);
      });
    });
  }

  async setSkin(skin: string): Promise<SkinResult> {
    const socket = this.socket;
    if (!socket || !this.isAuthed) return { ok: false, code: 'offline', message: 'Нет связи с сервером' };
    return new Promise<SkinResult>((resolve) => {
      const timer = setTimeout(() => resolve({ ok: false, code: 'timeout', message: 'Сервер не отвечает' }), 8000);
      socket.emit('set_skin', { skin }, (r: SkinResult) => {
        clearTimeout(timer);
        resolve(r);
      });
    });
  }

  private clearRemotePlayers() {
    for (const [, rp] of this.remotePlayers) rp.dispose(this.scene);
    this.remotePlayers.clear();
  }

  private addRemotePlayer(data: RemotePlayerData) {
    if (this.remotePlayers.has(data.id)) return;
    const rp = new RemotePlayer(data.username, this.scene);
    if (typeof data.skin === 'string') rp.setLook(data.skin);
    if (typeof data.gang === 'string') rp.setGang(data.gang);
    if (isFaction(data.faction)) rp.setRole(data.faction, data.wanted ?? 0);
    rp.targetPosition.set(data.position.x, data.position.y, data.position.z);
    rp.position.copy(rp.targetPosition);
    rp.mesh.position.copy(rp.position);
    this.remotePlayers.set(data.id, rp);
  }

  private normalizeUrl(url: string): string {
    // A production build is served by the game server itself, so its own origin is the default.
    const fallback = import.meta.env.PROD ? location.origin : SERVER_DEFAULT;
    const t = url.trim() || fallback;
    return /^https?:\/\//i.test(t) ? t.replace(/\/+$/, '') : `http://${t}`.replace(/\/+$/, '');
  }
}
