// Blok indirme ana oyun bölümleri (2026-12-07, kullanıcı: "Artık oyunumuz testlerdeki blok indirme olacak"; "Şimdi 1000 bölüm
// üretimine başlayalım"). Kullanım: node tools/drop-levels.js [adet=1000] [çıktı klasörü]
// Takvim: 1–20 elle (EARLY; 2026-12-08 bol kasa, 6'dan buz, 11 çelik, 15 çift buz), 25 kasasız kum, 28 kasalı kum, 33 su, 35 işçi; devamı önerilen takvim
// (memory: drop-1000-levels-plan). 25. bölüme dek 3 renk (oyun kodu), kar en son (75). 100 sonrası 10'luk döngü.
// Kasa ve buz dizilimleri burada tasarlanır ("Kasa buz dizlimini sen belirle buzlarda kasa gibi çeşit çeşit dizilsin").
// İleri bölümlerde en çok 10 kolon; ortadaki kasaların içinden blok geçer (kullanıcı: "Kasanın içinden geçer").
const fs = require('fs');
const path = require('path');

const COUNT = +(process.argv[2] || 1000);
const OUT = process.argv[3] || 'Assets/KatKat/Resources/Drop';
// Renk sırası oyundaki DropColorCycle ile aynı; pencere 10'lukta bir kayar (1–10 mor-turkuaz-kırmızı, 11–20 turkuaz-kırmızı-mavi …).
const COLORS = ['purple', 'blue', 'coral', 'navy', 'yellow'];
const colorCount = lv => lv <= 30 ? 3 : lv >= 651 ? 5 : 4;
// 2026-12-08 (kullanıcı: "Kırmızı taş ile beyaz taş aynı anda olsunlar. Taş kombinasyonları 10 bölümde bir değişsin ama kırmızı ve beyaz hep
// beraber olsunlar"): kırmızı (coral) ve beyaz inci (yellow) ya ikisi birden ya hiç; kombinasyon 10 bölümde bir sırayla değişir.
// Oyundaki GameController.DropDecadePalette ile aynı.
const COMBOS = {
    3: [['coral', 'yellow', 'purple'], ['purple', 'blue', 'navy'], ['coral', 'yellow', 'blue'], ['coral', 'yellow', 'navy']],
    4: [['coral', 'yellow', 'purple', 'blue'], ['coral', 'yellow', 'blue', 'navy'], ['coral', 'yellow', 'purple', 'navy']],
    5: [['coral', 'yellow', 'purple', 'blue', 'navy']],
};
const decadePalette = lv => { const d = Math.floor((lv - 1) / 10), list = COMBOS[colorCount(lv)]; return list[d % list.length].slice(); };

// Tekrarlanabilir rastgele (bölüm numarasından).
function rng(seed) { let s = (seed * 2654435761) >>> 0; return () => { s ^= s << 13; s >>>= 0; s ^= s >>> 17; s ^= s << 5; s >>>= 0; return s / 4294967296; }; }
const pick = (r, a) => a[Math.floor(r() * a.length)];
const clamp = (x, a, b) => Math.max(a, Math.min(b, x));

// ---------- Tahta boyu ----------
function width(lv) {
    if (lv <= 24) return 7;
    if (lv <= 99) return 8;
    if (lv <= 249) return 9;
    // 2026-12-07 (kullanıcı: "max 10 kolon olacak"): 250. bölümden sonra hep 10 kolon; zorluk renk sayısıyla (650 sonrası 5 renk).
    return 10;
}
// 2026-12-07 (kullanıcı: "kolonlar 7 8 9 10 olacak ... Bu kolonları tam ekrana yayacak şekilde ölçeklendir"; "üst kısımda görev alanını
// daha küçük yapıp tahtayı üste doğru uzatalım"; "satır eksiltmek gerekiyorsa üstten eksilteceğiz alt kısım sabit olacak"): tahta ekran
// genişliğini doldurur, alttan sabit; 1080×2340 ekranda (19,5:9) o hücre boyuyla sığan satır sayısı. Tahta yüksekliği = 2340 − üst pay
// (HudView.DropHeadBottom: 132 + 100 + ok 10 / boru 60) − alt pay (HudView.DropBottomReserve ≈ 270). Hücre: 1080 / (kolon + 0,18);
// dikeyde çerçeve payı 1,24 hücre, 0,05 güvenlik.
function rowsFor(w, flow) {
    const avail = 2340 - (132 + 100 + (flow ? 60 : 10)) - 270;
    return Math.floor(avail * (w + 0.18) / 1080 - 1.24 - 0.05);
}
const HEIGHT = { 7: rowsFor(7, true), 8: rowsFor(8, true), 9: rowsFor(9, true), 10: rowsFor(10, true) };

