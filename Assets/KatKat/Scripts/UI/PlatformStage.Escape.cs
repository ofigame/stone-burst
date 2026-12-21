using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-14 Kaçış Odası (kullanıcı: "Royal match gibi oyunlarda ... karakterin kaçabilmesi için önündeki çakıl yığınının akıp
    /// gitmesi gerekiyor"; iki reklam videosunun analizi Logs/oyun_yazarligi/kacis_reklam_analizi.md; "2 bölüm yap bakalım").
    /// <para>İşçi taş bir mahzende kapana kısılır: sağdaki kapının önünü çakıl yığını kapatır, soldan (1. bölüm) ya da tepeden
    /// (2. bölüm) sivri demir duvar cırcır gibi adım adım yaklaşır (süre göstergesi; can çubuğu yok). Bulmaca blok indirmenin çakıl
    /// akışıdır: kırılan taşların yerine yeni taş gelmez, boşalan yere yığından çakıl akar. Yığın tahtaya aktıkça zeminin altına çöker;
    /// tamamı aktığında kapı açılır, duvar geri çekilir, işçi kaçar. Duvar işçiye değerse işçi sıkışır (çizgi film ezilmesi), bölüm
    /// kaybedilir.</para>
    /// <para>Görseller (ChatGPT, docs/varliklar/platform/kaynak/kit/kacis_parca.png) → Resources/Platform/Kit/Kacis.</para>
    /// </summary>
    public sealed partial class PlatformStage
    {
        /// <summary>Kaçış bölümünün türü: 0 soldan duvar, 1 tepeden tavan. Create'ten önce verilir.</summary>
        public static int EscapeKind;

        /// <summary>Yığında kalan çakıl payı (1 dolu → 0 boş; denetleyici: tank / tank kapasitesi).</summary>
        public System.Func<float> EscapeFill;
        /// <summary>Çakıl şu an tahtaya akıyor mu (zemin yarığında düşen çakıl).</summary>
        public System.Func<bool> EscapePouring;

        private const string Kac = "Kit/Kacis/";
        private bool _escape;

        // Oda (dünya birimi; yürüme çizgisi y = 0). İşçinin gövdesi _workerX + HpBarDx'te.
        private const float EscStop = C - 200f;                 // işçi gövdesi C - 60
        private const float DoorX = C + 300f, HeapX = C + 290f, HeapW = 500f, SlotX = C + 290f;
        private const float RoomL = C - 900f, RoomR = C + 900f, RoomTop = 760f;
        private const float StripWalkEscape = 230f;
        /// <summary>Duvarın sivri uçları: başta ve işçiye değdiği yerde (x; tavanda y).</summary>
        private const float WallFrom = C - 520f, WallTo = C - 150f, CeilFrom = 700f, CeilTo = 395f;
        /// <summary>Duvar bu kadar saniyede işçiye varır (bulmaca kipinde, pencere kapalıyken); bir adım EscStep saniyede.</summary>
        private float EscSeconds => EscapeKind == 0 ? 90f : 75f;
        private const float EscStep = 3f;

        private RectTransform _heapMask, _heap, _door, _doorOpen, _wall, _chute;
        private Image _doorImg;
        private float _heapShown = 0f, _wallShown, _ratchet, _openT = -1f, _squash;
        private readonly List<(RectTransform Rt, Image Img, Vector2 V, float T)> _pebbles = new List<(RectTransform, Image, Vector2, float)>();
        private float _pebbleAcc;

        private float StopX => _escape ? EscStop : WorkerStop;

        // ---- Kurulum ---------------------------------------------------------------------------------------------------

        private void BuildEscape()
        {
            // Zemin altı: koyu taş; zeminin önünde yarık (çakıl buradan tahtaya akar).
            var under = UiFactory.Image("Under", _bgLayer, null, new Color(0.16f, 0.10f, 0.08f, 1f));
            under.raycastTarget = false;
            var urt = under.rectTransform;
            urt.anchorMin = urt.anchorMax = Vector2.zero; urt.pivot = new Vector2(0.5f, 1f);
            urt.sizeDelta = new Vector2(4000f, 2000f);
            urt.anchoredPosition = new Vector2(C, -360f); // oda görselinin taş zemininin altı

            // Oda: tek görsel (mahzen duvarı, kirişler, fener, taş zemin); zemin çizgisi görselin alttan %22'si.
            var room = Pic("Room", _bgLayer, Kac + "room_wall", RoomR - RoomL, new Vector2(0.5f, 0.22f), out var ri);
            room.anchoredPosition = new Vector2(C, 0f);
            if (Spr(Kac + "room_wall") == null) ri.color = new Color(0.55f, 0.32f, 0.2f, 1f);

            // Zemin yarığı: yığının altı, çakıl buradan tahtaya akar.
            Strip(SlotX - 150f, SlotX + 150f, 4f, 900f, new Color(0.10f, 0.06f, 0.05f, 1f));
            Strip(SlotX - 160f, SlotX - 140f, 4f, 900f, new Color(0.42f, 0.30f, 0.22f, 1f));
            Strip(SlotX + 140f, SlotX + 160f, 4f, 900f, new Color(0.42f, 0.30f, 0.22f, 1f));

            // Kapı: kapalı ve açık (kazançta değişir).
            _door = Pic("Door", _world, Kac + "door_closed", 400f, new Vector2(0.5f, 0.03f), out _doorImg);
            _door.anchoredPosition = new Vector2(DoorX, -4f);
            if (Spr(Kac + "door_closed") == null) _doorImg.color = new Color(0.45f, 0.27f, 0.12f, 1f);
            _doorOpen = Pic("DoorOpen", _world, Kac + "door_open", 400f, new Vector2(0.5f, 0.03f));
            _doorOpen.anchoredPosition = new Vector2(DoorX, -4f);
            _doorOpen.gameObject.SetActive(false);

            // Oluk: tavandan yığının tepesine (girişte çakıl buradan dökülür).
            _chute = Pic("Chute", _world, Kac + "chute", 200f, new Vector2(0.5f, 0f));
            _chute.anchoredPosition = new Vector2(HeapX + 40f, 430f);

            // Yığın: zemin çizgisinden yukarısını gösteren maskenin içinde; azaldıkça zeminin altına çöker.
            _heapMask = UiFactory.Rect("HeapMask", _world);
            _heapMask.anchorMin = _heapMask.anchorMax = Vector2.zero; _heapMask.pivot = new Vector2(0.5f, 0f);
            _heapMask.sizeDelta = new Vector2(HeapW + 200f, 900f);
            _heapMask.anchoredPosition = new Vector2(HeapX, 0f);
            _heapMask.gameObject.AddComponent<RectMask2D>();
            _heap = Pic("Heap", _heapMask, Kac + "heap", HeapW, new Vector2(0.5f, 0.02f), out var hi);
            if (Spr(Kac + "heap") == null) hi.color = new Color(0.5f, 0.55f, 0.58f, 1f);
            _heap.anchorMin = _heap.anchorMax = new Vector2(0.5f, 0f);

            // Sivri duvar (0: soldan, sivri uçlar sağa; 1: tepeden, uçlar aşağı).
            _wall = Pic("Spikes", _world, Kac + "spikes", 230f, new Vector2(0.96f, 0.5f), out var wi);
            if (Spr(Kac + "spikes") == null) wi.color = new Color(0.25f, 0.32f, 0.45f, 1f);
            if (EscapeKind == 1) _wall.localRotation = Quaternion.Euler(0f, 0f, -90f);

            _alarm = UiFactory.Title("Alarm", _world, "!", 110, new Color(1f, 0.86f, 0.2f, 1f), new Color(0.35f, 0.1f, 0.02f, 1f));
            _alarm.raycastTarget = false;
            var art = _alarm.rectTransform;
            art.anchorMin = art.anchorMax = Vector2.zero;
            art.pivot = new Vector2(0.5f, 0f);
            art.sizeDelta = new Vector2(120f, 150f);
            _alarm.gameObject.SetActive(false);
        }

        private void Strip(float x0, float x1, float yTop, float h, Color c)
        {
            var img = UiFactory.Image("Floor", _world, null, c);
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = Vector2.zero; rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(x1 - x0, h);
            rt.anchoredPosition = new Vector2(x0, yTop);
        }

        // ---- Akış ------------------------------------------------------------------------------------------------------

        /// <summary>Cırcır adımı (PoisonStep): duvar bir adım yaklaşır, işçi irkilir.</summary>
        private void EscapeRatchet()
        {
            _hp = Mathf.Max(0f, _hp - EscStep / EscSeconds);
            _ratchet = 1f;
            _flinch = 1f;
            _alarmT = 0.9f;
            Sound?.Invoke("crate-armor", -10f, 0.45f);
            Haptic?.Invoke();
            if (_hp <= 0f && _burnT < 0f) { _burnT = 0f; Sound?.Invoke("crate-armor", -14f, 0.8f); }
        }

        /// <summary>Bulmaca çözüldü: kapı açılır (Assemble kipinde EscapeOpenStep).</summary>
        private void EscapeComplete() { _openT = 0f; _alarm.gameObject.SetActive(false); }

        /// <summary>Kapı açılışı ve duvarın geri çekilişi; bitince true.</summary>
        private bool EscapeOpenStep(float dt)
        {
            float t0 = _openT;
            _openT += dt;
            if (t0 < 0.35f && _openT >= 0.35f)
            {
                _door.gameObject.SetActive(false);
                _doorOpen.gameObject.SetActive(true);
                Fx(Kac + "dust", new Vector2(DoorX, 170f), 380f, 0.7f, new Vector2(0f, 40f), 0f);
                Sound?.Invoke("crate-armor", 3f, 0.8f);
                Sound?.Invoke("crystal-chime", 2f, 0.6f);
                Haptic?.Invoke();
            }
            return _openT > 1.3f;
        }

        /// <summary>Apply'dan her karede: yığın, akan çakıl, duvar, kapı, tedirgin işçi, sıkışma.</summary>
        private void EscapeApply()
        {
            if (!_escape || _heap == null) return;
            float dt = _dt;
            bool live = (_mode == Mode.Puzzle || _mode == Mode.ToPuzzle || _mode == Mode.WaitTap) && _burnT < 0f;

            // Yığın: girişte oluktan dolar; bulmacada tank payına iner; kazançta tamamen çöker.
            float want = _mode == Mode.Intro ? Mathf.Clamp01((_t - 0.3f) / 1.4f) : _openT >= 0f ? 0f : Mathf.Clamp01(EscapeFill?.Invoke() ?? 1f);
            _heapShown = Mathf.MoveTowards(_heapShown, want, dt * (_mode == Mode.Intro ? 1.2f : 0.5f));
            float hh = _heap.sizeDelta.y;
            _heap.anchoredPosition = new Vector2(Mathf.Sin(_time * 30f) * 1.5f * (want < _heapShown - 0.002f ? 1f : 0f), -(1f - _heapShown) * hh * 1.02f);
            bool introPour = _mode == Mode.Intro && _t > 0.2f && _heapShown < 0.999f;
            bool pour = introPour || (_mode == Mode.Puzzle && (EscapePouring?.Invoke() ?? false)) || (_openT >= 0f && _openT < 0.4f);
            _chute.gameObject.SetActive(true);

            // Akan çakıl: girişte oluktan yığına, bulmacada zemin yarığından aşağı (tahtaya).
            if (pour)
            {
                _pebbleAcc += dt * 26f;
                while (_pebbleAcc >= 1f)
                {
                    _pebbleAcc -= 1f;
                    Vector2 p = introPour ? new Vector2(HeapX + 40f + Random.Range(-45f, 45f), 440f) : new Vector2(SlotX + Random.Range(-70f, 70f), Random.Range(-10f, 20f));
                    Pebble(p, new Vector2(Random.Range(-40f, 40f), Random.Range(-160f, -60f)));
                }
            }
            for (int i = _pebbles.Count - 1; i >= 0; i--)
            {
                var (rt, img, v, t) = _pebbles[i];
                t += dt;
                v.y -= 1800f * dt;
                rt.anchoredPosition += v * dt;
                rt.localRotation = Quaternion.Euler(0f, 0f, t * 300f);
                float floor = introPour ? (_heapShown * hh * 0.8f) : -900f;
                if (rt.anchoredPosition.y < floor || t > 1.4f) { UiFactory.Kill(rt.gameObject); _pebbles.RemoveAt(i); continue; }
                _pebbles[i] = (rt, img, v, t);
            }

            // Sivri duvar: cırcır adımlarıyla (sekmeli) yaklaşır; kazançta geri çekilir; kayıpta son hamle.
            float target = _openT >= 0f ? -0.25f : 1f - _hp;
            if (_burnT >= 0f) target = 1.08f;
            _wallShown = Mathf.MoveTowards(_wallShown, target, dt * (_openT >= 0f ? 0.9f : _burnT >= 0f ? 1.6f : 0.35f));
            _ratchet = Mathf.Max(0f, _ratchet - dt * 3f);
            float jolt = Mathf.Sin(_ratchet * Mathf.PI) * 10f;
            float shake = live && 1f - _hp > 0.7f ? Mathf.Sin(_time * 50f) * 2f : 0f;
            if (EscapeKind == 0)
            {
                _wall.anchoredPosition = new Vector2(Mathf.LerpUnclamped(WallFrom, WallTo, _wallShown) + jolt, 220f + shake);
                if (_mode == Mode.Intro) _wall.anchoredPosition += new Vector2(-(1f - Mathf.Clamp01((_t - 0.8f) / 0.6f)) * 400f, 0f);
            }
            else
            {
                _wall.anchoredPosition = new Vector2(_workerX + HpBarDx + shake, Mathf.LerpUnclamped(CeilFrom, CeilTo, _wallShown) - jolt);
                if (_mode == Mode.Intro) _wall.anchoredPosition += new Vector2(0f, (1f - Mathf.Clamp01((_t - 0.8f) / 0.6f)) * 400f);
            }

            // Kayıp: işçi çizgi film gibi yassılaşır (yandan ya da tepeden), toz çıkar.
            if (_burnT >= 0f)
            {
                if (_squash <= 0f && _wallShown > 1.04f)
                {
                    _squash = 0.001f;
                    Puff(new Vector2(_workerX + HpBarDx, 160f), 1.1f, new Color(0.75f, 0.68f, 0.6f, 1f));
                    Sound?.Invoke("bug-poof", -6f, 0.8f);
                    Haptic?.Invoke();
                }
                if (_squash > 0f) _squash = Mathf.Min(1f, _squash + dt * 6f);
            }
            float sq = EaseOutBounce(_squash);
            var wrt = _wView.rectTransform;
            wrt.localScale = EscapeKind == 0 ? new Vector3(1f - 0.45f * sq, 1f + 0.06f * sq, 1f) : new Vector3(1f + 0.25f * sq, 1f - 0.5f * sq, 1f);
            if (EscapeKind == 0 && _squash > 0f) _nervX = 40f * sq;

            // Çıkış: kapıdan geçerken işçi söner.
            if (_mode == Mode.Exit || _mode == Mode.Done)
            {
                float x = _workerX + HpBarDx;
                var c = _wView.color; c.a = Mathf.Clamp01(1f - (x - (DoorX - 40f)) / 120f); _wView.color = c;
            }

            if (_burnT < 0f) WorkerNervous(dt, live, 1f - _hp);
            else _alarm.gameObject.SetActive(false);
            TickFx(dt);
        }

        private void Pebble(Vector2 p, Vector2 v)
        {
            var img = UiFactory.Image("Pebble", _world, UiArt.Circle, Color.white);
            img.raycastTarget = false;
            float r = Random.value;
            img.color = r < 0.45f ? new Color(0.62f, 0.64f, 0.66f, 1f) : r < 0.8f ? new Color(0.36f, 0.66f, 0.66f, 1f) : new Color(0.9f, 0.9f, 0.88f, 1f);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            float s = Random.Range(20f, 34f);
            rt.sizeDelta = new Vector2(s, s * 0.82f);
            rt.anchoredPosition = p;
            _pebbles.Add((rt, img, v, 0f));
        }

        /// <summary>Yakalama: duvarı ve canı verilen paya getirir (1 başlangıç, 0 temas).</summary>
        public void EscapeTimeForTest(float hpLeft) { _hp = _hpShown = Mathf.Clamp01(hpLeft); _wallShown = 1f - _hp; if (_hp <= 0f && _burnT < 0f) _burnT = 0f; }
    }
}
