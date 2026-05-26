using LambdaLabs.UnityRepl.Editor;
using UnityEditor;

namespace LambdaLabs.UnityAgentVision
{
    [InitializeOnLoad]
    internal static class VisionRegistrar
    {
        const string k_Description =
            "Game View and runtime screenshot capture, including Overlay UI. Output goes to Assets/Screenshots/.";

        const string k_Doc = @"## Vision / Screenshots (com.lambda-labs.unity-agent-vision)

| Method | Description |
|--------|-------------|
| `LambdaLabs.UnityAgentVision.GameViewCaptureAbility.CaptureToFile()` | Capture Game View incl. Overlay UI → Assets/Screenshots/, returns CaptureResult |
| `LambdaLabs.UnityAgentVision.GameViewCaptureAbility.CaptureToTexture()` | Returns Texture2D (caller must Destroy) |
| `LambdaLabs.UnityAgentVision.ScreenshotAbility.CaptureToFile()` | Runtime screenshot via ScreenCapture.CaptureScreenshot |
| `LambdaLabs.UnityAgentVision.ScreenshotAbility.CaptureToFile(camera)` | Render specific camera to PNG (works in Edit Mode) |
| `LambdaLabs.UnityAgentVision.ScreenshotAbility.CaptureToTexture(camera)` | Returns Texture2D from camera render (caller must Destroy) |";

        static VisionRegistrar() =>
            ReplAbilityRegistry.Register(new AbilityManifest
            {
                Name = "com.lambda-labs.unity-agent-vision",
                Description = k_Description,
                Doc = k_Doc,
            });
    }
}
