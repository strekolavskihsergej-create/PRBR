import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import type { Group } from 'three';

const loader = new GLTFLoader();
const cache = new Map<string, Group>();

/** Load a GLTF/GLB model from public/models/. Returns null when file is absent. */
export async function loadModel(path: string): Promise<Group | null> {
  if (cache.has(path)) return cache.get(path)!.clone();
  return new Promise<Group | null>((resolve) => {
    loader.load(
      path,
      (gltf) => {
        cache.set(path, gltf.scene);
        resolve(gltf.scene.clone());
      },
      undefined,
      () => resolve(null),
    );
  });
}
