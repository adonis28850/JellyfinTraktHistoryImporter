using System.Text.Json;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.IO;
using MediaBrowser.Model.Tasks;
using Jellyfin.Plugin.TraktHistoryImporter.Models;
using Jellyfin.Plugin.TraktHistoryImporter.Configuration;
using Jellyfin.Plugin.TraktHistoryImporter.Services;
using Microsoft.Extensions.Logging;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;

namespace Jellyfin.Plugin.TraktHistoryImporter.Tasks;

/// <summary>
/// Scheduled task to import Trakt history into Jellyfin
/// Creates virtual items that are compatible with the Gelato plugin
/// </summary>
public class ImportHistoryTask : IScheduledTask
{
    private readonly ILibraryManager _libraryManager;
    private readonly IItemRepository _itemRepository;
    private readonly IProviderManager _providerManager;
    private readonly IDirectoryService _directoryService;
    private readonly ILoggerFactory _loggerFactory;

    public ImportHistoryTask(
        ILibraryManager libraryManager,
        IItemRepository itemRepository,
        IProviderManager providerManager,
        IDirectoryService directoryService,
        ILoggerFactory loggerFactory)
    {
        _libraryManager = libraryManager;
        _itemRepository = itemRepository;
        _providerManager = providerManager;
        _directoryService = directoryService;
        _loggerFactory = loggerFactory;
    }

    public string Name => "Import Trakt History";

    public string Key => "ImportTraktHistory";

    public string Description => "Imports Trakt watch history and injects virtual items into Jellyfin for use with Gelato";

    public string Category => "Trakt History Importer";

    /// <summary>
    /// Execute the import task
    /// </summary>
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var config = Plugin.Instance?.Configuration;
        if (config == null)
        {
            throw new InvalidOperationException("Plugin configuration not available");
        }

        var logger = _loggerFactory.CreateLogger<ImportHistoryTask>();

        logger.LogInformation("Starting Trakt History Import...");
        logger.LogInformation("  User ID: {UserId}", config.UserId);
        logger.LogInformation("  Refresh Metadata: {RefreshMetadata}", config.RefreshMetadata);
        logger.LogInformation("  Skip Existing Items: {SkipExistingItems}", config.SkipExistingItems);
        logger.LogInformation("  History File Content Length: {ContentLength}", config.HistoryFileContent?.Length ?? 0);

        // Check for history file content (uploaded/pasted)
        if (string.IsNullOrWhiteSpace(config.HistoryFileContent))
        {
            throw new InvalidOperationException("History file content is not configured. Please upload your Trakt history JSON file.");
        }

        var json = config.HistoryFileContent;

        if (config.UserId == Guid.Empty)
        {
            throw new InvalidOperationException("Target user ID is not configured");
        }

        // Log first 500 chars of JSON for debugging
        logger.LogInformation("Raw JSON preview (first 500 chars): {JsonPreview}", json.Length > 500 ? json.Substring(0, 500) : json);

        var historyItems = JsonSerializer.Deserialize<List<TraktHistoryItem>>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        if (historyItems == null || historyItems.Count == 0)
        {
            progress.Report(100);
            logger.LogInformation("No history items found to import.");
            return;
        }

        logger.LogInformation("Found {ItemCount} history items to process.", historyItems.Count);
        logger.LogInformation("First item preview: Type={Type}, Movie={Movie}, Show={Show}", 
            historyItems[0].Type, historyItems[0].Movie?.Title, historyItems[0].Show?.Title);

        var itemInjector = new ItemInjector(_libraryManager, _itemRepository, _providerManager, _directoryService, config, _loggerFactory.CreateLogger<ItemInjector>());

        var totalItems = historyItems.Count;
        var processedItems = 0;
        var skippedItems = 0;
        var importedMovies = 0;
        var importedEpisodes = 0;
        var invalidItems = 0;

        foreach (var item in historyItems)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                // Fallback: if Type is null, determine from available data
                string itemType = item.Type ?? "";
                if (string.IsNullOrEmpty(itemType))
                {
                    if (item.Movie != null) itemType = "movie";
                    else if (item.Show != null && item.Episode != null) itemType = "episode";
                }

                if (itemType == "movie" && item.Movie != null)
                {
                    var imported = await itemInjector.ImportMovieAsync(item, cancellationToken).ConfigureAwait(false);
                    if (imported)
                    {
                        importedMovies++;
                        logger.LogInformation("[MOVIE] Imported: {Title} ({Year})", item.Movie.Title, item.Movie.Year);
                    }
                    else
                    {
                        skippedItems++;
                        logger.LogInformation("[MOVIE] Skipped: {Title} ({Year}) - already exists", item.Movie.Title, item.Movie.Year);
                    }
                }
                else if (itemType == "episode" && item.Show != null && item.Episode != null)
                {
                    var imported = await itemInjector.ImportEpisodeAsync(item, cancellationToken).ConfigureAwait(false);
                    if (imported)
                    {
                        importedEpisodes++;
                        logger.LogInformation("[EPISODE] Imported: {ShowTitle} S{Season}E{Episode}", item.Show.Title, item.Episode.Season, item.Episode.Number);
                    }
                    else
                    {
                        skippedItems++;
                        logger.LogInformation("[EPISODE] Skipped: {ShowTitle} S{Season}E{Episode} - already exists", item.Show.Title, item.Episode.Season, item.Episode.Number);
                    }
                }
                else
                {
                    invalidItems++;
                    logger.LogInformation("[INVALID] Skipped: Type={Type}, HasMovie={HasMovie}, HasShow={HasShow}, HasEpisode={HasEpisode}", 
                        item.Type, item.Movie != null, item.Show != null, item.Episode != null);
                }

                processedItems++;
                progress.Report((double)processedItems / totalItems * 100);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error processing item {ItemId}", item.Id);
                skippedItems++;
                processedItems++;
                progress.Report((double)processedItems / totalItems * 100);
            }
        }

        logger.LogInformation("Import completed: {ImportedMovies} movies, {ImportedEpisodes} episodes imported, {SkippedItems} items skipped, {InvalidItems} invalid items", 
            importedMovies, importedEpisodes, skippedItems, invalidItems);
    }

    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        return Enumerable.Empty<TaskTriggerInfo>();
    }
}