using MusicLibraryManager.Core.Models.Discogs;
using MusicLibraryManager.Core.Services.Discogs;
using MusicLibraryManager.Models;
using MusicLibraryManager.Services;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;

namespace MusicLibraryManager;

#nullable enable
internal sealed class DiscogsMetadataApplyForm : Form
{
    private readonly DataGridView _grid = new();
    private readonly BindingList<DiscogsMetadataChange> _changes;
    private readonly bool _manualEdit;
    private readonly Dictionary<string, DiscogsAnalysisResult> _resultsByFile;
    private readonly Dictionary<string, string> _generatedFileNames = new(StringComparer.OrdinalIgnoreCase);

    public DiscogsMetadataApplyForm(IReadOnlyList<DiscogsAnalysisResult> results, bool manualEdit = false)
    {
        Text = manualEdit ? "Edit Selected Metadata" : "Apply Discogs Metadata";
        _manualEdit = manualEdit;
        _resultsByFile = results.GroupBy(result => result.Choice.Track.FilePath, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        Width = 1500;
        Height = 750;
        StartPosition = FormStartPosition.CenterParent;

        _changes = new BindingList<DiscogsMetadataChange>(CreateChanges(results, manualEdit));

        InitializeLayout();
        foreach (DiscogsMetadataChange change in _changes)
        {
            _generatedFileNames[change.FilePath] = change.NewFileName;
        }
    }

    private static List<DiscogsMetadataChange> CreateChanges(IReadOnlyList<DiscogsAnalysisResult> results, bool manualEdit)
    {
        List<DiscogsMetadataChange> changes = [];

        foreach (DiscogsAnalysisResult result in results.Where(item => (manualEdit ? item.Choice.Status is "REVIEW" or "UNRESOLVED" : item.Choice.Status == "TRACKLIST_VERIFIED")))
        {
            AlbumChoice choice = result.Choice;
            string filePath = choice.Track.FilePath;

            if (!File.Exists(filePath))
            {
                continue;
            }

            MusicMetadata metadata = MusicMetadataService.LoadMetadata(filePath);

            Edition? selectedEdition = manualEdit ? null : result.Candidates.FirstOrDefault(edition => choice.ReleaseId > 0 && edition.Id == choice.ReleaseId);

            (int? trackNumber, int? discNumber) = DiscogsTrackPositionParser.Parse(selectedEdition?.Position);

            string oldTrackNumber = metadata.TrackNumber ?? "";
            string oldDiscNumber = metadata.DiscNumber ?? "";

            string newTrackNumber = trackNumber?.ToString() ?? oldTrackNumber;
            string newDiscNumber = discNumber?.ToString() ?? oldDiscNumber;

            string oldArtist = metadata.Artist ?? "";
            string oldTitle = metadata.Title ?? "";
            string oldAlbum = metadata.Album ?? "";
            string oldYear = metadata.Year ?? "";

            string newArtist = oldArtist;
            string newTitle = manualEdit || string.IsNullOrWhiteSpace(choice.SuggestedTitle) ? oldTitle : choice.SuggestedTitle;
            string newAlbum = manualEdit || string.IsNullOrWhiteSpace(choice.Album) ? oldAlbum : choice.Album;
            string newYear = !manualEdit && choice.AlbumYear > 0 ? choice.AlbumYear.ToString() : oldYear;

            string oldFileName = Path.GetFileName(filePath);
            string newFileName = oldArtist != newArtist || oldTitle != newTitle
                ? Mp3FileNameService.Suggest(newArtist, newTitle, oldFileName)
                : oldFileName;

            bool changed = oldFileName != newFileName || oldArtist != newArtist || oldTitle != newTitle || oldAlbum != newAlbum || oldYear != newYear || oldTrackNumber != newTrackNumber || oldDiscNumber != newDiscNumber;

            if (!manualEdit && !changed)
            {
                continue;
            }

            changes.Add(new DiscogsMetadataChange
            {
                Apply = !manualEdit,
                FilePath = filePath,
                OldFileName = oldFileName,
                NewFileName = newFileName,
                OldArtist = oldArtist,
                NewArtist = newArtist,
                OldTitle = oldTitle,
                NewTitle = newTitle,
                OldAlbum = oldAlbum,
                NewAlbum = newAlbum,
                OldYear = oldYear,
                NewYear = newYear,
                OldTrackNumber = oldTrackNumber,
                NewTrackNumber = newTrackNumber,
                OldDiscNumber = oldDiscNumber,
                NewDiscNumber = newDiscNumber
            });
        }

        return changes;
    }

    private void InitializeLayout()
    {
        TableLayoutPanel layout = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(8)
        };

        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        _grid.Dock = DockStyle.Fill;
        _grid.AutoGenerateColumns = false;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells;

        AddColumn("Apply", "Apply", true, true);
        AddColumn("FilePath", "File", false);
        AddColumn("OldFileName", "Current Filename", false);
        AddColumn("NewFileName", "New Filename", true);
        AddColumn("OldArtist", "Current Artist", false);
        AddColumn("NewArtist", "New Artist", true);
        AddColumn("OldTitle", "Current Title", false);
        AddColumn("NewTitle", "New Title", true);
        AddColumn("OldAlbum", "Current Album", false);
        AddColumn("NewAlbum", "New Album", true);
        AddColumn("OldYear", "Current Year", false);
        AddColumn("NewYear", "New Year", true);
        AddColumn("OldTrackNumber", "Current Track", false);
        AddColumn("NewTrackNumber", "New Track", true);
        AddColumn("OldDiscNumber", "Current Disc", false);
        AddColumn("NewDiscNumber", "New Disc", true);

        _grid.DataSource = _changes;

        Button applyButton = new()
        {
            Text = "Apply Selected Changes",
            Dock = DockStyle.Right,
            Width = 230
        };

        applyButton.Click += ApplyButton_Click;

        FlowLayoutPanel footer = new()
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false
        };

