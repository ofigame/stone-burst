// Blok indirme teması: kullanıcının verdiği tema sayfasından (1536 × 1024, mor referansla aynı düzen) oyunun kullandığı parçaları keser.
// 2026-12-07 (kullanıcı: "bu temayıda uygular mısın", "bu temalar 10 bölümde bir değişecek", "başka temalarda vericem. yine yanlardaki
// borderları kaldır mor ile aynı tarz olacak tamamen"): oyundaki düzen (tam genişlik tahta, yan çerçevesiz, ince üst/alt bant) aynı kalır;
// yalnız görseller ve kodla çizilen renkler temaya geçer. Mor tema Resources/DropRef'tedir (0. tema); diğerleri Resources/DropThemes/<ad>.
//
// Kullanım: node tools/drop-theme.js <ad> <tema sayfası.png> [arka plan.png]
//   → Assets/KatKat/Resources/DropThemes/<ad>/ (bar, star0-2, pause, moves, goalpanel, goalslot, goalbadge, chevron, socket, base, frame,
//      fill, bg, theme.json) ve DropThemes/list.txt'ye ad eklenir (sıra = 10 bölümlük dönüşüm sırası, mor en başta).
// Arka plan verilmezse temanın renginde koyu dikey geçiş çizilir.
const fs = require("fs"), cp = require("child_process"), path = require("path");
const [, , NAME, SHEET, BG] = process.argv;
if (!NAME || !SHEET) { console.log("node tools/drop-theme.js <ad> <sayfa.png> [arkaplan.png]"); process.exit(1); }
const ROOT = "Assets/KatKat/Resources/DropThemes", OUT = path.join(ROOT, NAME);
fs.mkdirSync(OUT, { recursive: true });

function readPng(file, w, h) {
  const info = cp.execFileSync("ffprobe", ["-v", "error", "-show_entries", "stream=width,height", "-of", "csv=p=0", file]).toString().trim().split(",");
  const W = +info[0], H = +info[1];
  const d = cp.execFileSync("ffmpeg", ["-v", "error", "-i", file, "-f", "rawvideo", "-pix_fmt", "rgba", "-"], { maxBuffer: W * H * 4 + 1024 });
  return { w: W, h: H, d };
}
const SH = readPng(SHEET);
if (SH.w !== 1536 || SH.h !== 1024) console.log(`uyarı: sayfa ${SH.w}×${SH.h} (beklenen 1536×1024)`);
const W = SH.w, H = SH.h, S = SH.d;
const get = (x, y) => { if (x < 0 || y < 0 || x >= W || y >= H) return [0, 0, 0, 0]; const i = (y * W + x) * 4; return [S[i], S[i + 1], S[i + 2], S[i + 3]]; };
const img = (w, h) => ({ w, h, d: Buffer.alloc(w * h * 4) });
const px = (o, x, y) => { const i = (y * o.w + x) * 4; return [o.d[i], o.d[i + 1], o.d[i + 2], o.d[i + 3]]; };
const put = (o, x, y, p) => o.d.set(p.map(v => Math.max(0, Math.min(255, Math.round(v)))), (y * o.w + x) * 4);
function crop(x0, y0, w, h) { const o = img(w, h); for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) o.d.set(get(x0 + x, y0 + y), (y * w + x) * 4); return o; }
function fixAlpha(o) { for (let i = 3; i < o.d.length; i += 4) o.d[i] = o.d[i] >= 248 ? 255 : o.d[i]; return o; }
function save(o, name) { const raw = path.join(OUT, name + ".raw"); fs.writeFileSync(raw, o.d); cp.execSync(`ffmpeg -y -loglevel error -f rawvideo -pix_fmt rgba -s ${o.w}x${o.h} -i "${raw}" -frames:v 1 "${path.join(OUT, name + ".png")}"`); fs.unlinkSync(raw); console.log(name, o.w + "x" + o.h); }
function bbox([x0, y0, x1, y1], t) { let a = 1e9, c = 1e9, d = -1, e = -1; for (let y = y0; y < y1; y++) for (let x = x0; x < x1; x++) if (get(x, y)[3] > t) { a = Math.min(a, x); c = Math.min(c, y); d = Math.max(d, x); e = Math.max(e, y); } return [a, c, d, e]; }
const sst = (a, b, x) => { const t = Math.max(0, Math.min(1, (x - a) / (b - a))); return t * t * (3 - 2 * t); };
function rrect(x, y, l, t, r, b, rad) { const cx = (l + r) / 2, cy = (t + b) / 2, hx = (r - l) / 2 - rad, hy = (b - t) / 2 - rad; const qx = Math.abs(x - cx) - hx, qy = Math.abs(y - cy) - hy; return Math.hypot(Math.max(qx, 0), Math.max(qy, 0)) + Math.min(Math.max(qx, qy), 0) - rad; }
const lerp3 = (a, b, t) => a.map((v, k) => v + (b[k] - v) * t);
const dist = (a, b) => Math.max(Math.abs(a[0] - b[0]), Math.abs(a[1] - b[1]), Math.abs(a[2] - b[2]));

