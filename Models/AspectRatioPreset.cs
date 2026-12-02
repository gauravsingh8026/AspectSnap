namespace AspectSnap.Models;

public sealed record AspectRatioPreset(string Label, double WidthRatio, double HeightRatio, string Description)
{
    public double Ratio => WidthRatio / HeightRatio;

    public AspectRatioPreset Swapped() =>
        new($"{HeightRatio:0.##}:{WidthRatio:0.##}", HeightRatio, WidthRatio, $"{Description} (Swapped)");

    public static IReadOnlyList<AspectRatioPreset> Defaults { get; } =
    [
        new("1:1", 1, 1, "Square (Instagram / Avatars)"),
        new("4:5", 4, 5, "Portrait (Social Feed)"),
        new("4:3", 4, 3, "Classic (4:3)"),
        new("3:2", 3, 2, "Photo (3:2)"),
        new("16:9", 16, 9, "Widescreen (HD / YouTube)"),
        new("9:16", 9, 16, "Vertical (Shorts / Reels)"),
        new("21:9", 21, 9, "Ultrawide (Cinema)")
    ];
}
