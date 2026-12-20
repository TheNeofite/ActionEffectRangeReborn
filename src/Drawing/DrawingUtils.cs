using Dalamud.Bindings.ImGui;
using System.Numerics;

namespace ActionEffectRangeReborn.Drawing;

public static class DrawingUtils
{
    public static uint ColorToUint(Vector4 color)
        => ImGui.ColorConvertFloat4ToU32(color);
}