// Koyu iç alan rengi (yıldız oluğu, yuva içi): temanın tonunda, gümüşte de hafif renkli.
const darkC = l => hsl2rgb([HUE, Math.max(0.4, Math.min(0.85, 0.75 * SAT)), l]).map(Math.round);
const darkAt = t => { const a = darkC(0.09), b = darkC(0.2); const k = Math.min(1, Math.max(0, t)); return [0, 1, 2].map(i => Math.round(a[i] + (b[i] - a[i]) * k)); };
const isGold = p => p[3] > 120 && p[0] > 170 && p[1] > 110 && p[0] - p[2] > 70;
// ---- Renk: mor temanın kodla çizilen renkleri tema rengine döndürülür (ton kayması; açıklık ve doygunluk korunur).
function rgb2hsl([r, g, b]) { r /= 255; g /= 255; b /= 255; const M = Math.max(r, g, b), m = Math.min(r, g, b), l = (M + m) / 2; let h = 0, s = 0; if (M !== m) { const d = M - m; s = l > 0.5 ? d / (2 - M - m) : d / (M + m); h = M === r ? (g - b) / d + (g < b ? 6 : 0) : M === g ? (b - r) / d + 2 : (r - g) / d + 4; h *= 60; } return [h, s, l]; }
function hsl2rgb([h, s, l]) { h = ((h % 360) + 360) % 360 / 360; const f = (p, q, t) => { t = (t + 1) % 1; return t < 1 / 6 ? p + (q - p) * 6 * t : t < 1 / 2 ? q : t < 2 / 3 ? p + (q - p) * (2 / 3 - t) * 6 : p; }; if (s === 0) return [l * 255, l * 255, l * 255]; const q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q; return [f(p, q, h + 1 / 3) * 255, f(p, q, h) * 255, f(p, q, h - 1 / 3) * 255]; }
// Temanın anahtar rengi: görev panelinin gövdesi (morda 177,31,227). Ton bu renge döner; doygunluk oranla ölçeklenir (gümüş temada
// gri), açık temada renkler biraz açılır.
const PURPLE_KEY = rgb2hsl([177, 31, 227]), KEY = rgb2hsl(get(1300, 40));
const HUE = KEY[0], PURPLE_HUE = PURPLE_KEY[0], SAT = (r => r < 1 ? r * r : Math.min(1.3, r))(KEY[1] / PURPLE_KEY[1]), DL = Math.max(0, KEY[2] - PURPLE_KEY[2]) * 0.6;
const adj = (h, sat, l) => hsl2rgb([h, Math.min(1, sat * SAT), Math.min(0.97, l + DL)]).map(Math.round);
// Zemin renkleri doğrudan temanın tonunda (mordan döndürünce yeşile kayıyordu).
const toHue = c => { const [, sat, l] = rgb2hsl(c); return adj(HUE, sat, l); };
const shift = c => { const [h, sat, l] = rgb2hsl(c); return adj(h + HUE - PURPLE_HUE, sat, l); };
console.log("anahtar", get(1300, 40).slice(0, 3).join(","), "ton", HUE.toFixed(0), "doygunluk x", SAT.toFixed(2), "açıklık +", DL.toFixed(2));

