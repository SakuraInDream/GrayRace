using System;
using System.Collections.Generic;
using RimWorld;
using SD.GrayRace.DefModExtensions;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace SD.GrayRace.Verbs;

public class Verb_GrayTitanLance : Verb, IHardpointDirectCastVerb
{
    private MoteDualAttached beamMote;
    private Sustainer beamSustainer;
    private TitanLanceExtension extension;
    private Vector3 beamSourceOffset;

    private readonly HashSet<Thing> splashHitThings = new HashSet<Thing>();

    protected override int ShotsPerBurst => BurstShotCount;

    private TitanLanceExtension Extension => extension ??= EquipmentSource?.def.GetModExtension<TitanLanceExtension>();

    public override float? AimAngleOverride
    {
        get
        {
            if (state != VerbState.Bursting || caster == null || !currentTarget.HasThing)
            {
                return null;
            }

            return (currentTarget.CenterVector3 - caster.DrawPos).AngleFlat();
        }
    }

    public override bool CanHitTargetFrom(IntVec3 root, LocalTargetInfo targ)
    {
        return targ.HasThing && base.CanHitTargetFrom(root, targ);
    }

    public override bool ValidateTarget(LocalTargetInfo target, bool showMessages = true)
    {
        return target.HasThing && base.ValidateTarget(target, showMessages);
    }

    public override bool TryStartCastOn(
        LocalTargetInfo castTarg,
        LocalTargetInfo destTarg,
        bool surpriseAttack = false,
        bool canHitNonTargetPawns = true,
        bool preventFriendlyFire = false,
        bool nonInterruptingSelfCast = false)
    {
        return castTarg.HasThing
            && base.TryStartCastOn(
                castTarg,
                destTarg,
                surpriseAttack,
                canHitNonTargetPawns,
                preventFriendlyFire,
                nonInterruptingSelfCast);
    }

    public override void WarmupComplete()
    {
        if (!CanContinueBeam())
        {
            base.Reset();
            EndEffects();
            return;
        }

        burstShotsLeft = ShotsPerBurst;
        // Pawn ticks its stance before its equipment, so compensate for the same-tick VerbTick.
        ticksToNextBurstShot = TicksBetweenBurstShots + 1;
        state = VerbState.Bursting;

        Find.BattleLog.Add(new BattleLogEntry_RangedFire(
            caster,
            currentTarget.Thing,
            EquipmentSource?.def,
            null,
            burst: true));

        EnsureEffects();
        UpdateEffects();

        if (CasterPawn?.stances != null && !NonInterruptingSelfCast)
        {
            CasterPawn.stances.SetStance(new Stance_Cooldown(TicksBetweenBurstShots + 1, currentTarget, this));
        }
    }

    public override void BurstingTick()
    {
        if (state != VerbState.Bursting)
        {
            EndEffects();
            return;
        }

        if (!CanContinueBeam())
        {
            InterruptBeamWithCooldown();
            return;
        }

        EnsureEffects();
        UpdateEffects();
    }

    protected override bool TryCastShot()
    {
        return currentTarget.HasThing
            && CanContinueBeam()
            && CastPulse(currentTarget.Thing, currentTarget.Cell, ShotsPerBurst - burstShotsLeft);
    }

    /// <summary>
    /// 单发直伤。伤害公式与溅射只依赖显式传入的目标/脉冲序号，不读 currentTarget 或 burstShotsLeft，
    /// 供主武器链路与 Hardpoint 炮塔链路共用。射程/视线由各自链路在调用前判定。
    /// </summary>
    private bool CastPulse(Thing target, IntVec3 targetCell, int pulseIndex)
    {
        TitanLanceExtension settings = Extension;
        if (settings == null || caster == null || target == null || target.Destroyed)
        {
            return false;
        }

        float progress = ShotsPerBurst > 1 ? (float)pulseIndex / (ShotsPerBurst - 1) : 1f;
        float ramp = Mathf.Clamp01(settings.damageRampCurve.Evaluate(progress));
        float pulseDamage = Mathf.Lerp(settings.minPulseDamage, settings.maxPulseDamage, ramp);
        float distance = caster.Position.DistanceTo(target.Position);
        float distanceFactor = settings.distanceDamageFactorCurve.Evaluate(distance);
        float weaponDamageFactor = EquipmentSource?.GetStatValue(StatDefOf.RangedWeapon_DamageMultiplier) ?? 1f;
        float amount = pulseDamage * distanceFactor * weaponDamageFactor;
        float angle = (targetCell - caster.Position).AngleFlat;

        DamageInfo damageInfo = new(
            verbProps.beamDamageDef,
            amount,
            settings.armorPenetration,
            angle,
            caster,
            null,
            EquipmentSource?.def,
            DamageInfo.SourceCategory.ThingOrUnknown,
            target);

        lastShotTick = Find.TickManager.TicksGame;
        target.TakeDamage(damageInfo);
        ApplySplash(target, amount, angle);
        return true;
    }


    public void PrepareDirectCast(LocalTargetInfo target, Vector3 muzzlePosition)
    {
        EndEffects();
        beamSourceOffset = caster == null ? Vector3.zero : (muzzlePosition - caster.DrawPos).Yto0();
        if (!target.HasThing)
        {
            currentTarget = LocalTargetInfo.Invalid;
            return;
        }

        currentTarget = target;
        EnsureEffects();
        UpdateEffects();
    }

    public bool TryCastDirectShot(LocalTargetInfo target, int pulseIndex)
    {
        if (!target.HasThing || caster == null)
        {
            return false;
        }

        return CastPulse(target.Thing, target.Cell, pulseIndex);
    }

