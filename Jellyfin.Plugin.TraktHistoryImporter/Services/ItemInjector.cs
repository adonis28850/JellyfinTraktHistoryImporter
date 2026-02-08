using System.Text.Json;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Dto;
using MediaBrowser.Common.Extensions;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.TraktHistoryImporter.Models;
using Jellyfin.Plugin.TraktHistoryImporter.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.TraktHistoryImporter.Services;

/// <summary>
/// Extension methods for storing custom data in ExternalId field (following Gelato's approach)
/// This avoids creating UserData records which can cause UNIQUE constraint conflicts
/// </summary>
public static class ItemExtensions
{
    /// <summary>
    /// Get custom data stored in the ExternalId field
    /// </summary>
    /// <typeparam name="T">Type of data to retrieve</typeparam>
    /// <param name="item">BaseItem to retrieve data from</param>
    /// <param name="key">Key to look up in the ExternalId JSON</param>
    /// <returns>Deserialized data or default if not found</returns>
    public static T? GetCustomData<T>(this BaseItem item, string key)
    {
        if (string.IsNullOrEmpty(item.ExternalId))
            return default;

        try
        {
            var dict = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(item.ExternalId);
            return dict != null && dict.TryGetValue(key, out var el)
                ? el.Deserialize<T>()
                : default;
        }
        catch
        {
            return default;
        }
    }

    /// <summary>
    /// Set custom data in the ExternalId field
    /// </summary>
    /// <typeparam name="T">Type of data to store</typeparam>
    /// <param name="item">BaseItem to store data in</param>
    /// <param name="key">Key to use in the ExternalId JSON</param>
    /// <param name="value">Data to store</param>
    public static void SetCustomData<T>(this BaseItem item, string key, T value)
    {
        Dictionary<string, JsonElement> data;

        try
        {
            data = string.IsNullOrEmpty(item.ExternalId)
                ? new()
                : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(item.ExternalId)
                  ?? new();
        }
        catch
        {
            data = new();
        }

        data[key] = JsonSerializer.SerializeToElement(value);
        item.ExternalId = JsonSerializer.Serialize(data);
    }
}

/// <summary>
/// Service for injecting items into the Jellyfin database from Trakt history
/// </summary>
public class ItemInjector
{
    private readonly ILibraryManager _libraryManager;
    private readonly IItemRepository _itemRepository;
    private readonly IProviderManager _providerManager;
    private readonly IDirectoryService _directoryService;
    private readonly PluginConfiguration _config;
    private readonly ILogger<ItemInjector> _logger;

    public ItemInjector(
        ILibraryManager libraryManager,
        IItemRepository itemRepository,
        IProviderManager providerManager,
        IDirectoryService directoryService,
        PluginConfiguration config,
        ILogger<ItemInjector> logger)
    {
        _libraryManager = libraryManager;
        _itemRepository = itemRepository;
        _providerManager = providerManager;
        _directoryService = directoryService;
        _config = config;
        _logger = logger;
    }

