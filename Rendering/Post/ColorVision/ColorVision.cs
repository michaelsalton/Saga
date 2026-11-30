namespace Saga.Rendering
{
    // the settings stepper's index, so this order is the order of its options
    public enum ColorVisionMode { Off, Protanopia, Deuteranopia, Tritanopia }

    // set by the Display settings; read by ColorVisionPass every frame
    public static class ColorVision
    {
        // Off skips the pass entirely, so players who don't use it pay nothing
        public static ColorVisionMode Mode { get; set; }
        // 0..1 between the untouched image and the full correction
        public static float Strength { get; set; } = 1f;
    }
}
