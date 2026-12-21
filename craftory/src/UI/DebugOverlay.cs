using Craftory.Interaction;
using Craftory.Rendering;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

public partial class DebugOverlay : CanvasLayer
{
    [Export] public NodePath? PlayerPath { get; set; }
    [Export] public NodePath? SimulationPath { get; set; }
    [Export] public NodePath? TerrainPath { get; set; }

    private PlayerController? _player;
    private SimulationRunner? _simRunner;
    private WorldTerrainView? _terrain;
    private CutCornerPanel _panel = null!;
    private Label _label = null!;
    private bool _visible;

    public override void _Ready()
    {
        Layer = 5;
        BuildUi();
        _panel.Visible = _visible;

        if (PlayerPath != null && !PlayerPath.IsEmpty)
        {
            _player = GetNodeOrNull<PlayerController>(PlayerPath);
        }

        if (SimulationPath != null && !SimulationPath.IsEmpty)
        {
            _simRunner = GetNodeOrNull<SimulationRunner>(SimulationPath);
        }

        if (TerrainPath != null && !TerrainPath.IsEmpty)
        {
            _terrain = GetNodeOrNull<WorldTerrainView>(TerrainPath);
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo && KeybindConfig.Matches(key, GameAction.DebugOverlay))
        {
            _visible = !_visible;
            _panel.Visible = _visible;
        }
    }

    public override void _Process(double delta)
    {
        if (!_visible || _player == null) return;

        Vector3 pos = _player.GlobalPosition;
        string lookText = _player.LookHitPosition.HasValue
            ? $"{_player.LookHitPosition.Value.X:F1}, {_player.LookHitPosition.Value.Y:F1}, {_player.LookHitPosition.Value.Z:F1}"
            : "Sky / Out of range";

        string state = _player.IsNoclip
            ? "NOCLIP"
            : _player.FsmState.ToString().ToUpperInvariant();

        long simTick = _simRunner?.World.CurrentTick ?? 0;
        int chunks = _terrain?.LoadedChunkCount ?? 0;

        _label.Text =
            $"FPS:      {Engine.GetFramesPerSecond():F0}\n" +
            $"XYZ:      {pos.X:F2}, {pos.Y:F2}, {pos.Z:F2}\n" +
            $"Look:     {lookText}\n" +
            $"Health:   {_player.Health:F0} / {_player.MaxHealth:F0}\n" +
            $"Speed:    {_player.CurrentSpeed:F2} m/s (H: {_player.HorizontalSpeed:F2})\n" +
            $"Accel:    {_player.CurrentAccel:F2} m/s^2\n" +
            $"Biome:    {_player.CurrentBiome}\n" +
            $"FSM:      {state} | I-Frames: {(_player.IsInvulnerable ? "YES" : "no")}\n" +
            $"SimTick:  {simTick} (20 TPS) | Chunks: {chunks}";
    }

    private void BuildUi()
    {
        _panel = new CutCornerPanel
        {
            Name = "DebugPanel",
            Position = new Vector2(12, 12),
            Chamfer = 7.0f,
            FillColor = new Color(IndustrialTheme.RecessedWell, 0.88f),
            BorderColor = IndustrialTheme.AgedBrass,
            IsRecessed = true,
            ShowRivets = false,
            ShowBrushedLines = false,
            PaddingH = 12,
            PaddingV = 8
        };
        AddChild(_panel);

        _label = IndustrialTheme.CreateMonoLabel("", 12, IndustrialTheme.SteelText);
        _label.Name = "DebugLabel";
        _panel.AddContent(_label);
    }
}