// ---- Çerçeve: iç alan (açık zemin) merkezden taşma dolgusuyla bulunur; iç kenarın dışı (bantlar ve köşe kulakları) kalır.
const frameBox = bbox([0, 195, 625, 1020], 40);
const fcx = (frameBox[0] + frameBox[2]) >> 1, fcy = (frameBox[1] + frameBox[3]) >> 1;
const inner = (() => {
  const light = p => p[3] > 200 && p[2] > 70 && (p[0] + p[1] + p[2]) / 3 > 100, seen = new Uint8Array(W * H), st = [[fcx, fcy]]; let l = 1e9, t = 1e9, r = -1, b = -1;
  while (st.length) { const [x, y] = st.pop(); if (x < frameBox[0] || y < frameBox[1] || x > frameBox[2] || y > frameBox[3]) continue; const i = y * W + x; if (seen[i]) continue; const p = get(x, y); if (!light(p)) continue; seen[i] = 1; l = Math.min(l, x); r = Math.max(r, x); t = Math.min(t, y); b = Math.max(b, y); st.push([x + 1, y], [x - 1, y], [x, y + 1], [x, y - 1]); }
  return [l, t, r, b];
})();
// İç kenarın gölgeli ilk sıraları da zemin (lila ton, mavi baskın): dört yana orta çizgiden genişletilir.
{ const lav = p => p[3] > 200 && p[2] > 150 && p[2] > p[0] + 15 && p[2] > p[1] + 10 && Math.min(p[0], p[1]) > 90;
  const mx = (inner[0] + inner[2]) >> 1, my = (inner[1] + inner[3]) >> 1;
  while (lav(get(mx, inner[1] - 1))) inner[1]--; while (lav(get(mx, inner[3] + 1))) inner[3]++;
  while (lav(get(inner[0] - 1, my))) inner[0]--; while (lav(get(inner[2] + 1, my))) inner[2]++; }
const PAD = 8, fx0 = frameBox[0] - PAD, fy0 = frameBox[1] - PAD, FW = frameBox[2] - frameBox[0] + 1 + 2 * PAD, FH = frameBox[3] - frameBox[1] + 1 + 2 * PAD;
const fin = { l: inner[0] - fx0, t: inner[1] - fy0, r: fx0 + FW - 1 - inner[2], b: fy0 + FH - 1 - inner[3] };
{
  const o = fixAlpha(crop(fx0, fy0, FW, FH)), rad = 24 * (inner[2] - inner[0]) / 460;
  for (let y = 0; y < o.h; y++) for (let x = 0; x < o.w; x++) {
    const d = rrect(x + 0.5, y + 0.5, fin.l - 7, fin.t - 7, FW - fin.r + 7, FH - fin.b + 7, rad + 7);
    if (d < 1.5) { const p = px(o, x, y); const k = d < -0.5 ? 0 : (d + 0.5) / 2; put(o, x, y, [p[0], p[1], p[2], p[3] * k]); }
  }
  // İç kenara yakın gölgeli zemin kalıntısı (lila/gri-mavi, kırmızı ve yeşil kanalı yüksek) silinir.
  for (let y = 0; y < o.h; y++) for (let x = 0; x < o.w; x++) {
    const d = rrect(x + 0.5, y + 0.5, fin.l, fin.t, FW - fin.r, FH - fin.b, rad); if (d > 16) continue;
    const p = px(o, x, y); if (p[3] > 0 && p[2] > p[0] + 8 && Math.min(p[0], p[1]) > 70) put(o, x, y, [0, 0, 0, 0]);
  }
  // Çerçeveye bağlı olmayan parçalar (komşu düğmelerin ışıltısı) silinir: alt bandın ortasından opak komşuluk dolgusu.
  { const keep = new Uint8Array(o.w * o.h), st = []; let sy = o.h - 1; while (sy > 0 && px(o, o.w >> 1, sy)[3] < 200) sy--; st.push([o.w >> 1, sy - 4]);
    while (st.length) { const [x, y] = st.pop(); if (x < 0 || y < 0 || x >= o.w || y >= o.h) continue; const i = y * o.w + x; if (keep[i] || px(o, x, y)[3] < 16) continue; keep[i] = 1; st.push([x + 1, y], [x - 1, y], [x, y + 1], [x, y - 1]); }
    for (let i = 0; i < o.w * o.h; i++) if (!keep[i]) o.d.fill(0, i * 4, i * 4 + 4); }
  save(o, "frame");
  // Alt bandın orta sütundaki kalınlığı (iç kenardan son opak piksele).
  let yb = o.h - 1; while (yb > 0 && px(o, o.w >> 1, yb)[3] <= 128) yb--;
  var bandB = yb - (FH - fin.b) + 1;
}
// Morda alt bant orta sütunda 46 px = 0,438 hücre (FramePxPerCell 105): her temada bant aynı kalınlıkta görünsün.
const frame = { texW: FW, texH: FH, inL: fin.l, inT: fin.t, inR: fin.r, inB: fin.b,
  sliceL: Math.round(FW * 200 / 575), sliceR: Math.round(FW * 200 / 575), sliceT: Math.round(FH * 200 / 787), sliceB: fin.b + 5,
  pxPerCell: +(bandB / (46 / 105)).toFixed(1) };
