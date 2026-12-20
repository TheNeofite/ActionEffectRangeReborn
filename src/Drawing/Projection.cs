using Dalamud.Plugin.Services;
using System.Numerics;

namespace ActionEffectRangeReborn.Drawing;

/// <summary>
/// Projects world positions onto the screen.
/// </summary>
/// <remarks>
/// Dalamud's <c>IGameGui.WorldToScreen(worldPos, out screenPos, out inView)</c> distinguishes two
/// very different things:
/// <list type="bullet">
/// <item>the return value is <c>true</c> when the position is <b>in front of the camera</b>,</item>
/// <item><c>inView</c> is <c>true</c> only when the projected point lies <b>inside the camera
/// viewport</b>.</item>
/// </list>
/// Those must never be conflated: geometry that is merely off-screen still has perfectly valid
/// screen coordinates and has to be handed to ImGui, which clips it against the draw-list clip
/// rect. Only points <b>behind</b> the camera produce mirrored/garbage coordinates.
/// <para>
/// The sign of <c>pCoordsRaw.Z</c> carries that distinction: positive means "in front of the
/// camera" (screen position usable), negative means "behind the camera" (unusable).
/// </para>
/// </remarks>
internal static class Projection
{
    private static IGameGui? _gameGui;
    private static IGameGui GameGui => _gameGui ??= Plugin.GameGui;

    /// <summary>
    /// Projects a world position onto the screen.
    /// </summary>
    /// <returns>
    /// <c>true</c> when the position is in front of the camera, so the returned screen position is
    /// meaningful. The position may still lie outside the viewport.
    /// </returns>
    public static bool WorldToScreen(Vector3 worldPos, out Vector2 screenPos)
        => WorldToScreen(worldPos, out screenPos, out _);

    /// <summary>
    /// Projects a world position onto the screen.
    /// </summary>
    /// <param name="worldPos">World position to project.</param>
    /// <param name="screenPos">Screen position. Only meaningful when the method returns <c>true</c>.</param>
    /// <param name="pCoordsRaw">
    /// Raw projection result. <c>Z > 0</c> means the point is in front of the camera and the
    /// screen position may be used, <c>Z < 0</c> means it is behind the camera.
    /// </param>
    public static bool WorldToScreen(Vector3 worldPos, out Vector2 screenPos, out Vector3 pCoordsRaw)
    {
        screenPos = Vector2.Zero;
        pCoordsRaw = Vector3.Zero;

        try
        {
            // `inView` is deliberately ignored: a point outside the camera viewport still has
            // valid screen coordinates and ImGui clips it for us.
            if (!GameGui.WorldToScreen(worldPos, out screenPos, out _))
            {
                // Behind the camera - the projected coordinates are mirrored and must not be used.
                pCoordsRaw = new Vector3(float.NaN, float.NaN, -1f);
                return false;
            }

            if (!float.IsFinite(screenPos.X) || !float.IsFinite(screenPos.Y))
            {
                pCoordsRaw = new Vector3(float.NaN, float.NaN, -1f);
                return false;
            }

            pCoordsRaw = new Vector3(screenPos.X, screenPos.Y, 1f);
            return true;
        }
        catch (Exception e)
        {
            Plugin.PluginLog.Error(e, "[Projection] WorldToScreen error");
            pCoordsRaw = new Vector3(float.NaN, float.NaN, -1f);
            return false;
        }
    }

}
