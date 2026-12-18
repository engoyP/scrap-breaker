import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';
import { execFileSync } from 'node:child_process';

const ROOT = path.resolve('D:/Program Filme/GAME/ArtAudio');
const UNITY_ART = path.resolve('D:/Program Filme/GAME/UnityProject/Assets/_Project/Art/Textures');
const UNITY_AUDIO = path.resolve('D:/Program Filme/GAME/UnityProject/Assets/_Project/Audio');
const TEX_DIR = path.join(ROOT, 'textures');
const BGM_DIR = path.join(ROOT, 'audio/bgm');
const SFX_DIR = path.join(ROOT, 'audio/sfx');
const TMP_DIR = path.join(ROOT, 'scripts/.tmp');

for (const dir of [TEX_DIR, BGM_DIR, SFX_DIR, TMP_DIR]) {
  fs.mkdirSync(dir, { recursive: true });
}

// ============================================================================
// 1. 8x8 COLD NIGHT SCI-FI INDUSTRIAL PALETTE (64 Cells -> 512x512)
//    (Preserves exact 64 indices & IDs for Blender UV compatibility)
// ============================================================================
const PALETTE = [
  // Row 0: Night Environment & Base Ground
  { id: 'env_midnight_ground', name: '深夜地坪', cat: 'Environment', hex: '#141B29', metallic: 0.05, smooth: 0.25, emissive: false },
  { id: 'env_asphalt_dark',    name: '暗夜柏油', cat: 'Environment', hex: '#1B2230', metallic: 0.05, smooth: 0.20, emissive: false },
  { id: 'env_concrete_slate',  name: '工业混凝土', cat: 'Environment', hex: '#2D3748', metallic: 0.05, smooth: 0.22, emissive: false },
  { id: 'env_concrete_light',  name: '冷灰水泥', cat: 'Environment', hex: '#4A5568', metallic: 0.05, smooth: 0.25, emissive: false },
  { id: 'env_steel_plate',     name: '防滑钢板', cat: 'Environment', hex: '#38465A', metallic: 0.72, smooth: 0.50, emissive: false },
  { id: 'env_pit_bedrock',     name: '深坑岩层', cat: 'Environment', hex: '#0F1524', metallic: 0.10, smooth: 0.18, emissive: false },
  { id: 'env_hub_deck',        name: '回收站平台', cat: 'Environment', hex: '#233044', metallic: 0.55, smooth: 0.55, emissive: false },
  { id: 'env_hazard_black',    name: '警示黑漆', cat: 'Environment', hex: '#11151C', metallic: 0.20, smooth: 0.45, emissive: false },

  // Row 1: Core Materials (Wood, Rubber, Rust, Raw Steel)
  { id: 'mat_wood_crate',      name: '工业木箱', cat: 'Material', hex: '#7A5638', metallic: 0.00, smooth: 0.18, emissive: false },
  { id: 'mat_wood_dark',       name: '受潮深木', cat: 'Material', hex: '#523824', metallic: 0.00, smooth: 0.15, emissive: false },
  { id: 'mat_rubber_tire',     name: '旧轮胎橡胶', cat: 'Material', hex: '#1E2128', metallic: 0.00, smooth: 0.14, emissive: false },
  { id: 'mat_rust_heavy',      name: '重度锈铁', cat: 'Material', hex: '#6E3524', metallic: 0.35, smooth: 0.20, emissive: false },
  { id: 'mat_rust_orange',     name: '氧化锈橙', cat: 'Material', hex: '#9A4A28', metallic: 0.30, smooth: 0.24, emissive: false },
  { id: 'mat_gunmetal',        name: '枪灰结构钢', cat: 'Material', hex: '#3A4352', metallic: 0.82, smooth: 0.52, emissive: false },
  { id: 'mat_brushed_steel',   name: '拉丝亮钢', cat: 'Material', hex: '#7B8A9E', metallic: 0.88, smooth: 0.65, emissive: false },
  { id: 'mat_copper_coil',     name: '工业紫铜', cat: 'Material', hex: '#B56B45', metallic: 0.85, smooth: 0.60, emissive: false },

  // Row 2: T1–T3 Zone Paint Colors
  { id: 't1_drum_teal',        name: 'T1 铁皮桶青', cat: 'Zone_T1_T3', hex: '#2F6F7E', metallic: 0.45, smooth: 0.42, emissive: false },
  { id: 't1_fridge_ice',       name: 'T1 旧家电白灰', cat: 'Zone_T1_T3', hex: '#8EA2B5', metallic: 0.20, smooth: 0.55, emissive: false },
  { id: 't2_car_cobalt',       name: 'T2 废车钴蓝', cat: 'Zone_T1_T3', hex: '#2C588C', metallic: 0.60, smooth: 0.62, emissive: false },
  { id: 't2_car_crimson',      name: 'T2 废车暗红', cat: 'Zone_T1_T3', hex: '#8F2D36', metallic: 0.55, smooth: 0.58, emissive: false },
  { id: 't2_forklift_amber',   name: 'T2 叉车工业黄', cat: 'Zone_T1_T3', hex: '#C78A24', metallic: 0.40, smooth: 0.50, emissive: false },
  { id: 't2_container_olive',  name: 'T2 集装箱军绿', cat: 'Zone_T1_T3', hex: '#3B5949', metallic: 0.45, smooth: 0.38, emissive: false },
  { id: 't3_furnace_charcoal', name: 'T3 炼钢炭黑', cat: 'Zone_T1_T3', hex: '#242933', metallic: 0.78, smooth: 0.42, emissive: false },
  { id: 't3_girder_oxide',     name: 'T3 防锈红漆钢', cat: 'Zone_T1_T3', hex: '#7A2E2B', metallic: 0.68, smooth: 0.45, emissive: false },

  // Row 3: T4–T6 Heavy Industrial & Titan Colors
  { id: 't4_hull_navy',        name: 'T4 船体深海蓝', cat: 'Zone_T4_T6', hex: '#1F3A52', metallic: 0.75, smooth: 0.50, emissive: false },
  { id: 't4_crane_gold',       name: 'T4 塔吊警戒黄', cat: 'Zone_T4_T6', hex: '#D69E2E', metallic: 0.45, smooth: 0.52, emissive: false },
  { id: 't4_propeller_bronze', name: 'T4 螺旋桨青铜', cat: 'Zone_T4_T6', hex: '#8F7143', metallic: 0.85, smooth: 0.58, emissive: false },
  { id: 't5_transformer_indigo', name: 'T5 变压器深靛', cat: 'Zone_T4_T6', hex: '#28315A', metallic: 0.70, smooth: 0.56, emissive: false },
  { id: 't5_cryo_tank_silver', name: 'T5 低温罐冷银', cat: 'Zone_T4_T6', hex: '#94ACC2', metallic: 0.85, smooth: 0.72, emissive: false },
  { id: 't5_armor_graphite',   name: 'T5 防爆石墨甲', cat: 'Zone_T4_T6', hex: '#202630', metallic: 0.85, smooth: 0.48, emissive: false },
  { id: 't6_titan_obsidian',   name: 'T6 泰坦暗钛黑', cat: 'Zone_T4_T6', hex: '#161B26', metallic: 0.90, smooth: 0.60, emissive: false },
  { id: 't6_titan_alloy',      name: 'T6 泰坦冷白钛', cat: 'Zone_T4_T6', hex: '#B4C4D8', metallic: 0.90, smooth: 0.72, emissive: false },

  // Row 4: Tools, Vehicles & Gadgets Casing
  { id: 'tool_body_yellow',    name: '工装工具亮黄', cat: 'Tools_Vehicles', hex: '#E6A822', metallic: 0.35, smooth: 0.55, emissive: false },
  { id: 'tool_accent_orange',  name: '重工橙涂装', cat: 'Tools_Vehicles', hex: '#D95D2B', metallic: 0.35, smooth: 0.52, emissive: false },
  { id: 'tool_grip_carbon',    name: '碳纤维握柄', cat: 'Tools_Vehicles', hex: '#1D222B', metallic: 0.15, smooth: 0.35, emissive: false },
  { id: 'veh_trike_cyan',      name: '三轮斗车青漆', cat: 'Tools_Vehicles', hex: '#2A7B88', metallic: 0.50, smooth: 0.56, emissive: false },
  { id: 'veh_mech_titanium',   name: '机甲重装灰', cat: 'Tools_Vehicles', hex: '#434E61', metallic: 0.82, smooth: 0.58, emissive: false },
  { id: 'veh_skiff_cobalt',    name: '悬浮快艇深蓝', cat: 'Tools_Vehicles', hex: '#1B4D89', metallic: 0.78, smooth: 0.72, emissive: false },
  { id: 'gadget_c4_olive',     name: 'C4 战术壳体', cat: 'Tools_Vehicles', hex: '#394A40', metallic: 0.25, smooth: 0.40, emissive: false },
  { id: 'gadget_singularity',  name: '黑洞外壳深紫', cat: 'Tools_Vehicles', hex: '#2D1E42', metallic: 0.80, smooth: 0.68, emissive: false },

  // Row 5: Primary Emissive Neon Accents (Gameplay Cues!)
  { id: 'emit_weakpoint_cyan', name: '弱点电光青', cat: 'Emissive_Core', hex: '#00F0FF', metallic: 0.10, smooth: 0.85, emissive: true, intensity: 2.6 },
  { id: 'emit_rare_gold',      name: '稀土精件霓虹金', cat: 'Emissive_Core', hex: '#FFD23F', metallic: 0.25, smooth: 0.88, emissive: true, intensity: 2.4 },
  { id: 'emit_alert_crimson',  name: '过载/C4 警报红', cat: 'Emissive_Core', hex: '#FF2E54', metallic: 0.10, smooth: 0.82, emissive: true, intensity: 2.8 },
  { id: 'emit_hub_emerald',    name: '回收站安全绿', cat: 'Emissive_Core', hex: '#2CE89B', metallic: 0.10, smooth: 0.85, emissive: true, intensity: 2.2 },
  { id: 'emit_beacon_amber',   name: '导航信标琥珀光', cat: 'Emissive_Core', hex: '#FF9F1C', metallic: 0.10, smooth: 0.85, emissive: true, intensity: 2.5 },
  { id: 'emit_cryo_ice',       name: '液氮脆化冰蓝', cat: 'Emissive_Core', hex: '#70E8FF', metallic: 0.10, smooth: 0.90, emissive: true, intensity: 2.4 },
  { id: 'emit_acid_lime',      name: '强酸腐蚀荧光绿', cat: 'Emissive_Core', hex: '#7CFF3A', metallic: 0.10, smooth: 0.85, emissive: true, intensity: 2.5 },
  { id: 'emit_quantum_violet', name: '量子解构霓虹紫', cat: 'Emissive_Core', hex: '#B84CFF', metallic: 0.15, smooth: 0.90, emissive: true, intensity: 3.0 },

  // Row 6: Secondary Emissive & Glass / Screen Strips
  { id: 'emit_weld_hot',       name: '热熔切口炽橙', cat: 'Emissive_Fx', hex: '#FF6B2B', metallic: 0.10, smooth: 0.80, emissive: true, intensity: 2.8 },
  { id: 'emit_sonic_magenta',  name: '声波共振洋红', cat: 'Emissive_Fx', hex: '#FF3EA5', metallic: 0.10, smooth: 0.85, emissive: true, intensity: 2.4 },
  { id: 'emit_titan_core',     name: '泰坦核心炽白青', cat: 'Emissive_Fx', hex: '#C2FCFF', metallic: 0.10, smooth: 0.95, emissive: true, intensity: 3.6 },
  { id: 'emit_headlight_warm', name: '载具大灯暖白', cat: 'Emissive_Fx', hex: '#FFF2CC', metallic: 0.05, smooth: 0.90, emissive: true, intensity: 2.2 },
  { id: 'emit_hud_screen_blue', name: '终端屏幕微蓝', cat: 'Emissive_Fx', hex: '#1D8FE1', metallic: 0.10, smooth: 0.82, emissive: true, intensity: 1.6 },
  { id: 'emit_drone_ring',     name: '无人机指示青', cat: 'Emissive_Fx', hex: '#38D9FF', metallic: 0.10, smooth: 0.85, emissive: true, intensity: 2.0 },
  { id: 'emit_scrap_circuit',  name: '电路零件微绿', cat: 'Emissive_Fx', hex: '#30C48D', metallic: 0.25, smooth: 0.78, emissive: true, intensity: 1.5 },
  { id: 'emit_compressed_orb', name: '黑洞压缩球紫青', cat: 'Emissive_Fx', hex: '#7C6BFF', metallic: 0.40, smooth: 0.92, emissive: true, intensity: 2.6 },

  // Row 7: Neutral Gradients & Glass / Trim
  { id: 'glass_cockpit_tint',  name: '驾驶舱暗蓝玻璃', cat: 'Neutral_Trim', hex: '#1B364D', metallic: 0.20, smooth: 0.92, emissive: false },
  { id: 'trim_white_decal',    name: '工业标号冷白', cat: 'Neutral_Trim', hex: '#D6E2F0', metallic: 0.05, smooth: 0.40, emissive: false },
  { id: 'trim_mid_silver',     name: '中灰金属边', cat: 'Neutral_Trim', hex: '#64748B', metallic: 0.75, smooth: 0.58, emissive: false },
  { id: 'trim_dark_bolt',      name: '深色螺栓铁', cat: 'Neutral_Trim', hex: '#262E3B', metallic: 0.85, smooth: 0.45, emissive: false },
  { id: 'cable_t1_blue',       name: '引导电缆蓝', cat: 'Neutral_Trim', hex: '#2B6CB0', metallic: 0.10, smooth: 0.45, emissive: false },
  { id: 'cable_t3_amber',      name: '引导电缆橙', cat: 'Neutral_Trim', hex: '#C05621', metallic: 0.10, smooth: 0.45, emissive: false },
  { id: 'cable_t5_violet',     name: '引导电缆紫', cat: 'Neutral_Trim', hex: '#6B46C1', metallic: 0.10, smooth: 0.45, emissive: false },
  { id: 'reserved_black',      name: '纯黑遮罩/预留', cat: 'Neutral_Trim', hex: '#080B12', metallic: 0.00, smooth: 0.10, emissive: false },
];

