import { CylinderGeometry, Mesh, MeshLambertMaterial, Scene } from 'three';
import type { Player } from '../entities/Player';
import type { Economy } from './Economy';
import type { Wanted } from './Wanted';
import type { HUD } from '../ui/HUD';
import type { Input } from '../input/Input';
import {
  BLOCK_SIZE,
  JOB_DROPOFF_DIST,
  JOB_PICKUP_DIST,
  ROBBERY_DURATION,
  ROAD_WIDTH,
  WORLD_SIZE,
} from '../constants';

export type JobType = 'taxi' | 'courier' | 'robbery' | 'trucker' | 'mechanic' | 'race';
type JobPhase = 'going_pickup' | 'robbing' | 'going_dropoff' | 'repairing' | 'racing';

interface Pt { x: number; z: number }

interface ActiveJob {
  type: JobType;
  phase: JobPhase;
  pickup: Pt;
  dropoff: Pt;
  reward: number;
  robberyTimer: number;
  pickupMarker: Mesh;
  dropoffMarker: Mesh;
  /** Mechanic stops / race checkpoints; `step` is the one currently being worked on. */
  route: Pt[];
  step: number;
  /** Progress on the current mechanic stop (s). */
  workTimer: number;
  /** Race time left (s). */
  timeLeft: number;
}

const CELL = BLOCK_SIZE + ROAD_WIDTH;
const GRID = Math.floor(WORLD_SIZE / CELL);
const HALF = WORLD_SIZE / 2;

const MARKER_COLOR: Record<JobType, number> = {
  taxi: 0xffcc00,
  courier: 0x44aaff,
  robbery: 0xff3333,
  trucker: 0xb07a3a,
  mechanic: 0xff8a00,
  race: 0xcc44ff,
};
const MINIMAP_COLOR: Record<JobType, string> = {
  taxi: '#ffcc00',
  courier: '#44aaff',
  robbery: '#ff3333',
  trucker: '#b07a3a',
  mechanic: '#ff8a00',
  race: '#cc44ff',
};
const JOB_NAME: Record<JobType, string> = {
  taxi: 'Таксист',
  courier: 'Курьер',
  robbery: 'Ограбление',
  trucker: 'Дальнобойщик',
  mechanic: 'Механик',
  race: 'Гонка',
};

const REPAIR_STOPS = 3;
const REPAIR_TIME = 3; // seconds of holding E per stop
const RACE_CHECKPOINTS = 6;
const RACE_RADIUS = 12;
const RACE_AVG_SPEED = 16; // m/s, used to size the time limit
const TRUCK_MIN_DIST = 400;

function seededRand(seed: number): number {
  return Math.abs(Math.sin(seed * 9301 + 49297) * 233280) % 1;
}

/** Centre of the road crossing at grid index (ix, iz). */
function crossing(ix: number, iz: number): Pt {
  return { x: -HALF + ix * CELL, z: -HALF + iz * CELL };
}

function clampIdx(i: number): number {
  return Math.max(0, Math.min(GRID, i));
}

function roadPos(seed: number): Pt {
  return crossing(Math.floor(seededRand(seed) * GRID), Math.floor(seededRand(seed + 1) * GRID));
}

function pdist(a: Pt, b: Pt): number {
  return Math.sqrt((a.x - b.x) ** 2 + (a.z - b.z) ** 2);
}

/** A crossing within `reach` cells of a point, away from that point and from `avoid`. */
function nearCrossing(around: Pt, reach: number, seed: number, avoid: Pt[]): Pt {
  const cx = clampIdx(Math.round((around.x + HALF) / CELL));
  const cz = clampIdx(Math.round((around.z + HALF) / CELL));
  for (let k = 0; k < 20; k++) {
    const dx = Math.floor(seededRand(seed + k * 2) * (reach * 2 + 1)) - reach;
    const dz = Math.floor(seededRand(seed + k * 2 + 1) * (reach * 2 + 1)) - reach;
    const p = crossing(clampIdx(cx + dx), clampIdx(cz + dz));
    if (pdist(around, p) < CELL) continue;
    if (avoid.some((a) => pdist(a, p) < CELL)) continue;
    return p;
  }
  return crossing(clampIdx(cx + 1), cz);
}

function makeMarker(color: number): Mesh {
  const geo = new CylinderGeometry(0.6, 0.6, 5, 8);
  const mat = new MeshLambertMaterial({ color, transparent: true, opacity: 0.85 });
  const m = new Mesh(geo, mat);
  m.castShadow = false;
  return m;
}

function fmtTime(s: number): string {
  const t = Math.max(0, Math.ceil(s));
  return `${Math.floor(t / 60)}:${String(t % 60).padStart(2, '0')}`;
}

export class Jobs {
  private scene: Scene;
  private active: ActiveJob | null = null;
  private seed = Date.now();
  /** Pay multiplier for the player's current role (e.g. taxi drivers earn more on taxi jobs). */
  rewardBonus: (type: JobType) => number = () => 1;
  /** Fired when a job is finished successfully (after the money was paid). */
  onComplete: ((type: JobType, reward: number) => void) | null = null;

