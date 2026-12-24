export type Command = 'interact' | 'whistle' | 'photo' | 'inventory' | 'journal' | 'map' | 'build' | 'skills' | 'pause' | 'view' | 'lamp' | 'rest' | 'jump' | 'primary' | 'confirm' | 'hud' | 'greet' | 'choice1' | 'choice2' | 'choice3' | 'choice4';

const KEYS: Record<string, Command> = {
  KeyE: 'interact', KeyG: 'whistle', KeyP: 'photo', Tab: 'inventory', KeyI: 'inventory', KeyJ: 'journal', KeyM: 'map', KeyB: 'build', KeyK: 'skills', Escape: 'pause',
  KeyV: 'view', KeyF: 'lamp', KeyR: 'rest', Space: 'jump', Enter: 'confirm', KeyH: 'hud', KeyT: 'greet',
  Digit1: 'choice1', Digit2: 'choice2', Digit3: 'choice3', Digit4: 'choice4',
};
/** Standard gamepad mapping. */
const BUTTONS: Record<number, Command> = { 0: 'jump', 2: 'interact', 3: 'inventory', 8: 'map', 9: 'pause', 12: 'lamp', 13: 'rest', 14: 'journal', 15: 'photo', 11: 'view' };

export class Input {
  moveX = 0;
  moveY = 0;
  lookX = 0;
  lookY = 0;
  zoom = 0;
  sprint = false;
  crouch = false;
  primaryHeld = false;
  sensitivity = 1;
  invertY = false;
  /** Whether movement and mouse-look reach the player; menus switch this off. */
  enabled = false;
  private readonly down = new Set<string>();
  private readonly buttons = new Set<number>();
  private crouchToggled = false;
  private dragging = false;
  private released = 0;
  private readonly abort = new AbortController();

  constructor(private readonly surface: HTMLElement, private readonly onCommand: (command: Command, pressed: boolean) => void) {
    const { signal } = this.abort;
    window.addEventListener('keydown', (e) => this.key(e, true), { signal });
    window.addEventListener('keyup', (e) => this.key(e, false), { signal });
    window.addEventListener('blur', () => this.reset(), { signal });
    surface.addEventListener('mousedown', (e) => {
      if (!this.enabled) return;
      this.lock();
      if (e.button === 0) {
        this.primaryHeld = true;
        onCommand('primary', true);
      } else this.dragging = true;
    }, { signal });
    window.addEventListener('mouseup', (e) => {
      if (e.button === 0 && this.primaryHeld) {
        this.primaryHeld = false;
        onCommand('primary', false);
      }
      this.dragging = false;
    }, { signal });
    window.addEventListener('mousemove', (e) => {
      if (!this.enabled || !(document.pointerLockElement || this.dragging)) return;
      this.lookX += e.movementX;
      this.lookY += e.movementY;
    }, { signal });
    // The browser swallows Escape while the pointer is locked, so losing the lock is how a pause request arrives.
    document.addEventListener('pointerlockchange', () => {
      if (document.pointerLockElement || !this.enabled) return;
      this.released = performance.now();
      onCommand('pause', true);
    }, { signal });
    surface.addEventListener('wheel', (e) => { this.zoom += Math.sign(e.deltaY); }, { signal, passive: true });
    surface.addEventListener('contextmenu', (e) => e.preventDefault(), { signal });
  }

  setEnabled(enabled: boolean): void {
    this.enabled = enabled;
    if (enabled) this.lock();
    else {
      this.reset();
      if (document.pointerLockElement) document.exitPointerLock();
    }
  }

  poll(): void {
    const axis = (plus: string[], minus: string[]) => Number(plus.some((k) => this.down.has(k))) - Number(minus.some((k) => this.down.has(k)));
    this.moveX = axis(['KeyD', 'ArrowRight'], ['KeyA', 'ArrowLeft']);
    this.moveY = axis(['KeyW', 'ArrowUp'], ['KeyS', 'ArrowDown']);
    this.sprint = this.down.has('ShiftLeft') || this.down.has('ShiftRight');
    this.crouch = this.crouchToggled || this.down.has('ControlLeft');
    const pad = navigator.getGamepads?.().find((p) => p?.connected);
    if (!pad) return;
    const dead = (v: number) => (Math.abs(v) < 0.16 ? 0 : v);
    this.moveX ||= dead(pad.axes[0]);
    this.moveY ||= -dead(pad.axes[1]);
    this.lookX += dead(pad.axes[2]) * 16;
    this.lookY += dead(pad.axes[3]) * 12;
    this.sprint ||= pad.buttons[10]?.pressed ?? false;
    pad.buttons.forEach((button, i) => {
      if (button.pressed === this.buttons.has(i)) return;
      if (button.pressed) this.buttons.add(i);
      else this.buttons.delete(i);
      if (i === 1 && button.pressed) this.crouchToggled = !this.crouchToggled;
      if (i === 7) {
        this.primaryHeld = button.pressed;
        this.onCommand('primary', button.pressed);
      }
      if (BUTTONS[i]) this.onCommand(BUTTONS[i], button.pressed);
    });
  }

  takeLook(): [number, number] {
    const look: [number, number] = [this.lookX * 0.0023 * this.sensitivity, this.lookY * 0.0021 * this.sensitivity * (this.invertY ? -1 : 1)];
    this.lookX = this.lookY = 0;
    return look;
  }

  takeZoom(): number {
    const zoom = this.zoom;
    this.zoom = 0;
    return zoom;
  }

  dispose(): void {
    this.abort.abort();
  }

  private lock(): void {
    // Refused when the window is not focused; the next click tries again.
    if (!document.pointerLockElement) void Promise.resolve(this.surface.requestPointerLock()).catch(() => undefined);
  }

  private reset(): void {
    this.down.clear();
    this.primaryHeld = false;
    this.dragging = false;
    this.lookX = this.lookY = 0;
  }

  private key(e: KeyboardEvent, pressed: boolean): void {
    const typing = e.target instanceof HTMLInputElement || e.target instanceof HTMLTextAreaElement;
    if (typing && e.code !== 'Escape') return;
    if (e.code === 'Tab' || (e.code === 'Space' && this.enabled)) e.preventDefault();
    if (pressed && !e.repeat && e.code === 'KeyC') this.crouchToggled = !this.crouchToggled;
    if (pressed) this.down.add(e.code);
    else this.down.delete(e.code);
    if (e.code === 'Escape' && performance.now() - this.released < 250) return;
    if (!e.repeat && KEYS[e.code]) this.onCommand(KEYS[e.code], pressed);
  }
}
