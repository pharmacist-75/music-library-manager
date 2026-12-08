using MusicLibraryManager.Core.Models.Discogs;
using MusicLibraryManager.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace MusicLibraryManager;

#nullable enable
internal sealed partial class DiscogsResultsForm : Form
{
    private readonly IReadOnlyList<DiscogsAnalysisResult> _results;
    private readonly DataGridView _grid = new();

    public DiscogsResultsForm(IReadOnlyList<DiscogsAnalysisResult> results)
    {
        _results = results;

        InitializeForm();
        InitializeLayout();
        InitializeGrid();
        InitializeButtons();
    }

    private void InitializeForm()
    {
        Text = "Discogs Analysis Results";
        Width = 1400;
        Height = 750;
        StartPosition = FormStartPosition.CenterParent;
    }

    private readonly TableLayoutPanel _layout = new()
    {
        Dock = DockStyle.Fill,
        ColumnCount = 1,
        RowCount = 2
    };

    private void InitializeLayout()
    {
        _layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        _layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(_layout);
    }

    private void InitializeGrid()
    {
        _grid.Dock = DockStyle.Fill;
        _grid.ReadOnly = true;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.AutoGenerateColumns = true;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells;
        _grid.CellDoubleClick += Grid_CellDoubleClick;

        BindingList<DiscogsResultRow> rows = new(_results.Select(DiscogsResultRow.FromAnalysis).ToList());
        _grid.DataSource = rows;

        _layout.Controls.Add(_grid, 0, 1);
    }

    private void InitializeButtons()
    {
        FlowLayoutPanel buttons = new()
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false
        };

        Button exportButton = new()
        {
            Text = "Export TSV",
            Width = 150,
            Height = 32
        };

        exportButton.Click += ExportButton_Click;

        Button applyButton = new()
        {
            Text = "Apply Metadata...",
            Width = 180,
            Height = 32
        };

        applyButton.Click += (_, _) =>
        {
            using DiscogsMetadataApplyForm form = new(_results);
            form.ShowDialog(this);
        };

        Button editSelectedButton = new()
        {
            Text = "Edit Selected...",
            Width = 180,
            Height = 32
        };

        editSelectedButton.Click += (_, _) =>
        {
            List<DiscogsAnalysisResult> selected = _grid.SelectedRows.Cast<DataGridViewRow>()
                .Select(row => row.DataBoundItem)
                .OfType<DiscogsResultRow>()
                .Where(row => row.Analysis.Choice.Status is "REVIEW" or "UNRESOLVED")
                .Select(row => row.Analysis)
                .ToList();

            if (selected.Count == 0)
            {
                MessageBox.Show(this, "Select one or more REVIEW or UNRESOLVED rows first.");
                return;
            }

            using DiscogsMetadataApplyForm form = new(selected, manualEdit: true);
            form.ShowDialog(this);
        };

        buttons.Controls.Add(exportButton);
        buttons.Controls.Add(applyButton);
        buttons.Controls.Add(editSelectedButton);

        _layout.Controls.Add(buttons, 0, 0);
    }

    private void ExportButton_Click(object? sender, EventArgs e)
    {
        using FolderBrowserDialog dialog = new();

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            ExportResults(dialog.SelectedPath);
            MessageBox.Show(this, "TSV export completed.");
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, exception.Message, "TSV export failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void Grid_CellDoubleClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 ||
            _grid.Rows[e.RowIndex].DataBoundItem is not DiscogsResultRow row)
        {
            return;
        }

        using DiscogsCandidatesForm form = new(row.Analysis);
        form.ShowDialog(this);
    }

    private static string Tsv(object? value)
    {
        string text = Convert.ToString(value) ?? "";

        return text.ContainsAny(['\t', '\r', '\n', '"']) ? $"\"{text.Replace("\"", "\"\"")}\"" : text;
    }

    private static void WriteTsv(string path, IEnumerable<string[]> rows)
    {
        using StreamWriter writer = new(path, false, new System.Text.UTF8Encoding(true));

        foreach (string[] row in rows)
        {
            writer.WriteLine(string.Join('\t', row.Select(Tsv)));
        }
    }

    private void ExportResults(string folder)
    {
        IEnumerable<string[]> results = _results.Select(result => new[]
        {
            result.Choice.Track.FilePath,
            result.Choice.Track.Artist,
            result.Choice.Track.Title,
            result.Choice.Status,
            result.Choice.Album,
            result.Choice.AlbumYear.ToString(),
            result.Choice.MasterId.ToString(),
            result.Choice.ReleaseId.ToString(),
            result.Choice.Reason,
            result.Choice.SuggestedTitle
        });

        WriteTsv(Path.Combine(folder, "album-results.tsv"), new[] { new[] { "FilePath", "Artist", "Title", "Status", "Album", "Year", "MasterId", "ReleaseId", "Reason", "SuggestedTitle" } }.Concat(results));

        IEnumerable<string[]> candidates = _results.SelectMany(result =>
            result.Candidates.Select(edition => new[]
            {
            result.Choice.Track.FilePath,
            edition.Id.ToString(),
            edition.MasterId.ToString(),
            edition.Album,
            edition.Year.ToString(),
            edition.Position,
            edition.TrackTitle,
            edition.Classification,
            edition.Evidence,
            edition.PerformanceHint
            }));

        WriteTsv(Path.Combine(folder, "edition-candidates.tsv"), new[] { new[] { "FilePath", "ReleaseId", "MasterId", "Album", "Year", "Position", "TrackTitle", "Classification", "Evidence", "PerformanceHint" } }.Concat(candidates));
    }
}
