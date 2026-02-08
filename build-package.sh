#!/bin/bash
# Build script to create plugin package and update repository.json
# Usage: ./build-package.sh <PROJECT_DIR> <VERSION> <TARGET_ABI>

set -e

PROJECT_DIR="$1"
VERSION="$2"
TARGET_ABI="$3"

# Validate parameters
if [ -z "$PROJECT_DIR" ] || [ -z "$VERSION" ] || [ -z "$TARGET_ABI" ]; then
    echo "Usage: $0 <PROJECT_DIR> <VERSION> <TARGET_ABI>"
    exit 1
fi

# Change to project directory
cd "$PROJECT_DIR"

PUBLISH_DIR="$PROJECT_DIR/publish"
ZIP_FILE="$PUBLISH_DIR/Jellyfin.Plugin.TraktHistoryImporter_${VERSION}.zip"
REPO_FILE="$PUBLISH_DIR/repository.json"
ROOT_ZIP_FILE="$PROJECT_DIR/../Jellyfin.Plugin.TraktHistoryImporter_${VERSION}.zip"
ROOT_REPO_FILE="$PROJECT_DIR/../repository.json"

echo "Building plugin version $VERSION..."

# Clean build artifacts to ensure fresh build
echo "Cleaning build artifacts..."
rm -rf "$PROJECT_DIR/obj"
rm -rf "$PROJECT_DIR/bin"
rm -rf "$PUBLISH_DIR"

# Rebuild from scratch with all clean flags
echo "Building plugin..."
dotnet build "$PROJECT_DIR/Jellyfin.Plugin.TraktHistoryImporter.csproj" \
    --configuration Release \
    --no-incremental \
    --force \
    --disable-build-servers

# Verify DLL exists
if [ ! -f "bin/Release/net9.0/Jellyfin.Plugin.TraktHistoryImporter.dll" ]; then
    echo "Error: DLL not found after build"
    exit 1
fi

# Create publish directory
mkdir -p "$PUBLISH_DIR"

# Copy required files to publish directory
cp "bin/Release/net9.0/Jellyfin.Plugin.TraktHistoryImporter.dll" "$PUBLISH_DIR/"
cp "bin/Release/net9.0/Jellyfin.Plugin.TraktHistoryImporter.xml" "$PUBLISH_DIR/"
cp "$PROJECT_DIR/meta.json" "$PUBLISH_DIR/"

# Create zip file with only the 3 required files (no directory structure)
cd "$PUBLISH_DIR" && zip -j "$ZIP_FILE" Jellyfin.Plugin.TraktHistoryImporter.dll Jellyfin.Plugin.TraktHistoryImporter.xml meta.json

# Calculate checksum
CHECKSUM=$(md5sum "$ZIP_FILE" | cut -d ' ' -f 1)

# Get current timestamp
TIMESTAMP=$(date -u +"%Y-%m-%dT%H:%M:%SZ")

# Read changelog from meta.json
CHANGELOG=$(grep -o '"changelog"[[:space:]]*:[[:space:]]*"[^"]*"' "$PROJECT_DIR/meta.json" | cut -d '"' -f 4)

# Create repository.json
cat > "$REPO_FILE" << EOF
[{"category": "Metadata", "description": "Imports Trakt watch history and injects virtual items into Jellyfin for use with the Gelato plugin", "guid": "a1b2c3d4-e5f6-7890-abcd-ef1234567890", "name": "Trakt History Importer", "overview": "Import Trakt history with virtual item injection", "owner": "adonis28850", "versions": [{"changelog": "$CHANGELOG", "checksum": "$CHECKSUM", "sourceUrl": "http://192.168.0.235:8080/Jellyfin.Plugin.TraktHistoryImporter_${VERSION}.zip", "targetAbi": "$TARGET_ABI", "timestamp": "$TIMESTAMP", "version": "$VERSION"}]}}]
EOF

# Copy zip and repository.json to parent directory for easy access
cp "$ZIP_FILE" "$ROOT_ZIP_FILE"
cp "$REPO_FILE" "$ROOT_REPO_FILE"

echo "Build complete!"
echo "Plugin package: $ROOT_ZIP_FILE"
echo "Repository JSON: $ROOT_REPO_FILE"
echo "Checksum: $CHECKSUM"