  constructor(scene: Scene) {
    this.scene = scene;
  }

  get current(): JobType | null {
    return this.active ? this.active.type : null;
  }

  start(type: JobType, hud: HUD, player?: Player) {
    if (type === 'race' && !(player && player.isInVehicle)) {
      hud.showNotification('🏁 Для гонки нужна машина — сядьте за руль', 'error');
      return;
    }
    if (this.active) this.cancel();

    const here: Pt = player ? { x: player.position.x, z: player.position.z } : { x: 0, z: 0 };
    let pickup: Pt;
    let dropoff: Pt = { x: 0, z: 0 };
    const route: Pt[] = [];
    let reward = 0;
    let timeLeft = 0;

    if (type === 'mechanic' || type === 'race') {
      const count = type === 'race' ? RACE_CHECKPOINTS : REPAIR_STOPS;
      const reach = type === 'race' ? 4 : 3;
      let from = here;
      for (let i = 0; i < count; i++) {
        const p = nearCrossing(from, reach, this.seed + i * 40, route);
        route.push(p);
        from = p;
      }
      pickup = route[0];
      if (type === 'mechanic') {
        reward = this.roundReward(900 + seededRand(this.seed + 7) * 900, type);
      } else {
        let len = pdist(here, route[0]);
        for (let i = 1; i < route.length; i++) len += pdist(route[i - 1], route[i]);
        timeLeft = len / RACE_AVG_SPEED + 12;
      }
    } else {
      // Pickup and dropoff on road crossings, far enough apart
      const minDist = type === 'trucker' ? TRUCK_MIN_DIST : 150;
      let attempts = 0;
      do {
        pickup  = roadPos(this.seed + attempts * 2);
        dropoff = roadPos(this.seed + attempts * 2 + 1);
        attempts++;
      } while (pdist(pickup, dropoff) < minDist && attempts < 60);
      if (type === 'trucker') {
        reward = this.roundReward(pdist(pickup, dropoff) * 4, type);
      } else {
        const rewards: Record<'taxi' | 'courier' | 'robbery', [number, number]> = {
          taxi:    [500,  1500],
          courier: [300,  800],
          robbery: [2000, 5000],
        };
        const [min, max] = rewards[type as 'taxi' | 'courier' | 'robbery'];
        reward = this.roundReward(min + seededRand(this.seed + 3) * (max - min), type);
      }
    }
    this.seed += 100;

    const pickupMarker = makeMarker(MARKER_COLOR[type]);
    pickupMarker.position.set(pickup.x, 2.5, pickup.z);
    this.scene.add(pickupMarker);

    const dropoffMarker = makeMarker(0x33cc66);
    dropoffMarker.position.set(dropoff.x, 2.5, dropoff.z);
    dropoffMarker.visible = false;
    this.scene.add(dropoffMarker);

    const phase: JobPhase = type === 'mechanic' ? 'repairing' : type === 'race' ? 'racing' : 'going_pickup';
    this.active = {
      type, phase, pickup, dropoff, reward, robberyTimer: 0, pickupMarker, dropoffMarker,
      route, step: 0, workTimer: 0, timeLeft,
    };

    const objectives: Record<JobType, string> = {
      taxi:     '🚕 Таксист: подберите пассажира',
      courier:  '📦 Курьер: заберите посылку',
      robbery:  '🔫 Ограбление: идите к магазину',
      trucker:  '🚚 Дальнобойщик: на машине к грузу',
      mechanic: `🔧 Механик: сломанная машина 1/${REPAIR_STOPS}`,
      race:     `🏁 Гонка: КП 1/${RACE_CHECKPOINTS} · ⏱ ${fmtTime(timeLeft)}`,
    };
    hud.setJobObjective(objectives[type]);
    if (type === 'race') hud.showNotification('🏁 Старт! Проезжайте через маркеры', 'info', 2500);
  }

  private roundReward(base: number, type: JobType): number {
    return Math.round((base * this.rewardBonus(type)) / 50) * 50;
  }

  cancel() {
    if (!this.active) return;
    this.scene.remove(this.active.pickupMarker);
    this.scene.remove(this.active.dropoffMarker);
    this.active = null;
  }

  private finish(job: ActiveJob, economy: Economy, hud: HUD, reward = job.reward) {
    economy.add(reward, `${JOB_NAME[job.type]} +₽${reward.toLocaleString('ru-RU')}`);
    hud.setJobObjective('');
    hud.setJobProgress(-1);
    this.cancel();
    if (this.onComplete) this.onComplete(job.type, reward);
  }

