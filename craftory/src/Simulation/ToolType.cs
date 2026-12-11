namespace Craftory.Simulation;

public enum ToolType : byte
{
    None = 0,
    Chisel = 1,
    Mallet = 2
}

public static class ToolInfo
{
    public static string GetDisplayName(ToolType tool) => tool switch
    {
        ToolType.Chisel => "Chisel",
        ToolType.Mallet => "Mallet",
        _ => ""
    };
}
