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
import { Character, characterModelFor } from '../entities/Character';
import type { Player } from '../entities/Player';
import type { HUD } from '../ui/HUD';
import type { AuthRequest, AuthResult, ChatChannel, ChatMessage, SaveState } from '../protocol';
import { NETWORK_SYNC_HZ, PLAYER_HEIGHT, SERVER_DEFAULT } from '../constants';

interface RemotePlayerData {
  id: string;
  username: string;
  position: { x: number; y: number; z: number };
  yaw?: number;
}

const AUTH_TIMEOUT_MS = 15000;
const TERMINAL_AUTH_CODES = new Set(['invalid_token', 'invalid_username']);

function makeNameLabel(name: string): Sprite {
  const canvas = document.createElement('canvas');
  canvas.width = 256;
  canvas.height = 64;
  const ctx = canvas.getContext('2d')!;
  ctx.fillStyle = 'rgba(0,0,0,0.55)';
  ctx.fillRect(4, 8, 248, 48);
  ctx.fillStyle = '#fff';
  ctx.font = '700 28px Arial, sans-serif';
  ctx.textAlign = 'center';
  ctx.textBaseline = 'middle';
  ctx.fillText(name, 128, 33, 232);
  const sprite = new Sprite(new SpriteMaterial({ map: new CanvasTexture(canvas), transparent: true }));
  sprite.scale.set(3, 0.75, 1);
  sprite.position.y = 2.2;
  return sprite;
}

class RemotePlayer {
  mesh: Group;
  position = new Vector3();
  targetPosition = new Vector3();
  username: string;
  private character: Character | null;
  private label: Sprite | null = null;
  private speed = 0;

  constructor(username: string, scene: Scene) {
    this.username = username;
    this.character = Character.create(characterModelFor(username));
    this.mesh = this.character ? this.buildPerson(this.character) : this.build();
    scene.add(this.mesh);
  }

  private buildPerson(character: Character): Group {
    this.label = makeNameLabel(this.username);
    this.label.position.y = 2.3;
    // The label must not turn with the person, so it hangs off a separate pivot at the same spot.
    const g = new Group();
    g.add(character.root, this.label);
    return g;
  }

  /** Server yaw follows the local player convention; the model faces +Z. */
  setYaw(yaw: number) {
    if (this.character) this.character.root.rotation.y = yaw + Math.PI;
    else this.mesh.rotation.y = yaw;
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
    g.add(makeNameLabel(this.username));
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
      } else if (obj instanceof Sprite) {
        obj.material.map?.dispose();
        obj.material.dispose();
      }
    });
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
    });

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

  private clearRemotePlayers() {
    for (const [, rp] of this.remotePlayers) rp.dispose(this.scene);
    this.remotePlayers.clear();
  }

  private addRemotePlayer(data: RemotePlayerData) {
    if (this.remotePlayers.has(data.id)) return;
    const rp = new RemotePlayer(data.username, this.scene);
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