console.log("çerçeve", JSON.stringify(frame));

// ---- Karolar (boş ve soru işaretli): gövde sınırına göre 164 × 172 (gövde 148 × 152).
const TW = 164, TH = 172, BW = 148, BH = 152, ML = 8, MT = 6;
function sample(x, y) { const x0 = Math.floor(x), y0 = Math.floor(y), fx = x - x0, fy = y - y0; const a = get(x0, y0), b = get(x0 + 1, y0), c = get(x0, y0 + 1), d = get(x0 + 1, y0 + 1); return a.map((v, k) => (v * (1 - fx) + b[k] * fx) * (1 - fy) + (c[k] * (1 - fx) + d[k] * fx) * fy); }
function tileImg(region) { const [l, t, r, b] = bbox(region, 235); const sx = (r - l + 1) / BW, sy = (b - t + 1) / BH; const o = img(TW, TH);
  for (let y = 0; y < TH; y++) for (let x = 0; x < TW; x++) { const p = sample(l + (x - ML + 0.5) * sx - 0.5, t + (y - MT + 0.5) * sy - 0.5); put(o, x, y, [p[0], p[1], p[2], p[3] >= 246 ? 255 : p[3]]); }
  return o; }
// Karolar temaya göre kesilmez: bütün temalarda mor temanın karosu (DropRef/tile_empty, tile_q) kullanılır (kullanıcı, 2026-12-07).


// ---- Üst sıra.
// Merkezdeki parçaya bağlı olmayan kırıntılar (komşu parçaların ışıltısı) silinir.
function keepMain(o) { const keep = new Uint8Array(o.w * o.h), st = [[o.w >> 1, o.h >> 1]]; while (st.length) { const [x, y] = st.pop(); if (x < 0 || y < 0 || x >= o.w || y >= o.h) continue; const i = y * o.w + x; if (keep[i] || px(o, x, y)[3] < 16) continue; keep[i] = 1; st.push([x + 1, y], [x - 1, y], [x, y + 1], [x, y - 1]); } for (let i = 0; i < o.w * o.h; i++) if (!keep[i]) o.d.fill(0, i * 4, i * 4 + 4); return o; }
// Mor temadaki kesimin en/boy oranında, sınır kutusunu ortalayarak (oyun parçayı sabit boyda gösterir).
function cutAspect(region, t, aw, ah) { const [a, c, d, e] = bbox(region, t); let w = d - a + 9, h = e - c + 9; if (w / h < aw / ah) w = Math.round(h * aw / ah); else h = Math.round(w * ah / aw); const cx = (a + d) / 2, cy = (c + e) / 2; return keepMain(fixAlpha(crop(Math.round(cx - w / 2), Math.round(cy - h / 2), w, h))); }
function cut(region, t, pad) { const [a, c, d, e] = bbox(region, t); return fixAlpha(crop(a - pad, c - pad, d - a + 1 + 2 * pad, e - c + 1 + 2 * pad)); }
save(cutAspect([20, 10, 228, 200], 200, 166, 166), "pause");
function diffuse(o, mask, it) { const w = o.w, h = o.h; const f = new Float32Array(w * h * 3); for (let i = 0; i < w * h; i++) for (let k = 0; k < 3; k++) f[i * 3 + k] = o.d[i * 4 + k];
  for (let n = 0; n < it; n++) for (let y = 1; y < h - 1; y++) for (let x = 1; x < w - 1; x++) { const i = y * w + x; if (!mask[i]) continue; for (let k = 0; k < 3; k++) f[i * 3 + k] = (f[(i - 1) * 3 + k] + f[(i + 1) * 3 + k] + f[(i - w) * 3 + k] + f[(i + w) * 3 + k]) / 4; }
  for (let i = 0; i < w * h; i++) if (mask[i]) { for (let k = 0; k < 3; k++) o.d[i * 4 + k] = Math.round(f[i * 3 + k]); o.d[i * 4 + 3] = 255; } }