        if (_manualEdit)
        {
            Button candidateButton = new()
            {
                Text = "Use Discogs Candidate...",
                Width = 210,
                Height = 32
            };

            candidateButton.Click += CandidateButton_Click;
            footer.Controls.Add(candidateButton);
        }

        applyButton.Dock = DockStyle.None;
        applyButton.Height = 32;
        footer.Controls.Add(applyButton);

        layout.Controls.Add(_grid, 0, 0);
        layout.Controls.Add(footer, 0, 1);
        Controls.Add(layout);

        _grid.CellFormatting += Grid_CellFormatting;
        _grid.CellValueChanged += Grid_CellValueChanged;
    }

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not DiscogsMetadataChange change)
        {
            return;
        }

        string column = _grid.Columns[e.ColumnIndex].Name;

        string? oldValue = column switch
        {
            "NewArtist" => change.OldArtist,
            "NewTitle" => change.OldTitle,
            "NewAlbum" => change.OldAlbum,
            "NewYear" => change.OldYear,
            "NewTrackNumber" => change.OldTrackNumber,
            "NewDiscNumber" => change.OldDiscNumber,
            "NewFileName" => change.OldFileName,
            _ => null
        };

        if (oldValue is null)
        {
            return;
        }

        string newValue = Convert.ToString(e.Value) ?? "";

        bool differs = !string.Equals(oldValue, newValue, StringComparison.Ordinal);

        e.CellStyle.BackColor = differs ? Color.FromArgb(220, 245, 220) : _grid.DefaultCellStyle.BackColor;
    }

    private static bool HasChanges(DiscogsMetadataChange change)
    {
        return change.OldArtist != change.NewArtist || change.OldTitle != change.NewTitle ||
            change.OldAlbum != change.NewAlbum || change.OldYear != change.NewYear ||
            change.OldTrackNumber != change.NewTrackNumber || change.OldDiscNumber != change.NewDiscNumber ||
            change.OldFileName != change.NewFileName;
    }

    private void Grid_CellValueChanged(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not DiscogsMetadataChange change)
        {
            return;
        }

        string column = _grid.Columns[e.ColumnIndex].Name;
        if (column is "NewArtist" or "NewTitle")
        {
            RefreshSuggestedFileName(change);
        }

        if (column is "NewArtist" or "NewTitle" or "NewFileName" or "NewAlbum" or
            "NewYear" or "NewTrackNumber" or "NewDiscNumber")
        {
            if (_manualEdit)
            {
                change.Apply = HasChanges(change);
            }

            _grid.InvalidateRow(e.RowIndex);
        }
    }

    private void RefreshSuggestedFileName(DiscogsMetadataChange change)
    {
        _generatedFileNames.TryGetValue(change.FilePath, out string? previousSuggestion);
        string nextSuggestion = Mp3FileNameService.Suggest(change.NewArtist, change.NewTitle, change.OldFileName);

        if (change.NewFileName == change.OldFileName || change.NewFileName == previousSuggestion)
        {
            change.NewFileName = nextSuggestion;
        }

        _generatedFileNames[change.FilePath] = nextSuggestion;
        _changes.ResetBindings();
    }

    private void AddColumn(string property, string header, bool editable, bool checkBox = false)
    {
        DataGridViewColumn column = checkBox ? new DataGridViewCheckBoxColumn() : new DataGridViewTextBoxColumn();

        column.Name = property;
        column.DataPropertyName = property;
        column.HeaderText = header;
        column.ReadOnly = !editable;

        _grid.Columns.Add(column);
    }

    private void CandidateButton_Click(object? sender, EventArgs e)
    {
        _grid.EndEdit();

        List<DiscogsMetadataChange> selected = _grid.SelectedRows.Cast<DataGridViewRow>()
            .Select(row => row.DataBoundItem)
            .OfType<DiscogsMetadataChange>()
            .Distinct()
            .ToList();

        if (selected.Count != 1)
        {
            MessageBox.Show(this, "Select exactly one track before choosing a Discogs candidate.");
            return;
        }

        DiscogsMetadataChange change = selected[0];

        if (!_resultsByFile.TryGetValue(change.FilePath, out DiscogsAnalysisResult? result) ||
            result.Candidates.Count == 0)
        {
            MessageBox.Show(this, "No Discogs candidates are available for this track.");
            return;
        }

        using DiscogsCandidateSelectionForm dialog = new(result.Candidates);

        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.SelectedEdition is not Edition edition)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(edition.TrackTitle))
        {
            change.NewTitle = edition.TrackTitle;
        }

        if (!string.IsNullOrWhiteSpace(edition.Album))
        {
            change.NewAlbum = edition.Album;
        }

        if (edition.Year > 0)
        {
            change.NewYear = edition.Year.ToString();
        }

        (int? track, int? disc) = DiscogsTrackPositionParser.Parse(edition.Position);

        if (track.HasValue)
        {
            change.NewTrackNumber = track.Value.ToString();
        }

        if (disc.HasValue)
        {
            change.NewDiscNumber = disc.Value.ToString();
        }

        RefreshSuggestedFileName(change);
        change.Apply = HasChanges(change);
        int index = _changes.IndexOf(change);
        _changes.ResetBindings();
        _grid.InvalidateRow(index);
    }

    private void ApplyButton_Click(object? sender, EventArgs e)
    {
        _grid.EndEdit();

        List<DiscogsMetadataChange> selected = _changes.Where(change => change.Apply && HasChanges(change)).ToList();

        if (selected.Count == 0)
        {
            MessageBox.Show(this, "No changes selected.");
            return;
        }

        DialogResult confirmation = MessageBox.Show(this, $"Apply metadata changes to {selected.Count} MP3 files?\nOriginal files will be backed up first.", "Confirm Metadata Update", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

        if (confirmation != DialogResult.Yes)
        {
            return;
        }

        using FolderBrowserDialog dialog = new()
        {
            Description = "Select a folder for the original MP3 backups"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        string backupDirectory = Path.Combine(dialog.SelectedPath, $"MLM-Backup-{DateTime.Now:yyyyMMdd-HHmmss}");
        Directory.CreateDirectory(backupDirectory);

        List<object> manifest = [];
        int succeeded = 0;
        List<string> errors = [];

        // Validate every destination before modifying any file.
        HashSet<string> targets = new(StringComparer.OrdinalIgnoreCase);
        foreach (DiscogsMetadataChange change in selected)
        {
            try
            {
                string target = Mp3FileNameService.ResolveTarget(change.FilePath, change.NewFileName);
                if (!File.Exists(change.FilePath) ||
                    (!string.Equals(target, change.FilePath, StringComparison.Ordinal) && File.Exists(target)) ||
                    !targets.Add(target))
                {
                    throw new IOException($"Missing source or occupied destination: {target}");
                }
            }
            catch (Exception exception)
            {
                errors.Add($"{Path.GetFileName(change.FilePath)}: {exception.Message}");
            }
        }

        if (errors.Count > 0)
        {
            MessageBox.Show(this, string.Join("\n", errors.Take(10)), "Filename validation failed",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        foreach (DiscogsMetadataChange change in selected)
        {
            string originalPath = change.FilePath;
            string targetPath = Mp3FileNameService.ResolveTarget(originalPath, change.NewFileName);
            string backupPath = Path.Combine(backupDirectory, $"{Guid.NewGuid():N}.mp3");
            bool backedUp = false;

            try
            {
                // Record the recovery path before changing the source.
                File.Copy(originalPath, backupPath);
                backedUp = true;
                manifest.Add(new { Original = originalPath, Target = targetPath, Backup = backupPath });
                File.WriteAllText(Path.Combine(backupDirectory, "manifest.json"),
                    JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));

                MusicMetadata metadata = MusicMetadataService.LoadMetadata(originalPath);
                metadata.Artist = change.NewArtist;
                metadata.Title = change.NewTitle;
                metadata.Album = change.NewAlbum;
                metadata.Year = change.NewYear;
                metadata.TrackNumber = change.NewTrackNumber;
                metadata.DiscNumber = change.NewDiscNumber;
                MusicMetadataService.UpdateMetadata(metadata, originalPath);

                if (!string.Equals(originalPath, targetPath, StringComparison.Ordinal))
                {
                    File.Move(originalPath, targetPath);
                }

                _changes.Remove(change);
                succeeded++;
            }
            catch (Exception exception)
            {
                // Keep the original file recoverable even if writing or renaming failed.
                string failure = exception.Message;
                if (backedUp)
                {
                    try
                    {
                        if (File.Exists(targetPath) && !File.Exists(originalPath))
                        {
                            File.Move(targetPath, originalPath);
                        }

                        File.Copy(backupPath, originalPath, true);
                    }
                    catch (Exception restoreException)
                    {
                        failure += $"; automatic restore failed: {restoreException.Message}. Backup: {backupPath}";
                    }
                }

                errors.Add($"{Path.GetFileName(originalPath)}: {failure}");
            }
        }

        string message = $"Updated: {succeeded}\nFailed: {errors.Count}\n\nBackup: {backupDirectory}";

        if (errors.Count > 0)
        {
            message += "\n\n" + string.Join("\n", errors.Take(5));
        }

        MessageBox.Show(this, message, "Metadata Update", MessageBoxButtons.OK, errors.Count == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }
}
