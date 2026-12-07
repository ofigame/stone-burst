// Blok indirme ana oyun bölümleri (2026-12-07, kullanıcı: "Artık oyunumuz testlerdeki blok indirme olacak"; "Şimdi 1000 bölüm
// üretimine başlayalım"). Kullanım: node tools/drop-levels.js [adet=1000] [çıktı klasörü]
// Takvim (kullanıcı): 5 kasa, 10 buz, 15 buz+kasa, 20 ahşap+çelik kasa, 25 kasasız kum, 28 kasalı kum; devamı önerilen takvim
// (memory: drop-1000-levels-plan). 25. bölüme dek 3 renk (oyun kodu), kar en son (75). 100 sonrası 10'luk döngü.
// Kasa ve buz dizilimleri burada tasarlanır ("Kasa buz dizlimini sen belirle buzlarda kasa gibi çeşit çeşit dizilsin").
// Çok ileri bölümlerde 14 kolona dek çıkar; ortadaki kasaların içinden blok geçer (kullanıcı: "Kasanın içinden geçer").
const fs = require('fs');
const path = require('path');

const COUNT = +(process.argv[2] || 1000);
const OUT = process.argv[3] || 'Assets/KatKat/Resources/Drop';
const COLORS = ['coral', 'purple', 'blue', 'yellow', 'navy'];

// Tekrarlanabilir rastgele (bölüm numarasından).
function rng(seed) { let s = (seed * 2654435761) >>> 0; return () => { s ^= s << 13; s >>>= 0; s ^= s >>> 17; s ^= s << 5; s >>>= 0; return s / 4294967296; }; }
const pick = (r, a) => a[Math.floor(r() * a.length)];
const clamp = (x, a, b) => Math.max(a, Math.min(b, x));

// ---------- Tahta boyu ----------
function width(lv) {
    if (lv <= 24) return 7;
    if (lv <= 99) return 8;
    if (lv <= 249) return 9;
    if (lv <= 449) return 10;
    return 11; // 2026-12-07 (kullanıcı: "maks 11 kolon olsun zorluğu 5 taşa çıkararak yaparsın"): 650'den sonra 5 renk
}
const HEIGHT = { 7: 10, 8: 12, 9: 13, 10: 15, 11: 16, 12: 17, 13: 18, 14: 20 };

// ---------- Takvim: her bölümün özelliği ----------
// f: { crate: 0 yok | 'wood' | 'steel' | 'mix', ice: 0|1|2 (1 tek, 2 çift katlı da olur), flow: null|'water'|'sand'|'gravel'|'lava'|'snow',
//      snake: 0|1|2, shield: 0|1, hard: bool, intro: metin }
const INTRO = {
    5: { crate: 'wood', intro: 'kasa' },
    10: { ice: 1, intro: 'buz' },
    15: { crate: 'wood', ice: 1, intro: 'buz+kasa' },
    20: { crate: 'mix', intro: 'ahşap+çelik' },
    25: { flow: 'sand', intro: 'kum' },
    28: { flow: 'sand', crate: 'wood', intro: 'kasalı kum' },
    30: { crate: 'mix', ice: 2, hard: true, intro: 'zor: buz+ahşap+çelik' },
    35: { flow: 'water', intro: 'su' },
    38: { flow: 'water', ice: 1, intro: 'su+buz' },
    40: { snake: 1, intro: 'yılan' },
    45: { flow: 'gravel', intro: 'çakıl' },
    48: { flow: 'gravel', crate: 'wood', intro: 'çakıl+kasa' },
    50: { flow: 'sand', crate: 'steel', hard: true, intro: 'zor: kum+çelik' },
    55: { snake: 2, intro: 'engelli yılan' },
    60: { flow: 'lava', intro: 'lav' },
    63: { flow: 'lava', ice: 1, intro: 'lav+buz' },
    65: { snake: 2, shield: 1, intro: 'kalkan yemli yılan' },
    70: { flow: 'water', crate: 'mix', ice: 1, hard: true, intro: 'zor karma' },
    75: { flow: 'snow', intro: 'kar' },
    78: { flow: 'snow', crate: 'wood', intro: 'kar+kasa' },
    80: { flow: 'snow', ice: 1, intro: 'kar+buz' },
};

