import {
  AmbientLight,
  DirectionalLight,
  FogExp2,
  HemisphereLight,
  Scene,
} from 'three';

export function setupLighting(scene: Scene) {
  scene.background = scene.background ?? null;
  scene.fog = new FogExp2(0x8899aa, 0.0012);

  const ambient = new AmbientLight(0x334455, 0.6);
  scene.add(ambient);

  const hemi = new HemisphereLight(0x6688cc, 0x334422, 0.5);
  scene.add(hemi);

  const sun = new DirectionalLight(0xfff4e0, 1.4);
  sun.position.set(300, 500, 200);
  sun.castShadow = true;
  sun.shadow.mapSize.width = 2048;
  sun.shadow.mapSize.height = 2048;
  sun.shadow.camera.near = 10;
  sun.shadow.camera.far = 1000;
  sun.shadow.camera.left = -400;
  sun.shadow.camera.right = 400;
  sun.shadow.camera.top = 400;
  sun.shadow.camera.bottom = -400;
  sun.shadow.bias = -0.001;
  scene.add(sun);
}

export function setSkyColor(scene: Scene, hour: number) {
  const t = hour / 24;
  if (t < 0.25) {
    scene.fog = new FogExp2(0x001122, 0.0015);
  } else if (t < 0.33) {
    scene.fog = new FogExp2(0x334455, 0.0012);
  } else if (t < 0.75) {
    scene.fog = new FogExp2(0x8899aa, 0.001);
  } else {
    scene.fog = new FogExp2(0x223344, 0.0014);
  }
}
