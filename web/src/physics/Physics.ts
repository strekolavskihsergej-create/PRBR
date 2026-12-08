import RAPIER from '@dimforge/rapier3d-compat';
import { Vector3 } from 'three';

export class Physics {
  world: RAPIER.World;
  private accumulator = 0;
  private readonly fixedDt = 1 / 60;

  constructor(world: RAPIER.World) {
    this.world = world;
  }

  step(dt: number) {
    this.accumulator += dt;
    while (this.accumulator >= this.fixedDt) {
      this.world.step();
      this.accumulator -= this.fixedDt;
    }
  }

  createStaticBox(
    x: number, y: number, z: number,
    hw: number, hh: number, hd: number,
  ): RAPIER.Collider {
    const desc = RAPIER.ColliderDesc.cuboid(hw, hh, hd)
      .setTranslation(x, y, z)
      .setFriction(0.8)
      .setRestitution(0.0);
    return this.world.createCollider(desc);
  }

  createDynamicBox(
    x: number, y: number, z: number,
    hw: number, hh: number, hd: number,
    mass: number,
  ): RAPIER.RigidBody {
    const bodyDesc = RAPIER.RigidBodyDesc.dynamic()
      .setTranslation(x, y, z)
      .setLinearDamping(0.5)
      .setAngularDamping(2.0);
    const body = this.world.createRigidBody(bodyDesc);
    const collDesc = RAPIER.ColliderDesc.cuboid(hw, hh, hd)
      .setMass(mass)
      .setFriction(0.8)
      .setRestitution(0.1);
    this.world.createCollider(collDesc, body);
    return body;
  }

  createCharacterController(offset: number): RAPIER.KinematicCharacterController {
    return this.world.createCharacterController(offset);
  }

  createKinematicCapsule(
    x: number, y: number, z: number,
    radius: number, halfHeight: number,
  ): RAPIER.RigidBody {
    const bodyDesc = RAPIER.RigidBodyDesc.kinematicPositionBased()
      .setTranslation(x, y, z);
    const body = this.world.createRigidBody(bodyDesc);
    const collDesc = RAPIER.ColliderDesc.capsule(halfHeight, radius)
      .setActiveEvents(RAPIER.ActiveEvents.COLLISION_EVENTS);
    this.world.createCollider(collDesc, body);
    return body;
  }

  raycast(
    origin: Vector3,
    dir: Vector3,
    maxDist: number,
    excludeBody?: RAPIER.RigidBody,
  ): { hit: boolean; dist: number; normal: Vector3 } {
    const ray = new RAPIER.Ray(
      { x: origin.x, y: origin.y, z: origin.z },
      { x: dir.x, y: dir.y, z: dir.z },
    );
    const hit = this.world.castRay(ray, maxDist, true, undefined, undefined, undefined, excludeBody);
    if (!hit) return { hit: false, dist: maxDist, normal: new Vector3(0, 1, 0) };
    const normal = new Vector3(0, 1, 0);
    return { hit: true, dist: hit.timeOfImpact, normal };
  }

  getGround(x: number, z: number, startY = 100): number {
    const result = this.raycast(
      new Vector3(x, startY, z),
      new Vector3(0, -1, 0),
      startY + 10,
    );
    return result.hit ? startY - result.dist : 0;
  }
}