// Açılmış özellikler (bölüm numarasına göre).
function unlocked(lv) {
    const u = new Set();
    for (const k of Object.keys(INTRO)) if (+k <= lv) {
        const f = INTRO[k];
        if (f.crate) u.add(f.crate === 'wood' ? 'wood' : 'steel');
        if (f.ice) u.add('ice');
        if (f.flow) u.add(f.flow);
        if (f.snake) u.add('snake' + f.snake);
        if (f.shield) u.add('shield');
    }
    if (lv >= 20) u.add('steel');
    return u;
}

// Ara bölüm: açılmış özelliklerden alıştırma. Akış/yılan 3 bölümde bir, gerisi renk+kasa/buz.
function practice(lv, r) {
    const u = unlocked(lv);
    const f = {};
    const flows = ['water', 'sand', 'gravel', 'lava', 'snow'].filter(x => u.has(x));
    const roll = r();
    if (flows.length && roll < 0.4) {
        // çakıl seyrek: 8'de bir civarı (levels-logic-not-random)
        let fl = pick(r, flows);
        if (fl === 'gravel' && r() < 0.5) fl = pick(r, flows);
        f.flow = fl;
    } else if (u.has('snake1') && roll < 0.5) {
        f.snake = u.has('snake2') && r() < 0.5 ? 2 : 1;
        if (f.snake === 2 && u.has('shield') && r() < 0.4) f.shield = 1;
        return f;
    }
    if (u.has('wood') && r() < 0.6) f.crate = u.has('steel') ? pick(r, ['wood', 'mix', 'steel']) : 'wood';
    if (u.has('ice') && r() < (f.crate ? 0.35 : 0.55)) f.ice = lv >= 30 && r() < 0.3 ? 2 : 1;
    return f;
}

// 100 sonrası 10'luk döngü.
function cycle(lv, r) {
    const slot = lv % 10; // 1..9, 0
    const late = lv >= 500;
    const f = {};
    switch (slot) {
        case 1: return f; // dinlenme: yalnız renk görevi
        case 2: case 3: case 4: case 7:
            f.crate = pick(r, ['wood', 'mix', 'steel', 'mix']);
            if (r() < 0.5) f.ice = r() < (late ? 0.5 : 0.25) ? 2 : 1;
            if (slot === 3 && r() < 0.4) delete f.crate;
            return f;
        case 5:
            f.flow = r() < 0.5 ? 'water' : 'sand';
            if (r() < 0.5) f.crate = pick(r, ['wood', 'mix']);
            else if (r() < 0.4) f.ice = 1;
            return f;
        case 6:
            f.snake = r() < 0.35 ? 1 : 2;
            if (f.snake === 2 && r() < 0.5) f.shield = 1;
            return f;
        case 8:
            // çakıl ya da lav; çakıl seyrek (her 10'luğun 8'inde yarı yarıya değil, 3'te 1)
            f.flow = r() < 0.33 ? 'gravel' : 'lava';
            if (r() < 0.4) f.crate = pick(r, ['wood', 'steel']);
            return f;
        case 9:
            f.flow = 'snow';
            if (r() < 0.5) f.crate = pick(r, ['wood', 'mix']);
            else if (r() < 0.5) f.ice = 1;
            return f;
        case 0:
            f.hard = true;
            f.crate = pick(r, ['mix', 'steel']);
            f.ice = r() < 0.5 ? 2 : 1;
            if (r() < 0.4) f.flow = pick(r, ['water', 'sand', 'lava', 'snow']);
            return f;
    }
    return f;
}

function feature(lv) {
    const r = rng(lv * 7 + 3);
    if (INTRO[lv]) return { ...INTRO[lv] };
    if (lv <= 4) return {};
    if (lv > 100) return cycle(lv, r);
    const f = practice(lv, r);
    if (lv % 10 === 0 || lv === 90 || lv === 100) f.hard = true;
    // 1–4 ve tanıtımdan hemen sonraki bölüm sade: yeni özellik tek başına pekişsin
    if (INTRO[lv - 1]) { const g = { ...INTRO[lv - 1] }; delete g.intro; delete g.hard; return g; }
    return f;
}

