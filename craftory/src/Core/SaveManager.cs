using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Craftory.Rendering;
using Craftory.Simulation;
using Godot;

namespace Craftory.Interaction;

/*
 * SaveManager.cs
 * Handles atomic JSON save/load (user://craftory_save.json) and background autosaving.
 * Snapshots and restores world seed, progression era, player inventory/position/appearance,
 * placed structures/splines/machine buffers, discovered map chunks, and companion dog name.
 */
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

    /*
     * Resolves scene references (terrain, player, builder, simulation) and triggers
     * a deferred load or sandbox flag if requested from the title screen.
     */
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

    /*
     * Deferred wrapper invoked after _Ready so all sibling nodes finish initializing before loading.
     */
    private void DeferredLoad()
    {
        LoadGame();
    }

    private static readonly JsonSerializerOptions CachedJsonOptions = new() { WriteIndented = false };
    private readonly object _saveWriteLock = new();
    private bool _asyncSaveInFlight;

    /*
     * Ticks the autosave timer while unpaused and dispatches an async background save on interval.
     */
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

    /*
     * Returns true if a save file exists on disk at SaveFilePath; used by the main menu Continue button.
     */
    public static bool HasSaveFile() => File.Exists(ProjectSettings.GlobalizePath(SaveFilePath));

    /*
     * Collects a point-in-time CraftorySaveData snapshot on the main thread
     * before handing it off to WriteSaveAtomic (which may run on a background thread).
     */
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
            PlayerYaw = _player.Rotation.Y,
            FurColorIndex = _player.Appearance.FurColorIndex,
            HatColorIndex = _player.Appearance.HatColorIndex,
            EyeColorIndex = _player.Appearance.EyeColorIndex,
            HatStyleIndex = (int)_player.Appearance.Hat,
            HasSafetyVest = _player.Appearance.HasSafetyVest,
            CompanionName = GetNodeOrNull<Craftory.Rendering.FactoryVisualManager>("../FactoryVisualManager")?.Dog?.PetName ?? "BOLT"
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

    /*
     * Serializes the save payload to a temporary .tmp file and atomically swaps it
     * over the real save file so a crash mid-write never corrupts existing progress.
     */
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

    /*
     * Captures a snapshot on the main thread and writes it asynchronously on a background thread
     * to avoid frame hitches during periodic autosaves.
     */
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

    /*
     * Main-thread callback invoked via CallDeferred after a background save succeeds.
     */
    private void NotifySaveComplete(string toast) => SaveStatusChanged?.Invoke(toast);

    /*
     * Main-thread callback invoked via CallDeferred if a background save throws an exception.
     */
    private void NotifySaveError(string error) => GD.PushError($"Craftory Save failed: {error}");

    /*
     * Synchronously captures and atomically writes the save file. Called by the Pause Menu Save button.
     */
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

    /*
     * Reads craftory_save.json and restores world seed, structures, splines, machines,
     * progression era, inventory, player coordinates/appearance, companion name, and map fog-of-war.
     */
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

            // Rebuild terrain only when the saved world seed differs from the currently generated terrain.
            if (_terrain.Seed != data.WorldSeed)
            {
                _terrain.Seed = data.WorldSeed;
                _terrain.BuildWorld();
            }

            // Reconstruct placed buildings/splines/machines, then restore progression, inventory, and visuals.
            _builder.ImportFromSave(data);

            _simRunner.World.Progression.SandboxUnlockAll = data.SandboxUnlockAll;
            _simRunner.World.Progression.UnlockEra(data.CurrentEra);

            var inv = new Dictionary<ItemId, int>();
            foreach (var kvp in data.Inventory)
            {
                if (Enum.TryParse(kvp.Key, out ItemId id)) inv[id] = kvp.Value;
            }
            _player.RestoreInventory(inv);
            _player.RestoreSavedPosition(new Vector3(data.PlayerX, data.PlayerY, data.PlayerZ), data.PlayerYaw);
            _player.Appearance.FurColorIndex = data.FurColorIndex;
            _player.Appearance.HatColorIndex = data.HatColorIndex;
            _player.Appearance.EyeColorIndex = data.EyeColorIndex;
            _player.Appearance.Hat = (HatStyle)Math.Clamp(data.HatStyleIndex, 0, 3);
            _player.Appearance.HasSafetyVest = data.HasSafetyVest;
            _player.ApplyAppearance();

            Craftory.Rendering.FactoryVisualManager? vis = GetNodeOrNull<Craftory.Rendering.FactoryVisualManager>("../FactoryVisualManager");
            vis?.Dog?.SetPetName(data.CompanionName);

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

    /*
     * Resets the world for a fresh playthrough: clears all placed structures, optionally rebuilds
     * terrain for the new seed, wipes inventory, and teleports the player to world origin above ground.
     */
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
