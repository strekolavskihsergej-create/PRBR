import {
  MathUtils,
  PerspectiveCamera,
  Spherical,
  Vector3,
} from 'three';
import {
  CAM_DIST_FOOT,
  CAM_DIST_VEHICLE,
  CAM_HEIGHT,
  CAM_LAG,
} from '../constants';
import type { Input } from '../input/Input';
import type { Player } from '../entities/Player';

export class Camera {
  private cam: PerspectiveCamera;
  private player: Player;
  private input: Input;

  private spherical = new Spherical(CAM_DIST_FOOT, Math.PI / 3, 0);
  private targetPos = new Vector3();
  private currentPos = new Vector3();
  private _offset = new Vector3();
  private _lookAt = new Vector3();

  constructor(cam: PerspectiveCamera, player: Player, input: Input) {
    this.cam = cam;
    this.player = player;
    this.input = input;
    this.currentPos.copy(player.position).add(new Vector3(0, CAM_HEIGHT, CAM_DIST_FOOT));
  }

  update(dt: number) {
    const inVehicle = this.player.isInVehicle;
    const targetDist = inVehicle ? CAM_DIST_VEHICLE : CAM_DIST_FOOT;

    // Sync yaw from input
    this.spherical.theta = this.input.getCameraYaw() + Math.PI;

    // Smooth distance
    this.spherical.radius = MathUtils.lerp(this.spherical.radius, targetDist, dt * 4);
    this.spherical.phi = MathUtils.clamp(this.spherical.phi, 0.3, 1.5);

    // Target = player + height offset
    this.targetPos.copy(this.player.position);
    this.targetPos.y += inVehicle ? 1.5 : 1.0;

    // Camera position from spherical
    this._offset.setFromSpherical(this.spherical);
    const desired = this.targetPos.clone().add(this._offset);

    // Smooth follow
    this.currentPos.lerp(desired, Math.min(1, CAM_LAG * dt));

    this.cam.position.copy(this.currentPos);
    this._lookAt.copy(this.targetPos);
    this.cam.lookAt(this._lookAt);
  }

  /** Sync camera yaw to input (called after input flush) */
  syncYaw() {
    this.spherical.theta = this.input.getCameraYaw() + Math.PI;
  }
}
