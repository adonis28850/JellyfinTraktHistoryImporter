using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;
using Jellyfin.Plugin.TraktHistoryImporter.Configuration;

namespace Jellyfin.Plugin.TraktHistoryImporter;

/// <summary>
/// Main plugin class for Trakt History Importer
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer) : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <summary>
    /// Singleton instance of the plugin
    /// </summary>
    public static Plugin? Instance { get; private set; }

    public override string Name => "Trakt History Importer";

    public override Guid Id => Guid.Parse("a1b2c3d4-e5f6-7890-abcd-ef1234567890");

    public override string Description => "Imports Trakt watch history and injects virtual items into Jellyfin for use with Gelato";

    /// <summary>
    /// Configuration page for the plugin
    /// </summary>
    public IEnumerable<PluginPageInfo> GetPages()
    {
        var prefix = GetType().Namespace;
        return new[]
        {
            new PluginPageInfo
            {
                Name = Name,
                EmbeddedResourcePath = prefix + ".Configuration.config.html",
            }
        };
    }
}