// Yılan gövde dokusu (2026-12-07, kullanıcı: "pulu sen çiz. Uygun bir görüntü oluştur").
// Döşenebilir 1024x1024 PNG: u (en) boyunca ortada bölmeli açık karın şeridi, yanlarda kiremit gibi binen yeşil pullar;
// v (boy) baştan kuyruğa. Her piksel 4x4 örneklenir (kenar yumuşatma). Kullanım: node tools/yilan-pul.js <çıktı.png>
const fs = require('fs');
const zlib = require('zlib');

const N = 1024, SS = 4;
const out = process.argv[2] || 'Assets/KatKat/Resources/Models/Snake/body_color.png';

const BELLY = 0.135;           // şeridin yarı eni (u)
const PLATES = 9;              // döşeme başına karın plakası
const COLS = 8, ROWS = 10;     // yan pullar (u ve v boyunca döşeme başına)

const mix = (a, b, t) => a + (b - a) * t;
const mixc = (a, b, t) => [mix(a[0], b[0], t), mix(a[1], b[1], t), mix(a[2], b[2], t)];
const clamp = (x, a = 0, b = 1) => Math.max(a, Math.min(b, x));
const smooth = (a, b, x) => { const t = clamp((x - a) / (b - a)); return t * t * (3 - 2 * t); };
const hex = h => [parseInt(h.slice(1, 3), 16) / 255, parseInt(h.slice(3, 5), 16) / 255, parseInt(h.slice(5, 7), 16) / 255];

const G_DARK = hex('#1f6a12'), G_MID = hex('#46b21e'), G_LIGHT = hex('#8fe33c'), G_SHINE = hex('#d9ff9a');
const B_DARK = hex('#5f8a1c'), B_MID = hex('#9cc634'), B_LIGHT = hex('#b0d644'); // şerit: beyaz parlaklık az (2026-12-07)

function hash(x, y) { const s = Math.sin(x * 127.1 + y * 311.7) * 43758.5453; return s - Math.floor(s); }

// Karın şeridi: yuvarlak köşeli plakalar, aralarda koyu oluk, üstte parlak bant.
function belly(u, v) {
    const x = (u - 0.5) / BELLY;                     // -1..1
    const pv = v * PLATES, k = pv - Math.floor(pv);  // plaka içi 0..1 (0 baş tarafı)
    const edgeX = Math.abs(x);
    const groove = smooth(0.0, 0.10, k) * smooth(1.0, 0.86, k);      // plaka arası oluk
    const side = smooth(1.0, 0.82, edgeX);                            // şeridin yan kenarı
    let c = mixc(B_MID, B_LIGHT, smooth(0.55, 0.0, edgeX) * 0.8);
    c = mixc(c, B_DARK, (1 - groove) * 0.75);
    // plakanın baş tarafında parlak yay
    const hl = Math.exp(-Math.pow((k - 0.28) / 0.1, 2)) * smooth(0.85, 0.2, edgeX);
    c = mixc(c, B_LIGHT, hl * 0.35);
    c = mixc(B_DARK, c, side);
    return c;
}

// Yan pullar: altıgen kaydırmalı ızgara; her pul kuyruğa doğru yuvarlak uçlu (U) biçim, baş taraftaki pul üstte.
function scale(u, v) {
    const pr = v * ROWS;
    let best = null;
    const r0 = Math.floor(pr);
    for (let dr = -1; dr <= 1; dr++) {
        const r = r0 + dr;
        const off = (((r % 2) + 2) % 2) * 0.5;
        const pc = u * COLS - off;
        const c0 = Math.floor(pc);
        for (let dc = -1; dc <= 1; dc++) {
            const c = c0 + dc;
            const cu = (c + 0.5 + off) / COLS, cv = (r + 0.42) / ROWS;
            let du = (u - cu) * COLS, dvv = (v - cv) * ROWS;
            // U biçimi: baş tarafı geniş/düz, kuyruk tarafı yuvarlak
            const ry = dvv < 0 ? 0.95 : 0.78, rx = 0.62 + 0.08 * clamp(-dvv);
            const d = Math.sqrt((du / rx) * (du / rx) + (dvv / ry) * (dvv / ry));
            if (d > 1) continue;
            // baş taraftaki (küçük r) pul üstte
            if (best === null || r < best.r) best = { r, c, d, du, dv: dvv };
        }
    }
    if (best === null) return G_DARK;
    const { d, du, dv } = best;
    const jitter = (hash(((best.r % ROWS) + ROWS) % ROWS, ((best.c % COLS) + COLS) % COLS) - 0.5) * 0.12; // döşeme sınırında dikişsiz
    let col = mixc(G_MID, G_LIGHT, clamp(0.65 - dv * 0.6 + jitter));
    col = mixc(col, G_DARK, smooth(0.62, 1.0, d) * 0.85);              // kenara doğru koyu
    const sh = Math.exp(-((du + 0.12) * (du + 0.12) / 0.05 + (dv + 0.25) * (dv + 0.25) / 0.03));
    col = mixc(col, G_SHINE, sh * 0.75);                               // parlak nokta
    col = mixc(col, mixc(G_DARK, [0, 0, 0], 0.4), smooth(0.9, 1.0, d) * 0.9); // ince koyu çizgi
    return col;
}

function shade(u, v) {
    const x = Math.abs(u - 0.5);
    if (x < BELLY) return belly(u, v);
    let c = scale(u, v);
    // şeride bitişik koyu bant (geçiş)
    c = mixc(c, G_DARK, smooth(BELLY + 0.03, BELLY, x) * 0.7);
    return c;
}

const rows = Buffer.alloc((N * 4 + 1) * N);
for (let y = 0; y < N; y++) {
    rows[y * (N * 4 + 1)] = 0;
    for (let x = 0; x < N; x++) {
        let r = 0, g = 0, b = 0;
        for (let sy = 0; sy < SS; sy++)
            for (let sx = 0; sx < SS; sx++) {
                const u = (x + (sx + 0.5) / SS) / N, v = (y + (sy + 0.5) / SS) / N;
                const c = shade(u, v);
                r += c[0]; g += c[1]; b += c[2];
            }
        const o = y * (N * 4 + 1) + 1 + x * 4, n = SS * SS;
        rows[o] = Math.round(clamp(r / n) * 255);
        rows[o + 1] = Math.round(clamp(g / n) * 255);
        rows[o + 2] = Math.round(clamp(b / n) * 255);
        rows[o + 3] = 255;
    }
}

const crcTable = new Uint32Array(256).map((_, n) => { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1; return c >>> 0; });
const crc = buf => { let c = 0xffffffff; for (const b of buf) c = crcTable[(c ^ b) & 0xff] ^ (c >>> 8); return (c ^ 0xffffffff) >>> 0; };
const chunk = (type, data) => {
    const len = Buffer.alloc(4); len.writeUInt32BE(data.length);
    const td = Buffer.concat([Buffer.from(type), data]);
    const c = Buffer.alloc(4); c.writeUInt32BE(crc(td));
    return Buffer.concat([len, td, c]);
};
const ihdr = Buffer.alloc(13);
ihdr.writeUInt32BE(N, 0); ihdr.writeUInt32BE(N, 4); ihdr[8] = 8; ihdr[9] = 6; ihdr[10] = 0; ihdr[11] = 0; ihdr[12] = 0;
fs.writeFileSync(out, Buffer.concat([
    Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]),
    chunk('IHDR', ihdr), chunk('IDAT', zlib.deflateSync(rows, { level: 9 })), chunk('IEND', Buffer.alloc(0)),
]));
console.log('yazıldı ' + out);