function hexToRgb(hex) {
  const n = parseInt(hex.slice(1), 16);
  return [(n >> 16) & 255, (n >> 8) & 255, n & 255];
}

const crcTable = new Uint32Array(256);
for (let n = 0; n < 256; n++) {
  let c = n;
  for (let k = 0; k < 8; k++) c = (c & 1) ? (0xedb88320 ^ (c >>> 1)) : (c >>> 1);
  crcTable[n] = c >>> 0;
}
function crc32(buf) {
  let c = 0xffffffff;
  for (let i = 0; i < buf.length; i++) c = crcTable[(c ^ buf[i]) & 0xff] ^ (c >>> 8);
  return (c ^ 0xffffffff) >>> 0;
}
function pngChunk(type, data) {
  const len = Buffer.alloc(4);
  len.writeUInt32BE(data.length, 0);
  const typeBuf = Buffer.from(type, 'ascii');
  const crcBuf = Buffer.alloc(4);
  crcBuf.writeUInt32BE(crc32(Buffer.concat([typeBuf, data])), 0);
  return Buffer.concat([len, typeBuf, data, crcBuf]);
}
function writePng(filePath, width, height, rgba) {
  const sig = Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]);
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(width, 0);
  ihdr.writeUInt32BE(height, 4);
  ihdr[8] = 8; ihdr[9] = 6;
  const stride = width * 4;
  const raw = Buffer.alloc((stride + 1) * height);
  for (let y = 0; y < height; y++) {
    raw[y * (stride + 1)] = 0;
    rgba.copy(raw, y * (stride + 1) + 1, y * stride, (y + 1) * stride);
  }
  const idat = zlib.deflateSync(raw, { level: 9 });
  fs.writeFileSync(filePath, Buffer.concat([sig, pngChunk('IHDR', ihdr), pngChunk('IDAT', idat), pngChunk('IEND', Buffer.alloc(0))]));
}

