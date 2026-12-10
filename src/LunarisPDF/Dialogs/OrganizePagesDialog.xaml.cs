using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using LunarisPDF.Helpers;
using LunarisPDF.Models;
using LunarisPDF.Services;

namespace LunarisPDF.Dialogs;

public sealed class OrganizePageRow
{
    public PageRestructureItem Item { get; }
    public string DisplayLabel { get; set; }
    public string Badge { get; set; }

    public OrganizePageRow(PageRestructureItem item, int positionOneBased)
    {
        Item = item;
        DisplayLabel = $"#{positionOneBased}  \u2022  {item.DisplayLabel}";
        Badge = item.RotationDelta == 0 ? "" : $"Rot {item.RotationDelta}\u00B0";
    }
}

public partial class OrganizePagesDialog : Window
{
    private readonly ObservableCollection<OrganizePageRow> _rows = new();
    private readonly string _sourcePath;
    private readonly PdfRenderService _renderer;

    public List<PageRestructureItem> ResultPlan => _rows.Select(r => r.Item).ToList();
    public bool ApplyInPlace { get; private set; }
    public bool OptimizeOutput => OptimizeAfterCheck.IsChecked == true;
    public string NewTitle => MetaTitleBox.Text.Trim();
    public string NewAuthor => MetaAuthorBox.Text.Trim();
    public string NewSubject => MetaSubjectBox.Text.Trim();

    public OrganizePagesDialog(string sourcePdfPath, int pageCount, PdfMetadataInfo metadata, PdfRenderService renderer)
    {
        InitializeComponent();
        _sourcePath = sourcePdfPath;
        _renderer = renderer;
        PageList.ItemsSource = _rows;

        DocSummaryText.Text = $"{Path.GetFileName(sourcePdfPath)}  \u2022  {pageCount} pages  \u2022  Reorder, rotate, insert, delete, and update metadata directly.";
        MetaTitleBox.Text = metadata.Title == "(Not set)" ? "" : metadata.Title;
        MetaAuthorBox.Text = metadata.Author == "(Not set)" ? "" : metadata.Author;
        MetaSubjectBox.Text = metadata.Subject == "(Not set)" ? "" : metadata.Subject;

        for (int i = 0; i < pageCount; i++)
        {
            var item = new PageRestructureItem
            {
                SourceFilePath = sourcePdfPath,
                SourcePageIndexZeroBased = i,
                DisplayLabel = $"Original Page {i + 1}"
            };
            _rows.Add(new OrganizePageRow(item, i + 1));
        }
        if (_rows.Count > 0) PageList.SelectedIndex = 0;
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindows11DarkChrome(this);
    }

    private void RefreshIndices(int selectIndex)
    {
        var items = _rows.Select(r => r.Item).ToList();
        _rows.Clear();
        for (int i = 0; i < items.Count; i++)
            _rows.Add(new OrganizePageRow(items[i], i + 1));
        if (_rows.Count > 0)
            PageList.SelectedIndex = Math.Clamp(selectIndex, 0, _rows.Count - 1);
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e)
    {
        int idx = PageList.SelectedIndex;
        if (idx <= 0) return;
        (_rows[idx - 1], _rows[idx]) = (_rows[idx], _rows[idx - 1]);
        RefreshIndices(idx - 1);
    }

    private void MoveDown_Click(object sender, RoutedEventArgs e)
    {
        int idx = PageList.SelectedIndex;
        if (idx < 0 || idx >= _rows.Count - 1) return;
        (_rows[idx + 1], _rows[idx]) = (_rows[idx], _rows[idx + 1]);
        RefreshIndices(idx + 1);
    }

    private void MoveFirst_Click(object sender, RoutedEventArgs e)
    {
        int idx = PageList.SelectedIndex;
        if (idx <= 0) return;
        var row = _rows[idx];
        _rows.RemoveAt(idx);
        _rows.Insert(0, row);
        RefreshIndices(0);
    }

