import RAPIER from '@dimforge/rapier3d-compat';
import {
  Box3,
  BoxGeometry,
  CylinderGeometry,
  Group,
  Mesh,
  MeshLambertMaterial,
  type Object3D,
  Scene,
  Vector3,
} from 'three';
import { cloneModel } from '../assets/Models';
import { Physics } from '../physics/Physics';
import {
  VEHICLE_ACCELERATION,
  VEHICLE_BRAKE_FORCE,
  VEHICLE_FRICTION,
  VEHICLE_MAX_SPEED,
  VEHICLE_STEER_SPEED,
} from '../constants';
import type { Input } from '../input/Input';
import type { Player } from './Player';

export interface VehicleDef {
  name: string;
  /** GLB under public/models; the box fallback is used when it isn't loaded. */
  model: string;
  color: number;
  length: number;
  width: number;
  height: number;
  mass: number;
  maxSpeed: number;
}

/** Uniform scale applied to the Kenney car models (they are ~1.5 m wide, ~2.7 m long at scale 1). */
const MODEL_SCALE = 1.4;
const WHEEL_RADIUS = 0.3;

export const CAR_MODELS = [
  'cars/sedan.glb',
  'cars/sedan-sports.glb',
  'cars/suv.glb',
  'cars/van.glb',
  'cars/truck.glb',
  'cars/police.glb',
  'cars/taxi.glb',
];

const VEHICLE_DEFS: VehicleDef[] = [
  { name: 'Lada', model: 'cars/sedan.glb', color: 0xcc3333, length: 4.0, width: 1.8, height: 1.4, mass: 1200, maxSpeed: VEHICLE_MAX_SPEED },
  { name: 'Volga', model: 'cars/sedan-sports.glb', color: 0x2244aa, length: 4.6, width: 1.9, height: 1.5, mass: 1500, maxSpeed: VEHICLE_MAX_SPEED * 0.9 },
  { name: 'Niva', model: 'cars/suv.glb', color: 0x44aa44, length: 3.8, width: 1.75, height: 1.65, mass: 1400, maxSpeed: VEHICLE_MAX_SPEED * 0.95 },
  { name: 'Gazelle', model: 'cars/van.glb', color: 0xddaa22, length: 5.5, width: 2.0, height: 2.2, mass: 2200, maxSpeed: VEHICLE_MAX_SPEED * 0.7 },
  { name: 'UAZ', model: 'cars/truck.glb', color: 0x557733, length: 4.2, width: 1.9, height: 1.9, mass: 1800, maxSpeed: VEHICLE_MAX_SPEED * 0.85 },
  { name: 'Politsiya', model: 'cars/police.glb', color: 0xffffff, length: 4.3, width: 1.85, height: 1.45, mass: 1300, maxSpeed: VEHICLE_MAX_SPEED * 1.2 },
  { name: 'Taksi', model: 'cars/taxi.glb', color: 0xffcc00, length: 4.2, width: 1.8, height: 1.45, mass: 1250, maxSpeed: VEHICLE_MAX_SPEED },
];

export function getRandomVehicleDef(seed: number): VehicleDef {
  return VEHICLE_DEFS[Math.floor(Math.abs(Math.sin(seed) * 43758.5453123) % VEHICLE_DEFS.length)];
}

export class Vehicle {
  mesh: Group;
  body: RAPIER.RigidBody;
  position: Vector3 = new Vector3();
  def: VehicleDef;
  occupant: Player | null = null;
  id: string;
  private scene: Scene;
  private physics: Physics;

  private speed = 0;
  get currentSpeed(): number { return this.speed; }
  private steerAngle = 0;
  private _fwd = new Vector3();
  private _vel = new Vector3();
  private wheels: { node: Object3D; front: boolean }[] = [];
  private wheelSpin = 0;

  constructor(
    id: string,
    scene: Scene,
    physics: Physics,
    def: VehicleDef,
    x: number, y: number, z: number,
    yaw = 0,
  ) {
    this.id = id;
    this.scene = scene;
    this.physics = physics;
    this.def = def;

    this.def = def;
    this.mesh = this.buildModelMesh(def) ?? this.buildMesh(def);
    def = this.def; // the model fixes the real collision size
    this.mesh.rotation.y = yaw;
    scene.add(this.mesh);

    this.body = physics.createDynamicBox(
      x, y + def.height / 2 + 0.1, z,
      def.width / 2, def.height / 2, def.length / 2,
      def.mass,
    );
    this.body.setRotation({ x: 0, y: Math.sin(yaw / 2), z: 0, w: Math.cos(yaw / 2) }, true);

    this.position.set(x, y, z);
  }

