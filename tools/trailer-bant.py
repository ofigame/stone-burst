# Stone Burst bant oyunu tanıtım videosu kurgusu (2026-12-25, kullanıcı: "Reklam videosu oluştur. Parmağı kullanmayı unutma.
# Kurguyu güzel yap"). Kareler: Unity TapeTrailer (Logs/captures/trailer_bant[_en]/s*/f_NNNN.jpg + sfx.tsv).
# Kullanım: py -3.12 -I tools/trailer-bant.py → Builds/Video/StoneBurst_bant_en_9x16.mp4
import os, subprocess, sys

sys.stdout.reconfigure(encoding="utf-8")
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
os.chdir(ROOT)
LANG = "en"
SRC = "Logs/captures/trailer_bant" + ("" if LANG == "tr" else "_" + LANG)
TMP = "Logs/trailer_bant_tmp_" + LANG
OUT = "Builds/Video"
os.makedirs(TMP, exist_ok=True)
os.makedirs(OUT, exist_ok=True)
FPS = 30
XF = 0.22  # geçiş süresi

# 2026-12-25 kullanıcı düzeltmesi: yalnız İngilizce, harita/akvaryum (ana sayfa) yok, hızlandırma yok; ileri bölümde (200, buzlu + kilitli)
# parmak önce kilitli bandı dener, açılmaz; sonra bölüm sakin tempoda çözülür.
TEXT = {
    "hook": "Peel the tape,\nrescue the pets!",
    "locked": "Locked? Hmm...",
    "order": "Find the right order!",
    "all": "Rescue them all!",
    "cta": "PLAY FREE",
    "tag": "Tape Puzzle",
}

def marks(name):
    m = {}
    for line in open(f"{SRC}/{name}/marks.tsv", encoding="utf-8"):
        p = line.strip().split("\t")
        if len(p) == 2:
            m[p[0]] = int(p[1])
    return m

MK = marks("s6_kilit")
END6 = int(open(f"{SRC}/s6_kilit/end.txt").read().strip())
# (klasör, ilk kare, son kare, hız, [(yazı, başlangıç sn, bitiş sn|None)])
SCENES = [
    ("s1_kanca", 0, 118, 1.0, [("hook", 0.15, None)]),
    ("s6_kilit", 0, MK["cut"], 1.0, [("locked", 0.15, MK["solve"] / FPS), ("order", MK["solve"] / FPS + 0.1, None)]),
    ("s6_kilit", MK["cut"], min(END6, MK["win"] + 90), 1.0, [("all", 0.15, None)]),
]
TRANS = ["slideleft", "fade", "fade"]
END_SEC = 3.2

FONT = TMP + "/font.ttf"
with open("Assets/KatKat/Resources/Typography/Nunito-ExtraBold.ttf", "rb") as a, open(FONT, "wb") as b:
    b.write(a.read())


def ff(args, what):
    r = subprocess.run(["ffmpeg", "-y", "-loglevel", "error"] + args)
    if r.returncode != 0:
        raise SystemExit("ffmpeg hata: " + what)


def caption(caps):
    """Üst bant + iki katmanlı yazı(lar); her yazı 0,2 sn'de yukarıdan kayarak gelir, penceresi bitince söner."""
    out = []
    for txtfile, start, end in caps:
        en = f":enable='lt(t\\,{end:.3f})'" if end else ""
        common = (f"fontfile={FONT}:textfile={txtfile}:fontsize=92:line_spacing=4:x=(w-tw)/2:"
                  f"y='158-th/2+max(0\\,40*(1-(t-{start})/0.2))':alpha='clip((t-{start})/0.2\\,0\\,1)'{en}")
        out.append(f"drawtext={common}:fontcolor=0x002A30@0.55:borderw=22:bordercolor=0x002A30@0.35:shadowy=10:shadowcolor=black@0.35,"
                   f"drawtext={common}:fontcolor=white:borderw=10:bordercolor=0x0B5560")
    return (
        # koyu turkuaz yarı saydam üst bant (HUD'u örter), alt kenarı yumuşak
        "drawbox=x=0:y=0:w=iw:h=316:color=0x04323A@0.8:t=fill,"
        "drawbox=x=0:y=316:w=iw:h=14:color=0x04323A@0.45:t=fill,"
        "drawbox=x=0:y=330:w=iw:h=10:color=0x04323A@0.2:t=fill,"
        + ",".join(out)
    )


