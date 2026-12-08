import { io, type Socket } from 'socket.io-client';
import { Group, Mesh, BoxGeometry, MeshLambertMaterial, Vector3, Scene } from 'three';
import type { Player } from '../entities/Player';
import type { HUD } from '../ui/HUD';
import { SERVER_DEFAULT, NETWORK_SYNC_HZ } from '../constants';

interface RemotePlayerData {
  id: string;
  username: string;
  position: { x: number; y: number; z: number };
  yaw?: number;
}

interface PlayerPayload extends RemotePlayerData {
  money: number;
  inventory: unknown[];
}

class RemotePlayer {
  mesh: Group;
  position = new Vector3();
  targetPosition = new Vector3();
  username: string;

  constructor(username: string, scene: Scene) {
    this.username = username;
    this.mesh = this.build();
    scene.add(this.mesh);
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
    return g;
  }

  update(dt: number) {
    this.position.lerp(this.targetPosition, Math.min(1, 10 * dt));
    this.mesh.position.copy(this.position);
  }

  dispose(scene: Scene) {
    scene.remove(this.mesh);
  }
}

export class Network {
  private socket: Socket | null = null;
  private player: Player;
  private scene: Scene;
  private hud: HUD;
  private remotePlayers = new Map<string, RemotePlayer>();
  private syncTimer = 0;
  private syncInterval = 1 / NETWORK_SYNC_HZ;
  username = '';
  isConnected = false;

  constructor(player: Player, scene: Scene, hud: HUD) {
    this.player = player;
    this.scene = scene;
    this.hud = hud;
  }

  connect(rawUrl: string, username: string) {
    this.username = username;
    const url = this.normalizeUrl(rawUrl);
    this.hud.showNotification(`Подключение к ${url}…`, 'info');

    this.socket = io(url, {
      transports: ['websocket'],
      timeout: 10000,
      reconnection: true,
      reconnectionAttempts: 10,
      reconnectionDelay: 3000,
    });

    this.socket.on('connect', () => {
      this.isConnected = true;
      this.socket!.emit('join', username);
      this.hud.showNotification('Подключено к серверу', 'success');
    });

    this.socket.on('connect_error', () => {
      this.hud.showNotification('Ошибка подключения, повтор…', 'error');
    });

    this.socket.on('disconnect', () => {
      this.isConnected = false;
      this.hud.showNotification('Соединение потеряно', 'error');
    });

    this.socket.on('player_data', (data: PlayerPayload) => {
      this.hud.showNotification(`Добро пожаловать, ${data.username}!`, 'success');
    });

    this.socket.on('players_list', (list: RemotePlayerData[]) => {
      for (const p of list) {
        if (!this.remotePlayers.has(p.id)) {
          this.addRemotePlayer(p);
        }
      }
    });

    this.socket.on('player_joined', (p: RemotePlayerData) => {
      this.addRemotePlayer(p);
      this.hud.showNotification(`${p.username} вошёл в игру`, 'info');
    });

    this.socket.on('player_moved', (p: RemotePlayerData) => {
      const rp = this.remotePlayers.get(p.id);
      if (rp) {
        rp.targetPosition.set(p.position.x, p.position.y, p.position.z);
        if (p.yaw !== undefined) {
          rp.mesh.rotation.y = p.yaw;
        }
      }
    });

    this.socket.on('player_left', (p: { id: string; username?: string }) => {
      const rp = this.remotePlayers.get(p.id);
      if (rp) {
        rp.dispose(this.scene);
        this.remotePlayers.delete(p.id);
        this.hud.showNotification(`${rp.username} вышел из игры`, 'info');
      }
    });

    this.socket.on('error_message', (err: { message: string }) => {
      this.hud.showNotification(err.message ?? 'Ошибка сервера', 'error');
    });
  }

  disconnect() {
    this.socket?.disconnect();
    this.socket = null;
    this.isConnected = false;
    for (const [, rp] of this.remotePlayers) {
      rp.dispose(this.scene);
    }
    this.remotePlayers.clear();
  }

  update(dt: number) {
    // Update remote player interpolation
    for (const [, rp] of this.remotePlayers) {
      rp.update(dt);
    }

    // Sync local player position
    if (!this.socket || !this.isConnected) return;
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
    return this.remotePlayers.size + (this.isConnected ? 1 : 0);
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
    const t = url.trim() || SERVER_DEFAULT;
    return /^https?:\/\//i.test(t) ? t.replace(/\/+$/, '') : `http://${t}`.replace(/\/+$/, '');
  }
}
