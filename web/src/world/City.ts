import {
  BoxGeometry,
  CylinderGeometry,
  Group,
  Mesh,
  MeshLambertMaterial,
  PlaneGeometry,
  Scene,
  Vector3,
} from 'three';
import { Physics } from '../physics/Physics';
import { BLOCK_SIZE, ROAD_WIDTH, SIDEWALK_WIDTH, WORLD_SIZE } from '../constants';

type BlockType = 'residential' | 'industrial' | 'downtown' | 'park' | 'market';

interface BuildingSpec {
  x: number; z: number;
  w: number; d: number; h: number;
  color: number;
}

const PALETTE = {
  road: 0x333340,
  sidewalk: 0x888888,
  ground: 0x4a6741,
  residential: [0xb8c0c8, 0xc8c0b0, 0xb0b8c0, 0xd0c8b8, 0xb8b0a8],
  industrial: [0x888070, 0x907868, 0x786860],
  downtown: [0x8090a8, 0x9098b0, 0xa0a8b8, 0x788898],
  park: 0x4a7a40,
  roof: [0x606870, 0x505860, 0x485058],
  tree: 0x2e6a2e,
  trunk: 0x7a5a3a,
  road_line: 0xf0e060,
  car_body: [0xcc3333, 0x3355cc, 0x44aa44, 0xddaa22, 0xaaaaaa, 0x222222, 0xdd6622],
};

function rand(seed: number, min = 0, max = 1): number {
  const x = Math.sin(seed) * 43758.5453123;
  return min + (x - Math.floor(x)) * (max - min);
}

function randInt(seed: number, min: number, max: number): number {
  return Math.floor(rand(seed, min, max + 0.999));
}

function pickColor(arr: number[], seed: number): number {
  return arr[Math.floor(rand(seed, 0, arr.length))];
}

export class City {
  private scene: Scene;
  private physics: Physics;
  private group = new Group();
  private buildings: BuildingSpec[] = [];
  private counter = 0;

  constructor(scene: Scene, physics: Physics) {
    this.scene = scene;
    this.physics = physics;
  }

  async build() {
    this.scene.add(this.group);
    this.buildGround();
    this.buildRoads();
    this.buildBlocks();
    this.buildProps();
    this.addPhysicsGround();
    console.log('[City] Built', this.buildings.length, 'buildings');
  }

  private buildGround() {
    const geo = new PlaneGeometry(WORLD_SIZE * 2, WORLD_SIZE * 2);
    const mat = new MeshLambertMaterial({ color: PALETTE.ground });
    const mesh = new Mesh(geo, mat);
    mesh.rotation.x = -Math.PI / 2;
    mesh.receiveShadow = true;
    this.group.add(mesh);
  }

  private addPhysicsGround() {
    this.physics.createStaticBox(0, -0.5, 0, WORLD_SIZE, 0.5, WORLD_SIZE);
  }

