import { AmbientLight, Color, DirectionalLight, FogExp2, HemisphereLight, type Scene, Vector3 } from 'three';

function lerp(a: number, b: number, t: number): number { return a + (b - a) * t; }
type RGB = [number, number, number];
function lerpRGB(a: RGB, b: RGB, t: number): RGB {
  return [lerp(a[0], b[0], t), lerp(a[1], b[1], t), lerp(a[2], b[2], t)];
}

interface Phase {
  t: number;
  sunRGB: RGB; sunInt: number;
  ambInt: number;
  fogRGB: RGB; fogDensity: number;
}

const PHASES: Phase[] = [
  { t: 0.00, sunRGB: [0.05,0.05,0.18], sunInt: 0.05, ambInt: 0.12, fogRGB: [0.01,0.01,0.06], fogDensity: 0.0020 },
  { t: 0.22, sunRGB: [0.05,0.05,0.18], sunInt: 0.05, ambInt: 0.12, fogRGB: [0.02,0.02,0.07], fogDensity: 0.0018 },
  { t: 0.25, sunRGB: [1.0,0.5,0.2],    sunInt: 0.5,  ambInt: 0.3,  fogRGB: [0.5,0.25,0.12],  fogDensity: 0.0015 },
  { t: 0.33, sunRGB: [1.0,0.9,0.65],   sunInt: 1.0,  ambInt: 0.5,  fogRGB: [0.45,0.5,0.6],   fogDensity: 0.0012 },
  { t: 0.50, sunRGB: [1.0,0.98,0.95],  sunInt: 1.4,  ambInt: 0.6,  fogRGB: [0.5,0.58,0.68],  fogDensity: 0.0010 },
  { t: 0.67, sunRGB: [1.0,0.85,0.5],   sunInt: 1.0,  ambInt: 0.5,  fogRGB: [0.5,0.4,0.3],    fogDensity: 0.0012 },
  { t: 0.75, sunRGB: [1.0,0.35,0.08],  sunInt: 0.5,  ambInt: 0.28, fogRGB: [0.45,0.18,0.08],  fogDensity: 0.0015 },
  { t: 0.83, sunRGB: [0.1,0.05,0.2],   sunInt: 0.08, ambInt: 0.14, fogRGB: [0.03,0.03,0.08],  fogDensity: 0.0018 },
  { t: 1.00, sunRGB: [0.05,0.05,0.18], sunInt: 0.05, ambInt: 0.12, fogRGB: [0.01,0.01,0.06],  fogDensity: 0.0020 },
];

// Three r155+ dropped legacy lighting: the same intensity numbers are ~PI times dimmer than they used to be.
const LIGHT_SCALE = Math.PI;

const SHADOW_RANGE = 150; // half-size (m) of the shadow box around the player
const SHADOW_DISTANCE = 300; // sun distance from the focus point
const SHADOW_MAP = 2048;

export class DayNight {
  timeOfDay = 0.35;
  private sun: DirectionalLight;
  private ambient: AmbientLight;
  private hemi: HemisphereLight;
  private readonly DAY_LENGTH = 480;
  private readonly focus = new Vector3();
  private readonly sunDir = new Vector3();
  private readonly axisX = new Vector3();
  private readonly axisY = new Vector3();
  private readonly fogColor = new Color();
  private fog: FogExp2;
  private bg = new Color();
  /** Set by Weather: sun dimming (1 = clear), fog thickening (1 = clear), grey tint (0 = none), lightning flash (0..1). */
  weatherLook = { sun: 1, fog: 1, gray: 0, flash: 0 };

  constructor(scene: Scene) {

    this.ambient = new AmbientLight(0x445566, 0.5 * LIGHT_SCALE);
    scene.add(this.ambient);

    this.hemi = new HemisphereLight(0x6688cc, 0x334422, 0.4 * LIGHT_SCALE);
    scene.add(this.hemi);

    this.sun = new DirectionalLight(0xfff4e0, 1.4 * LIGHT_SCALE);
    this.sun.castShadow = true;
    this.sun.shadow.mapSize.width = SHADOW_MAP;
    this.sun.shadow.mapSize.height = SHADOW_MAP;
    // The shadow box follows the player (see followShadow): a small box keeps shadows sharp
    // and means the shadow pass only draws the few chunks around the player.
    this.sun.shadow.camera.near = 10;
    this.sun.shadow.camera.far = 700;
    this.sun.shadow.camera.left = -SHADOW_RANGE;
    this.sun.shadow.camera.right = SHADOW_RANGE;
    this.sun.shadow.camera.top = SHADOW_RANGE;
    this.sun.shadow.camera.bottom = -SHADOW_RANGE;
    this.sun.shadow.bias = -0.0015;
    this.sun.shadow.normalBias = 0.05;
    scene.add(this.sun);
    scene.add(this.sun.target);

    this.fog = new FogExp2(0xffffff, 0.001);
    scene.fog = this.fog;
    scene.background = this.bg;

    this.applyLighting();
  }

