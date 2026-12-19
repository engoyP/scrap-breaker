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
  constructor() { this.s1 = 0; this.s2 = 0; this.s3 = 0; this.s4 = 0; }
  process(x, fc) {
    const g = Math.min(0.82, 1 - Math.exp(-TWO_PI * Math.max(30, Math.min(18000, fc)) / SR));
    this.s1 += g * (x - this.s1);
    this.s2 += g * (this.s1 - this.s2);
    return this.s2;
  }
  process4(x, fc) {
    const g = Math.min(0.78, 1 - Math.exp(-TWO_PI * Math.max(30, Math.min(18000, fc)) / SR));
    this.s1 += g * (x - this.s1);
    this.s2 += g * (this.s1 - this.s2);
    this.s3 += g * (this.s2 - this.s3);
    this.s4 += g * (this.s3 - this.s4);
    return this.s4;
  }
}

class HighPass {
  constructor() { this.px = 0; this.py = 0; }
  process(x, fc) {
    const rc = 1 / (TWO_PI * Math.max(20, fc)), a = rc / (rc + 1 / SR);
    const y = a * (this.py + x - this.px);
    this.px = x; this.py = y;
    return y;
  }
}

function edgeSmooth(L, R, fadeInSec = 0.003, fadeOutSec = 0.015) {
  const n = L.length;
  const fi = Math.min(Math.floor(n * 0.25), Math.max(1, Math.round(fadeInSec * SR)));
  const fo = Math.min(Math.floor(n * 0.35), Math.max(1, Math.round(fadeOutSec * SR)));
  for (let i = 0; i < fi; i++) {
    const w = 0.5 * (1 - Math.cos((Math.PI * i) / fi));
    L[i] *= w; R[i] *= w;
  }
  for (let i = 0; i < fo; i++) {
    const idx = n - 1 - i;
    const w = 0.5 * (1 - Math.cos((Math.PI * i) / fo));
    L[idx] *= w; R[idx] *= w;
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

function readWavStereo(filePath) {
  const buf = fs.readFileSync(filePath);
  const ch = buf.readUInt16LE(22);
  let off = 12, dataOffset = 44, dataSize = buf.length - 44;
  while (off + 8 <= buf.length) {
    const id = buf.toString('ascii', off, off + 4);
    const sz = buf.readUInt32LE(off + 4);
    if (id === 'data') { dataOffset = off + 8; dataSize = sz; break; }
    off += 8 + sz + (sz & 1);
  }
  const frames = Math.floor(dataSize / (ch * 2));
  const L = new Float32Array(frames), R = new Float32Array(frames);
  for (let i = 0; i < frames; i++) {
    const p = dataOffset + i * ch * 2;
    L[i] = buf.readInt16LE(p) / 32768;
    R[i] = ch >= 2 ? buf.readInt16LE(p + 2) / 32768 : L[i];
  }
  return { L, R };
}

function master(name, L, R, limitDb = -3.0, extraAf = '') {
  const raw = path.join(TMP_DIR, `${name}_raw.wav`);
  const tmpOut = path.join(TMP_DIR, `${name}_ff.wav`);
  const out = path.join(SFX_DIR, `${name}.wav`);
  writeWav(raw, L, R);
  const filters = [];
  if (extraAf) filters.push(extraAf);
  filters.push(`alimiter=limit=${limitDb}dB:level=false:asc=true`);
  execFileSync('ffmpeg', ['-y', '-hide_banner', '-loglevel', 'error', '-i', raw,
    '-af', filters.join(','), '-ar', '44100', '-c:a', 'pcm_s16le', '-bitexact', tmpOut]);
  const { L: outL, R: outR } = readWavStereo(tmpOut);
  edgeSmooth(outL, outR, 0.002, 0.008);
  writeWav(out, outL, outR);
  fs.copyFileSync(out, path.join(UNITY_SFX, `${name}.wav`));
}

// 1. Pneumatic Breaker Hit & Shockwave Slam (warm weighty punch, smoothed transient)
{
  const rand = mulberry32(6001);
  const n = Math.floor(0.36 * SR), L = new Float32Array(n), R = new Float32Array(n);
  const lp = new LowPass(); let ph = 0;
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    ph += (52 + 150 * Math.exp(-t * 32)) / SR;
    const piston = Math.sin(TWO_PI * ph) * Math.exp(-t * 11) * 0.72;
    const metal = Math.sin(TWO_PI * 390 * t + Math.sin(TWO_PI * 540 * t) * 1.4 * Math.exp(-t * 28)) * Math.exp(-t * 17) * 0.28;
    const air = lp.process4(rand() * 2 - 1, 2200) * Math.exp(-t * 26) * 0.62;
    const s = Math.tanh((piston + metal + air) * 1.15) * 0.72;
    L[i] = s * 0.98; R[i] = s * 1.02;
  }
  edgeSmooth(L, R, 0.0025, 0.020);
  master('sfx_breaker_hit', L, R, -3.0, 'lowpass=f=2800');
}
{
  const rand = mulberry32(6002);
  const n = Math.floor(0.65 * SR), L = new Float32Array(n), R = new Float32Array(n);
  const lp = new LowPass(); let ph = 0;
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    ph += (34 + 125 * Math.exp(-t * 14)) / SR;
    const sub = Math.sin(TWO_PI * ph) * Math.exp(-t * 5.2) * 0.80;
    const shock = lp.process4(rand() * 2 - 1, 2800 * Math.exp(-t * 3.8) + 280) * Math.exp(-t * 5.6) * 0.72;
    const ring = Math.sin(TWO_PI * 210 * t) * Math.exp(-t * 10) * 0.24;
    const s = Math.tanh((sub + shock + ring) * 1.2) * 0.74;
    L[i] = s; R[i] = s;
  }
  edgeSmooth(L, R, 0.0025, 0.030);
  master('sfx_breaker_slam', L, R, -3.0, 'lowpass=f=3000');
}

