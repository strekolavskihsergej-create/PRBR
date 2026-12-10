import RAPIER from '@dimforge/rapier3d-compat';
import {
  BoxGeometry,
  Group,
  Mesh,
  MeshLambertMaterial,
  Quaternion,
  Scene,
  Vector3,
} from 'three';
import { Physics } from '../physics/Physics';
import {
  GRAVITY,
  JUMP_IMPULSE,
  PLAYER_HEIGHT,
  PLAYER_RADIUS,
  PLAYER_SPEED,
  PLAYER_SPRINT_MULT,
  VEHICLE_ENTER_DIST,
} from '../constants';
import type { Input } from '../input/Input';
import { Character } from './Character';
import type { Vehicle } from './Vehicle';

const CHARACTER_SKIN = 'characters/character-a.glb';

export class Player {
  mesh: Group;
  body: RAPIER.RigidBody;
  controller: RAPIER.KinematicCharacterController;
  position: Vector3 = new Vector3(0, 2, 0);
  velocity: Vector3 = new Vector3();
  yaw = 0;
  health = 100;
  armor = 0;
  isInVehicle = false;
  vehicle: Vehicle | null = null;
  onGround = false;
  private verticalVelocity = 0;
  private _tmpMove = new Vector3();
  private _tmpQ = new Quaternion();
  private _leftLegPivot!: Group;
  private _rightLegPivot!: Group;
  private _leftArmPivot!: Group;
  private _rightArmPivot!: Group;
  private _walkCycle = 0;
  private _moving = false;
  private _speed = 0;
  /** Animated GLB person; null when the model isn't loaded and the block-built fallback is used. */
  character: Character | null = null;

  private scene: Scene;
  private skin = CHARACTER_SKIN;

  constructor(scene: Scene, physics: Physics) {
    this.scene = scene;
    this.character = Character.create(CHARACTER_SKIN);
    this.mesh = this.character ? this.character.root : this.buildMesh();
    scene.add(this.mesh);

    this.body = physics.createKinematicCapsule(
      0, 2, 0,
      PLAYER_RADIUS,
      (PLAYER_HEIGHT / 2) - PLAYER_RADIUS,
    );

    this.controller = physics.createCharacterController(0.08);
    this.controller.enableSnapToGround(0.3);
    this.controller.enableAutostep(0.5, 0.2, true);
    this.controller.setMaxSlopeClimbAngle(50 * Math.PI / 180);
    this.controller.setMinSlopeSlideAngle(30 * Math.PI / 180);
    this.controller.setApplyImpulsesToDynamicBodies(true);
  }

