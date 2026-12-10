export class AudioSystem {
  private ctx: AudioContext | null = null;
  private master: GainNode | null = null;
  private engineOsc: OscillatorNode | null = null;
  private engineGain: GainNode | null = null;
  private footTimer = 0;

  init(): void {
    try {
      const AC = window.AudioContext ?? (window as unknown as { webkitAudioContext: typeof AudioContext }).webkitAudioContext;
      this.ctx = new AC();
      this.master = this.ctx.createGain();
      this.master.gain.value = 0.5;
      this.master.connect(this.ctx.destination);
      this.startAmbient();
      this.createEngine();
    } catch { /* ignore if audio unavailable */ }
  }

  resume(): void { this.ctx?.resume(); }

  private noise(dur: number, freqMid: number, gain = 0.3): void {
    if (!this.ctx || !this.master) return;
    const sr = this.ctx.sampleRate;
    const buf = this.ctx.createBuffer(1, Math.ceil(sr * dur), sr);
    const data = buf.getChannelData(0);
    for (let i = 0; i < data.length; i++) data[i] = Math.random() * 2 - 1;

    const src = this.ctx.createBufferSource();
    src.buffer = buf;

    const f = this.ctx.createBiquadFilter();
    f.type = 'bandpass';
    f.frequency.value = freqMid;
    f.Q.value = 2;

    const env = this.ctx.createGain();
    const t = this.ctx.currentTime;
    env.gain.setValueAtTime(gain, t);
    env.gain.exponentialRampToValueAtTime(0.0001, t + dur);

    src.connect(f); f.connect(env); env.connect(this.master);
    src.start(); src.stop(t + dur);
  }

  private tone(freq: number, dur: number, gain = 0.2): void {
    if (!this.ctx || !this.master) return;
    const osc = this.ctx.createOscillator();
    const env = this.ctx.createGain();
    osc.frequency.value = freq;
    osc.type = 'sine';
    const t = this.ctx.currentTime;
    env.gain.setValueAtTime(gain, t);
    env.gain.exponentialRampToValueAtTime(0.0001, t + dur);
    osc.connect(env); env.connect(this.master);
    osc.start(); osc.stop(t + dur);
  }

  private startAmbient(): void {
    if (!this.ctx || !this.master) return;
    const sr = this.ctx.sampleRate;
    const buf = this.ctx.createBuffer(1, Math.ceil(sr * 2), sr);
    const d = buf.getChannelData(0);
    for (let i = 0; i < d.length; i++) d[i] = Math.random() * 2 - 1;

    const src = this.ctx.createBufferSource();
    src.buffer = buf; src.loop = true;

    const lp = this.ctx.createBiquadFilter();
    lp.type = 'lowpass'; lp.frequency.value = 130;

    const g = this.ctx.createGain();
    g.gain.value = 0.055;

    src.connect(lp); lp.connect(g); g.connect(this.master);
    src.start();
  }

  private createEngine(): void {
    if (!this.ctx || !this.master) return;
    this.engineOsc = this.ctx.createOscillator();
    this.engineOsc.type = 'sawtooth';
    this.engineOsc.frequency.value = 60;

    const ws = this.ctx.createWaveShaper();
    const n = 256; const curve = new Float32Array(n);
    for (let i = 0; i < n; i++) {
      const x = (i * 2) / n - 1;
      curve[i] = (Math.PI + 200) * x / (Math.PI + 200 * Math.abs(x));
    }
    ws.curve = curve;

    const lp = this.ctx.createBiquadFilter();
    lp.type = 'lowpass'; lp.frequency.value = 600;

    this.engineGain = this.ctx.createGain();
    this.engineGain.gain.value = 0;

    this.engineOsc.connect(ws); ws.connect(lp);
    lp.connect(this.engineGain); this.engineGain.connect(this.master);
    this.engineOsc.start();
  }

  private rainGain: GainNode | null = null;

  /** Rain hiss loop; level 0 (silent) .. 1 (downpour). */
  setRain(level: number): void {
    if (!this.ctx || !this.master) return;
    if (!this.rainGain) {
      if (level <= 0) return;
      const sr = this.ctx.sampleRate;
      const buf = this.ctx.createBuffer(1, sr * 2, sr);
      const d = buf.getChannelData(0);
      for (let i = 0; i < d.length; i++) d[i] = Math.random() * 2 - 1;
      const src = this.ctx.createBufferSource();
      src.buffer = buf; src.loop = true;
      const bp = this.ctx.createBiquadFilter();
      bp.type = 'bandpass'; bp.frequency.value = 3000; bp.Q.value = 0.4;
      this.rainGain = this.ctx.createGain();
      this.rainGain.gain.value = 0;
      src.connect(bp); bp.connect(this.rainGain); this.rainGain.connect(this.master);
      src.start();
    }
    this.rainGain.gain.setTargetAtTime(level * 0.1, this.ctx.currentTime, 0.5);
  }

  playThunder(): void {
    this.noise(1.8, 110, 0.7);
    setTimeout(() => this.noise(1.2, 70, 0.5), 250);
  }

  playFootstep(): void { this.noise(0.07, 400, 0.2); }
  playGunshot(): void { this.noise(0.1, 900, 0.5); setTimeout(() => this.noise(0.06, 300, 0.3), 15); }
  playPunch(): void { this.noise(0.05, 200, 0.35); }
  playMoney(): void { [523, 659, 784].forEach((f, i) => setTimeout(() => this.tone(f, 0.11, 0.17), i * 70)); }
  playJobDone(): void { [440, 554, 659, 880].forEach((f, i) => setTimeout(() => this.tone(f, 0.17, 0.21), i * 85)); }

  setEngineSpeed(speed: number, inVehicle: boolean): void {
    if (!this.ctx || !this.engineOsc || !this.engineGain) return;
    const t = this.ctx.currentTime;
    if (inVehicle) {
      this.engineOsc.frequency.setTargetAtTime(65 + Math.abs(speed) * 2.8, t, 0.1);
      this.engineGain.gain.setTargetAtTime(0.13, t, 0.3);
    } else {
      this.engineGain.gain.setTargetAtTime(0, t, 0.4);
    }
  }

  updateFootstep(dt: number, isMoving: boolean, inVehicle: boolean): void {
    if (!isMoving || inVehicle) { this.footTimer = 0; return; }
    this.footTimer += dt;
    if (this.footTimer >= 0.38) { this.footTimer = 0; this.playFootstep(); }
  }
}
