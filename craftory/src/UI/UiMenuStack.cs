using System;
using System.Collections.Generic;
using Godot;

namespace Craftory.UI;

public static class UiMenuStack
{
    private static readonly List<(object owner, Action closeAction)> Stack = new();

    public static bool IsAnyMenuOpen => Stack.Count > 0;

    public static bool TextInputActive { get; set; }

    public static void RegisterOpen(object owner, Action closeAction)
    {
        for (int i = Stack.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(Stack[i].owner, owner)) Stack.RemoveAt(i);
        }
        Stack.Add((owner, closeAction));
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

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

    public static bool TryCloseTop()
    {
        if (Stack.Count == 0) return false;
        var top = Stack[^1];
        Stack.RemoveAt(Stack.Count - 1);
        top.closeAction();
        return true;
    }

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

    public static void Clear()
    {
        Stack.Clear();
    }
}