// ---------- Kasa dizilimleri (yükseklik profili; 0 = kasa yok) ----------
// Her işlev x için sütundaki kasa yüksekliğini verir. H en yüksek, w genişlik.
const CRATE_SHAPES = {
    v: (x, w, H) => { const m = (w - 1) / 2, d = Math.floor(Math.abs(x - m) + 0.01), dm = Math.floor(m + 0.01); return dm ? clamp(1 + Math.round(d * (H - 1) / dm), 1, H) : 1; },
    stairsL: (x, w, H) => Math.max(0, H - x),
    stairsR: (x, w, H) => Math.max(0, H - (w - 1 - x)),
    pyramid: (x, w, H) => { const m = (w - 1) / 2, d = Math.floor(Math.abs(x - m) + 0.01); return Math.max(0, H - 2 * d); },
    towers: (x, w, H) => (x <= 1 || x >= w - 2) ? H : 0,           // iki yanda kule
    twin: (x, w, H) => { const a = Math.floor(w / 4), b = w - 1 - a; return Math.abs(x - a) <= 1 || Math.abs(x - b) <= 1 ? H - 1 : 1; }, // iki tepe
    wall: (x, w, H) => (x % 3 === 1) ? 1 : Math.ceil(H / 2),        // geçitli duvar
    comb: (x, w, H) => (x % 2 === 0) ? Math.ceil(H * 0.6) : 0,       // tarak
    ramp: (x, w, H) => Math.max(1, Math.round(H * (1 - Math.abs(x - (w - 1) / 2) / ((w - 1) / 2)) * 0.5) + 1), // alçak tümsek
    bowl: (x, w, H) => (x === 0 || x === w - 1) ? H : (x === 1 || x === w - 2) ? Math.ceil(H / 2) : 1, // kâse
};
const CRATE_LIST = Object.keys(CRATE_SHAPES);

// ---------- Buz dizilimleri (dipteki taş satırlarında hangi hücre buzlu) ----------
// (x, k) : k = dipten satır (0 en alt), rows = taş satırı sayısı. 1 tek, 2 çift buz döner.
const ICE_SHAPES = {
    rows: (x, k, w, rows) => k < Math.min(2, rows) ? 1 : 0,
    checker: (x, k) => (x + k) % 2 === 0 ? 1 : 0,
    diagonal: (x, k, w) => (x - k + w) % 4 === 0 || (x - k + w) % 4 === 1 ? 1 : 0,
    columns: (x, k, w) => x % 3 === 1 ? 1 : 0,
    corners: (x, k, w, rows) => (x <= 1 || x >= w - 2) && k < rows ? 1 : 0,
    center: (x, k, w) => Math.abs(x - (w - 1) / 2) <= 1.5 ? 1 : 0,
    vshape: (x, k, w) => Math.abs(x - (w - 1) / 2) <= k + 0.5 && Math.abs(x - (w - 1) / 2) >= k - 0.5 ? 1 : 0,
    frame: (x, k, w, rows) => x === 0 || x === w - 1 || k === 0 || k === rows - 1 ? 1 : 0,
    top: (x, k, w, rows) => k === rows - 1 ? 1 : 0,
};
const ICE_LIST = Object.keys(ICE_SHAPES);

function floorRows(w) { return Math.max(1, Math.floor(w / 2) - 2); }
function crateMaxH(w) { return w >= 10 ? w - 3 : 5; }

