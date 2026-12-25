using System;

namespace Craftory.Simulation;

/*
 * Selectable headgear mesh variants for the player character avatar.
 */
public enum HatStyle : byte
{
    Hardhat = 0,
    HeadlampCap = 1,
    WelderVisor = 2,
    None = 3,
    VorpAntennae = 4
}

/*
 * Mutable cosmetic customization state for the player avatar (fur, hat, eyes, safety vest).
 * Persisted in CraftorySaveData and read by the player character renderer.
 */
public sealed class PlayerAppearance
{
    public static readonly string[] FurNames =
    {
        "SNOW WHITE",
        "ORANGE TABBY",
        "CHARCOAL",
        "CREAM",
        "SLATE BLUE",
        "GINGER"
    };

    public static readonly string[] HatColorNames =
    {
        "SAFETY ORANGE",
        "CAUTION YELLOW",
        "INDUSTRIAL TEAL",
        "CRIMSON",
        "TITANIUM"
    };

    public static readonly string[] EyeColorNames =
    {
        "INK BLACK",
        "EMERALD",
        "AMBER",
        "CYAN"
    };

    public int FurColorIndex { get; set; }
    public int HatColorIndex { get; set; }
    public int EyeColorIndex { get; set; }
    public HatStyle Hat { get; set; } = HatStyle.Hardhat;
    public bool HasSafetyVest { get; set; }

    public string FurLabel => FurNames[Math.Clamp(FurColorIndex, 0, FurNames.Length - 1)];
    public string HatColorLabel => HatColorNames[Math.Clamp(HatColorIndex, 0, HatColorNames.Length - 1)];
    public string EyeLabel => EyeColorNames[Math.Clamp(EyeColorIndex, 0, EyeColorNames.Length - 1)];
    public string HatStyleLabel => Hat switch
    {
        HatStyle.Hardhat => "HARDHAT",
        HatStyle.HeadlampCap => "HEADLAMP",
        HatStyle.WelderVisor => "WELDER",
        HatStyle.VorpAntennae => "VORP",
        _ => "NONE"
    };

    /*
     * Advances fur color index to the next preset, wrapping around the palette.
     */
    public void CycleFur() => FurColorIndex = (FurColorIndex + 1) % FurNames.Length;
    /*
     * Advances hat color index to the next preset, wrapping around the palette.
     */
    public void CycleHatColor() => HatColorIndex = (HatColorIndex + 1) % HatColorNames.Length;
    /*
     * Advances eye color index to the next preset, wrapping around the palette.
     */
    public void CycleEyes() => EyeColorIndex = (EyeColorIndex + 1) % EyeColorNames.Length;
    /*
     * Cycles through the 5 HatStyle enum values (Hardhat -> HeadlampCap -> WelderVisor -> None -> VorpAntennae).
     */
    public void CycleHatStyle() => Hat = (HatStyle)(((int)Hat + 1) % 5);
    /*
     * Toggles whether the player avatar wears the high-visibility safety vest.
     */
    public void ToggleVest() => HasSafetyVest = !HasSafetyVest;
}
