using System;
using Craftory.Interaction;
using Craftory.Rendering;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

/*
 * DebugOverlay
 * Toggleable telemetry HUD (F3) displaying FPS, per-subsystem profiler timings, GC counts,
 * player kinematics/FSM state, simulation tick, loaded chunk count, and a live frame-time graph.
 */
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
    private FrameGraphView _graph = null!;
    private bool _visible;

    /*
     * Initializes the debug panel on Layer 5 (starts hidden) and resolves references to
     * PlayerController, SimulationRunner, and WorldTerrainView.
     */
    public override void _Ready()
    {
        // Layer 5 sits just above the primary gameplay HUD so telemetry stays legible.
        Layer = 5;
        BuildUi();
        _panel.Visible = _visible;

        if (PlayerPath != null && !PlayerPath.IsEmpty)
            _player = GetNodeOrNull<PlayerController>(PlayerPath);
        if (SimulationPath != null && !SimulationPath.IsEmpty)
            _simRunner = GetNodeOrNull<SimulationRunner>(SimulationPath);
        if (TerrainPath != null && !TerrainPath.IsEmpty)
            _terrain = GetNodeOrNull<WorldTerrainView>(TerrainPath);
    }

    /*
     * Toggles debug overlay visibility when the DebugOverlay keybind is pressed.
     */
    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo && KeybindConfig.Matches(key, GameAction.DebugOverlay))
        {
            _visible = !_visible;
            _panel.Visible = _visible;
        }
    }

    /*
     * Records every frame's duration into FrameProfiler and the ring-buffer graph, and when
     * visible polls player, simulation, and terrain state to refresh the telemetry readout.
     */
    public override void _Process(double delta)
    {
        double frameMs = delta * 1000.0;
        FrameProfiler.RecordFrame(frameMs);
        _graph.PushSample((float)frameMs);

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
            $"FPS:      {Engine.GetFramesPerSecond():F0}  ({frameMs:F1} ms | Max: {_graph.RecentMaxMs:F1} ms)\n" +
            $"PROF:     TER {FrameProfiler.TerrainMs:F2}ms | VIS {FrameProfiler.FactoryVisMs:F2}ms | SIM {FrameProfiler.SimTickMs:F2}ms | BIO {FrameProfiler.WildlifeMs:F2}ms\n" +
            $"SPIKE:    {FrameProfiler.LastSpikeSource}  |  GC: {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}\n" +
            $"XYZ:      {pos.X:F2}, {pos.Y:F2}, {pos.Z:F2}\n" +
            $"Look:     {lookText}\n" +
            $"Health:   {_player.Health:F0} / {_player.MaxHealth:F0}\n" +
            $"Speed:    {_player.CurrentSpeed:F2} m/s (H: {_player.HorizontalSpeed:F2}) | Accel: {_player.CurrentAccel:F1}\n" +
            $"Biome:    {_player.CurrentBiome}  |  FSM: {state}  |  I-Frames: {(_player.IsInvulnerable ? "YES" : "no")}\n" +
            $"SimTick:  {simTick} (20 TPS) | Chunks: {chunks}";
    }

    /*
     * Builds the top-left recessed CutCornerPanel containing the monospace telemetry label
     * and the live FrameGraphView bar chart.
     */
    private void BuildUi()
    {
        _panel = new CutCornerPanel
        {
            Name = "DebugPanel",
            Position = new Vector2(12, 12),
            Chamfer = 7.0f,
            FillColor = new Color(IndustrialTheme.RecessedWell, 0.90f),
            BorderColor = IndustrialTheme.AgedBrass,
            IsRecessed = true,
            ShowRivets = false,
            ShowBrushedLines = false,
            PaddingH = 12,
            PaddingV = 8
        };
        AddChild(_panel);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 6);
        _panel.AddContent(col);

        _label = IndustrialTheme.CreateMonoLabel("", 11, IndustrialTheme.SteelText);
        _label.Name = "DebugLabel";
        col.AddChild(_label);

        _graph = new FrameGraphView { CustomMinimumSize = new Vector2(360, 52) };
        col.AddChild(_graph);
    }

    /*
     * FrameGraphView
     * Circular-buffer bar graph plotting the last 120 frame times in milliseconds against
     * 60 FPS (16.67 ms) and 90 FPS (11.11 ms) reference lines.
     */
    private partial class FrameGraphView : Control
    {
        private const int Capacity = 120;
        private readonly float[] _samples = new float[Capacity];
        private int _cursor;
        public float RecentMaxMs { get; private set; }

        /*
         * Appends a frame-time sample (ms) into the ring buffer, updates RecentMaxMs, and
         * queues a redraw when the overlay is visible.
         */
        public void PushSample(float ms)
        {
            _samples[_cursor] = ms;
            _cursor = (_cursor + 1) % Capacity;
            float max = 0.0f;
            for (int i = 0; i < Capacity; i++)
            {
                if (_samples[i] > max) max = _samples[i];
            }
            RecentMaxMs = max;
            if (IsVisibleInTree()) QueueRedraw();
        }

        /*
         * Renders the graph background, 60/90 FPS threshold hairlines, and color-coded frame-time bars
         * ordered oldest-to-newest starting from the ring-buffer cursor.
         */
        public override void _Draw()
        {
            float w = Size.X;
            float h = Size.Y;
            DrawRect(new Rect2(0, 0, w, h), IndustrialTheme.GunmetalDark, true);
            DrawRect(new Rect2(0, 0, w, h), IndustrialTheme.AgedBrass, false, 1.0f);

            // Reference lines for 60 FPS (16.67 ms) and 90 FPS (11.11 ms) on a 0..40 ms vertical scale.
            const float maxScaleMs = 40.0f;
            float y16 = h - (16.67f / maxScaleMs) * h;
            float y11 = h - (11.11f / maxScaleMs) * h;
            DrawLine(new Vector2(0, y16), new Vector2(w, y16), new Color(IndustrialTheme.Brass, 0.35f), 1.0f);
            DrawLine(new Vector2(0, y11), new Vector2(w, y11), new Color(IndustrialTheme.SignalOk, 0.25f), 1.0f);

            float barW = w / Capacity;
            for (int i = 0; i < Capacity; i++)
            {
                int idx = (_cursor + i) % Capacity;
                float ms = _samples[idx];
                float norm = Mathf.Clamp(ms / maxScaleMs, 0.0f, 1.0f);
                float bh = norm * (h - 2.0f);
                Color col = ms > 22.0f ? IndustrialTheme.SignalWarn
                    : ms > 14.0f ? IndustrialTheme.Brass
                    : IndustrialTheme.SignalOk;
                DrawRect(new Rect2(i * barW, h - bh, Mathf.Max(1.0f, barW - 0.5f), bh), col, true);
            }
        }
    }
}