// 2. C4 Plant, Beep (warmed from 1760/3520 Hz shrill tone to soft 1175 Hz tactical pulse), Explode
{
  const n = Math.floor(0.18 * SR), L = new Float32Array(n), R = new Float32Array(n);
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    const clack = Math.sin(TWO_PI * 210 * t) * Math.exp(-t * 50) * 0.58;
    const arm = t > 0.06
      ? (Math.sin(TWO_PI * 1046.5 * (t - 0.06)) * 0.42 + Math.sin(TWO_PI * 523.25 * (t - 0.06)) * 0.20)
        * Math.exp(-(t - 0.06) * 34) * Math.min(1, (t - 0.06) / 0.004)
      : 0;
    L[i] = R[i] = (clack + arm) * 0.68;
  }
  edgeSmooth(L, R, 0.003, 0.016);
  master('sfx_c4_plant', L, R, -3.0, 'lowpass=f=2200');
}
{
  const n = Math.floor(0.12 * SR), L = new Float32Array(n), R = new Float32Array(n);
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    const env = Math.min(1, t / 0.006) * Math.exp(-t * 34);
    const tone = Math.sin(TWO_PI * 1174.66 * t) * 0.68 + Math.sin(TWO_PI * 587.33 * t) * 0.24 + Math.sin(TWO_PI * 2349.32 * t) * 0.06;
    L[i] = R[i] = tone * env * 0.56;
  }
  edgeSmooth(L, R, 0.005, 0.018);
  master('sfx_c4_beep', L, R, -3.5, 'lowpass=f=2400');
}
{
  const rand = mulberry32(6005);
  const n = Math.floor(1.15 * SR), L = new Float32Array(n), R = new Float32Array(n);
  const lpL = new LowPass(), lpR = new LowPass(); let ph = 0;
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    ph += (32 + 140 * Math.exp(-t * 16)) / SR;
    const boom = Math.sin(TWO_PI * ph) * Math.exp(-t * 3.4) * 0.85;
    const blastL = lpL.process4(rand() * 2 - 1, 3200 * Math.exp(-t * 3.0) + 220) * Math.exp(-t * 3.6) * 0.84;
    const blastR = lpR.process4(rand() * 2 - 1, 3050 * Math.exp(-t * 2.9) + 220) * Math.exp(-t * 3.6) * 0.84;
    L[i] = Math.tanh((boom + blastL) * 1.28) * 0.74;
    R[i] = Math.tanh((boom + blastR) * 1.28) * 0.74;
  }
  edgeSmooth(L, R, 0.0025, 0.040);
  master('sfx_c4_explode', L, R, -3.0, 'lowpass=f=3200');
}

