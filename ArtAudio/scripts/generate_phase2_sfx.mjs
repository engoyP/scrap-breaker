import fs from 'node:fs';
import path from 'node:path';
import { execFileSync } from 'node:child_process';

const ROOT = path.resolve('D:/Program Filme/GAME/ArtAudio');
const SFX_DIR = path.join(ROOT, 'audio/sfx');
const UNITY_SFX = path.resolve('D:/Program Filme/GAME/UnityProject/Assets/_Project/Audio/sfx');
const TMP_DIR = path.join(ROOT, 'scripts/.tmp_p2');
for (const d of [SFX_DIR, UNITY_SFX, TMP_DIR]) fs.mkdirSync(d, { recursive: true });

const SR = 44100;
const TWO_PI = Math.PI * 2;

function mulberry32(seed) {
  let a = seed >>> 0;
  return () => {
    a |= 0; a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

class LowPass {
  constructor() { this.s1 = 0; this.s2 = 0; }
  process(x, fc) {
    const g = Math.min(0.85, 1 - Math.exp(-TWO_PI * Math.max(30, Math.min(18000, fc)) / SR));
    this.s1 += g * (x - this.s1);
    this.s2 += g * (this.s1 - this.s2);
    return this.s2;
  }
}

class HighPass {
  constructor() { this.px = 0; this.py = 0; }
  process(x, fc) {
    const rc = 1 / (TWO_PI * fc), a = rc / (rc + 1 / SR);
    const y = a * (this.py + x - this.px);
    this.px = x; this.py = y;
    return y;
  }
}

function writeWav(filePath, L, R) {
  const n = L.length;
  const buf = Buffer.alloc(44 + n * 4);
  buf.write('RIFF', 0); buf.writeUInt32LE(36 + n * 4, 4); buf.write('WAVE', 8);
  buf.write('fmt ', 12); buf.writeUInt32LE(16, 16); buf.writeUInt16LE(1, 20);
  buf.writeUInt16LE(2, 22); buf.writeUInt32LE(SR, 24); buf.writeUInt32LE(SR * 4, 28);
  buf.writeUInt16LE(4, 32); buf.writeUInt16LE(16, 34); buf.write('data', 36);
  buf.writeUInt32LE(n * 4, 40);
  for (let i = 0; i < n; i++) {
    buf.writeInt16LE(Math.round(Math.max(-0.99, Math.min(0.99, L[i])) * 32767), 44 + i * 4);
    buf.writeInt16LE(Math.round(Math.max(-0.99, Math.min(0.99, R[i])) * 32767), 44 + i * 4 + 2);
  }
  fs.writeFileSync(filePath, buf);
}

function master(name, L, R, limitDb = -3.0) {
  const raw = path.join(TMP_DIR, `${name}_raw.wav`);
  const out = path.join(SFX_DIR, `${name}.wav`);
  writeWav(raw, L, R);
  execFileSync('ffmpeg', ['-y', '-hide_banner', '-loglevel', 'error', '-i', raw,
    '-af', `alimiter=limit=${limitDb}dB:level=false:asc=true`, '-ar', '44100', '-c:a', 'pcm_s16le', out]);
  fs.copyFileSync(out, path.join(UNITY_SFX, `${name}.wav`));
}

// 1. Pneumatic Breaker Hit & Shockwave Slam
{
  const rand = mulberry32(6001);
  const n = Math.floor(0.36 * SR), L = new Float32Array(n), R = new Float32Array(n);
  const lp = new LowPass(); let ph = 0;
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    ph += (52 + 160 * Math.exp(-t * 32)) / SR;
    const piston = Math.sin(TWO_PI * ph) * Math.exp(-t * 11) * 0.7;
    const metal = Math.sin(TWO_PI * 440 * t + Math.sin(TWO_PI * 620 * t) * 2 * Math.exp(-t * 25)) * Math.exp(-t * 16) * 0.35;
    const air = lp.process(rand() * 2 - 1, 2400) * Math.exp(-t * 28) * 0.55;
    const s = Math.tanh((piston + metal + air) * 1.2) * 0.72;
    L[i] = s * 0.98; R[i] = s * 1.02;
  }
  master('sfx_breaker_hit', L, R);
}
{
  const rand = mulberry32(6002);
  const n = Math.floor(0.65 * SR), L = new Float32Array(n), R = new Float32Array(n);
  const lp = new LowPass(); let ph = 0;
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    ph += (34 + 130 * Math.exp(-t * 14)) / SR;
    const sub = Math.sin(TWO_PI * ph) * Math.exp(-t * 5.2) * 0.78;
    const shock = lp.process(rand() * 2 - 1, 3200 * Math.exp(-t * 4) + 260) * Math.exp(-t * 5.8) * 0.65;
    const ring = Math.sin(TWO_PI * 220 * t) * Math.exp(-t * 10) * 0.25;
    const s = Math.tanh((sub + shock + ring) * 1.25) * 0.74;
    L[i] = s; R[i] = s;
  }
  master('sfx_breaker_slam', L, R);
}