  /**
   * Builds the car from its GLB. The Kenney models face +Z; this game drives toward -Z at yaw 0,
   * so the model is turned around. The collision box is taken from the model's real size.
   */
  private buildModelMesh(def: VehicleDef): Group | null {
    const model = cloneModel(def.model);
    if (!model) return null;

    const g = new Group();
    model.rotation.y = Math.PI;
    model.scale.setScalar(MODEL_SCALE);
    g.add(model);
    g.updateMatrixWorld(true);

    const box = new Box3().setFromObject(model);
    const size = box.getSize(new Vector3());
    const center = box.getCenter(new Vector3());
    model.position.set(-center.x, -box.min.y, -center.z);

    model.traverse((o) => {
      if (o instanceof Mesh) o.castShadow = true;
      if (o.name.startsWith('wheel')) {
        o.rotation.order = 'YXZ'; // steer around Y, then spin around X
        this.wheels.push({ node: o, front: o.name.includes('front') });
      }
    });

    this.def = { ...def, width: size.x, height: size.y, length: size.z };
    return g;
  }

  /** Rolls the wheels with the car's speed and turns the front pair with the steering. */
  animateWheels(dt: number, speed: number, steer = 0) {
    if (!this.wheels.length) return;
    this.wheelSpin += (speed * dt) / (WHEEL_RADIUS * MODEL_SCALE);
    this.wheelSpin %= Math.PI * 2;
    for (const w of this.wheels) {
      w.node.rotation.x = this.wheelSpin;
      if (w.front) w.node.rotation.y = -steer;
    }
  }

  private buildMesh(def: VehicleDef): Group {
    const g = new Group();
    const bodyMat = new MeshLambertMaterial({ color: def.color });

    // Main body
    const bodyGeo = new BoxGeometry(def.width, def.height * 0.55, def.length);
    const body = new Mesh(bodyGeo, bodyMat);
    body.position.y = def.height * 0.28;
    body.castShadow = true;
    g.add(body);

    // Cabin
    const cabinMat = new MeshLambertMaterial({ color: def.color });
    const cabinGeo = new BoxGeometry(def.width * 0.9, def.height * 0.5, def.length * 0.55);
    const cabin = new Mesh(cabinGeo, cabinMat);
    cabin.position.set(0, def.height * 0.55 + def.height * 0.25, def.length * 0.05);
    g.add(cabin);

    // Windshield
    const windMat = new MeshLambertMaterial({ color: 0x88aacc, transparent: true, opacity: 0.5 });
    const windGeo = new BoxGeometry(def.width * 0.82, def.height * 0.38, 0.08);
    const wind = new Mesh(windGeo, windMat);
    wind.position.set(0, def.height * 0.55 + def.height * 0.22, def.length * 0.55 * 0.45);
    wind.rotation.x = 0.2;
    g.add(wind);

    // Rear window
    const rearWind = new Mesh(windGeo, windMat);
    rearWind.position.set(0, def.height * 0.55 + def.height * 0.22, -def.length * 0.55 * 0.45);
    rearWind.rotation.x = -0.2;
    g.add(rearWind);

    // Wheels
    const wheelMat = new MeshLambertMaterial({ color: 0x222222 });
    const rimMat = new MeshLambertMaterial({ color: 0x888888 });
    const wheelR = def.width * 0.22;
    const wheelW = 0.22;

    for (const [fx, fz] of [
      [1, 1], [-1, 1], [1, -1], [-1, -1],
    ] as [number, number][]) {
      const wx = (def.width / 2 + wheelW / 2) * Math.sign(fx);
      const wz = (def.length / 2 - wheelR * 1.2) * Math.sign(fz);

      const wheelGeo = new CylinderGeometry(wheelR, wheelR, wheelW, 10);
      const wheel = new Mesh(wheelGeo, wheelMat);
      wheel.rotation.z = Math.PI / 2;
      wheel.position.set(wx, 0, wz);
      g.add(wheel);

      const rimGeo = new CylinderGeometry(wheelR * 0.55, wheelR * 0.55, wheelW + 0.02, 8);
      const rim = new Mesh(rimGeo, rimMat);
      rim.rotation.z = Math.PI / 2;
      rim.position.set(wx + Math.sign(fx) * 0.01, 0, wz);
      g.add(rim);
    }

    // Headlights
    const lightMat = new MeshLambertMaterial({ color: 0xffffee, emissive: 0xffffcc, emissiveIntensity: 0.8 });
    const lgeo = new BoxGeometry(0.3, 0.2, 0.08);
    for (const sx of [-0.3, 0.3]) {
      const hl = new Mesh(lgeo, lightMat);
      hl.position.set(sx * def.width * 1.2, def.height * 0.28, def.length / 2 + 0.04);
      g.add(hl);
    }
    // Taillights
    const tailMat = new MeshLambertMaterial({ color: 0xdd2222, emissive: 0xaa0000, emissiveIntensity: 0.8 });
    for (const sx of [-0.3, 0.3]) {
      const tl = new Mesh(lgeo, tailMat);
      tl.position.set(sx * def.width * 1.2, def.height * 0.28, -def.length / 2 - 0.04);
      g.add(tl);
    }

    // Front bumper
    const bumpMat = new MeshLambertMaterial({ color: 0x1a1a1a });
    const fbump = new Mesh(new BoxGeometry(def.width * 0.9, def.height * 0.14, 0.14), bumpMat);
    fbump.position.set(0, def.height * 0.1, def.length / 2 + 0.07);
    g.add(fbump);

    // Rear bumper
    const rbump = new Mesh(new BoxGeometry(def.width * 0.9, def.height * 0.14, 0.14), bumpMat);
    rbump.position.set(0, def.height * 0.1, -def.length / 2 - 0.07);
    g.add(rbump);

    // Police siren bar on roof
    if (def.name === 'Politsiya') {
      const sirenBase = new Mesh(
        new BoxGeometry(def.width * 0.5, 0.12, 0.3),
        new MeshLambertMaterial({ color: 0x111111 }),
      );
      sirenBase.position.set(0, def.height * 0.55 + def.height * 0.5 + 0.06, def.length * 0.1);
      g.add(sirenBase);
      const blueMat = new MeshLambertMaterial({ color: 0x2255ff, emissive: 0x1133cc, emissiveIntensity: 0.9 });
      const redMat  = new MeshLambertMaterial({ color: 0xff2222, emissive: 0xcc1111, emissiveIntensity: 0.9 });
      for (const [sx, mat] of [[-0.11, blueMat], [0.11, redMat]] as [number, MeshLambertMaterial][]) {
        const light = new Mesh(new BoxGeometry(0.14, 0.14, 0.26), mat);
        light.position.set(sx, def.height * 0.55 + def.height * 0.5 + 0.13, def.length * 0.1);
        g.add(light);
      }
    }

    // Taxi roof sign
    if (def.name === 'Taksi') {
      const sign = new Mesh(
        new BoxGeometry(0.3, 0.18, 0.5),
        new MeshLambertMaterial({ color: 0xffee00, emissive: 0xddcc00, emissiveIntensity: 0.4 }),
      );
      sign.position.set(0, def.height * 0.55 + def.height * 0.5 + 0.09, 0);
      g.add(sign);
    }

    return g;
  }