  private buildRoads() {
    const half = WORLD_SIZE / 2;
    const roadMat = new MeshLambertMaterial({ color: PALETTE.road });
    const sideMat = new MeshLambertMaterial({ color: PALETTE.sidewalk });
    const lineMat = new MeshLambertMaterial({ color: PALETTE.road_line });

    const cell = BLOCK_SIZE + ROAD_WIDTH;
    const cols = Math.floor(WORLD_SIZE / cell);
    const rows = Math.floor(WORLD_SIZE / cell);

    for (let r = 0; r <= rows; r++) {
      const z = -half + r * cell;
      const roadGeo = new BoxGeometry(WORLD_SIZE, 0.08, ROAD_WIDTH);
      const road = new Mesh(roadGeo, roadMat);
      road.position.set(0, 0.04, z);
      road.receiveShadow = true;
      this.group.add(road);

      // Center dashed line
      for (let i = 0; i < 20; i++) {
        const lineGeo = new BoxGeometry(4, 0.09, 0.3);
        const line = new Mesh(lineGeo, lineMat);
        line.position.set(-half + i * (WORLD_SIZE / 20) + WORLD_SIZE / 40, 0.05, z);
        this.group.add(line);
      }
    }

    for (let c = 0; c <= cols; c++) {
      const x = -half + c * cell;
      const roadGeo = new BoxGeometry(ROAD_WIDTH, 0.08, WORLD_SIZE);
      const road = new Mesh(roadGeo, roadMat);
      road.position.set(x, 0.04, 0);
      road.receiveShadow = true;
      this.group.add(road);
    }

    // Sidewalks
    for (let r = 0; r <= rows; r++) {
      const z = -half + r * cell;
      for (const side of [-1, 1]) {
        const sw = new BoxGeometry(WORLD_SIZE, 0.12, SIDEWALK_WIDTH);
        const swm = new Mesh(sw, sideMat);
        swm.position.set(0, 0.06, z + side * (ROAD_WIDTH / 2 + SIDEWALK_WIDTH / 2));
        this.group.add(swm);
      }
    }
    for (let c = 0; c <= cols; c++) {
      const x = -half + c * cell;
      for (const side of [-1, 1]) {
        const sw = new BoxGeometry(SIDEWALK_WIDTH, 0.12, WORLD_SIZE);
        const swm = new Mesh(sw, sideMat);
        swm.position.set(x + side * (ROAD_WIDTH / 2 + SIDEWALK_WIDTH / 2), 0.06, 0);
        this.group.add(swm);
      }
    }

    // Physics for roads (ground level)
    const cell2 = BLOCK_SIZE + ROAD_WIDTH;
    for (let r = 0; r <= rows; r++) {
      const z = -half + r * cell2;
      this.physics.createStaticBox(0, 0.04, z, WORLD_SIZE / 2, 0.04, ROAD_WIDTH / 2);
    }
    for (let c = 0; c <= cols; c++) {
      const x = -half + c * cell2;
      this.physics.createStaticBox(x, 0.04, 0, ROAD_WIDTH / 2, 0.04, WORLD_SIZE / 2);
    }
  }

  private buildBlocks() {
    const half = WORLD_SIZE / 2;
    const cell = BLOCK_SIZE + ROAD_WIDTH;
    const cols = Math.floor(WORLD_SIZE / cell);
    const rows = Math.floor(WORLD_SIZE / cell);

    for (let r = 0; r < rows; r++) {
      for (let c = 0; c < cols; c++) {
        const bx = -half + c * cell + ROAD_WIDTH / 2 + BLOCK_SIZE / 2;
        const bz = -half + r * cell + ROAD_WIDTH / 2 + BLOCK_SIZE / 2;
        const blockSeed = r * 1000 + c;
        const type = this.getBlockType(r, c, rows, cols);
        this.buildBlock(bx, bz, type, blockSeed);
      }
    }
  }

  private getBlockType(r: number, c: number, rows: number, cols: number): BlockType {
    const cr = rows / 2; const cc = cols / 2;
    const dist = Math.abs(r - cr) + Math.abs(c - cc);
    if (dist < 2) return 'downtown';
    if (r === 1 || (r === rows - 2 && c < cols / 2)) return 'industrial';
    const s = rand(r * 7 + c * 13, 0, 1);
    if (s < 0.1) return 'park';
    if (s < 0.15) return 'market';
    return 'residential';
  }

