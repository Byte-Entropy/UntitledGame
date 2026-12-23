using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Craftory.Interaction;
using Craftory.Rendering;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

/*
 * DebugConsole
 * Drop-down developer command console (` or F2) supporting cheats, teleportation, weather overrides,
 * progression unlocks, inventory grants, and chunk-streaming diagnostics.
 */
public partial class DebugConsole : CanvasLayer
{
    [Export] public NodePath? PlayerPath { get; set; }
    [Export] public NodePath? TerrainPath { get; set; }
    [Export] public NodePath? SimulationPath { get; set; }

    private PlayerController? _player;
    private WorldTerrainView? _terrain;
    private SimulationRunner? _simRunner;

    private CutCornerPanel _panel = null!;
    private RichTextLabel _output = null!;
    private LineEdit _input = null!;

    private bool _open;
    private readonly List<string> _history = new();
    private int _historyIdx = -1;
    private readonly List<string> _lines = new();

    /*
     * Configures the console on Layer 110 (runs even while paused), resolves player/terrain/simulation
     * references, builds the drop-down UI, and starts hidden.
     */
    public override void _Ready()
    {
        // Layer 110 sits above pause and modal menus, just below the loading screen (Layer 120).
        Layer = 110;
        ProcessMode = ProcessModeEnum.Always;

        if (PlayerPath != null && !PlayerPath.IsEmpty) _player = GetNodeOrNull<PlayerController>(PlayerPath);
        if (TerrainPath != null && !TerrainPath.IsEmpty) _terrain = GetNodeOrNull<WorldTerrainView>(TerrainPath);
        if (SimulationPath != null && !SimulationPath.IsEmpty) _simRunner = GetNodeOrNull<SimulationRunner>(SimulationPath);

        BuildUi();
        AppendLine("CRAFTORY DEBUG CONSOLE // TYPE 'help' FOR COMMANDS");
        _panel.Visible = false;
    }

