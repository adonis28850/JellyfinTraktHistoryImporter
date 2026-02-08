# Trakt History Importer

A Jellyfin plugin that imports Trakt watch history (https://trakt.tv/settings/data - watched->history.json) and injects virtual items into the library, specifically designed for compatibility with the [Gelato](https://github.com/lostb1t/Gelato) plugin.

## Project Structure

```
Jellyfin.Plugin.TraktHistoryImporter/
├── Configuration/
│   ├── config.html          # Plugin configuration UI
│   └── PluginConfiguration.cs  # Configuration model
├── Models/
│   └── TraktHistoryModels.cs   # Trakt data models
├── Services/
│   └── ItemInjector.cs        # Core item injection logic
├── Tasks/
│   └── ImportHistoryTask.cs   # Scheduled task for importing
├── Plugin.cs                  # Main plugin entry point
├── ServiceRegistrator.cs      # Dependency injection setup
├── manifest.json              # Plugin manifest
├── meta.json                  # Plugin metadata
└── Jellyfin.Plugin.TraktHistoryImporter.csproj  # Build configuration
```

## Key Components

### ItemInjector.cs
The core service that creates and persists items in Jellyfin:
- Creates movies and TV episodes with Gelato-compatible paths
- Sets ExternalId with watched status data (avoids UserData conflicts)
- Handles metadata refresh via ProviderManager

### ImportHistoryTask.cs
Scheduled task that:
- Reads Trakt history from uploaded JSON file
- Iterates through history items
- Delegates to ItemInjector for item creation
- Reports progress

### PluginConfiguration.cs
Configuration settings:
- `HistoryFileContent`: Trakt history JSON content
- `UserId`: User to assign watch history to
- `MovieLibraryPath`: Gelato movies folder path
- `TvLibraryPath`: Gelato TV shows folder path
- `RefreshMetadata`: Enable metadata refresh
- `SkipExistingItems`: Skip already imported items

## Gelato Compatibility

This plugin follows Gelato's architecture to ensure compatibility:

1. **Path Format**: Uses `gelato://stub/{Guid}` for all items
2. **ExternalId Storage**: Stores watched data in ExternalId field instead of UserData
3. **No UserData Records**: Avoids UNIQUE constraint conflicts during purge operations
4. **Provider IDs**: Sets IMDb, TMDb, and Trakt provider IDs for metadata matching

## Usage

1. Install the plugin in Jellyfin after having Gelato installed and configured
2. Navigate to Plugin > Trakt History Importer
3. Upload your Trakt history JSON file
4. Select the user and configure Gelato folder paths
5. Run the "Import Trakt History" scheduled task
6. Items will appear in Jellyfin and be discoverable by Gelato

## Build

```bash
# Build using the provided script
./build-package.sh $(pwd)/Jellyfin.Plugin.TraktHistoryImporter "0.1.0.0" "10.11.6.0"

# Or build manually
cd Jellyfin.Plugin.TraktHistoryImporter
dotnet build -c Release --no-incremental --force --disable-build-servers
```

## Requirements

- Jellyfin 10.11.6.0 or higher
- .NET 9.0
- Gelato plugin (for streaming)