// ---------- Takvim: her bölümün özelliği ----------
// f: { crate: 0 yok | 'wood' | 'steel' | 'mix', ice: 0|1|2 (1 tek, 2 çift katlı da olur), flow: null|'water'|'sand'|'gravel'|'lava'|'snow',
//      snake: 0|1|2, shield: 0|1, hard: bool, intro: metin }
// 2026-12-08 (kullanıcı: "ilk 20 bölüm özellikle maksimum zevk versin. Kasalar bol olsun. Buz olan bölümlerde buz 4 5 tane değil tatmin
// edici seviyede olsun"; "Bölümleri komple baştan tasarla işçi bölümü 35 te gelsin"): 1–20 elle tasarlandı (EARLY); her bölümde bol kasa,
// 6'dan sonra buzlu bölümlerde 3–4 satır yoğun buz. shape: kasa dizilimi, base: sütun başına en az kasa, hp: en yüksek kasaya ek,
// iceShape/iceRows: buz dizilimi ve buzlu taş satırı.
const EARLY = {
    1: { crate: 'wood', shape: 'ramp', base: 1 },
    2: { crate: 'wood', shape: 'bowl', base: 2 },
    3: { crate: 'wood', shape: 'v', base: 2 },
    4: { crate: 'wood', shape: 'pyramid', base: 2 },
    5: { crate: 'wood', shape: 'twin', base: 2, hp: 1, intro: 'bol kasa' },
    6: { crate: 'wood', shape: 'towers', ice: 1, iceShape: 'rows', iceRows: 3, intro: 'buz' },
    7: { crate: 'wood', shape: 'gate', base: 2, under: 1 },
    8: { crate: 'wood', shape: 'bowl', ice: 1, iceShape: 'checker', iceRows: 4 },
    9: { crate: 'wood', shape: 'castle', base: 2 },
    10: { crate: 'wood', shape: 'v', ice: 1, iceShape: 'full', iceRows: 3, hard: true },
    11: { crate: 'mix', shape: 'pyramid', base: 2, intro: 'ahşap+çelik' },
    12: { crate: 'wood', shape: 'stairsR', ice: 1, iceShape: 'frame', iceRows: 4 },
    13: { crate: 'wood', shape: 'zigzag', base: 2, iceCrate: 'top', intro: 'buzlu kasa' },
    14: { crate: 'mix', shape: 'comb', ice: 1, iceShape: 'diagonal', iceRows: 4 },
    15: { crate: 'wood', shape: 'towers', ice: 2, iceShape: 'rows', iceRows: 3, intro: 'çift buz' },
    16: { crate: 'mix', shape: 'plateau', base: 2, under: 1, iceCrate: 'alt' },
    17: { crate: 'mix', shape: 'towers', ice: 1, iceShape: 'center', iceRows: 4 },
    18: { crate: 'mix', shape: 'wave', base: 2, hp: 1, iceCrate: 'top' },
    19: { crate: 'wood', shape: 'v', ice: 2, iceShape: 'checker', iceRows: 4 },
    20: { crate: 'mix', shape: 'bowl', ice: 2, iceShape: 'frame', iceRows: 4, hard: true },
};
const INTRO = {
    25: { flow: 'sand', intro: 'kum' },
    28: { flow: 'sand', crate: 'wood', intro: 'kasalı kum' },
    30: { crate: 'mix', ice: 2, hard: true, intro: 'zor: buz+ahşap+çelik' },
    33: { flow: 'water', intro: 'su' },
    // 2026-12-08 (kullanıcı: "işçi bölümü 35 te gelsin"): renk görevi bitince işçi kafesten çıkar, kasaları hedeflere iter.
    35: { worker: 1, intro: 'işçi' },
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
    72: { worker: 1, intro: 'işçi 2' },
    75: { flow: 'snow', intro: 'kar' },
    78: { flow: 'snow', crate: 'wood', intro: 'kar+kasa' },
    80: { flow: 'snow', ice: 1, intro: 'kar+buz' },
};

// Açılmış özellikler (bölüm numarasına göre).
function unlocked(lv) {
    const u = new Set();
    for (const [k, f] of [...Object.entries(EARLY), ...Object.entries(INTRO)]) if (+k <= lv) {
        if (f.crate) u.add(f.crate === 'wood' ? 'wood' : 'steel');
        if (f.ice) u.add('ice');
        if (f.flow) u.add(f.flow);
        if (f.snake) u.add('snake' + f.snake);
        if (f.shield) u.add('shield');
    }
    if (lv >= 11) u.add('steel');
    return u;
}

