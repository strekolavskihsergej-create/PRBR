import {
  BoxGeometry,
  Group,
  Mesh,
  MeshLambertMaterial,
  Raycaster,
  Scene,
  Vector3,
} from 'three';
import { Character, characterModelFor } from '../entities/Character';
import type { Player } from '../entities/Player';
import type { Wanted } from './Wanted';
import { WORLD_SIZE } from '../constants';

function rng(s: number): number { return Math.abs(Math.sin(s * 9301 + 49297) * 233280) % 1; }

function spawnPos(seed: number): Vector3 {
  const half = WORLD_SIZE / 2 - 20;
  return new Vector3(
    (rng(seed) * 2 - 1) * half,
    0,
    (rng(seed + 7) * 2 - 1) * half,
  );
}

interface NPCData {
  group: Group;
  pos: Vector3;
  targetPos: Vector3;
  walkCycle: number;
  speed: number;
  baseSpeed: number;
  health: number;
  dead: boolean;
  deadTimer: number;
  moving: boolean;
  waitTimer: number;
  homePos: Vector3;
  lLeg: Group; rLeg: Group;
  lArm: Group; rArm: Group;
  meshes: Mesh[];
  character: Character | null;
}

function mk(w: number, h: number, d: number, color: number): Mesh {
  return new Mesh(new BoxGeometry(w, h, d), new MeshLambertMaterial({ color }));
}

function buildNPCMesh(): { group: Group; lLeg: Group; rLeg: Group; lArm: Group; rArm: Group; meshes: Mesh[] } {
  const g = new Group();
  const meshes: Mesh[] = [];
  const add = (m: Mesh, x: number, y: number, z: number) => {
    m.position.set(x, y, z); g.add(m); meshes.push(m); return m;
  };

  const skins: number[] = [0xd4a574, 0xc68642, 0x8d5524, 0xf1c27d];
  const shirts: number[] = [0xaa2222, 0x2255aa, 0x227722, 0x888822, 0x552288];
  const pantsCols: number[] = [0x222244, 0x442222, 0x224422, 0x333333];
  const seed = Math.random();
  const skin = skins[Math.floor(seed * skins.length)];
  const shirt = shirts[Math.floor(rng(seed * 100) * shirts.length)];
  const pants = pantsCols[Math.floor(rng(seed * 200) * pantsCols.length)];

  add(mk(0.30, 0.32, 0.28, skin),  0, 1.54, 0);
  add(mk(0.14, 0.12, 0.14, skin),  0, 1.32, 0);
  add(mk(0.50, 0.56, 0.24, shirt), 0, 1.02, 0);
  add(mk(0.50, 0.06, 0.26, 0x1a1008), 0, 0.71, 0);

  const lArm = new Group(); lArm.position.set(-0.32, 1.26, 0); g.add(lArm);
  const rArm = new Group(); rArm.position.set( 0.32, 1.26, 0); g.add(rArm);
  for (const arm of [lArm, rArm]) {
    const a1 = mk(0.14, 0.30, 0.14, shirt); a1.position.set(0, -0.15, 0); arm.add(a1); meshes.push(a1);
    const a2 = mk(0.12, 0.26, 0.12, shirt); a2.position.set(0, -0.43, 0); arm.add(a2); meshes.push(a2);
    const hd = mk(0.12, 0.10, 0.10, skin);  hd.position.set(0, -0.60, 0); arm.add(hd); meshes.push(hd);
  }

  const lLeg = new Group(); lLeg.position.set(-0.13, 0.68, 0); g.add(lLeg);
  const rLeg = new Group(); rLeg.position.set( 0.13, 0.68, 0); g.add(rLeg);
  for (const leg of [lLeg, rLeg]) {
    const l1 = mk(0.18, 0.30, 0.20, pants); l1.position.set(0, -0.15, 0); leg.add(l1); meshes.push(l1);
    const l2 = mk(0.16, 0.28, 0.18, pants); l2.position.set(0, -0.43, 0); leg.add(l2); meshes.push(l2);
    const sh = mk(0.18, 0.10, 0.28, 0x1a1208); sh.position.set(0, -0.63, 0.03); leg.add(sh); meshes.push(sh);
  }

  return { group: g, lLeg, rLeg, lArm, rArm, meshes };
}

export class NPCSystem {
  private npcs: NPCData[] = [];
  private scene: Scene;
  private readonly COUNT = 25;

  constructor(scene: Scene) {
    this.scene = scene;
    for (let i = 0; i < this.COUNT; i++) {
      this.spawn(i);
    }
  }