// Harita: satırlar yukarıdan aşağı (yalnız kullanılan alt bölüm). '.' boş, 'o' taş, 'w' ahşap, 's' çelik, 'i'/'I' buz.
function buildMap(lv, f, w, h, r) {
    const grid = Array.from({ length: h }, () => Array(w).fill('.'));
    const set = (x, k, c) => { const y = h - 1 - k; if (y >= 0 && y < h && x >= 0 && x < w) grid[y][x] = c; };
    const get = (x, k) => grid[h - 1 - k][x];
    let rows = floorRows(w);
    let crateShape = null, iceShape = null;
    if (f.crate) {
        crateShape = pick(r, f.ice ? ["v", "towers", "bowl", "stairsL", "stairsR", "comb"] : CRATE_LIST); // buzlu bölümde ortası açık dizilim
        let H = crateMaxH(w);
        if (w <= 7) H -= 1;
        if (f.flow) H = Math.max(2, H - 2);            // akışlı bölümde kasa alçak: malzeme akabilsin
        if (f.hard) H = Math.min(crateMaxH(w), H + 1);
        for (let x = 0; x < w; x++) {
            const ch = clamp(CRATE_SHAPES[crateShape](x, w, H), 0, H);
            for (let k = 0; k < ch; k++) {
                let c = 'w';
                if (f.crate === 'steel') c = 's';
                else if (f.crate === 'mix') c = k < Math.ceil(ch / 2) ? 's' : 'w'; // alt çelik, üst ahşap
                set(x, k, c);
            }
        }
        // Çok ileri bölüm (800+, 11 kolon): tahtanın ortasında da kasa adası; blok içinden geçer, altı doldurulur.
        if (lv >= 800 && w >= 11) {
            // Ada (2026-12-07, kullanıcı: "Ortadaki kasa adası 2 ye 2 olsun daha ileri seviyede ise 3 e 3"): 800+ bölümde 2x2, 900+ 3x3;
            const n = lv >= 900 ? 3 : 2;
            const x0 = Math.floor((w - n) / 2);
            let under = floorRows(w);
            for (let x = x0; x < x0 + n; x++) for (let k = 0; k < h; k++) if (get(x, k) !== ".") under = Math.max(under, k + 1);
            // 2026-12-07 (kullanıcı, işaretli görsel: "3e 3 beyaz karaladığım konumdaki alan olsun"): ada tahtanın orta yüksekliğinde,
            // üst satırı yukarıdan ~%32 (16 satırda 5. satır); altındaki kasalarla arasında en az 2 satır kalır.
            // 2x2 (kullanıcı: "Diğer 2 ye 2 yide bu şekilde tahtayı ortala yanlardan ve alttan üstten"): tahtanın tam ortası (dikeyde; 11
            // kolonda yatayda 4–5. sütun, tek genişlikte tam orta yok).
            const yTop = n === 2 ? Math.floor((h - n) / 2) : Math.floor(h * 0.32);
            const kb = Math.min(h - 3 - n, Math.max(under + 2, h - yTop - n)); // adanın alt satırı (dipten)
            for (let k = kb; k < kb + n; k++) for (let x = x0; x < x0 + n; x++) set(x, k, f.crate === "wood" ? "W" : "S"); // büyük harf: sabit, içinden geçilir
        }
    }
    if (f.ice) rows = Math.max(rows, f.crate ? 3 : 2);
    for (let k = 0; k < rows; k++) for (let x = 0; x < w; x++) if (get(x, k) === '.') set(x, k, 'o');
    if (f.ice) {
        iceShape = pick(r, ICE_LIST);
        // buz: taş satırlarında; kasa yoksa üstte bir sıra daha taş da buzlanabilir
        let n = 0;
        for (let k = 0; k < rows; k++) for (let x = 0; x < w; x++) {
            if (get(x, k) !== 'o') continue;
            const v = ICE_SHAPES[iceShape](x, k, w, rows);
            if (!v) continue;
            const dbl = f.ice === 2 && (x + k) % 2 === 0;
            set(x, k, dbl ? 'I' : 'i'); n++;
        }
        // en az birkaç buz; çok fazla da olmasın (tahtanın taşlarının yarısı)
        for (let k = 0; k < rows && n < 4; k++) for (let x = (k % 2); x < w && n < 4; x += 2) if (get(x, k) === 'o') { set(x, k, 'i'); n++; }
    }
    // Kullanılmayan üst satırları at.
    let top = 0;
    while (top < h && grid[top].every(c => c === '.')) top++;
    return { map: grid.slice(top).map(a => a.join('')), crateShape, iceShape };
}

