namespace Craftory.Simulation;

public enum ToolType : byte
{
    None = 0,
    Chisel = 1
}

public static class ToolInfo
{
    public static string GetDisplayName(ToolType tool) => tool switch
    {
        ToolType.Chisel => "Chisel",
        _ => ""
    };
}