  private buildMesh(): Group {
    const g = new Group();

    const mk = (w: number, h: number, d: number, color: number, shadow = false): Mesh => {
      const m = new Mesh(new BoxGeometry(w, h, d), new MeshLambertMaterial({ color }));
      if (shadow) m.castShadow = true;
      return m;
    };

    const skinC  = 0xd4a574;
    const shirtC = 0x2244aa;
    const pantsC = 0x222244;
    const shoeC  = 0x1a1208;
    const hairC  = 0x2a1808;

    // Hair
    const hair = mk(0.32, 0.12, 0.30, hairC);
    hair.position.set(0, 1.76, 0);
    g.add(hair);

    // Head
    const head = mk(0.30, 0.32, 0.28, skinC, true);
    head.position.set(0, 1.54, 0);
    g.add(head);

    // Ears
    for (const sx of [-0.17, 0.17]) {
      const ear = mk(0.05, 0.10, 0.10, skinC);
      ear.position.set(sx, 1.54, 0);
      g.add(ear);
    }

    // Neck
    const neck = mk(0.14, 0.12, 0.14, skinC);
    neck.position.set(0, 1.32, 0);
    g.add(neck);

    // Torso
    const torso = mk(0.50, 0.56, 0.24, shirtC, true);
    torso.position.set(0, 1.02, 0);
    g.add(torso);

    // Belt
    const belt = mk(0.52, 0.06, 0.26, 0x1a1008);
    belt.position.set(0, 0.71, 0);
    g.add(belt);

    // Arms — pivot at shoulder level (y=1.26, offset ±0.32)
    for (const [sx, isLeft] of [[-0.32, true], [0.32, false]] as [number, boolean][]) {
      const pivot = new Group();
      pivot.position.set(sx, 1.26, 0);
      g.add(pivot);

      const uarm = mk(0.14, 0.30, 0.14, shirtC);
      uarm.position.set(0, -0.15, 0);
      pivot.add(uarm);

      const farm = mk(0.12, 0.26, 0.12, shirtC);
      farm.position.set(0, -0.43, 0);
      pivot.add(farm);

      const hand = mk(0.12, 0.10, 0.10, skinC);
      hand.position.set(0, -0.60, 0);
      pivot.add(hand);

      if (isLeft) this._leftArmPivot  = pivot;
      else        this._rightArmPivot = pivot;
    }

    // Legs — pivot at hip level (y=0.68, offset ±0.13)
    for (const [sx, isLeft] of [[-0.13, true], [0.13, false]] as [number, boolean][]) {
      const pivot = new Group();
      pivot.position.set(sx, 0.68, 0);
      g.add(pivot);

      const uleg = mk(0.18, 0.30, 0.20, pantsC, true);
      uleg.position.set(0, -0.15, 0);
      pivot.add(uleg);

      const lleg = mk(0.16, 0.28, 0.18, pantsC, true);
      lleg.position.set(0, -0.43, 0);
      pivot.add(lleg);

      const shoe = mk(0.18, 0.10, 0.28, shoeC);
      shoe.position.set(0, -0.63, 0.03);
      pivot.add(shoe);

      if (isLeft) this._leftLegPivot  = pivot;
      else        this._rightLegPivot = pivot;
    }

    return g;
  }

  update(dt: number, input: Input, vehicles: Vehicle[]) {
    if (this.isInVehicle) {
      this.syncWithVehicle();
      return;
    }

    this.updateMovement(dt, input);
    this.updateMesh(dt);

    if (input.justPressed('action')) {
      const nearest = this.nearestVehicle(vehicles);
      if (nearest && this.position.distanceTo(nearest.position) < VEHICLE_ENTER_DIST) {
        this.enterVehicle(nearest);
      }
    }
  }

  private updateMovement(dt: number, input: Input) {
    const { x: moveX, y: moveZ } = input.getMove();
    const sprint = input.isHeld('sprint');
    const jump   = input.justPressed('jump');
    const speed  = PLAYER_SPEED * (sprint ? PLAYER_SPRINT_MULT : 1);

    this._moving = moveX !== 0 || moveZ !== 0;
    this._speed = this._moving ? speed : 0;

    if (!this.onGround) {
      this.verticalVelocity += GRAVITY * dt;
    } else if (jump) {
      this.verticalVelocity = JUMP_IMPULSE;
      this.onGround = false;
    } else {
      this.verticalVelocity = 0;
    }

    const camYaw = input.getCameraYaw();
    const fwd   = new Vector3(-Math.sin(camYaw), 0, -Math.cos(camYaw));
    const right = new Vector3(-Math.cos(camYaw), 0,  Math.sin(camYaw));

    this._tmpMove.set(0, 0, 0);
    if (moveX !== 0 || moveZ !== 0) {
      this._tmpMove.addScaledVector(fwd, -moveZ);
      this._tmpMove.addScaledVector(right, moveX);
      this._tmpMove.normalize().multiplyScalar(speed * dt);
      this.yaw = Math.atan2(-this._tmpMove.x, -this._tmpMove.z);
    }

    this._tmpMove.y = this.verticalVelocity * dt;

    const collider = this.body.collider(0);
    this.controller.computeColliderMovement(
      collider,
      this._tmpMove,
      RAPIER.QueryFilterFlags.EXCLUDE_SENSORS,
    );

    const corrected = this.controller.computedMovement();
    const pos = this.body.translation();
    this.body.setNextKinematicTranslation({
      x: pos.x + corrected.x,
      y: pos.y + corrected.y,
      z: pos.z + corrected.z,
    });

    this.onGround = this.controller.computedGrounded();
    if (this.onGround && this.verticalVelocity < 0) this.verticalVelocity = 0;

    const t = this.body.translation();
    this.position.set(t.x, t.y, t.z);
  }

