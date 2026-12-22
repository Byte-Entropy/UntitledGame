using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Craftory.Rendering;
using Craftory.Simulation;
using Godot;

namespace Craftory.Interaction;

public partial class SaveManager : Node
{
    [Export] public NodePath? TerrainPath { get; set; }
    [Export] public NodePath? PlayerPath { get; set; }
    [Export] public NodePath? BuildControllerPath { get; set; }
    [Export] public NodePath? SimulationPath { get; set; }
    [Export] public float AutosaveIntervalSeconds { get; set; } = 90.0f;

    public const string SaveFilePath = "user://craftory_save.json";
    public static bool PendingLoadOnStart { get; set; }
    public static bool? PendingSandboxMode { get; set; }

    private WorldTerrainView? _terrain;
    private PlayerController? _player;
    private BuildController? _builder;
    private SimulationRunner? _simRunner;
    private float _autosaveTimer;
    public bool AutosaveEnabled { get; set; } = true;

    public event Action<string>? SaveStatusChanged;

    public override void _Ready()
    {
        if (TerrainPath != null && !TerrainPath.IsEmpty) _terrain = GetNodeOrNull<WorldTerrainView>(TerrainPath);
        if (PlayerPath != null && !PlayerPath.IsEmpty) _player = GetNodeOrNull<PlayerController>(PlayerPath);
        if (BuildControllerPath != null && !BuildControllerPath.IsEmpty) _builder = GetNodeOrNull<BuildController>(BuildControllerPath);
        if (SimulationPath != null && !SimulationPath.IsEmpty) _simRunner = GetNodeOrNull<SimulationRunner>(SimulationPath);

        if (PendingLoadOnStart)
        {
            PendingLoadOnStart = false;
            PendingSandboxMode = null;
            CallDeferred(MethodName.DeferredLoad);
        }
        else if (PendingSandboxMode.HasValue && _simRunner != null)
        {
            _simRunner.World.Progression.SandboxUnlockAll = PendingSandboxMode.Value;
            PendingSandboxMode = null;
        }
    }

    private void DeferredLoad()
    {
        LoadGame();
    }

    private static readonly JsonSerializerOptions CachedJsonOptions = new() { WriteIndented = false };
    private readonly object _saveWriteLock = new();
    private bool _asyncSaveInFlight;

    public override void _Process(double delta)
    {
        if (!AutosaveEnabled || GetTree().Paused) return;
        _autosaveTimer += (float)delta;
        if (_autosaveTimer >= AutosaveIntervalSeconds)
        {
            _autosaveTimer = 0.0f;
            SaveGameAsync("Autosaved");
        }
    }

    public static bool HasSaveFile() => File.Exists(ProjectSettings.GlobalizePath(SaveFilePath));

    private CraftorySaveData? CaptureSnapshot()
    {
        if (_terrain == null || _player == null || _builder == null || _simRunner == null) return null;

        var data = new CraftorySaveData
        {
            SaveVersion = 1,
            WorldSeed = _terrain.Seed,
            CurrentEra = _simRunner.World.Progression.CurrentEra,
            SandboxUnlockAll = _simRunner.World.Progression.SandboxUnlockAll,
            PlayerX = _player.GlobalPosition.X,
            PlayerY = _player.GlobalPosition.Y,
            PlayerZ = _player.GlobalPosition.Z,
            PlayerYaw = _player.Rotation.Y
        };

        foreach (var kvp in _player.ItemInventory)
        {
            if (kvp.Value > 0) data.Inventory[kvp.Key.ToString()] = kvp.Value;
        }

        _builder.ExportToSave(data);

        Craftory.UI.WorldMapMenu? mapMenu = GetNodeOrNull<Craftory.UI.WorldMapMenu>("../WorldMapMenu");
        if (mapMenu != null) data.DiscoveredChunks = mapMenu.ExportDiscoveredChunks();
        return data;
    }

    private void WriteSaveAtomic(string fullPath, CraftorySaveData data)
    {
        string tmpPath = fullPath + ".tmp";
        lock (_saveWriteLock)
        {
            using (var fs = new FileStream(tmpPath, FileMode.Create, System.IO.FileAccess.Write, FileShare.None, 32768))
            {
                JsonSerializer.Serialize(fs, data, CachedJsonOptions);
            }
            File.Move(tmpPath, fullPath, overwrite: true);
        }
    }

