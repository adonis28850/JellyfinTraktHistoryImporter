using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.TraktHistoryImporter.Models;

/// <summary>
/// Root wrapper for Trakt history export
/// </summary>
public class TraktHistory
{
    [JsonPropertyName("history")]
    public List<TraktHistoryItem>? Items { get; set; }
}

/// <summary>
/// Represents a single history entry from Trakt
/// </summary>
public class TraktHistoryItem
{
    [JsonPropertyName("id")]
    public long? Id { get; set; }

    [JsonPropertyName("watched_at")]
    public DateTime? WatchedAt { get; set; }

    [JsonPropertyName("action")]
    public string? Action { get; set; }

    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("movie")]
    public TraktMovie? Movie { get; set; }

    [JsonPropertyName("show")]
    public TraktShow? Show { get; set; }

    [JsonPropertyName("episode")]
    public TraktEpisode? Episode { get; set; }

    [JsonPropertyName("application")]
    public TraktApplication? Application { get; set; }

    // Watchlist format fields
    [JsonPropertyName("plays")]
    public int? Plays { get; set; }

    [JsonPropertyName("last_watched_at")]
    public DateTime? LastWatchedAt { get; set; }

    [JsonPropertyName("last_updated_at")]
    public DateTime? LastUpdatedAt { get; set; }

    public bool IsMovie => Type?.Equals("movie", StringComparison.OrdinalIgnoreCase) == true || (Movie != null && Show == null);
    public bool IsEpisode => Type?.Equals("episode", StringComparison.OrdinalIgnoreCase) == true || (Show != null && Episode != null);

    public DateTime GetWatchedAt()
    {
        return WatchedAt ?? LastWatchedAt ?? DateTime.UtcNow;
    }
}

/// <summary>
/// Movie information from Trakt
/// </summary>
public class TraktMovie
{
    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("year")]
    public int? Year { get; set; }

    [JsonPropertyName("ids")]
    public TraktIds? Ids { get; set; }
}

/// <summary>
/// Show information from Trakt
/// </summary>
public class TraktShow
{
    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("year")]
    public int? Year { get; set; }

    [JsonPropertyName("ids")]
    public TraktIds? Ids { get; set; }
}

/// <summary>
/// Episode information from Trakt
/// </summary>
public class TraktEpisode
{
    [JsonPropertyName("season")]
    public int Season { get; set; }

    [JsonPropertyName("number")]
    public int Number { get; set; }

    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("ids")]
    public TraktIds? Ids { get; set; }
}

/// <summary>
/// External IDs for Trakt items
/// </summary>
public class TraktIds
{
    [JsonPropertyName("trakt")]
    public long? Trakt { get; set; }

    [JsonPropertyName("slug")]
    public string? Slug { get; set; }

    [JsonPropertyName("tvdb")]
    public long? Tvdb { get; set; }

    [JsonPropertyName("imdb")]
    public string? Imdb { get; set; }

    [JsonPropertyName("tmdb")]
    public long? Tmdb { get; set; }

    [JsonPropertyName("tvrage")]
    public long? Tvrage { get; set; }
}

/// <summary>
/// Application that logged the history entry
/// </summary>
public class TraktApplication
{
    [JsonPropertyName("id")]
    public long Id { get; set; }
}