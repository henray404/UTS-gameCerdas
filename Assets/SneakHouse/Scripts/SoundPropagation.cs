namespace SneakHouse
{
    // Shared by AI hearing (SenseRules.WallMuffle, used by GuardBrain.Hear) and audio playback
    // (AudioRules.WallHearingFactor): "it can hear me through this wall" and "I can hear it through this wall"
    // shrink a range by the same factor. Pure, no UnityEngine, so both rule tests compile it.
    public static class SoundPropagation
    {
        public const float WallFactor = .6f;
    }
}
