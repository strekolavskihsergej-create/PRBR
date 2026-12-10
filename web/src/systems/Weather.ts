import { BufferAttribute, BufferGeometry, LineBasicMaterial, LineSegments, type PerspectiveCamera, type Scene } from 'three';
import type { DayNight } from './DayNight';
import type { AudioSystem } from './Audio';

export type WeatherId = 'clear' | 'cloudy' | 'rain' | 'storm' | 'fog';

interface Look {
  /** Rain amount 0..1. */
  rain: number;
  sun: number;
  fog: number;
  gray: number;
}

const LOOKS: Record<WeatherId, Look> = {
  clear:  { rain: 0,    sun: 1.0,  fog: 1,   gray: 0 },
  cloudy: { rain: 0,    sun: 0.65, fog: 1.3, gray: 0.35 },
  rain:   { rain: 0.65, sun: 0.45, fog: 2.0, gray: 0.7 },
  storm:  { rain: 1,    sun: 0.3,  fog: 2.6, gray: 0.85 },
  fog:    { rain: 0,    sun: 0.6,  fog: 4.5, gray: 0.8 },
};

export const WEATHER_LABEL: Record<WeatherId, string> = {
  clear: '☀️', cloudy: '☁️', rain: '🌧', storm: '⛈', fog: '🌫',
};

/** Weighted draw, same weights for everyone. */
const TABLE: Array<[WeatherId, number]> = [['clear', 40], ['cloudy', 20], ['rain', 20], ['fog', 8], ['storm', 12]];
const SLOT_SECONDS = 180;

const DROPS = 1400;
const BOX_XZ = 45;
const BOX_Y = 28;
const FALL_SPEED = 32;
const DROP_LEN = 1.1;

function rand(seed: number): number {
  return Math.abs(Math.sin(seed * 12.9898 + 78.233) * 43758.5453) % 1;
}

/** The weather of a given 3-minute slot of wall-clock time: every client computes the same one. */
export function weatherForSlot(slot: number): WeatherId {
  const total = TABLE.reduce((a, [, w]) => a + w, 0);
  let r = rand(slot) * total;
  for (const [id, w] of TABLE) {
    if ((r -= w) < 0) return id;
  }
  return 'clear';
}

export class Weather {
  current: WeatherId = 'clear';
  private forced: WeatherId | null = null;
  private look: Look = { ...LOOKS.clear };
  private rain: LineSegments;
  private pos: Float32Array;
  private drops: Float32Array; // x,y,z offsets in the box around the camera
  private lightning = 0;
  private nextBolt = 8;
  private lastRainLevel = -1;

  constructor(
    scene: Scene,
    private camera: PerspectiveCamera,
    private dayNight: DayNight,
    private audio: AudioSystem,
  ) {
    this.drops = new Float32Array(DROPS * 3);
    for (let i = 0; i < DROPS; i++) {
      this.drops[i * 3] = (Math.random() - 0.5) * BOX_XZ * 2;
      this.drops[i * 3 + 1] = Math.random() * BOX_Y;
      this.drops[i * 3 + 2] = (Math.random() - 0.5) * BOX_XZ * 2;
    }
    this.pos = new Float32Array(DROPS * 6);
    const geo = new BufferGeometry();
    geo.setAttribute('position', new BufferAttribute(this.pos, 3));
    geo.setDrawRange(0, 0);
    const mat = new LineBasicMaterial({ color: 0xb8c8e0, transparent: true, opacity: 0.5, fog: false, depthWrite: false });
    this.rain = new LineSegments(geo, mat);
    this.rain.frustumCulled = false;
    this.rain.visible = false;
    scene.add(this.rain);
    this.current = this.pick();
    this.look = { ...LOOKS[this.current] };
  }

  /** Pin the weather (debug / future admin tools); null goes back to the shared schedule. */
  force(id: WeatherId | null): void { this.forced = id; }

  private pick(): WeatherId {
    return this.forced ?? weatherForSlot(Math.floor(Date.now() / 1000 / SLOT_SECONDS));
  }

  update(dt: number): void {
    this.current = this.pick();
    const target = LOOKS[this.current];
    // Ease towards the target look (~10 s transitions)
    const k = 1 - Math.exp(-dt * 0.35);
    const l = this.look;
    l.rain += (target.rain - l.rain) * k;
    l.sun  += (target.sun  - l.sun)  * k;
    l.fog  += (target.fog  - l.fog)  * k;
    l.gray += (target.gray - l.gray) * k;

    // Lightning: only in storms
    this.lightning = Math.max(0, this.lightning - dt * 3.5);
    if (this.current === 'storm') {
      this.nextBolt -= dt;
      if (this.nextBolt <= 0) {
        this.lightning = 1;
        this.nextBolt = 6 + Math.random() * 14;
        setTimeout(() => this.audio.playThunder(), 400 + Math.random() * 1500);
      }
    }
    const flash = Math.max(0, this.lightning) ** 2 * 0.5;
    this.dayNight.weatherLook = { sun: l.sun, fog: l.fog, gray: l.gray, flash };

    // Rain streaks follow the camera
    const n = Math.round(DROPS * Math.min(1, l.rain));
    this.rain.visible = n > 20;
    if (this.rain.visible) {
      const cx = this.camera.position.x, cy = this.camera.position.y, cz = this.camera.position.z;
      const slant = 0.12 + l.rain * 0.1;
      for (let i = 0; i < n; i++) {
        const o = i * 3;
        this.drops[o + 1] -= FALL_SPEED * dt;
        this.drops[o] -= FALL_SPEED * slant * dt;
        if (this.drops[o + 1] < -4) {
          this.drops[o + 1] += BOX_Y;
          this.drops[o] = (Math.random() - 0.5) * BOX_XZ * 2;
          this.drops[o + 2] = (Math.random() - 0.5) * BOX_XZ * 2;
        }
        // wrap horizontally around the camera so the box moves with it
        let dx = this.drops[o], dz = this.drops[o + 2];
        if (dx < -BOX_XZ) dx += BOX_XZ * 2;
        this.drops[o] = dx;
        const wx = cx + dx, wy = cy - 4 + this.drops[o + 1], wz = cz + dz;
        const p = i * 6;
        this.pos[p] = wx; this.pos[p + 1] = wy; this.pos[p + 2] = wz;
        this.pos[p + 3] = wx + DROP_LEN * slant; this.pos[p + 4] = wy + DROP_LEN; this.pos[p + 5] = wz;
      }
      const geo = this.rain.geometry;
      geo.setDrawRange(0, n * 2);
      (geo.getAttribute('position') as BufferAttribute).needsUpdate = true;
    }
    // Sound level only changes in steps to avoid spamming the audio graph
    const level = Math.round(l.rain * 10) / 10;
    if (level !== this.lastRainLevel) {
      this.lastRainLevel = level;
      this.audio.setRain(level);
    }
  }
}
