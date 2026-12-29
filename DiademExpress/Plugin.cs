using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Configuration;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace DiademExpress;
[Serializable]
public sealed class Settings : IPluginConfiguration
{
    public int Version { get; set; } = 1;
    public int TeleportGilLimit { get; set; } = 2000;
    public bool UseAetheryteTickets { get; set; } = true;
    public int GathererGearset { get; set; } = 0;
}

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PI { get; private set; } = null!;
    [PluginService] internal static ICommandManager Commands { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IClientState Client { get; private set; } = null!;
    [PluginService] internal static IPlayerState Player { get; private set; } = null!;
    [PluginService] internal static IDataManager Data { get; private set; } = null!;
    [PluginService] internal static IObjectTable Objects { get; private set; } = null!;
    [PluginService] internal static ITargetManager Targets { get; private set; } = null!;
    [PluginService] internal static IPartyList Party { get; private set; } = null!;
    [PluginService] internal static ICondition Conditions { get; private set; } = null!;
    [PluginService] internal static IGameGui Gui { get; private set; } = null!;
    [PluginService] internal static IChatGui Chat { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private readonly TripEngine trip;
    private readonly WindowSystem windows = new("DiademExpress");
    private readonly TripWindow main;
    public Plugin()
    {
        var config = PI.GetPluginConfig() as Settings ?? new();
        config.TeleportGilLimit = Math.Clamp(config.TeleportGilLimit, 0, 10000);
        config.GathererGearset = Math.Clamp(config.GathererGearset, 0, 100);
        trip = new(config);
        main = new(trip, config);
        windows.AddWindow(main);
        Commands.AddHandler("/diademexpress", new CommandInfo((_, args) => {
            switch (args.Trim().ToLowerInvariant())
            { case "now": case "enter": trip.Request(); break; case "stop": trip.Cancel(); break; default: main.Toggle(); break; }
        }) { HelpMessage = "Open DiademExpress (now/enter starts, stop cancels)." });
        PI.UiBuilder.Draw += windows.Draw;
        PI.UiBuilder.OpenMainUi += Toggle;
        PI.UiBuilder.OpenConfigUi += Toggle;
        Framework.Update += trip.Tick;
    }
    private void Toggle()=>main.Toggle();
    public void Dispose()
    {
        Framework.Update -= trip.Tick;
        trip.Dispose();
        PI.UiBuilder.Draw -= windows.Draw;
        PI.UiBuilder.OpenMainUi -= Toggle;
        PI.UiBuilder.OpenConfigUi -= Toggle;
        Commands.RemoveHandler("/diademexpress");
        windows.RemoveAllWindows();
    }
}

internal sealed class TripWindow : Window
{
    private readonly TripEngine trip;
    private readonly Settings config;
    public TripWindow(TripEngine trip, Settings config) : base("Diadem Express###DiademExpress")
    {
        this.trip=trip; this.config=config;
        Size = new Vector2(490, 380);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new(410, 330), MaximumSize = new(900, 800) };
    }
    public override void Draw()
    {
        ImGui.TextUnformatted("Foundation → The Firmament → The Diadem");
        ImGui.ProgressBar(trip.Progress, new Vector2(-1, 25), trip.Step);
        ImGui.BeginDisabled(trip.Busy || trip.InDiadem);
        if (ImGui.Button("ENTER DIADEM", new Vector2(-1, 46))) trip.Request();
        ImGui.EndDisabled();
        if (trip.Busy && ImGui.Button("Cancel trip", new Vector2(-1, 29))) trip.Cancel();
        ImGui.TextWrapped(trip.Status);
        ImGui.Separator();
        ImGui.TextUnformatted(trip.NavStatus);
        ImGui.TextUnformatted(trip.Readiness);
        ImGui.BeginDisabled(trip.Busy);
        var gil = config.TeleportGilLimit;
        if (ImGui.InputInt("Teleport limit (gil)", ref gil, 100)) { config.TeleportGilLimit = Math.Clamp(gil,0,10000); Plugin.PI.SavePluginConfig(config); }
        var ticket = config.UseAetheryteTickets;
        if (ImGui.Checkbox("Accept aetheryte ticket prompts", ref ticket)) { config.UseAetheryteTickets = ticket; Plugin.PI.SavePluginConfig(config); }
        var gs = config.GathererGearset;
        if (ImGui.InputInt("Gatherer gearset # (0 = manual)", ref gs)) { config.GathererGearset=Math.Clamp(gs,0,100); Plugin.PI.SavePluginConfig(config); }
        ImGui.EndDisabled();
        ImGui.TextWrapped("Use a level 10+ gatherer, on your home world, with the Firmament and Diadem unlocked. The trip stops upon entry.");
    }
}