function generateTextures() {
  const size = 512, cell = 64;
  const albedo = Buffer.alloc(size * size * 4);
  const emission = Buffer.alloc(size * size * 4);
  const metSmooth = Buffer.alloc(size * size * 4);
  const mapJson = {
    version: 2,
    textureSize: 512, grid: 8, cellSizePx: 64, uvSafeInsetPx: 4,
    convention: 'UV (0,0) = bottom-left (Unity/Blender standard)',
    entries: []
  };
  PALETTE.forEach((p, idx) => {
    const row = Math.floor(idx / 8), col = idx % 8;
    const [r, g, b] = hexToRgb(p.hex);
    const metByte = Math.round(p.metallic * 255);
    const smoothByte = Math.round(p.smooth * 255);
    for (let dy = 0; dy < cell; dy++) {
      for (let dx = 0; dx < cell; dx++) {
        const o = ((row * cell + dy) * size + (col * cell + dx)) * 4;
        albedo[o] = r; albedo[o + 1] = g; albedo[o + 2] = b; albedo[o + 3] = 255;
        if (p.emissive) {
          emission[o] = r; emission[o + 1] = g; emission[o + 2] = b; emission[o + 3] = 255;
        } else {
          emission[o] = 0; emission[o + 1] = 0; emission[o + 2] = 0; emission[o + 3] = 255;
        }
        metSmooth[o] = metByte; metSmooth[o + 1] = 0; metSmooth[o + 2] = 0; metSmooth[o + 3] = smoothByte;
      }
    }
    const inset = 4 / size;
    const uMin = +(col / 8 + inset).toFixed(5);
    const uMax = +((col + 1) / 8 - inset).toFixed(5);
    const vMax = +(1 - row / 8 - inset).toFixed(5);
    const vMin = +(1 - (row + 1) / 8 + inset).toFixed(5);
    mapJson.entries.push({
      index: idx, id: p.id, name: p.name, category: p.cat, row, col,
      hex: p.hex, metallic: p.metallic, smoothness: p.smooth,
      emissive: p.emissive, emissionIntensity: p.emissive ? p.intensity : 0,
      uvCenter: [+((uMin + uMax) / 2).toFixed(5), +((vMin + vMax) / 2).toFixed(5)],
      uvBounds: [uMin, vMin, uMax, vMax]
    });
  });
  writePng(path.join(TEX_DIR, 'palette_albedo_512.png'), size, size, albedo);
  writePng(path.join(TEX_DIR, 'palette_emission_512.png'), size, size, emission);
  writePng(path.join(TEX_DIR, 'palette_metallic_smooth_512.png'), size, size, metSmooth);
  fs.writeFileSync(path.join(TEX_DIR, 'palette_map.json'), JSON.stringify(mapJson, null, 2), 'utf8');
  console.log('Verified & wrote 512x512 palette textures + palette_map.json.');
}

// ============================================================================
// 2. STUDIO ANALOG SYNTHWAVE DSP ENGINE v2 (PolyBLEP + 4-Pole Ladder + Reverb)
// ============================================================================
const SR = 44100;
const TWO_PI = Math.PI * 2;
const midiToFreq = (m) => 440 * Math.pow(2, (m - 69) / 12);