function textMask(o, x0, x1, y0, y1, grow) { const w = o.w, m = new Uint8Array(w * o.h); for (let y = y0; y <= y1; y++) for (let x = x0; x <= x1; x++) { const p = px(o, x, y); if (p[0] > 200 && p[1] > 200 && p[2] > 200) for (let dy = -grow; dy <= grow; dy++) for (let dx = -grow; dx <= grow; dx++) { const X = x + dx, Y = y + dy; if (X >= x0 - grow && X <= x1 + grow && Y >= y0 - grow && Y <= y1 + grow && dx * dx + dy * dy <= grow * grow) m[Y * w + X] = 1; } } return m; }
{ // Hamle kalkanı: ortadaki "20" silinir.
  const o = cutAspect([222, 10, 420, 200], 200, 166, 170);
  const mid = px(o, o.w >> 1, Math.round(o.h * 0.62)); // yazının altında gövde rengi; gövde açıksa (yazı yok) silme yapılmaz
  if (Math.min(mid[0], mid[1], mid[2]) < 180) diffuse(o, textMask(o, Math.round(o.w * 0.2), Math.round(o.w * 0.8), Math.round(o.h * 0.22), Math.round(o.h * 0.75), 6), 900);
  save(o, "moves");
}
{ // İlerleme çubuğu (oyun 638 × 140 bekler; oluk x 26–611, y 53–109): yazı ve yıldızlar silinir, yıldızlar ayrı.
  const X = 424, Y = 38, w = 638, h = 140; const o = fixAlpha(crop(X, Y, w, h)), orig = fixAlpha(crop(X, Y, w, h));
  const stars = [[576, 683], [786, 883], [921, 1018]];
  for (let x = 540 - X; x <= 1012 - X; x++) for (let y = 0; y < h; y++) put(o, x, y, px(orig, 520 - X, y));
  const trough = px(orig, 520 - X, 120 - Y);
  for (let x = 1013 - X; x < w; x++) for (let y = 0; y < h; y++) { const p = px(o, x, y), q = px(orig, 520 - X, y); if (p[3] > 200 && q[3] > 200 && dist(p, trough) < 70 && dist(q, trough) < 70) put(o, x, y, q); }
  stars.forEach(([x0, x1], i) => {
    const sw = x1 - x0 + 1, sh = 113 - Y; const s = img(sw, sh);
    for (let y = 0; y < sh; y++) for (let x = 0; x < sw; x++) {
      const c = px(orig, x0 - X + x, y), e = px(o, x0 - X + x, y);
      if (e[3] < 10) { put(s, x, y, c); continue; }
      const a = sst(30, 80, dist(c, e)); if (a <= 0) continue;
      put(s, x, y, [0, 1, 2].map(k => (c[k] - (1 - a) * e[k]) / a).concat([a * 255]));
    }
    save(s, "star" + i);
  });
  // Oluk içi koyu (kullanıcı: "yıldız alanı ve roket alanlarının iç kısımları koyu olsun"); altın kenar korunur.
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) { const d = rrect(x + 0.5, y + 0.5, 26, 53, 612, 110, 27); if (d > 0) continue; const p = px(o, x, y); if (isGold(p) && d > -9) continue; put(o, x, y, darkAt((y - 53) / 57).concat([255])); }
  save(o, "bar");
}
{ // Görev paneli: sol kapak + orta şerit (9 dilim) + sağ kapak. Orta sütun: kapak ile ilk yuva arasında panel rengi olan sütun.
  const [L, T, R, B] = bbox([1065, 5, 1530, 232], 40); const Y = T - 1, h = 200; const cap = 56, mid = 16;
  let mc = L + 64; for (let x = L + 50; x < L + 80; x++) { const p = get(x, Y + 25); if (p[3] > 240 && dist(p, get(1300, Y + 22)) < 40) { mc = x; break; } }
  const o = img(cap * 2 + mid, h);
  for (let y = 0; y < h; y++) { for (let x = 0; x < cap; x++) { put(o, x, y, get(L + x, Y + y)); put(o, cap + mid + x, y, get(R - cap + 1 + x, Y + y)); } for (let x = 0; x < mid; x++) put(o, cap + x, y, get(mc, Y + y)); }
  save(fixAlpha(o), "goalpanel");
  console.log("görev paneli", L, T, R, B, "orta sütun", mc);
}
// Görev yuvası ve sayı rozeti: mor temadakiyle aynı çizim, tema tonunda.
function rounded(w, h, rad, layers) { const o = img(w, h); for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) { const d = rrect(x + 0.5, y + 0.5, 0, 0, w, h, rad); let col = null; for (const L of layers) if (d < -L.inset + 0.5) col = L.color(y / h, d); if (col) put(o, x, y, [col[0], col[1], col[2], 255 * Math.min(1, 0.5 - d)]); } return o; }
save(rounded(136, 136, 22, [
  { inset: 0, color: () => shift([62, 12, 60]) },
  { inset: 1.5, color: (t) => lerp3([255, 229, 90], [226, 104, 4], Math.min(1, t * 1.4)) },
  { inset: 5.5, color: () => shift([48, 4, 56]) },
  { inset: 7.5, color: (t) => shift(lerp3([70, 14, 100], [82, 17, 120], t)) },
]), "goalslot");
save(rounded(76, 58, 20, [
  { inset: 0, color: () => shift([60, 10, 50]) },
  { inset: 1.5, color: (t) => lerp3([255, 225, 110], [225, 110, 8], t) },
  { inset: 5, color: () => shift([70, 20, 100]) },
  { inset: 6.5, color: (t) => shift(lerp3([150, 50, 210], [110, 26, 165], t)) },
]), "goalbadge");
const troughClear = get(520, 120)[3] < 100;
{ // İlerleme dolgusu.
  const w = 64, h = 44; const o = img(w, h);
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
    const d = rrect(x + 0.5, y + 0.5, 0, 0, w, h, 20); if (d > 0.5) continue; const t = y / h;
    let c = lerp3([255, 150, 255], [196, 60, 236], Math.min(1, t * 1.3)); if (t > 0.75) c = lerp3(c, [150, 30, 200], (t - 0.75) / 0.25);
    if (t > 0.12 && t < 0.32) c = lerp3(c, [255, 235, 255], 0.35);
    if (troughClear) c = lerp3([255, 228, 110], [232, 140, 12], Math.min(1, t * 1.2)); // oluğu saydam temada altın dolgu
    put(o, x, y, (troughClear ? c.map(Math.round) : shift(c)).concat([255 * Math.min(1, 0.5 - d)]));
  }
  save(o, "fill");
}

