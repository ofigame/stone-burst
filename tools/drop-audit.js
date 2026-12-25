// 2026-12-08 mağaza sürümü öncesi bölüm denetimi (kullanıcı: "Çok detaylı test yap ölç ... tam kapsamlı inceleme"):
// Resources/Drop (1000 ana bölüm) ve Resources/Daily (günlük bulmaca) dosyalarını kurallara göre denetler, özet sayıları verir.
// Kullanım: node tools/drop-audit.js → Logs/drop_audit.txt (hata yoksa çıkış kodu 0).
const fs = require('fs');
const path = require('path');
const DROP = 'Assets/KatKat/Resources/Drop', DAILY = 'Assets/KatKat/Resources/Daily';
const errs = [], warns = [], lines = [];
const err = (id, m) => errs.push(id + ': ' + m), warn = (id, m) => warns.push(id + ': ' + m);
const COLORS = ['purple', 'blue', 'coral', 'navy', 'yellow'];
const colorCount = lv => lv <= 30 ? 3 : lv >= 651 ? 5 : 4;
// 2026-12-08 kırmızı + beyaz hep birlikte (drop-levels.js COMBOS ile aynı).
const COMBOS = {
    3: [['coral', 'yellow', 'purple'], ['purple', 'blue', 'navy'], ['coral', 'yellow', 'blue'], ['coral', 'yellow', 'navy']],
    4: [['coral', 'yellow', 'purple', 'blue'], ['coral', 'yellow', 'blue', 'navy'], ['coral', 'yellow', 'purple', 'navy']],
    5: [['coral', 'yellow', 'purple', 'blue', 'navy']],
};
const palette = lv => { const d = Math.floor((lv - 1) / 10), l = COMBOS[colorCount(lv)]; return l[d % l.length].slice(); };

function check(d, file, main) {
    const id = d.id || file;
    if (d.trialType !== 'drop3d') err(id, 'trialType ' + d.trialType);
    if (!(d.width >= 7 && d.width <= 10)) err(id, 'genişlik ' + d.width);
    // 2026-12-13 Burst Flow V2: elle tasarlanan bölümler (dropBlocks) kısa tahta, rakamlı harita ve oluk düzeni kullanır.
    const hand = Array.isArray(d.dropBlocks) && d.dropBlocks.length > 0;
    if (!(d.height >= 10 && d.height <= 32)) err(id, 'yükseklik ' + d.height + ' (oyunun doğrulayıcısı 6–32 kabul eder)');
    if (!(d.moveLimit > 0)) err(id, 'hamle ' + d.moveLimit);
    if (d.cells.length !== d.width * d.height) err(id, 'hücre sayısı');
    const view = d.dropView || d.height;
    if (d.dropView && d.height !== 2 * d.dropView) err(id, 'kayan tahta 2× değil');
    const goals = d.goals || [];
    if (!goals.length && !(d.dropWater > 0)) err(id, 'görev yok');
    const lv = d.dropLevel;
    for (const g of goals) {
        if (g.type !== 'collectColor') err(id, 'görev türü ' + g.type);
        if (lv && !palette(lv).includes(g.color)) err(id, 'görev rengi paletin dışında: ' + g.color);
        if (!(g.amount > 0 && g.amount <= 30)) err(id, 'görev miktarı ' + g.amount);
    }
    if (new Set(goals.map(g => g.color)).size !== goals.length) err(id, 'aynı renk iki görev');
    const m = d.dropMap || [];
    let crates = 0, ice = 0, iceCrate = 0, stones = 0;
    if (m.length) {
        if (!hand && m.length > (d.dropView ? view - 1 : view - 4)) err(id, `harita çok yüksek (${m.length} satır, görünen ${view}${d.dropView ? ', kayan' : ''})`);
        for (const r of m) if (r.length !== d.width) err(id, 'harita satır genişliği ' + r.length);
        for (const r of m) for (const c of r) {
            if (!'.oiIwsWSckxy'.includes(c) && !(hand && c >= '0' && c <= '5')) err(id, 'bilinmeyen harita harfi ' + c);
            if ('wsWS'.includes(c)) crates++;
            if ('iI'.includes(c)) ice++;
            if ('ck'.includes(c)) { iceCrate++; crates++; }
            if ('oiI'.includes(c) || (c >= '0' && c <= '5')) stones++;
        }
        // Havada duran yok: her sütunda dolu hücrenin altı dolu (sabit orta kasa W/S hariç: içinden geçilir).
        for (let x = 0; x < d.width; x++) {
            let seenEmpty = false;
            for (let y = m.length - 1; y >= 0; y--) {
                const c = m[y][x];
                if (c === '.') seenEmpty = true;
                else if (seenEmpty && !'WS'.includes(c)) { err(id, `havada duran hücre (${x},${y}) '${c}'`); break; }
            }
        }
    }
    if (d.dropWorker) { if (!(d.workerCrates >= 1 && d.workerCrates <= 5)) err(id, 'işçi kasa ' + d.workerCrates); if (d.width % 2 === 0) err(id, 'işçi çift genişlik'); }
    if (d.dropSnake) { if (!(d.snakeFood >= 10 && d.snakeFood <= 45)) err(id, 'yılan yem ' + d.snakeFood); if (d.width % 2 === 0) err(id, 'yılan çift genişlik'); }
    return { id, lv, view, crates, ice, iceCrate, stones, worker: !!d.dropWorker, snake: !!d.dropSnake, flow: d.dropWater > 0 ? (d.dropFlow || 'water') : '', scroll: !!d.dropView, w: d.width, moves: d.moveLimit, goals: goals.length, hand };
}