  private buildBlock(cx: number, cz: number, type: BlockType, seed: number) {
    const bHalf = BLOCK_SIZE / 2 - 2;

    if (type === 'park') {
      this.buildPark(cx, cz, seed);
      return;
    }

    const configs: Array<{ ox: number; oz: number; axis: 'x' | 'z' }> = [
      { ox: 0, oz: -bHalf + 5, axis: 'x' },
      { ox: 0, oz: bHalf - 5, axis: 'x' },
      { ox: -bHalf + 5, oz: 0, axis: 'z' },
      { ox: bHalf - 5, oz: 0, axis: 'z' },
    ];

    for (let i = 0; i < configs.length; i++) {
      const cfg = configs[i];
      const bs = seed * 100 + i * 17;
      const count = randInt(bs, 2, 5);
      const faceW = cfg.axis === 'x' ? BLOCK_SIZE : 10;

      for (let j = 0; j < count; j++) {
        const jSeed = bs + j * 37;
        const bw = type === 'downtown'
          ? rand(jSeed, 15, 28)
          : rand(jSeed, 10, 22);
        const bd = type === 'downtown' ? rand(jSeed + 1, 10, 18) : rand(jSeed + 1, 8, 15);
        const bh = type === 'downtown'
          ? rand(jSeed + 2, 15, 45)
          : type === 'residential'
          ? rand(jSeed + 2, 8, 20)
          : rand(jSeed + 2, 5, 12);

        const spread = faceW / count;
        let bx = cx + cfg.ox;
        let bz = cz + cfg.oz;
        if (cfg.axis === 'x') {
          bx = cx + (-faceW / 2 + (j + 0.5) * spread);
        } else {
          bz = cz + (-faceW / 2 + (j + 0.5) * spread);
        }

        const colors =
          type === 'downtown' ? PALETTE.downtown
          : type === 'industrial' ? PALETTE.industrial
          : PALETTE.residential;
        const color = pickColor(colors, jSeed + 3);

        this.addBuilding(bx, bz, bw, bd, bh, color, seed + j);
      }
    }
  }

  private addBuilding(x: number, z: number, w: number, d: number, h: number, color: number, seed: number) {
    const mat = new MeshLambertMaterial({ color });
    const geo = new BoxGeometry(w, h, d);
    const mesh = new Mesh(geo, mat);
    mesh.position.set(x, h / 2, z);
    mesh.castShadow = true;
    mesh.receiveShadow = true;
    this.group.add(mesh);

    // Roof
    const roofColor = pickColor(PALETTE.roof, seed + 100);
    const roofMat = new MeshLambertMaterial({ color: roofColor });
    const roofGeo = new BoxGeometry(w + 0.4, 0.5, d + 0.4);
    const roof = new Mesh(roofGeo, roofMat);
    roof.position.set(x, h + 0.25, z);
    this.group.add(roof);

    // Windows
    this.addWindows(x, z, w, d, h, seed);

    // Physics
    this.physics.createStaticBox(x, h / 2, z, w / 2, h / 2, d / 2);

    this.buildings.push({ x, z, w, d, h, color });
    this.counter++;
  }

  private addWindows(bx: number, bz: number, w: number, d: number, h: number, seed: number) {
    const floors = Math.floor(h / 3);
    const colsX = Math.floor(w / 2.5);
    const colsZ = Math.floor(d / 2.5);

    const winMat = new MeshLambertMaterial({
      color: rand(seed, 0, 1) > 0.3 ? 0xffff88 : 0x2244aa,
    });
    const winGeo = new BoxGeometry(0.8, 1.0, 0.1);

    for (let f = 0; f < floors; f++) {
      const wy = (f + 0.5) * (h / floors) + 0.5;

      // Front/back
      for (let col = 0; col < colsX; col++) {
        const wx = bx + (-w / 2 + (col + 0.5) * (w / colsX));
        const wseed = seed + f * 100 + col;
        if (rand(wseed, 0, 1) > 0.1) {
          for (const side of [1, -1]) {
            const win = new Mesh(winGeo, winMat);
            win.position.set(wx, wy, bz + side * (d / 2 + 0.05));
            this.group.add(win);
          }
        }
      }
      // Sides
      const winGeoSide = new BoxGeometry(0.1, 1.0, 0.8);
      for (let col = 0; col < colsZ; col++) {
        const wz = bz + (-d / 2 + (col + 0.5) * (d / colsZ));
        const wseed = seed + f * 100 + colsX + col;
        if (rand(wseed, 0, 1) > 0.1) {
          for (const side of [1, -1]) {
            const win = new Mesh(winGeoSide, winMat);
            win.position.set(bx + side * (w / 2 + 0.05), wy, wz);
            this.group.add(win);
          }
        }
      }
    }
  }

