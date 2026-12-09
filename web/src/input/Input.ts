/**
 * Unified input manager — keyboard + virtual joystick + touch buttons.
 * The virtual joystick HTML is injected by HUD; this class reads its state.
 */

interface JoyState {
  x: number;
  y: number;
}

type ActionKey = 'jump' | 'sprint' | 'action' | 'brake' | 'attack';

function isTypingTarget(t: EventTarget | null): boolean {
  const el = t as HTMLElement | null;
  return !!el && (el.tagName === 'INPUT' || el.tagName === 'TEXTAREA' || el.isContentEditable);
}

export class Input {
  private move: JoyState = { x: 0, y: 0 };
  private cameraYaw = 0;
  private pressed = new Set<ActionKey>();
  private justPressedSet = new Set<ActionKey>();
  private justReleasedSet = new Set<ActionKey>();

  // Camera touch tracking
  private camTouchId: number | null = null;
  private camTouchStartX = 0;

  constructor() {
    this.bindKeyboard();
    this.bindTouchCamera();
  }

  // --- Joystick API (called by HUD joystick widget) ---

  setMove(x: number, y: number) {
    this.move.x = x;
    this.move.y = y;
  }

  pressAction(key: ActionKey) {
    if (!this.pressed.has(key)) {
      this.justPressedSet.add(key);
    }
    this.pressed.add(key);
  }

  releaseAction(key: ActionKey) {
    if (this.pressed.has(key)) {
      this.justReleasedSet.add(key);
    }
    this.pressed.delete(key);
  }

  // --- Read methods ---

  getMove(): JoyState {
    return this.move;
  }

  getCameraYaw(): number {
    return this.cameraYaw;
  }

  isHeld(key: ActionKey): boolean {
    return this.pressed.has(key);
  }

  justPressed(key: ActionKey): boolean {
    return this.justPressedSet.has(key);
  }

  justReleased(key: ActionKey): boolean {
    return this.justReleasedSet.has(key);
  }

  /** Call once per frame AFTER all systems have read input state. */
  flush() {
    this.justPressedSet.clear();
    this.justReleasedSet.clear();
  }

  rotateCameraBy(deltaYaw: number) {
    this.cameraYaw += deltaYaw;
  }

  // --- Keyboard bindings ---

  private bindKeyboard() {
    const keyMap: Record<string, { move?: [number, number]; action?: ActionKey }> = {
      KeyW:       { move: [0, -1] },
      KeyS:       { move: [0, 1] },
      KeyA:       { move: [-1, 0] },
      KeyD:       { move: [1, 0] },
      ArrowUp:    { move: [0, -1] },
      ArrowDown:  { move: [0, 1] },
      ArrowLeft:  { move: [-1, 0] },
      ArrowRight: { move: [1, 0] },
      Space:      { action: 'jump' },
      ShiftLeft:  { action: 'sprint' },
      KeyE:       { action: 'action' },
      KeyF:       { action: 'action' },
      KeyQ:       { action: 'brake' },
      KeyR:       { action: 'attack' },
    };

    const heldKeys = new Set<string>();
    const updateKeyMove = () => {
      let x = 0, y = 0;
      if (heldKeys.has('KeyA') || heldKeys.has('ArrowLeft'))  x -= 1;
      if (heldKeys.has('KeyD') || heldKeys.has('ArrowRight')) x += 1;
      if (heldKeys.has('KeyW') || heldKeys.has('ArrowUp'))    y -= 1;
      if (heldKeys.has('KeyS') || heldKeys.has('ArrowDown'))  y += 1;
      if (!this.move.x || !heldKeys.size) {
        this.move.x = x;
        this.move.y = y;
      }
    };

    window.addEventListener('keydown', (e) => {
      if (e.repeat) return;
      if (isTypingTarget(e.target)) return;
      const m = keyMap[e.code];
      if (!m) return;
      heldKeys.add(e.code);
      if (m.action) this.pressAction(m.action);
      updateKeyMove();
    });

    window.addEventListener('keyup', (e) => {
      const m = keyMap[e.code];
      if (!m) return;
      heldKeys.delete(e.code);
      if (m.action) this.releaseAction(m.action);
      updateKeyMove();
    });

    // Camera rotation with mouse
    document.addEventListener('mousemove', (e) => {
      if (document.pointerLockElement) {
        this.cameraYaw -= e.movementX * 0.003;
      }
    });
    document.addEventListener('click', (e) => {
      const canvas = document.getElementById('game');
      // Only lock the pointer when the click lands on the scene itself, never on HUD/inputs.
      if (canvas && e.target === canvas) canvas.requestPointerLock();
    });
  }

  // --- Touch camera (right side of screen swipe) ---

  private bindTouchCamera() {
    const canvas = document.getElementById('game');
    if (!canvas) return;

    canvas.addEventListener('touchstart', (e) => {
      for (const t of Array.from(e.changedTouches)) {
        if (t.clientX > window.innerWidth * 0.5 && this.camTouchId === null) {
          this.camTouchId = t.identifier;
          this.camTouchStartX = t.clientX;
        }
      }
    }, { passive: true });

    canvas.addEventListener('touchmove', (e) => {
      for (const t of Array.from(e.changedTouches)) {
        if (t.identifier === this.camTouchId) {
          const dx = t.clientX - this.camTouchStartX;
          this.camTouchStartX = t.clientX;
          this.cameraYaw -= dx * 0.004;
        }
      }
    }, { passive: true });

    canvas.addEventListener('touchend', (e) => {
      for (const t of Array.from(e.changedTouches)) {
        if (t.identifier === this.camTouchId) {
          this.camTouchId = null;
        }
      }
    }, { passive: true });
  }
}