// ---------- Tarz blokları ----------
// 2026-12-07 (kullanıcı: "Bölümler bir o tarz bir bu tarz olmasın bir tarza geldiğinde en az 3 bölüm o tarzda olsun"): her bölümün
// tarzı (renk = kasa/buz/yalnız renk, su, kum, çakıl, lav, kar, yılan) blok blok gelir; bir blok en az 3 bölüm sürer.
// 1–82: tarz, son tanıtımın tarzıdır (tanıtım aralıkları 5'lik). 83+: 3–5 bölümlük bloklar, art arda aynı tarz gelmez.
// Küre haritanın 9 gezegeni (ThemeDefinition.PlanetIds sırası, 70'er bölüm): tepe, bahce (Papatya Köyü), ada, sehir, col, bulut,
// neon, kizil, ay. Dizi = sırayla dönüşümlü (çakıl seyrek kalsın diye şehir ve neonda su ile).
const PLANET_LEVELS = 70;
const PLANET_FLOW = ['water', 'water', 'water', ['gravel', 'water'], 'sand', 'snow', ['gravel', 'water'], 'lava', 'gravel'];
const FLOWS = ['water', 'sand', 'gravel', 'lava', 'snow'];
const WORLD_FLOW_FROM = 141;   // 1–140: tanıtımlar (kum 25, su 35, çakıl 45, lav 60, kar 75) her malzemeyi öğretir
const planetFlow = (lv, k = 0) => { const m = PLANET_FLOW[Math.floor((lv - 1) / PLANET_LEVELS) % PLANET_FLOW.length]; return Array.isArray(m) ? m[k % m.length] : m; };
const cat = f => f.snake ? 'snake' : f.worker ? 'worker' : f.flow ? f.flow : 'renk';
const SCHED_FROM = 83;
const WORKER_GAP = 45;
const WORKER_FROM = 36;   // işçi tanıtımından (35) sonra blok olarak
const STYLE_W = [['renk', 34], ['water', 13], ['sand', 13], ['lava', 12], ['snow', 10], ['snake', 12], ['worker', 10], ['gravel', 6]]; // çakıl seyrek
const STYLE = (() => {
    const out = [];
    for (let lv = 1; lv < SCHED_FROM; lv++) {
        let k = 0; for (const key of Object.keys(INTRO)) if (+key <= lv) k = Math.max(k, +key);
        out[lv] = k ? cat(INTRO[k]) : 'renk';
    }
    const r = rng(90210);
    let lv = SCHED_FROM, prev = out[SCHED_FROM - 1];
    while (lv <= 1000) {
        let c;
        do { let t = r() * 100; c = STYLE_W[0][0]; for (const [n, wgt] of STYLE_W) { if ((t -= wgt) < 0) { c = n; break; } } } while (c === prev || (c === 'worker' && lv < WORKER_FROM));
        const len = c === 'renk' ? 3 + Math.floor(r() * 3) : 3 + Math.floor(r() * 2);
        for (let k = 0; k < len && lv <= 1000; k++) out[lv++] = c;
        prev = c;
    }
    // 2026-12-08: işçi uzun süre gelmesin diye en geç WORKER_GAP bölümde bir, sıradaki yalnız-renk bloğu işçi olur.
    for (let a = SCHED_FROM, last = 74; a <= 1000;) {
        let b = a; while (b + 1 <= 1000 && out[b + 1] === out[a]) b++;
        if (out[a] === 'worker') last = b;
        else if (out[a] === 'renk' && a - last > WORKER_GAP && out[a - 1] !== 'worker' && out[b + 1] !== 'worker') { for (let x = a; x <= Math.min(b, a + 3); x++) out[x] = 'worker'; last = Math.min(b, a + 3); }
        a = b + 1;
    }
    // 2026-12-08 (kullanıcı: "İşçi bölümü 35 te geldiğinde art arda 3 bölüm işçi olsun. Yılanda böyle olsun 3 bölüm art arda. Sonra
    // nezaman gelirse hep 3 bölüm art arda"): işçi ve yılan blokları tam 3 bölüm; fazlası yalnız-renk olur, kısası sonraki bölümlere uzar.
    for (let a = 1; a <= 1000;) {
        let b = a; while (b + 1 <= 1000 && out[b + 1] === out[a]) b++;
        if ((out[a] === 'worker' || out[a] === 'snake') && a >= SCHED_FROM && (out[a - 1] === 'worker' || out[a - 1] === 'snake')) {
            for (let x = a; x <= b; x++) out[x] = 'renk'; // iki özel blok arka arkaya gelmesin
        } else if (out[a] === 'worker' || out[a] === 'snake') {
            for (let x = a + 3; x <= b; x++) out[x] = 'renk';
            for (let x = b + 1; x < a + 3 && x <= 1000; x++) out[x] = out[a];
            b = Math.min(1000, a + 2);
        }
        a = b + 1;
    }
    // 2026-12-07 (kullanıcı: "akan bölümlerde su, kum, lav, çakıl dünyaya göre olsun. mesela kızıl gezegende lav aksın"):
    // WORLD_FLOW_FROM'dan sonra akış bloğunun malzemesi, bloğun başladığı gezegenin malzemesidir (planetFlow).
    for (let a = WORLD_FLOW_FROM, k = 0; a <= 1000;) {
        let b = a; while (b + 1 <= 1000 && out[b + 1] === out[a]) b++;
        if (FLOWS.includes(out[a])) {
            // Blok gezegen sınırını aşarsa: iki parça da en az 3 bölümse sınırda bölünür, değilse çoğunluğun gezegeni.
            const edge = Math.floor((a - 1) / PLANET_LEVELS) * PLANET_LEVELS + PLANET_LEVELS + 1;   // sonraki gezegenin ilk bölümü
            const kk = k++;
            if (edge <= b && edge - a >= 3 && b - edge + 1 >= 3) {
                for (let x = a; x < edge; x++) out[x] = planetFlow(a, kk);
                for (let x = edge; x <= b; x++) out[x] = planetFlow(edge, kk);
            } else {
                const m = planetFlow(edge <= b && b - edge + 1 > edge - a ? edge : a, kk);
                for (let x = a; x <= b; x++) out[x] = m;
            }
        }
        a = b + 1;
    }
    // Sondaki blok 3'ten kısa kalırsa öncekine katılır.
    let n = 0; for (let x = 1000; x > 0 && out[x] === out[1000]; x--) n++;
    if (n < 3) for (let x = 1000; x > 1000 - n; x--) out[x] = out[1000 - n];
    return out;
})();

