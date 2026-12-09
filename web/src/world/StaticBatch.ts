import {
  BufferAttribute,
  BufferGeometry,
  Color,
  Group,
  Material,
  Mesh,
} from 'three';

/**
 * Merges thousands of static pieces (buildings, windows, roads, trees) into a handful of
 * meshes per spatial chunk. Each piece is baked into the chunk's vertex buffer with a vertex
 * color, so the whole city renders with a few hundred draw calls instead of tens of
 * thousands, while per-chunk frustum culling still skips everything off screen.
 */
export type BatchKind = 'solid' | 'flat' | 'lamp';

interface Acc {
  pos: number[];
  nor: number[];
  col: number[];
  idx: number[];
  vertexCount: number;
}

const SHADOWS: Record<BatchKind, { cast: boolean; receive: boolean }> = {
  solid: { cast: true, receive: true },
  flat: { cast: false, receive: true },
  lamp: { cast: false, receive: false },
};

export class StaticBatch {
  private accs = new Map<string, Acc>();
  private colors = new Map<number, Color>();

  constructor(
    private group: Group,
    private chunkSize: number,
    private origin: number,
    private materials: Record<BatchKind, Material>,
  ) {}

  /**
   * Bakes `template` (an indexed geometry with position + normal) into the batch,
   * scaled by (sx, sy, sz), rotated around Y by `rotY`, moved to (x, y, z).
   */
  add(
    kind: BatchKind,
    template: BufferGeometry,
    x: number, y: number, z: number,
    sx: number, sy: number, sz: number,
    rotY: number,
    colorHex: number,
  ) {
    const acc = this.accFor(kind, x, z);
    const tp = template.getAttribute('position');
    const tn = template.getAttribute('normal');
    const ti = template.getIndex();
    if (!ti) throw new Error('StaticBatch needs indexed templates');

    let c = this.colors.get(colorHex);
    if (!c) {
      c = new Color(colorHex); // converts to the linear working space, like a material color
      this.colors.set(colorHex, c);
    }

    const cos = Math.cos(rotY);
    const sin = Math.sin(rotY);
    const base = acc.vertexCount;

    for (let i = 0; i < tp.count; i++) {
      const px = tp.getX(i) * sx;
      const py = tp.getY(i) * sy;
      const pz = tp.getZ(i) * sz;
      acc.pos.push(px * cos + pz * sin + x, py + y, -px * sin + pz * cos + z);

      // Inverse-transpose of a scale keeps normals right on non-uniformly scaled pieces.
      let nx = tn.getX(i) / sx;
      const ny = tn.getY(i) / sy;
      let nz = tn.getZ(i) / sz;
      const len = Math.hypot(nx, ny, nz) || 1;
      nx /= len;
      nz /= len;
      acc.nor.push(nx * cos + nz * sin, ny / len, -nx * sin + nz * cos);

      acc.col.push(c.r, c.g, c.b);
    }
    for (let i = 0; i < ti.count; i++) acc.idx.push(base + ti.getX(i));
    acc.vertexCount += tp.count;
  }

  /** Builds one mesh per (chunk, kind) and adds it to the group. Call once, after all add()s. */
  finalize(): { meshes: number; vertices: number; triangles: number } {
    let meshes = 0;
    let vertices = 0;
    let triangles = 0;

    for (const [key, acc] of this.accs) {
      const kind = key.split('|')[0] as BatchKind;
      const geo = new BufferGeometry();
      geo.setAttribute('position', new BufferAttribute(new Float32Array(acc.pos), 3));
      geo.setAttribute('normal', new BufferAttribute(new Float32Array(acc.nor), 3));
      geo.setAttribute('color', new BufferAttribute(new Float32Array(acc.col), 3));
      geo.setIndex(new BufferAttribute(new Uint32Array(acc.idx), 1));
      geo.computeBoundingBox();
      geo.computeBoundingSphere();

      const mesh = new Mesh(geo, this.materials[kind]);
      mesh.castShadow = SHADOWS[kind].cast;
      mesh.receiveShadow = SHADOWS[kind].receive;
      mesh.matrixAutoUpdate = false;
      this.group.add(mesh);

      meshes++;
      vertices += acc.vertexCount;
      triangles += acc.idx.length / 3;
    }

    this.accs.clear();
    return { meshes, vertices, triangles };
  }

  private accFor(kind: BatchKind, x: number, z: number): Acc {
    const cx = Math.floor((x - this.origin) / this.chunkSize);
    const cz = Math.floor((z - this.origin) / this.chunkSize);
    const key = `${kind}|${cx}|${cz}`;
    let acc = this.accs.get(key);
    if (!acc) {
      acc = { pos: [], nor: [], col: [], idx: [], vertexCount: 0 };
      this.accs.set(key, acc);
    }
    return acc;
  }
}
