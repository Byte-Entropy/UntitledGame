using System;
using System.Collections.Generic;
using Godot;

namespace Craftory.Interaction;

public enum GameAction
{
    MoveForward,
    MoveBack,
    MoveLeft,
    MoveRight,
    Jump,
    SprintRoll,
    CrouchSlide,
    TogglePov,
    Scanner,
    Inventory,
    Encyclopedia,
    ToggleBuild,
    BuildWheel,
    BuildMode,
    DismantleMode,
    DismantleFilter,
    Noclip,
    DebugOverlay
}

public static class KeybindConfig
{
    private static readonly Dictionary<GameAction, Key> _bindings = new()
    {
        [GameAction.MoveForward] = Key.W,
        [GameAction.MoveBack] = Key.S,
        [GameAction.MoveLeft] = Key.A,
        [GameAction.MoveRight] = Key.D,
        [GameAction.Jump] = Key.Space,
        [GameAction.SprintRoll] = Key.Shift,
        [GameAction.CrouchSlide] = Key.C,
        [GameAction.TogglePov] = Key.F5,
        [GameAction.Scanner] = Key.V,
        [GameAction.Inventory] = Key.Tab,
        [GameAction.Encyclopedia] = Key.H,
        [GameAction.ToggleBuild] = Key.Q,
        [GameAction.BuildWheel] = Key.E,
        [GameAction.BuildMode] = Key.R,
        [GameAction.DismantleMode] = Key.X,
        [GameAction.DismantleFilter] = Key.G,
        [GameAction.Noclip] = Key.N,
        [GameAction.DebugOverlay] = Key.F3
    };

    public static event Action<GameAction, Key>? BindingChanged;

    public static Key GetKey(GameAction action) => _bindings[action];

    public static void SetKey(GameAction action, Key key)
    {
        _bindings[action] = key;
        BindingChanged?.Invoke(action, key);
    }

    public static bool IsActionPressed(GameAction action) => Input.IsKeyPressed(_bindings[action]);

    public static bool Matches(InputEventKey keyEvent, GameAction action) => keyEvent.Keycode == _bindings[action];

    public static string GetKeyName(GameAction action) => OS.GetKeycodeString(_bindings[action]);

    public static string GetActionLabel(GameAction action) => action switch
    {
        GameAction.MoveForward => "Move Forward",
        GameAction.MoveBack => "Move Backward",
        GameAction.MoveLeft => "Move Left",
        GameAction.MoveRight => "Move Right",
        GameAction.Jump => "Jump / Double Jump",
        GameAction.SprintRoll => "Sprint / Double-Tap Roll",
        GameAction.CrouchSlide => "Crouch / Slide",
        GameAction.TogglePov => "Toggle 1st / 3rd POV",
        GameAction.Scanner => "Mineral Scanner",
        GameAction.Inventory => "Inventory",
        GameAction.Encyclopedia => "Field Guide / Encyclopedia",
        GameAction.ToggleBuild => "Toggle Build Mode",
        GameAction.BuildWheel => "Build Wheel",
        GameAction.BuildMode => "Build Mode Style",
        GameAction.DismantleMode => "Dismantle Mode",
        GameAction.DismantleFilter => "Dismantle Type Filter",
        GameAction.Noclip => "Toggle Noclip",
        GameAction.DebugOverlay => "Debug Overlay",
        _ => action.ToString()
    };

    public static IReadOnlyList<GameAction> AllActions { get; } = (GameAction[])Enum.GetValues(typeof(GameAction));
}