  update(dt: number, player: Player, economy: Economy, wanted: Wanted, hud: HUD, input: Input) {
    const job = this.active;
    if (!job) return;

    // Animate markers (bob up/down)
    const t = performance.now() / 1000;
    if (job.pickupMarker.visible)  job.pickupMarker.position.y  = 2.5 + Math.sin(t * 2) * 0.4;
    if (job.dropoffMarker.visible) job.dropoffMarker.position.y = 2.5 + Math.sin(t * 2 + 1) * 0.4;

    const pp: Pt = { x: player.position.x, z: player.position.z };

    if (job.phase === 'going_pickup') {
      if (pdist(pp, job.pickup) < JOB_PICKUP_DIST) {
        if ((job.type === 'taxi' || job.type === 'trucker') && !player.isInVehicle) {
          hud.setJobObjective(job.type === 'taxi' ? '🚕 Войдите в машину рядом' : '🚚 Для груза нужна машина');
          return;
        }
        job.pickupMarker.visible = false;
        if (job.type === 'robbery') {
          job.phase = 'robbing';
          hud.setJobObjective('🔫 Держите E — идёт ограбление…');
        } else {
          job.phase = 'going_dropoff';
          job.dropoffMarker.visible = true;
          const labels: Partial<Record<JobType, string>> = {
            taxi:    '🚕 Везите пассажира к цели',
            courier: '📦 Доставьте посылку',
            trucker: '🚚 Груз загружен — везите на склад',
          };
          hud.setJobObjective(labels[job.type] ?? '');
        }
      }

    } else if (job.phase === 'robbing') {
      const atStore = pdist(pp, job.pickup) < JOB_PICKUP_DIST;
      if (atStore && input.isHeld('action')) {
        job.robberyTimer += dt;
        hud.setJobProgress(job.robberyTimer / ROBBERY_DURATION);
        if (job.robberyTimer >= ROBBERY_DURATION) {
          economy.add(job.reward, `Ограбление +₽${job.reward.toLocaleString('ru-RU')}`);
          wanted.addStar();
          wanted.addStar();
          hud.setJobObjective('🚨 Скрывайтесь от полиции!');
          hud.setJobProgress(-1);
          const { type, reward } = job;
          this.cancel();
          if (this.onComplete) this.onComplete(type, reward);
          setTimeout(() => hud.setJobObjective(''), 4000);
        }
      } else {
        // Decay progress when not holding
        job.robberyTimer = Math.max(0, job.robberyTimer - dt * 1.5);
        hud.setJobProgress(job.robberyTimer / ROBBERY_DURATION);
      }

    } else if (job.phase === 'going_dropoff') {
      if (pdist(pp, job.dropoff) < JOB_DROPOFF_DIST) {
        if (job.type === 'trucker' && !player.isInVehicle) {
          hud.setJobObjective('🚚 Груз в машине — подъезжайте к складу');
          return;
        }
        this.finish(job, economy, hud);
      }

    } else if (job.phase === 'repairing') {
      const target = job.route[job.step];
      const near = pdist(pp, target) < JOB_PICKUP_DIST && !player.isInVehicle;
      if (near && input.isHeld('action')) {
        job.workTimer += dt;
        if (job.workTimer >= REPAIR_TIME) {
          job.step++;
          job.workTimer = 0;
          hud.setJobProgress(-1);
          if (job.step >= job.route.length) {
            this.finish(job, economy, hud);
            return;
          }
          const next = job.route[job.step];
          job.pickupMarker.position.set(next.x, 2.5, next.z);
          hud.setJobObjective(`🔧 Починено! Следующая машина ${job.step + 1}/${REPAIR_STOPS}`);
        } else {
          hud.setJobProgress(job.workTimer / REPAIR_TIME);
        }
      } else {
        if (job.workTimer > 0) {
          job.workTimer = Math.max(0, job.workTimer - dt * 1.5);
          hud.setJobProgress(job.workTimer / REPAIR_TIME);
        }
        if (near) hud.setJobObjective(`🔧 Держите E — ремонт ${job.step + 1}/${REPAIR_STOPS}`);
      }

    } else if (job.phase === 'racing') {
      job.timeLeft -= dt;
      if (job.timeLeft <= 0) {
        hud.setJobObjective('');
        hud.showNotification('🏁 Время вышло — гонка проиграна', 'error');
        this.cancel();
        return;
      }
      if (pdist(pp, job.route[job.step]) < RACE_RADIUS) {
        job.step++;
        if (job.step >= job.route.length) {
          const reward = Math.min(4000, Math.round(((1000 + job.timeLeft * 50) * this.rewardBonus('race')) / 50) * 50);
          this.finish(job, economy, hud, reward);
          return;
        }
        const next = job.route[job.step];
        job.pickupMarker.position.set(next.x, 2.5, next.z);
      }
      hud.setJobObjective(`🏁 КП ${job.step + 1}/${RACE_CHECKPOINTS} · ⏱ ${fmtTime(job.timeLeft)}`);
    }
  }

  getMarkers(): Array<{ x: number; z: number; color: string }> {
    if (!this.active) return [];
    const job = this.active;
    const result: Array<{ x: number; z: number; color: string }> = [];
    if (job.phase === 'repairing' || job.phase === 'racing') {
      const p = job.route[job.step];
      if (p) result.push({ x: p.x, z: p.z, color: MINIMAP_COLOR[job.type] });
      return result;
    }
    if (job.pickupMarker.visible)  result.push({ x: job.pickup.x,  z: job.pickup.z,  color: MINIMAP_COLOR[job.type] });
    if (job.dropoffMarker.visible) result.push({ x: job.dropoff.x, z: job.dropoff.z, color: '#33cc66' });
    return result;
  }
}
