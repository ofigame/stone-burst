using System.Collections.Generic;
using KatKat.Core.Swipe;
using UnityEngine.UI;
using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// Bekleme canlılığı (kullanıcı 2026-12-13: "her şey amacına uygun ve amacı doğrultusunda animasyona, harekete sahip
    /// olmalı; resim gibi durmamalı"). Tur beklerken tahtadaki amaçlı nesneler kendi işini anlatır:
    /// anahtar süzülür (taşınacak), kapı nabız atar ve kilidi sallanır (anahtar bekliyor), sandık nefes alır ve parıldar
    /// (kırılacak), kafes arada sarsılır (içindeki kurtarılacak), dişli/ok düzeneği dönüş yönüne seğirir (komşu kırılışla
    /// döner), kapalı vana titrer. Hücre başına faz kayması: hepsi aynı anda oynamaz. Tur oynarken dokunulmaz.
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private float _idleT;
        private bool _idleDirty;
        private readonly List<(Image img, Vector2 from, float toY)> _exitArrows = new List<(Image, Vector2, float)>();

        /// <summary>Çıkışa akan üç ok (hücreden ağza kayar, söner): anahtarın gideceği yer belli olsun.</summary>
        private void ExitChevrons(Transform top, Vector2 cell, float mouthY)
        {
            _exitArrows.RemoveAll(a => a.img == null);
            for (int i = 0; i < 3; i++)
            {
                var a = UiFactory.Image("ExitArrow", top, A6("conveyor_arrow"), new Color(1f, 0.85f, 0.35f, 0.95f));
                a.raycastTarget = false; a.preserveAspect = true;
                Place(a.rectTransform, cell.x, cell.y, Layout.Cell * 0.55f, Layout.Cell * 0.34f);
                _exitArrows.Add((a, cell, mouthY));
            }
        }

        private void ExitTick()
        {
            if (_exitArrows.Count == 0) return;
            for (int i = 0; i < _exitArrows.Count; i++)
            {
                var (a, from, toY) = _exitArrows[i];
                if (!a) continue;
                float u = Mathf.Repeat(_idleT * 0.9f + (i % 3) / 3f, 1f);
                a.rectTransform.anchoredPosition = new Vector2(from.x, Mathf.Lerp(from.y, toY, u));
                a.color = new Color(1f, 0.85f, 0.35f, Mathf.Sin(u * Mathf.PI) * 0.95f);
            }
        }

        private void IdleTick(float dt)
        {
            if (E == null || _views == null || _shown == null) return;
            if (_busy || ReducedMotion || _pause != null)
            {
                if (_idleDirty) IdleRestore();
                return;
            }
            _idleT += dt;
            _idleDirty = true;
            ExitTick();
            int rows = _views.GetLength(0), cols = _views.GetLength(1);
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    var v = _views[r, c];
                    if (v == null) continue;
                    var cell = _shown[r, c];
                    float ph = _idleT + (r * 0.37f + c * 0.61f);
                    if (cell.IsKey)
                    {
                        v.anchoredPosition = Local(r, c) + new Vector2(0f, Mathf.Sin(ph * 3f) * Layout.Cell * 0.06f);
                        v.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(ph * 2f) * 6f);
                        continue;
                    }
                    switch (cell.Obstacle)
                    {
                        case SwObstacle.Door:
                        {
                            float k = Mathf.Repeat(ph, 2.6f);
                            v.localScale = Vector3.one * (1f + 0.035f * Mathf.Sin(ph * 3f));
                            v.localRotation = Quaternion.Euler(0, 0, k < 0.45f ? Mathf.Sin(k * 38f) * 4f * (1f - k / 0.45f) : 0f);
                            break;
                        }
                        case SwObstacle.Chest:
                        {
                            v.localScale = Vector3.one * (1f + 0.03f * Mathf.Sin(ph * 2.2f));
                            if (Mathf.Repeat(ph, 1.7f) < dt && _fx != null)
                            {
                                var at = RootPos(r, c) + Random.insideUnitCircle * Layout.Cell * 0.35f;
                                Puff(at, new Color(1f, 0.95f, 0.6f, 0.9f), _stoneSize * 0.16f, 0.5f, new Vector2(0f, Layout.Cell * 0.3f));
                            }
                            break;
                        }
                        case SwObstacle.Cage:
                        {
                            float k = Mathf.Repeat(ph, 3.2f);
                            v.localRotation = Quaternion.Euler(0, 0, k < 0.35f ? Mathf.Sin(k * 45f) * 2.5f * (1f - k / 0.35f) : 0f);
                            break;
                        }
                        case SwObstacle.Gear:
                        {
                            float k = Mathf.Repeat(ph, 2.2f);
                            v.localRotation = Quaternion.Euler(0, 0, k < 0.5f ? -12f * Mathf.Sin(k / 0.5f * Mathf.PI) : 0f);
                            break;
                        }
                        case SwObstacle.Valve:
                        {
                            v.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(ph * 6f) * 2f);
                            break;
                        }
                    }
                }
        }

        private void IdleRestore()
        {
            _idleDirty = false;
            if (_views == null || _shown == null) return;
            int rows = _views.GetLength(0), cols = _views.GetLength(1);
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    var v = _views[r, c];
                    if (v == null) continue;
                    var cell = _shown[r, c];
                    if (!cell.IsKey && cell.Obstacle != SwObstacle.Door && cell.Obstacle != SwObstacle.Chest && cell.Obstacle != SwObstacle.Cage
                        && cell.Obstacle != SwObstacle.Gear && cell.Obstacle != SwObstacle.Valve) continue;
                    v.localRotation = Quaternion.identity;
                    v.localScale = Vector3.one;
                    if (cell.IsKey) v.anchoredPosition = Local(r, c);
                }
        }
    }
}