  private updateMesh(dt = 0) {
    // The capsule is centred on `position`; the model's feet are at its local y = 0.
    this.mesh.position.set(this.position.x, this.position.y - PLAYER_HEIGHT / 2, this.position.z);

    if (this.character) {
      // Movement yaw points the player along (-sin, -cos); the model faces +Z.
      this.mesh.rotation.y = this.yaw + Math.PI;
      this.character.locomote(this._speed);
      this.character.update(dt);
      return;
    }

    this._tmpQ.setFromAxisAngle(new Vector3(0, 1, 0), this.yaw);
    this.mesh.quaternion.copy(this._tmpQ);

    if (this._moving) {
      this._walkCycle += dt * 7;
      const swing = Math.sin(this._walkCycle) * 0.4;
      this._leftLegPivot.rotation.x  =  swing;
      this._rightLegPivot.rotation.x = -swing;
      this._leftArmPivot.rotation.x  = -swing * 0.5;
      this._rightArmPivot.rotation.x =  swing * 0.5;
    } else {
      // Ease back to neutral
      this._leftLegPivot.rotation.x  *= 0.75;
      this._rightLegPivot.rotation.x *= 0.75;
      this._leftArmPivot.rotation.x  *= 0.75;
      this._rightArmPivot.rotation.x *= 0.75;
    }
  }

  private syncWithVehicle() {
    if (!this.vehicle) return;
    this.position.copy(this.vehicle.position);
    this.mesh.visible = false;
  }

  enterVehicle(v: Vehicle) {
    this.isInVehicle = true;
    this.vehicle = v;
    v.occupant = this;
    this.mesh.visible = false;
    this.body.setEnabled(false);
  }

  exitVehicle() {
    if (!this.vehicle) return;
    const v = this.vehicle;
    this.vehicle = null;
    v.occupant = null;
    this.isInVehicle = false;
    this.mesh.visible = true;
    this.body.setEnabled(true);

    const side = new Vector3(2, 0, 0).applyQuaternion(v.mesh.quaternion);
    const exit = v.position.clone().add(side);
    exit.y = v.position.y + 0.5;
    this.body.setNextKinematicTranslation(exit);
    this.position.copy(exit);
    this.updateMesh();
  }

  private nearestVehicle(vehicles: Vehicle[]): Vehicle | null {
    let nearest: Vehicle | null = null;
    let nearestDist = VEHICLE_ENTER_DIST;
    for (const v of vehicles) {
      const d = v.position.distanceTo(this.position);
      if (d < nearestDist) { nearestDist = d; nearest = v; }
    }
    return nearest;
  }

  /** Swaps the person model (e.g. a police uniform). Does nothing if the model isn't available. */
  setSkin(modelPath: string) {
    if (modelPath === this.skin || !this.character) return;
    const next = Character.create(modelPath);
    if (!next) return;
    next.root.visible = this.mesh.visible;
    this.scene.remove(this.mesh);
    this.character = next;
    this.mesh = next.root;
    this.skin = modelPath;
    this.scene.add(this.mesh);
    this.updateMesh();
  }

  teleport(x: number, y: number, z: number) {
    this.body.setNextKinematicTranslation({ x, y, z });
    this.position.set(x, y, z);
    this.verticalVelocity = 0;
    if (!this.isInVehicle) this.updateMesh();
  }

  distanceTo(other: Vector3): number {
    return this.position.distanceTo(other);
  }

  takeDamage(amount: number) {
    if (this.armor > 0) {
      const ab = Math.min(this.armor, amount * 0.5);
      this.armor -= ab;
      amount -= ab;
    }
    this.health = Math.max(0, this.health - amount);
  }

  respawn(x = 0, z = 0) {
    this.health = 100;
    this.armor = 0;
    this.isInVehicle = false;
    this.vehicle = null;
    this.mesh.visible = true;
    this.body.setEnabled(true);
    this.body.setNextKinematicTranslation({ x, y: 2, z });
    this.position.set(x, 2, z);
    this.verticalVelocity = 0;
  }
}
