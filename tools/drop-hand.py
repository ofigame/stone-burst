# 2026-12-13 Burst Flow V2: elle tasarlanan ilk 10 blok indirme bölümü (kullanıcı: "chatgpt planına göre ilerleyelim", "İlk 10 bölüm").
# Plan (Logs/oyun_yazarligi/chatgpt_tutma_stratejisi_ozet.md §5): 1 ilk kırılış, 2 ustalık puanı, 3 roket, 4 ilk takviye, 5 kasa,
# 6 özel taşlar, 7 ustalıkla takviye, 8 özel taş birleşimi, 9 kurtarma bloğu, 10 final.
# Yapı: hazır taş tabanında dikey "oluklar" var; her oluğun her satırı, oluğa doğru renk inerse 3'lü (ya da 4'lü/5'li) sıra kurar.
# Sabit bloklar (dropBlocks) oluklara uyan dikey bloklardır; yanlış oluğa inen blok sıra kurmaz (karar oyuncunun). Tabanda baştan sıra
# ya da kare yoktur (aşağıda denetlenir). Sonra bloklar sabit tohumla (dropSeed) gelir, her oynayış aynı.
# Kullanım: py -3.12 -I tools/drop-hand.py  → tools/drop-hand/*.json ve Assets/KatKat/Resources/Drop/drop_0001…0010.json
import json, os, shutil

C, B, Y, P = 0, 1, 2, 3          # mercan, mavi, inci, mor (LayerColor)
NAMES = {0: 'coral', 1: 'blue', 2: 'yellow', 3: 'purple'}
W = 7

def lines_or_squares(grid):
    """grid[y][x] renk ya da None; sıra (3+) ya da 2x2 kare var mı."""
    h = len(grid)
    for y in range(h):
        for x in range(W):
            c = grid[y][x]
            if c is None or c in ('w', 's', 'i'):
                continue
            if x + 2 < W and grid[y][x + 1] == c and grid[y][x + 2] == c: return (x, y, 'yatay')
            if y + 2 < h and grid[y + 1][x] == c and grid[y + 2][x] == c: return (x, y, 'dikey')
            if x + 1 < W and y + 1 < h and grid[y][x + 1] == c and grid[y + 1][x] == c and grid[y + 1][x + 1] == c: return (x, y, 'kare')
    return None

def level(lv, h, rows, slots, blocks, goals, moves, tip, waves=-1, colors=(C, Y, P), seed=None, extra_map_bottom=()):
    """rows: y → satır listesi (renk, None = oluk, 'w' kasa, 'i' buzlu taş); taban satırları yukarıdan aşağı."""
    grid = [[None] * W for _ in range(h)]
    base_top = h - len(rows) - len(extra_map_bottom)
    for k, r in enumerate(list(rows) + list(extra_map_bottom)):
        grid[base_top + k] = list(r)
    bad = lines_or_squares(grid)
    assert bad is None, (lv, 'tabanda sıra/kare', bad)
    m = []
    for y in range(base_top, h):
        s = ''
        for x in range(W):
            v = grid[y][x]
            s += '.' if v is None else v if isinstance(v, str) else str(v)
        m.append(s)
    d = {
        'schemaVersion': 2, 'id': f'drop_{lv:04d}', 'title': 'drop_well', 'trialType': 'drop3d', 'capabilities': ['specials'],
        'width': W, 'height': h, 'moveLimit': moves, 'dropLevel': lv,
        'goals': [{'type': 'collectColor', 'color': NAMES[c], 'amount': n} for c, n in goals],
        'dropColors': [NAMES[c] for c in colors],
        'dropMap': m, 'dropBlocks': blocks, 'dropSeed': seed or 1000 + lv, 'dropGoalsFixed': True, 'dropTip': f'v2_{lv:02d}',
        'cells': [{'x': x, 'y': y, 'active': True, 'layers': []} for y in range(h) for x in range(W)],
    }
    if waves >= 0: d['dropWaves'] = waves
    return d

def cyc(cols, y, k):
    return cols[(y + k) % len(cols)]

