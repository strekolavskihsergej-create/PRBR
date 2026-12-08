import {
  ACESFilmicToneMapping,
  Clock,
  PerspectiveCamera,
  Scene,
  SRGBColorSpace,
  WebGLRenderer,
} from 'three';
import RAPIER from '@dimforge/rapier3d-compat';
import { City } from './world/City';
import { setupLighting } from './world/Lighting';
import { Player } from './entities/Player';
import { Camera } from './systems/Camera';
import { Network } from './systems/Network';
import { Economy } from './systems/Economy';
import { Wanted } from './systems/Wanted';
import { Traffic } from './systems/Traffic';
import { Jobs } from './systems/Jobs';
import { Input } from './input/Input';
import { HUD } from './ui/HUD';
import { Physics } from './physics/Physics';
import { GRAVITY } from './constants';

export class Game {
  renderer: WebGLRenderer;
  scene: Scene;
  camera: PerspectiveCamera;
  clock: Clock;
  physics: Physics;

  city!: City;
  player!: Player;
  cameraSystem!: Camera;
  network!: Network;
  economy!: Economy;
  wanted!: Wanted;
  traffic!: Traffic;
  jobs!: Jobs;
  input!: Input;
  hud!: HUD;

  constructor() {
    const canvas = document.getElementById('game') as HTMLCanvasElement;

    this.renderer = new WebGLRenderer({ canvas, antialias: false, powerPreference: 'high-performance' });
    this.renderer.setPixelRatio(Math.min(devicePixelRatio, 1.5));
    this.renderer.toneMapping = ACESFilmicToneMapping;
    this.renderer.toneMappingExposure = 1.0;
    this.renderer.outputColorSpace = SRGBColorSpace;
    this.renderer.shadowMap.enabled = true;

    this.scene = new Scene();
    this.camera = new PerspectiveCamera(70, 1, 0.5, 1200);
    this.clock = new Clock();

    const rapierWorld = new RAPIER.World({ x: 0, y: GRAVITY, z: 0 });
    this.physics = new Physics(rapierWorld);

    this.handleResize();
    window.addEventListener('resize', () => this.handleResize());
  }

  async init() {
    // Lighting
    setupLighting(this.scene);

    // HUD (must be first so systems can call showNotification)
    this.hud = new HUD();

    // Input
    this.input = new Input();
    this.hud.registerInput(this.input);

    // Economy & wanted
    this.economy = new Economy(this.hud);
    this.wanted = new Wanted(this.hud);

    // City
    this.hud.showNotification('Генерация города…', 'info', 1500);
    this.city = new City(this.scene, this.physics);
    await this.city.build();

    // Player
    const spawn = this.city.getSpawnPoint(0);
    this.player = new Player(this.scene, this.physics);
    this.player.body.setNextKinematicTranslation({ x: spawn.x, y: spawn.y, z: spawn.z });
    this.player.position.copy(spawn);

    // Camera
    this.cameraSystem = new Camera(this.camera, this.player, this.input);

    // Traffic
    this.traffic = new Traffic(this.scene, this.physics);

    // Jobs
    this.jobs = new Jobs(this.scene);
    this.hud.onJobSelect = (type) => this.jobs.start(type, this.hud);

    // Network
    this.network = new Network(this.player, this.scene, this.hud);

    // Login
    this.hud.showLogin((username, serverUrl) => {
      this.network.connect(serverUrl, username);
    });

    this.hud.showNotification('Город готов! Войдите в игру.', 'success', 2500);
  }

  start() {
    this.init().then(() => {
      this.loop();
    }).catch((err: unknown) => {
      console.error('[Game] Init failed', err);
      this.hud?.showNotification('Ошибка инициализации игры', 'error', 10000);
    });
  }

  private loop() {
    requestAnimationFrame(() => this.loop());

    const rawDt = this.clock.getDelta();
    const dt = Math.min(rawDt, 0.05);

    // Physics
    this.physics.step(dt);

    // Systems
    this.wanted.update(dt);
    this.player.update(dt, this.input, this.traffic.getVehicles());
    this.cameraSystem.update(dt);
    this.traffic.update(dt);
    this.jobs.update(dt, this.player, this.economy, this.wanted, this.hud, this.input);
    this.network.update(dt);

    // HUD
    this.hud.update(this.player, this.economy, this.wanted);
    this.hud.updateOnline(this.network.getPlayerCount());
    this.hud.drawMinimap(
      { x: this.player.position.x, z: this.player.position.z },
      this.player.yaw,
      [],
      this.jobs.getMarkers(),
    );

    // Input flush
    this.input.flush();

    // Render
    this.renderer.render(this.scene, this.camera);
  }

  private handleResize() {
    const w = window.innerWidth;
    const h = window.innerHeight;
    this.renderer.setSize(w, h, false);
    this.camera.aspect = w / h;
    this.camera.updateProjectionMatrix();
  }
}
