.PHONY: release clean build

release:
	cd Jellyfin.Plugin.TraktHistoryImporter && dotnet build -c Release --no-incremental

build:
	cd Jellyfin.Plugin.TraktHistoryImporter && dotnet build -c Release

clean:
	cd Jellyfin.Plugin.TraktHistoryImporter && rm -rf bin obj .vs publish

distclean: clean
	rm -f Jellyfin.Plugin.TraktHistoryImporter_*.zip repository.json