segs, durs, sfx = [], [], []
for si, (name, a, b, speed, caps) in enumerate(SCENES):
    d = f"{SRC}/{name}"
    n = b - a
    dur = n / FPS / speed
    cl = []
    for j, (key, t0, t1) in enumerate(caps):
        txt = f"{TMP}/c{si}_{j}.txt"
        with open(txt, "w", encoding="utf-8", newline="\n") as f:
            f.write(TEXT[key])
        cl.append((txt.replace(":", "\\:"), t0, t1))
    out = f"{TMP}/seg{si}.mp4"
    vf = f"setpts=PTS/{speed},fps={FPS}," + caption(cl)
    ff(["-framerate", str(FPS), "-start_number", str(a), "-i", f"{d}/f_%04d.jpg", "-frames:v", str(n),
        "-vf", vf, "-c:v", "libx264", "-crf", "17", "-preset", "medium", "-pix_fmt", "yuv420p", out], name)
    # ses olayları; "#shift X" satırından sonra saat X ileri; kesilen hamlelerin sesleri (kesimden sonra, kaydırmadan önce) atılır
    mk = marks(name) if os.path.exists(f"{d}/marks.tsv") else {}
    cut_t = mk.get("cut", 10 ** 6) / FPS
    ev, shift = [], 0.0
    for line in open(f"{d}/sfx.tsv", encoding="utf-8"):
        p = line.strip().split("\t")
        if p and p[0] == "#shift":
            shift = float(p[1]); continue
        if len(p) < 3:
            continue
        tt = float(p[0]) - shift
        if shift == 0 and tt > cut_t + 0.3:
            continue
        t = tt - a / FPS
        if t < 0 or t > n / FPS:
            continue
        ev.append((t / speed, p[1], float(p[2])))
    segs.append(out); durs.append(dur); sfx.append(ev)
    print(f"{name}[{a}:{b}]: {n} kare, {dur:.2f} sn, {len(ev)} ses")

# ---- Bitiş kartı: akvaryumun bulanık son karesi, logo, ikon, nabız gibi atan düğme ---------------------------------------------
last = f"{SRC}/s6_kilit/f_0000.jpg"
cta_txt = f"{TMP}/cta.txt"; tag_txt = f"{TMP}/tag.txt"
open(cta_txt, "w", encoding="utf-8", newline="\n").write(TEXT["cta"])
open(tag_txt, "w", encoding="utf-8", newline="\n").write(TEXT["tag"])
endv = f"{TMP}/end.mp4"
fc = (
    f"[0:v]scale=1080:1920,gblur=sigma=34,eq=brightness=-0.16:saturation=1.2,loop=loop=-1:size=1:start=0,trim=duration={END_SEC},setpts=PTS-STARTPTS,fps={FPS}[bg];"
    # logo: 0,25 sn'de büyüyerek gelir
    f"[1:v]scale=900:-1,format=rgba[lg];"
    f"[2:v]scale=380:380,format=rgba,geq=r='r(X,Y)':g='g(X,Y)':b='b(X,Y)':a='alpha(X,Y)*lte(hypot(max(0,abs(X-189.5)-104),max(0,abs(Y-189.5)-104)),86)'[ic];"
    f"[3:v]scale=w='700*(1+0.045*sin(2*PI*1.7*t))':h=-1:eval=frame,format=rgba[bt];"
    f"[bg][ic]overlay=x=(W-w)/2:y='300+max(0\\,120*(1-t/0.3))':format=auto:enable='gte(t,0)'[a];"
    f"[a][lg]overlay=x=(W-w)/2:y=700:format=auto[b];"
    f"[b][bt]overlay=x=(W-w)/2:y='1560-h/2':format=auto:enable='gte(t,0.35)'[c];"
    f"[c]drawtext=fontfile={FONT}:textfile={tag_txt}:fontsize=74:fontcolor=white:borderw=8:bordercolor=0x0B5560:x=(w-tw)/2:y=1330:alpha='clip((t-0.2)/0.25\\,0\\,1)',"
    f"drawtext=fontfile={FONT}:textfile={cta_txt}:fontsize=78:fontcolor=white:borderw=5:bordercolor=0x1E6B12:x=(w-tw)/2:y=1560-th/2-8:enable='gte(t,0.35)'[v]"
)
ff(["-i", last, "-i", "Assets/KatKat/Resources/PremiumV4/ui/logo-stoneburst.png", "-i", "docs/varliklar/magaza/bant/ikon_512.png",
    "-i", "Assets/KatKat/Resources/Tape/SatinPanels/ui/primary.png", "-filter_complex", fc, "-map", "[v]", "-t", str(END_SEC),
    "-c:v", "libx264", "-crf", "17", "-pix_fmt", "yuv420p", endv], "bitiş")