  /** @param focus world point (usually the player) the shadow box is centred on. */
  update(dt: number, focus?: Vector3): void {
    this.timeOfDay = (this.timeOfDay + dt / this.DAY_LENGTH) % 1;
    if (focus) this.focus.copy(focus);
    this.applyLighting();
  }

  getHour(): number { return this.timeOfDay * 24; }

  getTimeString(): string {
    const h = this.getHour();
    const hh = Math.floor(h);
    const mm = Math.floor((h % 1) * 60);
    return `${hh.toString().padStart(2, '0')}:${mm.toString().padStart(2, '0')}`;
  }

  isNight(): boolean { const h = this.getHour(); return h < 6 || h > 20; }

  private applyLighting(): void {
    const t = this.timeOfDay;
    let prev = PHASES[PHASES.length - 2];
    let next = PHASES[PHASES.length - 1];
    for (let i = 0; i < PHASES.length - 1; i++) {
      if (t >= PHASES[i].t && t <= PHASES[i + 1].t) {
        prev = PHASES[i]; next = PHASES[i + 1]; break;
      }
    }
    const span = next.t - prev.t || 1;
    const f = Math.max(0, Math.min(1, (t - prev.t) / span));

    const sc = lerpRGB(prev.sunRGB, next.sunRGB, f);
    this.sun.color.setRGB(sc[0], sc[1], sc[2]);
    const wl = this.weatherLook;
    this.sun.intensity = lerp(prev.sunInt, next.sunInt, f) * wl.sun * LIGHT_SCALE;
    const ambInt = lerp(prev.ambInt, next.ambInt, f);
    // Overcast skies light the shade more evenly, so ambient dims less than the sun.
    this.ambient.intensity = (ambInt * (0.55 + 0.45 * wl.sun) + wl.flash * 0.9) * LIGHT_SCALE;

    // Neutral and bright by day, deep blue at night, so shaded walls don't turn navy at noon.
    const day = Math.min(1, Math.max(0, (ambInt - 0.12) / 0.48));
    const amb = lerpRGB([0.14, 0.17, 0.36], [0.78, 0.8, 0.86], day);
    this.ambient.color.setRGB(amb[0], amb[1], amb[2]);
    const sky = lerpRGB([0.1, 0.14, 0.3], [0.75, 0.85, 1.0], day);
    const ground = lerpRGB([0.03, 0.03, 0.05], [0.42, 0.38, 0.32], day);
    this.hemi.color.setRGB(sky[0], sky[1], sky[2]);
    this.hemi.groundColor.setRGB(ground[0], ground[1], ground[2]);
    this.hemi.intensity = lerp(0.12, 0.6, day) * LIGHT_SCALE;

    const fcRaw = lerpRGB(prev.fogRGB, next.fogRGB, f);
    // Rain / fog wash the sky out to a grey that follows the time of day's brightness.
    const lum = (fcRaw[0] + fcRaw[1] + fcRaw[2]) / 3;
    const fc = lerpRGB(fcRaw, [lum * 0.9 + wl.flash, lum * 0.95 + wl.flash, lum * 1.0 + wl.flash], wl.gray);
    const fd = lerp(prev.fogDensity, next.fogDensity, f) * wl.fog;
    this.fogColor.setRGB(fc[0], fc[1], fc[2]);
    this.fog.color.copy(this.fogColor);
    this.fog.density = fd;
    this.bg.setRGB(fc[0] * 0.72, fc[1] * 0.80, fc[2] * 0.90);

    const sunAngle = (t - 0.25) * Math.PI * 2;
    const sunH = Math.max(5, Math.sin((t - 0.25) * Math.PI) * 500);
    this.sunDir.set(Math.sin(sunAngle) * 400, sunH, Math.cos(sunAngle) * 300).normalize();
    this.followShadow();
  }

  /**
   * Centres the shadow box on the focus point, snapped to whole shadow-map texels in light
   * space so shadow edges don't crawl while the player moves.
   */
  private followShadow(): void {
    const dir = this.sunDir;
    const x = this.axisX.set(0, 1, 0).cross(dir).normalize();
    const y = this.axisY.copy(dir).cross(x);
    const texel = (SHADOW_RANGE * 2) / SHADOW_MAP;

    const f = this.focus;
    const sx = Math.round(f.dot(x) / texel) * texel;
    const sy = Math.round(f.dot(y) / texel) * texel;
    const sz = f.dot(dir);

    const tx = x.x * sx + y.x * sy + dir.x * sz;
    const ty = x.y * sx + y.y * sy + dir.y * sz;
    const tz = x.z * sx + y.z * sy + dir.z * sz;
    this.sun.target.position.set(tx, ty, tz);
    this.sun.position.set(tx + dir.x * SHADOW_DISTANCE, ty + dir.y * SHADOW_DISTANCE, tz + dir.z * SHADOW_DISTANCE);
    this.sun.target.updateWorldMatrix(false, false);
  }
}
