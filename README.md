# MusicLibraryManager

MusicLibraryManager is a Windows desktop application for managing MP3 files, ID3 metadata, and playlists. It also offers Discogs-assisted metadata analysis and correction.

## Features

- View and edit ID3v1 and ID3v2 metadata, including artist, title, album, track number, and disc number
- Browse MP3 files recursively and identify missing or inconsistent metadata
- Rename MP3 files based on their metadata
- Create, merge, and validate M3U playlists
- Export metadata to CSV
- Analyze MP3 tracks against Discogs release tracklists, with a local response cache
- Review analysis results classified as `TRACKLIST_VERIFIED`, `REVIEW`, or `UNRESOLVED`
- Preview and apply proposed Discogs metadata changes for verified tracks
- Manually correct metadata for `REVIEW` and `UNRESOLVED` tracks, including importing fields from a selected Discogs candidate
- Preview filename changes when artist or title is edited; reject conflicting target filenames
- Back up original MP3 files before applying metadata and filename changes

## Discogs workflow

1. Set the `DISCOGS_TOKEN` environment variable to your Discogs API token before starting the application.
2. Select your music folder and choose **Analyze with Discogs**.
3. Inspect the analysis results and, where useful, the matching release candidates.
4. Use **Apply Metadata...** to preview verified metadata changes, or **Edit Selected...** to edit `REVIEW` and `UNRESOLVED` tracks manually.
5. Optionally import metadata from a selected Discogs candidate. Check the proposed values, including track and disc positions.
6. Select the changes you want to apply and choose a backup location before writing to the original files.

Discogs matches are suggestions, not a guarantee of correct metadata. Verify the proposed release and recording before applying changes. A backup of each original MP3 is created before modification.

## Technology

- C#
- .NET 10
- Windows Forms
- IdSharp.Tagging 2.0.3 for MP3 metadata handling
- SQLite for Discogs API response caching
- NUnit for unit testing

## Requirements

- Windows
- .NET 10 Desktop Runtime
- A Discogs API token for Discogs analysis
- Visual Studio 2026 with .NET desktop development support (for development)

## Getting Started

1. Clone the repository.
2. Open `MusicLibraryManager.sln` in Visual Studio.
3. Restore the NuGet dependencies.
4. Build and run the application.

Alternatively, build the solution using the .NET CLI:

```bash
dotnet restore
dotnet build
dotnet test
```

## Development

The application was originally developed in Visual Basic .NET using .NET Framework 4.8 and has since been migrated to C# and .NET 10.

The Discogs integration provides candidate discovery, tracklist-based matching, cached API access, metadata previews, manual corrections, and guarded MP3 file updates. Earlier experiments with MusicBrainz were discontinued.

Potential future enhancements include:

- Album cover management
- Automatic organization of music files into artist and album directories

## License

No license has been specified. All rights reserved.
