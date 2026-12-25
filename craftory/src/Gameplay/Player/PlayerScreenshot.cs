using System;
using Craftory.Audio;
using Godot;

namespace Craftory.Interaction;


/*
 * Saves the rendered game viewport as a PNG in the player's user data directory.
 */
public static class PlayerScreenshot
{
    private const string ScreenshotFolder = "user://screenshots";
    private static readonly IndustrialAudioManager _sfxPlayer = new IndustrialAudioManager();

    public static void TakeScreenshot(Viewport viewport)
    {
        string absoluteFolder = ProjectSettings.GlobalizePath(ScreenshotFolder);
        Error directoryError = DirAccess.MakeDirRecursiveAbsolute(absoluteFolder);
        if (directoryError != Error.Ok)
        {
            GD.PrintErr($"Failed to create screenshot directory: {directoryError}");
            return;
        }

        string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
        string filename = $"{ScreenshotFolder}/screenshot_{timestamp}.png";
        Image image = viewport.GetTexture().GetImage();
        Error saveError = image.SavePng(filename);

        if (saveError == Error.Ok)
        {
            // play chirp
            IndustrialAudioManager.PlayNotificationChirp();
            GD.Print($"Screenshot saved to: {filename}");
        }
        else
        {
            GD.PrintErr($"Failed to save screenshot: {saveError}");
        }
    }
}
