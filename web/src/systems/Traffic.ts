import { Scene } from 'three';
import { Physics } from '../physics/Physics';
import { spawnVehicle, Vehicle } from '../entities/Vehicle';
import { BLOCK_SIZE, ROAD_WIDTH, WORLD_SIZE } from '../constants';

const TRAFFIC_COUNT = 20;
const TRAFFIC_SPEED = 8;

interface TrafficAgent {
  vehicle: Vehicle;
  targetX: number;
  targetZ: number;
  speed: number;
}

function getRandomRoadPos(seed: number): [number, number] {
  const cell = BLOCK_SIZE + ROAD_WIDTH;
  const count = Math.floor(WORLD_SIZE / cell);
  const half = WORLD_SIZE / 2;
  const r = Math.abs(Math.sin(seed) * 43758.5453) % 1;
  const c = Math.abs(Math.sin(seed + 1) * 12345.6789) % 1;
  const isHoriz = Math.abs(Math.sin(seed + 2)) > 0.5;
  if (isHoriz) {
    const row = Math.floor(r * (count + 1));
    const x = -half + c * WORLD_SIZE;
    const z = -half + row * cell;
    return [x, z];
  } else {
    const col = Math.floor(c * (count + 1));
    const x = -half + col * cell;
    const z = -half + r * WORLD_SIZE;
    return [x, z];
  }
}

export class Traffic {
  private agents: TrafficAgent[] = [];
  private scene: Scene;
  private physics: Physics;

  constructor(scene: Scene, physics: Physics) {
    this.scene = scene;
    this.physics = physics;
    this.spawn();
  }

  private spawn() {
    for (let i = 0; i < TRAFFIC_COUNT; i++) {
      const [x, z] = getRandomRoadPos(i * 97 + 1);
      const yaw = Math.abs(Math.sin(i * 1.3)) > 0.5 ? 0 : Math.PI / 2;
      const v = spawnVehicle(`traffic_${i}`, this.scene, this.physics, x, z, i * 37, yaw);
      const [tx, tz] = getRandomRoadPos(i * 97 + 50);
      this.agents.push({ vehicle: v, targetX: tx, targetZ: tz, speed: TRAFFIC_SPEED * (0.7 + (i % 5) * 0.1) });
    }
  }

  update(dt: number) {
    for (const agent of this.agents) {
      const v = agent.vehicle;
      const pos = v.position;
      const dx = agent.targetX - pos.x;
      const dz = agent.targetZ - pos.z;
      const dist = Math.hypot(dx, dz);

      if (dist < 5) {
        // Pick new target
        const seed = performance.now() * 0.001 + this.agents.indexOf(agent) * 97;
        const [tx, tz] = getRandomRoadPos(seed);
        agent.targetX = tx;
        agent.targetZ = tz;
        continue;
      }

      const targetYaw = Math.atan2(-dx, -dz);
      const body = v.body;
      const q = body.rotation();
      const curYaw = 2 * Math.atan2(q.y, q.w);
      const diff = targetYaw - curYaw;
      const normalizedDiff = Math.atan2(Math.sin(diff), Math.cos(diff));
      const newYaw = curYaw + normalizedDiff * Math.min(1, 2 * dt);

      body.setRotation(
        { x: 0, y: Math.sin(newYaw / 2), z: 0, w: Math.cos(newYaw / 2) },
        true,
      );

      const fwdX = -Math.sin(newYaw);
      const fwdZ = -Math.cos(newYaw);
      const curVel = body.linvel();
      body.setLinvel({ x: fwdX * agent.speed, y: curVel.y, z: fwdZ * agent.speed }, true);

      // Sync mesh
      const t = body.translation();
      v.position.set(t.x, t.y, t.z);
      v.mesh.position.set(t.x, t.y - v.def.height / 2, t.z);
      const qr = body.rotation();
      v.mesh.quaternion.set(qr.x, qr.y, qr.z, qr.w);
      v.animateWheels(dt, agent.speed);
    }
  }

  getVehicles(): Vehicle[] {
    return this.agents.map((a) => a.vehicle);
  }
}
