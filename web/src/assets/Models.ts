import {
  type AnimationClip,
  Material,
  Mesh,
  MeshBasicMaterial,
  MeshLambertMaterial,
  MeshStandardMaterial,
  type Object3D,
} from 'three';
import { GLTFLoader } from 'three/addons/loaders/GLTFLoader.js';

const loader = new GLTFLoader();
const cache = new Map<string, { scene: Object3D; clips: AnimationClip[] }>();
const lambertOf = new Map<Material, MeshLambertMaterial>();

/**
 * glTF materials are PBR (or unlit, for Kenney's characters); the rest of the game is Lambert, which
 * is cheaper on phones and follows the day/night lighting.
 */
function useLambert(root: Object3D) {
  root.traverse((o) => {
    if (!(o instanceof Mesh)) return;
    const swap = (m: Material): Material => {
      if (!(m instanceof MeshStandardMaterial || m instanceof MeshBasicMaterial)) return m;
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
        cache.set(path, { scene: gltf.scene, clips: gltf.animations });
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
  return src ? src.scene.clone(true) : null;
}

export function getClips(path: string): AnimationClip[] {
  return cache.get(path)?.clips ?? [];
}