// ---------- Akış miktarı, kar, yılan ----------
function flowAmount(lv, f, w) {
    const base = { water: 11, sand: 12, gravel: 12, lava: 14, snow: 20 }[f.flow];
    const grow = Math.min(8, Math.floor(lv / 120));        // 1000'e doğru yavaş artar
    let a = base + Math.round((w - 8) * 0.8) + grow;
    if (f.hard) a += 2;
    if (f.crate) a -= 1;
    return a;
}

function goalsFor(lv, f, r) {
    if (f.flow && f.flow !== 'snow') return [];             // su/kum/çakıl/lav: yalnız akış görevi
    const tier = (lv - 1) % 3;
    const n = tier === 0 && !f.hard ? 1 : 2;
    const start = (lv - 1) % COLORS.length;
    const ncol = lv <= 25 ? 3 : lv >= 650 ? 5 : 4;
    const pal = []; for (let k = 0; k < ncol; k++) pal.push(COLORS[(start + k) % COLORS.length]);
    const out = [];
    while (out.length < n) { const c = pick(r, pal); if (!out.includes(c)) out.push(c); }
    return out.map(c => ({ type: 'collectColor', color: c, amount: 8 }));
}

function level(lv, opt) {
    opt = opt || {};
    const r = rng(opt.seed != null ? opt.seed : lv * 131 + 17);
    const f = opt.f || feature(lv);
    let w = width(opt.widthLv || lv), h = HEIGHT[w];
    if (f.snake) { w = Math.min(w, 9); h = 12; }          // yılan kafesi 9x12 tahtaya göre
    const id = opt.id || 'drop_' + String(lv).padStart(4, '0');
    const d = {
        schemaVersion: 2, id, title: 'drop_well', trialType: 'drop3d', capabilities: ['specials'],
        width: w, height: h, moveLimit: 20 + (w >= 11 ? 2 : 0) + (f.hard ? -2 : 0), rollEnabled: false, startingRoll: false,
        dropLevel: lv, goals: goalsFor(lv, f, r),
    };
    let info = { crateShape: null, iceShape: null };
    if (f.flow) {
        d.dropWater = flowAmount(lv, f, w);
        if (f.flow !== 'water') d.dropFlow = f.flow;
        if (f.flow === 'snow') {
            d.dropSnowFreeze = clamp(10 - Math.floor(lv / 150), 6, 10);  // ileride daha hızlı donar
            d.dropSnowRate = clamp(60 + Math.floor(lv / 25), 60, 95);
        }
    }
    if (f.snake) {
        d.dropSnake = f.snake;
        d.snakeFood = clamp(8 + Math.floor(lv / 100), 8, 16) + (f.snake === 2 ? 2 : 0);
        if (f.shield) d.snakeShield = 1;
        // Hız (2026-12-07, kullanıcı: "16. ve 17. bölümlerdeki yılanın hızı orta seviye yılan bölümünde olsun. Düşük seviye yılan
        // bölümünde daha yavaş olsun"): 100. bölüme dek yavaş, 500e dek orta (test bölümleri 16-17: 240 ms), sonra biraz hızlı.
        d.snakeStepMs = lv < 100 ? 320 : lv < 500 ? 240 : 210;
        if (!d.goals.length) d.goals = goalsFor(lv, {}, r);
    } else if (f.crate || f.ice) {
        info = buildMap(lv, f, w, h, r);
        d.dropMap = info.map;
    }
    // Hücreler: hepsi etkin; en alt satır paleti tohumlar (çalışma anında temizlenir).
    d.cells = [];
    for (let y = 0; y < h; y++) for (let x = 0; x < w; x++)
        d.cells.push({ x, y, active: true, layers: y === h - 1 ? [COLORS[(x + lv) % COLORS.length]] : [] });
    return { d, f, info };
}

// ---------- Günlük bulmaca ----------
// 2026-12-07 (kullanıcı: "Günlük bulmacaları da üret günlük bulmaca oyuncunun bulunduğu seviyeye göre en zordan olsun"): gün × seviye
// grubu. Grup, oyuncunun ulaştığı bölüm aralığı; bulmaca o aralığın en zor ucunun ayarlarıyla (renk, görev payı, zor kademe, akış
// miktarı) kurulur, yalnız oyuncunun aralığın başında açmış olduğu özellikleri kullanır; tahta boyu aralığın başındaki gibi.
const DAILY_DAYS = 30;
const DAILY_TIERS = (() => {
    const t = [[1, 15], [16, 30], [31, 50], [51, 75], [76, 100]];
    for (let a = 101; a <= 1000; a += 50) t.push([a, a + 49]);
    return t.map(([min, max], i) => ({ tier: i + 1, minLevel: min, maxLevel: max }));
})();

