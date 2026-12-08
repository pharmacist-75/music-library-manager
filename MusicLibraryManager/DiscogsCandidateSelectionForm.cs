using MusicLibraryManager.Core.Models.Discogs;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace MusicLibraryManager;

#nullable enable
internal sealed class DiscogsCandidateSelectionForm : Form
{
    private readonly DataGridView _grid = new();

    public Edition? SelectedEdition { get; private set; }

    public DiscogsCandidateSelectionForm(IReadOnlyList<Edition> candidates)
    {
        Text = "Select Discogs Candidate";
        Width = 1100;
        Height = 650;
        StartPosition = FormStartPosition.CenterParent;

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
        _grid.ReadOnly = true;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.MultiSelect = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.AutoGenerateColumns = false;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells;

        AddColumn(nameof(Edition.Id), "Release ID");
        AddColumn(nameof(Edition.Album), "Album");
        AddColumn(nameof(Edition.TrackTitle), "Track title");
        AddColumn(nameof(Edition.Year), "Year");
        AddColumn(nameof(Edition.Position), "Position");
        AddColumn(nameof(Edition.Classification), "Classification");
        AddColumn(nameof(Edition.Evidence), "Evidence");
        AddColumn(nameof(Edition.PerformanceHint), "Performance");

        _grid.DataSource = candidates.ToList();
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                ChooseSelected();
            }
        };

        FlowLayoutPanel footer = new()
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft
        };

        Button selectButton = new() { Text = "Use Candidate", Width = 150, Height = 32 };
        selectButton.Click += (_, _) => ChooseSelected();
        Button cancelButton = new() { Text = "Cancel", Width = 100, Height = 32, DialogResult = DialogResult.Cancel };
        footer.Controls.Add(cancelButton);
        footer.Controls.Add(selectButton);

        layout.Controls.Add(_grid, 0, 0);
        layout.Controls.Add(footer, 0, 1);
        Controls.Add(layout);
        AcceptButton = selectButton;
        CancelButton = cancelButton;
    }

    private void AddColumn(string property, string header)
    {
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = property,
            DataPropertyName = property,
            HeaderText = header,
            ReadOnly = true
        });
    }

    private void ChooseSelected()
    {
        if (_grid.CurrentRow?.DataBoundItem is not Edition edition)
        {
            return;
        }

        SelectedEdition = edition;
        DialogResult = DialogResult.OK;
        Close();
    }
}