// Blok içindeki bölüm: tarz sabit, kasa/buz/yılan türü değişir.
function variant(lv, style, r) {
    const u = unlocked(lv);
    const late = lv >= 500;
    const f = {};
    if (style === 'worker') { f.worker = 1; return f; }
    if (style === 'snake') {
        f.snake = u.has('snake2') && r() < (lv > 100 ? 0.65 : 0.5) ? 2 : 1;
        if (f.snake === 2 && u.has('shield') && r() < 0.45) f.shield = 1;
        return f;
    }
    if (style !== 'renk') {
        f.flow = style;
        if (u.has('wood') && r() < 0.45) f.crate = u.has('steel') && lv > 100 ? pick(r, ['wood', 'mix', 'steel']) : 'wood';
        else if (u.has('ice') && r() < 0.35) f.ice = 1;
        return f;
    }
    if (lv > 100) {
        if (r() < 0.2) return f; // dinlenme: yalnız renk görevi
        f.crate = pick(r, ['wood', 'mix', 'steel', 'mix']);
        if (r() < 0.5) f.ice = r() < (late ? 0.5 : 0.25) ? 2 : 1;
        if (r() < 0.15) delete f.crate;
        return f;
    }
    if (u.has('wood') && r() < 0.6) f.crate = u.has('steel') ? pick(r, ['wood', 'mix', 'steel']) : 'wood';
    if (u.has('ice') && r() < (f.crate ? 0.35 : 0.55)) f.ice = lv >= 30 && r() < 0.3 ? 2 : 1;
    return f;
}

function feature(lv) {
    const f0 = feature0(lv);
    // 2026-12-08 (kullanıcı: "Aşağı yukarı her bölüme tahta veya buz veya çelik kasa koy"): yılan/işçi dışında kasasız bölüm kalmaz.
    if (!f0.snake && !f0.worker && !f0.crate) f0.crate = unlocked(lv).has("steel") ? pick(rng(lv * 29 + 11), ["wood", "mix", "steel", "wood"]) : "wood";
    if (EARLY[lv] || f0.snake || f0.worker || !f0.crate) return f0;
    const r = rng(lv * 13 + 5);
    if (!f0.flow && r() < 0.3) f0.under = 1;
    if (r() < (f0.ice ? 0.45 : 0.25)) f0.iceCrate = pick(r, ['top', 'top', 'alt', lv > 300 ? 'all' : 'top']);
    return f0;
}