// Ana bölümler
const files = fs.readdirSync(DROP).filter(f => /^drop_\d{4}\.json$/.test(f)).sort();
if (files.length !== 1000) err('Drop', 'bölüm sayısı ' + files.length);
const info = [];
for (const f of files) {
    let d; try { d = JSON.parse(fs.readFileSync(path.join(DROP, f), 'utf8')); } catch (e) { err(f, 'JSON ' + e.message); continue; }
    const i = info.length + 1;
    if (d.id !== 'drop_' + String(i).padStart(4, '0') || d.dropLevel !== i) err(f, 'kimlik/sıra');
    if (!fs.existsSync(path.join(DROP, f + '.meta'))) err(f, '.meta yok');
    info.push(check(d, f, true));
}
// İşçi/yılan blokları tam 3, arka arkaya değil
const kind = info.map(x => x.worker ? 'W' : x.snake ? 'Y' : '.');
let prevEnd = -9;
for (let i = 0; i < kind.length;) {
    let j = i; while (j + 1 < kind.length && kind[j + 1] === kind[i]) j++;
    if (kind[i] !== '.') { if (j - i + 1 !== 3) err('blok', `${kind[i]} ${i + 1}-${j + 1} uzunluk ${j - i + 1}`); if (prevEnd === i - 1) err('blok', `özel bloklar bitişik ${i + 1}`); prevEnd = j; }
    i = j + 1;
}
if (info[34] && !info[34].worker) err('drop_0035', 'işçi değil');
// İlk 20: bol kasa, buzlu bölümde yoğun buz
for (const x of info.slice(0, 20)) {
    if (!x.hand && x.crates < (x.ice > 0 ? 10 : 12)) err(x.id, 'ilk 20 bölümde kasa az: ' + x.crates); // buzlu bölümde kasa dengelenir (en az 10)
}
// 2026-12-08 dengeli buz/kasa (kullanıcı: "kasa çoksa buz sayısını dengeleyelim"): kasa + buz, drop-levels.js obstacleBudget'ı geçmez
// (fazla buz silinir; buzlu bölümde en az 3 buz kalır). Kasalar tek başına hedefi geçerse uyarı.
const budgetOf = x => { let b = Math.round(x.w * x.view * (x.lv <= 10 ? 0.3 : 0.4)); if (x.moves > 0) b = Math.min(b, Math.round(x.moves * 0.8)); return Math.max(4, b); };
for (const x of info) {
    if (x.worker || x.snake) continue;
    const b = budgetOf(x);
    if (x.ice > 3 && x.crates + x.ice > b) err(x.id, `kasa+buz ${x.crates}+${x.ice} > ${b}`);
    if (!x.hand && x.crates > b) warn(x.id, `kasa tek başına çok: ${x.crates} > ${b}`);
}

// Günlük
const idx = JSON.parse(fs.readFileSync(path.join(DAILY, 'daily_index.json'), 'utf8'));
let dailyN = 0;
for (const day of idx.days) for (const t of Object.keys(day.levels)) {
    const f = day.levels[t] + '.json', p = path.join(DAILY, f);
    if (!fs.existsSync(p)) { err(f, 'günlük dosyası yok'); continue; }
    if (!fs.existsSync(p + '.meta')) warn(f, '.meta yok (Unity içe aktarınca oluşur)');
    try { check(JSON.parse(fs.readFileSync(p, 'utf8')), f, false); dailyN++; } catch (e) { err(f, 'JSON ' + e.message); }
}
const extra = fs.readdirSync(DAILY).filter(f => /^daily_d\d+_t\d+\.json$/.test(f)).length;
if (extra !== dailyN) warn('Daily', `klasörde ${extra} dosya, dizinde ${dailyN}`);

// Özet
const cnt = (f) => info.filter(f).length;
lines.push(`Ana bölüm: ${info.length}; günlük: ${dailyN} (${idx.days.length} gün × ${idx.tiers.length} grup)`);
lines.push(`Kasalı: ${cnt(x => x.crates > 0)}, buzlu: ${cnt(x => x.ice > 0)}, buzlu kasalı: ${cnt(x => x.iceCrate > 0)}, akışlı: ${cnt(x => x.flow)}, yılan: ${cnt(x => x.snake)}, işçi: ${cnt(x => x.worker)}, kayan tahta: ${cnt(x => x.scroll)}`);
const avg = (a) => a.length ? (a.reduce((s, v) => s + v, 0) / a.length).toFixed(1) : '-';
for (const [a, b] of [[1, 20], [21, 100], [101, 300], [301, 650], [651, 1000]]) {
    const s = info.slice(a - 1, b);
    lines.push(`${a}–${b}: ort. kasa ${avg(s.filter(x => x.crates).map(x => x.crates))}, ort. buz (buzlu bölümde) ${avg(s.filter(x => x.ice).map(x => x.ice + x.iceCrate))}, ort. hamle ${avg(s.map(x => x.moves))}`);
}
lines.push('');
lines.push(`HATA: ${errs.length}`); lines.push(...errs.slice(0, 200));
lines.push(`UYARI: ${warns.length}`); lines.push(...warns.slice(0, 100));
fs.mkdirSync('Logs', { recursive: true });
fs.writeFileSync('Logs/drop_audit.txt', lines.join('\n'));
console.log(lines.join('\n'));
process.exit(errs.length ? 1 : 0);
