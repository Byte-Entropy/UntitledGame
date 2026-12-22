using Godot;

namespace Craftory.Interaction;

public enum AntiAliasingMode
{
    Off = 0,
    Msaa2x = 1,
    Msaa4x = 2,
    Fxaa = 3
}

public static class GameSettings
{
    public static bool FluidXRayEnabled { get; set; } = true;
    public static float FluidXRayRadius { get; set; } = 1.05f;
    public static bool PixelatedShaderEnabled { get; set; } = false;
    public static bool DistanceBlurEnabled { get; set; } = true;
    public static AntiAliasingMode AntiAliasing { get; set; } = AntiAliasingMode.Msaa2x;
    public static bool BuildWheelToggleMode { get; set; } = false;

    public static void ApplyAll(SceneTree tree)
    {
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Enabled);
        Engine.MaxFps = 90;

        RenderingServer.GlobalShaderParameterSet("fluid_xray_enabled", FluidXRayEnabled);
        RenderingServer.GlobalShaderParameterSet("fluid_xray_radius", FluidXRayRadius);
        RenderingServer.GlobalShaderParameterSet("pixelated_mode", PixelatedShaderEnabled);

        if (!FluidXRayEnabled)
        {
            RenderingServer.GlobalShaderParameterSet("fluid_xray_pos", new Vector3(0.0f, -9999.0f, 0.0f));
        }

        Viewport? vp = tree.Root;
        if (vp != null)
        {
            switch (AntiAliasing)
            {
                case AntiAliasingMode.Off:
                    vp.Msaa3D = Viewport.Msaa.Disabled;
                    vp.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Disabled;
                    break;
                case AntiAliasingMode.Msaa2x:
                    vp.Msaa3D = Viewport.Msaa.Msaa2X;
                    vp.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Disabled;
                    break;
                case AntiAliasingMode.Msaa4x:
                    vp.Msaa3D = Viewport.Msaa.Msaa4X;
                    vp.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Disabled;
                    break;
                case AntiAliasingMode.Fxaa:
                    vp.Msaa3D = Viewport.Msaa.Disabled;
                    vp.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Fxaa;
                    break;
            }
        }

        WorldEnvironment? worldEnv = tree.CurrentScene?.GetNodeOrNull<WorldEnvironment>("WorldEnvironment");
        if (worldEnv != null)
        {
            if (worldEnv.CameraAttributes is not CameraAttributesPractical camAttr)
            {
                camAttr = new CameraAttributesPractical
                {
                    DofBlurFarDistance = 76.0f,
                    DofBlurFarTransition = 85.0f,
                    DofBlurAmount = 0.032f
                };
                worldEnv.CameraAttributes = camAttr;
            }
            camAttr.DofBlurFarDistance = 76.0f;
            camAttr.DofBlurFarTransition = 85.0f;
            camAttr.DofBlurAmount = 0.032f;
            camAttr.DofBlurFarEnabled = DistanceBlurEnabled;
        }
    }
}
