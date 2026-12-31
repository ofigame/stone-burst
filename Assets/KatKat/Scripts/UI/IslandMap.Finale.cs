using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Şehrin son yapısından sonra bir kez oynayan gösteri (ChatGPT P08 Final/final.json): balina su püskürtür, su ışıkları limandan körfeze
    /// yürür, dört semt birlikte görünür, gökkuşağında bütün sakinler selam verir. Dokununca atlanır.
    /// </summary>
    public sealed partial class IslandMap
    {
        [Serializable] private sealed class ShowCam { public float time, x, y, fitW, fitH; }
        [Serializable] private sealed class ShowFx
        {
            public string art;
            public float x, y, w, h, pivotX, pivotY, start, end, fadeIn, fadeOut, scaleFrom, scaleAtPeak, scaleTo;
            public int layer;
        }
        [Serializable] private sealed class ShowActor { public string species; public float time, x, y, holdUntil, stagger; }
        [Serializable] private sealed class ShowCalm { public float duration, frameTime; }
        [Serializable] private sealed class ShowData { public string trigger; public float returnEnd; public ShowCam[] camera; public ShowFx[] effects; public ShowActor[] actors; public ShowCalm reducedMotion; }

        private const string FinalDir = "Sehir/Final/";
        private float _show = -1f, _showFromZoom;
        private Vector2 _showFrom;
        private ShowData _final;
        private readonly List<RawImage> _finalFx = new List<RawImage>();
        private RectTransform _finalUnder, _finalOver;
        private int _greeted;
        private bool _finalCue;

        public bool Showing => _show >= 0f;

        /// <summary>Son kurulum bittiyse gösteriyi başlatır.</summary>
        private bool Finale(int project)
        {
            var json = Resources.Load<TextAsset>(MapArt.Dir + FinalDir + "final");
            if (!json || !Done) return false;
            _final ??= JsonUtility.FromJson<ShowData>(json.text);
            if (P[project].id != _final.trigger) return false;
            if (!_finalUnder)
            {
                _finalUnder = Node(_world, "FinalUnder"); _finalUnder.SetSiblingIndex(_cityLife.GetSiblingIndex());
                _finalOver = Node(_world, "FinalOver"); _finalOver.SetSiblingIndex(_cityLife.GetSiblingIndex() + 1);
                var order = new List<ShowFx>(_final.effects);
                order.Sort((a, b) => a.layer.CompareTo(b.layer));
                _final.effects = order.ToArray();
                foreach (var e in _final.effects)
                {
                    var i = Img(e.layer < 2 ? _finalUnder : _finalOver, "Sehir/" + e.art, e.x, e.y, e.w, e.h);
                    i.rectTransform.pivot = new Vector2(e.pivotX, 1f - e.pivotY);
                    i.gameObject.SetActive(false);
                    _finalFx.Add(i);
                }
            }
            _show = 0f; _greeted = 0; _finalCue = false; _showFromZoom = _zoom; _showFrom = _pan;
            Cue?.Invoke("magic");
            return true;
        }

        private void FinaleTick(float dt)
        {
            _show += dt;
            float t = Reduced ? _final.reducedMotion.frameTime : _show, end = Reduced ? _final.reducedMotion.duration : _final.returnEnd;
            if (_show >= end) { FinaleEnd(); return; }
            var c = _final.camera;
            int k = 0;
            while (k < c.Length - 2 && t >= c[k + 1].time) k++;
            float u = E((t - c[k].time) / Mathf.Max(0.01f, c[k + 1].time - c[k].time));
            float Fit(ShowCam r) => Mathf.Min(FreeW / r.fitW, FreeH / r.fitH);
            float z = Mathf.Lerp(Fit(c[k]), Fit(c[k + 1]), u);
            var pan = PanTo(Vector2.Lerp(new Vector2(c[k].x, c[k].y), new Vector2(c[k + 1].x, c[k + 1].y), u), z);
            float g = Reduced ? 1f : E(_show / 0.45f); // kurulum kadrajından yumuşak girer
            _zoom = Mathf.Lerp(_showFromZoom, z, g); _pan = Vector2.Lerp(_showFrom, pan, g);
            Apply();
            for (int i = 0; i < _finalFx.Count; i++)
            {
                var e = _final.effects[i]; var img = _finalFx[i];
                bool on = t >= e.start && t < e.end;
                if (img.gameObject.activeSelf != on) img.gameObject.SetActive(on);
                if (!on) continue;
                float a = E((t - e.start) / e.fadeIn), s = t < e.start + e.fadeIn ? Mathf.Lerp(e.scaleFrom, e.scaleAtPeak, a) : Mathf.Lerp(e.scaleAtPeak, e.scaleTo, E((t - e.start - e.fadeIn) / (e.end - e.start - e.fadeIn)));
                img.color = new Color(1f, 1f, 1f, Mathf.Min(a, E((e.end - t) / e.fadeOut)));
                img.rectTransform.localScale = Vector3.one * s;
            }
            foreach (var a in _final.actors)
            {
                if (a.species != "allUnlocked")
                {
                    foreach (var r in _residents)
                        if (r.Kind == a.species) { r.Pin = t < a.holdUntil ? new Vector2(a.x, a.y) : (Vector2?)null; if (_greeted == 0 && t >= a.time) { r.Cheer(true); _greeted = 1; } }
                    continue;
                }
                while (_greeted > 0 && _greeted <= _residents.Count && t >= a.time + a.stagger * (_greeted - 1)) _residents[_greeted++ - 1].Cheer(true);
                if (!_finalCue && t >= a.time) { _finalCue = true; Cue?.Invoke("magic"); }
            }
        }

        private void FinaleEnd()
        {
            _show = -1f;
            foreach (var i in _finalFx) i.gameObject.SetActive(false);
            foreach (var r in _residents) r.Pin = null;
            if (Reduced) Focus(); else StartReturn();
            Settled?.Invoke();
        }
    }
}
