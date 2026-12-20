namespace ActionEffectRangeReborn;

internal static class Game
{
    public static bool IsPlayerLoaded =>
        Plugin.ClientState.IsLoggedIn && Plugin.ObjectTable.LocalPlayer != null;

    // ActionManager uses this sentinel for an invalid/non-networked target, not 0xFFFFFFFF.
    public const ulong InvalidGameObjectId = 0xE0000000;

    // UseAction snapshots are recorded when a cast starts. A snapshot of the cast that is
    // currently running is kept alive by SeqSnapshot.IsExpired regardless of this value, so
    // this only covers the time after the cast ended (server latency) - long enough for the
    // effect to arrive, short enough to never match a stale cast.
    public const float SeqExpiry = 5f;
}