// 3. Cryo Spray & Cryo Ice-Metal Shatter (band-limited icy whoosh & warm glass/ice chimes, ZERO >4kHz white-noise hiss!)
{
  const rand = mulberry32(6006);
  const n = Math.floor(0.60 * SR), L = new Float32Array(n), R = new Float32Array(n);
  const hpL = new HighPass(), lpL = new LowPass();
  const hpR = new HighPass(), lpR = new LowPass();
  let phValve = 0;
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    const env = Math.min(1, t / 0.028) * Math.exp(-t * 2.9);
    const cut = 2600 * Math.exp(-t * 1.3) + 1250;
    const nL = lpL.process4(hpL.process(rand() * 2 - 1, 520), cut) * 3.4;
    const nR = lpR.process4(hpR.process(rand() * 2 - 1, 540), cut * 0.96) * 3.4;
    phValve += (210 - 105 * Math.min(1, t * 2.5)) / SR;
    const valve = Math.sin(TWO_PI * phValve) * Math.exp(-t * 10) * 0.34;
    const frost = (Math.sin(TWO_PI * 1174.66 * t) * 0.14 + Math.sin(TWO_PI * 1760.0 * t) * 0.08) * Math.exp(-t * 4.5);
    L[i] = (nL * 0.65 + valve + frost) * env * 0.95;
    R[i] = (nR * 0.65 + valve + frost * 0.92) * env * 0.95;
  }
  edgeSmooth(L, R, 0.015, 0.035);
  master('sfx_cryo_spray', L, R, -3.5, 'lowpass=f=2900,highshelf=f=2000:g=-3');
}
{
  const rand = mulberry32(6007);
  const n = Math.floor(0.55 * SR), L = new Float32Array(n), R = new Float32Array(n);
  const hp = new HighPass(), lp = new LowPass();
  const freqs = [987.77, 1318.51, 1661.22, 2093.0, 2489.02];
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    let glass = 0;
    freqs.forEach((f, idx) => {
      const dt = t - idx * 0.015;
      if (dt > 0) glass += Math.sin(TWO_PI * f * dt) * Math.exp(-dt * 12) * Math.min(1, dt / 0.004) * (0.28 - idx * 0.025);
    });
    const crack = lp.process4(hp.process(rand() * 2 - 1, 420), 2800 * Math.exp(-t * 3.8) + 950) * Math.exp(-t * 11) * 1.45;
    const punch = (Math.sin(TWO_PI * 105 * t) * 0.52 + Math.sin(TWO_PI * 165 * t) * 0.28) * Math.exp(-t * 18);
    L[i] = (glass + crack + punch) * 0.78;
    R[i] = (glass * 0.92 + crack * 1.06 + punch) * 0.78;
  }
  edgeSmooth(L, R, 0.003, 0.025);
  master('sfx_cryo_shatter', L, R, -3.0, 'lowpass=f=2900,highshelf=f=1900:g=-3');
}

