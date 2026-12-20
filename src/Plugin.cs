using ActionEffectRangeReborn.Actions;
using ActionEffectRangeReborn.Drawing;
using ActionEffectRangeReborn.Helpers;
using ActionEffectRangeReborn.UI;
using Dalamud.Game.Command;
using Dalamud.Game.ClientState;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using System;

namespace ActionEffectRangeReborn;

public sealed class Plugin : IDalamudPlugin, IDisposable
{
    public string Name => "ActionEffectRangeReborn";
    public static Plugin Instance { get; private set; } = null!;

    public static IDalamudPluginInterface PluginInterface => Instance._pluginInterface;
    public static ICommandManager CommandManager => Instance._commandManager;
    public static IPluginLog PluginLog => Instance._pluginLog;
    public static IClientState ClientState => Instance._clientState;
    public static IDataManager DataManager => Instance._dataManager;
    public static ITextureProvider TextureProvider => Instance._textureProvider;
    public static IGameInteropProvider InteropProvider => Instance._interopProvider;
    public static IFramework Framework => Instance._framework;
    public static IObjectTable ObjectTable => Instance._objectTable;
    public static IGameGui GameGui => Instance._gameGui;

    /// <summary>
    /// Whether the plugin is currently allowed to draw. Whether the plugin is loaded at all is
    /// decided by the installer, so only the PvP filter is left here. The value is derived from
    /// the configuration, so that changes in the settings take effect immediately (without
    /// waiting for a territory change).
    /// </summary>
    public static bool Enabled => !ClientState.IsPvP || Config.EnabledPvP;
    public static Configuration Config = null!;
    public static bool InConfig = false;

    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly ICommandManager _commandManager;
    private readonly IDataManager _dataManager;
    private readonly ITextureProvider _textureProvider;
    private readonly IGameInteropProvider _interopProvider;
    private readonly IFramework _framework;
    private readonly IObjectTable _objectTable;
    private readonly IClientState _clientState;
    private readonly IPluginLog _pluginLog;
    private readonly IGameGui _gameGui;

    private static readonly string[] ConfigCommands = { "/actioneffectrange", "/aer", "/aerr" };
    private bool _disposed = false;

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commandManager,
        IDataManager dataManager,
        ITextureProvider textureProvider,
        IGameInteropProvider interopProvider,
        IFramework framework,
        IObjectTable objectTable,
        IClientState clientState,
        IPluginLog pluginLog,
        IGameGui gameGui)
    {
        Instance = this;
        _pluginInterface = pluginInterface;
        _commandManager = commandManager;
        _dataManager = dataManager;
        _textureProvider = textureProvider;
        _interopProvider = interopProvider;
        _framework = framework;
        _objectTable = objectTable;
        _clientState = clientState;
        _pluginLog = pluginLog;
        _gameGui = gameGui;

        Config = _pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();

        // Apply the defaults of newer config versions to an existing config.
        if (Config.Version < Configuration.CurrentVersion)
        {
            Config.Migrate();
            Config.Save();
        }

        foreach (var command in ConfigCommands)
        {
            var registered = _commandManager.AddHandler(command,
                new CommandInfo((_, _) => ConfigUi.Toggle())
                {
                    // Only the primary command is listed; the aliases would repeat the same entry.
                    HelpMessage = command == ConfigCommands[0]
                        ? "Toggle ActionEffectRangeReborn settings. Aliases: /aer, /aerr"
                        : "Toggle ActionEffectRangeReborn settings.",
                    ShowInHelp = command == ConfigCommands[0]
                });
            if (!registered)
                PluginLog.Warning($"Could not register chat command {command} - another plugin may already use it.");
        }

        _pluginInterface.UiBuilder.OpenConfigUi += OnOpenConfigUi;
        _pluginInterface.UiBuilder.Draw += ConfigUi.Draw;
        _pluginInterface.UiBuilder.Draw += EffectRangeDrawing.OnDraw;

        _framework.Update += OnFirstFrameworkUpdate;

        PluginLog.Information("ActionEffectRangeReborn loaded.");
    }

    private void OnFirstFrameworkUpdate(IFramework framework)
    {
        _framework.Update -= OnFirstFrameworkUpdate;

        ClassJobWatcher.Initialize();
        ActionWatcher.Enable();
        ActionEffectHook.Initialize();

        var player = Plugin.ObjectTable.LocalPlayer;
        if (player != null)
            ActionEffectHook.SetLocalPlayerEntityId(player.EntityId);

        _clientState.Login += OnLogin;
        _clientState.TerritoryChanged += OnTerritoryChanged;
        ClassJobWatcher.ClassJobChanged += OnClassJobChanged;

        // Initial territory check
        CheckTerritory((ushort)ClientState.TerritoryType);
    }

    private void OnLogin()
    {
        var player = Plugin.ObjectTable.LocalPlayer;
        if (player != null)
            ActionEffectHook.SetLocalPlayerEntityId(player.EntityId);
    }

    private void OnTerritoryChanged(uint territoryType)
    {
        CheckTerritory((ushort)territoryType);
    }

    private void OnClassJobChanged(uint classJobId)
    {
        // Areas and snapshots of the previous job have no meaning for the new one.
        EffectRangeDrawing.Reset();
        ActionManagerHelper.ClearSnapshots();
        Plugin.LogDebug($"[Plugin] ClassJob changed to {classJobId}, cleared snapshots");
    }

    private void CheckTerritory(ushort territoryType)
    {
        // World coordinates and action sequences from another territory are never reusable.
        EffectRangeDrawing.Reset();
        ActionManagerHelper.ClearSnapshots();
        Plugin.LogDebug($"[Plugin] Territory changed: PvP={ClientState.IsPvP}, Enabled={Enabled}");
    }

    private static void OnOpenConfigUi() => InConfig = true;

    /// <summary>
    /// Verbose AoE debug output (action effects, snapshots, draw queue, ...).
    /// It is very chatty, so it is only written when the user enables it in the config.
    /// </summary>
    public static void LogAoEDebug(string msg)
    {
        if (Config.VerboseDebug) Instance._pluginLog.Debug(msg);
    }

    /// <summary>
    /// Debug trace of the hooks (receive / use action / snapshot / draw).
    /// Only written when the normal debug output is enabled.
    /// </summary>
    public static void LogDebug(string msg)
    {
        if (Config.LogDebug) Instance._pluginLog.Debug(msg);
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    private void Dispose(bool disposing)
    {
        if (_disposed) return;
        _disposed = true;

        if (disposing)
        {
            // Also detach the delayed initializer if unloading happens before the first frame.
            _framework.Update -= OnFirstFrameworkUpdate;

            foreach (var command in ConfigCommands)
                _commandManager.RemoveHandler(command);

            _pluginInterface.UiBuilder.Draw -= ConfigUi.Draw;
            _pluginInterface.UiBuilder.Draw -= EffectRangeDrawing.OnDraw;
            _pluginInterface.UiBuilder.OpenConfigUi -= OnOpenConfigUi;

            _clientState.Login -= OnLogin;
            _clientState.TerritoryChanged -= OnTerritoryChanged;
            ClassJobWatcher.ClassJobChanged -= OnClassJobChanged;
            ClassJobWatcher.Dispose();

            EffectRangeDrawing.Reset();
            ActionManagerHelper.ClearSnapshots();
            ActionEffectHook.Dispose();
            ActionWatcher.Dispose();

            _pluginInterface.SavePluginConfig(Config);
            PluginLog.Information("ActionEffectRangeReborn unloaded.");
        }
    }
}