    private void MoveLast_Click(object sender, RoutedEventArgs e)
    {
        int idx = PageList.SelectedIndex;
        if (idx < 0 || idx >= _rows.Count - 1) return;
        var row = _rows[idx];
        _rows.RemoveAt(idx);
        _rows.Add(row);
        RefreshIndices(_rows.Count - 1);
    }

    private void ReverseAll_Click(object sender, RoutedEventArgs e)
    {
        var reversed = _rows.Reverse().ToList();
        _rows.Clear();
        foreach (var r in reversed) _rows.Add(r);
        RefreshIndices(0);
    }

    private void RotateCw_Click(object sender, RoutedEventArgs e) => RotateSelected(90);
    private void RotateCcw_Click(object sender, RoutedEventArgs e) => RotateSelected(-90);

    private void RotateSelected(int delta)
    {
        int idx = PageList.SelectedIndex;
        if (idx < 0) return;
        _rows[idx].Item.RotationDelta = (_rows[idx].Item.RotationDelta + delta + 360) % 360;
        RefreshIndices(idx);
    }

    private void Duplicate_Click(object sender, RoutedEventArgs e)
    {
        int idx = PageList.SelectedIndex;
        if (idx < 0) return;
        var src = _rows[idx].Item;
        var copy = new PageRestructureItem
        {
            SourceFilePath = src.SourceFilePath,
            SourcePageIndexZeroBased = src.SourcePageIndexZeroBased,
            RotationDelta = src.RotationDelta,
            IsBlankPage = src.IsBlankPage,
            DisplayLabel = src.DisplayLabel + " (Copy)"
        };
        _rows.Insert(idx + 1, new OrganizePageRow(copy, idx + 2));
        RefreshIndices(idx + 1);
    }

    private void InsertBlank_Click(object sender, RoutedEventArgs e)
    {
        int idx = PageList.SelectedIndex < 0 ? _rows.Count : PageList.SelectedIndex + 1;
        var blank = new PageRestructureItem { IsBlankPage = true, DisplayLabel = "Blank A4 Page" };
        _rows.Insert(idx, new OrganizePageRow(blank, idx + 1));
        RefreshIndices(idx);
    }

    private void InsertPdf_Click(object sender, RoutedEventArgs e)
    {
        var pick = new Microsoft.Win32.OpenFileDialog { Title = "Select PDF to Insert Pages From", Filter = "PDF Documents (*.pdf)|*.pdf" };
        if (pick.ShowDialog() != true) return;
        var v = SecurityService.ValidatePdfFile(pick.FileName);
        if (!v.IsValid) { System.Windows.MessageBox.Show(v.Message, "Security Check", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

        int otherCount = _renderer.GetPageCount(pick.FileName);
        int insertAt = PageList.SelectedIndex < 0 ? _rows.Count : PageList.SelectedIndex + 1;
        string shortName = Path.GetFileName(pick.FileName);
        for (int i = 0; i < otherCount; i++)
        {
            var item = new PageRestructureItem
            {
                SourceFilePath = pick.FileName,
                SourcePageIndexZeroBased = i,
                DisplayLabel = $"{shortName} \u2014 Page {i + 1}"
            };
            _rows.Insert(insertAt + i, new OrganizePageRow(item, insertAt + i + 1));
        }
        RefreshIndices(insertAt);
    }

    private void DeleteSelected_Click(object sender, RoutedEventArgs e)
    {
        if (_rows.Count <= 1)
        {
            System.Windows.MessageBox.Show("A PDF must have at least one page.", "Organize Pages", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        int idx = PageList.SelectedIndex;
        if (idx < 0) return;
        _rows.RemoveAt(idx);
        RefreshIndices(Math.Min(idx, _rows.Count - 1));
    }

    private void ApplyInPlace_Click(object sender, RoutedEventArgs e) { ApplyInPlace = true; DialogResult = true; }
    private void SaveAsCopy_Click(object sender, RoutedEventArgs e) { ApplyInPlace = false; DialogResult = true; }
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