// 4. Acid Splash & Corrosive Sizzle (wet liquid splash + band-limited warm fizz, ZERO piercing >4kHz hiss)
{
  const rand = mulberry32(6008);
  const n = Math.floor(0.75 * SR), L = new Float32Array(n), R = new Float32Array(n);
  const hpL = new HighPass(), lpL = new LowPass();
  const hpR = new HighPass(), lpR = new LowPass();
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    const splashBody = Math.sin(TWO_PI * (165 - 70 * Math.min(1, t * 4)) * t) * Math.exp(-t * 12) * 0.45;
    const bubble1 = Math.sin(TWO_PI * (260 + 180 * Math.sin(TWO_PI * 16 * t)) * t) * Math.exp(-t * 4.2) * 0.30;
    const bubble2 = Math.sin(TWO_PI * (420 + 140 * Math.sin(TWO_PI * 23 * t + 1.1)) * t) * Math.exp(-t * 4.8) * 0.22;
    const mod = 0.68 + 0.32 * Math.sin(TWO_PI * 21 * t);
    const cut = 2700 * Math.exp(-t * 1.3) + 1200;
    const sizzleL = lpL.process4(hpL.process(rand() * 2 - 1, 680), cut) * mod * Math.exp(-t * 2.8) * 2.4;
    const sizzleR = lpR.process4(hpR.process(rand() * 2 - 1, 700), cut * 0.95) * mod * Math.exp(-t * 2.8) * 2.3;
    L[i] = (splashBody + bubble1 + bubble2 + sizzleL * 0.58) * 0.85;
    R[i] = (splashBody + bubble1 * 0.92 + bubble2 * 1.08 + sizzleR * 0.58) * 0.85;
  }
  edgeSmooth(L, R, 0.008, 0.035);
  master('sfx_acid_splash', L, R, -3.5, 'lowpass=f=2800,highshelf=f=1800:g=-3');
}

// 5. Black Hole Pull & Implosion Collapse
{
  const rand = mulberry32(6009);
  const n = Math.floor(1.20 * SR), L = new Float32Array(n), R = new Float32Array(n);
  const lp = new LowPass(); let ph = 0;
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    const frac = t / 1.20;
    const f = 55 + 135 * frac * frac;
    ph += f / SR;
    const warp = Math.sin(TWO_PI * ph) * (0.3 + 0.7 * frac) * Math.sin(Math.PI * frac);
    const wind = lp.process4(rand() * 2 - 1, 280 + 1450 * frac) * 0.50 * Math.sin(Math.PI * frac);
    L[i] = (warp * 0.55 + wind) * 0.72;
    R[i] = (warp * 0.55 + wind * (0.82 + 0.36 * Math.sin(t * 14))) * 0.72;
  }
  edgeSmooth(L, R, 0.015, 0.035);
  master('sfx_blackhole_pull', L, R, -3.0, 'lowpass=f=2200');
}
{
  const n = Math.floor(0.72 * SR), L = new Float32Array(n), R = new Float32Array(n);
  let ph = 0;
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    ph += (36 + 210 * Math.exp(-t * 18)) / SR;
    const drop = Math.sin(TWO_PI * ph) * Math.exp(-t * 4.5) * 0.78;
    const orbLock = t > 0.08
      ? (Math.sin(TWO_PI * 740 * (t - 0.08)) + Math.sin(TWO_PI * 1108.73 * (t - 0.08)) * 0.45)
        * Math.exp(-(t - 0.08) * 7.5) * Math.min(1, (t - 0.08) / 0.008) * 0.32
      : 0;
    L[i] = R[i] = Math.tanh((drop + orbLock) * 1.15) * 0.72;
  }
  edgeSmooth(L, R, 0.003, 0.030);
  master('sfx_blackhole_collapse', L, R, -3.0, 'lowpass=f=2400');
}