// 2. C4 Plant, Beep, Explode
{
  const n = Math.floor(0.18 * SR), L = new Float32Array(n), R = new Float32Array(n);
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    const clack = Math.sin(TWO_PI * 240 * t) * Math.exp(-t * 55) * 0.55;
    const arm = t > 0.06 ? Math.sin(TWO_PI * 1320 * (t - 0.06)) * Math.exp(-(t - 0.06) * 35) * 0.45 : 0;
    L[i] = R[i] = (clack + arm) * 0.7;
  }
  master('sfx_c4_plant', L, R);
}
{
  const n = Math.floor(0.12 * SR), L = new Float32Array(n), R = new Float32Array(n);
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    const env = Math.min(1, t / 0.004) * Math.exp(-t * 36);
    L[i] = R[i] = (Math.sin(TWO_PI * 1760 * t) * 0.7 + Math.sin(TWO_PI * 3520 * t) * 0.2) * env * 0.6;
  }
  master('sfx_c4_beep', L, R);
}
{
  const rand = mulberry32(6005);
  const n = Math.floor(1.15 * SR), L = new Float32Array(n), R = new Float32Array(n);
  const lpL = new LowPass(), lpR = new LowPass(); let ph = 0;
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    ph += (32 + 145 * Math.exp(-t * 16)) / SR;
    const boom = Math.sin(TWO_PI * ph) * Math.exp(-t * 3.4) * 0.85;
    const blastL = lpL.process(rand() * 2 - 1, 4600 * Math.exp(-t * 3.2) + 180) * Math.exp(-t * 3.8) * 0.78;
    const blastR = lpR.process(rand() * 2 - 1, 4400 * Math.exp(-t * 3.0) + 180) * Math.exp(-t * 3.8) * 0.78;
    L[i] = Math.tanh((boom + blastL) * 1.35) * 0.74;
    R[i] = Math.tanh((boom + blastR) * 1.35) * 0.74;
  }
  master('sfx_c4_explode', L, R);
}

// 3. Cryo Spray & Cryo Ice-Metal Shatter
{
  const rand = mulberry32(6006);
  const n = Math.floor(0.60 * SR), L = new Float32Array(n), R = new Float32Array(n);
  const hp = new HighPass();
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    const env = Math.min(1, t / 0.03) * Math.exp(-t * 3.2);
    const hiss = hp.process(rand() * 2 - 1, 2800) * 0.55;
    const chill = (Math.sin(TWO_PI * 2400 * t) + Math.sin(TWO_PI * 3620 * t) * 0.6) * 0.12;
    const s = (hiss + chill) * env * 0.72;
    L[i] = s * 0.95; R[i] = s * 1.05;
  }
  master('sfx_cryo_spray', L, R);
}
{
  const rand = mulberry32(6007);
  const n = Math.floor(0.55 * SR), L = new Float32Array(n), R = new Float32Array(n);
  const hp = new HighPass();
  const freqs = [1840, 2370, 3190, 4210, 5380];
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    let glass = 0;
    freqs.forEach((f, idx) => {
      const dt = t - idx * 0.014;
      if (dt > 0) glass += Math.sin(TWO_PI * f * dt) * Math.exp(-dt * 14) * 0.22;
    });
    const crack = hp.process(rand() * 2 - 1, 2200) * Math.exp(-t * 14) * 0.52;
    const punch = Math.sin(TWO_PI * 110 * t) * Math.exp(-t * 22) * 0.35;
    L[i] = (glass + crack + punch) * 0.72;
    R[i] = (glass * 0.9 + crack * 1.08 + punch) * 0.72;
  }
  master('sfx_cryo_shatter', L, R);
}

// 4. Acid Splash & Corrosive Sizzle
{
  const rand = mulberry32(6008);
  const n = Math.floor(0.75 * SR), L = new Float32Array(n), R = new Float32Array(n);
  const hp = new HighPass();
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    const bubble = Math.sin(TWO_PI * (320 + 280 * Math.sin(TWO_PI * 19 * t)) * t) * Math.exp(-t * 5) * 0.24;
    const sizzle = hp.process(rand() * 2 - 1, 3200) * (0.65 + 0.35 * Math.sin(TWO_PI * 24 * t)) * Math.exp(-t * 2.8) * 0.55;
    L[i] = (bubble + sizzle) * 0.68; R[i] = (bubble + sizzle * 0.92) * 0.68;
  }
  master('sfx_acid_splash', L, R);
}

