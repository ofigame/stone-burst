using System;
using UnityEngine;

namespace KatKat.View
{
    /// <summary>
    /// 2026-12-05 blok indirme buzu (kullanıcı: "büyük grup patlamasından ... buza uçan bir skil olacak ve buzu kıracak. Rasgele
    /// uçacak"): patlayan grubun ortasından buzlu hedefe yay çizerek uçan parlak buz kıran küre; varınca geri çağırır ve yok olur.
    /// </summary>
    public sealed class IceSkillFly : MonoBehaviour
    {
        private Vector3 _from, _to;
        private float _t, _dur, _size;
        private Action _done;
        private SpriteRenderer _core, _glow;
        private readonly SpriteRenderer[] _ghost = new SpriteRenderer[5];
        private readonly Vector3[] _hist = new Vector3[16];
        private int _histN;

        public static void Launch(Vector3 from, Vector3 to, float size, float delay, Action done)
        {
            var go = new GameObject("IceSkill");
            var f = go.AddComponent<IceSkillFly>();
            f._from = from; f._to = to; f._size = size; f._done = done;
            f._dur = Mathf.Clamp(Vector3.Distance(from, to) / (size * 9f), 0.38f, 0.7f);
            f._t = -delay;
            go.transform.position = from;
            f._glow = Sprite(go, FxKit.Glow, new Color(0.55f, 0.88f, 1f, 0.85f), 60, size * 2.6f);
            f._core = Sprite(go, FxKit.Dot, new Color(0.92f, 0.99f, 1f, 1f), 61, size * 0.9f);
            // İz: arkadan gelen, küçülüp sönen hayalet küreler.
            for (int i = 0; i < f._ghost.Length; i++)
            {
                f._ghost[i] = Sprite(new GameObject("g"), FxKit.Dot, new Color(0.6f, 0.9f, 1f, 0.55f * (1f - i / (float)f._ghost.Length)), 59, size * 0.8f * (1f - i * 0.15f));
                f._ghost[i].transform.parent.SetParent(go.transform, false);
            }
            go.SetActive(true);
            f.Show(false);
        }

        private static SpriteRenderer Sprite(GameObject parent, Sprite sp, Color c, int order, float size)
        {
            var go = new GameObject("s");
            go.transform.SetParent(parent.transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.color = c;
            sr.sortingOrder = order;
            float w = sp != null ? sp.bounds.size.x : 1f;
            go.transform.localScale = Vector3.one * (size / Mathf.Max(1e-4f, w));
            return sr;
        }

        private void Show(bool on)
        {
            _core.enabled = on;
            _glow.enabled = on;
            foreach (var g in _ghost) g.enabled = on;
        }

        private void Update()
        {
            _t += Time.deltaTime;
            if (_t < 0f) return;
            if (!_core.enabled) Show(true);
            float u = Mathf.Clamp01(_t / _dur);
            float e = u * u * (3f - 2f * u);
            // Yana doğru yay (yüksekliği mesafeyle).
            var d = _to - _from;
            var side = new Vector3(-d.y, d.x, 0f).normalized * d.magnitude * 0.22f;
            transform.position = Vector3.Lerp(_from, _to, e) + side * Mathf.Sin(u * Mathf.PI);
            float pulse = 1f + 0.15f * Mathf.Sin(_t * 30f);
            for (int i = _hist.Length - 1; i > 0; i--) _hist[i] = _hist[i - 1];
            _hist[0] = transform.position;
            _histN = Mathf.Min(_hist.Length, _histN + 1);
            for (int i = 0; i < _ghost.Length; i++)
            {
                int h = Mathf.Min(_histN - 1, (i + 1) * 2);
                _ghost[i].transform.position = _hist[Mathf.Max(0, h)];
            }
            _core.transform.localRotation = Quaternion.Euler(0f, 0f, _t * 540f);
            _glow.color = new Color(0.55f, 0.88f, 1f, 0.85f * pulse);
            if (u < 1f) return;
            var cb = _done;
            _done = null;
            cb?.Invoke();
            Destroy(gameObject);
        }
    }
}
