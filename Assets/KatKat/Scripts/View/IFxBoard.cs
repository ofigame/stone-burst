using UnityEngine;

namespace KatKat.View
{
    /// <summary>
    /// 2026-12-13 (kullanıcı: kaydırma modunda "taş kırma, roket ateşlemesi ve izi, yıldırım elektrik izi, bomba patlaması, kasa
    /// kırılması ... blok indirmedeki gibi"): <see cref="StoneBlast"/> ve <see cref="BoosterFx"/> yalnız bu yüzeyi kullanır; blok
    /// indirmede <see cref="BoardView"/>, kaydırma modunda SwipeDropFx sağlar. Davranış değişmez.
    /// </summary>
    public interface IFxBoard
    {
        float WorldCell { get; }
        FxParticles Particles { get; }
        bool BlastOn { get; }
        Vector3 WorldCenter { get; }
        void ShakeBoard(float amplitude, float ms);
        void ShakeBoard(float amplitude, float ms, Vector2 axis);
    }
}
