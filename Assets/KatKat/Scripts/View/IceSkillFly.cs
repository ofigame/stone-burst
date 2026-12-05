using System;
using UnityEngine;

namespace KatKat.View
{
    /// <summary>
    /// 2026-12-05 blok indirme buzu (kullanıcı: "büyük grup patlamasından ... buza uçan bir skil olacak ve buzu kıracak. Rasgele
    /// uçacak"; "Grup patlamalarında buzu çözmeye giden şey görünsün süzülerek gitsin. Onun modellerini daha sonra oluşturur veririm
    /// şimdilik sen geçici birşey oluştur"): patlayan grubun ortasından yükselen, tepede yavaşlayıp sallanarak hedef buza süzülen,
    /// dönen parlak buz kristali; arkasında sönen parıltı taneleri bırakır, konunca kar tozu saçar ve geri çağırır.
    /// <para>Model gelince: Resources/Ice/IceSkill önyapısı varsa kristal çizimi yerine o kullanılır.</para>
    /// </summary>
    public sealed class IceSkillFly : MonoBehaviour
    {
        private Vector3 _from, _to, _apex;
        private float _t, _dur, _size, _trailT, _phase;
        private Action _done;
        private Transform _visual;
        private SpriteRenderer _core, _glow;

        public static void Launch(Vector3 from, Vector3 to, float size, float delay, Action done)
        {
            var go = new GameObject("IceSkill");
            var f = go.AddComponent<IceSkillFly>();
            f._from = from; f._to = to; f._size = size; f._done = done;
            float dist = Vector3.Distance(from, to);
            f._dur = Mathf.Clamp(0.75f + dist / (size * 14f), 0.95f, 1.45f);
            f._t = -delay;
            f._phase = UnityEngine.Random.value * 6.28f;
            // Tepe: iki noktanın üstünde, yana hafif kayık (süzülme yayı).
            float side = (UnityEngine.Random.value - 0.5f) * size * 2f;
            f._apex = new Vector3(Mathf.Lerp(from.x, to.x, 0.45f) + side, Mathf.Max(from.y, to.y) + size * 2.6f + dist * 0.18f, from.z);
            go.transform.position = from;
            f._visual = new GameObject("v").transform;
            f._visual.SetParent(go.transform, false);
            f._glow = SnowFx.Sprite(go.transform, FxKit.Glow, new Color(0.55f, 0.88f, 1f, 0.75f), 60, size * 2.8f);
            if (SnowFx.Model("IceSkill", f._visual, size * 1.4f) == null)
                f._core = SnowFx.Sprite(f._visual, SnowFx.Flake, new Color(0.9f, 0.98f, 1f, 1f), 61, size * 1.5f);
            go.transform.localScale = Vector3.zero;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _t += dt;
            if (_t < 0f) return;
            float u = Mathf.Clamp01(_t / _dur);
            // Çıkış: kısa sürede belirir; yükselme (%35) hızlı, sonra tepeden hedefe yavaşça süzülür.
            transform.localScale = Vector3.one * Mathf.Min(1f, _t / 0.15f);
            Vector3 p;
            const float up = 0.35f;
            if (u < up)
            {
                float e = 1f - (1f - u / up) * (1f - u / up);
                p = Vector3.Lerp(_from, _apex, e);
            }
            else
            {
                float w = (u - up) / (1f - up);
                float e = w * w * (3f - 2f * w);
                p = Vector3.Lerp(_apex, _to, e);
                p.x += Mathf.Sin(_phase + w * 8f) * _size * 0.5f * (1f - w);
            }
            transform.position = p;
            _visual.localRotation = Quaternion.Euler(0f, 0f, _t * 160f);
            float pulse = 1f + 0.12f * Mathf.Sin(_t * 18f);
            _glow.color = new Color(0.55f, 0.88f, 1f, 0.75f * pulse);
            // İz: belirli aralıkla, yerinde sönen küçük kar parıltıları.
            _trailT += dt;
            if (_trailT > 0.045f)
            {
                _trailT = 0f;
                var go = new GameObject("trail");
                go.transform.position = p + new Vector3((UnityEngine.Random.value - 0.5f) * _size * 0.4f, (UnityEngine.Random.value - 0.5f) * _size * 0.4f, 0f);
                go.AddComponent<SkillSparkle>().Init(_size * (0.35f + 0.3f * UnityEngine.Random.value));
            }
            if (u < 1f) return;
            SnowFx.Puff(_to, _size * 2f, 12);
            var cb = _done;
            _done = null;
            cb?.Invoke();
            Destroy(gameObject);
        }
    }

    /// <summary>Kristal izinin tek parıltısı: hafifçe aşağı süzülür, küçülüp söner.</summary>
    internal sealed class SkillSparkle : MonoBehaviour
    {
        private SpriteRenderer _sr;
        private float _t, _size;

        public void Init(float size)
        {
            _size = size;
            _sr = SnowFx.Sprite(transform, SnowFx.Flake, new Color(0.85f, 0.96f, 1f, 0.9f), 59, size);
        }

        private void Update()
        {
            _t += Time.deltaTime;
            float k = 1f - Mathf.Clamp01(_t / 0.45f);
            transform.position += Vector3.down * (_size * 0.8f * Time.deltaTime);
            transform.localScale = Vector3.one * k;
            _sr.color = new Color(0.85f, 0.96f, 1f, 0.9f * k);
            if (k <= 0f) Destroy(gameObject);
        }
    }
}