function mulberry32(seed) {
  let a = seed >>> 0;
  return () => {
    a |= 0; a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

// PolyBLEP band-limited anti-aliasing correction
function polyBlep(t, dt) {
  if (t < dt) {
    const x = t / dt;
    return x + x - x * x - 1.0;
  } else if (t > 1.0 - dt) {
    const x = (t - 1.0) / dt;
    return x * x + x + x + 1.0;
  }
  return 0.0;
}

function blepSaw(phase, dt) {
  const t = (phase % 1 + 1) % 1;
  return (2.0 * t - 1.0) - polyBlep(t, dt);
}

function blepPulse(phase, dt, pw = 0.5) {
  const t = (phase % 1 + 1) % 1;
  let val = t < pw ? 1.0 : -1.0;
  val += polyBlep(t, dt);
  val -= polyBlep((t - pw + 1.0) % 1.0, dt);
  return val;
}

// 4-Pole Moog-inspired Resonant Low-Pass Ladder Filter with soft analog saturation
class LadderFilter {
  constructor() { this.s1 = 0; this.s2 = 0; this.s3 = 0; this.s4 = 0; }
  process(x, cutoffHz, resonance = 0.2) {
    const fc = Math.max(30, Math.min(18000, cutoffHz));
    const g = Math.min(0.85, 1.0 - Math.exp(-TWO_PI * fc / SR));
    const k = Math.min(3.2, resonance * 3.4);
    const input = Math.tanh(x - k * this.s4);
    this.s1 += g * (input - this.s1);
    this.s2 += g * (this.s1 - this.s2);
    this.s3 += g * (this.s2 - this.s3);
    this.s4 += g * (this.s3 - this.s4);
    return this.s4;
  }
}

class HighPass {
  constructor() { this.prevX = 0; this.prevY = 0; }
  process(x, cutoffHz) {
    const rc = 1.0 / (TWO_PI * cutoffHz);
    const dt = 1.0 / SR;
    const alpha = rc / (rc + dt);
    const y = alpha * (this.prevY + x - this.prevX);
    this.prevX = x; this.prevY = y;
    return y;
  }
}

function writeWavStereo(filePath, left, right) {
  const n = left.length;
  const buf = Buffer.alloc(44 + n * 4);
  buf.write('RIFF', 0);
  buf.writeUInt32LE(36 + n * 4, 4);
  buf.write('WAVE', 8);
  buf.write('fmt ', 12);
  buf.writeUInt32LE(16, 16);
  buf.writeUInt16LE(1, 20);
  buf.writeUInt16LE(2, 22);
  buf.writeUInt32LE(SR, 24);
  buf.writeUInt32LE(SR * 4, 28);
  buf.writeUInt16LE(4, 32);
  buf.writeUInt16LE(16, 34);
  buf.write('data', 36);
  buf.writeUInt32LE(n * 4, 40);
  for (let i = 0; i < n; i++) {
    const l = Math.max(-0.99, Math.min(0.99, left[i]));
    const r = Math.max(-0.99, Math.min(0.99, right[i]));
    buf.writeInt16LE(Math.round(l * 32767), 44 + i * 4);
    buf.writeInt16LE(Math.round(r * 32767), 44 + i * 4 + 2);
  }
  fs.writeFileSync(filePath, buf);
}

// Seamless Circular Stereo Hall Reverb + Dotted-8th Ping-Pong Delay
function applySpaceAndWarmth(L, R, delaySamples, reverbWet = 0.22, delayWet = 0.20) {
  const n = L.length;
  // Multi-tap diffused stereo room reflections wrapped cleanly around loop length
  const tapsL = [1557, 1617, 1491, 1422, 2911, 4127, 6311, 9127];
  const tapsR = [1580, 1640, 1514, 1445, 3037, 4391, 6577, 9473];
  const revL = new Float32Array(n);
  const revR = new Float32Array(n);
  const lpL = new LadderFilter(), lpR = new LadderFilter();

  for (let i = 0; i < n; i++) {
    let accL = 0, accR = 0;
    for (let t = 0; t < tapsL.length; t++) {
      const g = Math.pow(0.76, t + 1);
      const sign = (t % 2 === 0) ? 1 : -1;
      accL += L[(i - tapsL[t] + n) % n] * g * sign;
      accR += R[(i - tapsR[t] + n) % n] * g * sign;
    }
    revL[i] = lpL.process(accL * 0.45, 3400, 0.05);
    revR[i] = lpR.process(accR * 0.45, 3400, 0.05);
  }

  const outL = new Float32Array(n);
  const outR = new Float32Array(n);
  const d1 = delaySamples % n;
  const d2 = (delaySamples * 2) % n;
  const d3 = (delaySamples * 3) % n;
  const hpL = new HighPass(), hpR = new HighPass();

  for (let i = 0; i < n; i++) {
    const delL = R[(i - d1 + n) % n] * 0.65 + L[(i - d2 + n) % n] * 0.34 + R[(i - d3 + n) % n] * 0.16;
    const delR = L[(i - d1 + n) % n] * 0.65 + R[(i - d2 + n) % n] * 0.34 + L[(i - d3 + n) % n] * 0.16;
    // Remove sub-mud from wet effects
    const wetL = hpL.process(revL[i] * reverbWet + delL * delayWet, 160);
    const wetR = hpR.process(revR[i] * reverbWet + delR * delayWet, 160);
    // Warm analog tape soft-saturation
    outL[i] = Math.tanh((L[i] + wetL) * 1.12) * 0.90;
    outR[i] = Math.tanh((R[i] + wetR) * 1.12) * 0.90;
  }
  return [outL, outR];
}

// Percussion helpers (DMX / LinnDrum 80s Synthwave)
function addKick(L, R, startSample, gain = 0.65, punch = 1.0) {
  const n = L.length;
  const dur = Math.floor(0.32 * SR);
  let phase = 0;
  for (let i = 0; i < dur; i++) {
    const t = i / SR;
    const freq = 40 + 135 * Math.exp(-t * 32) * punch;
    phase += freq / SR;
    const env = Math.exp(-t * 10.5) * (1 - Math.exp(-t * 500));
    const click = Math.exp(-t * 240) * 0.38 * punch;
    const s = Math.tanh((Math.sin(TWO_PI * phase) + click) * 1.35) * env * gain;
    const idx = (startSample + i) % n;
    L[idx] += s; R[idx] += s;
  }
}

function addGatedSnare(L, R, startSample, gain = 0.44, rand) {
  const n = L.length;
  const dur = Math.floor(0.30 * SR);
  const lp = new LadderFilter();
  const hp = new HighPass();
  let phase = 0;
  for (let i = 0; i < dur; i++) {
    const t = i / SR;
    const f = 178 + 85 * Math.exp(-t * 48);
    phase += f / SR;
    const body = Math.sin(TWO_PI * phase) * Math.exp(-t * 20) * 0.62;
    const snap = Math.sin(TWO_PI * 340 * t) * Math.exp(-t * 65) * 0.25;
    // Iconic 80s gated reverb plateau (150ms) then steep gate cut
    const gate = t < 0.155 ? 1.0 : Math.exp(-(t - 0.155) * 42);
    const rawNoise = hp.process(rand() * 2 - 1, 550);
    const noiseL = lp.process(rawNoise, 5200, 0.18) * gate * Math.exp(-t * 5.2);
    const noiseR = noiseL * (0.9 + 0.2 * Math.sin(t * 210));
    const idx = (startSample + i) % n;
    L[idx] += (body + snap + noiseL * 0.85) * gain;
    R[idx] += (body + snap + noiseR * 0.85) * gain;
  }
}

function addSynthTom(L, R, startSample, startHz, endHz, pan, gain = 0.42) {
  const n = L.length;
  const dur = Math.floor(0.28 * SR);
  let phase = 0;
  for (let i = 0; i < dur; i++) {
    const t = i / SR;
    const f = endHz + (startHz - endHz) * Math.exp(-t * 16);
    phase += f / SR;
    const env = Math.exp(-t * 9.5) * (1 - Math.exp(-t * 500));
    const s = Math.tanh(Math.sin(TWO_PI * phase) * 1.4) * env * gain;
    const idx = (startSample + i) % n;
    L[idx] += s * (1 - pan * 0.45);
    R[idx] += s * (0.55 + pan * 0.45);
  }
}

function addHat(L, R, startSample, gain = 0.14, open = false, rand) {
  const n = L.length;
  const dur = Math.floor((open ? 0.19 : 0.048) * SR);
  const hp = new HighPass();
  for (let i = 0; i < dur; i++) {
    const t = i / SR;
    const metal = (rand() * 2 - 1) * 0.75 + Math.sin(TWO_PI * 7420 * t) * 0.15 + Math.sin(TWO_PI * 10180 * t) * 0.10;
    const s = hp.process(metal, 6200) * Math.exp(-t * (open ? 15 : 68)) * gain;
    const idx = (startSample + i) % n;
    L[idx] += s * 0.84; R[idx] += s * 1.16;
  }
}

function addIndustrialClang(L, R, startSample, freq, pan, gain = 0.26) {
  const n = L.length;
  const dur = Math.floor(0.42 * SR);
  for (let i = 0; i < dur; i++) {
    const t = i / SR;
    const s = (Math.sin(TWO_PI * freq * t) * 0.5
             + Math.sin(TWO_PI * freq * 1.618 * t) * 0.35
             + Math.sin(TWO_PI * freq * 2.83 * t) * 0.25) * Math.exp(-t * 9.5) * gain;
    const idx = (startSample + i) % n;
    L[idx] += s * (1 - pan * 0.5);
    R[idx] += s * (0.5 + pan * 0.5);
  }
}

// Render 16-Bar A/B Studio Dark Synthwave Track
function renderStudioTrack(cfg) {
  const { bpm, bars, chords, bassPattern, arpPattern, leadA, leadB, mode, seed } = cfg;
  const rand = mulberry32(seed);
  const secPerBeat = 60 / bpm;
  const totalBeats = bars * 4;
  const totalSamples = Math.round(totalBeats * secPerBeat * SR);
  const stepSamples = Math.round((secPerBeat / 4) * SR); // 16th note
  const totalSteps = bars * 16;

  // Separate Dry & FX send buses so kick/sub-bass stay razor tight while pads/lead/arp bloom in stereo reverb!
  const dryL = new Float32Array(totalSamples);
  const dryR = new Float32Array(totalSamples);
  const fxL = new Float32Array(totalSamples);
  const fxR = new Float32Array(totalSamples);

  // 1. Lush Juno-106 Stereo Detuned Pad (4-pole Ladder Filter + LFO sweep)
  const padLpL = new LadderFilter(), padLpR = new LadderFilter();
  const padGain = mode === 'hub' ? 0.22 : mode === 'pit' ? 0.20 : mode === 'titan' ? 0.14 : 0.16;
  const chordPhases = Array.from({ length: 12 }, () => rand());
  for (let i = 0; i < totalSamples; i++) {
    const t = i / SR;
    const barPos = (i / totalSamples) * bars;
    const chordIdx = Math.floor(barPos / 2) % chords.length;
    const chord = chords[chordIdx];
    const inSecB = barPos >= bars / 2;
    const barFrac = (barPos % 2) / 2;
    // Gentle sidechain pump on beat for non-hub tracks
    const beatFrac = ((barPos * 4) % 1);
    const duck = (mode === 'hub' || mode === 'pit') ? 1.0 : (0.58 + 0.42 * Math.min(1, beatFrac * 2.6));
    const swell = 0.86 + 0.14 * Math.sin(TWO_PI * barFrac);

    let sL = 0, sR = 0;
    for (let c = 0; c < chord.length; c++) {
      const f = midiToFreq(chord[c]);
      const dt = f / SR;
      const pL = blepSaw(t * f * 1.0035 + chordPhases[c], dt);
      const pC = blepSaw(t * f + chordPhases[c + 4], dt);
      const pR = blepSaw(t * f * 0.9965 + chordPhases[c + 8], dt);
      const sub = Math.sin(TWO_PI * t * (f * 0.5)) * 0.35;
      sL += (pL * 0.55 + pC * 0.30 + pR * 0.15 + sub);
      sR += (pR * 0.55 + pC * 0.30 + pL * 0.15 + sub);
    }
    const baseCut = mode === 'hub' ? 780 : mode === 'pit' ? 540 : mode === 'titan' ? 1350 : 920;
    const bLift = inSecB ? 1.28 : 1.0;
    const cut = baseCut * bLift * (0.72 + 0.28 * Math.sin(TWO_PI * (i / totalSamples) * 2));
    const vL = padLpL.process(sL / chord.length, cut, 0.22) * padGain * swell * duck;
    const vR = padLpR.process(sR / chord.length, cut * 1.05, 0.22) * padGain * swell * duck;
    dryL[i] += vL * 0.55; dryR[i] += vR * 0.55;
    fxL[i]  += vL * 0.70; fxR[i]  += vR * 0.70;
  }

  // 2. Driving Mono Sub + Stereo Mid Analog Rolling Bass
  const bassLp = new LadderFilter();
  for (let step = 0; step < totalSteps; step++) {
    const vel = bassPattern[step % bassPattern.length];
    if (vel <= 0) continue;
    const chordIdx = Math.floor(step / 32) % chords.length;
    const inSecB = step >= totalSteps / 2;
    const rootMidi = chords[chordIdx][0] - 12;
    // Classic Synthwave octave bounce on offbeats in Section B
    const octaveHop = (mode !== 'hub' && mode !== 'pit' && (step % 4 === 2 || (inSecB && step % 8 === 6))) ? 12 : 0;
    const freq = midiToFreq(rootMidi + octaveHop);
    const dtFreq = freq / SR;
    const start = Math.floor((step / totalSteps) * totalSamples);
    const dur = Math.floor(stepSamples * (mode === 'hub' ? 2.6 : mode === 'pit' ? 1.9 : 1.35));
    let ph1 = 0, ph2 = 0.25;
    for (let k = 0; k < dur; k++) {
      const dt = k / SR;
      ph1 += dtFreq; ph2 += dtFreq * 1.003;
      const env = Math.exp(-dt * (mode === 'hub' ? 4.8 : mode === 'pit' ? 7.0 : 12.0)) * (1 - Math.exp(-dt * 800));
      const subSine = Math.sin(TWO_PI * ph1 * (octaveHop ? 0.5 : 1.0)) * 0.62;
      const saw = (blepSaw(ph1, dtFreq) + blepPulse(ph2, dtFreq, 0.42)) * 0.5;
      const peakCut = mode === 'titan' ? 2100 : mode === 'intense' ? 1750 : mode === 'hub' ? 560 : 1150;
      const cut = 140 + peakCut * Math.exp(-dt * 15);
      const mid = bassLp.process(saw, cut, mode === 'pit' ? 0.48 : 0.30);
      const s = (subSine * 0.55 + mid * 0.65) * env * vel * (mode === 'hub' ? 0.34 : 0.46);
      const idx = (start + k) % totalSamples;
      dryL[idx] += s; dryR[idx] += s;
    }
  }

  // 3. Stereo Analog Synth Arpeggio (with velocity accents & B-section shimmer)
  const arpLpL = new LadderFilter(), arpLpR = new LadderFilter();
  const arpGain = mode === 'hub' ? 0.14 : mode === 'intense' ? 0.24 : mode === 'titan' ? 0.21 : mode === 'pit' ? 0.15 : 0.14;
  for (let step = 0; step < totalSteps; step++) {
    if (mode === 'hub' && step % 2 !== 0) continue;
    const pIdx = arpPattern[step % arpPattern.length];
    if (pIdx < 0) continue;
    const chordIdx = Math.floor(step / 32) % chords.length;
    const inSecB = step >= totalSteps / 2;
    const chord = chords[chordIdx];
    const octBoost = (inSecB && (mode === 'intense' || mode === 'titan')) ? 12 : 0;
    const midi = chord[pIdx % chord.length] + (pIdx >= chord.length ? 12 : 0) + octBoost;
    const freq = midiToFreq(midi);
    const dtF = freq / SR;
    const start = Math.floor((step / totalSteps) * totalSamples);
    const dur = Math.floor(stepSamples * (mode === 'hub' ? 2.4 : 1.35));
    const accent = (step % 4 === 0) ? 1.12 : 0.85;
    const pan = 0.5 + 0.38 * Math.sin(step * 0.62);
    let ph = 0;
    for (let k = 0; k < dur; k++) {
      const dt = k / SR;
      ph += dtF;
      const env = Math.exp(-dt * (mode === 'hub' ? 6.5 : 13.5)) * (1 - Math.exp(-dt * 900));
      // Hub gets silky FM electric piano bell; action tracks get punchy Juno pulse/saw
      const raw = mode === 'hub'
        ? Math.sin(TWO_PI * ph + Math.sin(TWO_PI * ph * 3.0) * 1.1 * Math.exp(-dt * 12))
        : (blepPulse(ph, dtF, 0.32) * 0.55 + blepSaw(ph, dtF) * 0.45);
      const cut = (mode === 'intense' || mode === 'titan' ? 3600 : 2100) * (0.28 + 0.72 * Math.exp(-dt * 12));
      const v = (mode === 'hub' ? raw : arpLpL.process(raw, cut, 0.25)) * env * arpGain * accent;
      const idx = (start + k) % totalSamples;
      const vL = v * (1 - pan * 0.55), vR = v * (0.45 + pan * 0.55);
      dryL[idx] += vL * 0.65; dryR[idx] += vR * 0.65;
      fxL[idx]  += vL * 0.85; fxR[idx]  += vR * 0.85;
    }
  }

  // 4. Expressive Sci-Fi Synth Lead (A & B sections with vibrato & portamento shimmer)
  const renderLeadEvents = (events, gainScale, bright) => {
    if (!events || events.length === 0) return;
    const leadLp = new LadderFilter();
    for (const ev of events) {
      const start = Math.floor((ev.step / totalSteps) * totalSamples);
      const dur = Math.floor((ev.len / totalSteps) * totalSamples);
      const freq = midiToFreq(ev.midi);
      let ph1 = 0, ph2 = 0.13, ph3 = 0.5;
      for (let k = 0; k < dur; k++) {
        const dt = k / SR;
        const vib = 1 + 0.0042 * Math.sin(TWO_PI * 5.4 * dt) * Math.min(1, dt * 2.8);
        const f1 = freq * vib, f2 = freq * 1.0045 * vib, f3 = freq * 0.9955 * vib;
        ph1 += f1 / SR; ph2 += f2 / SR; ph3 += f3 / SR;
        const attack = Math.min(1, dt / 0.022);
        const release = Math.min(1, (dur - k) / (0.10 * SR));
        const raw = (blepSaw(ph1, f1 / SR) + blepPulse(ph2, f2 / SR, 0.38) + blepSaw(ph3, f3 / SR) * 0.6) / 2.6;
        const cut = (bright ? 4200 : 2200) * (0.45 + 0.55 * Math.exp(-dt * 2.5));
        const s = leadLp.process(raw, cut, 0.28) * attack * release * gainScale;
        const idx = (start + k) % totalSamples;
        dryL[idx] += s * 0.72; dryR[idx] += s * 0.78;
        fxL[idx]  += s * 0.95; fxR[idx]  += s * 0.95;
      }
    }
  };
  renderLeadEvents(leadA, mode === 'hub' ? 0.14 : mode === 'titan' ? 0.24 : 0.18, mode === 'titan' || mode === 'intense');
  renderLeadEvents(leadB, mode === 'hub' ? 0.17 : mode === 'titan' ? 0.27 : 0.21, true);

  // 5. Drums + Bar-8 & Bar-16 Iconic Synthwave Tom Fills
  if (mode === 'hub') {
    for (let step = 0; step < totalSteps; step++) {
      const sInBar = step % 16;
      const start = Math.floor((step / totalSteps) * totalSamples);
      if (sInBar === 0 || sInBar === 10) addKick(dryL, dryR, start, 0.24, 0.7);
      if (step >= totalSteps / 2 && (sInBar === 4 || sInBar === 12)) {
        addHat(dryL, dryR, start, 0.06, false, rand);
      }
    }
  } else if (mode === 'pit') {
    for (let step = 0; step < totalSteps; step++) {
      const sInBar = step % 16;
      const bar = Math.floor(step / 16);
      const start = Math.floor((step / totalSteps) * totalSamples);
      if (sInBar === 0 || sInBar === 10) addKick(dryL, dryR, start, 0.54, 1.1);
      if (sInBar === 8) addIndustrialClang(fxL, fxR, start, bar % 2 === 0 ? 310 : 265, (bar % 2) * 0.7 + 0.15, 0.24);
      if (sInBar % 4 === 2) addHat(dryL, dryR, start, 0.08, sInBar === 14, rand);
    }
  } else {
    for (let step = 0; step < totalSteps; step++) {
      const sInBar = step % 16;
      const bar = Math.floor(step / 16);
      const isFillBar = (bar === 7 || bar === 15);
      const start = Math.floor((step / totalSteps) * totalSamples);

      // Tom fill on beats 3-4 of bar 8 & bar 16!
      if (isFillBar && sInBar >= 8) {
        if (sInBar === 8)  addSynthTom(fxL, fxR, start, 230, 140, 0.15, 0.44);
        if (sInBar === 10) addSynthTom(fxL, fxR, start, 185, 110, 0.40, 0.46);
        if (sInBar === 12) addSynthTom(fxL, fxR, start, 150, 86,  0.65, 0.48);
        if (sInBar === 14) addSynthTom(fxL, fxR, start, 118, 62,  0.85, 0.52);
        if (sInBar === 15 && (mode === 'intense' || mode === 'titan')) addGatedSnare(fxL, fxR, start, 0.36, rand);
        continue;
      }

      if (sInBar === 0 || sInBar === 4 || sInBar === 8 || sInBar === 12 || (mode === 'titan' && sInBar === 14)) {
        addKick(dryL, dryR, start, mode === 'titan' ? 0.64 : 0.54, mode === 'titan' ? 1.15 : 1.0);
      }
      if (sInBar === 4 || sInBar === 12) {
        addGatedSnare(dryL, dryR, start, mode === 'titan' ? 0.46 : 0.38, rand);
        addGatedSnare(fxL, fxR, start, 0.18, rand);
      }
      if (mode === 'intense' || mode === 'titan') {
        const vel = (sInBar % 4 === 2) ? 0.16 : (sInBar % 2 === 0 ? 0.09 : 0.055);
        addHat(dryL, dryR, start, vel, sInBar === 14, rand);
      } else if (sInBar % 2 === 0) {
        addHat(dryL, dryR, start, sInBar % 4 === 2 ? 0.12 : 0.06, false, rand);
      }
    }
  }

  // Process FX bus through lush circular reverb + dotted-8th ping-pong delay, then mix with tight Dry bus
  const dottedEighth = Math.round(stepSamples * 3);
  const [wetL, wetR] = applySpaceAndWarmth(
    fxL, fxR, dottedEighth,
    mode === 'hub' ? 0.34 : mode === 'pit' ? 0.38 : 0.24,
    mode === 'hub' ? 0.26 : 0.20
  );
  const outL = new Float32Array(totalSamples);
  const outR = new Float32Array(totalSamples);
  for (let i = 0; i < totalSamples; i++) {
    outL[i] = Math.tanh((dryL[i] + wetL[i]) * 1.05) * 0.92;
    outR[i] = Math.tanh((dryR[i] + wetR[i]) * 1.05) * 0.92;
  }
  return [outL, outR];
}

function masterBgm(name, L, R) {
  const rawPath = path.join(TMP_DIR, `${name}_raw.wav`);
  const wavOut = path.join(BGM_DIR, `${name}.wav`);
  const oggOut = path.join(BGM_DIR, `${name}.ogg`);
  writeWavStereo(rawPath, L, R);
  // Game audio standard: -24 LUFS, True Peak <= -1.5 dBTP, gentle warm EQ polish
  const af = 'highpass=f=28,loudnorm=I=-24:TP=-1.5:LRA=7';
  execFileSync('ffmpeg', ['-y', '-hide_banner', '-loglevel', 'error', '-i', rawPath, '-af', af, '-ar', '44100', '-c:a', 'pcm_s16le', wavOut]);
  execFileSync('ffmpeg', ['-y', '-hide_banner', '-loglevel', 'error', '-i', wavOut, '-c:a', 'libvorbis', '-q:a', '6', oggOut]);
}

function masterSfx(name, L, R, targetPeakDb = -3.0) {
  const rawPath = path.join(TMP_DIR, `${name}_raw.wav`);
  const wavOut = path.join(SFX_DIR, `${name}.wav`);
  writeWavStereo(rawPath, L, R);
  const af = `alimiter=limit=${targetPeakDb}dB:level=false:asc=true`;
  execFileSync('ffmpeg', ['-y', '-hide_banner', '-loglevel', 'error', '-i', rawPath, '-af', af, '-ar', '44100', '-c:a', 'pcm_s16le', wavOut]);
}

function generateBgms() {
  // 1. Hub Chill (96 BPM, 16 bars = 40.0s A/B lush midnight safe zone)
  {
    const [L, R] = renderStudioTrack({
      bpm: 96, bars: 16, mode: 'hub', seed: 1011,
      chords: [
        [50, 57, 60, 64], // Dm9
        [46, 53, 57, 62], // Bbmaj7
        [43, 50, 53, 57], // Gm9
        [45, 52, 57, 60], // Am7
        [53, 57, 60, 64], // Fmaj7 (Section B lift!)
        [48, 55, 60, 64], // Cmaj7
        [46, 53, 57, 62], // Bbmaj7
        [45, 50, 55, 57], // Asus4 -> resolves smoothly to Dm9
      ],
      bassPattern: [0.85, 0, 0, 0, 0, 0, 0.55, 0, 0.7, 0, 0, 0, 0.45, 0, 0, 0],
      arpPattern: [0, 2, 3, 1, 2, 4, 3, 2],
      leadA: [
        { step: 16, len: 14, midi: 69 }, { step: 36, len: 10, midi: 67 },
        { step: 48, len: 16, midi: 65 }, { step: 80, len: 12, midi: 64 },
        { step: 96, len: 18, midi: 62 },
      ],
      leadB: [
        { step: 132, len: 12, midi: 72 }, { step: 148, len: 10, midi: 74 },
        { step: 160, len: 16, midi: 76 }, { step: 184, len: 12, midi: 72 },
        { step: 196, len: 16, midi: 69 }, { step: 224, len: 20, midi: 67 },
        { step: 244, len: 10, midi: 69 },
      ]
    });
    masterBgm('bgm_hub_chill', L, R);
  }

  // 2 & 3. Ruins T1-T2 Base + Intense (EXACT 112 BPM, 16 bars = 34.286s vertical layers!)
  const ruinsChords = [
    [50, 53, 57, 62], // Dm
    [46, 50, 53, 58], // Bb
    [53, 57, 60, 65], // F
    [48, 52, 55, 60], // C
    [43, 50, 53, 58], // Gm7 (Section B!)
    [46, 50, 53, 58], // Bb
    [48, 52, 55, 60], // C
    [45, 50, 55, 57], // Asus4
  ];
  {
    const [L, R] = renderStudioTrack({
      bpm: 112, bars: 16, mode: 'base', seed: 2022,
      chords: ruinsChords,
      bassPattern: [0.95, 0, 0.72, 0, 0.88, 0, 0.76, 0, 0.95, 0, 0.72, 0, 0.88, 0, 0.82, 0],
      arpPattern: [0, 1, 2, 3, 2, 1, 3, 2],
      leadA: [
        { step: 0, len: 12, midi: 62 }, { step: 16, len: 8, midi: 65 },
        { step: 24, len: 12, midi: 69 }, { step: 40, len: 16, midi: 67 },
        { step: 64, len: 12, midi: 65 }, { step: 80, len: 8, midi: 64 },
        { step: 96, len: 16, midi: 62 },
      ],
      leadB: [
        { step: 128, len: 12, midi: 67 }, { step: 144, len: 10, midi: 70 },
        { step: 160, len: 14, midi: 69 }, { step: 176, len: 10, midi: 65 },
        { step: 192, len: 14, midi: 67 }, { step: 208, len: 12, midi: 72 },
        { step: 224, len: 18, midi: 69 },
      ]
    });
    masterBgm('bgm_ruins_t1_t2_base', L, R);
  }
  {
    const [L, R] = renderStudioTrack({
      bpm: 112, bars: 16, mode: 'intense', seed: 2023,
      chords: ruinsChords,
      bassPattern: [1.0, 0.52, 0.86, 0.52, 0.94, 0.55, 0.86, 0.62, 1.0, 0.52, 0.86, 0.55, 0.94, 0.60, 0.90, 0.70],
      arpPattern: [0, 2, 3, 4, 3, 2, 5, 4, 1, 3, 4, 5, 4, 3, 2, 1],
      leadA: [
        { step: 0, len: 8, midi: 74 }, { step: 10, len: 6, midi: 77 },
        { step: 16, len: 14, midi: 81 }, { step: 32, len: 12, midi: 79 },
        { step: 48, len: 12, midi: 77 }, { step: 64, len: 10, midi: 76 },
        { step: 80, len: 12, midi: 79 }, { step: 96, len: 16, midi: 81 },
      ],
      leadB: [
        { step: 128, len: 10, midi: 79 }, { step: 140, len: 8, midi: 82 },
        { step: 150, len: 10, midi: 81 }, { step: 164, len: 12, midi: 77 },
        { step: 180, len: 12, midi: 79 }, { step: 196, len: 10, midi: 84 },
        { step: 210, len: 12, midi: 81 }, { step: 226, len: 16, midi: 79 },
        { step: 244, len: 10, midi: 77 },
      ]
    });
    masterBgm('bgm_ruins_t1_t2_intense', L, R);
  }

  // 4. Deep Pit T5 (104 BPM, 16 bars = 36.923s — dark cyberpunk underground tension)
  {
    const [L, R] = renderStudioTrack({
      bpm: 104, bars: 16, mode: 'pit', seed: 2555,
      chords: [
        [50, 53, 57, 64], // Dm(add9)
        [51, 55, 58, 62], // Eb maj7 (Phrygian dark b2!)
        [48, 51, 55, 62], // Cm9
        [45, 49, 52, 57], // A (harmonic tension)
        [50, 53, 57, 62], // Dm
        [46, 50, 53, 58], // Bb
        [51, 55, 58, 62], // Eb
        [45, 49, 55, 57], // A7
      ],
      bassPattern: [0.95, 0, 0.5, 0.7, 0, 0.6, 0.85, 0, 0.95, 0, 0.55, 0, 0.8, 0.5, 0.7, 0],
      arpPattern: [0, -1, 2, 3, -1, 1, 3, 2],
      leadA: [
        { step: 16, len: 18, midi: 65 }, { step: 48, len: 16, midi: 63 },
        { step: 80, len: 18, midi: 62 }, { step: 104, len: 16, midi: 61 },
      ],
      leadB: [
        { step: 136, len: 14, midi: 74 }, { step: 156, len: 12, midi: 75 },
        { step: 176, len: 16, midi: 74 }, { step: 200, len: 14, midi: 70 },
        { step: 224, len: 20, midi: 73 },
      ]
    });
    masterBgm('bgm_deep_pit_t5', L, R);
  }

  // 5. Titan Boss T6 (126 BPM, 16 bars = 30.476s — roaring Darksynth boss battle!)
  {
    const [L, R] = renderStudioTrack({
      bpm: 126, bars: 16, mode: 'titan', seed: 3033,
      chords: [
        [50, 53, 57, 62], // Dm
        [48, 52, 55, 60], // C
        [46, 50, 53, 58], // Bb
        [45, 49, 52, 57], // A
        [43, 50, 53, 58], // Gm (Section B climax!)
        [53, 57, 60, 65], // F
        [51, 55, 58, 63], // Eb
        [45, 49, 52, 55], // A7
      ],
      bassPattern: [1.0, 0.65, 0.92, 0.65, 1.0, 0.65, 0.92, 0.75, 1.0, 0.65, 0.92, 0.65, 1.0, 0.72, 0.96, 0.82],
      arpPattern: [0, 3, 2, 5, 1, 4, 3, 6],
      leadA: [
        { step: 0, len: 8, midi: 74 }, { step: 10, len: 6, midi: 77 },
        { step: 16, len: 14, midi: 81 }, { step: 32, len: 10, midi: 79 },
        { step: 44, len: 8, midi: 76 }, { step: 52, len: 12, midi: 79 },
        { step: 64, len: 10, midi: 77 }, { step: 76, len: 8, midi: 74 },
        { step: 86, len: 10, midi: 70 }, { step: 98, len: 14, midi: 73 },
      ],
      leadB: [
        { step: 128, len: 10, midi: 82 }, { step: 140, len: 8, midi: 81 },
        { step: 150, len: 12, midi: 79 }, { step: 164, len: 10, midi: 81 },
        { step: 176, len: 12, midi: 84 }, { step: 192, len: 12, midi: 82 },
        { step: 206, len: 10, midi: 79 }, { step: 224, len: 14, midi: 81 },
        { step: 240, len: 12, midi: 85 }, // C# high climax!
      ]
    });
    masterBgm('bgm_titan_preview', L, R);
  }
  console.log('Generated & mastered 5 Studio 16-Bar Dark Synthwave BGM tracks (.wav + .ogg).');
}

function generateSfx() {
  // 1. Wood hits (3 variants — richer hollow resonance + crisp splinter snap)
  for (let v = 1; v <= 3; v++) {
    const rand = mulberry32(1000 + v * 17);
    const n = Math.floor(0.20 * SR);
    const L = new Float32Array(n), R = new Float32Array(n);
    const f1 = 168 + v * 15, f2 = 395 + v * 29;
    const lp = new LadderFilter();
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      const knock = Math.sin(TWO_PI * f1 * t) * Math.exp(-t * 34) * 0.62
                  + Math.sin(TWO_PI * f2 * t) * Math.exp(-t * 54) * 0.36
                  + Math.sin(TWO_PI * (f1 * 0.5) * t) * Math.exp(-t * 28) * 0.25;
      const crack = lp.process((rand() * 2 - 1), 1900, 0.35) * Math.exp(-t * 62) * 0.68;
      const s = (knock + crack) * 0.72;
      L[i] = s * 0.98; R[i] = s * 1.02;
    }
    masterSfx(`sfx_hit_wood_0${v}`, L, R);
  }

  // 2. Metal hits (3 variants — crisp FM clang + low impact punch)
  for (let v = 1; v <= 3; v++) {
    const rand = mulberry32(2000 + v * 23);
    const n = Math.floor(0.28 * SR);
    const L = new Float32Array(n), R = new Float32Array(n);
    const base = 510 + v * 48;
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      const sub = Math.sin(TWO_PI * (120 + 60 * Math.exp(-t * 40)) * t) * Math.exp(-t * 28) * 0.38;
      const fm = Math.sin(TWO_PI * base * 1.414 * t) * 2.6 * Math.exp(-t * 24);
      const ring = (Math.sin(TWO_PI * base * t + fm) * 0.48
                 + Math.sin(TWO_PI * base * 2.76 * t) * 0.30 * Math.exp(-t * 19)
                 + Math.sin(TWO_PI * base * 4.18 * t) * 0.22 * Math.exp(-t * 30)) * Math.exp(-t * 13);
      const impact = (rand() * 2 - 1) * Math.exp(-t * 135) * 0.58;
      const s = (sub + ring + impact) * 0.65;
      L[i] = s * 1.03; R[i] = s * 0.97;
    }
    masterSfx(`sfx_hit_metal_0${v}`, L, R);
  }

  // 3. Blocked / Hardness insufficient (2 variants)
  for (let v = 1; v <= 2; v++) {
    const n = Math.floor(0.22 * SR);
    const L = new Float32Array(n), R = new Float32Array(n);
    const f = 135 + v * 14;
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      const thud = Math.sin(TWO_PI * f * t) * Math.exp(-t * 32) * 0.62;
      const lock = (Math.sin(TWO_PI * (960 + v * 45) * t) + Math.sin(TWO_PI * (1440 + v * 45) * t) * 0.4) * Math.exp(-t * 46) * 0.25;
      const s = (thud + lock) * 0.72;
      L[i] = s; R[i] = s;
    }
    masterSfx(`sfx_hit_blocked_0${v}`, L, R);
  }

  // 4. Circular Saw seamless loop (2.0s)
  {
    const rand = mulberry32(3001);
    const n = SR * 2;
    const L = new Float32Array(n), R = new Float32Array(n);
    const lp = new LadderFilter();
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      const mod = 1 + 0.035 * Math.sin(TWO_PI * 3.0 * t);
      const f = 115 * mod;
      const motor = blepSaw(t * f, f / SR) * 0.32 + blepPulse(t * f * 2, (f * 2) / SR, 0.3) * 0.24;
      const grit = lp.process(rand() * 2 - 1, 2600 + 500 * Math.sin(TWO_PI * 5 * t), 0.32) * 0.30;
      const s = (motor + grit) * 0.40;
      L[i] = s * 0.96; R[i] = s * 1.04;
    }
    masterSfx('sfx_saw_loop', L, R, -5.0);
  }

  // 5. Break burst (object shattered — weighty cinematic punch + crystal debris)
  {
    const rand = mulberry32(4001);
    const n = Math.floor(0.50 * SR);
    const L = new Float32Array(n), R = new Float32Array(n);
    const lp = new LadderFilter();
    let ph = 0;
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      ph += (44 + 105 * Math.exp(-t * 22)) / SR;
      const boom = Math.sin(TWO_PI * ph) * Math.exp(-t * 7.5) * 0.68;
      const debris = lp.process(rand() * 2 - 1, 4200 * Math.exp(-t * 4.5) + 420, 0.28) * Math.exp(-t * 7.0) * 0.65;
      const shimmer = (Math.sin(TWO_PI * 880 * t) + Math.sin(TWO_PI * 1318.5 * t) * 0.5) * Math.exp(-t * 18) * 0.16;
      const s = Math.tanh((boom + debris + shimmer) * 1.18) * 0.70;
      L[i] = s * 0.98; R[i] = s * 1.02;
    }
    masterSfx('sfx_break_burst', L, R);
  }

  // 6. Pickup pip (silky crystalline D5 -> A5 blip)
  {
    const n = Math.floor(0.12 * SR);
    const L = new Float32Array(n), R = new Float32Array(n);
    let ph = 0;
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      const f = t < 0.032 ? 587.33 : 880.0;
      ph += f / SR;
      const env = Math.exp(-t * 28) * Math.min(1, t / 0.004);
      const s = (Math.sin(TWO_PI * ph) * 0.72 + Math.sin(TWO_PI * ph * 2) * 0.22 + Math.sin(TWO_PI * ph * 3) * 0.06) * env * 0.60;
      L[i] = s; R[i] = s;
    }
    masterSfx('sfx_pickup_pip', L, R);
  }

  // 7. Sell coin tick
  {
    const n = Math.floor(0.095 * SR);
    const L = new Float32Array(n), R = new Float32Array(n);
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      const env = Math.exp(-t * 40) * Math.min(1, t / 0.002);
      const s = (Math.sin(TWO_PI * 1174.66 * t) * 0.58 + Math.sin(TWO_PI * 1760 * t) * 0.34 + Math.sin(TWO_PI * 2349.3 * t) * 0.14) * env * 0.56;
      L[i] = s; R[i] = s;
    }
    masterSfx('sfx_sell_coin_tick', L, R);
  }

  // 8. Sell complete (lush stereo Dm/Dmaj9 payoff shimmer)
  {
    const n = Math.floor(0.75 * SR);
    const L = new Float32Array(n), R = new Float32Array(n);
    const notes = [587.33, 739.99, 880.0, 1174.66, 1318.51];
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      let sL = 0, sR = 0;
      notes.forEach((f, idx) => {
        const onset = idx * 0.042;
        if (t >= onset) {
          const dt = t - onset;
          const env = Math.exp(-dt * 4.2) * Math.min(1, dt / 0.01);
          const v = Math.sin(TWO_PI * f * dt) * 0.62 + Math.sin(TWO_PI * f * 2 * dt) * 0.22;
          sL += v * env * (idx % 2 === 0 ? 1.0 : 0.72);
          sR += v * env * (idx % 2 === 1 ? 1.0 : 0.72);
        }
      });
      L[i] = sL * 0.24; R[i] = sR * 0.24;
    }
    masterSfx('sfx_sell_complete', L, R);
  }

  // 9. Bag full gentle two-tone warning
  {
    const n = Math.floor(0.34 * SR);
    const L = new Float32Array(n), R = new Float32Array(n);
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      let s = 0;
      if (t < 0.13) s = Math.sin(TWO_PI * 659.25 * t) * Math.exp(-t * 18) * Math.min(1, t / 0.008);
      else if (t >= 0.15) {
        const dt = t - 0.15;
        s = Math.sin(TWO_PI * 493.88 * dt) * Math.exp(-dt * 15) * Math.min(1, dt / 0.008);
      }
      L[i] = s * 0.54; R[i] = s * 0.54;
    }
    masterSfx('sfx_bag_full', L, R);
  }

  // 10. Perk appear & Perk select
  {
    const n = Math.floor(0.62 * SR);
    const L = new Float32Array(n), R = new Float32Array(n);
    const notes = [440, 587.33, 659.25, 880, 1174.66];
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      let sL = 0, sR = 0;
      notes.forEach((f, idx) => {
        const dt = t - idx * 0.045;
        if (dt > 0) {
          const v = (Math.sin(TWO_PI * f * dt) + Math.sin(TWO_PI * f * 2 * dt) * 0.25) * Math.exp(-dt * 4.5) * Math.min(1, dt / 0.014);
          sL += v * (1 - idx * 0.12);
          sR += v * (0.52 + idx * 0.12);
        }
      });
      L[i] = sL * 0.22; R[i] = sR * 0.22;
    }
    masterSfx('sfx_perk_appear', L, R);
  }
  {
    const n = Math.floor(0.48 * SR);
    const L = new Float32Array(n), R = new Float32Array(n);
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      const env = Math.exp(-t * 6.0) * Math.min(1, t / 0.005);
      const s = (Math.sin(TWO_PI * 587.33 * t) + Math.sin(TWO_PI * 880 * t) * 0.8 + Math.sin(TWO_PI * 1318.5 * t) * 0.55) * env * 0.26;
      L[i] = s; R[i] = s;
    }
    masterSfx('sfx_perk_select', L, R);
  }

  // 11. NEW: Dump Trike Electric Motor Loop (2.0s seamless)
  {
    const rand = mulberry32(5001);
    const n = SR * 2;
    const L = new Float32Array(n), R = new Float32Array(n);
    const lp = new LadderFilter();
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      const f = 68 * (1 + 0.02 * Math.sin(TWO_PI * 2 * t));
      const hum = Math.sin(TWO_PI * f * t) * 0.42 + blepSaw(t * f * 2, (f * 2) / SR) * 0.18;
      const whine = Math.sin(TWO_PI * 340 * t) * 0.08;
      const rumble = lp.process(rand() * 2 - 1, 240, 0.2) * 0.25;
      const s = (hum + whine + rumble) * 0.45;
      L[i] = s; R[i] = s;
    }
    masterSfx('sfx_trike_engine_loop', L, R, -6.0);
  }

  // 12. NEW: Dump Trike Hydraulic Unload Cascade (0.65s)
  {
    const rand = mulberry32(5002);
    const n = Math.floor(0.65 * SR);
    const L = new Float32Array(n), R = new Float32Array(n);
    const lp = new LadderFilter();
    const hp = new HighPass();
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      const hiss = hp.process(rand() * 2 - 1, 1800) * Math.exp(-t * 6.5) * 0.30;
      const clatter = lp.process(rand() * 2 - 1, 1200 + 800 * Math.sin(TWO_PI * 14 * t), 0.35) * Math.exp(-t * 4.2) * 0.45;
      const thump = Math.sin(TWO_PI * (90 - 40 * t) * t) * Math.exp(-t * 9) * 0.45;
      const s = (hiss + clatter + thump) * 0.68;
      L[i] = s * 0.96; R[i] = s * 1.04;
    }
    masterSfx('sfx_trike_dump', L, R);
  }

  // 13. NEW: Circular Saw Overheat Vent (0.55s)
  {
    const rand = mulberry32(5003);
    const n = Math.floor(0.55 * SR);
    const L = new Float32Array(n), R = new Float32Array(n);
    const hp = new HighPass();
    let ph = 0;
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      ph += (680 * Math.exp(-t * 3.5) + 120) / SR;
      const whine = Math.sin(TWO_PI * ph) * Math.exp(-t * 5.2) * 0.34;
      const steam = hp.process(rand() * 2 - 1, 2400) * Math.exp(-t * 4.5) * Math.min(1, t / 0.02) * 0.48;
      const s = (whine + steam) * 0.65;
      L[i] = s; R[i] = s;
    }
    masterSfx('sfx_saw_overheat', L, R);
  }

  // 14. NEW: Sci-Fi UI Click (0.06s)
  {
    const n = Math.floor(0.06 * SR);
    const L = new Float32Array(n), R = new Float32Array(n);
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      const env = Math.exp(-t * 85) * Math.min(1, t / 0.0015);
      const s = (Math.sin(TWO_PI * 1480 * t) * 0.6 + Math.sin(TWO_PI * 2220 * t) * 0.4) * env * 0.50;
      L[i] = s; R[i] = s;
    }
    masterSfx('sfx_ui_click', L, R);
  }

  console.log('Generated & limited 20 upgraded Phase 1/2 SFX .wav files.');
}