segs.append(endv); durs.append(END_SEC); sfx.append([(0.35, "level-reward", 0.9)])

# ---- Geçişler ---------------------------------------------------------------------------------------------------------------
inputs = []
for s in segs:
    inputs += ["-i", s]
fc, prev, off = [], "[0:v]", 0.0
offsets = [0.0]
for i in range(1, len(segs)):
    off += durs[i - 1] - XF
    offsets.append(off)
    lab = f"[x{i}]"
    fc.append(f"{prev}[{i}:v]xfade=transition={TRANS[i - 1]}:duration={XF}:offset={off:.3f}{lab}")
    prev = lab
total = off + durs[-1]
video = f"{TMP}/video.mp4"
ff(inputs + ["-filter_complex", ";".join(fc), "-map", prev, "-c:v", "libx264", "-crf", "18", "-pix_fmt", "yuv420p", video], "geçiş")

# ---- Ses: müzik + oyunun efektleri ----------------------------------------------------------------------------------------
AUD = "Assets/KatKat/Resources/Audio"
def wav(name):
    for d in ("V18", "V17", "Vr1", "TriKat", "V16"):
        p = f"{AUD}/{d}/{name}.wav"
        if os.path.exists(p):
            return p
    return None

ain = ["-i", f"{AUD}/TriKat/game-music.mp3"]
parts = [f"[0:a]atrim=0:{total:.3f},volume=0.42,afade=t=in:d=0.4,afade=t=out:st={total - 1.2:.3f}:d=1.2[m]"]
labels = ["[m]"]
k = 1
for i, ev in enumerate(sfx):
    for (t, name, v) in ev:
        p = wav(name)
        if not p:
            continue
        ain += ["-i", p]
        ms = int((offsets[i] + t) * 1000)
        parts.append(f"[{k}:a]volume={min(1.0, v) * 0.9:.2f},adelay={ms}|{ms}[e{k}]")
        labels.append(f"[e{k}]")
        k += 1
parts.append("".join(labels) + f"amix=inputs={len(labels)}:normalize=0:duration=first,alimiter=limit=0.95[a]")
audio = f"{TMP}/audio.m4a"
ff(ain + ["-filter_complex", ";".join(parts), "-map", "[a]", "-c:a", "aac", "-b:a", "192k", audio], "ses")

final = f"{OUT}/StoneBurst_bant_{LANG}_9x16.mp4"
ff(["-i", video, "-i", audio, "-map", "0:v", "-map", "1:a", "-c:v", "copy", "-c:a", "copy", "-shortest", "-movflags", "+faststart", final], "birleştir")
print(f"{final}: {total:.1f} sn, {k - 1} efekt")