  private spawn(seed: number): void {
    const pos = spawnPos(seed);
    const character = Character.create(characterModelFor(seed * 7919 + 13));
    const { group, lLeg, rLeg, lArm, rArm, meshes } = character
      ? { group: character.root, lLeg: new Group(), rLeg: new Group(), lArm: new Group(), rArm: new Group(), meshes: character.meshes }
      : buildNPCMesh();
    group.position.copy(pos);
    this.scene.add(group);

    const baseSpeed = 1.2 + rng(seed * 50) * 0.6;
    const target = spawnPos(seed + 1000);

    this.npcs.push({
      group, pos: pos.clone(), targetPos: target, walkCycle: rng(seed) * Math.PI * 2,
      speed: baseSpeed, baseSpeed, health: 100, dead: false, deadTimer: 0,
      moving: true, waitTimer: 0, homePos: pos.clone(),
      lLeg, rLeg, lArm, rArm, meshes, character,
    });
  }

  update(dt: number, player: Player, wanted: Wanted): void {
    for (const npc of this.npcs) {
      if (npc.dead) {
        npc.character?.update(dt);
        npc.deadTimer -= dt;
        if (npc.deadTimer <= 0) this.removeNPC(npc);
        continue;
      }
      this.updateNPC(dt, npc, player, wanted.level);
    }
    this.npcs = this.npcs.filter(n => !n.dead || n.deadTimer > 0);
  }

  private updateNPC(dt: number, npc: NPCData, player: Player, wantedLevel: number): void {
    const distToPlayer = npc.pos.distanceTo(player.position);
    const scared = wantedLevel >= 3 && distToPlayer < 22;
    npc.speed = scared ? npc.baseSpeed * 2.8 : npc.baseSpeed;

    if (npc.waitTimer > 0) {
      npc.waitTimer -= dt;
      npc.moving = false;
    } else {
      const distToTarget = npc.pos.distanceTo(npc.targetPos);
      if (distToTarget < 1.5) {
        if (!scared) {
          npc.waitTimer = 1.5 + Math.random() * 3;
        }
        this.pickNewTarget(npc, scared, player);
      } else {
        npc.moving = true;
        const dir = npc.targetPos.clone().sub(npc.pos).normalize();
        npc.pos.addScaledVector(dir, npc.speed * dt);
        npc.pos.y = 0;
        npc.group.position.copy(npc.pos);
        npc.group.rotation.y = Math.atan2(dir.x, dir.z);
      }
    }

    this.animateWalk(dt, npc);
  }

  private pickNewTarget(npc: NPCData, running: boolean, player: Player): void {
    if (running) {
      const awayDir = npc.pos.clone().sub(player.position).normalize();
      npc.targetPos.copy(npc.pos).addScaledVector(awayDir, 20 + Math.random() * 20);
    } else {
      const half = WORLD_SIZE / 2 - 20;
      const r = 60 + Math.random() * 60;
      const angle = Math.random() * Math.PI * 2;
      npc.targetPos.set(
        Math.max(-half, Math.min(half, npc.homePos.x + Math.cos(angle) * r)),
        0,
        Math.max(-half, Math.min(half, npc.homePos.z + Math.sin(angle) * r)),
      );
    }
  }

  private animateWalk(dt: number, npc: NPCData): void {
    if (npc.character) {
      npc.character.locomote(npc.moving ? npc.speed : 0);
      npc.character.update(dt);
      return;
    }
    if (npc.moving) {
      npc.walkCycle += dt * 7;
      const swing = Math.sin(npc.walkCycle) * 0.4;
      npc.lLeg.rotation.x =  swing;
      npc.rLeg.rotation.x = -swing;
      npc.lArm.rotation.x = -swing * 0.5;
      npc.rArm.rotation.x =  swing * 0.5;
    } else {
      npc.lLeg.rotation.x *= 0.75;
      npc.rLeg.rotation.x *= 0.75;
      npc.lArm.rotation.x *= 0.75;
      npc.rArm.rotation.x *= 0.75;
    }
  }

  checkHit(raycaster: Raycaster, damage: number): number {
    let hits = 0;
    for (const npc of this.npcs) {
      if (npc.dead) continue;
      const intersects = raycaster.intersectObjects(npc.meshes, false);
      if (intersects.length > 0) {
        npc.health -= damage;
        hits++;
        if (npc.health <= 0) this.killNPC(npc);
      }
    }
    return hits;
  }

  private killNPC(npc: NPCData): void {
    npc.dead = true;
    npc.deadTimer = 3;
    if (npc.character) {
      npc.character.playOnce('die');
      return;
    }
    npc.group.rotation.z = Math.PI / 2;
    npc.group.position.y = 0.3;
  }

  private removeNPC(npc: NPCData): void {
    this.scene.remove(npc.group);
    npc.dead = true;
    npc.deadTimer = -1;
  }

  dispose(): void {
    for (const npc of this.npcs) this.scene.remove(npc.group);
    this.npcs = [];
  }
}
