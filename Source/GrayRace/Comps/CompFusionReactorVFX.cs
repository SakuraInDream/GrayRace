using System.Collections.Generic;
using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace SD.GrayRace.Comps
{
    public class CompFusionReactorVFX : ThingComp
    {
        private const string VortexCoreTexPath = "Effects/FusionReactor/PlasmaVortex_Core";
        private const string VortexShearTexPath = "Effects/FusionReactor/PlasmaVortex_Shear";
        private const string ShieldDomeTexPath = "Effects/FusionReactor/ContainmentShield";
        private const string EnergyWispTexPath = "Effects/FusionReactor/EnergyWisp";
        private const string GlowDiscTexPath = "Effects/FusionReactor/SoftGlowDisc";
        private const string BeamStripTexPath = "Effects/FusionReactor/EnergyBeamStrip";
        private const string ShockRingTexPath = "Effects/FusionReactor/ShockRing";

        // Measured directly from 1024x1024 Gray_HeavyFusionReactor.png (u: left->right, vBottom: bottom->top)
        private static readonly Vector2 TorusCenterUV = new Vector2(0.500f, 0.620f);
        private static readonly Vector2 ShieldCenterUV = new Vector2(0.500f, 0.562f);
        private static readonly Vector2 CageCenterUV = new Vector2(0.500f, 0.592f);

        private static readonly Vector2[] CornerPylonUVs =
        {
            new Vector2(0.255f, 0.777f), // NW
            new Vector2(0.744f, 0.777f), // NE
            new Vector2(0.255f, 0.246f), // SW
            new Vector2(0.744f, 0.246f), // SE
        };

        // 8 side-wing cyan modules (paired back-to-front: row 0 = top/back, row 3 = bottom/front)
        private static readonly Vector2[] SideWingUVs =
        {
            new Vector2(0.142f, 0.780f), new Vector2(0.851f, 0.780f),
            new Vector2(0.142f, 0.573f), new Vector2(0.851f, 0.573f),
            new Vector2(0.142f, 0.364f), new Vector2(0.851f, 0.364f),
            new Vector2(0.142f, 0.165f), new Vector2(0.851f, 0.165f),
        };

        // 3 Front pillar inner-face glow strip centers & emitter anchor segments
        private static readonly Vector2[] FrontPillarBounceUVs =
        {
            new Vector2(0.412f, 0.610f), // Front-Left inner edge
            new Vector2(0.500f, 0.530f), // Front-Center shaft
            new Vector2(0.588f, 0.610f), // Front-Right inner edge
        };

        private static readonly Vector2[] FrontEmitterStartUVs =
        {
            new Vector2(0.352f, 0.735f), // Front-Left emitter slit
            new Vector2(0.498f, 0.668f), // Front-Center emitter slit
            new Vector2(0.648f, 0.735f), // Front-Right emitter slit
        };

        private static readonly Vector2[] FrontEmitterTargetUVs =
        {
            new Vector2(0.422f, 0.558f), // Torus SW-front
            new Vector2(0.500f, 0.505f), // Torus S-front
            new Vector2(0.578f, 0.558f), // Torus SE-front
        };

        // 5 Back monolith pillar emitters -> upper/outer torus arcs (drawn BEHIND Foreground)
        private static readonly Vector2[] BackEmitterStartUVs =
        {
            new Vector2(0.500f, 0.840f), // Back-Center monolith
            new Vector2(0.415f, 0.810f), // Back-Mid-Left monolith
            new Vector2(0.585f, 0.810f), // Back-Mid-Right monolith
            new Vector2(0.338f, 0.750f), // Back-Outer-Left monolith
            new Vector2(0.662f, 0.750f), // Back-Outer-Right monolith
        };

        private static readonly Vector2[] BackEmitterTargetUVs =
        {
            new Vector2(0.500f, 0.735f), // Torus N-top
            new Vector2(0.440f, 0.715f), // Torus NW
            new Vector2(0.560f, 0.715f), // Torus NE
            new Vector2(0.365f, 0.635f), // Torus W
            new Vector2(0.635f, 0.635f), // Torus E
        };

        // Stacked razor-thin magnetic containment cage rings (normalized latitude offsets, tilt, speed)
        private struct CageRingSpec
        {
            public float zOffset;
            public float radiusScale;
            public float tiltDeg;
            public float speedMult;
            public bool isWhite;
        }

        private static readonly CageRingSpec[] CageRings =
        {
            new CageRingSpec { zOffset = -0.34f, radiusScale = 0.88f, tiltDeg = -2.2f, speedMult =  1.25f, isWhite = false },
            new CageRingSpec { zOffset = -0.27f, radiusScale = 0.93f, tiltDeg =  1.8f, speedMult = -1.45f, isWhite = true  },
            new CageRingSpec { zOffset = -0.20f, radiusScale = 0.97f, tiltDeg = -1.5f, speedMult =  1.65f, isWhite = false },
            new CageRingSpec { zOffset = -0.13f, radiusScale = 1.00f, tiltDeg =  2.4f, speedMult = -1.30f, isWhite = false },
            new CageRingSpec { zOffset = -0.06f, radiusScale = 1.02f, tiltDeg = -1.0f, speedMult =  1.90f, isWhite = true  },
            new CageRingSpec { zOffset =  0.01f, radiusScale = 1.03f, tiltDeg =  1.6f, speedMult = -1.75f, isWhite = false },
            new CageRingSpec { zOffset =  0.08f, radiusScale = 1.02f, tiltDeg = -2.6f, speedMult =  1.50f, isWhite = true  },
            new CageRingSpec { zOffset =  0.15f, radiusScale = 1.00f, tiltDeg =  1.2f, speedMult = -1.85f, isWhite = false },
            new CageRingSpec { zOffset =  0.22f, radiusScale = 0.96f, tiltDeg = -1.9f, speedMult =  1.40f, isWhite = false },
            new CageRingSpec { zOffset =  0.29f, radiusScale = 0.91f, tiltDeg =  2.1f, speedMult = -1.60f, isWhite = true  },
            new CageRingSpec { zOffset =  0.36f, radiusScale = 0.84f, tiltDeg = -1.4f, speedMult =  1.35f, isWhite = false },
        };

        private static readonly FieldInfo SpawnerTicksField =
            typeof(CompSpawner).GetField("ticksUntilSpawn", BindingFlags.Instance | BindingFlags.NonPublic);

        // Cached shared materials (main-thread lazy init)
        private static bool sharedMaterialsReady;
        private static Material matVortexCore;
        private static Material matVortexShear;
        private static Material matShieldDome;
        private static Material matEnergyWisp;
        private static Material matGlowDisc;
        private static Material matBeamStrip;
        private static Material matShockRing;

        // Per-path cached materials for Active Blue (Cutout opaque + Transparent fade) & Foreground
        private Material matActiveOpaque;
        private Material matActiveFade;
        private Material matForeground;
        private string cachedActivePath;
        private string cachedForegroundPath;

        // Cached sibling comps
        private CompPowerPlant compPower;
        private CompFlickable compFlickable;
        private CompRefuelable compRefuelable;
        private CompBreakdownable compBreakdownable;
        private CompStunnable compStunnable;
        private CompSpawner compSpawner;

        // Persisted state (so loading a running reactor does not replay the 8s startup)
        private float startupProgress; // 0 = red base idle, 1 = full steady-state blue running
        private bool wasTargetActive;

        // Runtime animation state
        private float animTime;
        private float vortexAngleA;
        private float vortexAngleB;
        private float vortexAngleC;
        private float orbitPhase;
        private float empDisruption;
        private float synthesisCharge;
        private float shockwaveProgress = 1f;
        private bool shockwaveIsSynthesis;
        private float lockFlashIntensity;
        private bool startupLockTriggered;
        private int prevTicksUntilSpawn = -1;
        private float lastDrawRealTime = -1f;
        private float arcReseedTimer;
        private int arcSeed = 1337;

        // Orbiting & shield-rebounding crisp motes/sparks pool (zero-GC)
        private struct ConfinementMote
        {
            public float angle;
            public float radius;
            public float zOffset;
            public float vRadial;
            public float vAngular;
            public float vZ;
            public float size;
            public float age;
            public float lifetime;
            public float wallFlash;
            public int colorTier; // 0=pure white, 1=bright cyan, 2=violet
            public bool isEscaper;
            public bool active;
        }

        private const int MaxMotes = 44;
        private readonly ConfinementMote[] motes = new ConfinementMote[MaxMotes];
        private float moteSpawnAccum;

        // Reusable dynamic meshes & buffers (zero per-frame GC allocations)
        private readonly MaterialPropertyBlock mpb = new MaterialPropertyBlock();
        private Mesh meshCageBackCyan;
        private Mesh meshCageBackWhite;
        private Mesh meshCageFrontCyan;
        private Mesh meshCageFrontWhite;
        private Mesh meshGlintsBack;
        private Mesh meshGlintsFront;
        private Mesh meshArcsBack;
        private Mesh meshArcsFront;
        private Mesh meshArcsWhiteCore;
        private Mesh meshArcsViolet;

        private readonly List<Vector3> bufVerts = new List<Vector3>(1024);
        private readonly List<Vector2> bufUvs = new List<Vector2>(1024);
        private readonly List<int> bufTris = new List<int>(2048);

        public CompProperties_FusionReactorVFX Props => (CompProperties_FusionReactorVFX)props;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            CacheSiblingComps();
            arcSeed = (parent.thingIDNumber * 73856093) ^ 0x5A3C19;

            if (!respawningAfterLoad)
            {
                startupProgress = 0f;
                wasTargetActive = false;
                startupLockTriggered = false;
            }
            else if (startupProgress >= 0.95f)
            {
                startupLockTriggered = true;
            }

            if (compSpawner != null)
            {
                prevTicksUntilSpawn = ReadTicksUntilSpawn();
            }
        }

        public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
        {
            base.PostDeSpawn(map, mode);
            DestroyDynamicMeshes();
        }

        public override void PostDestroy(DestroyMode mode, Map previousMap)
        {
            base.PostDestroy(mode, previousMap);
            DestroyDynamicMeshes();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref startupProgress, "grFusionStartupProgress", 0f);
            Scribe_Values.Look(ref wasTargetActive, "grFusionWasTargetActive", false);
        }

        private void CacheSiblingComps()
        {
            compPower = parent.GetComp<CompPowerPlant>();
            compFlickable = parent.GetComp<CompFlickable>();
            compRefuelable = parent.GetComp<CompRefuelable>();
            compBreakdownable = parent.GetComp<CompBreakdownable>();
            compStunnable = parent.GetComp<CompStunnable>();
            compSpawner = parent.GetComp<CompSpawner>();
        }

        private bool IsReactorIntendedActive()
        {
            if (compFlickable != null && !compFlickable.SwitchIsOn)
            {
                return false;
            }
            if (compBreakdownable != null && compBreakdownable.BrokenDown)
            {
                return false;
            }
            if (compRefuelable != null && !compRefuelable.HasFuel)
            {
                return false;
            }
            if (compPower != null)
            {
                return compPower.PowerOutput > 1f;
            }
            return true;
        }

        private bool IsEmpStunned()
        {
            return compStunnable != null
                && compStunnable.StunHandler != null
                && compStunnable.StunHandler.Stunned;
        }

        private float GetFuelPercent()
        {
            if (compRefuelable == null)
            {
                return 1f;
            }
            return Mathf.Clamp01(compRefuelable.FuelPercentOfMax);
        }

        private int ReadTicksUntilSpawn()
        {
            if (compSpawner == null || SpawnerTicksField == null)
            {
                return -1;
            }
            try
            {
                return (int)SpawnerTicksField.GetValue(compSpawner);
            }
            catch
            {
                return -1;
            }
        }

        public override void CompTick()
        {
            base.CompTick();
            if (!parent.Spawned || parent.Map == null)
            {
                return;
            }

            bool targetActive = IsReactorIntendedActive();

            // Fresh ignition transition -> trigger 8s startup sound
            if (targetActive && !wasTargetActive && startupProgress < 0.25f)
            {
                startupLockTriggered = false;
                if (Props.startupSound != null)
                {
                    Props.startupSound.PlayOneShot(new TargetInfo(parent.Position, parent.Map));
                }
            }
            wasTargetActive = targetActive;

            const float tickDt = 1f / 60f;
            float startDur = Mathf.Max(0.5f, Props.startupDurationSeconds);
            float stopDur = Mathf.Max(0.3f, Props.shutdownDurationSeconds);

            if (targetActive)
            {
                startupProgress = Mathf.MoveTowards(startupProgress, 1f, tickDt / startDur);
                if (!startupLockTriggered && startupProgress >= 0.90f)
                {
                    startupLockTriggered = true;
                    TriggerShockwave(isSynthesis: false);
                }
            }
            else
            {
                startupProgress = Mathf.MoveTowards(startupProgress, 0f, tickDt / stopDur);
                if (startupProgress < 0.15f)
                {
                    startupLockTriggered = false;
                }
            }

            // EMP disruption envelope
            float targetEmp = IsEmpStunned() ? 1f : 0f;
            empDisruption = Mathf.MoveTowards(empDisruption, targetEmp, targetEmp > empDisruption ? tickDt * 5.5f : tickDt * 1.4f);

            // Heavy-element steel synthesis pulse linked to CompSpawner (200 Steel)
            if (compSpawner != null && startupProgress > 0.85f)
            {
                int curTicks = ReadTicksUntilSpawn();
                if (curTicks >= 0)
                {
                    if (prevTicksUntilSpawn >= 0 && prevTicksUntilSpawn < 600 && curTicks > prevTicksUntilSpawn + 1000)
                    {
                        TriggerShockwave(isSynthesis: true);
                        if (Props.synthesisSound != null)
                        {
                            Props.synthesisSound.PlayOneShot(new TargetInfo(parent.Position, parent.Map));
                        }
                    }

                    if (curTicks <= 240)
                    {
                        synthesisCharge = Mathf.Clamp01(1f - curTicks / 240f);
                    }
                    else
                    {
                        synthesisCharge = Mathf.MoveTowards(synthesisCharge, 0f, tickDt * 2.5f);
                    }
                    prevTicksUntilSpawn = curTicks;
                }
            }
            else
            {
                synthesisCharge = Mathf.MoveTowards(synthesisCharge, 0f, tickDt * 2f);
            }
        }

        private void TriggerShockwave(bool isSynthesis)
        {
            shockwaveProgress = 0f;
            shockwaveIsSynthesis = isSynthesis;
            lockFlashIntensity = isSynthesis ? 1.15f : 1.0f;
        }

        public override void PostDraw()
        {
            base.PostDraw();
            if (parent == null || !parent.Spawned || parent.Map == null || parent.def?.graphicData == null)
            {
                return;
            }

            EnsureMaterialsAndMeshes();

            // Smooth visual deltaTime (freezes cleanly when paused, gently caps at 3x speed)
            float now = Time.realtimeSinceStartup;
            float dt = 0f;
            if (lastDrawRealTime >= 0f && !Find.TickManager.Paused)
            {
                float rawDt = Mathf.Clamp(now - lastDrawRealTime, 0f, 0.05f);
                float rate = Find.TickManager.TickRateMultiplier;
                float speedScale = rate <= 1f ? Mathf.Max(0f, rate) : 1f + (rate - 1f) * 0.45f;
                dt = rawDt * Mathf.Clamp(speedScale, 0f, 2.2f);
            }
            lastDrawRealTime = now;

            StepVisualSimulation(dt);

            Vector3 drawOffset = parent.Graphic != null
                ? parent.Graphic.DrawOffset(parent.Rotation)
                : parent.def.graphicData.drawOffset;
            Vector3 spriteCenter = parent.DrawPos + drawOffset;
            Vector2 drawSize = parent.def.graphicData.drawSize;
            float baseY = parent.DrawPos.y;

            Vector3 torusCenter = SpriteUVToWorld(spriteCenter, drawSize, TorusCenterUV, baseY);
            Vector3 cageCenter = SpriteUVToWorld(spriteCenter, drawSize, CageCenterUV, baseY);
            Vector3 shieldCenter = SpriteUVToWorld(spriteCenter, drawSize, ShieldCenterUV, baseY);

            // 8-second startup timeline (0..1):
            //   0.00 - 0.30 (0.0s - 2.4s): Magnetic pre-charge, pylons & side modules wake, thin cage spins up
            //   0.30 - 0.82 (2.4s - 6.6s): Red base smoothly morphs into blue active sprite, plasma vortex & shield ignite
            //   0.82 - 1.00 (6.6s - 8.0s): Containment pinch lock-in & resonance shockwave
            float p = startupProgress;
            float preCharge = Mathf.Clamp01(p / 0.30f);
            float ignition = SmoothStep(0.24f, 0.82f, p);
            float lockPhase = SmoothStep(0.80f, 1.00f, p);

            // Smoothly fade IN the blue running reactor sprite over the red idle base graphicData!
            float activeSpriteAlpha = SmoothStep(0.22f, 0.78f, p);

            // Magnetic pinch factor during lock-in & heavy-element synthesis
            float lockPinch = lockPhase > 0f && p < 0.999f
                ? 1f - Mathf.Sin(lockPhase * Mathf.PI) * 0.08f
                : 1f;
            float synthPinch = 1f - synthesisCharge * 0.085f;
            float empExpand = 1f + empDisruption * (0.045f + 0.03f * Mathf.Sin(animTime * 42f));
            float fieldScale = lockPinch * synthPinch * empExpand;

            float empFlicker = empDisruption > 0.01f
                ? 1f - empDisruption * (0.34f + 0.28f * Mathf.Abs(Mathf.Sin(animTime * 37f)))
                : 1f;

            // --------------------------------------------------------------
            // Altitude stack starts cleanly ABOVE Printer_Plane's topVerticesAltitudeBias (0.01f)
            // so the active blue sprite NEVER Z-clips behind the static red idle base sprite!
            // (Building = 5.488, BuildingBelowTop = 5.854 -> +0.042..+0.150 stays safely inside.)
            // --------------------------------------------------------------

            // LAYER 1 (baseY + 0.042 / 0.048): Active Blue Reactor Crossfade Over Red Base
            if (activeSpriteAlpha < 0.995f)
            {
                // Subtle dormant crimson standby glow over the red base ring when off or pre-charging
                float redGlowVis = 1f - activeSpriteAlpha;
                float idlePulse = 0.09f + 0.06f * Mathf.Sin(animTime * (1.8f + preCharge * 6.0f));
                DrawEllipticalGlow(
                    new Vector3(torusCenter.x, baseY + 0.042f, torusCenter.z),
                    2.18f, 1.88f, vortexAngleA * 0.22f,
                    matVortexCore,
                    new Color(1.0f, 0.14f, 0.28f, redGlowVis * idlePulse * (1f + preCharge * 0.7f)));
            }

            if (activeSpriteAlpha >= 0.995f && matActiveOpaque != null)
            {
                // 100% opaque Cutout replacement once startup finishes -> zero red bleed possible!
                DrawFullSpriteSolid(spriteCenter, drawSize, baseY + 0.048f, matActiveOpaque);
            }
            else if (activeSpriteAlpha > 0.005f && matActiveFade != null)
            {
                // Smooth RimWorld-native alpha crossfade during 8s startup/shutdown
                Material faded = FadedMaterialPool.FadedVersionOf(matActiveFade, activeSpriteAlpha);
                DrawFullSpriteSolid(spriteCenter, drawSize, baseY + 0.048f, faded);
            }

            // LAYER 2 (baseY + 0.056): Soft Rising Cyan Energy Wisps (inside top of dome)
            if (p > 0.25f)
            {
                DrawRisingEnergyWisps(torusCenter, baseY + 0.056f, ignition, empFlicker);
            }

            // LAYER 3 (baseY + 0.064): Back-Half Dense Fine Magnetic Cage (BEHIND Foreground)
            if (p > 0.04f)
            {
                DrawMagneticContainmentCage(cageCenter, torusCenter, baseY, preCharge, ignition, fieldScale, empFlicker, frontPass: false);
            }

            // LAYER 4 (baseY + 0.072..0.080): Roaring Tri-Color Plasma Vortex
            if (p > 0.14f)
            {
                DrawPlasmaVortex(torusCenter, baseY, p, ignition, empFlicker);
            }

            // LAYER 5 (baseY + 0.086): Back Pillar Beams & Intra-Hole Lightning
            if (p > 0.10f)
            {
                DrawPillarArcsAndBeams(spriteCenter, drawSize, torusCenter, baseY + 0.086f, p, ignition, empFlicker, frontPass: false);
            }

            // LAYER 6 (baseY + 0.096): Foreground Occlusion Mask
            // (3 Front Pillars + Inner Central Core Column cleanly IN FRONT of plasma!)
            if (matForeground != null && p > 0.02f)
            {
                DrawFullSpriteSolid(spriteCenter, drawSize, baseY + 0.096f, matForeground);
            }

            // LAYER 7 (baseY + 0.104..0.108): Subtle Front Pillar Reflections & Front Arcs
            if (p > 0.10f)
            {
                DrawFrontPillarReflections(spriteCenter, drawSize, baseY + 0.104f, ignition, empFlicker);
                DrawPillarArcsAndBeams(spriteCenter, drawSize, torusCenter, baseY + 0.108f, p, ignition, empFlicker, frontPass: true);
            }

            // LAYER 8 (baseY + 0.116): Front-Half Dense Fine Magnetic Cage (IN FRONT of pillars)
            if (p > 0.04f)
            {
                DrawMagneticContainmentCage(cageCenter, torusCenter, baseY, preCharge, ignition, fieldScale, empFlicker, frontPass: true);
            }

            // LAYER 9 (baseY + 0.124): Crisp Orbiting & Shield-Rebounding Star Motes
            if (p > 0.18f)
            {
                DrawConfinementMotes(cageCenter, baseY + 0.124f, ignition, fieldScale, empFlicker);
            }

            // LAYER 10 (baseY + 0.132): Crystal-Clear Spherical Hex-Grid Containment Shield
            if (p > 0.12f)
            {
                DrawSphericalContainmentShield(shieldCenter, baseY + 0.132f, p, ignition, fieldScale, empFlicker);
            }

            // LAYER 11 (baseY + 0.140): 4 Corner Base Pylons + 8 Side-Wing Breathing Modules
            DrawBasePylonsAndSideWings(spriteCenter, drawSize, torusCenter, baseY + 0.140f, p, empFlicker);

            // LAYER 12 (baseY + 0.148): Ignition Lock-In & 200-Steel Synthesis Shockwave
            DrawShockwaveAndFlash(torusCenter, baseY + 0.148f);
        }

        private void StepVisualSimulation(float dt)
        {
            if (dt <= 0f)
            {
                return;
            }

            animTime += dt;
            float p = startupProgress;
            float speedFactor = Mathf.Lerp(0.14f, 1.0f, p * p) * (1f + synthesisCharge * 0.45f);
            if (empDisruption > 0.01f)
            {
                speedFactor *= Mathf.Lerp(1f, 0.55f, empDisruption);
            }

            vortexAngleA = (vortexAngleA + dt * (235f * speedFactor)) % 360f;
            vortexAngleB = (vortexAngleB - dt * (160f * speedFactor)) % 360f;
            vortexAngleC = (vortexAngleC + dt * (330f * speedFactor)) % 360f;

            orbitPhase += dt * (3.8f * speedFactor);
            if (orbitPhase > 10000f)
            {
                orbitPhase -= 10000f;
            }

            arcReseedTimer += dt;
            float reseedInterval = Mathf.Lerp(0.068f, 0.030f, empDisruption);
            if (arcReseedTimer >= reseedInterval)
            {
                arcReseedTimer = 0f;
                arcSeed = unchecked(arcSeed * 1664525 + 1013904223);
            }

            if (shockwaveProgress < 1f)
            {
                shockwaveProgress = Mathf.Min(1f, shockwaveProgress + dt * 1.35f);
            }
            if (lockFlashIntensity > 0f)
            {
                lockFlashIntensity = Mathf.Max(0f, lockFlashIntensity - dt * 1.9f);
            }

            StepConfinementMotes(dt, p, speedFactor);
        }

        private void StepConfinementMotes(float dt, float p, float speedFactor)
        {
            // Spherical shield inner containment wall radius (in world units from cageCenter)
            float shieldWallR = 1.72f + empDisruption * 0.14f;

            if (p > 0.22f)
            {
                float rate = Mathf.Lerp(10f, 34f, p) * (1f + synthesisCharge * 0.5f + empDisruption * 0.6f);
                moteSpawnAccum += dt * rate;
                while (moteSpawnAccum >= 1f)
                {
                    moteSpawnAccum -= 1f;
                    SpawnMote();
                }
            }

            for (int i = 0; i < MaxMotes; i++)
            {
                if (!motes[i].active)
                {
                    continue;
                }

                ref ConfinementMote m = ref motes[i];
                m.age += dt;
                if (m.age >= m.lifetime)
                {
                    m.active = false;
                    continue;
                }

                m.angle += m.vAngular * dt * (0.65f + 0.55f * speedFactor);
                m.radius += m.vRadial * dt;
                m.zOffset += m.vZ * dt;

                // Keep all motes strictly trapped inside the spherical dome:
                // Escapers strike the spherical wall, flash sharply, deflect tangentially & pull back inside!
                float effectiveWall = shieldWallR * Mathf.Sqrt(Mathf.Max(0.35f, 1f - (m.zOffset * m.zOffset) * 0.36f));
                if (m.radius >= effectiveWall)
                {
                    m.radius = effectiveWall;
                    m.vRadial = -Mathf.Abs(m.vRadial) * 0.85f - 0.45f;
                    m.vAngular += (m.vAngular >= 0f ? 1f : -1f) * 2.2f;
                    m.wallFlash = 1.0f;
                }
                else if (m.isEscaper && m.radius > 1.25f)
                {
                    // Magnetic inward pull outside the core torus
                    m.vRadial -= dt * (2.4f * (1f - empDisruption * 0.45f));
                }

                if (m.zOffset > 0.95f || m.zOffset < -0.95f)
                {
                    m.vZ = -m.vZ * 0.8f;
                }

                if (m.wallFlash > 0f)
                {
                    m.wallFlash = Mathf.Max(0f, m.wallFlash - dt * 6.0f);
                }
            }
        }

        private void SpawnMote()
        {
            for (int i = 0; i < MaxMotes; i++)
            {
                if (motes[i].active)
                {
                    continue;
                }

                int seed = unchecked(arcSeed + i * 1103515245 + (int)(animTime * 1013f));
                float r1 = Hash01(seed);
                float r2 = Hash01(seed + 19);
                float r3 = Hash01(seed + 47);
                float r4 = Hash01(seed + 83);
                float r5 = Hash01(seed + 127);

                bool escaper = r5 < 0.36f;
                motes[i] = new ConfinementMote
                {
                    active = true,
                    isEscaper = escaper,
                    angle = r1 * Mathf.PI * 2f,
                    radius = escaper ? (0.85f + r2 * 0.35f) : (0.55f + r2 * 1.08f),
                    zOffset = (r3 - 0.5f) * 1.15f,
                    vRadial = escaper ? (0.85f + r4 * 1.25f) : ((r4 - 0.5f) * 0.25f),
                    vAngular = (r5 > 0.25f ? 1f : -1f) * (escaper ? (1.8f + r2 * 2.4f) : (0.9f + r2 * 1.9f)),
                    vZ = (r1 - 0.42f) * 0.38f, // slight gentle upward drift inside dome
                    size = escaper ? (0.060f + r3 * 0.042f) : (0.038f + r3 * 0.048f),
                    age = 0f,
                    lifetime = escaper ? (0.55f + r2 * 0.55f) : (0.85f + r2 * 1.15f),
                    wallFlash = 0f,
                    colorTier = r4 < 0.52f ? 0 : (r4 < 0.86f ? 1 : 2),
                };
                return;
            }
        }

        private void DrawRisingEnergyWisps(Vector3 torusCenter, float y, float ignition, float empFlicker)
        {
            float alpha = 0.18f * ignition * empFlicker;
            if (alpha <= 0.01f || matEnergyWisp == null)
            {
                return;
            }

            // 3 gentle vertical cyan plasma wisps drifting upward behind the back monoliths inside the dome
            for (int i = 0; i < 3; i++)
            {
                float cycle = (animTime * (0.42f + i * 0.09f) + i * 0.33f) % 1f;
                float fade = Mathf.Sin(cycle * Mathf.PI);
                float xOff = (i - 1) * 0.42f + Mathf.Sin(animTime * 1.6f + i * 2.1f) * 0.08f;
                float zPos = torusCenter.z + 0.55f + cycle * 0.90f;
                float w = 0.42f + i * 0.05f;
                float h = 1.15f + cycle * 0.45f;

                Color col = Color.Lerp(
                    new Color(0.20f, 0.82f, 1.00f, alpha * fade),
                    new Color(0.64f, 0.44f, 1.00f, alpha * fade),
                    synthesisCharge * 0.6f);

                DrawQuadGlow(new Vector3(torusCenter.x + xOff, y, zPos), w, h, 0f, matEnergyWisp, col);
            }
        }

        private void DrawPlasmaVortex(Vector3 torusCenter, float baseY, float p, float ignition, float empFlicker)
        {
            float intensity = Mathf.Lerp(0.16f, 1.0f, ignition) * empFlicker;
            float pulse = 0.93f + 0.07f * Mathf.Sin(animTime * 11.5f);
            float synthBoost = 1f + synthesisCharge * 0.45f;
            float ignitionViolet = Mathf.Sin(Mathf.Clamp01((p - 0.24f) / 0.48f) * Mathf.PI);

            float scalePulseA = 1f + 0.014f * Mathf.Sin(animTime * 17f);
            float scalePulseB = 1f - 0.012f * Mathf.Cos(animTime * 13f);
            float sx = 2.18f;
            float sz = 1.88f;

            // Balanced additive levels so cyan/violet/white-blue filaments stay rich and crisp (no white-out!)
            // Layer A: Ionized Violet-Blue outer plasma aura (counter-rotating CCW)
            Color violetCol = new Color(
                Mathf.Lerp(0.50f, 0.78f, Mathf.Max(ignitionViolet, synthesisCharge)),
                Mathf.Lerp(0.18f, 0.30f, synthesisCharge),
                1.00f,
                Mathf.Clamp01((0.34f + 0.20f * ignitionViolet + 0.18f * synthesisCharge) * intensity));
            DrawEllipticalGlow(
                new Vector3(torusCenter.x, baseY + 0.072f, torusCenter.z),
                sx * 1.04f * scalePulseB, sz * 1.04f * scalePulseB, vortexAngleB,
                matVortexShear, violetCol);

            // Layer B: Electric Cyan roaring torus stream (high-speed CW)
            Color cyanCol = new Color(
                Mathf.Lerp(0.10f, 0.32f, synthesisCharge),
                Mathf.Lerp(0.82f, 0.94f, synthesisCharge),
                1.00f,
                Mathf.Clamp01(0.42f * intensity * pulse));
            DrawEllipticalGlow(
                new Vector3(torusCenter.x, baseY + 0.076f, torusCenter.z),
                sx * scalePulseA, sz * scalePulseA, vortexAngleA,
                matVortexCore, cyanCol);

            // Layer C: Crisp White-Blue braided core filaments (fastest CW)
            Color whiteBlueCol = new Color(
                0.86f, 0.97f, 1.00f,
                Mathf.Clamp01(0.34f * intensity * pulse * synthBoost));
            DrawEllipticalGlow(
                new Vector3(torusCenter.x, baseY + 0.080f, torusCenter.z),
                sx * 0.94f, sz * 0.94f, vortexAngleC,
                matVortexCore, whiteBlueCol);
        }

        private void DrawMagneticContainmentCage(
            Vector3 cageCenter,
            Vector3 torusCenter,
            float baseY,
            float preCharge,
            float ignition,
            float fieldScale,
            float empFlicker,
            bool frontPass)
        {
            float alpha = Mathf.Lerp(0.14f, 1.0f, preCharge * 0.55f + ignition * 0.45f) * empFlicker;
            if (alpha <= 0.01f)
            {
                return;
            }

            float y = frontPass ? baseY + 0.116f : baseY + 0.064f;
            float baseRx = 1.62f * fieldScale;
            float baseRz = 1.12f * fieldScale;
            float jitter = empDisruption * 0.055f;

            // --- 1. Stacked Razor-Thin Cyan Magnetic Wire Rings (11 delicate cage latitudes) ---
            bufVerts.Clear();
            bufUvs.Clear();
            bufTris.Clear();

            if (!frontPass)
            {
                AppendHelicalTorusRibbon(
                    torusCenter, y - 0.001f,
                    majorR: 0.85f * fieldScale,
                    tubeR: 0.22f * fieldScale,
                    winding: 3f,
                    phase: orbitPhase * 1.1f,
                    halfWidth: 0.013f,
                    segments: 68,
                    jitter: jitter);
            }

            for (int r = 0; r < CageRings.Length; r++)
            {
                CageRingSpec spec = CageRings[r];
                if (spec.isWhite)
                {
                    continue;
                }
                Vector3 ringCenter = new Vector3(cageCenter.x, y, cageCenter.z + spec.zOffset * fieldScale);
                AppendFineCageRingHalf(
                    ringCenter, y,
                    rx: baseRx * spec.radiusScale,
                    rz: baseRz * spec.radiusScale,
                    tiltDeg: spec.tiltDeg,
                    halfWidth: 0.0085f,
                    frontPass: frontPass,
                    jitter: jitter,
                    ringIndex: r);
            }

            Color cyanWireCol = Color.Lerp(
                new Color(0.36f, 0.88f, 1.00f, 0.28f * alpha),
                new Color(0.68f, 0.48f, 1.00f, 0.42f * alpha),
                Mathf.Max(empDisruption * 0.65f, synthesisCharge * 0.55f));
            FlushRibbonMesh(frontPass ? meshCageFrontCyan : meshCageBackCyan, matBeamStrip, cyanWireCol);

            // --- 2. Stacked Razor-Thin Pure White-Cyan Highlight Wires ---
            bufVerts.Clear();
            bufUvs.Clear();
            bufTris.Clear();

            for (int r = 0; r < CageRings.Length; r++)
            {
                CageRingSpec spec = CageRings[r];
                if (!spec.isWhite)
                {
                    continue;
                }
                Vector3 ringCenter = new Vector3(cageCenter.x, y + 0.001f, cageCenter.z + spec.zOffset * fieldScale);
                AppendFineCageRingHalf(
                    ringCenter, y + 0.001f,
                    rx: baseRx * spec.radiusScale,
                    rz: baseRz * spec.radiusScale,
                    tiltDeg: spec.tiltDeg,
                    halfWidth: 0.0072f,
                    frontPass: frontPass,
                    jitter: jitter,
                    ringIndex: r);
            }

            FlushRibbonMesh(
                frontPass ? meshCageFrontWhite : meshCageBackWhite,
                matBeamStrip,
                new Color(0.84f, 0.96f, 1.00f, 0.34f * alpha));

            // --- 3. Racing Orbital Glints along the Fine Cage Wires ---
            bufVerts.Clear();
            bufUvs.Clear();
            bufTris.Clear();

            for (int r = 0; r < CageRings.Length; r++)
            {
                CageRingSpec spec = CageRings[r];
                Vector3 ringCenter = new Vector3(cageCenter.x, y + 0.002f, cageCenter.z + spec.zOffset * fieldScale);
                float startPhi = orbitPhase * spec.speedMult + r * 1.73f;
                AppendTiltedOrbitArcs(
                    ringCenter, y + 0.002f,
                    rx: baseRx * spec.radiusScale,
                    rz: baseRz * spec.radiusScale,
                    tiltDeg: spec.tiltDeg,
                    phase: startPhi,
                    arcCount: 2,
                    arcSpanRad: 0.44f,
                    halfWidth: 0.014f,
                    frontPass: frontPass,
                    jitter: jitter * 0.6f);
            }

            FlushRibbonMesh(
                frontPass ? meshGlintsFront : meshGlintsBack,
                matBeamStrip,
                new Color(0.88f, 0.98f, 1.00f, 0.48f * alpha));
        }

        private void AppendFineCageRingHalf(
            Vector3 center,
            float y,
            float rx,
            float rz,
            float tiltDeg,
            float halfWidth,
            bool frontPass,
            float jitter,
            int ringIndex)
        {
            float tiltRad = tiltDeg * Mathf.Deg2Rad;
            float cosT = Mathf.Cos(tiltRad);
            float sinT = Mathf.Sin(tiltRad);

            // Front half: phi in [-pi, 0] (sin <= 0, south/camera side, in front of pillars)
            // Back half:  phi in [0, pi]  (sin >= 0, north/far side, behind pillars)
            float startPhi = frontPass ? -Mathf.PI : 0f;
            float endPhi = frontPass ? 0f : Mathf.PI;
            const int steps = 28;

            Vector3 prev = Vector3.zero;
            for (int i = 0; i <= steps; i++)
            {
                float frac = (float)i / steps;
                float phi = Mathf.Lerp(startPhi, endPhi, frac);
                float lx = Mathf.Cos(phi) * rx;
                float lz = Mathf.Sin(phi) * rz;
                float rotX = lx * cosT - lz * sinT;
                float rotZ = lx * sinT + lz * cosT;

                float j = jitter > 0.001f ? (Hash01(arcSeed + ringIndex * 73 + i * 17) - 0.5f) * 2f * jitter : 0f;
                Vector3 cur = new Vector3(center.x + rotX + j, y, center.z + rotZ + j * 0.6f);

                if (i > 0)
                {
                    AddSegmentQuad(prev, cur, halfWidth, y);
                }
                prev = cur;
            }
        }

        private void AppendHelicalTorusRibbon(
            Vector3 center,
            float y,
            float majorR,
            float tubeR,
            float winding,
            float phase,
            float halfWidth,
            int segments,
            float jitter)
        {
            Vector3 prev = Vector3.zero;
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                float phi = t * Mathf.PI * 2f;
                float theta = phi * winding + phase;

                float rLocal = majorR + tubeR * Mathf.Cos(theta);
                float lx = rLocal * Mathf.Cos(phi);
                float lzFlat = rLocal * Mathf.Sin(phi);
                float lyUp = tubeR * Mathf.Sin(theta);

                float j = jitter > 0.001f ? (Hash01(arcSeed + i * 31) - 0.5f) * 2f * jitter : 0f;
                Vector3 cur = new Vector3(
                    center.x + lx + j,
                    y,
                    center.z + lzFlat * 0.80f + lyUp * 0.48f + j * 0.7f);

                if (i > 0)
                {
                    AddSegmentQuad(prev, cur, halfWidth, y);
                }
                prev = cur;
            }
        }

        private void AppendTiltedOrbitArcs(
            Vector3 center,
            float y,
            float rx,
            float rz,
            float tiltDeg,
            float phase,
            int arcCount,
            float arcSpanRad,
            float halfWidth,
            bool frontPass,
            float jitter)
        {
            float tiltRad = tiltDeg * Mathf.Deg2Rad;
            float cosT = Mathf.Cos(tiltRad);
            float sinT = Mathf.Sin(tiltRad);
            const int stepsPerArc = 14;

            for (int a = 0; a < arcCount; a++)
            {
                float startPhi = phase + a * (Mathf.PI * 2f / arcCount);
                bool hasPrev = false;
                Vector3 prev = Vector3.zero;

                for (int i = 0; i <= stepsPerArc; i++)
                {
                    float frac = (float)i / stepsPerArc;
                    float phi = startPhi + frac * arcSpanRad;
                    float sinPhi = Mathf.Sin(phi);

                    bool inThisPass = frontPass ? (sinPhi <= 0.05f) : (sinPhi >= -0.05f);
                    if (!inThisPass)
                    {
                        hasPrev = false;
                        continue;
                    }

                    float lx = Mathf.Cos(phi) * rx;
                    float lz = sinPhi * rz;
                    float rotX = lx * cosT - lz * sinT;
                    float rotZ = lx * sinT + lz * cosT;

                    float j = jitter > 0.001f ? (Hash01(arcSeed + a * 101 + i * 19) - 0.5f) * 2f * jitter : 0f;
                    Vector3 cur = new Vector3(center.x + rotX + j, y, center.z + rotZ + j * 0.7f);

                    float taper = Mathf.Sin(frac * Mathf.PI);
                    float w = halfWidth * (0.25f + 0.95f * taper);

                    if (hasPrev)
                    {
                        AddSegmentQuad(prev, cur, w, y);
                    }
                    prev = cur;
                    hasPrev = true;
                }
            }
        }

        private void DrawFrontPillarReflections(
            Vector3 spriteCenter,
            Vector2 drawSize,
            float y,
            float ignition,
            float empFlicker)
        {
            // Keep pillar reflections subtle and narrow so metallic pillar silhouettes stay crisp
            float alpha = 0.16f * ignition * empFlicker;
            if (alpha <= 0.01f)
            {
                return;
            }

            float pulse = 0.88f + 0.12f * Mathf.Sin(animTime * 10.5f);
            Color bounceCol = Color.Lerp(
                new Color(0.16f, 0.78f, 1.00f, alpha * pulse),
                new Color(0.58f, 0.42f, 1.00f, alpha * pulse),
                synthesisCharge * 0.5f);

            for (int i = 0; i < FrontPillarBounceUVs.Length; i++)
            {
                Vector3 pos = SpriteUVToWorld(spriteCenter, drawSize, FrontPillarBounceUVs[i], y);
                float w = i == 1 ? 0.22f : 0.18f;
                float h = i == 1 ? 1.05f : 1.25f;
                DrawQuadGlow(pos, w, h, 0f, matGlowDisc, bounceCol);
            }
        }

        private void DrawPillarArcsAndBeams(
            Vector3 spriteCenter,
            Vector2 drawSize,
            Vector3 torusCenter,
            float y,
            float p,
            float ignition,
            float empFlicker,
            bool frontPass)
        {
            Vector2[] starts = frontPass ? FrontEmitterStartUVs : BackEmitterStartUVs;
            Vector2[] targets = frontPass ? FrontEmitterTargetUVs : BackEmitterTargetUVs;
            float baseAlpha = Mathf.Lerp(0.18f, 1.0f, ignition) * empFlicker;

            // 1. Subtle pillar-to-torus magnetic beams & restrained crackling arcs
            bufVerts.Clear();
            bufUvs.Clear();
            bufTris.Clear();

            for (int i = 0; i < starts.Length; i++)
            {
                Vector3 a = SpriteUVToWorld(spriteCenter, drawSize, starts[i], y);
                Vector3 b = SpriteUVToWorld(spriteCenter, drawSize, targets[i], y);

                float wander = Mathf.Sin(animTime * (5.2f + i * 1.1f) + i * 2.1f) * 0.07f;
                b.x += wander;
                b.z += Mathf.Cos(animTime * (4.4f + i * 0.9f)) * 0.05f;

                AddSegmentQuad(a, b, 0.014f + 0.005f * Mathf.Sin(animTime * 14f + i), y);

                float arcRoll = Hash01(arcSeed + (frontPass ? 300 : 700) + i * 53);
                float arcChance = Mathf.Lerp(0.32f, 0.62f, Mathf.Max(ignition * 0.55f, empDisruption));
                if (arcRoll < arcChance)
                {
                    AppendLightningBolt(
                        a, b, y + 0.001f,
                        segments: 6,
                        displacement: 0.09f + empDisruption * 0.08f,
                        halfWidth: 0.014f,
                        seed: arcSeed + i * 97 + (frontPass ? 11 : 29));
                }

                float slitPulse = 0.72f + 0.28f * Mathf.Sin(animTime * 9.5f + i * 1.7f);
                DrawQuadGlow(
                    new Vector3(a.x, y + 0.002f, a.z),
                    0.18f, 0.24f, 0f,
                    matGlowDisc,
                    new Color(0.42f, 0.94f, 1.00f, 0.30f * baseAlpha * slitPulse));
            }

            if (!frontPass && p > 0.30f)
            {
                for (int k = 0; k < 2; k++)
                {
                    float a0 = Hash01(arcSeed + 2100 + k * 79) * Mathf.PI * 2f;
                    float a1 = a0 + 0.65f + Hash01(arcSeed + 2200 + k * 53) * 0.70f;
                    Vector3 p0 = TorusPoint(torusCenter, a0, 0.64f, y + 0.002f);
                    Vector3 p1 = TorusPoint(torusCenter, a1, 0.66f, y + 0.002f);
                    AppendLightningBolt(p0, p1, y + 0.002f, 6, 0.10f, 0.014f, arcSeed + 2400 + k * 37);
                }
            }

            FlushRibbonMesh(frontPass ? meshArcsFront : meshArcsBack, matBeamStrip, new Color(0.48f, 0.92f, 1.00f, 0.46f * baseAlpha));

            // 2. Front pass: razor-thin crisp white-cyan arcs climbing front pillar inner edges & torus rim
            if (frontPass && p > 0.28f)
            {
                bufVerts.Clear();
                bufUvs.Clear();
                bufTris.Clear();

                for (int side = 0; side < 2; side++)
                {
                    float uCol = side == 0 ? 0.398f : 0.602f;
                    Vector3 bot = SpriteUVToWorld(spriteCenter, drawSize, new Vector2(uCol, 0.500f), y + 0.002f);
                    Vector3 top = SpriteUVToWorld(spriteCenter, drawSize, new Vector2(uCol, 0.725f), y + 0.002f);
                    if (Hash01(arcSeed + 3100 + side * 47) < 0.52f + empDisruption * 0.35f)
                    {
                        AppendLightningBolt(bot, top, y + 0.002f, 7, 0.065f, 0.012f, arcSeed + 3200 + side * 67);
                    }
                }

                for (int k = 0; k < 2; k++)
                {
                    float frontAng = -Mathf.PI * 0.88f + (Hash01(arcSeed + k * 131) * Mathf.PI * 0.76f);
                    float span = 0.42f + Hash01(arcSeed + k * 173) * 0.34f;
                    Vector3 p0 = TorusPoint(torusCenter, frontAng, 0.82f, y + 0.002f);
                    Vector3 p1 = TorusPoint(torusCenter, frontAng + span, 0.84f, y + 0.002f);
                    AppendLightningBolt(p0, p1, y + 0.002f, 5, 0.075f, 0.013f, arcSeed + 900 + k * 41);
                }

                FlushRibbonMesh(meshArcsWhiteCore, matBeamStrip, new Color(0.88f, 0.98f, 1.00f, 0.56f * baseAlpha));

                // 3. Secondary Violet corona arcs (mostly subtle, intensifies on EMP & steel synthesis)
                bufVerts.Clear();
                bufUvs.Clear();
                bufTris.Clear();

                for (int i = 0; i < starts.Length; i++)
                {
                    float roll = Hash01(arcSeed + 1200 + i * 71);
                    if (roll < 0.24f + empDisruption * 0.58f + synthesisCharge * 0.38f)
                    {
                        Vector3 a = SpriteUVToWorld(spriteCenter, drawSize, starts[i], y + 0.003f);
                        Vector3 b = SpriteUVToWorld(spriteCenter, drawSize, targets[i], y + 0.003f);
                        AppendLightningBolt(
                            a, b, y + 0.003f,
                            segments: 7,
                            displacement: 0.13f + empDisruption * 0.10f,
                            halfWidth: 0.012f,
                            seed: arcSeed + 1500 + i * 61);
                    }
                }

                FlushRibbonMesh(
                    meshArcsViolet,
                    matBeamStrip,
                    new Color(0.72f, 0.38f, 1.00f, (0.34f + 0.30f * empDisruption + 0.24f * synthesisCharge) * baseAlpha));
            }
        }

        private void AppendLightningBolt(
            Vector3 start,
            Vector3 end,
            float y,
            int segments,
            float displacement,
            float halfWidth,
            int seed)
        {
            Vector3 delta = end - start;
            Vector3 perp = new Vector3(-delta.z, 0f, delta.x);
            float len = perp.magnitude;
            if (len < 0.001f)
            {
                return;
            }
            perp /= len;

            Vector3 prev = start;
            for (int i = 1; i <= segments; i++)
            {
                float t = (float)i / segments;
                Vector3 pt = Vector3.Lerp(start, end, t);
                if (i < segments)
                {
                    float envelope = Mathf.Sin(t * Mathf.PI);
                    float offset = (Hash01(seed + i * 29) - 0.5f) * 2f * displacement * envelope;
                    pt += perp * offset;
                }
                pt.y = y;
                AddSegmentQuad(prev, pt, halfWidth, y);
                prev = pt;
            }
        }

        private void DrawConfinementMotes(
            Vector3 cageCenter,
            float y,
            float ignition,
            float fieldScale,
            float empFlicker)
        {
            float baseAlpha = Mathf.Clamp01(ignition * 1.15f) * empFlicker;
            if (baseAlpha <= 0.01f)
            {
                return;
            }

            for (int i = 0; i < MaxMotes; i++)
            {
                if (!motes[i].active)
                {
                    continue;
                }

                ref ConfinementMote m = ref motes[i];
                float lifeFrac = m.age / Mathf.Max(0.01f, m.lifetime);
                float fade = Mathf.Sin(Mathf.Clamp01(lifeFrac) * Mathf.PI);
                float a = fade * baseAlpha;
                if (a <= 0.01f)
                {
                    continue;
                }

                float r = m.radius * fieldScale;
                Vector3 pos = new Vector3(
                    cageCenter.x + Mathf.Cos(m.angle) * r,
                    y,
                    cageCenter.z + Mathf.Sin(m.angle) * (r * 0.78f) + m.zOffset * fieldScale);

                Color col = m.colorTier == 0
                    ? new Color(0.92f, 0.98f, 1.00f, a * 0.65f)
                    : (m.colorTier == 1
                        ? new Color(0.28f, 0.90f, 1.00f, a * 0.58f)
                        : new Color(0.72f, 0.42f, 1.00f, a * 0.52f));

                if (m.isEscaper)
                {
                    float cosA = Mathf.Cos(m.angle);
                    float sinA = Mathf.Sin(m.angle);
                    float vx = m.vRadial * cosA - r * m.vAngular * sinA;
                    float vz = (m.vRadial * sinA + r * m.vAngular * cosA) * 0.78f + m.vZ;
                    float rotDeg = -Mathf.Atan2(vz, vx) * Mathf.Rad2Deg;
                    DrawQuadGlow(pos, m.size * 2.0f, m.size * 0.68f, rotDeg, matGlowDisc, col);
                }
                else
                {
                    DrawQuadGlow(pos, m.size, m.size, 0f, matGlowDisc, col);
                }

                if (m.wallFlash > 0.02f)
                {
                    Color flashCol = empDisruption > 0.3f
                        ? new Color(0.84f, 0.52f, 1.00f, m.wallFlash * baseAlpha * 0.52f)
                        : new Color(0.78f, 0.96f, 1.00f, m.wallFlash * baseAlpha * 0.52f);
                    float fs = 0.18f * m.wallFlash + 0.05f;
                    DrawQuadGlow(new Vector3(pos.x, y + 0.002f, pos.z), fs, fs, 0f, matGlowDisc, flashCol);
                }
            }
        }

        private void DrawSphericalContainmentShield(
            Vector3 shieldCenter,
            float y,
            float p,
            float ignition,
            float fieldScale,
            float empFlicker)
        {
            if (matShieldDome == null)
            {
                return;
            }

            // Alpha-blended crystal-clear optical glass sphere (ShaderDatabase.Mote) so the reactor silhouette stays 100% sharp!
            float shieldFade = SmoothStep(0.14f, 0.68f, p);
            float alpha = shieldFade * (0.36f + 0.08f * ignition) * empFlicker;
            if (alpha <= 0.01f)
            {
                return;
            }

            float breath = 1f + 0.008f * Mathf.Sin(animTime * 3.1f);
            float startupExpand = Mathf.Lerp(0.84f, 1.0f, SmoothStep(0.14f, 0.55f, p));
            float diamX = 4.20f * startupExpand * fieldScale * breath;
            float diamZ = 4.08f * startupExpand * fieldScale * breath;

            Color shieldCol = Color.Lerp(
                new Color(0.58f, 0.94f, 1.00f, alpha),
                new Color(0.78f, 0.60f, 1.00f, Mathf.Clamp01(alpha * 1.25f)),
                Mathf.Max(synthesisCharge * 0.65f, empDisruption * 0.55f));

            DrawEllipticalGlow(
                new Vector3(shieldCenter.x, y, shieldCenter.z),
                diamX, diamZ,
                spinAngleDeg: Mathf.Sin(animTime * 0.35f) * 5f,
                matShieldDome,
                shieldCol);
        }

        private void DrawBasePylonsAndSideWings(
            Vector3 spriteCenter,
            Vector2 drawSize,
            Vector3 torusCenter,
            float y,
            float p,
            float empFlicker)
        {
            float fuelPct = GetFuelPercent();
            bool lowFuel = fuelPct < 0.15f && p > 0.1f;

            // --- 1. Four Corner Base Pylons (tasteful breathing glowing caps, NO corner lightning!) ---
            for (int i = 0; i < CornerPylonUVs.Length; i++)
            {
                float wakeStart = i * 0.055f;
                float pylonWake = SmoothStep(wakeStart, wakeStart + 0.14f, p);
                if (pylonWake <= 0.01f)
                {
                    continue;
                }

                Vector3 pos = SpriteUVToWorld(spriteCenter, drawSize, CornerPylonUVs[i], y);
                float phase = animTime * (3.4f + p * 2.8f) + i * (Mathf.PI * 0.5f);
                float pulse = 0.72f + 0.28f * Mathf.Sin(phase);
                float alpha = pylonWake * pulse * empFlicker * (1f + synthesisCharge * 0.30f);

                Color outerCol = lowFuel
                    ? Color.Lerp(new Color(0.18f, 0.84f, 1.0f, 0.34f * alpha), new Color(1.0f, 0.62f, 0.16f, 0.42f * alpha), 0.5f + 0.5f * Mathf.Sin(animTime * 5f))
                    : Color.Lerp(new Color(0.14f, 0.85f, 1.0f, 0.34f * alpha), new Color(0.68f, 0.42f, 1.0f, 0.42f * alpha), synthesisCharge * 0.65f);

                DrawQuadGlow(pos, 0.52f * (0.92f + 0.10f * pulse), 0.52f * (0.92f + 0.10f * pulse), 0f, matGlowDisc, outerCol);
                DrawQuadGlow(
                    new Vector3(pos.x, y + 0.002f, pos.z),
                    0.22f, 0.22f, 0f,
                    matGlowDisc,
                    new Color(0.86f, 0.98f, 1.00f, 0.48f * alpha));

                if (p > 0.35f)
                {
                    float travel = (animTime * 0.95f + i * 0.25f) % 1f;
                    Vector3 conduitPos = Vector3.Lerp(pos, torusCenter, travel * 0.52f);
                    conduitPos.y = y + 0.001f;
                    float beadAlpha = Mathf.Sin(travel * Mathf.PI) * 0.26f * pylonWake * empFlicker;
                    DrawQuadGlow(conduitPos, 0.14f, 0.14f, 0f, matGlowDisc, new Color(0.40f, 0.92f, 1.00f, beadAlpha));
                }
            }

            // --- 2. Eight Side-Wing Modules (4 left + 4 right polyphase breathing wave) ---
            for (int i = 0; i < SideWingUVs.Length; i++)
            {
                int row = i / 2;
                float wakeStart = row * 0.06f;
                float wingWake = SmoothStep(wakeStart, wakeStart + 0.12f, p);
                if (wingWake <= 0.01f)
                {
                    continue;
                }

                Vector3 pos = SpriteUVToWorld(spriteCenter, drawSize, SideWingUVs[i], y);
                float wave = 0.5f + 0.5f * Mathf.Sin(animTime * (4.0f + p * 4.2f) - row * 1.15f);
                float alpha = wingWake * (0.16f + 0.38f * wave) * empFlicker;

                Color wingCol = lowFuel
                    ? new Color(1.0f, 0.68f, 0.22f, alpha * 0.82f)
                    : new Color(0.24f, 0.92f, 1.00f, alpha * 0.82f);

                DrawQuadGlow(pos, 0.22f, 0.34f, 0f, matGlowDisc, wingCol);
            }
        }

        private void DrawShockwaveAndFlash(Vector3 torusCenter, float y)
        {
            if (lockFlashIntensity > 0.01f)
            {
                Color flashCol = shockwaveIsSynthesis
                    ? new Color(0.82f, 0.64f, 1.00f, lockFlashIntensity * 0.38f)
                    : new Color(0.72f, 0.96f, 1.00f, lockFlashIntensity * 0.36f);
                float sz = Mathf.Lerp(2.2f, 3.5f, 1f - Mathf.Clamp01(lockFlashIntensity));
                DrawQuadGlow(new Vector3(torusCenter.x, y, torusCenter.z), sz, sz * 0.88f, 0f, matGlowDisc, flashCol);
            }

            if (shockwaveProgress < 0.999f)
            {
                float t = shockwaveProgress;
                float easeOut = 1f - (1f - t) * (1f - t);
                float diameter = Mathf.Lerp(1.8f, 5.2f, easeOut);
                float alpha = (1f - t) * (1f - t) * 0.55f;

                Color ringCol = shockwaveIsSynthesis
                    ? new Color(0.74f, 0.50f, 1.00f, alpha)
                    : new Color(0.42f, 0.94f, 1.00f, alpha);

                DrawQuadGlow(
                    new Vector3(torusCenter.x, y + 0.002f, torusCenter.z),
                    diameter, diameter * 0.88f, 0f,
                    matShockRing, ringCol);
            }
        }

        private void AddSegmentQuad(Vector3 a, Vector3 b, float halfWidth, float y)
        {
            Vector3 dir = b - a;
            dir.y = 0f;
            float len = dir.magnitude;
            if (len < 0.0005f)
            {
                return;
            }
            Vector3 perp = new Vector3(-dir.z / len, 0f, dir.x / len) * halfWidth;

            int v0 = bufVerts.Count;
            bufVerts.Add(new Vector3(a.x - perp.x, y, a.z - perp.z));
            bufVerts.Add(new Vector3(a.x + perp.x, y, a.z + perp.z));
            bufVerts.Add(new Vector3(b.x + perp.x, y, b.z + perp.z));
            bufVerts.Add(new Vector3(b.x - perp.x, y, b.z - perp.z));

            bufUvs.Add(new Vector2(0f, 0f));
            bufUvs.Add(new Vector2(0f, 1f));
            bufUvs.Add(new Vector2(1f, 1f));
            bufUvs.Add(new Vector2(1f, 0f));

            bufTris.Add(v0);
            bufTris.Add(v0 + 1);
            bufTris.Add(v0 + 2);
            bufTris.Add(v0);
            bufTris.Add(v0 + 2);
            bufTris.Add(v0 + 3);
        }

        private void FlushRibbonMesh(Mesh mesh, Material mat, Color color)
        {
            if (mesh == null || mat == null || bufVerts.Count == 0)
            {
                return;
            }

            mesh.Clear(false);
            mesh.SetVertices(bufVerts);
            mesh.SetUVs(0, bufUvs);
            mesh.SetTriangles(bufTris, 0);
            mesh.RecalculateBounds();

            mpb.Clear();
            mpb.SetColor(ShaderPropertyIDs.Color, color);
            Graphics.DrawMesh(mesh, Matrix4x4.identity, mat, 0, null, 0, mpb);
        }

        private void DrawFullSpriteSolid(Vector3 spriteCenter, Vector2 drawSize, float y, Material mat)
        {
            if (mat == null)
            {
                return;
            }
            Matrix4x4 matrix = Matrix4x4.TRS(
                new Vector3(spriteCenter.x, y, spriteCenter.z),
                Quaternion.identity,
                new Vector3(drawSize.x, 1f, drawSize.y));
            Graphics.DrawMesh(MeshPool.plane10, matrix, mat, 0);
        }

        private void DrawEllipticalGlow(Vector3 pos, float ellipseX, float ellipseZ, float spinAngleDeg, Material mat, Color color)
        {
            if (mat == null || color.a <= 0.004f)
            {
                return;
            }

            mpb.Clear();
            mpb.SetColor(ShaderPropertyIDs.Color, color);
            Matrix4x4 matrix =
                Matrix4x4.Translate(pos)
                * Matrix4x4.Scale(new Vector3(ellipseX, 1f, ellipseZ))
                * Matrix4x4.Rotate(Quaternion.AngleAxis(spinAngleDeg, Vector3.up));
            Graphics.DrawMesh(MeshPool.plane10, matrix, mat, 0, null, 0, mpb);
        }

        private void DrawQuadGlow(Vector3 pos, float scaleX, float scaleZ, float angleDeg, Material mat, Color color)
        {
            if (mat == null || color.a <= 0.004f)
            {
                return;
            }

            mpb.Clear();
            mpb.SetColor(ShaderPropertyIDs.Color, color);
            Matrix4x4 matrix = Matrix4x4.TRS(
                pos,
                Quaternion.AngleAxis(angleDeg, Vector3.up),
                new Vector3(scaleX, 1f, scaleZ));
            Graphics.DrawMesh(MeshPool.plane10, matrix, mat, 0, null, 0, mpb);
        }

        private static Vector3 SpriteUVToWorld(Vector3 spriteCenter, Vector2 drawSize, Vector2 uvBottom, float y)
        {
            return new Vector3(
                spriteCenter.x + (uvBottom.x - 0.5f) * drawSize.x,
                y,
                spriteCenter.z + (uvBottom.y - 0.5f) * drawSize.y);
        }

        private static Vector3 TorusPoint(Vector3 center, float angleRad, float radiusX, float y)
        {
            return new Vector3(
                center.x + Mathf.Cos(angleRad) * radiusX,
                y,
                center.z + Mathf.Sin(angleRad) * (radiusX * 0.86f));
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(0.0001f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static float Hash01(int seed)
        {
            uint n = (uint)seed;
            n = (n ^ 61u) ^ (n >> 16);
            n *= 9u;
            n ^= n >> 4;
            n *= 0x27d4eb2du;
            n ^= n >> 15;
            return (n & 0x00FFFFFFu) / 16777215f;
        }

        private void EnsureMaterialsAndMeshes()
        {
            if (!sharedMaterialsReady)
            {
                matVortexCore = MaterialPool.MatFrom(VortexCoreTexPath, ShaderDatabase.MoteGlow);
                matVortexShear = MaterialPool.MatFrom(VortexShearTexPath, ShaderDatabase.MoteGlow);
                // Use alpha-blended Mote shader for the spherical shield so it stays optical-glass clear instead of additive glare
                matShieldDome = MaterialPool.MatFrom(ShieldDomeTexPath, ShaderDatabase.Mote);
                matEnergyWisp = MaterialPool.MatFrom(EnergyWispTexPath, ShaderDatabase.MoteGlow);
                matGlowDisc = MaterialPool.MatFrom(GlowDiscTexPath, ShaderDatabase.MoteGlow);
                matBeamStrip = MaterialPool.MatFrom(BeamStripTexPath, ShaderDatabase.MoteGlow);
                matShockRing = MaterialPool.MatFrom(ShockRingTexPath, ShaderDatabase.MoteGlow);
                sharedMaterialsReady = true;
            }

            if (cachedActivePath != Props.activeTexPath)
            {
                cachedActivePath = Props.activeTexPath;
                matActiveOpaque = string.IsNullOrEmpty(cachedActivePath)
                    ? null
                    : MaterialPool.MatFrom(cachedActivePath, ShaderDatabase.Cutout);
                matActiveFade = string.IsNullOrEmpty(cachedActivePath)
                    ? null
                    : MaterialPool.MatFrom(cachedActivePath, ShaderDatabase.Transparent);
            }

            if (cachedForegroundPath != Props.foregroundTexPath)
            {
                cachedForegroundPath = Props.foregroundTexPath;
                matForeground = string.IsNullOrEmpty(cachedForegroundPath)
                    ? null
                    : MaterialPool.MatFrom(cachedForegroundPath, ShaderDatabase.Transparent);
            }

            if (meshCageBackCyan == null)
            {
                meshCageBackCyan = CreateDynamicMesh("GR_FusionCageBackCyan");
                meshCageBackWhite = CreateDynamicMesh("GR_FusionCageBackWhite");
                meshCageFrontCyan = CreateDynamicMesh("GR_FusionCageFrontCyan");
                meshCageFrontWhite = CreateDynamicMesh("GR_FusionCageFrontWhite");
                meshGlintsBack = CreateDynamicMesh("GR_FusionGlintsBack");
                meshGlintsFront = CreateDynamicMesh("GR_FusionGlintsFront");
                meshArcsBack = CreateDynamicMesh("GR_FusionArcsBack");
                meshArcsFront = CreateDynamicMesh("GR_FusionArcsFront");
                meshArcsWhiteCore = CreateDynamicMesh("GR_FusionArcsWhiteCore");
                meshArcsViolet = CreateDynamicMesh("GR_FusionArcsViolet");
            }
        }

        private static Mesh CreateDynamicMesh(string name)
        {
            Mesh m = new Mesh { name = name };
            m.MarkDynamic();
            return m;
        }

        private void DestroyDynamicMeshes()
        {
            DestroyMeshSafe(ref meshCageBackCyan);
            DestroyMeshSafe(ref meshCageBackWhite);
            DestroyMeshSafe(ref meshCageFrontCyan);
            DestroyMeshSafe(ref meshCageFrontWhite);
            DestroyMeshSafe(ref meshGlintsBack);
            DestroyMeshSafe(ref meshGlintsFront);
            DestroyMeshSafe(ref meshArcsBack);
            DestroyMeshSafe(ref meshArcsFront);
            DestroyMeshSafe(ref meshArcsWhiteCore);
            DestroyMeshSafe(ref meshArcsViolet);
        }

        private static void DestroyMeshSafe(ref Mesh mesh)
        {
            if (mesh != null)
            {
                UnityEngine.Object.Destroy(mesh);
                mesh = null;
            }
        }
    }
}