  update(dt: number, input: Input | null) {
    if (input && this.occupant) {
      this.applyInput(dt, input);
    } else {
      this.applyFriction(dt);
    }

    const t = this.body.translation();
    const q = this.body.rotation();
    this.position.set(t.x, t.y, t.z);
    this.mesh.position.set(t.x, t.y - this.def.height / 2, t.z);
    this.mesh.quaternion.set(q.x, q.y, q.z, q.w);
    this.animateWheels(dt, this.speed, this.steerAngle);
  }

  private applyInput(dt: number, input: Input) {
    const { y: throttle } = input.getMove();
    const { x: steer } = input.getMove();
    const brake = input.isHeld('brake');

    const maxSpeed = this.def.maxSpeed;
    const gas = -throttle;

    if (brake) {
      this.speed = this.speed > 0
        ? Math.max(0, this.speed - VEHICLE_BRAKE_FORCE * dt)
        : Math.min(0, this.speed + VEHICLE_BRAKE_FORCE * dt);
    } else if (gas > 0.1) {
      this.speed = Math.min(maxSpeed, this.speed + VEHICLE_ACCELERATION * gas * dt);
    } else if (gas < -0.1) {
      this.speed = Math.max(-maxSpeed * 0.5, this.speed + VEHICLE_ACCELERATION * gas * dt);
    } else {
      this.applyFriction(dt);
    }

    // Steering
    const steerTarget = steer * 0.6;
    this.steerAngle += (steerTarget - this.steerAngle) * Math.min(1, VEHICLE_STEER_SPEED * dt);

    if (Math.abs(this.speed) > 0.5) {
      const turn = this.steerAngle * (this.speed / maxSpeed) * 1.8 * dt;
      const q = this.body.rotation();
      const yaw = 2 * Math.atan2(q.y, q.w);
      const newYaw = yaw - turn;
      this.body.setRotation(
        { x: 0, y: Math.sin(newYaw / 2), z: 0, w: Math.cos(newYaw / 2) },
        true,
      );
    }

    // Apply velocity
    const q = this.body.rotation();
    const yaw = 2 * Math.atan2(q.y, q.w);
    this._fwd.set(-Math.sin(yaw), 0, -Math.cos(yaw));
    this._vel.copy(this._fwd).multiplyScalar(this.speed);

    const curVel = this.body.linvel();
    this._vel.y = curVel.y;
    this.body.setLinvel(this._vel, true);
  }

  private applyFriction(dt: number) {
    this.speed *= Math.pow(VEHICLE_FRICTION, dt * 60);
    if (Math.abs(this.speed) < 0.1) this.speed = 0;
  }

  exitVehicle(input: Input) {
    // Called when player presses action while in vehicle
    input.getMove();
  }

  dispose() {
    this.scene.remove(this.mesh);
    this.physics.world.removeRigidBody(this.body);
  }
}

export function spawnVehicle(
  id: string,
  scene: Scene,
  physics: Physics,
  x: number, z: number,
  seed: number,
  yaw = 0,
): Vehicle {
  const def = getRandomVehicleDef(seed);
  return new Vehicle(id, scene, physics, def, x, 0.3, z, yaw);
}
