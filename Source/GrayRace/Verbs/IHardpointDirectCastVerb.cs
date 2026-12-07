using UnityEngine;
using Verse;

namespace SD.GrayRace.Verbs;

// 适配项目的炮塔Comp CompMultiTurretGun 的 Verb 开火接口
public interface IHardpointDirectCastVerb
{
    // muzzlePosition 为浮游炮枪口的绘制世界坐标，用于把光束起点从 caster(pawn) 挪到炮口。
    void PrepareDirectCast(LocalTargetInfo target, Vector3 muzzlePosition);

    bool TryCastDirectShot(LocalTargetInfo target, int pulseIndex);

    void TickDirectCastEffects(Vector3 muzzlePosition);

    void FinishDirectCast();
}