    public void SaveGameAsync(string toast = "Autosaved")
    {
        if (_asyncSaveInFlight) return;
        CraftorySaveData? data = CaptureSnapshot();
        if (data == null) return;

        string fullPath = ProjectSettings.GlobalizePath(SaveFilePath);
        _asyncSaveInFlight = true;
        Task.Run(() =>
        {
            try
            {
                WriteSaveAtomic(fullPath, data);
                CallDeferred(MethodName.NotifySaveComplete, toast);
            }
            catch (Exception ex)
            {
                CallDeferred(MethodName.NotifySaveError, ex.Message);
            }
            finally
            {
                _asyncSaveInFlight = false;
            }
        });
    }

    private void NotifySaveComplete(string toast) => SaveStatusChanged?.Invoke(toast);

    private void NotifySaveError(string error) => GD.PushError($"Craftory Save failed: {error}");

    public bool SaveGame(string toast = "Game Saved")
    {
        CraftorySaveData? data = CaptureSnapshot();
        if (data == null) return false;

        try
        {
            string fullPath = ProjectSettings.GlobalizePath(SaveFilePath);
            WriteSaveAtomic(fullPath, data);
            SaveStatusChanged?.Invoke(toast);
            return true;
        }
        catch (Exception ex)
        {
            GD.PushError($"Craftory Save failed: {ex.Message}");
            return false;
        }
    }

    public bool LoadGame()
    {
        if (_terrain == null || _player == null || _builder == null || _simRunner == null) return false;

        string fullPath = ProjectSettings.GlobalizePath(SaveFilePath);
        if (!File.Exists(fullPath)) return false;

        try
        {
            string json = File.ReadAllText(fullPath);
            CraftorySaveData? data = JsonSerializer.Deserialize<CraftorySaveData>(json);
            if (data == null || data.SaveVersion < 1) return false;

            if (_terrain.Seed != data.WorldSeed)
            {
                _terrain.Seed = data.WorldSeed;
                _terrain.BuildWorld();
            }

            _builder.ImportFromSave(data);

            _simRunner.World.Progression.SandboxUnlockAll = data.SandboxUnlockAll;
            _simRunner.World.Progression.UnlockEra(data.CurrentEra);

            var inv = new Dictionary<ItemId, int>();
            foreach (var kvp in data.Inventory)
            {
                if (Enum.TryParse(kvp.Key, out ItemId id)) inv[id] = kvp.Value;
            }
            _player.RestoreInventory(inv);
            _player.GlobalPosition = new Vector3(data.PlayerX, data.PlayerY, data.PlayerZ);
            _player.Rotation = new Vector3(0.0f, data.PlayerYaw, 0.0f);

            Craftory.UI.WorldMapMenu? mapMenu = GetNodeOrNull<Craftory.UI.WorldMapMenu>("../WorldMapMenu");
            mapMenu?.ImportDiscoveredChunks(data.DiscoveredChunks);

            AutosaveEnabled = true;
            _autosaveTimer = 0.0f;
            SaveStatusChanged?.Invoke("Save Loaded");
            return true;
        }
        catch (Exception ex)
        {
            GD.PushError($"Craftory Load failed: {ex.Message}");
            return false;
        }
    }

    public void StartNewGame(int seed = 1337)
    {
        if (_terrain == null || _player == null || _builder == null || _simRunner == null) return;

        _builder.ClearAllPlaced();
        if (_terrain.Seed != seed)
        {
            _terrain.Seed = seed;
            _terrain.BuildWorld();
        }

        _player.RestoreInventory(new Dictionary<ItemId, int>());
        float groundY = _terrain.SampleHeightAtWorld(0.0f, 0.0f);
        _player.GlobalPosition = new Vector3(0.0f, groundY + 2.5f, 0.0f);
        _player.Rotation = Vector3.Zero;

        AutosaveEnabled = true;
        _autosaveTimer = 0.0f;
    }
}