def two_slot_rows(h, depth, cols=(C, Y, P), mid=None, layout='A', off=0):
    """İki oluk. A: [a . a m b . b] (x1, x5); B: [m a . a b . b] (x2, x5); C: [a . a b . b m] (x1, x4). a, b, m satırda farklı,
    alt alta değişir (sıra ve kare yok)."""
    rows, ta, tb = [], {}, {}
    for y in range(h - depth, h):
        a, b, m_ = cyc(cols, y + off, 0), cyc(cols, y + off, 1), cyc(cols, y + off, 2)
        ta[y], tb[y] = a, b
        mm = m_ if mid is None else mid(y, m_)
        rows.append({'A': [a, None, a, mm, b, None, b], 'B': [mm, a, None, a, b, None, b], 'C': [a, None, a, b, None, b, mm]}[layout])
    return rows, ta, tb

def vblocks(t, ys):
    """Dikey blok: ys satırlarını yukarıdan aşağı t renkleriyle doldurur."""
    return '/'.join(str(t[y]) for y in ys)

def groups3(h, depth):
    ys = list(range(h - depth, h))
    return [ys[i:i + 3] for i in range(len(ys) - 3, -1, -3)]   # alttan yukarı

OUT = 'tools/drop-hand'
os.makedirs(OUT, exist_ok=True)
L = {}

# 1 — ilk kırılış (kullanıcı 2026-12-13: "2 taş var sadece. 2 taş ile oyun hemen biter"): 3 renk. Tek orta oluk; satır [p q a . a q p],
# a = oluğa inecek renk; satırlar alt alta döner (sıra ve kare yok). Oluğa doğru inen her taş 3'lü sıra kurar. Karar az, hızlı ilk kırılış.
# En üst satır boş kalır (taş en üst satıra varınca dizme biter): taban 1–9, oluk 9 hücre = 3 blok; 4. blok üst satıra iner.
h = 10
rows1, slot1 = [], {}
for y in range(1, h):
    a, q, pp = cyc((C, Y, P), y, 0), cyc((C, Y, P), y, 1), cyc((C, Y, P), y, 2)
    slot1[y] = a
    rows1.append([pp, q, a, None, a, q, pp])
L[1] = level(1, h, rows1, None, [vblocks(slot1, [7, 8, 9]), vblocks(slot1, [4, 5, 6]), vblocks(slot1, [1, 2, 3]), '203'],
             [(C, 14), (Y, 14), (P, 14)], 10, 'first', waves=0, colors=(C, Y, P))

# 2 — ustalık puanı: iki oluk (x1, x5), 6 satır; doğru oluğa inen blok 3 sıra = 6 puan, yanlış oluğa inen 0.
def two_slot_level(lv, goals, moves, waves, crates=False, ice_mid=False, order='AB', cols=(C, Y, P), layout='A', off=0):
    h, depth = (11 if crates else 10), 6
    hb = h - (1 if crates else 0)
    mid = (lambda y, m: 'w' if y % 2 == 0 else m) if crates else ((lambda y, m: 'i' if y % 2 == 1 else m) if ice_mid else None)
    rows, ta, tb = two_slot_rows(hb, depth, cols, mid, layout, off)
    bl = []
    for g in groups3(hb, depth):
        for s in order:
            bl.append(vblocks(ta if s == 'A' else tb, g))
    floor = [['w'] * W] if crates else []
    return level(lv, h, rows, None, bl, goals, moves, None, waves=waves, colors=cols, extra_map_bottom=floor)

L[2] = two_slot_level(2, [(C, 20), (Y, 20), (P, 20)], 10, 0)
# 3 — roket: aynı yapı, 5 puanda tepsi roketi; görev roketle kolaylaşır.
L[3] = two_slot_level(3, [(C, 20), (Y, 20), (P, 20)], 9, 0, order='BA', layout='B', off=1)
# 4 — ilk takviye: tek dalga.
L[4] = two_slot_level(4, [(C, 21), (Y, 21), (P, 21)], 8, 1, layout='C', off=2)
# 5 — kasa: orta sütunda kasalar (sıra kırılınca yanındaki kasa açılır) ve dipte kasa sırası.
L[5] = two_slot_level(5, [(C, 20), (Y, 20), (P, 20)], 8, 2, crates=True)