  private buildPark(cx: number, cz: number, seed: number) {
    const parkMat = new MeshLambertMaterial({ color: PALETTE.park });
    const parkGeo = new BoxGeometry(BLOCK_SIZE - 2, 0.15, BLOCK_SIZE - 2);
    const park = new Mesh(parkGeo, parkMat);
    park.position.set(cx, 0.075, cz);
    this.group.add(park);

    // Trees
    const treeCount = randInt(seed, 8, 20);
    for (let i = 0; i < treeCount; i++) {
      const ts = seed * 50 + i;
      const tx = cx + rand(ts, -(BLOCK_SIZE / 2 - 4), BLOCK_SIZE / 2 - 4);
      const tz = cz + rand(ts + 1, -(BLOCK_SIZE / 2 - 4), BLOCK_SIZE / 2 - 4);
      this.addTree(tx, tz, ts);
    }
  }

  private addTree(x: number, z: number, seed: number) {
    const h = rand(seed, 3, 7);
    const r = rand(seed + 1, 0.8, 1.6);

    const trunkMat = new MeshLambertMaterial({ color: PALETTE.trunk });
    const trunkGeo = new CylinderGeometry(0.2, 0.3, h, 6);
    const trunk = new Mesh(trunkGeo, trunkMat);
    trunk.position.set(x, h / 2, z);
    this.group.add(trunk);

    const leafMat = new MeshLambertMaterial({ color: PALETTE.tree });
    const leafGeo = new CylinderGeometry(0, r * 1.4, r * 2, 7);
    const leaf = new Mesh(leafGeo, leafMat);
    leaf.position.set(x, h + r * 0.6, z);
    this.group.add(leaf);

    const leaf2 = new Mesh(
      new CylinderGeometry(0, r, r * 1.6, 7),
      leafMat,
    );
    leaf2.position.set(x, h + r * 1.5, z);
    this.group.add(leaf2);
  }

  private buildProps() {
    // Street lamps at road intersections
    const half = WORLD_SIZE / 2;
    const cell = BLOCK_SIZE + ROAD_WIDTH;
    const cols = Math.floor(WORLD_SIZE / cell);
    const rows = Math.floor(WORLD_SIZE / cell);

    for (let r = 0; r <= rows; r++) {
      for (let c = 0; c <= cols; c++) {
        const lx = -half + c * cell;
        const lz = -half + r * cell;
        for (const [ox, oz] of [[4, 4], [-4, 4], [4, -4], [-4, -4]] as [number, number][]) {
          this.addLamp(lx + ox, lz + oz);
        }
      }
    }
  }

  private addLamp(x: number, z: number) {
    const postMat = new MeshLambertMaterial({ color: 0x444444 });
    const postGeo = new CylinderGeometry(0.08, 0.08, 5, 5);
    const post = new Mesh(postGeo, postMat);
    post.position.set(x, 2.5, z);
    this.group.add(post);

    const headGeo = new BoxGeometry(0.6, 0.3, 0.6);
    const head = new Mesh(headGeo, new MeshLambertMaterial({ color: 0xffffcc, emissive: 0xffffaa }));
    head.position.set(x, 5.15, z);
    this.group.add(head);
  }

  getSpawnPoint(index = 0): Vector3 {
    const cell = BLOCK_SIZE + ROAD_WIDTH;
    const x = (index % 3) * cell - cell;
    return new Vector3(x, 1, 0);
  }

  getNearestRoad(pos: Vector3): Vector3 {
    const cell = BLOCK_SIZE + ROAD_WIDTH;
    const rx = Math.round(pos.x / cell) * cell;
    const rz = Math.round(pos.z / cell) * cell;
    return new Vector3(rx, pos.y, rz);
  }
}