    public void TickDirectCastEffects(Vector3 muzzlePosition)
    {
        // 浮游炮会随 pawn 移动/巡游，每 tick 刷新偏移，光束起点始终贴着炮口。
        beamSourceOffset = caster == null ? Vector3.zero : (muzzlePosition - caster.DrawPos).Yto0();
        EnsureEffects();
        UpdateEffects();
    }

    public void FinishDirectCast()
    {
        EndEffects();
        beamSourceOffset = Vector3.zero;
        currentTarget = LocalTargetInfo.Invalid;
    }

    private void ApplySplash(Thing primaryTarget, float primaryAmount, float angle)
    {
        if (Extension == null) return;

        TitanLanceExtension settings = Extension;

        int radius = settings?.splashRadius ?? 0;
        float factor = settings?.splashDamageFactor ?? 0f;
        if (radius <= 0 || factor <= 0f || caster?.Map == null)
        {
            return;
        }

        Map map = caster.Map;
        CellRect occupied = primaryTarget.OccupiedRect();
        CellRect blast = occupied.ExpandedBy(radius);
        float splashAmount = primaryAmount * factor;

        splashHitThings.Clear();

        for (int z = blast.minZ; z <= blast.maxZ; z++)
        {
            for (int x = blast.minX; x <= blast.maxX; x++)
            {
                IntVec3 cell = new IntVec3(x, 0, z);
                if (occupied.Contains(cell) || !cell.InBounds(map))
                {
                    continue;
                }

                List<Thing> things = cell.GetThingList(map);
                for (int j = things.Count - 1; j >= 0; j--)
                {
                    Thing thing = things[j];
                    if (thing == null || thing == primaryTarget || thing.Destroyed || !thing.Spawned)
                    {
                        continue;
                    }

                    if (thing is not Pawn && thing.def.category != ThingCategory.Building)
                    {
                        continue;
                    }

                    // 同一目标只吃一次溅射
                    if (!splashHitThings.Add(thing))
                    {
                        continue;
                    }

                    DamageInfo splashInfo = new(
                        verbProps.beamDamageDef,
                        splashAmount,
                        settings.armorPenetration,
                        angle,
                        caster,
                        null,
                        EquipmentSource?.def,
                        DamageInfo.SourceCategory.ThingOrUnknown,
                        thing);
                    thing.TakeDamage(splashInfo);
                }
            }
        }
    }

    public override void Reset()
    {
        if (state == VerbState.Bursting)
        {
            InterruptBeamWithCooldown();
            return;
        }

        base.Reset();
        EndEffects();
    }

    public override void Notify_EquipmentLost()
    {
        base.Notify_EquipmentLost();
        if (state == VerbState.Bursting)
        {
            InterruptBeamWithCooldown();
        }
        else
        {
            EndEffects();
        }
    }

    private bool CanContinueBeam()
    {
        Thing target = currentTarget.HasThing ? currentTarget.Thing : null;
        if (caster == null
            || caster.Destroyed
            || !caster.Spawned
            || target == null
            || target.Destroyed
            || !target.Spawned
            || target.Map != caster.Map)
        {
            return false;
        }

        if (CasterPawn is Pawn pawn
            && (pawn.Dead || pawn.Downed || pawn.stances == null || pawn.stances.stunner.Stunned))
        {
            return false;
        }

        float distance = caster.Position.DistanceTo(target.Position);
        if (distance < verbProps.minRange || distance > EffectiveRange)
        {
            return false;
        }

        return TryFindShootLineFromTo(caster.Position, currentTarget, out _);
    }

    private void EnsureEffects()
    {
        if (!CanContinueBeam())
        {
            return;
        }

        if ((beamMote == null || beamMote.Destroyed) && verbProps.beamMoteDef != null)
        {
            beamMote = MoteMaker.MakeInteractionOverlay(
                verbProps.beamMoteDef,
                new TargetInfo(caster),
                new TargetInfo(currentTarget.Thing),
                beamSourceOffset,
                Vector3.zero);
            beamMote.Maintain();
        }

        if ((beamSustainer == null || beamSustainer.Ended) && verbProps.soundCastBeam != null)
        {
            beamSustainer = verbProps.soundCastBeam.TrySpawnSustainer(
                SoundInfo.InMap(caster, MaintenanceType.PerTick));
        }
    }

    private void UpdateEffects()
    {
        if (beamMote != null && !beamMote.Destroyed)
        {
            beamMote.UpdateTargets(
                new TargetInfo(caster),
                new TargetInfo(currentTarget.Thing),
                beamSourceOffset,
                Vector3.zero);
            beamMote.Maintain();
        }

        if (beamSustainer != null && !beamSustainer.Ended)
        {
            beamSustainer.Maintain();
        }
    }

    private void InterruptBeamWithCooldown()
    {
        LocalTargetInfo interruptedTarget = currentTarget;
        Action completion = castCompleteCallback;
        bool applyPawnCooldown = CasterPawn?.stances != null && !NonInterruptingSelfCast;
        int cooldownTicks = applyPawnCooldown
            ? verbProps.AdjustedCooldownTicks(this, CasterPawn)
            : 0;

        base.Reset();
        EndEffects();

        if (applyPawnCooldown)
        {
            CasterPawn.stances.SetStance(new Stance_Cooldown(cooldownTicks, interruptedTarget, this));
        }

        completion?.Invoke();
    }

    private void EndEffects()
    {
        beamMote = null;
        if (beamSustainer != null && !beamSustainer.Ended)
        {
            beamSustainer.End();
        }

        beamSustainer = null;
    }
}