function feature0(lv) {
    const r = rng(lv * 7 + 3);
    if (EARLY[lv]) return { ...EARLY[lv] };
    if (INTRO[lv]) return { ...INTRO[lv] };
    // tanıtımdan hemen sonraki bölüm sade: yeni özellik tek başına pekişsin
    if (['snake', 'worker'].includes(STYLE[lv]) || ['snake', 'worker'].includes(cat(INTRO[lv - 1] || {}))) {
        // yılan/işçi bloğu tam 3 bölüm (STYLE); bloğun dışına taşan tanıtım kopyası yok
        if (['snake', 'worker'].includes(STYLE[lv])) return variant(lv, STYLE[lv], r);
    }
    else if (INTRO[lv - 1]) { const g = { ...INTRO[lv - 1] }; delete g.intro; delete g.hard; if (!g.snake && !g.worker && !g.crate) g.crate = "wood"; return g; }
    const f = variant(lv, STYLE[lv], r);
    // 2026-12-07 (kullanıcı: "oyunda hemen hemen heryere kasa koyalım bol koyalım 7 8 tane değil"): yılan bölümleri dışında her bölümde
    // kasa (yılan kasaya çarpınca yanar; yeni malzemenin ilk tanıtım bölümleri INTRO'da kasasız kalır).
    if (!f.snake && !f.worker && !f.crate) { const u = unlocked(lv); f.crate = u.has("steel") ? pick(r, ["wood", "mix", "steel", "wood"]) : "wood"; }
    if (lv % 10 === 0) {
        f.hard = true;
        if (lv > 100 && !f.snake && !f.worker) {
            if (!f.flow) { f.crate = pick(r, ['mix', 'steel']); f.ice = r() < 0.5 ? 2 : 1; }
            else if (!f.crate && r() < 0.5) f.crate = pick(r, ['mix', 'steel']);
        }
    }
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
    // 2026-12-08 (kullanıcı: "Kasa dizlimleri türlü türlü yap"): yeni dizilimler.
    zigzag: (x, w, H) => x % 2 === 0 ? Math.max(1, H - 1) : 1,                                   // diş diş
    saw: (x, w, H) => 1 + Math.round((x % 3) * (H - 1) / 2),                                      // testere
    plateau: (x, w, H) => Math.abs(x - (w - 1) / 2) <= 1.01 ? H : Math.ceil(H / 3),               // ortada yayla
    castle: (x, w, H) => (x === 0 || x === w - 1 || Math.abs(x - (w - 1) / 2) < 0.6) ? H : Math.ceil(H / 2), // kale: üç burç
    wave: (x, w, H) => Math.max(1, Math.round(1 + (H - 1) * (0.5 + 0.5 * Math.sin(x * 1.3)))),     // dalga
    gate: (x, w, H) => Math.abs(x - (w - 1) / 2) < 1.01 ? 0 : H - 1,                               // ortası açık kapı
    hill: (x, w, H) => Math.max(1, H - Math.round(Math.abs(x - w * 0.3) * 1.2)),                  // sola yakın tepe
    hillR: (x, w, H) => Math.max(1, H - Math.round(Math.abs(x - w * 0.7) * 1.2)),                 // sağa yakın tepe
    steps2: (x, w, H) => 1 + Math.floor(x / 2) % Math.max(2, H),                                   // iki adımlı merdiven
    pillars: (x, w, H) => (x % 3 === 0) ? H : 1,                                                   // sütunlar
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
    full: () => 1,
    band: (x, k, w, rows) => k >= rows - 2 ? 1 : 0,
};
const ICE_LIST = Object.keys(ICE_SHAPES);
const ICE_DENSE = ['rows', 'checker', 'diagonal', 'frame', 'center', 'full', 'band', 'corners'];

function floorRows(w) { return Math.max(1, Math.floor(w / 2) - 2); }
function crateMaxH(w) { return w >= 10 ? w - 3 : w - 2; }
// Kasa tabanı: akışsız bölümde her sütunda en az bu kadar kasa (bol kasa; profilin tümsekleri bunun üstüne).
const CRATE_BASE = 2, CRATE_BASE_FLOW = 1;

