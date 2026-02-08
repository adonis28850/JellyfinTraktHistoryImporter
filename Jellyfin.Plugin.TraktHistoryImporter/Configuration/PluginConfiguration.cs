using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.TraktHistoryImporter.Configuration;

/// <summary>
/// Plugin configuration settings for Trakt History Importer
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Content of the Trakt history.json file (uploaded or pasted)
    /// </summary>
    public string HistoryFileContent { get; set; } = string.Empty;

    /// <summary>
    /// User ID to assign the watch history to
    /// </summary>
    public Guid UserId { get; set; } = Guid.Empty;

    /// <summary>
    /// Library ID for movies (auto-detected from path)
    /// </summary>
    public Guid MovieLibraryId { get; set; } = Guid.Empty;

    /// <summary>
    /// Library path for movies (auto-detected from selected library)
    /// </summary>
    public string MovieLibraryPath { get; set; } = string.Empty;

    /// <summary>
    /// Library ID for TV shows (auto-detected from path)
    /// </summary>
    public Guid TvLibraryId { get; set; } = Guid.Empty;

    /// <summary>
    /// Library path for TV shows (auto-detected from selected library)
    /// </summary>
    public string TvLibraryPath { get; set; } = string.Empty;

    /// <summary>
    /// Whether to trigger metadata refresh after import
    /// </summary>
    public bool RefreshMetadata { get; set; } = true;

    /// <summary>
    /// Whether to skip existing items
    /// </summary>
    public bool SkipExistingItems { get; set; } = true;
}