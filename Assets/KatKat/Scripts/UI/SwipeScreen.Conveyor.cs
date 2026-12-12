using System.Collections.Generic;
using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Modüler Level Art B01 "Konveyör halkası" (2026-12-12; ChatGPT StoneBurst_Modular_04_B01). Tema factory:
    /// düz bant 4 kare (kanonik aşağı akış), köşe (kanonik batıdan gir, güneye çık), köşe hücrelerinde kasnak (adım başına
    /// +90°), tahtanın altında motor gövdesi + kayış + dönen dişli (adım başına +180°), yön okları taşların üstünde.
    /// Köşe, hücreye giren bant yönü ile çıkan yön farklıysa seçilir. Görseller SwipeDraft/modular/B01 (yalnız dev/test).
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private const string BtDir = "SwipeDraft/modular/B01/";
        private const float BtMotorDy = 1.05f, BtMotorW = 1.9f, BtMotorH = 1.14f; // motor: tahtanın alt kenarının altında

        private bool ModularBelt => E != null && E.Level.Theme == "factory" && E.HasConveyor && SwipeArt.TemporaryAllowed;
        private float BtExtraBottom => BtMotorDy + BtMotorH * 0.5f - 0.5f + 0.05f;

        private static readonly Dictionary<string, Sprite> BtSprites = new Dictionary<string, Sprite>();
        private readonly List<Image> _btTreads = new List<Image>();
        private readonly List<RectTransform> _btPulleys = new List<RectTransform>();
        private RectTransform _btGear, _btMotor;
        private float _btIdle, _btPulse, _btLastPhase = float.NaN;

        private static Sprite BtSprite(string path)
        {
            if (BtSprites.TryGetValue(path, out var s) && s != null) return s;
            s = Resources.Load<Sprite>(BtDir + path);
            if (s != null) SwipeArt.MarkDraft();
            return BtSprites[path] = s;
        }

        private static Vector2Int BtDirOf(char ch) => ch switch
        {
            'v' => new Vector2Int(1, 0), '^' => new Vector2Int(-1, 0), '>' => new Vector2Int(0, 1), _ => new Vector2Int(0, -1),
        };

        /// <summary>Yön karakterinin saat yönü dönüşü (aşağı = 0): v 0, &lt; 90, ^ 180, &gt; 270.</summary>
        private static int BtCw(char ch) => ch == 'v' ? 0 : ch == '<' ? 90 : ch == '^' ? 180 : 270;

        /// <summary>Bu hücreye bant taşıyan komşunun yönü (yoksa '.').</summary>
        private char BtIncoming(int r, int c)
        {
            foreach (var (dr, dc) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
            {
                int nr = r + dr, nc = c + dc;
                if (nr < 0 || nc < 0 || nr >= E.Rows || nc >= E.Cols) continue;
                char n = E.ConveyorAt(nr, nc);
                if (n == '.') continue;
                var d = BtDirOf(n);
                if (nr + d.x == r && nc + d.y == c) return n;
            }
            return '.';
        }

        private Image BtPart(Transform parent, string sprite, float cx, float cy, float w, float h, float cwDeg = 0f, bool aspect = false)
        {
            var img = UiFactory.Image(System.IO.Path.GetFileName(sprite), parent, BtSprite(sprite), Color.white);
            img.raycastTarget = false; img.preserveAspect = aspect;
            Place(img.rectTransform, cx, cy, w, h);
            img.rectTransform.localRotation = Quaternion.Euler(0, 0, -cwDeg);
            return img;
        }

        /// <summary>Bant hücreleri (taşların altında), kasnaklar ve oklar (üstte), motor (tahtanın altında).</summary>
        private void BtBuild(RectTransform floor, RectTransform top)
        {
            _btTreads.Clear(); _btPulleys.Clear(); _btGear = null; _btMotor = null; _btPulse = 0f; _btLastPhase = float.NaN;
            float cell = Layout.Cell, P = cell + SwipeLayout.CellGap;
            for (int r = 0; r < E.Rows; r++)
                for (int c = 0; c < E.Cols; c++)
                {
                    char ch = E.ConveyorAt(r, c);
                    if (ch == '.') continue;
                    var p = Local(r, c) + new Vector2(0.5f * _tk, 0f);
                    char inc = BtIncoming(r, c);
                    if (inc != '.' && inc != ch)
                    {
                        // Köşe: kanonik (>, v). Giriş yönünün saat yönü açısı − 270 = köşe dönüşü.
                        int rot = ((BtCw(inc) - 270) % 360 + 360) % 360;
                        BtPart(floor, "belt/corner", p.x, p.y, P * 1.01f, P * 1.01f, rot);
                        // Kasnak: köşenin dış tarafında (halkanın dış köşesi), taşı örtmeden.
                        var din = BtDirOf(inc); var dout = BtDirOf(ch);
                        var off = new Vector2(din.y - dout.y, -(din.x - dout.x)) * cell * 0.4f; // dış köşe: giriş yönü + çıkışın tersi
                        var pul = BtPart(top, "belt/pulley", p.x + off.x, p.y + off.y, cell * 0.36f, cell * 0.36f, 0f, true);
                        pul.color = new Color(1f, 1f, 1f, 0.92f);
                        _btPulleys.Add(pul.rectTransform);
                        continue;
                    }
                    var tread = BtPart(floor, "belt/straight_0", p.x, p.y, P * 1.01f, P * 1.01f, BtCw(ch));
                    _btTreads.Add(tread);
                    // Yön oku taşların üstünde, sonraki hücreye geçiş kenarında.
                    var d = BtDirOf(ch);
                    var ap = p + new Vector2(d.y, -d.x) * cell * 0.5f;
                    BtPart(top, "belt/direction_arrow", ap.x, ap.y, cell * 0.34f, cell * 0.27f, BtCw(ch), true);
                }
            // Motor: alt kenarın ortasında, tahtanın altında.
            var mid = Local(E.Rows - 1, (E.Cols - 1) / 2) + new Vector2(0.5f * _tk, 0f);
            float my = mid.y - BtMotorDy * P;
            BtPart(floor, "motor/drive_belt", mid.x + BtMotorW * 0.42f * P, my + BtMotorH * 0.05f * P, BtMotorW * 0.75f * P, BtMotorH * 0.55f * P, 0f, true);
            _btMotor = BtPart(floor, "motor/body", mid.x, my, BtMotorW * P, BtMotorH * P, 0f, true).rectTransform;
            // Çark motorun önünde ve büyük (kullanıcı 2026-12-12: "dönüyor ama anlaşılmıyor").
            _btGear = BtPart(top, "motor/gear", mid.x + BtMotorW * 0.3f * P, my + BtMotorH * 0.1f * P, BtMotorH * 0.7f * P, BtMotorH * 0.7f * P, 0f, true).rectTransform;
            BtFlow(_convPhase);
        }

        /// <summary>Adım ilerlemesi: bant karesi 4'lü döngü, kasnak +90°, dişli +180° (adım başına, saat yönü).</summary>
        private void BtFlow(float phase)
        {
            int frame = ((int)Mathf.Floor(phase * 4f) % 4 + 4) % 4;
            var spr = BtSprite("belt/straight_" + frame);
            foreach (var t in _btTreads) if (t) t.sprite = spr;
            if (!float.IsNaN(_btLastPhase) && Mathf.Abs(phase - _btLastPhase) > 0.001f) _btPulse = 1f;
            _btLastPhase = phase;
            BtApply(phase);
        }

        private void BtApply(float phase)
        {
            foreach (var pr in _btPulleys) if (pr) pr.localRotation = Quaternion.Euler(0, 0, -90f * phase - _btIdle);
            if (_btGear)
            {
                _btGear.localRotation = Quaternion.Euler(0, 0, -180f * phase - _btIdle * 2f);
                // Adımda çark büyür ve hızlanır, sonra küçülür; motor sarsılır.
                _btGear.localScale = Vector3.one * (1f + 0.4f * Mathf.Sin(_btPulse * Mathf.PI * 0.5f));
            }
            if (_btMotor) _btMotor.localScale = new Vector3(1f + 0.04f * _btPulse * Mathf.Sin(Time.time * 60f), 1f + 0.05f * _btPulse, 1f);
        }

        /// <summary>Boşta çark ve kasnaklar yavaş döner (mekanizma canlı görünsün); adım sonrası nabız söner.</summary>
        private void BtTick(float dt)
        {
            if (_btGear == null) return;
            _btIdle += dt * 40f;
            _btPulse = Mathf.Max(0f, _btPulse - dt / 0.6f);
            BtApply(float.IsNaN(_btLastPhase) ? 0f : _btLastPhase);
        }
    }
}
