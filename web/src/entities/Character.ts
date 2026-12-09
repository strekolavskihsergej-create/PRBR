import {
  AnimationAction,
  AnimationMixer,
  Box3,
  Group,
  LoopOnce,
  Mesh,
  type Object3D,
  Vector3,
} from 'three';
import { cloneModel, getClips } from '../assets/Models';

/** Kenney "Blocky Characters": 18 skins, same skeleton and animations. */
export const CHARACTER_MODELS = 'abcdefghijklmnopqr'
  .split('')
  .map((c) => `characters/character-${c}.glb`);

/** A stable skin for a seed (a username, an index...). */
export function characterModelFor(seed: string | number): string {
  let h = 0;
  const str = String(seed);
  for (let i = 0; i < str.length; i++) h = (h * 31 + str.charCodeAt(i)) >>> 0;
  return CHARACTER_MODELS[h % CHARACTER_MODELS.length];
}

// Ground speed (m/s) each clip covers at timeScale 1, measured from the clips' leg swing.
const WALK_SPEED = 2.5;
const RUN_SPEED = 4.8;

/**
 * An animated person built from a preloaded GLB. `root` has its feet at y=0 and the model faces +Z,
 * so set `root.rotation.y = atan2(dirX, dirZ)` to turn it toward a direction.
 */
export class Character {
  readonly root = new Group();
  readonly meshes: Mesh[] = [];
  private mixer: AnimationMixer;
  private actions = new Map<string, AnimationAction>();
  private current: AnimationAction | null = null;
  private currentName = '';
  private locked = false;

  private constructor(model: Object3D, modelPath: string, height: number) {
    this.root.add(model);
    model.traverse((o) => {
      if (o instanceof Mesh) {
        o.castShadow = true;
        this.meshes.push(o);
      }
    });

    // Scale to the requested height with the feet on the ground.
    this.root.updateWorldMatrix(true, true);
    const box = new Box3().setFromObject(model);
    const size = box.getSize(new Vector3());
    const s = height / size.y;
    model.scale.setScalar(s);
    model.position.y = -box.min.y * s;

    this.mixer = new AnimationMixer(model);
    for (const clip of getClips(modelPath)) this.actions.set(clip.name, this.mixer.clipAction(clip));
    this.play('idle');
  }

  /** null when the model isn't loaded, so callers can fall back to a simple mesh. */
  static create(modelPath: string, height = 1.8): Character | null {
    const model = cloneModel(modelPath);
    return model ? new Character(model, modelPath, height) : null;
  }

  /** Cross-fades to a looping clip (no-op if it's already playing). */
  play(name: string, timeScale = 1, fade = 0.2) {
    if (this.locked) return;
    const next = this.actions.get(name);
    if (!next) return;
    next.timeScale = timeScale;
    if (name === this.currentName) return;

    next.reset().setEffectiveWeight(1).fadeIn(fade).play();
    this.current?.fadeOut(fade);
    this.current = next;
    this.currentName = name;
  }

  /** Plays a clip once and holds its last frame (e.g. 'die'); further play() calls are ignored. */
  playOnce(name: string, fade = 0.1) {
    const next = this.actions.get(name);
    if (!next) return;
    next.setLoop(LoopOnce, 1);
    next.clampWhenFinished = true;
    next.reset().setEffectiveWeight(1).fadeIn(fade).play();
    this.current?.fadeOut(fade);
    this.current = next;
    this.currentName = name;
    this.locked = true;
  }

  /** Picks idle / walk / run and the playback rate from the ground speed in m/s. */
  locomote(speed: number) {
    if (speed < 0.25) this.play('idle');
    else if (speed < 3) this.play('walk', clamp(speed / WALK_SPEED, 0.4, 1.6));
    else this.play('sprint', clamp(speed / RUN_SPEED, 0.7, 2.4));
  }

  update(dt: number) {
    this.mixer.update(dt);
  }
}

function clamp(v: number, lo: number, hi: number): number {
  return Math.min(hi, Math.max(lo, v));
}
