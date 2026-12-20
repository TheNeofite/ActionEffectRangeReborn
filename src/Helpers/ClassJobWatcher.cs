using Dalamud.Game.ClientState;
using Dalamud.Plugin.Services;

namespace ActionEffectRangeReborn.Helpers;

internal static class ClassJobWatcher
{
    private static uint classJobId;
    private static bool isInitialized = false;

    public delegate void OnClassJobChangedDelegate(uint currentClassJob);
    public static event OnClassJobChangedDelegate ClassJobChanged = delegate { };

    public static uint CurrentClassJobId
    {
        get
        {
            var player = Plugin.ObjectTable.LocalPlayer;
            return player?.ClassJob.RowId ?? 0;
        }
    }

    public static bool IsCurrentClassJobACNRelated()
    {
        var id = CurrentClassJobId;
        return id == 26 || id == 27 || id == 28; // ACN=26, SMN=27, SCH=28
    }

    private static void CheckClassJobChange()
    {
        var currentId = CurrentClassJobId;
        if (classJobId != currentId)
        {
            classJobId = currentId;
            ClassJobChanged.Invoke(classJobId);
        }
    }

    private static void OnClassJobChanged(uint classJobId)
    {
        try { CheckClassJobChange(); } catch { }
    }

    private static void OnTerritoryChanged(uint _)
    {
        try { CheckClassJobChange(); } catch { }
    }

    public static void Initialize()
    {
        if (isInitialized) return;
        classJobId = CurrentClassJobId;
        
        // Subscribe to class job change event (API 15+)
        Plugin.ClientState.ClassJobChanged += OnClassJobChanged;
        
        // Also check on territory change as fallback
        Plugin.ClientState.TerritoryChanged += OnTerritoryChanged;
        
        isInitialized = true;
    }

    public static void Dispose()
    {
        if (isInitialized)
        {
            Plugin.ClientState.ClassJobChanged -= OnClassJobChanged;
            Plugin.ClientState.TerritoryChanged -= OnTerritoryChanged;
            isInitialized = false;
        }
    }
}