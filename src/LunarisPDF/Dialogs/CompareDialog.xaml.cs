using System.IO;
using System.Windows;
using LunarisPDF.Helpers;
using LunarisPDF.Models;
using LunarisPDF.Services;

namespace LunarisPDF.Dialogs;

public partial class CompareDialog : Window
{
    private readonly PdfRenderService _renderer = new();
    private readonly PdfSearchService _search = new();
    private readonly string _fileA;
    private readonly string _fileB;
    private readonly int _maxPages;
    private int _currentPage = 1;

    public CompareDialog(string fileA, string fileB)
    {
        InitializeComponent();
        _fileA = fileA;
        _fileB = fileB;
        LeftTitle.Text = $"Left: {Path.GetFileName(fileA)}";
        RightTitle.Text = $"Right: {Path.GetFileName(fileB)}";
        _maxPages = Math.Max(_renderer.GetPageCount(fileA), _renderer.GetPageCount(fileB));
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindows11DarkChrome(this);
        RenderPair();
    }

    private void RenderPair()
    {
        int countA = _renderer.GetPageCount(_fileA);
        int countB = _renderer.GetPageCount(_fileB);
        LeftImg.Source = _currentPage <= countA ? _renderer.RenderPage(_fileA, _currentPage - 1, 0.9, ReadingMode.Daylight) : null;
        RightImg.Source = _currentPage <= countB ? _renderer.RenderPage(_fileB, _currentPage - 1, 0.9, ReadingMode.Daylight) : null;
        PageLabel.Text = $"Page {_currentPage} / {_maxPages}";
        DiffSummary.Text = _search.ComparePageText(_fileA, _fileB, _currentPage);
    }

    private void Prev_Click(object sender, RoutedEventArgs e) { if (_currentPage > 1) { _currentPage--; RenderPair(); } }
    private void Next_Click(object sender, RoutedEventArgs e) { if (_currentPage < _maxPages) { _currentPage++; RenderPair(); } }
}