// ---- Ok, yuva halkası, kristalli taban.
save(cutAspect([1268, 500, 1425, 638], 200, 120, 110), "chevron");
// Yuva halkaları: üst/sol/sağ kenarlarından daire (alt uçları tabanın kristalleriyle karışabilir).
function ring(region) { const [a, c, d] = bbox(region, 200); const R = (d - a) / 2; return { cx: (a + d) / 2, cy: c + R, R }; }
const RL = ring([1185, 628, 1345, 770]), RR = ring([1345, 628, 1515, 770]);
const inRing = (g, X, Y, pad) => { const r = Math.hypot(X - g.cx, Y - g.cy); return r <= g.R + pad && r >= g.R - 26 - pad; };
{ // Yuva halkası: yalnız halka bandı (içi ve dışındaki kristal/ışıltı silinir).
  const s = Math.round(2 * RL.R + 14), x0 = Math.round(RL.cx - s / 2), y0 = Math.round(RL.cy - s / 2); const o = fixAlpha(crop(x0, y0, s, s));
  for (let y = 0; y < o.h; y++) for (let x = 0; x < o.w; x++) if (!inRing(RL, x0 + x + 0.5, y0 + y + 0.5, 5)) put(o, x, y, [0, 0, 0, 0]);
  // İçi koyu disk, halka üstte.
  for (let y = 0; y < o.h; y++) for (let x = 0; x < o.w; x++) { const r = Math.hypot(x0 + x + 0.5 - RL.cx, y0 + y + 0.5 - RL.cy); if (r > RL.R - 14) continue; const p = px(o, x, y), a = p[3] / 255, dk = darkAt(0.35 + 0.65 * (y / o.h)); put(o, x, y, [0, 1, 2].map(k => Math.round(p[k] * a + dk[k] * (1 - a))).concat([255])); }
  save(o, "socket"); console.log("halka", JSON.stringify(RL), JSON.stringify(RR));
}
{ // Taban: üstündeki yuva halkalarının alt uçları (altın, kristal değil) silinir.
  const [a, c, d, e] = bbox([612, 755, 1515, 1015], 20); const o = fixAlpha(crop(a - 2, 762, d - a + 5, e - 762 + 3));
  const gold = p => p[0] > 170 && p[1] > 110 && p[2] < 110 && p[0] - p[2] > 90;
  for (let y = 0; y < 40; y++) for (let x = 0; x < o.w; x++) { const X = a - 2 + x + 0.5, Y = 762 + y + 0.5; if (inRing(RL, X, Y, 6) || inRing(RR, X, Y, 6)) put(o, x, y, [0, 0, 0, 0]); }
  for (let y = 0; y < o.h; y++) for (let x = 0; x < 3; x++) put(o, x, y, [0, 0, 0, 0]);
  save(o, "base");
}

