using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.IO;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.TraktHistoryImporter;

/// <summary>
/// Registers plugin services with Jellyfin's dependency injection container
/// </summary>
public class ServiceRegistrator : IPluginServiceRegistrator
{
    /// <summary>
    /// Register plugin services
    /// </summary>
    public void RegisterServices(IServiceCollection services, IServerApplicationHost host)
    {
        // Register ItemInjector as transient so it can receive dependencies through DI
        services.AddTransient<Services.ItemInjector>();
    }
}