function syncToUnity() {
  if (!fs.existsSync(UNITY_AUDIO)) return;
  fs.mkdirSync(path.join(UNITY_AUDIO, 'bgm'), { recursive: true });
  fs.mkdirSync(path.join(UNITY_AUDIO, 'sfx'), { recursive: true });
  for (const f of fs.readdirSync(BGM_DIR)) {
    fs.copyFileSync(path.join(BGM_DIR, f), path.join(UNITY_AUDIO, 'bgm', f));
  }
  for (const f of fs.readdirSync(SFX_DIR)) {
    fs.copyFileSync(path.join(SFX_DIR, f), path.join(UNITY_AUDIO, 'sfx', f));
  }
  if (fs.existsSync(UNITY_ART)) {
    for (const f of fs.readdirSync(TEX_DIR)) {
      fs.copyFileSync(path.join(TEX_DIR, f), path.join(UNITY_ART, f));
    }
  }
  console.log('Synced upgraded textures & audio byte-for-byte into UnityProject/Assets/_Project/.');
}

generateTextures();
generateBgms();
generateSfx();
syncToUnity();
fs.rmSync(TMP_DIR, { recursive: true, force: true });
console.log('ALL STUDIO v2 ART & AUDIO ASSETS GENERATED AND SYNCED.');
