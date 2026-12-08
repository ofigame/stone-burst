using System;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// Kısa efekt sesleri koddan sentezlenir (ses dosyası gerekmez). Dalga başına tek ana ses çalınır;
    /// zincir perdesi kademeli artar ama sınırlıdır.
    /// </summary>
    public sealed class SoundBank : MonoBehaviour
    {
        private const int Rate = 44100;
        private AudioClip[] _clips;
        private AudioSource[] _sources;
        private int _next;

        private bool _enabled = true;

        /// <summary>Ses ayarı. Kapatılınca çalan efektler de hemen susar; kapalıyken yeni ses başlamaz.</summary>
        public bool Enabled
        {
            get => _enabled;
            set
            {
                _enabled = value;
                if (!value && _sources != null) foreach (var s in _sources) s.Stop();
                if (!value && _pulse != null) { _pulse.Stop(); _pulse.volume = 0f; }
                if (!value) ClearSerial();
            }
        }

        // v10 WAV efektleri (docs/v10/TriKat-Mavi-Liman-Ust-Parcalar/ses → Resources/Audio/TriKat). Yüklenemezse sentez.
        private AudioClip _tap, _pop, _chain4, _reward;

        /// <summary>V16 dosyaları eskilerden ~11 dB yüksek (tepe −2,4…−3,9 dB; v10 −15…−16 dB): eski miks düzeyine yakın kazanç.
        /// Cihazda dinlenip ayarlanacak.</summary>
        public const float TapGain = 0.45f, PopGain = 0.4f, BlastGain = 0.5f;

        /// <summary>Bütün efektlerin ortak düzeyi (kullanıcı, 2026-11-22: "telefonu son sese aldığımda aşırı yüksek çıkıyor sesler.
        /// Bunu biraz dengeleyelim").</summary>
        public const float MasterGain = 0.6f;

        /// <summary>Dört vuruşlu zincir WAV'ı yüklü mü (yüklüyse hamle başına bir kez çalınır).</summary>
        public bool HasChainWav => _chain4 != null;

        /// <summary>Son çalınan klibin adı ve sayacı (testler: üst üste binme ve tek seferlik kontrolü).</summary>
        public string LastClip { get; private set; } = "";
        public int PlayCount { get; private set; }
        /// <summary>Çalınan her klibin adı (testler).</summary>
        public Action<string> OnPlayed;

        public static SoundBank Create(Transform parent)
        {
            var go = new GameObject("Sound");
            go.transform.SetParent(parent, false);
            var b = go.AddComponent<SoundBank>();
            b._sources = new AudioSource[4];
            for (int i = 0; i < b._sources.Length; i++)
            {
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                s.volume = MasterGain;
                b._sources[i] = s;
            }
            b._serial = new AudioSource[2];
            for (int i = 0; i < b._serial.Length; i++)
            {
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                b._serial[i] = s;
            }
            b._clips = new[]
            {
                Make("tap", 0.05f, (t, d) => Sine(t, 880f) * Decay(t, 60f) * 0.35f),
                Make("invalid", 0.16f, (t, d) => Sine(t, t < 0.07f ? 240f : 200f) * Gate(t, 0.0f, 0.06f, 0.09f, 0.15f) * 0.3f),
                Make("peel", 0.22f, PeelVoice),
                Make("chain", 0.32f, (t, d) => (Sine(t, 660f) * 0.6f + Sine(t, 1320f) * 0.25f + Sine(t, 1980f) * 0.1f) * Decay(t, 9f) * Attack(t, 0.004f) * 0.32f),
                Make("rollGain", 0.36f, (t, d) => Sine(t, t < 0.12f ? 523f : t < 0.24f ? 659f : 784f) * Decay(t % 0.12f, 14f) * 0.32f),
                Make("rollUse", 0.3f, (t, d) => Noise(t) * Mathf.Sin(Mathf.PI * t / d) * 0.18f),
                Make("win", 0.75f, (t, d) =>
                {
                    float f = t < 0.15f ? 523f : t < 0.3f ? 659f : t < 0.45f ? 784f : 1047f;
                    return (Sine(t, f) * 0.7f + Sine(t, f * 2f) * 0.2f) * Decay(t % 0.15f + (t > 0.45f ? (t - 0.45f) * 0.3f : 0f), 6f) * 0.3f;
                }),
                Make("lose", 0.45f, (t, d) => Sine(t, Mathf.Lerp(392f, 262f, t / d)) * Decay(t, 5f) * 0.25f),
                // Metalik "tık": iki kısa yüksek ton, ikincisi açılış.
                Make("clipOpen", 0.18f, (t, d) => (Sine(t, 2350f) * 0.5f + Sine(t, 3520f) * 0.3f) * Decay(t < 0.06f ? t : t - 0.06f, 45f) * 0.22f),
                Make("star", 0.42f, (t, d) =>
                {
                    float f = t < 0.09f ? 1175f : 1568f;
                    return (Sine(t, f) * 0.6f + Sine(t, f * 2.01f) * 0.18f) * Decay(t < 0.09f ? t : t - 0.09f, 8f) * Attack(t, 0.003f) * 0.26f;
                }),
                // 2026-11-19 (kullanıcı: "hedefe giderken kazanç, kasa doluyormuş ses efektide verelim. Taşın sayısına göre ses
                // tekrarlasın"): jeton şıngırtısı — uyumsuz metal kısmi tonlar + kısa vuruş tıkı, hızlı sönüm.
                Make("coin", 0.16f, (t, d) =>
                    (Sine(t, 2489f) * 0.42f + Sine(t, 3729f) * 0.26f + Sine(t, 5588f) * 0.12f) * Decay(t, 26f) * Attack(t, 0.002f) * 0.28f
                    + Noise(t) * Decay(t, 180f) * 0.06f),
                // Kapanış "ka-ching": iki jeton vuruşu, ardından parlak çan akoru (G6-C7-E7) yavaş söner.
                Make("coinFinal", 0.6f, (t, d) =>
                {
                    float hit = (Sine(t, 2489f) * 0.4f + Sine(t, 3729f) * 0.22f) * Decay(t, 30f)
                              + (t > 0.07f ? (Sine(t, 2794f) * 0.4f + Sine(t, 4186f) * 0.2f) * Decay(t - 0.07f, 28f) : 0f);
                    float bell = t > 0.07f
                        ? (Sine(t, 1568f) * 0.32f + Sine(t, 2093f) * 0.28f + Sine(t, 2637f) * 0.22f + Sine(t, 4186f) * 0.08f) * Decay(t - 0.07f, 5.5f)
                        : 0f;
                    return (hit + bell) * Attack(t, 0.002f) * 0.26f + Noise(t) * Decay(t, 160f) * 0.05f;
                }),
                // 2026-11-22 bomba / süre bitişi: alçalan alçak ton + gürültü gümbürtüsü.
                Make("boom", 1.1f, (t, d) =>
                    (Sine(t, Mathf.Lerp(95f, 38f, t / d)) * 0.7f * Decay(t, 3.2f) + Noise(t) * Decay(t, 7f) * 0.45f + Noise(t) * Decay(t, 40f) * 0.3f)
                    * Attack(t, 0.004f) * 0.5f),
                // 2026-11-22 kalp atışı: "lüp-düp" iki alçak vuruş.
                Make("beat", 0.42f, (t, d) =>
                {
                    float a = Sine(t, 62f) * Decay(t, 16f) * Attack(t, 0.003f);
                    float b2 = t > 0.17f ? Sine(t, 55f) * Decay(t - 0.17f, 18f) * 0.7f : 0f;
                    return (a + b2) * 0.6f;
                }),
            };
            // V16 (kullanıcı 2026-11-18: docs/yeni_v1/sesler "bu sesleri kullanalım"): dokunma, taş patlaması, büyük hamle.
            // Yoksa v10 WAV / sentez.
            b._tap = KatKat.View.Res.Load<AudioClip>("Audio/V16/stone-tap");
            b._pop = KatKat.View.Res.Load<AudioClip>("Audio/V16/stone-pop");
            if (b._pop == null) b._pop = KatKat.View.Res.Load<AudioClip>("Audio/TriKat/peel-pop");
            b._chain4 = KatKat.View.Res.Load<AudioClip>("Audio/V16/combo-blast");
            if (b._chain4 == null) b._chain4 = KatKat.View.Res.Load<AudioClip>("Audio/TriKat/chain-four");
            b._reward = KatKat.View.Res.Load<AudioClip>("Audio/TriKat/level-reward");
            // Kısa efektler önceden belleğe alınır (ilk çalmada gecikme olmasın).
            foreach (var c in new[] { b._tap, b._pop, b._chain4, b._reward }) if (c != null && c.loadState == AudioDataLoadState.Unloaded) c.LoadAudioData();
            return b;
        }

        // ---- V17 (kullanıcı 2026-11-22, docs/muzik: üretilen jöle/yıldız/güçlendirici/skil sesleri) ----------------------------
        // Kaynaklar kırpılıp monoya indirildi ve tepe −1 dBFS'e getirildi (Resources/Audio/V17). Düzeyler RMS'e göre dengelendi:
        // sık çalan sesler (görev taşı, düğme) daha kısık, bomba en yüksek.
        private static readonly System.Collections.Generic.Dictionary<string, float> V17Gain = new System.Collections.Generic.Dictionary<string, float>
        {
            // 2026-11-22 ikinci tur (kullanıcı: "taş yıldırım vs sesler yüksek biraz kısalım"): hepsi ~%30 kısık.
            ["jelly-pop"] = 0.42f, ["goal-collect"] = 0.32f, ["star-gain"] = 0.7f, ["ui-button"] = 0.2f, ["booster-moves"] = 0.27f,
            ["booster-recolor"] = 0.6f, ["bomb-charge"] = 0.6f, ["bomb-blast"] = 0.75f, ["rocket-sweep"] = 0.5f,
            ["roll-lightning"] = 0.6f, ["shovel-dig"] = 0.56f,
        };
        private readonly System.Collections.Generic.Dictionary<string, AudioClip> _v17 = new System.Collections.Generic.Dictionary<string, AudioClip>();
        private float _lastUiClick = -1f;

        private AudioClip V17(string name)
        {
            if (!_v17.TryGetValue(name, out var clip))
            {
                clip = KatKat.View.Res.Load<AudioClip>("Audio/V17/" + name);
                if (clip != null && clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
                _v17[name] = clip;
            }
            return clip;
        }

        public bool HasV17(string name) => V17(name) != null;

        /// <summary>V17 sesi (yoksa false; çağıran eski sese düşer). <paramref name="semitones"/>: perde kaydırma (yarım ses).</summary>
        public bool PlayV17(string name, float semitones = 0f, float volume = 1f)
        {
            var clip = V17(name);
            if (clip == null) return false;
            if (name == "ui-button") _lastUiClick = Time.unscaledTime;
            PlayClip(clip, Mathf.Pow(2f, semitones / 12f), volume * (V17Gain.TryGetValue(name, out var g) ? g : 1f));
            return true;
        }

        // ---- V18 (kullanıcı 2026-12-06, Masaüstü/yeni sesler → docs/varliklar/sesler/v18_kaynak): blok indirme sesleri ------------
        // block-land: blok tamamen oturunca (tuğla yerine oturur); stone-break: taş kırılışı; win-jingle / lose-jingle: bölüm sonu;
        // end-pulse: oyun sona yaklaşınca sakin ritim döngüsü (oyunda müzik yok). Kaynaklar kırpıldı (baştaki/sondaki sessizlik).
        private static readonly System.Collections.Generic.Dictionary<string, float> V18Gain = new System.Collections.Generic.Dictionary<string, float>
        {
            ["block-land"] = 0.6f, ["stone-break"] = 0.9f, ["win-jingle"] = 0.75f, ["lose-jingle"] = 0.7f, ["crate-break"] = 0.7f, ["crate-armor"] = 0.6f, ["stone-swap"] = 0.7f,
        };
        private readonly System.Collections.Generic.Dictionary<string, AudioClip> _v18 = new System.Collections.Generic.Dictionary<string, AudioClip>();

        private AudioClip V18(string name)
        {
            if (!_v18.TryGetValue(name, out var clip))
            {
                clip = KatKat.View.Res.Load<AudioClip>("Audio/V18/" + name);
                if (clip != null && clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
                _v18[name] = clip;
            }
            return clip;
        }

        /// <summary>V18 sesi (yoksa false).</summary>
        public bool PlayV18(string name, float semitones = 0f, float volume = 1f)
        {
            var clip = V18(name);
            if (clip == null) return false;
            PlayClip(clip, Mathf.Pow(2f, semitones / 12f), volume * (V18Gain.TryGetValue(name, out var g) ? g : 1f));
            return true;
        }

        /// <summary>2026-12-06 (kullanıcı: "stone-pop sesi sadece buz çözülürken olsun"): true dönerken genel pop (Sfx.Peel) susar
        /// (blok indirme 3D); buz çözülmesi <see cref="PlayStonePop"/> ile çalar.</summary>
        public System.Func<bool> PeelMuted;

        /// <summary>Buz çözülme sesi: stone-pop doğrudan.</summary>
        public void PlayStonePop(float volume = 1f)
        {
            if (!Enabled || _pop == null) return;
            PlayClip(_pop, 1f, volume * (_pop.name == "stone-pop" ? PopGain : 1f));
        }

        /// <summary>Taş kırılışı: aynı anda çok taş kırılınca sesler üst üste yığılmasın (en az <see cref="BreakGap"/> sn arayla).</summary>
        public const float BreakGap = 0.07f;
        private float _lastBreak = -1f;
        public bool PlayBreak(float volume = 1f)
        {
            if (Time.unscaledTime - _lastBreak < BreakGap) return false;
            _lastBreak = Time.unscaledTime;
            return PlayV18("stone-break", UnityEngine.Random.Range(-0.6f, 0.6f), volume);
        }

        // Sona doğru ritim (end-pulse): ayrı döngü kaynağı; 0 kapalı, 1 sakin, 2 yoğun (aynı tempo, daha belirgin).
        public const float PulseCalm = 0.32f, PulseIntense = 0.55f, PulseFadeSec = 1.2f;
        private AudioSource _pulse;
        private float _pulseTarget;
        public int PulseLevel { get; private set; }
        public float PulseVolume => _pulse != null ? _pulse.volume : 0f;

        public void SetPulse(int level)
        {
            level = Mathf.Clamp(level, 0, 2);
            PulseLevel = level;
            _pulseTarget = level == 0 ? 0f : (level == 1 ? PulseCalm : PulseIntense) * MasterGain;
            if (level == 0 || !_enabled) return;
            if (_pulse == null)
            {
                var clip = V18("end-pulse");
                if (clip == null) return;
                _pulse = gameObject.AddComponent<AudioSource>();
                _pulse.playOnAwake = false;
                _pulse.loop = true;
                _pulse.spatialBlend = 0f;
                _pulse.clip = clip;
                _pulse.volume = 0f;
            }
            if (!_pulse.isPlaying) { _pulse.volume = 0f; _pulse.Play(); }
        }

        private void StepPulse(float dt)
        {
            if (_pulse == null || !_pulse.isPlaying) return;
            float target = _enabled ? _pulseTarget : 0f;
            _pulse.volume = Mathf.MoveTowards(_pulse.volume, target, PulseIntense * MasterGain * dt / PulseFadeSec);
            if (target <= 0f && _pulse.volume <= 0.0001f) _pulse.Stop();
        }

        // ---- Sıralı kanal (kullanıcı 2026-11-23: "taşların hedefe gitme sesleri üst üste biniyor. sesler tane tane seri şekilde bir ses
        // net olarak duyulacak şekilde akmalı. Üst üste bindiğinde farklı bir ses oluşuyor") ---------------------------------------
        // Varış sesleri kuyruğa girer ve en az SerialGap arayla tek tek çalar; yeni ses başlarken öncekinin kuyruğu kısa sürede
        // kısılır, böylece iki ses hiç üst üste binmez. Kuyruk dolarsa fazlası atlanır (ses akışı hamlenin çok gerisinde kalmasın);
        // kapanış sesi (görev taşı) hiç atlanmaz.

        /// <summary>İki varış sesi arası en kısa süre (sn) ve kuyrukta bekleyebilecek en çok ses.</summary>
        public const float SerialGap = 0.11f, SerialFade = 0.035f;
        public const int SerialMax = 8;

        private struct Pending { public AudioClip Clip; public float Pitch, Volume, Gap; public bool Final, Overlap; public Action Then; }
        private AudioSource[] _serial;
        private int _serialIdx;
        private readonly System.Collections.Generic.List<Pending> _queue = new System.Collections.Generic.List<Pending>();
        private float _serialNext = -1f, _fadeVol;
        private AudioSource _fading;

        /// <summary>Testler: kuyrukta bekleyen sıralı ses sayısı ve son iki sıralı sesin başlangıç zamanları arası en kısa süre.</summary>
        public int SerialPending => _queue.Count;
        public float SerialMinSpacing { get; private set; } = float.MaxValue;
        private float _serialLastStart = -1f;

        /// <summary>
        /// V17 sesini sıralı kanalda çalar (yoksa false; çağıran eski sese düşer). <paramref name="final"/> kapanış sesi kuyruk
        /// dolu olsa da atlanmaz. <paramref name="then"/> ses gerçekten başladığında (titreşim sesle aynı anda).
        /// </summary>
        /// <param name="overlap">true: ses öncekini kesmeden üstüne biner ve sonraki <paramref name="gap"/> SerialGap'ten kısa olabilir
        /// (büyük grupta dökülme başlangıcı, 2026-11-23).</param>
        public bool QueueV17(string name, float semitones = 0f, float volume = 1f, bool final = false, Action then = null, float gap = SerialGap, bool overlap = false)
        {
            var clip = V17(name);
            if (clip == null) return false;
            if (!_enabled) return true;
            var p = new Pending
            {
                Clip = clip, Pitch = Mathf.Pow(2f, semitones / 12f),
                Volume = volume * (V17Gain.TryGetValue(name, out var g) ? g : 1f), Final = final, Then = then, Gap = overlap ? Mathf.Max(0.02f, gap) : Mathf.Max(SerialGap, gap), Overlap = overlap,
            };
            float now = SerialNow;
            if (_queue.Count == 0 && now >= _serialNext) { StartSerial(p, now); return true; }
            if (!final && _queue.Count >= SerialMax) return true; // akış çok geride: bu varış sesi atlanır
            _queue.Add(p);
            return true;
        }

        /// <summary>Sıralı kanalı susturur ve kuyruğu boşaltır (bölüm değişimi, ses kapatma).</summary>
        public void ClearSerial()
        {
            _queue.Clear();
            _serialNext = -1f;
            if (_serial != null) foreach (var s in _serial) s.Stop();
            _fading = null;
        }

        /// <summary>Testler: sıralı kanalı <paramref name="sec"/> saniye ilerletir (gerçek zamanı beklemeden).</summary>
        public void AdvanceSerial(float sec)
        {
            _testClock += sec;
            PumpSerial(SerialNow);
        }
        private float _testClock;
        private float SerialNow => Time.unscaledTime + _testClock;

        private void Update()
        {
            PumpSerial(SerialNow);
            StepPulse(Time.unscaledDeltaTime);
            if (_fading != null)
            {
                _fading.volume = Mathf.Max(0f, _fading.volume - _fadeVol * Time.unscaledDeltaTime / SerialFade);
                if (_fading.volume <= 0f) { _fading.Stop(); _fading = null; }
            }
        }

        private void PumpSerial(float now)
        {
            if (_queue.Count == 0 || now < _serialNext) return;
            var p = _queue[0];
            _queue.RemoveAt(0);
            StartSerial(p, now);
        }

        private void StartSerial(Pending p, float now)
        {
            if (!_enabled || p.Clip == null || _serial == null) return;
            if (p.Overlap)
            {
                // Dökülme başı: kesmeden, ortak kaynaklardan; sıradaki ses kısa aralıkla gelebilir.
                PlayClip(p.Clip, p.Pitch, p.Volume);
                _serialNext = now + p.Gap;
                _serialLastStart = -1f; // üst üste binen sesler aralık ölçümüne girmez
                p.Then?.Invoke();
                return;
            }
            // Önceki ses kısa sürede kısılır (kesik "tık" olmadan); yeni ses diğer kaynakta başlar.
            var prev = _serial[_serialIdx];
            if (prev.isPlaying) { if (_fading != null && _fading != prev) _fading.Stop(); _fading = prev; _fadeVol = prev.volume; }
            _serialIdx = (_serialIdx + 1) % _serial.Length;
            var src = _serial[_serialIdx];
            float vol = p.Volume;
            if (Time.unscaledTime < _duckUntil) vol *= DuckGain;
            if (CaptureTap != null) { EnsureSamples(p.Clip); CaptureTap(p.Clip, p.Pitch, Mathf.Clamp01(vol)); }
            if (_fading == src) _fading = null;
            src.Stop();
            src.clip = p.Clip;
            src.pitch = p.Pitch;
            src.volume = MasterGain * Mathf.Clamp01(vol);
            src.Play();
            if (_serialLastStart >= 0f) SerialMinSpacing = Mathf.Min(SerialMinSpacing, now - _serialLastStart);
            _serialLastStart = now;
            _serialNext = now + (p.Gap > 0f ? p.Gap : SerialGap);
            LastClip = p.Clip.name;
            PlayCount++;
            OnPlayed?.Invoke(p.Clip.name);
            p.Then?.Invoke();
        }

        /// <summary>Testler: en kısa aralık ölçümünü sıfırlar.</summary>
        public void ResetSerialStats() { SerialMinSpacing = float.MaxValue; _serialLastStart = -1f; }

        /// <summary>Düğme sesi az önce çaldı mı (aynı dokunuşta ikinci "tık" çalmasın).</summary>
        private bool UiJustClicked => Time.unscaledTime - _lastUiClick < 0.1f;

        /// <summary>vr1 P1 prototip sesleri (Resources/Audio/Vr1; sentez prototipi, cihazda dinlenip miks onayı bekliyor).</summary>
        private readonly System.Collections.Generic.Dictionary<string, AudioClip> _vr1 = new System.Collections.Generic.Dictionary<string, AudioClip>();
        /// <summary>SFX kazancı taslağı (04_ANIMASYON_GORSEL_SES): 0,65; mevcut miksle dinlenerek ayarlanacak.</summary>
        public const float Vr1Gain = 0.65f;

        private float _duckUntil = -1f;
        private AudioClip _duckSkip;
        /// <summary>−4 dB ≈ 0,63 kat.</summary>
        public const float DuckGain = 0.63f;
        /// <summary>Testler: kısma etkin mi.</summary>
        public bool Ducking => Time.unscaledTime < _duckUntil;

        /// <summary>
        /// 2026-12-08 (kullanıcı: "bomba patlarken sesi çıkmıyor veya az çıkıyor. Yüksek çıksın"): V17 sesi tam düzeyde iki kaynaktan
        /// birden (+6 dB), altında bir oktav pes gümbürtü; <paramref name="duckSec"/> boyunca diğer efektler (taş kırılışları) kısılır.
        /// </summary>
        public bool PlayV17Loud(string name, float duckSec)
        {
            var clip = V17(name);
            if (clip == null || !_enabled) return false;
            _duckUntil = Mathf.Max(_duckUntil, Time.unscaledTime + duckSec);
            // Ayrı kaynak: ortak kaynaklarda sonraki seslerin perdesi patlamayı bükmesin.
            if (_loud == null)
            {
                _loud = gameObject.AddComponent<AudioSource>();
                _loud.playOnAwake = false;
                _loud.spatialBlend = 0f;
                _loud.volume = 1f; // ortak kaynaklar MasterGain (0,6); bomba tam düzey
                _loud.pitch = 1f;
            }
            _loud.PlayOneShot(clip, 1f);
            _loud.PlayOneShot(clip, 1f);
            LastClip = clip.name;
            PlayCount++;
            OnPlayed?.Invoke(clip.name);
            return true;
        }
        private AudioSource _loud;

        public void PlayVr1(string name)
        {
            if (!_enabled || string.IsNullOrEmpty(name)) return;
            if (name == "ui-stone-tap" && UiJustClicked) return; // V17 düğme sesi çaldı
            if (!_vr1.TryGetValue(name, out var clip))
            {
                clip = KatKat.View.Res.Load<AudioClip>("Audio/Vr1/" + name);
                if (clip != null && clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
                _vr1[name] = clip;
            }
            if (clip == null) return;
            // Kritik açılışta diğer efektler 4 dB kısılır (04 "Yeni sesler"); müzik ayrı kaynakta, değişmez.
            if (name == "ice-shatter" || name == "collection-reveal") _duckUntil = Time.unscaledTime + clip.length;
            _duckSkip = clip;
            PlayClip(clip, 1f, Vr1Gain);
            _duckSkip = null;
        }

        /// <summary>v10: normal bölüm zafer/ödül kartı ilk gösterilirken bir kez (WAV yoksa eski zafer sesi).</summary>
        public void PlayReward()
        {
            if (_reward != null) PlayClip(_reward, 1f, 1f);
            else Play(Sfx.Win);
        }

        private void PlayClip(AudioClip clip, float pitch, float volume)
        {
            if (!_enabled || clip == null) return;
            if (clip != _duckSkip && Time.unscaledTime < _duckUntil) volume *= DuckGain; // açılış sırasında diğer efektler −4 dB
            if (CaptureTap != null) { EnsureSamples(clip); CaptureTap(clip, pitch, Mathf.Clamp01(volume)); }
            var src = _sources[_next];
            _next = (_next + 1) % _sources.Length;
            src.pitch = pitch;
            src.PlayOneShot(clip, Mathf.Clamp01(volume));
            LastClip = clip.name;
            PlayCount++;
            OnPlayed?.Invoke(clip.name);
        }

        /// <summary>
        /// Kayıt aracı (tanıtım videosu) örnekleri mono 44,1 kHz bekler: stereo WAV kanalların ortalamasıyla teke indirilir,
        /// düzey değişmez (normalize edilmez).
        /// </summary>
        private static void EnsureSamples(AudioClip clip)
        {
            if (Samples.ContainsKey(clip)) return;
            if (clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
            int ch = Mathf.Max(1, clip.channels);
            var raw = new float[clip.samples * ch];
            if (!clip.GetData(raw, 0)) return;
            var mono = new float[clip.samples];
            for (int i = 0; i < mono.Length; i++)
            {
                float s = 0f;
                for (int c = 0; c < ch; c++) s += raw[i * ch + c];
                mono[i] = s / ch;
            }
            Samples[clip] = mono;
        }

        /// <param name="pitchStep">Zincir adımı: perde 1 + 0.07·adım, en çok 1.35.</param>
        public void Play(Sfx sfx, int pitchStep = 0, float volume = 1f)
        {
            if (!Enabled) return;
            if (sfx == Sfx.Peel && PeelMuted != null && PeelMuted()) return;
            // v10 WAV'lar: soyulma pop'u ve dört vuruşlu zincir (perde yükseltmesi uygulanmaz).
            if (sfx == Sfx.Tap && UiJustClicked) return; // V17 düğme sesi aynı dokunuşta çaldı
            if (sfx == Sfx.Tap && PlayV17("ui-button", 0f, volume)) return; // 2026-11-22: genel "tık" artık V17 düğme sesi
            if (sfx == Sfx.Tap && _tap != null) { PlayClip(_tap, 1f, volume * TapGain); return; }
            if (sfx == Sfx.Peel && PlayV17("jelly-pop", 0f, volume)) return;
            if (sfx == Sfx.Star && PlayV17("star-gain", 0f, volume)) return;
            if (sfx == Sfx.Peel && _pop != null) { PlayClip(_pop, 1f, volume * (_pop.name == "stone-pop" ? PopGain : 1f)); return; }
            if (sfx == Sfx.Chain && _chain4 != null) { PlayClip(_chain4, 1f, volume * (_chain4.name == "combo-blast" ? BlastGain : 1f)); return; }
            float pitch = Mathf.Min(1.35f, 1f + 0.07f * pitchStep);
            CaptureTap?.Invoke(_clips[(int)sfx], pitch, Mathf.Clamp01(volume));
            var src = _sources[_next];
            _next = (_next + 1) % _sources.Length;
            src.pitch = pitch;
            src.PlayOneShot(_clips[(int)sfx], Mathf.Clamp01(volume));
            LastClip = _clips[(int)sfx].name;
            PlayCount++;
            OnPlayed?.Invoke(LastClip);
        }

        /// <summary>Tanıtım videosu kaydı: çalınan her efekt (ses, perde, düzey) zamanıyla birlikte miksajlanır. Oyunda null.</summary>
        public static Action<AudioClip, float, float> CaptureTap;

        /// <summary>Sentezlenen örnekler (44,1 kHz mono); kayıt aracı ses aygıtı olmadan miksajlar.</summary>
        public static readonly System.Collections.Generic.Dictionary<AudioClip, float[]> Samples = new System.Collections.Generic.Dictionary<AudioClip, float[]>();
        public const int SampleRate = Rate;

        private static AudioClip Make(string name, float seconds, Func<float, float, float> f)
        {
            int n = Mathf.CeilToInt(seconds * Rate);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                // Kenar tıklamasını önlemek için kısa çıkış.
                float tail = Mathf.Clamp01((seconds - t) / 0.01f);
                data[i] = Mathf.Clamp(f(t, seconds) * tail, -1f, 1f);
            }
            var clip = AudioClip.Create("katkat_" + name, n, 1, Rate, false);
            if (CaptureTap != null) Samples[clip] = data; // yalnız kayıt sırasında tutulur
            clip.SetData(data, 0);
            return clip;
        }

        // Yumuşak "sticker" sesi: alçak geçiren gürültü + hafif aşağı kayan ton.
        private static float _lp;
        private static float PeelVoice(float t, float d)
        {
            if (t == 0f) _lp = 0f;
            _lp += (Noise(t) - _lp) * 0.18f;
            float env = Attack(t, 0.01f) * Mathf.Exp(-t * 11f);
            return (_lp * 0.9f + Sine(t, Mathf.Lerp(420f, 300f, t / d)) * 0.15f) * env * 0.5f;
        }

        private static float Sine(float t, float f) => Mathf.Sin(2f * Mathf.PI * f * t);
        private static float Decay(float t, float k) => Mathf.Exp(-t * k);
        private static float Attack(float t, float a) => Mathf.Clamp01(t / a);
        private static float Gate(float t, float a0, float a1, float b0, float b1) => (t >= a0 && t < a1) || (t >= b0 && t < b1) ? 1f : 0f;

        // Belirlenimli gürültü (zaman tohumlu hash).
        private static float Noise(float t)
        {
            uint x = (uint)(t * Rate) * 747796405u + 2891336453u;
            x = ((x >> (int)((x >> 28) + 4u)) ^ x) * 277803737u;
            x = (x >> 22) ^ x;
            return x / (float)uint.MaxValue * 2f - 1f;
        }
    }
}
