using Verse;

namespace SD.GrayRace.Comps
{
    public class CompProperties_FusionReactorVFX : CompProperties
    {
        public float startupDurationSeconds = 8.0f;
        public float shutdownDurationSeconds = 2.4f;

        /// <summary>
        /// Blue running reactor texture blended in smoothly over the red idle base graphicData.
        /// </summary>
        public string activeTexPath = "Things/Building/Misc/Gray_HeavyFusionReactor";

        /// <summary>
        /// Foreground occlusion mask (3 front pillars + inner central core column).
        /// </summary>
        public string foregroundTexPath = "Things/Building/Misc/Gray_HeavyFusionReactor_Foreground";

        public SoundDef startupSound;
        public SoundDef synthesisSound;

        public CompProperties_FusionReactorVFX()
        {
            compClass = typeof(CompFusionReactorVFX);
        }
    }
}