// 6. OVERHAULED Hauler Drone Hum (2s seamless loop AND pleasant 1-shot breeze!)
//    Warm ~95 Hz grav-servo fundamental + gentle filtered air turbulence <= 850 Hz,
//    phase-integrated breathing modulation, gentle ~-14 dBFS RMS, soothing & never droning/whining.
{
  const rand = mulberry32(6011);
  const n = SR * 2;
  const rawNoise = new Float32Array(n);
  for (let i = 0; i < n; i++) rawNoise[i] = rand() * 2 - 1;

  // Circular-filtered airy turbulence (warm 120..780 Hz breeze, zero click across loop boundary)
  const hpAirL = new HighPass(), lpAirL = new LowPass();
  const hpAirR = new HighPass(), lpAirR = new LowPass();
  const airL = new Float32Array(n), airR = new Float32Array(n);
  for (let pass = 0; pass < 2; pass++) {
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      const cut = 520 + 200 * Math.sin(TWO_PI * 0.5 * t);
      const xL = rawNoise[i];
      const xR = rawNoise[(i + 1741) % n];
      const vL = lpAirL.process4(hpAirL.process(xL, 115), cut);
      const vR = lpAirR.process4(hpAirR.process(xR, 115), cut);
      if (pass === 1) { airL[i] = vL; airR[i] = vR; }
    }
  }

  const L = new Float32Array(n), R = new Float32Array(n);
  // Exact closed-form integral of f(t) = 95 * (1 + 0.012 * sin(2*pi*0.5*t)) over t in [0, 2]:
  // Integral(sin(pi*t)) from 0..2 = 0, so phase(2) = 190.0 exactly (zero-phase loop!).
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    const phase = 95 * (t - (0.012 / Math.PI) * (Math.cos(Math.PI * t) - 1));
    const breath = 0.84 + 0.16 * Math.sin(TWO_PI * 0.5 * t - Math.PI * 0.5);
    const shimmer = 1.0 + 0.045 * Math.sin(TWO_PI * 2.0 * t) + 0.025 * Math.sin(TWO_PI * 3.5 * t);
    const rotorWarm = (Math.sin(TWO_PI * phase) * 0.72 + Math.sin(TWO_PI * 2 * phase) * 0.15) * shimmer;
    const breezePan = 0.94 + 0.06 * Math.sin(TWO_PI * 0.5 * t);
    // Smooth cosine envelope at edges (160ms fade-in, 260ms fade-out) so BOTH loop & PlayOneShot glide gently
    const fi = 0.16 * SR, fo = 0.26 * SR;
    let env = 1.0;
    if (i < fi) env = 0.5 * (1 - Math.cos((Math.PI * i) / fi));
    else if (i > n - 1 - fo) env = 0.5 * (1 - Math.cos((Math.PI * (n - 1 - i)) / fo));

    const sigL = (rotorWarm * 0.26 + airL[i] * 1.75) * breath * env * breezePan;
    const sigR = (rotorWarm * 0.26 + airR[i] * 1.75) * breath * env * (2 - breezePan);
    L[i] = sigL;
    R[i] = sigR;
  }

  // Normalize to gentle -14.0 dBFS RMS before final brickwall safety (account for LP attenuation)
  let sumSq = 0;
  for (let i = 0; i < n; i++) sumSq += 0.5 * (L[i] * L[i] + R[i] * R[i]);
  const curRms = Math.sqrt(sumSq / n);
  const targetRms = Math.pow(10, -13.3 / 20);
  const gain = curRms > 1e-6 ? targetRms / curRms : 1;
  for (let i = 0; i < n; i++) { L[i] *= gain; R[i] *= gain; }

  master('sfx_drone_hum', L, R, -3.5, 'lowpass=f=850,lowpass=f=850');
}

