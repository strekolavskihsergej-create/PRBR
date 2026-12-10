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

export type JobType = 'taxi' | 'courier' | 'robbery';
type JobPhase = 'going_pickup' | 'robbing' | 'going_dropoff';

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
}

function seededRand(seed: number): number {
  return Math.abs(Math.sin(seed * 9301 + 49297) * 233280) % 1;
}

function roadPos(seed: number): Pt {
  const stride = BLOCK_SIZE + ROAD_WIDTH;
  const count = Math.floor(WORLD_SIZE / stride);
  const ix = Math.floor(seededRand(seed) * count);
  const iz = Math.floor(seededRand(seed + 1) * count);
  const half = WORLD_SIZE / 2;
  return {
    x: -half + ROAD_WIDTH / 2 + ix * stride,
    z: -half + ROAD_WIDTH / 2 + iz * stride,
  };
}

function pdist(a: Pt, b: Pt): number {
  return Math.sqrt((a.x - b.x) ** 2 + (a.z - b.z) ** 2);
}

function makeMarker(color: number): Mesh {
  const geo = new CylinderGeometry(0.6, 0.6, 5, 8);
  const mat = new MeshLambertMaterial({ color, transparent: true, opacity: 0.85 });
  const m = new Mesh(geo, mat);
  m.castShadow = false;
  return m;
}

export class Jobs {
  private scene: Scene;
  private active: ActiveJob | null = null;
  private seed = Date.now();
  /** Pay multiplier for the player's current role (e.g. taxi drivers earn more on taxi jobs). */
  rewardBonus: (type: JobType) => number = () => 1;

  constructor(scene: Scene) {
    this.scene = scene;
  }

  start(type: JobType, hud: HUD) {
    if (this.active) this.cancel();

    // Generate pickup and dropoff on road intersections, min 150m apart
    let pickup: Pt, dropoff: Pt;
    let attempts = 0;
    do {
      pickup  = roadPos(this.seed + attempts * 2);
      dropoff = roadPos(this.seed + attempts * 2 + 1);
      attempts++;
    } while (pdist(pickup, dropoff) < 150 && attempts < 30);
    this.seed += 100;

    const rewards: Record<JobType, [number, number]> = {
      taxi:    [500,  1500],
      courier: [300,  800],
      robbery: [2000, 5000],
    };
    const [min, max] = rewards[type];
    const reward = Math.round(((min + seededRand(this.seed) * (max - min)) * this.rewardBonus(type)) / 50) * 50;

    const pickupColors: Record<JobType, number> = {
      taxi:    0xffcc00,
      courier: 0x44aaff,
      robbery: 0xff3333,
    };
    const pickupMarker = makeMarker(pickupColors[type]);
    pickupMarker.position.set(pickup.x, 2.5, pickup.z);
    this.scene.add(pickupMarker);

    const dropoffMarker = makeMarker(0x33cc66);
    dropoffMarker.position.set(dropoff.x, 2.5, dropoff.z);
    dropoffMarker.visible = false;
    this.scene.add(dropoffMarker);

    this.active = { type, phase: 'going_pickup', pickup, dropoff, reward, robberyTimer: 0, pickupMarker, dropoffMarker };

    const objectives: Record<JobType, string> = {
      taxi:    '🚕 Таксист: подберите пассажира',
      courier: '📦 Курьер: заберите посылку',
      robbery: '🔫 Ограбление: идите к магазину',
    };
    hud.setJobObjective(objectives[type]);
  }

  cancel() {
    if (!this.active) return;
    this.scene.remove(this.active.pickupMarker);
    this.scene.remove(this.active.dropoffMarker);
    this.active = null;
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
        if (job.type === 'taxi' && !player.isInVehicle) {
          hud.setJobObjective('🚕 Войдите в машину рядом');
          return;
        }
        job.pickupMarker.visible = false;
        if (job.type === 'robbery') {
          job.phase = 'robbing';
          hud.setJobObjective('🔫 Держите E — идёт ограбление…');
        } else {
          job.phase = 'going_dropoff';
          job.dropoffMarker.visible = true;
          const labels: Record<JobType, string> = {
            taxi:    '🚕 Везите пассажира к цели',
            courier: '📦 Доставьте посылку',
            robbery: '',
          };
          hud.setJobObjective(labels[job.type]);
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
          this.cancel();
          setTimeout(() => hud.setJobObjective(''), 4000);
        }
      } else {
        // Decay progress when not holding
        job.robberyTimer = Math.max(0, job.robberyTimer - dt * 1.5);
        hud.setJobProgress(job.robberyTimer / ROBBERY_DURATION);
      }

    } else if (job.phase === 'going_dropoff') {
      if (pdist(pp, job.dropoff) < JOB_DROPOFF_DIST) {
        const name = job.type === 'taxi' ? 'Таксист' : 'Курьер';
        economy.add(job.reward, `${name} +₽${job.reward.toLocaleString('ru-RU')}`);
        hud.setJobObjective('');
        this.cancel();
      }
    }
  }

  getMarkers(): Array<{ x: number; z: number; color: string }> {
    if (!this.active) return [];
    const job = this.active;
    const result: Array<{ x: number; z: number; color: string }> = [];
    const pickupColor: Record<JobType, string> = { taxi: '#ffcc00', courier: '#44aaff', robbery: '#ff3333' };
    if (job.pickupMarker.visible)  result.push({ x: job.pickup.x,  z: job.pickup.z,  color: pickupColor[job.type] });
    if (job.dropoffMarker.visible) result.push({ x: job.dropoff.x, z: job.dropoff.z, color: '#33cc66' });
    return result;
  }
}
