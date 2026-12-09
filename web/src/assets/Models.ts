import { Material, Mesh, MeshLambertMaterial, MeshStandardMaterial, type Object3D } from 'three';
import { GLTFLoader } from 'three/addons/loaders/GLTFLoader.js';

const loader = new GLTFLoader();
const cache = new Map<string, Object3D>();
const lambertOf = new Map<Material, MeshLambertMaterial>();

/** glTF materials are PBR; the rest of the game is Lambert, which is much cheaper on phones. */
function useLambert(root: Object3D) {
  root.traverse((o) => {
    if (!(o instanceof Mesh)) return;
    const swap = (m: Material): Material => {
      if (!(m instanceof MeshStandardMaterial)) return m;
      let l = lambertOf.get(m);
      if (!l) {
        l = new MeshLambertMaterial({
          map: m.map,
          color: m.color,
          side: m.side,
          transparent: m.transparent,
          opacity: m.opacity,
          vertexColors: m.vertexColors,
        });
        lambertOf.set(m, l);
      }
      return l;
    };
    o.material = Array.isArray(o.material) ? o.material.map(swap) : swap(o.material);
  });
}

function modelUrl(path: string): string {
  return `${import.meta.env.BASE_URL}models/${path}`;
}

/** Loads GLB files once; failures are reported but never throw, so a missing model can't block the game. */
export async function preloadModels(paths: string[]): Promise<string[]> {
  const failed: string[] = [];
  await Promise.all(
    paths.map(async (path) => {
      if (cache.has(path)) return;
      try {
        const gltf = await loader.loadAsync(modelUrl(path));
        useLambert(gltf.scene);
        cache.set(path, gltf.scene);
      } catch (err) {
        console.warn('[Models] failed to load', path, err);
        failed.push(path);
      }
    }),
  );
  return failed;
}

/** A fresh instance of a preloaded model (geometry and materials are shared), or null if it isn't available. */
export function cloneModel(path: string): Object3D | null {
  const src = cache.get(path);
  return src ? src.clone(true) : null;
}
