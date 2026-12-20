using Dalamud.Configuration;
using ActionEffectRangeReborn.Actions.Data;
using ActionEffectRangeReborn.Actions.Enums;
using Newtonsoft.Json;
using System.Numerics;
using System.Runtime.Serialization;

namespace ActionEffectRangeReborn;

[Serializable]
public class Configuration : IPluginConfiguration
{
    /// <summary>Version of the config format - used for migrations.</summary>
    public const int CurrentVersion = 5;

    public int Version { get; set; } = CurrentVersion;

    // Fields for ImGui binding compatibility (Newtonsoft.Json serializes fields)
    public bool EnabledPvP = true;

    // DEFAULTS - only harmful AoE ranges are drawn, beneficial ones have to be enabled
    // explicitly (the test phase drew everything).
    public bool DrawBeneficial = false;
    public Vector4 BeneficialColour = new(0f, 1f, 0f, 1f);  // Green for buffs
    public bool DrawHarmful = true;
    public Vector4 HarmfulColour = new(1f, 0f, 0f, 1f);  // Red for harm

    public bool DrawACNPets = true;
    public bool DrawSummonedCompanions = true;
    public bool DrawGT = true;
    public bool DrawEx = true;  // Special and artillery action categories

    public int LargeDrawOpt = 0;
    public int LargeThreshold = 15;
    [JsonIgnore] public static readonly string[] LargeDrawOptions =
        new string[] { "Draw normally", "Do not draw", "Draw outline (outer ring) only" };

    public bool OuterRing = true;
    public int Thickness = 2;

    public bool Filled = true;
    public float FillAlpha = 0.1f;

    public int NumSegments = 100;

    public float DrawDelay = 0.4f;
    public float PersistSeconds = 1f;

    public bool DrawWhenCasting = false;
    public Vector4 DrawWhenCastingColour = new(1f, 1f, 0f, 1);
    public bool DrawWhenCastingUntilCastEnd = true;

    /// <summary>
    /// Show a size preview of an action in the game world while hovering it in the settings.
    /// </summary>
    public bool PreviewOnHover = false;

    public uint[] ActionBlacklist = Array.Empty<uint>();
    public AoETypeDataItem[] AoETypeList = Array.Empty<AoETypeDataItem>();
    public ConeAoEAngleDataItem[] ConeAoeAngleList = Array.Empty<ConeAoEAngleDataItem>();

    /// <summary>
    /// Per action overrides for how long a drawn area stays visible (in seconds).
    /// A value of 0 means that the global "Persist Duration" is used for that action.
    /// </summary>
    public EffectDurationDataItem[] EffectDurationList = Array.Empty<EffectDurationDataItem>();

    /// <summary>
    /// Normal debug output (the trace of the hooks: receive / use action / draw). It is off
    /// by default, exactly like in the original plugin.
    /// </summary>
    public bool LogDebug = false;

    /// <summary>
    /// Verbose AoE debug output (action effects, snapshots, draw queue, ...). It is very
    /// chatty, so it is off by default and has to be enabled explicitly.
    /// </summary>
    public bool VerboseDebug = false;

    /// <summary>
    /// The accent colour of the settings window. It is the only colour that is used for the
    /// interface itself; the colours of the drawn areas are configured separately.
    /// </summary>
    /// <remarks>
    /// The value has to match <see cref="UI.Theme.DefaultAccent"/> exactly, so that the
    /// preset of the default colour is shown as selected.
    /// </remarks>
    public Vector4 AccentColor = new(76f / 255f, 154f / 255f, 1f, 1f);  // #4C9AFF

    /// <summary>Whether the settings window uses the light palette instead of the dark one.</summary>
    public bool LightMode = false;

    [OnDeserializing]
    private void OnDeserializing(StreamingContext _)
    {
        // A legacy file without a Version member must still enter the migration path. New
        // Configuration() instances keep the field initializer's CurrentVersion instead.
        Version = 0;
    }

    /// <summary>
    /// Applies the new defaults of newer config versions to an existing config.
    /// </summary>
    public void Migrate()
    {
        if (Version >= CurrentVersion) return;

        if (Version < 2)
        {
            // v2: the test phase defaults are replaced.
            // - only harmful AoE ranges are drawn by default
            // - the verbose debug log is off by default
            DrawBeneficial = false;
            VerboseDebug = false;
        }

        // v3: the appearance options are new. They keep their defaults, so nothing has to be
        // changed here - the version is only bumped so the migration runs once.

        if (Version < 4)
        {
            // v4: the debug output is switched off by default again (like in the original
            // plugin). During the test phase it was always on, which filled the log.
            LogDebug = false;
        }

        if (Version < 5)
        {
            // v5: the hover preview is new and off by default.
            PreviewOnHover = false;
        }

        Version = CurrentVersion;
    }

    public void Save()
    {
        Plugin.PluginInterface.SavePluginConfig(this);
    }
}