    /*
     * Builds the top-anchored CutCornerPanel containing the header, scrollable monospace log well,
     * and command LineEdit input.
     */
    private void BuildUi()
    {
        _panel = new CutCornerPanel
        {
            Name = "DebugConsolePanel",
            Chamfer = 10.0f,
            PaddingH = 14,
            PaddingV = 12,
            ShowRivets = true,
            AnchorLeft = 0.04f,
            AnchorRight = 0.96f,
            AnchorTop = 0.03f,
            AnchorBottom = 0.44f
        };
        AddChild(_panel);

        var vbox = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        vbox.AddThemeConstantOverride("separation", 8);
        _panel.AddContent(vbox);

        var hdr = new HBoxContainer();
        vbox.AddChild(hdr);
        Label title = IndustrialTheme.CreateHeaderLabel("DEBUG CONSOLE [` / F2]", 14, IndustrialTheme.Brass);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        hdr.AddChild(title);
        hdr.AddChild(IndustrialTheme.CreateKeycap("ESC", "CLOSE"));

        vbox.AddChild(IndustrialTheme.CreateBrassRule());

        var well = new CutCornerPanel
        {
            Chamfer = 6.0f,
            FillColor = IndustrialTheme.RecessedWell,
            BorderColor = IndustrialTheme.AgedBrass,
            ShowRivets = false,
            ShowBrushedLines = false,
            PaddingH = 10,
            PaddingV = 8,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        vbox.AddChild(well);

        _output = new RichTextLabel
        {
            ScrollFollowing = true,
            FitContent = false,
            BbcodeEnabled = false,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _output.AddThemeFontOverride("normal_font", IndustrialTheme.MonoFont);
        _output.AddThemeFontSizeOverride("normal_font_size", 12);
        _output.AddThemeColorOverride("default_color", IndustrialTheme.SteelText);
        well.AddContent(_output);

        _input = new LineEdit
        {
            PlaceholderText = "enter command (e.g. weather clear | noclip | god | tp 0 0 | era 2 | stats)...",
            ClearButtonEnabled = true
        };
        _input.AddThemeFontOverride("font", IndustrialTheme.MonoFont);
        _input.AddThemeFontSizeOverride("font_size", 13);
        _input.AddThemeColorOverride("font_color", IndustrialTheme.Brass);
        _input.AddThemeStyleboxOverride("normal", IndustrialTheme.CreateButtonStyle(IndustrialTheme.RecessedWell, IndustrialTheme.Brass, 1));
        _input.AddThemeStyleboxOverride("focus", IndustrialTheme.CreateButtonStyle(IndustrialTheme.RecessedWell, IndustrialTheme.Brass, 2));
        _input.TextSubmitted += OnCommandSubmitted;
        vbox.AddChild(_input);
    }

    /*
     * Toggles the console on backtick/F2 and handles Up/Down arrow traversal through command history
     * while the console is open.
     */
    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo) return;

        if (key.Keycode == Key.Quoteleft || key.Keycode == Key.F2)
        {
            Toggle();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (!_open) return;

        if (key.Keycode == Key.Up && _history.Count > 0)
        {
            _historyIdx = _historyIdx <= 0 ? 0 : _historyIdx - 1;
            _input.Text = _history[_historyIdx];
            _input.CaretColumn = _input.Text.Length;
            GetViewport().SetInputAsHandled();
        }
        else if (key.Keycode == Key.Down && _history.Count > 0)
        {
            _historyIdx = Math.Min(_history.Count, _historyIdx + 1);
            _input.Text = _historyIdx < _history.Count ? _history[_historyIdx] : "";
            _input.CaretColumn = _input.Text.Length;
            GetViewport().SetInputAsHandled();
        }
    }

    /*
     * Switches the debug console between open and closed states.
     */
    private void Toggle()
    {
        if (_open) Close();
        else Open();
    }

    /*
     * Shows the console panel, flags UiMenuStack.TextInputActive so hotkeys ignore typing,
     * registers with UiMenuStack, and focuses the command input.
     */
    private void Open()
    {
        _open = true;
        _panel.Visible = true;
        UiMenuStack.TextInputActive = true;
        UiMenuStack.RegisterOpen(this, Close);
        _input.GrabFocus();
    }

    /*
     * Hides the console panel, releases input focus, clears TextInputActive, and unregisters
     * from UiMenuStack.
     */
    private void Close()
    {
        _open = false;
        _panel.Visible = false;
        _input.ReleaseFocus();
        UiMenuStack.TextInputActive = false;
        UiMenuStack.RegisterClosed(this);
    }

    /*
     * Records a submitted command into history, echoes it to the output log, and dispatches Execute.
     */
    private void OnCommandSubmitted(string raw)
    {
        string cmd = raw.Trim();
        _input.Clear();
        if (string.IsNullOrEmpty(cmd)) return;

        _history.Add(cmd);
        _historyIdx = _history.Count;
        AppendLine($"> {cmd}");
        Execute(cmd);
    }

    /*
     * Parses and executes a whitespace-delimited console command, mutating player, terrain, or
     * simulation state and logging the result.
     */
    private void Execute(string line)
    {
        string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return;
        string op = parts[0].ToLowerInvariant();

        switch (op)
        {
            case "help":
                AppendLine("COMMANDS:");
                AppendLine("  noclip [on|off]           Toggle or set noclip flight");
                AppendLine("  god [on|off]              Toggle invulnerability");
                AppendLine("  weather <auto|clear|rain|snow|ash>  Force weather");
                AppendLine("  tp <x> <z> | spawn        Teleport to coords or Spawn Basin");
                AppendLine("  kill | heal               Trigger deathcam/respawn or restore HP");
                AppendLine("  era <0-4>                 Unlock up to Era N");
                AppendLine("  sandbox <on|off>          Toggle SandboxUnlockAll");
                AppendLine("  give <ItemId> [count]     Add items to inventory");
                AppendLine("  render <1-8> | sim <1-5>  Set render / simulation chunk radius");
                AppendLine("  rise <on|off>             Toggle chunk rise-from-below animation");
                AppendLine("  fog <start> <end>         Adjust world fog distances");
                AppendLine("  stats | clear             Print chunk streaming stats or clear log");
                break;

            case "clear":
                _lines.Clear();
                _output.Text = "";
                break;

            case "noclip":
                if (_player == null) { AppendLine("ERR: No player."); break; }
                bool nextNc = parts.Length > 1 ? ParseToggle(parts[1], !_player.IsNoclip) : !_player.IsNoclip;
                _player.SetNoclip(nextNc);
                AppendLine($"noclip = {(nextNc ? "ON" : "OFF")}");
                break;

            case "god":
                if (_player == null) { AppendLine("ERR: No player."); break; }
                bool nextGod = parts.Length > 1 ? ParseToggle(parts[1], !_player.IsGodMode) : !_player.IsGodMode;
                _player.SetGodMode(nextGod);
                AppendLine($"god = {(nextGod ? "ON" : "OFF")}");
                break;

            case "weather":
                if (_terrain == null) { AppendLine("ERR: No terrain."); break; }
                if (parts.Length < 2) { AppendLine($"weather = {_terrain.WeatherOverride}"); break; }
                if (Enum.TryParse(parts[1], true, out WeatherMode wm))
                {
                    _terrain.WeatherOverride = wm;
                    AppendLine($"weather = {wm}");
                }
                else
                {
                    AppendLine("Usage: weather <auto|clear|rain|snow|ash>");
                }
                break;

            case "tp":
                if (_player == null || parts.Length < 3) { AppendLine("Usage: tp <x> <z>"); break; }
                if (float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float tx) &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float tz))
                {
                    _player.TeleportTo(tx, tz);
                    AppendLine($"Teleported to ({tx:F1}, {tz:F1})");
                }
                else AppendLine("ERR: Invalid coordinates.");
                break;

            case "spawn":
                _player?.TeleportTo(0.0f, 0.0f);
                AppendLine("Teleported to Spawn Basin (0, 0).");
                break;

            case "kill":
                Close();
                _player?.KillPlayer();
                break;

            case "heal":
                _player?.HealFull();
                AppendLine("Health, stamina, and hazards restored.");
                break;

            case "era":
                if (_simRunner == null || parts.Length < 2 || !int.TryParse(parts[1], out int era))
                {
                    AppendLine("Usage: era <0-4>");
                    break;
                }
                era = Math.Clamp(era, 0, 4);
                _simRunner.World.Progression.UnlockEra(era);
                AppendLine($"Unlocked Era {era}.");
                break;

            case "sandbox":
                if (_simRunner == null) break;
                bool sb = parts.Length > 1
                    ? ParseToggle(parts[1], !_simRunner.World.Progression.SandboxUnlockAll)
                    : !_simRunner.World.Progression.SandboxUnlockAll;
                _simRunner.World.Progression.SandboxUnlockAll = sb;
                AppendLine($"sandbox = {(sb ? "ON" : "OFF")}");
                break;

            case "give":
                if (_player == null || parts.Length < 2) { AppendLine("Usage: give <ItemId> [count]"); break; }
                if (Enum.TryParse(parts[1], true, out ItemId item) && item != ItemId.None)
                {
                    int cnt = parts.Length > 2 && int.TryParse(parts[2], out int parsed) ? Math.Clamp(parsed, 1, 9999) : 20;
                    _player.AddItem(item, cnt);
                    AppendLine($"Added {cnt}x {item}.");
                }
                else AppendLine($"ERR: Unknown item '{parts[1]}'.");
                break;

            case "render":
                if (_terrain == null || parts.Length < 2 || !int.TryParse(parts[1], out int rr))
                {
                    AppendLine($"render = {_terrain?.RenderRadiusChunks}");
                    break;
                }
                _terrain.RenderRadiusChunks = Math.Clamp(rr, 1, 8);
                if (_player != null) _terrain.EnsureStreamingAround(_player.GlobalPosition.X, _player.GlobalPosition.Z);
                AppendLine($"RenderRadiusChunks = {_terrain.RenderRadiusChunks}");
                break;

            case "sim":
                if (_terrain == null || parts.Length < 2 || !int.TryParse(parts[1], out int sr))
                {
                    AppendLine($"sim = {_terrain?.SimRadiusChunks}");
                    break;
                }
                _terrain.SimRadiusChunks = Math.Clamp(sr, 1, 5);
                if (_player != null) _terrain.EnsureStreamingAround(_player.GlobalPosition.X, _player.GlobalPosition.Z);
                AppendLine($"SimRadiusChunks = {_terrain.SimRadiusChunks}");
                break;

            case "rise":
                if (_terrain == null) break;
                bool rise = parts.Length > 1 ? ParseToggle(parts[1], !_terrain.ChunkRiseEnabled) : !_terrain.ChunkRiseEnabled;
                _terrain.ChunkRiseEnabled = rise;
                AppendLine($"ChunkRiseEnabled = {(rise ? "ON" : "OFF")}");
                break;

            case "fog":
                if (_terrain == null || parts.Length < 3 ||
                    !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float fs) ||
                    !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float fe))
                {
                    AppendLine("Usage: fog <start> <end>");
                    break;
                }
                _terrain.SetFogRange(fs, fe);
                AppendLine($"Fog range set to {fs:F0}m .. {fe:F0}m");
                break;

            case "stats":
                if (_terrain != null) AppendLine(_terrain.GetStreamingStats());
                break;

            default:
                AppendLine($"Unknown command '{op}'. Type 'help'.");
                break;
        }
    }

    /*
     * Parses common boolean command arguments ("on"/"off", "1"/"0", "true"/"false", "yes"/"no"),
     * returning fallback if unrecognized.
     */
    private static bool ParseToggle(string raw, bool fallback) => raw.ToLowerInvariant() switch
    {
        "1" or "on" or "true" or "yes" => true,
        "0" or "off" or "false" or "no" => false,
        _ => fallback
    };

    /*
     * Appends a line to the 80-line ring log and refreshes the RichTextLabel text.
     */
    private void AppendLine(string text)
    {
        _lines.Add(text);
        if (_lines.Count > 80) _lines.RemoveAt(0);
        var sb = new StringBuilder();
        for (int i = 0; i < _lines.Count; i++) sb.AppendLine(_lines[i]);
        _output.Text = sb.ToString();
    }
}