// Harita: satırlar yukarıdan aşağı (yalnız kullanılan alt bölüm). '.' boş, 'o' taş, 'w' ahşap, 's' çelik, 'i'/'I' buz.
function buildMap(lv, f, w, h, r, moves) {
    const grid = Array.from({ length: h }, () => Array(w).fill('.'));
    const set = (x, k, c) => { const y = h - 1 - k; if (y >= 0 && y < h && x >= 0 && x < w) grid[y][x] = c; };
    const get = (x, k) => grid[h - 1 - k][x];
    let rows = floorRows(w);
    let crateShape = null, iceShape = null;
    const colH = Array(w).fill(0); // sütundaki kasa yüksekliği (buzlu taşlar kasanın üstüne dizilir)
    if (f.crate) {
        crateShape = f.shape || pick(r, f.ice ? ["v", "towers", "bowl", "stairsL", "stairsR", "comb", "zigzag", "castle", "gate", "pillars", "saw"] : CRATE_LIST); // buzlu bölümde ortası açık dizilim
        let H = crateMaxH(w) + (f.hp || 0);
        if (f.flow) H = Math.max(3, H - 2);            // akışlı bölümde kasa alçak: malzeme akabilsin
        if (f.hard) H = Math.min(crateMaxH(w) + (f.hp || 0), H + 1);
        for (let x = 0; x < w; x++) {
            // Akışlı bölümde orta sütun (gider) tabanı açık kalır; buzlu bölümde taban yok (buz dipteki taş satırlarında).
            const base = f.ice ? 0 : f.flow ? (Math.abs(x - (w - 1) / 2) < 1 ? 0 : CRATE_BASE_FLOW) : f.base != null ? f.base : CRATE_BASE; // buzlu bölümde taban yok: buz dipteki taşlarda
            const ch = clamp(Math.max(base, CRATE_SHAPES[crateShape](x, w, H)), 0, H);
            // 2026-12-08: bazı bölümlerde kasalar bir sıra taşın üstünde durur (alttaki taş kırılınca kasa iner).
            const under = ch > 0 ? (f.under || 0) : 0;
            colH[x] = ch + under;
            for (let k = 0; k < under; k++) set(x, k, 'o');
            for (let k = under; k < under + ch; k++) {
                let c = 'w';
                if (f.crate === 'steel') c = 's';
                else if (f.crate === 'mix') c = k - under < Math.ceil(ch / 2) ? 's' : 'w'; // alt çelik, üst ahşap
                // 2026-12-08 (kullanıcı: "Buzlu kasalarda yap önce buz erir sonra kasa kırılır 2 vuruş yani"): c buzlu ahşap, k buzlu çelik.
                const top = k === under + ch - 1;
                if (f.iceCrate && (f.iceCrate === 'all' || (f.iceCrate === 'top' && top) || (f.iceCrate === 'alt' && (x + k) % 2 === 0))) c = c === 's' ? 'k' : 'c';
                set(x, k, c);
            }
        }
        // Çok ileri bölüm (800+, 11 kolon): tahtanın ortasında da kasa adası; blok içinden geçer, altı doldurulur.
        if (lv >= 800 && w >= 10) {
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
    // 2026-12-08 (kullanıcı: "buz 4 5 tane değil tatmin edici seviyede olsun"): buzlu bölümde 3–4 taş satırı, taşların en az yarısı buzlu.
    if (f.ice) rows = Math.max(rows, f.iceRows || (f.crate ? 3 : 4));
    // Buzlu bölümde taş katmanı her sütunda kasanın üstünde (kasa buzu azaltmasın); diğerlerinde dipteki boşluklar.
    const kOf = (x, j) => f.ice ? colH[x] + j : j;
    for (let j = 0; j < rows; j++) for (let x = 0; x < w; x++) if (get(x, kOf(x, j)) === '.') set(x, kOf(x, j), 'o');
    if (f.ice) {
        iceShape = f.iceShape || pick(r, ICE_DENSE);
        // buz: taş satırlarında; kasa yoksa üstte bir sıra daha taş da buzlanabilir
        let n = 0;
        for (let j = 0; j < rows; j++) for (let x = 0; x < w; x++) {
            const k = kOf(x, j);
            if (get(x, k) !== 'o') continue;
            const v = ICE_SHAPES[iceShape](x, j, w, rows);
            if (!v) continue;
            const dbl = f.ice === 2 && (x + j) % 2 === 0;
            set(x, k, dbl ? 'I' : 'i'); n++;
        }
        // en az taşların yarısı buzlu (dizilimin seyrek kaldığı yerde alttan dama deseniyle tamamlanır)
        let stones = 0; for (let j = 0; j < rows; j++) for (let x = 0; x < w; x++) if ('oiI'.includes(get(x, kOf(x, j)))) stones++;
        const want = Math.ceil(stones * 0.5);
        for (let pass = 0; pass < 2 && n < want; pass++)
            for (let j = 0; j < rows && n < want; j++) for (let x = 0; x < w && n < want; x++)
                if (get(x, kOf(x, j)) === 'o' && (pass === 1 || (x + j) % 2 === 0)) { set(x, kOf(x, j), f.ice === 2 && (x + j) % 2 === 0 ? 'I' : 'i'); n++; }
    }
    // 2026-12-08 (kullanıcı: "kasa çoksa buz sayısını dengeleyelim ... dengeli buz kasa sayısı sağlasın"): kasa + buz toplamı
    // obstacleBudget'ı geçerse fazla buz (üstten başlayarak) sade taşa döner; buzlu bölümde en az 3 buz.
    // Kullanıcı ("Kasalarıda dengeli yap"): kasalar tek başına hedefi geçerse önce fazla kasa üstten başlayarak kalkar (buzlu kasa
    // buzlu taşa, kasa sade taşa döner; ortadaki sabit ada en son), buza hedefin dörtte biri kadar yer kalır.
    {
        const budget = obstacleBudget(lv, w, h, moves);
        const crateCells = [], islands = [];
        for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
            const c = grid[y][x];
            if ('wsck'.includes(c)) crateCells.push([x, y]);
            else if ('WS'.includes(c)) islands.push([x, y]);
        }
        const crateCap = f.ice ? Math.max(4, budget - Math.max(3, Math.round(budget / 4))) : budget;
        let crates = crateCells.length + islands.length;
        for (const [x, y] of crateCells.concat(islands)) {
            if (crates <= crateCap) break;
            const c = grid[y][x];
            grid[y][x] = c === 'c' || c === 'k' ? 'i' : 'o';
            crates--;
        }
        const cells = [];
        for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) { const c = grid[y][x]; if (c === 'i' || c === 'I') cells.push([x, y]); }
        const minIce = f.ice ? Math.min(cells.length, 3) : 0;
        let ice = cells.length;
        for (const [x, y] of cells) { // yukarıdan aşağı
            if (crates + ice <= budget || ice <= minIce) break;
            grid[y][x] = 'o'; ice--;
        }
    }
    // Kullanılmayan üst satırları at.
    let top = 0;
    while (top < h && grid[top].every(c => c === '.')) top++;
    return { map: grid.slice(top).map(a => a.join('')), crateShape, iceShape };
}