// ---- Arka plan (oyun 270 × 585 dikey görsel ölçekler).
{
  const w = 540, h = 1170; let o;
  if (BG) {
    const B = readPng(BG); const cw = Math.round(B.h * w / h), cx = Math.max(0, (B.w - cw) >> 1);
    const raw = cp.execFileSync("ffmpeg", ["-v", "error", "-i", BG, "-vf", `crop=${Math.min(cw, B.w)}:${B.h}:${cx}:0,scale=${w}:${h}:flags=lanczos`, "-f", "rawvideo", "-pix_fmt", "rgba", "-"], { maxBuffer: w * h * 4 + 1024 });
    o = { w, h, d: raw };
  } else {
    o = img(w, h);
    for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) { const v = y / h; const c = v < 0.3 ? lerp3([68, 14, 119], [64, 12, 112], v / 0.3) : v < 0.6 ? lerp3([64, 12, 112], [96, 20, 136], (v - 0.3) / 0.3) : lerp3([96, 20, 136], [76, 16, 126], (v - 0.6) / 0.4); put(o, x, y, shift(c).concat([255])); }
  }
  for (let i = 3; i < o.d.length; i += 4) o.d[i] = 255;
  save(o, "bg");
}

// ---- theme.json: kodla çizilen zemin ve yazı renkleri (mor temanın değerleri tema tonunda) ve çerçeve ölçüleri.
const hex = c => "#" + c.map(v => Math.max(0, Math.min(255, Math.round(v))).toString(16).padStart(2, "0")).join("");
const theme = {
  name: NAME, hue: Math.round(HUE),
  floorCell: hex(toHue([146, 104, 214])), floorCellTop: hex(toHue([154, 113, 222])), floorLine: hex(toHue([116, 72, 188])),
  floorHi: hex(toHue([170, 132, 234])), floorShadow: hex(toHue([51, 10, 92])), outline: hex(shift([0x2A, 0x08, 0x4A])),
  frame,
};
fs.writeFileSync(path.join(OUT, "theme.json"), JSON.stringify(theme, null, 1));
console.log(JSON.stringify(theme));
// Dönüşüm listesi (mor = DropRef her zaman ilk; satır sırası).
const listFile = path.join(ROOT, "list.txt");
const list = fs.existsSync(listFile) ? fs.readFileSync(listFile, "utf8").split(/\r?\n/).filter(Boolean) : [];
if (!list.includes(NAME)) list.push(NAME);
fs.writeFileSync(listFile, list.join("\n") + "\n");
console.log("liste:", ["(mor)"].concat(list).join(" → "));
