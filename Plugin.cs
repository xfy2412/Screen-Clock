using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Extensions.Registry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Screen_Clock.Actions;
using Screen_Clock.Models;
using Screen_Clock.Views;

namespace Screen_Clock;

[PluginEntrance]
public class Plugin : PluginBase
{
    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        ClockSettings.Initialize(PluginConfigFolder);

        services.AddAction<OpenScreenClockAction>();
        services.AddSettingsPage<ClockSettingsPage>();
    }
}