/** 2026-12-08 dengeli buz/kasa: görünen pencerede aynı anda bulunacak kasa + buz hedefi (oyundaki GameController.DropObstacleBudget ile aynı):
 *  pencere hücrelerinin %30'u (1–10. bölüm) / %40'ı, en çok hamle sayısının %80'i, en az 4.
 *  (2026-12-08 kullanıcı: "Çokta azaltma ama. Ben oynadım çok zor değiller": %22/%30 ve %60'tan yükseltildi.) */
function obstacleBudget(lv, w, view, moves) {
    let b = Math.round(w * view * (lv <= 10 ? 0.3 : 0.4));
    if (moves > 0) b = Math.min(b, Math.round(moves * 0.8));
    return Math.max(4, b);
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
    const pal = decadePalette(lv);
    const out = [];
    while (out.length < n) { const c = pick(r, pal); if (!out.includes(c)) out.push(c); }
    return out.map(c => ({ type: 'collectColor', color: c, amount: 8 }));
}

const SHOWCASE = new Set([]); // 2026-12-07: 10'luk renk kuralı geldi; mağaza görselinin renkleri çekimde verilir (bölüm dosyası 10'luğun renklerini korur)
const SHOWCASE_COLORS = ['blue', 'coral', 'navy'];

function level(lv, opt) {
    opt = opt || {};
    const r = rng(opt.seed != null ? opt.seed : lv * 131 + 17);
    const f = opt.f || feature(lv);
    let w = width(opt.widthLv || lv), h = HEIGHT[w];
    // 2026-12-07 (kullanıcı: "yılan bölümleri hangi seviyede ise kolon sayısı ona uygun olsun"): seviyenin genişliği; çift ise bir
    // fazlası (tek genişlik: kafes bir sütunun altında, tahtanın tam ortasında). Yükseklik 12 (kafes altta sığsın).
    if (f.snake || f.worker) { if (w % 2 === 0) w += w + 1 > 10 ? -1 : 1; }
    h = rowsFor(w, !!f.flow); // akıtmasız bölümde boru sırası yok, tahta daha uzun // 2026-12-07 kullanıcı: "satırda en üst sınıra kadar olsun"
    const id = opt.id || 'drop_' + String(lv).padStart(4, '0');
    // 2026-12-08 kayan tahta (kullanıcı: "görünen satırın 2 katı olacak toplam satır ... ekran 1 satır aşağıya kayacak"): akış, yılan ve
    // işçi bölümleri dışında tahta görünen satırın iki katı; dropView görünen satır sayısı (GameController.DropScroll).
    // 2026-12-08 (kullanıcı: "Tüm bölümlerde satır sayısı görünenin iki katı olacak"): akışlı bölümler de kayan tahta (akış yalnız
    // görünen pencerede); yılan ve işçi bölümleri (kafes tahtanın altında, tahta boyunca yürür/iter) ile kar (taş yüzeyine yağar) hariç.
    const scroll = !f.snake && !f.worker && f.flow !== "snow";
    const d = {
        schemaVersion: 2, id, title: 'drop_well', trialType: 'drop3d', capabilities: ['specials'],
        width: w, height: scroll ? 2 * h : h, moveLimit: (20 + ((opt.widthLv || lv) >= 450 ? 2 : 0) + (f.hard ? -2 : 0)) * (scroll ? 2 : 1), // kayan tahtada taş iki kat rollEnabled: false, startingRoll: false,
        dropLevel: lv, goals: goalsFor(lv, f, r),
    };
    if (scroll) d.dropView = h;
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
        // 2026-12-07 (kullanıcı: "Seviyesine göre yiyeceği yem sayısı artsın hemen bitmesin"): 40. bölümde 12, her 50 bölümde +1, en çok 30.
        // 2026-12-08 (kullanıcı: "seviye arttıkça uğraş artacak yılan daha çok yem toplayacak"): 20 bölümde bir +1, en çok 40.
        d.snakeFood = clamp(12 + Math.floor((lv - 40) / 20), 12, 40) + (f.snake === 2 ? 2 : 0);
        if (f.shield) d.snakeShield = 1;
        // Hız (2026-12-07, kullanıcı: "16. ve 17. bölümlerdeki yılanın hızı orta seviye yılan bölümünde olsun. Düşük seviye yılan
        // bölümünde daha yavaş olsun"): 100. bölüme dek yavaş, 500e dek orta (test bölümleri 16-17: 240 ms), sonra biraz hızlı.
        d.snakeStepMs = lv < 100 ? 320 : lv < 500 ? 240 : 210;
        if (!d.goals.length) d.goals = goalsFor(lv, {}, r);
    } else if (f.worker) {
        // İşçi: renk aşaması kasasız (kasalar ikinci aşamada bulmacayla gelir). Kasa sayısı ve çekme (zorluk) seviyeyle artar.
        d.dropWorker = 1;
        // 2026-12-08 (kullanıcı: "işçi daha çok kasa itecek"; zorluk "kısmen"): kasa sayısı 1→4, çekme yavaş artar.
        d.workerCrates = lv < 60 ? 1 : lv < 150 ? 2 : lv < 400 ? 3 : lv < 750 ? 4 : 5; // kullanıcı: "Çok ileri bölümlerde 5 taşa kadar çıkar"
        d.workerPulls = clamp(4 + Math.floor((lv - 35) / 90), 4, 12) + (f.hard ? 2 : 0);
        if (!d.goals.length) d.goals = goalsFor(lv, {}, r);
    } else if (f.crate || f.ice) {
        info = buildMap(lv, f, w, h, r, d.moveLimit);
        d.dropMap = info.map;
    }
    // Mağaza görsellerinin bölümleri (2026-12-07, kullanıcı: "Ekran görüntülerini aldığın bölümlerde taş renkleri turkuaz kırmızı ve mavi
    // olsun"): blue = turkuaz, coral = kırmızı, navy = mavi taş modeli.
    if (SHOWCASE.has(lv) && !opt.id) {
        d.dropColors = SHOWCASE_COLORS.slice();
        const used = [];
        for (const g of d.goals) { const c = SHOWCASE_COLORS.find(x => !used.includes(x) && (x === g.color || !SHOWCASE_COLORS.includes(g.color))); g.color = c; used.push(c); }
    }
    // Hücreler: hepsi etkin; en alt satır paleti tohumlar (çalışma anında temizlenir).
    d.cells = [];
    for (let y = 0; y < d.height; y++) for (let x = 0; x < w; x++)
        d.cells.push({ x, y, active: true, layers: y === d.height - 1 ? [decadePalette(lv)[x % decadePalette(lv).length]] : [] });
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