// 5. Black Hole Pull & Implosion Collapse
{
  const rand = mulberry32(6009);
  const n = Math.floor(1.20 * SR), L = new Float32Array(n), R = new Float32Array(n);
  const lp = new LowPass(); let ph = 0;
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    const frac = t / 1.20;
    const f = 55 + 140 * frac * frac;
    ph += f / SR;
    const warp = Math.sin(TWO_PI * ph) * (0.3 + 0.7 * frac) * Math.sin(Math.PI * frac);
    const wind = lp.process(rand() * 2 - 1, 300 + 1800 * frac) * 0.45 * Math.sin(Math.PI * frac);
    L[i] = (warp * 0.55 + wind) * 0.72;
    R[i] = (warp * 0.55 + wind * (0.8 + 0.4 * Math.sin(t * 14))) * 0.72;
  }
  master('sfx_blackhole_pull', L, R);
}
{
  const n = Math.floor(0.72 * SR), L = new Float32Array(n), R = new Float32Array(n);
  let ph = 0;
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    ph += (36 + 220 * Math.exp(-t * 18)) / SR;
    const drop = Math.sin(TWO_PI * ph) * Math.exp(-t * 4.5) * 0.78;
    const orbLock = t > 0.08 ? (Math.sin(TWO_PI * 740 * (t - 0.08)) + Math.sin(TWO_PI * 1108.7 * (t - 0.08)) * 0.6) * Math.exp(-(t - 0.08) * 7) * 0.34 : 0;
    L[i] = R[i] = Math.tanh((drop + orbLock) * 1.2) * 0.72;
  }
  master('sfx_blackhole_collapse', L, R);
}

// 6. Hauler Drone Hum (2s loop) & Delivery Chime
{
  const n = SR * 2, L = new Float32Array(n), R = new Float32Array(n);
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    const f = 148 * (1 + 0.015 * Math.sin(TWO_PI * 2 * t));
    const rotors = Math.sin(TWO_PI * f * t) * 0.32 + Math.sin(TWO_PI * f * 2 * t) * 0.22 + Math.sin(TWO_PI * f * 3 * t) * 0.12;
    const stereo = 0.9 + 0.1 * Math.sin(TWO_PI * 1.5 * t);
    L[i] = rotors * 0.45 * stereo; R[i] = rotors * 0.45 * (2 - stereo);
  }
  master('sfx_drone_hum', L, R, -7.0);
}
{
  const n = Math.floor(0.45 * SR), L = new Float32Array(n), R = new Float32Array(n);
  const notes = [659.25, 880.0, 1318.51];
  for (let i = 0; i < n; i++) {
    const t = i / SR; let s = 0;
    notes.forEach((f, idx) => {
      const dt = t - idx * 0.055;
      if (dt > 0) s += Math.sin(TWO_PI * f * dt) * Math.exp(-dt * 8.5) * Math.min(1, dt / 0.006);
    });
    L[i] = R[i] = s * 0.32;
  }
  master('sfx_drone_deliver', L, R);
}

// 7. Proto-Titan Part Destroyed & Core Unlocked Fanfare
{
  const rand = mulberry32(6013);
  const n = Math.floor(0.95 * SR), L = new Float32Array(n), R = new Float32Array(n);
  const lp = new LowPass(); let ph = 0;
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    ph += (38 + 90 * Math.exp(-t * 10)) / SR;
    const boom = Math.sin(TWO_PI * ph) * Math.exp(-t * 3.8) * 0.72;
    const hydraulic = lp.process(rand() * 2 - 1, 2200 * Math.exp(-t * 2.5) + 300) * Math.exp(-t * 4.2) * 0.52;
    const gong = Math.sin(TWO_PI * 146.83 * t) * Math.exp(-t * 3.2) * 0.35;
    L[i] = R[i] = Math.tanh((boom + hydraulic + gong) * 1.2) * 0.72;
  }
  master('sfx_titan_part_down', L, R);
}
{
  const n = Math.floor(1.30 * SR), L = new Float32Array(n), R = new Float32Array(n);
  const notes = [293.66, 440.0, 587.33, 739.99, 880.0, 1174.66];
  for (let i = 0; i < n; i++) {
    const t = i / SR; let sL = 0, sR = 0;
    notes.forEach((f, idx) => {
      const dt = t - idx * 0.065;
      if (dt > 0) {
        const env = Math.min(1, dt / 0.03) * Math.exp(-dt * 2.1);
        const v = (Math.sin(TWO_PI * f * dt) + Math.sin(TWO_PI * f * 2 * dt) * 0.25) * env;
        sL += v * (idx % 2 === 0 ? 1 : 0.7);
        sR += v * (idx % 2 === 1 ? 1 : 0.7);
      }
    });
    L[i] = sL * 0.22; R[i] = sR * 0.22;
  }
  master('sfx_titan_core_unlock', L, R);
}

fs.rmSync(TMP_DIR, { recursive: true, force: true });
console.log('Generated & synced 14 Phase 2 SFX .wav files.');
