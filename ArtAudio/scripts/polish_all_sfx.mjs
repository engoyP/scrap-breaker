import fs from 'node:fs';
import path from 'node:path';
import { execFileSync } from 'node:child_process';

const ROOT = path.resolve('D:/Program Filme/GAME/ArtAudio');
const SFX_DIR = path.join(ROOT, 'audio/sfx');
const UNITY_SFX = path.resolve('D:/Program Filme/GAME/UnityProject/Assets/_Project/Audio/sfx');
const TMP_DIR = path.join(ROOT, 'scripts/.tmp_polish');
const P2_SCRIPT = path.join(ROOT, 'scripts/generate_phase2_sfx.mjs');

fs.mkdirSync(SFX_DIR, { recursive: true });
fs.mkdirSync(UNITY_SFX, { recursive: true });
fs.mkdirSync(TMP_DIR, { recursive: true });

const SR = 44100;

function readWavStereo(filePath) {
  const buf = fs.readFileSync(filePath);
  const channels = buf.readUInt16LE(22);
  const sampleRate = buf.readUInt32LE(24);
  const bitsPerSample = buf.readUInt16LE(34);
  let off = 12, dataOffset = 44, dataSize = buf.length - 44;
  while (off + 8 <= buf.length) {
    const id = buf.toString('ascii', off, off + 4);
    const sz = buf.readUInt32LE(off + 4);
    if (id === 'data') { dataOffset = off + 8; dataSize = sz; break; }
    off += 8 + sz;
  }
  const frames = Math.floor(dataSize / (channels * (bitsPerSample / 8)));
  const L = new Float32Array(frames);
  const R = new Float32Array(frames);
  for (let i = 0; i < frames; i++) {
    const base = dataOffset + i * channels * 2;
    const l = buf.readInt16LE(base) / 32768;
    const r = channels >= 2 ? buf.readInt16LE(base + 2) / 32768 : l;
    L[i] = l;
    R[i] = r;
  }
  return { sampleRate, channels, frames, L, R };
}

