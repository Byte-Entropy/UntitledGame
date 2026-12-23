using System;
using System.Collections.Generic;
using Godot;

namespace Craftory.UI;

/*
 * Central stack tracking all open UI menus. Ensures pressing [Esc] closes the topmost open menu
 * instead of opening PauseMenu, and automatically switches mouse mode between Visible and Captured.
 */
public static class UiMenuStack
{
    private static readonly List<(object owner, Action closeAction)> Stack = new();

    public static bool IsAnyMenuOpen => Stack.Count > 0;

    public static bool TextInputActive { get; set; }

    /*
     * Pushes a menu owner and its close callback to the top of the stack (deduplicating any
     * prior entry for the same owner) and switches the OS cursor to Visible.
     */
    public static void RegisterOpen(object owner, Action closeAction)
    {
        for (int i = Stack.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(Stack[i].owner, owner)) Stack.RemoveAt(i);
        }
        Stack.Add((owner, closeAction));
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    /*
     * Removes the given menu owner from the stack and restores Captured mouse mode once
     * no modal menus remain open.
     */
    public static void RegisterClosed(object owner)
    {
        for (int i = Stack.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(Stack[i].owner, owner)) Stack.RemoveAt(i);
        }
        if (Stack.Count == 0)
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }
    }

    /*
     * Pops and closes the topmost open menu on the stack (used by [Esc] handling).
     * Returns true if a menu was closed, or false if the stack was already empty.
     */
    public static bool TryCloseTop()
    {
        if (Stack.Count == 0) return false;
        var top = Stack[^1];
        Stack.RemoveAt(Stack.Count - 1);
        top.closeAction();
        return true;
    }

    /*
     * Pops and invokes the close callback for every open menu on the stack, then
     * re-captures the mouse cursor for gameplay.
     */
    public static void CloseAll()
    {
        while (Stack.Count > 0)
        {
            var top = Stack[^1];
            Stack.RemoveAt(Stack.Count - 1);
            top.closeAction();
        }
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    /*
     * Empties the menu stack without invoking close callbacks (used during scene transitions).
     */
    public static void Clear()
    {
        Stack.Clear();
    }
}
