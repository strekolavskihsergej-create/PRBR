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
import type { Vehicle } from './Vehicle';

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

  constructor(scene: Scene, physics: Physics) {

    this.mesh = this.buildMesh();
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

    // Body
    const bodyMat = new MeshLambertMaterial({ color: 0x2244aa });
    const bodyGeo = new BoxGeometry(0.6, 0.9, 0.3);
    const body = new Mesh(bodyGeo, bodyMat);
    body.position.y = 0.6;
    body.castShadow = true;
    g.add(body);

    // Head
    const headMat = new MeshLambertMaterial({ color: 0xd4a574 });
    const headGeo = new BoxGeometry(0.42, 0.42, 0.42);
    const head = new Mesh(headGeo, headMat);
    head.position.y = 1.2;
    head.castShadow = true;
    g.add(head);

    // Legs
    const legMat = new MeshLambertMaterial({ color: 0x222244 });
    const legGeo = new BoxGeometry(0.22, 0.6, 0.22);
    for (const sx of [-0.17, 0.17]) {
      const leg = new Mesh(legGeo, legMat);
      leg.position.set(sx, 0.1, 0);
      leg.castShadow = true;
      g.add(leg);
    }

    return g;
  }

  update(dt: number, input: Input, vehicles: Vehicle[]) {
    if (this.isInVehicle) {
      this.syncWithVehicle();
      return;
    }

    this.updateMovement(dt, input);
    this.updateMesh();

    // Check enter vehicle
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
    const jump = input.justPressed('jump');
    const speed = PLAYER_SPEED * (sprint ? PLAYER_SPRINT_MULT : 1);

    // Gravity
    if (!this.onGround) {
      this.verticalVelocity += GRAVITY * dt;
    } else if (jump) {
      this.verticalVelocity = JUMP_IMPULSE;
      this.onGround = false;
    } else {
      this.verticalVelocity = 0;
    }

    // Move direction relative to camera yaw
    const camYaw = input.getCameraYaw();
    const fwd = new Vector3(-Math.sin(camYaw), 0, -Math.cos(camYaw));
    const right = new Vector3(-Math.cos(camYaw), 0, Math.sin(camYaw));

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
    if (this.onGround && this.verticalVelocity < 0) {
      this.verticalVelocity = 0;
    }

    const t = this.body.translation();
    this.position.set(t.x, t.y, t.z);
  }

  private updateMesh() {
    this.mesh.position.copy(this.position);
    this._tmpQ.setFromAxisAngle(new Vector3(0, 1, 0), this.yaw);
    this.mesh.quaternion.copy(this._tmpQ);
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

    // Eject player to the side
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
      if (d < nearestDist) {
        nearestDist = d;
        nearest = v;
      }
    }
    return nearest;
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
