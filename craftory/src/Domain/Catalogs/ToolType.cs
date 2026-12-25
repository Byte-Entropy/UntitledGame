namespace Craftory.Simulation;

/*
 * Hand-held player tools for mining/harvesting and manual factory interaction.
 */
public enum ToolType : byte
{
    None = 0,
    Chisel = 1,
    Mallet = 2
}

/*
 * Display metadata helper for ToolType values.
 */
public static class ToolInfo
{
    /*
     * Returns the HUD display name for the given tool, or an empty string for ToolType.None.
     */
    public static string GetDisplayName(ToolType tool) => tool switch
    {
        ToolType.Chisel => "Chisel",
        ToolType.Mallet => "Mallet",
        _ => ""
    };
}