function dailyFeature(day, t, r) {
    const u = unlocked(t.minLevel);
    const opts = [{}];                                         // yalnız renk (en zor ayarla)
    if (u.has('wood')) opts.push({ crate: u.has('steel') ? 'mix' : 'wood' });
    if (u.has('ice')) opts.push({ ice: t.minLevel >= 30 ? 2 : 1 });
    if (u.has('wood') && u.has('ice')) opts.push({ crate: u.has('steel') ? pick(r, ['mix', 'steel']) : 'wood', ice: 1 });
    for (const fl of ['water', 'sand', 'lava', 'snow']) if (u.has(fl)) opts.push({ flow: fl });
    if (u.has('gravel') && day % 8 === 0) opts.push({ flow: 'gravel' });   // çakıl seyrek
    if (u.has('snake1')) opts.push({ snake: u.has('snake2') ? 2 : 1, shield: u.has('shield') ? 1 : 0 });
    const f = { ...opts[(day * 7 + t.tier * 3) % opts.length] };
    f.hard = true;
    return f;
}

function writeDaily(outDir) {
    fs.mkdirSync(outDir, { recursive: true });
    for (const n of fs.readdirSync(outDir)) if (/^daily_dd+_td+.json(.meta)?$/.test(n) && !n.endsWith('.meta')) fs.unlinkSync(path.join(outDir, n));
    const days = [];
    for (let day = 1; day <= DAILY_DAYS; day++) {
        const levels = {};
        for (const t of DAILY_TIERS) {
            const r = rng(day * 1009 + t.tier * 31);
            const f = dailyFeature(day, t, r);
            let lv = t.maxLevel - (t.maxLevel % 3); if (lv < 3) lv = 3;   // zor kademe: (lv-1)%3 == 2
            const id = 'daily_d' + String(day).padStart(3, '0') + '_t' + t.tier;
            const { d } = level(lv, { f, id, seed: day * 7919 + t.tier * 104729, widthLv: t.minLevel });
            fs.writeFileSync(path.join(outDir, id + '.json'), JSON.stringify(d));
            levels[t.tier] = id;
        }
        days.push({ day, levels });
    }
    fs.writeFileSync(path.join(outDir, 'daily_index.json'), JSON.stringify({ contentVersion: 'daily-drop-v1', tiers: DAILY_TIERS, days }, null, 1));
    console.log(`günlük: ${DAILY_DAYS} gün × ${DAILY_TIERS.length} grup → ${outDir}`);
}

if (process.argv[2] === 'daily') { writeDaily(process.argv[3] || 'Assets/KatKat/Resources/Daily'); process.exit(0); }

// ---------- Yaz ----------
fs.mkdirSync(OUT, { recursive: true });
const rowsOut = ['bolum\tgenislik\tyukseklik\takis\tmiktar\tkasa\tbuz\tyilan\tzor\tkasaDizilim\tbuzDizilim\ttanitim'];
for (let lv = 1; lv <= COUNT; lv++) {
    const { d, f, info } = level(lv);
    fs.writeFileSync(path.join(OUT, d.id + '.json'), JSON.stringify(d));
    rowsOut.push([lv, d.width, d.height, f.flow || '', d.dropWater || '', f.crate || '', f.ice || '', f.snake ? f.snake + (f.shield ? '+kalkan' : '') : '',
        f.hard ? 'zor' : '', info.crateShape || '', info.iceShape || '', f.intro || ''].join('\t'));
}
fs.mkdirSync('Logs', { recursive: true });
fs.writeFileSync('Logs/drop_bolumler.tsv', rowsOut.join('\n'));
console.log(`${COUNT} bölüm yazıldı → ${OUT}; özet Logs/drop_bolumler.tsv`);