function dailyFeature(day, t, r, lv) {
    const u = unlocked(t.minLevel);
    const opts = [{}];                                         // yalnız renk (en zor ayarla)
    if (u.has('wood')) opts.push({ crate: u.has('steel') ? 'mix' : 'wood' });
    if (u.has('ice')) opts.push({ ice: t.minLevel >= 30 ? 2 : 1 });
    if (u.has('wood') && u.has('ice')) opts.push({ crate: u.has('steel') ? pick(r, ['mix', 'steel']) : 'wood', ice: 1 });
    if (lv >= WORLD_FLOW_FROM) opts.push({ flow: planetFlow(lv, day) });   // gezegenin malzemesi
    else {
        for (const fl of ['water', 'sand', 'lava', 'snow']) if (u.has(fl)) opts.push({ flow: fl });
        if (u.has('gravel') && day % 8 === 0) opts.push({ flow: 'gravel' });   // çakıl seyrek
    }
    if (u.has('snake1')) opts.push({ snake: u.has('snake2') ? 2 : 1, shield: u.has('shield') ? 1 : 0 });
    const f = { ...opts[(day * 7 + t.tier * 3) % opts.length] };
    f.hard = true;
    return f;
}

function writeDaily(outDir) {
    fs.mkdirSync(outDir, { recursive: true });
    for (const n of fs.readdirSync(outDir)) if (/^daily_d\d+_t\d+\.json$/.test(n) && !n.endsWith('.meta')) fs.unlinkSync(path.join(outDir, n));
    const days = [];
    for (let day = 1; day <= DAILY_DAYS; day++) {
        const levels = {};
        for (const t of DAILY_TIERS) {
            const r = rng(day * 1009 + t.tier * 31);
            let lv = t.maxLevel - (t.maxLevel % 3); if (lv < 3) lv = 3;   // zor kademe: (lv-1)%3 == 2
            const f = dailyFeature(day, t, r, lv);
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
    // 2026-12-13 Burst Flow V2: 1–10 elle tasarlandı (tools/drop-hand.py → tools/drop-hand/); üretici onları ezmez, elle olanı kopyalar.
    const hand = path.join('tools/drop-hand', d.id + '.json');
    if (fs.existsSync(hand)) { fs.copyFileSync(hand, path.join(OUT, d.id + '.json')); continue; }
    fs.writeFileSync(path.join(OUT, d.id + '.json'), JSON.stringify(d));
    rowsOut.push([lv, cat(f), d.width, d.height, f.flow || '', d.dropWater || '', f.crate || '', f.ice || '', f.snake ? f.snake + (f.shield ? '+kalkan' : '') : f.worker ? 'işçi' : '',
        f.hard ? 'zor' : '', info.crateShape || '', info.iceShape || '', f.intro || ''].join('\t'));
}
fs.mkdirSync('Logs', { recursive: true });
fs.writeFileSync('Logs/drop_bolumler.tsv', rowsOut.join('\n'));
console.log(`${COUNT} bölüm yazıldı → ${OUT}; özet Logs/drop_bolumler.tsv`);
