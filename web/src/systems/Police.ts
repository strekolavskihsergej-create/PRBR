import { type Group, type Mesh, type Raycaster, type Scene, Vector3 } from 'three';
import { Character } from '../entities/Character';
import { POLICE_SKIN } from '../factions';
import type { Player } from '../entities/Player';
import type { Hittable } from './WeaponSystem';
import { WORLD_SIZE } from '../constants';

interface Cop {
  character: Character;
  group: Group;
  pos: Vector3;
  health: number;
  dead: boolean;
  deadTimer: number;
  /** Counts down once the player is no longer wanted; the officer then disappears. */
  leaveTimer: number;
}

const SPAWN_MIN = 45;
const SPAWN_MAX = 65;
const CATCH_DIST = 1.6;
const SLOW_VEHICLE = 4; // m/s: a car crawling this slowly can be pulled over on foot
const MAX_COPS = 6;

/**
 * Police patrol officers that hunt the player while they're wanted. They run slower than a sprinting
 * player (10 m/s) but faster than a walking one (5 m/s), so the chase is: get a head start and keep moving.
 */
export class PoliceSystem implements Hittable {
  private cops: Cop[] = [];
  private spawnTimer = 0;
  private killed = 0;

  constructor(private scene: Scene) {}

  get count(): number {
    return this.cops.filter((c) => !c.dead).length;
  }

  /**
   * @param level wanted level (0 = nobody is chasing)
   * @returns true when an officer caught the player this frame
   */
  update(dt: number, player: Player, level: number): boolean {
    let caught = false;
    const wantedCount = level > 0 ? Math.min(MAX_COPS, level + 1) : 0;

    // Spawn reinforcements one at a time, out of sight.
    this.spawnTimer -= dt;
    if (this.count < wantedCount && this.spawnTimer <= 0) {
      this.spawnTimer = 1.5;
      this.spawn(player);
    }

    const speed = 5.8 + Math.min(level, 5) * 0.35;
    for (const cop of this.cops) {
      cop.character.update(dt);
      if (cop.dead) {
        cop.deadTimer -= dt;
        continue;
      }

      if (level === 0) {
        cop.leaveTimer -= dt;
        cop.character.locomote(0);
        continue;
      }
      cop.leaveTimer = 5;

      const dx = player.position.x - cop.pos.x;
      const dz = player.position.z - cop.pos.z;
      const dist = Math.hypot(dx, dz);
      if (dist > CATCH_DIST * 0.8) {
        cop.pos.x += (dx / dist) * speed * dt;
        cop.pos.z += (dz / dist) * speed * dt;
        cop.group.position.set(cop.pos.x, 0, cop.pos.z);
        cop.group.rotation.y = Math.atan2(dx, dz);
        cop.character.locomote(speed);
      } else {
        cop.character.locomote(0);
      }

      const vehicleSpeed = player.vehicle?.currentSpeed ?? 0;
      const catchable = !player.isInVehicle || Math.abs(vehicleSpeed) < SLOW_VEHICLE;
      if (dist < CATCH_DIST && catchable) caught = true;
    }

    for (const cop of this.cops) {
      if ((cop.dead && cop.deadTimer <= 0) || (cop.leaveTimer <= 0 && level === 0)) this.remove(cop);
    }
    this.cops = this.cops.filter((c) => c.group.parent);
    return caught;
  }

  private spawn(player: Player) {
    const character = Character.create(POLICE_SKIN);
    if (!character) return;

    const half = WORLD_SIZE / 2 - 10;
    const angle = Math.random() * Math.PI * 2;
    const r = SPAWN_MIN + Math.random() * (SPAWN_MAX - SPAWN_MIN);
    const pos = new Vector3(
      Math.max(-half, Math.min(half, player.position.x + Math.cos(angle) * r)),
      0,
      Math.max(-half, Math.min(half, player.position.z + Math.sin(angle) * r)),
    );
    character.root.position.copy(pos);
    this.scene.add(character.root);
    this.cops.push({ character, group: character.root, pos, health: 100, dead: false, deadTimer: 0, leaveTimer: 5 });
  }

  /** Bullets hit officers too; killing one is a crime in its own right (the caller adds the star). */
  checkHit(raycaster: Raycaster, damage: number): number {
    let hits = 0;
    for (const cop of this.cops) {
      if (cop.dead) continue;
      if (raycaster.intersectObjects(cop.character.meshes as Mesh[], false).length === 0) continue;
      hits++;
      cop.health -= damage;
      if (cop.health <= 0) {
        cop.dead = true;
        cop.deadTimer = 3;
        cop.character.playOnce('die');
        this.killed++;
      }
    }
    return hits;
  }

  /** Officers killed since the last call. */
  takeKilled(): number {
    const n = this.killed;
    this.killed = 0;
    return n;
  }

  clear() {
    for (const cop of this.cops) this.scene.remove(cop.group);
    this.cops = [];
  }

  private remove(cop: Cop) {
    this.scene.remove(cop.group);
  }
}