// 7. OVERHAULED Hauler Drone Delivery Chime: warm muted marimba / soft glass chime (440 -> 554.37 -> 659.25 Hz, LP <= 2000 Hz)
{
  const rand = mulberry32(6012);
  const n = Math.floor(0.50 * SR), L = new Float32Array(n), R = new Float32Array(n);
  const notes = [440.0, 554.37, 659.25]; // A4 -> C#5 -> E5 warm A-major
  const lpMallet = new LowPass();
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    let sL = 0, sR = 0;
    const malletNoise = lpMallet.process4(rand() * 2 - 1, 950);
    notes.forEach((f, idx) => {
      const dt = t - idx * 0.068;
      if (dt > 0) {
        const atk = Math.min(1, dt / 0.007);
        const body = Math.sin(TWO_PI * f * dt) * Math.exp(-dt * 8.2) * 0.78;
        const woodOver = Math.sin(TWO_PI * (f * 2.0) * dt) * Math.exp(-dt * 24.0) * 0.14;
        const tap = malletNoise * Math.exp(-dt * 140.0) * 0.12;
        const note = (body + woodOver + tap) * atk;
        const pan = 0.42 + idx * 0.08;
        sL += note * (1 - pan * 0.35);
        sR += note * (0.65 + pan * 0.35);
      }
    });
    L[i] = sL * 0.44; R[i] = sR * 0.44;
  }
  edgeSmooth(L, R, 0.004, 0.045);
  master('sfx_drone_deliver', L, R, -3.5, 'lowpass=f=2000');
}

// 8. Proto-Titan Part Destroyed & Core Unlocked Fanfare
{
  const rand = mulberry32(6013);
  const n = Math.floor(0.95 * SR), L = new Float32Array(n), R = new Float32Array(n);
  const lp = new LowPass(); let ph = 0;
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    ph += (38 + 90 * Math.exp(-t * 10)) / SR;
    const boom = Math.sin(TWO_PI * ph) * Math.exp(-t * 3.8) * 0.72;
    const hydraulic = lp.process4(rand() * 2 - 1, 1900 * Math.exp(-t * 2.5) + 280) * Math.exp(-t * 4.2) * 0.50;
    const gong = Math.sin(TWO_PI * 146.83 * t) * Math.exp(-t * 3.2) * 0.34;
    L[i] = R[i] = Math.tanh((boom + hydraulic + gong) * 1.15) * 0.70;
  }
  edgeSmooth(L, R, 0.004, 0.035);
  master('sfx_titan_part_down', L, R, -3.0, 'lowpass=f=2400');
}
{
  const n = Math.floor(1.30 * SR), L = new Float32Array(n), R = new Float32Array(n);
  const notes = [293.66, 440.0, 587.33, 739.99, 880.0, 1174.66];
  for (let i = 0; i < n; i++) {
    const t = i / SR; let sL = 0, sR = 0;
    const pad = Math.sin(TWO_PI * 146.83 * t) * Math.min(1, t / 0.08) * Math.exp(-t * 1.7) * 0.24;
    notes.forEach((f, idx) => {
      const dt = t - idx * 0.065;
      if (dt > 0) {
        const env = Math.min(1, dt / 0.032) * Math.exp(-dt * 2.2);
        const harm2 = idx < 4 ? 0.14 : 0.06;
        const v = (Math.sin(TWO_PI * f * dt) + Math.sin(TWO_PI * f * 2 * dt) * harm2) * env;
        sL += v * (idx % 2 === 0 ? 1 : 0.72);
        sR += v * (idx % 2 === 1 ? 1 : 0.72);
      }
    });
    L[i] = (sL * 0.21 + pad); R[i] = (sR * 0.21 + pad);
  }
  edgeSmooth(L, R, 0.006, 0.055);
  master('sfx_titan_core_unlock', L, R, -3.0, 'lowpass=f=2600,highshelf=f=1600:g=-3');
}

fs.rmSync(TMP_DIR, { recursive: true, force: true });
console.log('Generated & synced 14 Phase 2 SFX .wav files (M4b de-harshed).');