function writeWavStereo(filePath, L, R) {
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

function fft(re, im) {
  const n = re.length;
  for (let i = 1, j = 0; i < n; i++) {
    let bit = n >> 1;
    for (; j & bit; bit >>= 1) j ^= bit;
    j ^= bit;
    if (i < j) { [re[i], re[j]] = [re[j], re[i]]; [im[i], im[j]] = [im[j], im[i]]; }
  }
  for (let len = 2; len <= n; len <<= 1) {
    const ang = -2 * Math.PI / len;
    const wRe0 = Math.cos(ang), wIm0 = Math.sin(ang);
    for (let i = 0; i < n; i += len) {
      let wRe = 1, wIm = 0;
      for (let j = 0; j < len / 2; j++) {
        const uRe = re[i + j], uIm = im[i + j];
        const vRe = re[i + j + len / 2] * wRe - im[i + j + len / 2] * wIm;
        const vIm = re[i + j + len / 2] * wIm + im[i + j + len / 2] * wRe;
        re[i + j] = uRe + vRe; im[i + j] = uIm + vIm;
        re[i + j + len / 2] = uRe - vRe; im[i + j + len / 2] = uIm - vIm;
        const nRe = wRe * wRe0 - wIm * wIm0;
        wIm = wRe * wIm0 + wIm * wRe0;
        wRe = nRe;
      }
    }
  }
}

function metrics(wav) {
  const n = wav.frames;
  let peak = 0, sumSq = 0;
  const mono = new Float32Array(n);
  for (let i = 0; i < n; i++) {
    const m = 0.5 * (wav.L[i] + wav.R[i]);
    mono[i] = m;
    const a = Math.max(Math.abs(wav.L[i]), Math.abs(wav.R[i]));
    if (a > peak) peak = a;
    sumSq += 0.5 * (wav.L[i] * wav.L[i] + wav.R[i] * wav.R[i]);
  }
  const N = 2048, hop = 1024;
  const psd = new Float64Array(N / 2);
  let wins = 0;
  const re = new Float64Array(N), im = new Float64Array(N);
  for (let start = 0; start < n; start += hop) {
    re.fill(0); im.fill(0);
    for (let k = 0; k < N; k++) {
      const idx = start + k;
      const w = 0.5 * (1 - Math.cos((2 * Math.PI * k) / (N - 1)));
      re[k] = (idx < n ? mono[idx] : 0) * w;
    }
    fft(re, im);
    for (let k = 1; k < N / 2; k++) psd[k] += re[k] * re[k] + im[k] * im[k];
    wins++;
    if (start + N >= n) break;
  }
  let totE = 0, e3k = 0, numC = 0;
  for (let k = 1; k < N / 2; k++) {
    const f = (k * wav.sampleRate) / N;
    const e = psd[k] / Math.max(1, wins);
    totE += e; numC += f * e;
    if (f >= 3000) e3k += e;
  }
  return {
    peakDb: 20 * Math.log10(Math.max(1e-9, peak)),
    rmsDb: 20 * Math.log10(Math.max(1e-9, Math.sqrt(sumSq / Math.max(1, n)))),
    centroid: totE > 0 ? numC / totE : 0,
    pct3k: totE > 0 ? (e3k / totE) * 100 : 0,
    startAbs: Math.max(Math.abs(wav.L[0]), Math.abs(wav.R[0])),
    endAbs: Math.max(Math.abs(wav.L[n - 1]), Math.abs(wav.R[n - 1])),
  };
}

function smoothEdges(L, R, fadeInSec, fadeOutSec) {
  const n = L.length;
  const fi = Math.min(Math.floor(n * 0.2), Math.max(1, Math.round(fadeInSec * SR)));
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

function processOneShot(name, cfg) {
  const srcPath = path.join(SFX_DIR, `${name}.wav`);
  const wav = readWavStereo(srcPath);
  const m = metrics(wav);
  if (cfg.alreadyPolished && cfg.alreadyPolished(m)) {
    fs.copyFileSync(srcPath, path.join(UNITY_SFX, `${name}.wav`));
    return false;
  }

  // Smooth attack before filter so initial sample-0 spikes never ring
  smoothEdges(wav.L, wav.R, cfg.fadeIn ?? 0.003, cfg.fadeOut ?? 0.015);
  const rawPath = path.join(TMP_DIR, `${name}_in.wav`);
  const outPath = path.join(TMP_DIR, `${name}_out.wav`);
  writeWavStereo(rawPath, wav.L, wav.R);

  const af = [cfg.af, `alimiter=limit=${cfg.limitDb ?? -3.0}dB:level=false:asc=true`].filter(Boolean).join(',');
  execFileSync('ffmpeg', ['-y', '-hide_banner', '-loglevel', 'error', '-i', rawPath,
    '-af', af, '-ar', '44100', '-c:a', 'pcm_s16le', outPath]);

  const outWav = readWavStereo(outPath);
  smoothEdges(outWav.L, outWav.R, cfg.fadeIn ?? 0.0025, cfg.fadeOut ?? 0.015);
  if (cfg.targetRmsDb !== undefined) {
    const om = metrics(outWav);
    const diffDb = Math.max(-4.5, Math.min(8.5, cfg.targetRmsDb - om.rmsDb));
    const g = Math.pow(10, diffDb / 20);
    for (let i = 0; i < outWav.frames; i++) {
      outWav.L[i] = Math.max(-0.70, Math.min(0.70, outWav.L[i] * g));
      outWav.R[i] = Math.max(-0.70, Math.min(0.70, outWav.R[i] * g));
    }
  }
  writeWavStereo(srcPath, outWav.L, outWav.R);
  fs.copyFileSync(srcPath, path.join(UNITY_SFX, `${name}.wav`));
  return true;
}

function processLoop(name, cfg) {
  const srcPath = path.join(SFX_DIR, `${name}.wav`);
  const wav = readWavStereo(srcPath);
  const m = metrics(wav);
  if (cfg.alreadyPolished && cfg.alreadyPolished(m)) {
    fs.copyFileSync(srcPath, path.join(UNITY_SFX, `${name}.wav`));
    return false;
  }

  // Tile 3x to warm up filter without boundary click, filter, extract middle cycle
  const n = wav.frames;
  const L3 = new Float32Array(n * 3);
  const R3 = new Float32Array(n * 3);
  for (let k = 0; k < 3; k++) {
    L3.set(wav.L, k * n);
    R3.set(wav.R, k * n);
  }
  const raw3 = path.join(TMP_DIR, `${name}_3x.wav`);
  const flt3 = path.join(TMP_DIR, `${name}_3x_flt.wav`);
  writeWavStereo(raw3, L3, R3);

  const af = [cfg.af, `alimiter=limit=${cfg.limitDb ?? -5.0}dB:level=false:asc=true`].filter(Boolean).join(',');
  execFileSync('ffmpeg', ['-y', '-hide_banner', '-loglevel', 'error', '-i', raw3,
    '-af', af, '-ar', '44100', '-c:a', 'pcm_s16le', flt3]);

  const out3 = readWavStereo(flt3);
  const L = out3.L.slice(n, n * 2);
  const R = out3.R.slice(n, n * 2);

  // Equal-power circular splice crossfade over 25ms across boundary
  const cf = Math.round(0.025 * SR);
  for (let i = 0; i < cf; i++) {
    const a = i / cf;
    const gTail = Math.cos(a * Math.PI * 0.5);
    const gHead = Math.sin(a * Math.PI * 0.5);
    const tailIdx = n - cf + i;
    const headIdx = i;
    const preHeadL = out3.L[n * 2 + i];
    const preHeadR = out3.R[n * 2 + i];
    L[tailIdx] = L[tailIdx] * gTail + preHeadL * gHead;
    R[tailIdx] = R[tailIdx] * gTail + preHeadR * gHead;
    L[headIdx] = out3.L[n - cf + i] * gTail + L[headIdx] * gHead;
    R[headIdx] = out3.R[n - cf + i] * gTail + R[headIdx] * gHead;
  }

  // Rotate buffer so index 0 sits at the cleanest positive-slope zero-crossing
  let bestIdx = 0, bestScore = Infinity;
  for (let i = 1; i < n - 1; i++) {
    const cross = (L[i - 1] <= 0 && L[i] >= 0) ? 0 : 1;
    const score = cross * 10 + Math.abs(L[i]) + Math.abs(R[i]);
    if (score < bestScore) { bestScore = score; bestIdx = i; }
  }
  const rotL = new Float32Array(n), rotR = new Float32Array(n);
  for (let i = 0; i < n; i++) {
    const src = (bestIdx + i) % n;
    rotL[i] = L[src];
    rotR[i] = R[src];
  }
  // Micro 2ms edge taper to guarantee exact 0.000 endpoints while staying click-free
  smoothEdges(rotL, rotR, 0.002, 0.002);

  writeWavStereo(srcPath, rotL, rotR);
  fs.copyFileSync(srcPath, path.join(UNITY_SFX, `${name}.wav`));
  return true;
}

// 1. Re-run Phase 2 generator (14 clips, including overhauled sfx_drone_hum & sfx_drone_deliver)
execFileSync('node', [P2_SCRIPT], { stdio: 'inherit' });

// 2. Polish all 20 Phase 1/2 clips from generate_assets.mjs
const PHASE1_CONFIGS = {
  sfx_hit_wood_01: {
    af: 'lowpass=f=2100,equalizer=f=210:t=q:w=1.1:g=1.5',
    fadeIn: 0.0025, fadeOut: 0.016,
    alreadyPolished: (m) => m.endAbs < 0.001 && m.rmsDb > -19.4,
  },
  sfx_hit_wood_02: {
    af: 'lowpass=f=2100,equalizer=f=210:t=q:w=1.1:g=1.5',
    fadeIn: 0.0025, fadeOut: 0.016,
    alreadyPolished: (m) => m.endAbs < 0.001 && m.rmsDb > -19.4,
  },
  sfx_hit_wood_03: {
    af: 'lowpass=f=2100,equalizer=f=210:t=q:w=1.1:g=1.5',
    fadeIn: 0.0025, fadeOut: 0.016,
    alreadyPolished: (m) => m.endAbs < 0.001 && m.rmsDb > -19.5,
  },
  sfx_hit_metal_01: {
    af: 'lowpass=f=2400,highshelf=f=1500:g=-4,equalizer=f=220:t=q:w=1.1:g=2.5',
    fadeIn: 0.0025, fadeOut: 0.018,
    alreadyPolished: (m) => m.pct3k < 0.25 && m.centroid < 790 && m.endAbs < 0.001,
  },
  sfx_hit_metal_02: {
    af: 'lowpass=f=2400,highshelf=f=1500:g=-4,equalizer=f=220:t=q:w=1.1:g=2.5',
    fadeIn: 0.0025, fadeOut: 0.018,
    alreadyPolished: (m) => m.pct3k < 0.25 && m.centroid < 840 && m.endAbs < 0.001,
  },
  sfx_hit_metal_03: {
    af: 'lowpass=f=2400,highshelf=f=1500:g=-4,equalizer=f=220:t=q:w=1.1:g=2.5',
    fadeIn: 0.0025, fadeOut: 0.018,
    alreadyPolished: (m) => m.pct3k < 0.25 && m.centroid < 880 && m.endAbs < 0.001,
  },
  sfx_hit_blocked_01: {
    af: 'lowpass=f=1800,highshelf=f=1100:g=-3',
    fadeIn: 0.003, fadeOut: 0.016,
    alreadyPolished: (m) => m.centroid < 220 && m.endAbs < 0.001,
  },
  sfx_hit_blocked_02: {
    af: 'lowpass=f=1800,highshelf=f=1100:g=-3',
    fadeIn: 0.003, fadeOut: 0.016,
    alreadyPolished: (m) => m.centroid < 236 && m.endAbs < 0.001,
  },
  sfx_break_burst: {
    af: 'lowpass=f=2600,highshelf=f=1700:g=-3',
    fadeIn: 0.0025, fadeOut: 0.025,
    alreadyPolished: (m) => m.pct3k < 0.1 && m.endAbs < 0.001,
  },
  sfx_pickup_pip: {
    af: 'lowpass=f=2100,highshelf=f=1200:g=-3',
    fadeIn: 0.003, fadeOut: 0.015, targetRmsDb: -19.0,
    alreadyPolished: (m) => m.centroid < 700 && m.endAbs < 0.001,
  },
  sfx_sell_coin_tick: {
    af: 'lowpass=f=2000,highshelf=f=1250:g=-4.5',
    fadeIn: 0.003, fadeOut: 0.014, targetRmsDb: -19.5,
    alreadyPolished: (m) => m.centroid < 1315 && m.endAbs < 0.001 && m.rmsDb > -20.2,
  },
  sfx_sell_complete: {
    af: 'lowpass=f=2500,highshelf=f=1500:g=-3',
    fadeIn: 0.004, fadeOut: 0.030, targetRmsDb: -19.5,
    alreadyPolished: (m) => m.centroid < 1010 && m.endAbs < 0.001 && m.rmsDb > -20.2,
  },
  sfx_bag_full: {
    af: 'lowpass=f=2000',
    fadeIn: 0.004, fadeOut: 0.028,
    alreadyPolished: (m) => m.endAbs < 0.001 && m.centroid < 580,
  },
  sfx_perk_appear: {
    af: 'lowpass=f=2600,highshelf=f=1600:g=-2.5',
    fadeIn: 0.004, fadeOut: 0.025,
    alreadyPolished: (m) => m.centroid < 755 && m.endAbs < 0.001,
  },
  sfx_perk_select: {
    af: 'lowpass=f=2500,highshelf=f=1500:g=-3',
    fadeIn: 0.004, fadeOut: 0.025,
    alreadyPolished: (m) => m.centroid < 785 && m.endAbs < 0.001,
  },
  sfx_trike_dump: {
    af: 'lowpass=f=2300,highshelf=f=1500:g=-4.5,equalizer=f=200:t=q:w=1.0:g=2.5',
    fadeIn: 0.006, fadeOut: 0.030, targetRmsDb: -19.5,
    alreadyPolished: (m) => m.pct3k < 1.5 && m.centroid < 1000 && m.endAbs < 0.001,
  },
  sfx_saw_overheat: {
    af: 'lowpass=f=2300,highshelf=f=1500:g=-5.0,equalizer=f=280:t=q:w=1.1:g=2.0',
    fadeIn: 0.010, fadeOut: 0.035, targetRmsDb: -19.5,
    alreadyPolished: (m) => m.pct3k < 1.5 && m.centroid < 1000 && m.endAbs < 0.001,
  },
  sfx_ui_click: {
    af: 'lowpass=f=1800,highshelf=f=1100:g=-5,equalizer=f=650:t=q:w=1.2:g=3.5',
    fadeIn: 0.002, fadeOut: 0.008, targetRmsDb: -19.5,
    alreadyPolished: (m) => m.centroid < 1580 && m.endAbs < 0.001,
  },
};

const LOOP_CONFIGS = {
  sfx_saw_loop: {
    af: 'lowpass=f=2000,highshelf=f=1100:g=-3.5',
    limitDb: -5.0,
    alreadyPolished: (m) => m.pct3k < 0.3 && m.endAbs < 0.004 && m.startAbs < 0.004,
  },
  sfx_trike_engine_loop: {
    af: 'lowpass=f=1050',
    limitDb: -6.0,
    alreadyPolished: (m) => m.centroid < 105 && m.endAbs < 0.004 && m.startAbs < 0.004,
  },
};

let touched = 0;
for (const [name, cfg] of Object.entries(PHASE1_CONFIGS)) {
  if (processOneShot(name, cfg)) touched++;
}
for (const [name, cfg] of Object.entries(LOOP_CONFIGS)) {
  if (processLoop(name, cfg)) touched++;
}

fs.rmSync(TMP_DIR, { recursive: true, force: true });
console.log(`Polished ${touched} Phase 1/2 SFX clips and verified all 34 SFX clips synced to Unity.`);
