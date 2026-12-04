
using MusicLibraryManager.Core.Models.Discogs;
using System;
using System.Linq;
using System.Windows.Forms;

namespace MusicLibraryManager;

internal sealed class DiscogsCandidatesForm : Form
{
    public DiscogsCandidatesForm(DiscogsAnalysisResult result)
    {
        Text = $"Discogs Candidates - {result.Choice.Track.Artist} - {result.Choice.Track.Title}";
        Width = 1400;
        Height = 700;
        StartPosition = FormStartPosition.CenterParent;

        Label summary = new()
        {
            Text = $"Status: {result.Choice.Status} | Album: {result.Choice.Album}",
            Dock = DockStyle.Top,
            Height = 35,
            Padding = new Padding(8),
            AutoEllipsis = true
        };

        TextBox reason = new()
        {
            Text = result.Choice.Reason,
            Dock = DockStyle.Top,
            Height = 60,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical
        };

        DataGridView grid = new()
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoGenerateColumns = true,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
            ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText
        };


        grid.DataSource = result.Candidates
            .OrderBy(edition => CandidatePriority(edition, result.Choice))
            .ThenBy(edition => edition.Year == 0 ? int.MaxValue : edition.Year)
            .ThenBy(edition => edition.Id)
            .Select(edition => new
            {
                edition.Id,
                edition.MasterId,
                edition.Album,
                edition.Year,
                edition.Position,
                edition.TrackTitle,
                edition.Classification,
                edition.Evidence,
                edition.PerformanceHint
            })
            .ToList();

        grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0 || grid.Rows[e.RowIndex].Cells["Id"].Value is not int releaseId)
            {
                return;
            }

            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = $"https://www.discogs.com/release/{releaseId}",
                UseShellExecute = true
            });
        };

        Controls.Add(grid);
        Controls.Add(reason);
        Controls.Add(summary);
    }

    private static int CandidatePriority(Edition edition, AlbumChoice choice)
    {
        if (edition.Id == choice.ReleaseId && choice.ReleaseId > 0)
        {
            return 0;
        }

        bool liveRequested = edition.Evidence.Contains("LIVE_REQUEST", StringComparison.Ordinal);
        bool liveListed = edition.Evidence.Contains("LIVE_LISTED", StringComparison.Ordinal);

        if (edition.Classification == "LIVE_ALBUM" && liveRequested)
        {
            return 1;
        }

        if (edition.Classification == "ALBUM" && (!liveRequested || liveListed))
        {
            return 2;
        }

        if (edition.Classification == "ALBUM")
        {
            return 3;
        }

        return 4;
    }
}
