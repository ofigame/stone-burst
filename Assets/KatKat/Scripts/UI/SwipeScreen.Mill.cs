using System.Collections.Generic;
using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Modüler Level Art W03 "Su değirmeni" (2026-12-12; ChatGPT StoneBurst_Modular_09_W03). Tema watermill:
    /// ahşap oluk kanal (W02 maskeli kanal kancalarını paylaşır), ortadaki çark hücrelerinin üstünde tek büyük su çarkı
    /// (gövde + mil + dönen rotor; su varken 360°/1,2 sn döner, altında sıçrama 4 kare), boşluktaki dişliler yerine
    /// ok düzeneği (gövde + her dönüşte 90° dönen ok), yatay vana (gövde + el çarkı, açılınca açık), dikey su kapısı
    /// (kapalı, açılışta 4 kare × 100 ms) ve havuz. Motorun mevcut çark/kapı görselleri saydam bırakılır, sayaç rozeti kalır.
    /// Görseller SwipeDraft/modular/W03 altında (yalnız geliştirme/test, TASLAK).
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private const string MlDir = "SwipeDraft/modular/W03/";

        private bool ModularMill => E != null && E.Level.Theme == "watermill" && SwipeArt.TemporaryAllowed;

        private RectTransform _mlRotor;
        private Image _mlSplash, _mlGate;
        private readonly List<SwPos> _mlWheelCells = new List<SwPos>();
        private readonly List<(Image body, Image wheel, SwPos pos)> _mlValves = new List<(Image, Image, SwPos)>();
        private float _mlT, _mlGateT = -1f;

        private void MlReset()
        {
            _mlRotor = null; _mlSplash = null; _mlGate = null; _mlGateT = -1f;
            _mlWheelCells.Clear(); _mlValves.Clear();
        }

        private Image MlImg(Transform parent, string name, string sprite, float cx, float cy, float w, float h)
        {
            var img = UiFactory.Image(name, parent, WiSprite(sprite), Color.white);
            img.raycastTarget = false; img.preserveAspect = true;
            Place(img.rectTransform, cx, cy, w, h);
            return img;
        }

        /// <summary>Ok düzeneği (boşluk dişlisi yerine): gövde, üstünde her dönüşte 90° dönen ok; kalan dönüş rozeti.</summary>
        private void MlLever(RectTransform rt, SwCell cell, int maxG)
        {
            float s = _stoneSize, cx = s * 0.5f + 0.5f * _tk, cy = s * 0.5f;
            MlImg(rt, "LeverBody", "lever/body", cx, cy - s * 0.05f, s * 1.35f, s * 1.35f);
            var arrow = MlImg(rt, "LeverArrow", "lever/arrow", cx, cy + s * 0.12f, s * 0.92f, s * 0.92f);
            arrow.rectTransform.localRotation = Quaternion.Euler(0, 0, -90f * (maxG - cell.Hp));
            var gh = UiFactory.Text("Hp", rt, cell.Hp.ToString(), Mathf.RoundToInt(s * 0.24f), Color.white, TextAnchor.MiddleCenter);
            Place(gh.rectTransform, cx + s * 0.34f, cy - s * 0.34f, s * 0.36f, s * 0.3f);
            if (cell.Key > 1) NumberBadge(rt, cell.Key);
        }

        /// <summary>Kanal parçası vana hücresindeyse yatay vana gövdesi + el çarkı (kanalın üstünde).</summary>
        private void MlValveOn(Image liq)
        {
            var p = liq.rectTransform.anchoredPosition;
            for (int r = 0; r < E.Rows; r++)
                for (int c = 0; c < E.Cols; c++)
                {
                    if (E.Cells[r, c].Obstacle != SwObstacle.Valve) continue;
                    var q = Local(r, c) + new Vector2(0.5f * _tk, 0f);
                    if ((q - p).sqrMagnitude > 4f) continue;
                    float s = Layout.Cell;
                    var body = MlImg(liq.rectTransform.parent, "Valve", "valve/closed", p.x, p.y, s * 1.1f, s * 1.1f);
                    var wheel = MlImg(liq.rectTransform.parent, "ValveWheel", "valve/handwheel", p.x, p.y + s * 0.28f, s * 0.62f, s * 0.62f);
                    _mlValves.Add((body, wheel, new SwPos(r, c)));
                }
        }

        private void MlPool(Transform parent, Vector2 p, float cell)
            => MlImg(parent, "Pool", "pool/basin", p.x, p.y - cell * 0.15f, cell * 2.2f, cell * 1.1f);

        /// <summary>Su çarkı ve kapı: motorun çark/kapı görselleri saydam, yerine paket parçaları.</summary>
        private void MlBuild(float cell)
        {
            foreach (var (img, _, _, _) in _meters) if (img) img.color = new Color(1f, 1f, 1f, 0f);
            foreach (var (img, _) in _gates) if (img) img.color = new Color(1f, 1f, 1f, 0f);
            float P = cell + SwipeLayout.CellGap;
            Vector2 Center(System.Func<int, int, bool> at, List<SwPos> keep)
            {
                Vector2 a = Vector2.zero; int n = 0;
                for (int r = 0; r < E.Rows; r++)
                    for (int c = 0; c < E.Cols; c++)
                        if (at(r, c)) { a += Local(r, c) + new Vector2(0.5f * _tk, 0f); n++; keep?.Add(new SwPos(r, c)); }
                return n > 0 ? a / n : new Vector2(float.NaN, 0f);
            }
            var wc = Center((r, c) => E.WheelAt(r, c), _mlWheelCells);
            if (!float.IsNaN(wc.x))
            {
                MlImg(_env, "MillShaft", "wheel/shaft", wc.x, wc.y, P * 1.9f, P * 0.84f);
                var rotor = MlImg(_env, "MillRotor", "wheel/rotor", wc.x, wc.y, P * 3.1f, P * 3.1f);
                _mlRotor = rotor.rectTransform;
                MlImg(_env, "MillBody", "wheel/body", wc.x, wc.y, P * 4.0f, P * 4.0f);
                _mlSplash = MlImg(_env, "MillSplash", "wheel/splash_0", wc.x, wc.y - P * 1.55f, P * 1.6f, P * 1.6f);
            }
            var gc = Center((r, c) => E.GateAt(r, c), null);
            if (!float.IsNaN(gc.x)) _mlGate = MlImg(_env, "MillGate", "gate/closed", gc.x, gc.y, P * 1.05f, P * 2.1f);
            MlRefresh();
        }

        private bool MlWet()
        {
            foreach (var q in _mlWheelCells) if (E.AmountAt(q.R, q.C) > 0 || OnFlowPath(q.R, q.C)) return true;
            return false;
        }

        private void MlRefresh()
        {
            if (!ModularMill) return;
            foreach (var (body, wheel, pos) in _mlValves)
            {
                bool open = E.Cells[pos.R, pos.C].Obstacle != SwObstacle.Valve;
                if (body) body.sprite = WiSprite(open ? "valve/open" : "valve/closed");
                if (wheel) wheel.gameObject.SetActive(!open);
            }
            if (_mlGate && E.GatesOpen && _mlGateT < 0f) _mlGateT = 0f;
        }

        private void MlTick(float dt)
        {
            if (!ModularMill) return;
            _mlT += dt;
            bool wet = MlWet();
            if (_mlRotor && wet) _mlRotor.localRotation = Quaternion.Euler(0, 0, -_mlT * 300f);
            if (_mlSplash)
            {
                _mlSplash.color = new Color(1f, 1f, 1f, wet ? 1f : 0f);
                _mlSplash.sprite = WiSprite("wheel/splash_" + (Mathf.FloorToInt(_mlT / 0.08f) % 4));
            }
            if (_mlGate && _mlGateT >= 0f && _mlGateT < 0.4f)
            {
                _mlGateT += dt;
                _mlGate.sprite = WiSprite("gate/open_" + Mathf.Min(3, Mathf.FloorToInt(_mlGateT / 0.1f)));
            }
        }
    }
}