# 6 — özel taşlar: oluk x2, satır [a a . a b . b]: doğru blok 4'lü sıra = roket; oluk x5 3'lü sıra. Dipte kasa.
def special_level(lv, goals, moves, waves, five=False, cols=(C, Y, P)):
    h, depth = 11, 6
    hb = h - 1
    rows, ta, tb = [], {}, {}
    for y in range(hb - depth, hb):
        a, b, m = cyc(cols, y, 0), cyc(cols, y, 1), cyc(cols, y, 2)
        ta[y], tb[y] = a, b
        if five:
            rows.append([a, a, None, a, a, m, ('w' if y % 2 == 0 else b)])   # 5'li sıra: bomba
        else:
            rows.append([a, a, None, a, b, None, b])
    bl = []
    for g in groups3(hb, depth):
        bl.append(vblocks(ta, g))
        if not five: bl.append(vblocks(tb, g))
    return level(lv, h, rows, None, bl, goals, moves, None, waves=waves, colors=cols, extra_map_bottom=[['w'] * W])

L[6] = special_level(6, [(C, 21), (Y, 21), (P, 21)], 8, 2)
# 7 — ustalıkla takviye: 10 puanda takviye bloğu; kasalı iki oluk.
L[7] = two_slot_level(7, [(C, 21), (Y, 21), (P, 21)], 8, 1, crates=True, order='BA', layout='B', off=1)
# 8 — özel taş birleşimi: 5'li sıralar bomba üretir, bombalar oluk sütununda alt alta; ikisini birbirine kaydır.
L[8] = special_level(8, [(C, 21), (Y, 21), (P, 21)], 8, 2, five=True)
# 9 — kurtarma bloğu: dalga yok, oluk yok denecek kadar az (tek oluk), görev büyük; tıkanınca kurtarma bloğu gelir.
def rescue_level(lv, goals, moves, cols=(C, Y, P)):
    h, depth = 11, 6
    hb = h - 1
    rows, ta, tb = two_slot_rows(hb, depth, cols, lambda y, m: 'w' if y % 3 == 0 else m)
    # ikinci oluk kapalı (hazır taş): yalnız x1 oluğu
    for k, y in enumerate(range(hb - depth, hb)):
        r = rows[k]
        r[5] = next(c for c in cols if c != r[4] and c != r[6] and (k == 0 or c != rows[k - 1][5]) and (k + 1 >= len(rows) or True))
    bl = [vblocks(ta, g) for g in groups3(hb, depth)]
    return level(lv, h, rows, None, bl, goals, moves, None, waves=0, colors=cols, extra_map_bottom=[['w'] * W])

L[9] = rescue_level(9, [(C, 22), (Y, 22), (P, 22)], 9)
# 10 — final: kasa + buz, iki oluk, iki dalga, büyük görev.
L[10] = two_slot_level(10, [(C, 23), (Y, 23), (P, 23)], 8, 2, crates=True, layout='C', off=2)
# 10'da orta sütun kasaları buzlu kasa (c) olur
# 2026-12-13 (kullanıcı: "bu ikisinide oyuna ekle kasa gibi kırıla kırıla açılsınlar"): 7. bölümün dip sırası Kristal Kaya (x, 4 vuruş),
# 10. bölümün dip sırası Katmanlı Kaya (y, 3 vuruş).
L[7]['dropMap'][-1] = L[7]['dropMap'][-1].replace('w', 'x')
L[10]['dropMap'] = [r[:3] + ('c' if r[3] == 'w' and i < len(L[10]['dropMap']) - 1 else r[3]) + r[4:] for i, r in enumerate(L[10]['dropMap'])]
L[10]['dropMap'][-1] = L[10]['dropMap'][-1].replace('w', 'y')

for lv, d in L.items():
    d['dropTip'] = f'v2_{lv:02d}'
    p = os.path.join(OUT, d['id'] + '.json')
    with open(p, 'w', encoding='utf-8') as f:
        json.dump(d, f, ensure_ascii=False)
    shutil.copy(p, os.path.join('Assets/KatKat/Resources/Drop', d['id'] + '.json'))
    print(lv, d['height'], d['moveLimit'], len(d['dropBlocks']), 'blok', d['dropMap'])