    /// <summary>
    /// Import a movie from Trakt history into Jellyfin
    /// </summary>
    /// <param name="historyItem">Trakt history item containing movie data</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>True if import was successful, false otherwise</returns>
        public async Task<bool> ImportMovieAsync(TraktHistoryItem historyItem, CancellationToken cancellationToken)
        {
            if (historyItem.Movie == null)
                return false;
    
            var movieIds = historyItem.Movie.Ids;
            if (movieIds == null || (string.IsNullOrEmpty(movieIds.Imdb) && !movieIds.Tmdb.HasValue))
                return false;
    
            var existingMovie = _libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = new[] { BaseItemKind.Movie },
                HasAnyProviderId = new Dictionary<string, string>
                {
                    { "Imdb", movieIds.Imdb ?? "" },
                    { "Tmdb", movieIds.Tmdb?.ToString() ?? "" }
                },
                Recursive = true,
                IsVirtualItem = false
            }).FirstOrDefault();
    
            if (existingMovie != null && _config.SkipExistingItems)
            {
                // Update watched status for existing items
                UpdateWatchedStatusAsync(existingMovie, historyItem.GetWatchedAt());
                return false;
            }
    
            var movieId = Guid.NewGuid();
            var movie = new Movie
            {
                Name = historyItem.Movie.Title ?? "Unknown",
                IsVirtualItem = false,  // CRITICAL: Must be false for Gelato to discover items
                Id = movieId,
                Path = $"gelato://stub/{movieId}",  // CRITICAL: Use movie ID in path like Gelato
                ProviderIds = new Dictionary<string, string>(),
                PresentationUniqueKey = string.Empty,  // Will be set below
                DateLastRefreshed = DateTime.UtcNow,
                DateModified = DateTime.UtcNow,
                DateLastSaved = DateTime.UtcNow
            };
    
            if (!string.IsNullOrEmpty(movieIds.Imdb))
            {
                movie.ProviderIds["Imdb"] = movieIds.Imdb;
                movie.ProviderIds["Stremio"] = movieIds.Imdb;  // Gelato uses this ID
            }
    
            if (movieIds.Tmdb.HasValue)
            {
                movie.ProviderIds["Tmdb"] = movieIds.Tmdb.Value.ToString();
            }
    
            if (movieIds.Trakt.HasValue)
            {
                movie.ProviderIds["Trakt"] = movieIds.Trakt.Value.ToString();
            }
    
            if (historyItem.Movie.Year.HasValue)
            {
                movie.ProductionYear = historyItem.Movie.Year.Value;
            }
    
            // Set PresentationUniqueKey after provider IDs are set
            movie.PresentationUniqueKey = movie.CreatePresentationUniqueKey();
    
            // Use configured Gelato folder path (must be set by user)
            BaseItem? library = null;
            
            if (!string.IsNullOrEmpty(_config.MovieLibraryPath))
            {
                // Use configured Gelato movie folder path
                var gelatoMovieFolder = FindFolderByPath(_config.MovieLibraryPath);
                if (gelatoMovieFolder != null)
                {
                    library = gelatoMovieFolder;
                    _logger.LogInformation("Using configured Gelato movie folder: {LibraryName} (ID: {LibraryId})", library.Name, library.Id);
                }
                else
                {
                    _logger.LogError("Gelato movie folder not found at configured path: {Path}", _config.MovieLibraryPath);
                    return false;
                }
            }
            else
            {
                _logger.LogError("MovieLibraryPath is not configured. Please set the Gelato Movies Path in plugin settings.");
                return false;
            }
    
            if (library == null)
            {
                _logger.LogError("No library found for movie '{Title}' at path '{Path}'", movie.Name, _config.MovieLibraryPath);
                return false;
            }
    
            _logger.LogInformation("Creating movie '{Title}' with path '{Path}' in library '{LibraryName}' (ID: {LibraryId})", movie.Name, movie.Path, library.Name, library.Id);
            movie.ParentId = library.Id;

            // Store watched status in ExternalId BEFORE saving (following Gelato's approach to avoid UserData conflicts)
            UpdateWatchedStatusAsync(movie, historyItem.GetWatchedAt());

            try
            {
                _itemRepository.SaveItems(new[] { movie }, CancellationToken.None);
                if (library is Folder libraryFolder)
                {
                    libraryFolder.AddChild(movie);
                    libraryFolder.UpdateToRepositoryAsync(ItemUpdateType.MetadataImport, CancellationToken.None).GetAwaiter().GetResult();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving movie '{Title}'", movie.Name);
                return false;
            }

            _logger.LogInformation("Created movie '{Title}' with ID {ItemId}", movie.Name, movie.Id);

            // Trigger metadata refresh if enabled - use Gelato's approach
            if (_config.RefreshMetadata)
            {
                _logger.LogInformation("Queueing metadata refresh for movie '{Title}'", movie.Name);
                var options = new MetadataRefreshOptions(_directoryService)
                {
                    MetadataRefreshMode = MetadataRefreshMode.FullRefresh,
                    ImageRefreshMode = MetadataRefreshMode.FullRefresh,
                    ReplaceAllImages = false,
                    ReplaceAllMetadata = false,
                    ForceSave = true
                };
                _providerManager.QueueRefresh(movie.Id, options, RefreshPriority.High);
            }

            return true;
        }
    /// <summary>
    /// Imports a TV episode from Trakt history.
    /// </summary>
        public async Task<bool> ImportEpisodeAsync(TraktHistoryItem historyItem, CancellationToken cancellationToken)
        {
            if (historyItem.Show == null || historyItem.Episode == null)
                return false;
    
            var showIds = historyItem.Show.Ids;
            var episodeIds = historyItem.Episode.Ids;
    
            if (showIds == null || (string.IsNullOrEmpty(showIds.Imdb) && !showIds.Tmdb.HasValue))
                return false;
    
            var seasonId = Guid.NewGuid();
            
                    var episodeId = Guid.NewGuid();
            
                    var seasonDummyPath = $"gelato://stub/{seasonId}/Season {historyItem.Episode.Season}";
            
                    var episodeDummyPath = $"gelato://stub/{episodeId}";
            
                
            
                    var series = await GetOrCreateSeriesAsync(historyItem.Show, cancellationToken).ConfigureAwait(false);            if (series == null)
                return false;
    
            var season = await GetOrCreateSeasonAsync(series, historyItem.Episode.Season, cancellationToken).ConfigureAwait(false);
            if (season == null)
                return false;
    
            var episode = new Episode
            {
                Name = historyItem.Episode.Title ?? $"Episode {historyItem.Episode.Number}",
                Path = episodeDummyPath,
                IsVirtualItem = false,  // CRITICAL: Must be false for Gelato to discover items
                ParentId = season.Id,
                SeriesId = series.Id,
                SeasonId = season.Id,
                IndexNumber = historyItem.Episode.Number,
                ParentIndexNumber = historyItem.Episode.Season,
                Id = episodeId,
                ProviderIds = new Dictionary<string, string>(),
                PresentationUniqueKey = string.Empty,  // Will be set below
                DateLastRefreshed = DateTime.UtcNow,
                DateModified = DateTime.UtcNow,
                DateLastSaved = DateTime.UtcNow
            };
        if (!string.IsNullOrEmpty(showIds.Imdb))
        {
            episode.ProviderIds["Imdb"] = showIds.Imdb;
            episode.ProviderIds["Stremio"] = showIds.Imdb;  // Gelato uses this ID
        }

        if (showIds.Tmdb.HasValue)
        {
            episode.ProviderIds["Tmdb"] = showIds.Tmdb.Value.ToString();
        }

        if (showIds.Trakt.HasValue)
        {
            episode.ProviderIds["Trakt"] = showIds.Trakt.Value.ToString();
        }

        if (!string.IsNullOrEmpty(episodeIds?.Imdb))
        {
            episode.ProviderIds["Imdb"] = episodeIds.Imdb;
        }

        if (episodeIds?.Tmdb.HasValue == true)
        {
            episode.ProviderIds["TmdbEpisode"] = episodeIds.Tmdb.Value.ToString();
        }

        if (episodeIds?.Trakt.HasValue == true)
        {
            episode.ProviderIds["TraktEpisode"] = episodeIds.Trakt.Value.ToString();
        }

        // Set PresentationUniqueKey after provider IDs are set
        episode.PresentationUniqueKey = episode.CreatePresentationUniqueKey();

        episode.ParentId = season.Id;

        // Store watched status in ExternalId BEFORE saving (following Gelato's approach to avoid UserData conflicts)
        UpdateWatchedStatusAsync(episode, historyItem.GetWatchedAt());

            try
            {
                _itemRepository.SaveItems(new[] { episode }, CancellationToken.None);
                if (season is Folder seasonFolder)
                {
                    seasonFolder.AddChild(episode);
                    await season.UpdateToRepositoryAsync(ItemUpdateType.MetadataImport, CancellationToken.None).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving episode '{Title}' (Series: '{SeriesName}', Season: {Season})", episode.Name, series.Name, historyItem.Episode.Season);
                return false;
            }

        _logger.LogInformation("Created episode '{Title}' with ID {ItemId}", episode.Name, episode.Id);

        // Trigger metadata refresh if enabled - use Gelato's approach
                    if (_config.RefreshMetadata)
                    {
                        _logger.LogInformation("Queueing metadata refresh for episode '{Title}'", episode.Name);
                        var options = new MetadataRefreshOptions(_directoryService)
                        {
                            MetadataRefreshMode = MetadataRefreshMode.FullRefresh,
                            ImageRefreshMode = MetadataRefreshMode.FullRefresh,
                            ReplaceAllImages = false,
                            ReplaceAllMetadata = false,
                            ForceSave = true
                        };
                        _providerManager.QueueRefresh(episode.Id, options, RefreshPriority.High);
                    }
        return true;
    }

    /// <summary>
    /// Get or create a Series item
    /// </summary>
    private async Task<Series?> GetOrCreateSeriesAsync(Models.TraktShow show, CancellationToken cancellationToken)
    {
        var showIds = show.Ids;
        var existingSeries = _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = new[] { BaseItemKind.Series },
            HasAnyProviderId = new Dictionary<string, string>
            {
                { "Imdb", showIds?.Imdb ?? "" },
                { "Tmdb", showIds?.Tmdb?.ToString() ?? "" }
            },
            Recursive = true,
            IsVirtualItem = false
        }).FirstOrDefault();

        if (existingSeries != null)
            return existingSeries as Series;

        var seriesId = Guid.NewGuid();
        var series = new Series
        {
            Name = show.Title ?? "Unknown Series",
            Path = $"gelato://stub/{seriesId}",  // CRITICAL: Use series ID in path like Gelato
            IsVirtualItem = false,  // CRITICAL: Must be false for Gelato to discover items
            Id = seriesId,
            ProviderIds = new Dictionary<string, string>(),
            PresentationUniqueKey = string.Empty,  // Will be set below
            DateLastRefreshed = DateTime.UtcNow,
            DateModified = DateTime.UtcNow,
            DateLastSaved = DateTime.UtcNow,
            Status = SeriesStatus.Continuing  // CRITICAL: Gelato looks for continuing series
        };

        if (!string.IsNullOrEmpty(showIds?.Imdb))
        {
            series.ProviderIds["Imdb"] = showIds.Imdb;
            series.ProviderIds["Stremio"] = showIds.Imdb;  // Gelato uses this ID
        }

        if (showIds?.Tmdb.HasValue == true)
        {
            series.ProviderIds["Tmdb"] = showIds.Tmdb.Value.ToString();
        }

        if (showIds?.Trakt.HasValue == true)
        {
            series.ProviderIds["Trakt"] = showIds.Trakt.Value.ToString();
        }

        if (show.Year.HasValue)
        {
            series.ProductionYear = show.Year.Value;
        }

        // Set PresentationUniqueKey after provider IDs are set
        series.PresentationUniqueKey = series.CreatePresentationUniqueKey();

        // Use configured Gelato folder path (must be set by user)
            BaseItem? library = null;
            
            if (!string.IsNullOrEmpty(_config.TvLibraryPath))
            {
                // Use configured Gelato series folder path
                var gelatoSeriesFolder = FindFolderByPath(_config.TvLibraryPath);
                if (gelatoSeriesFolder != null)
                {
                    library = gelatoSeriesFolder;
                    _logger.LogInformation("Using configured Gelato series folder: {LibraryName} (ID: {LibraryId})", library.Name, library.Id);
                }
                else
                {
                    _logger.LogError("Gelato series folder not found at configured path: {Path}", _config.TvLibraryPath);
                    return null;
                }
            }
            else
            {
                _logger.LogError("TvLibraryPath is not configured. Please set the Gelato TV Shows Path in plugin settings.");
                return null;
            }
            
            if (library == null)
            {
                _logger.LogError("No library found for series '{Title}' at path '{Path}'", series.Name, _config.TvLibraryPath);
                return null;
            }
            
                    _logger.LogInformation("Creating series '{Title}' with path '{Path}' in library '{LibraryName}' (ID: {LibraryId})", series.Name, series.Path, library.Name, library.Id);
        series.ParentId = library.Id;
        try
        {
            _itemRepository.SaveItems(new[] { series }, CancellationToken.None);
            if (library is Folder libraryFolder)
            {
                libraryFolder.AddChild(series);
                await library.UpdateToRepositoryAsync(ItemUpdateType.MetadataImport, CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error saving series '{Title}'", series.Name);
            return null;
        }

        _logger.LogInformation("Created series '{Title}' with ID {SeriesId}", series.Name, series.Id);
        
                    // Trigger metadata refresh if enabled - use Gelato's approach
                                if (_config.RefreshMetadata)
                                {
                                    _logger.LogInformation("Queueing metadata refresh for series '{Title}'", series.Name);
                                    var options = new MetadataRefreshOptions(_directoryService)
                                    {
                                        MetadataRefreshMode = MetadataRefreshMode.FullRefresh,
                                        ImageRefreshMode = MetadataRefreshMode.FullRefresh,
                                        ReplaceAllImages = false,
                                        ReplaceAllMetadata = false,
                                        ForceSave = true
                                    };
                                    _providerManager.QueueRefresh(series.Id, options, RefreshPriority.High);
                                }        
                    return series;
                }
    /// <summary>
    /// Find a folder by exact path using Gelato's query method (IsDeadPerson = true)
    /// This is the same method Gelato uses to find its movie/series folders
    /// </summary>
    private BaseItem? FindFolderByPath(string path)
    {
        var folder = _libraryManager.GetItemList(new InternalItemsQuery { IsDeadPerson = true, Path = path })
            .OfType<Folder>()
            .FirstOrDefault();

        if (folder != null)
        {
            _logger.LogDebug("Found folder by exact path '{Path}': {FolderName} (ID: {FolderId})", path, folder.Name, folder.Id);
        }
        else
        {
            _logger.LogWarning("No folder found with exact path '{Path}'", path);
        }

        return folder;
    }

    /// <summary>
    /// Get or create a Season item
    /// </summary>
    private async Task<Season?> GetOrCreateSeasonAsync(Series series, int seasonNumber, CancellationToken cancellationToken)
    {
        var existingSeason = _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = new[] { BaseItemKind.Season },
            ParentId = series.Id,
            IndexNumber = seasonNumber,
            IsVirtualItem = false
        }).FirstOrDefault();

        if (existingSeason != null)
            return existingSeason as Season;

        var seasonId = Guid.NewGuid();

                var season = new Season

                {

                    Name = $"Season {seasonNumber}",

                    Path = $"gelato://stub/{seasonId}",  // CRITICAL: Use season ID in path like Gelato

                    IsVirtualItem = false,  // CRITICAL: Must be false for Gelato to discover items

                    ParentId = series.Id,

                    SeriesId = series.Id,

                    IndexNumber = seasonNumber,

                    Id = seasonId,

        

                    DateLastRefreshed = DateTime.UtcNow,

                    DateModified = DateTime.UtcNow,

                    DateLastSaved = DateTime.UtcNow

                };

        try
        {
            _itemRepository.SaveItems(new[] { season }, CancellationToken.None);
            if (series is Folder seriesFolder)
            {
                seriesFolder.AddChild(season);
                await series.UpdateToRepositoryAsync(ItemUpdateType.MetadataImport, CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error saving season for series '{SeriesId}' (Series: '{SeriesName}')", series.Id, series.Name);
            return null;
        }

        return season;
    }

    /// <summary>
    /// Store watched status in ExternalId field (following Gelato's approach)
    /// This avoids UNIQUE constraint conflicts with UserData table
    /// </summary>
    private void UpdateWatchedStatusAsync(BaseItem item, DateTime watchedAt)
    {
        var userId = _config.UserId.ToString();
        
        // Get existing watched data for this user
        var watchedData = item.GetCustomData<Dictionary<string, object>>("trakt") ?? new Dictionary<string, object>();
        
        // Extract existing play count if available
        int playCount = 0;
        if (watchedData.ContainsKey(userId))
        {
            var existingUserData = JsonSerializer.Serialize(watchedData[userId]);
            var parsed = JsonSerializer.Deserialize<Dictionary<string, object>>(existingUserData);
            if (parsed != null && parsed.ContainsKey("playCount"))
            {
                playCount = Convert.ToInt32(parsed["playCount"]);
            }
        }
        
        // Store per-user watched data
        var userData = new Dictionary<string, object>
        {
            ["userId"] = userId,
            ["played"] = true,
            ["lastPlayed"] = watchedAt.ToString("o"),
            ["playCount"] = playCount + 1
        };
        
        watchedData[userId] = userData;
        item.SetCustomData("trakt", watchedData);
        
        _logger.LogInformation("Stored watched status for '{ItemName}' in ExternalId", item.Name);
    }
}