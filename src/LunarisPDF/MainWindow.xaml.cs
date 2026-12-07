using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using LunarisPDF.Dialogs;
using LunarisPDF.Helpers;
using LunarisPDF.Models;
using LunarisPDF.Services;

namespace LunarisPDF;

public sealed record ThumbnailItem(int PageNumber, string Label, BitmapSource Image);

public partial class MainWindow : Window
{
    private readonly PdfRenderService _renderer = new();
    private readonly PdfToolsService _tools = new();
    private readonly PdfOptimizerService _optimizer = new();
    private readonly PdfSearchService _search = new();
    private readonly PdfPrintService _printer = new();
    private readonly UpdateService _updater = new();

    private readonly List<DocumentTabState> _tabs = new();
    private readonly ObservableCollection<ThumbnailItem> _thumbnails = new();
    private readonly ObservableCollection<SearchHit> _searchHits = new();
    private readonly ObservableCollection<string> _recentFiles = new();

    private DocumentTabState? _activeTab;
    private AppSettings _settings = new();
    private UpdateInfo? _pendingUpdate;
    private bool _suppressThumbSelection;
    private bool _isFullScreen;

    public MainWindow()
    {
        InitializeComponent();
        ThumbnailList.ItemsSource = _thumbnails;
        SearchResultsList.ItemsSource = _searchHits;
        RecentFilesList.ItemsSource = _recentFiles;

        _settings = AppSettings.Load();
        ReadingModeCombo.SelectedIndex = (int)_settings.ReadingMode;
        SidebarColumn.Width = _settings.ShowThumbnails ? new GridLength(215) : new GridLength(0);
        ToolsColumn.Width = _settings.ShowToolsPanel ? new GridLength(236) : new GridLength(0);
        AutoUpdateMenuItem.IsChecked = _settings.AutoCheckUpdates;
        UpdateSpreadButtonLabel();
        RefreshRecentFilesUi();
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindows11DarkChrome(this);
    }

    public void RunPostStartupChecks()
    {
        if (!string.Equals(_settings.LastSeenVersion, App.CurrentVersion, StringComparison.OrdinalIgnoreCase))
        {
            _settings.LastSeenVersion = App.CurrentVersion;
            _settings.Save();
            Dispatcher.BeginInvoke(() => new WhatsNewDialog { Owner = this }.ShowDialog());
        }

        if (_settings.AutoCheckUpdates)
            _ = CheckForUpdatesAsync(silentIfUpToDate: true);
    }

    private void RefreshRecentFilesUi()
    {
        _recentFiles.Clear();
        foreach (var f in _settings.RecentFiles.Where(File.Exists))
            _recentFiles.Add(f);
        if (_recentFiles.Count == 0)
            _recentFiles.Add("(No recent PDF files yet — drag & drop a PDF anywhere or click Open PDF)");
    }

    private void UpdateSpreadButtonLabel()
    {
        SpreadBtn.Content = _settings.TwoPageView ? "1-Page" : "2-Page";
    }

    private async Task CheckForUpdatesAsync(bool silentIfUpToDate)
    {
        var info = await _updater.CheckForUpdatesAsync();
        if (info == null)
        {
            if (!silentIfUpToDate)
                System.Windows.MessageBox.Show("Could not reach GitHub Releases. Please check your internet connection.", "Update Check", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (info.IsUpdateAvailable)
        {
            _pendingUpdate = info;
            UpdateBannerText.Text = $"Lunaris PDF v{info.LatestVersion} is available! Click Download Update to install the latest release.";
            UpdateBanner.Visibility = Visibility.Visible;
        }
        else if (!silentIfUpToDate)
        {
            System.Windows.MessageBox.Show($"You are running the latest version of Lunaris PDF (v{App.CurrentVersion}).", "Up to Date", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    public void RestorePreviousSession()
    {
        if (!_settings.RestoreSessionOnStartup) return;
        foreach (var item in _settings.LastOpenTabs)
            if (File.Exists(item.FilePath)) OpenPdfFile(item.FilePath, item.CurrentPage, item.Zoom);
    }

    public void OpenPdfFile(string filePath, int startPage = 1, double zoom = 1.0)
    {
        var validation = SecurityService.ValidatePdfFile(filePath);
        if (!validation.IsValid)
        {
            System.Windows.MessageBox.Show(validation.Message, "Security Check — Lunaris PDF", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (validation.IsLargeFile)
        {
            var res = System.Windows.MessageBox.Show("This PDF is larger than 250 MB. Continue opening?", "Large File Warning", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (res != MessageBoxResult.Yes) return;
        }

        string fullPath = Path.GetFullPath(filePath);
        var existing = _tabs.FirstOrDefault(t => t.FilePath.Equals(fullPath, StringComparison.OrdinalIgnoreCase));
        if (existing != null) { ActivateTab(existing); return; }

        try
        {
            int count = _renderer.GetPageCount(fullPath);
            var tab = new DocumentTabState
            {
                FilePath = fullPath,
                FileSizeBytes = new FileInfo(fullPath).Length,
                PageCount = count,
                CurrentPage = Math.Clamp(startPage, 1, Math.Max(1, count)),
                Zoom = Math.Clamp(zoom, 0.5, 3.0)
            };
            _tabs.Add(tab);
            _settings.RecordRecentFile(fullPath);
            RefreshRecentFilesUi();
            RebuildTabStrip();
            ActivateTab(tab);
            SetStatus($"Opened {tab.Title} • {count} pages • {tab.FileSizeBytes / 1024.0:F1} KB");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"Could not open PDF:\n{ex.Message}", "Lunaris PDF", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RebuildTabStrip()
    {
        TabStrip.Children.Clear();
        bool onHome = HomeOverlay.Visibility == Visibility.Visible;
        HomeTabBtn.Background = onHome ? (System.Windows.Media.Brush)FindResource("BgElevatedBrush") : System.Windows.Media.Brushes.Transparent;

        foreach (var tab in _tabs)
        {
            bool isActive = !onHome && tab == _activeTab;
            var btn = new System.Windows.Controls.Button
            {
                Content = $"{tab.Title}  ×",
                Style = (Style)FindResource("ToolbarButton"),
                Background = isActive ? (System.Windows.Media.Brush)FindResource("BgElevatedBrush") : System.Windows.Media.Brushes.Transparent,
                Margin = new Thickness(0, 0, 4, 0),
                ToolTip = "Left-click to switch • Right-click to close tab",
                Tag = tab
            };
            btn.Click += (_, _) => ActivateTab(tab);
            btn.MouseRightButtonUp += (_, _) => CloseTab(tab);
            TabStrip.Children.Add(btn);
        }
    }

    private void CloseTab(DocumentTabState tab)
    {
        _tabs.Remove(tab);
        if (_activeTab == tab) _activeTab = _tabs.LastOrDefault();
        if (_activeTab != null) ActivateTab(_activeTab);
        else ShowHomeView();
    }

    private void ShowHomeView()
    {
        HomeOverlay.Visibility = Visibility.Visible;
        Title = "Lunaris PDF — Home";
        RebuildTabStrip();
    }

    private void ActivateTab(DocumentTabState tab)
    {
        _activeTab = tab;
        HomeOverlay.Visibility = Visibility.Collapsed;
        Title = $"{tab.Title} — Lunaris PDF";
        RebuildTabStrip();
        RenderActivePage();
        _ = LoadThumbnailsAsync(tab);
    }

    private void RenderActivePage()
    {
        if (_activeTab == null || _activeTab.PageCount == 0) return;

        var mode = (ReadingMode)Math.Max(0, ReadingModeCombo.SelectedIndex);
        PageImage.Source = _renderer.RenderPage(_activeTab.FilePath, _activeTab.CurrentPage - 1, _activeTab.Zoom, mode);

        if (_settings.TwoPageView && _activeTab.CurrentPage < _activeTab.PageCount)
        {
            SecondPageImage.Source = _renderer.RenderPage(_activeTab.FilePath, _activeTab.CurrentPage, _activeTab.Zoom, mode);
            SecondPageBorder.Visibility = Visibility.Visible;
        }
        else
        {
            SecondPageImage.Source = null;
            SecondPageBorder.Visibility = Visibility.Collapsed;
        }

        PageJumpBox.Text = _activeTab.CurrentPage.ToString();
        TotalPagesText.Text = $"/ {_activeTab.PageCount}";
        ZoomIndicator.Text = $"{(int)(_activeTab.Zoom * 100)}%";

        _suppressThumbSelection = true;
        if (_activeTab.CurrentPage - 1 < _thumbnails.Count)
            ThumbnailList.SelectedIndex = _activeTab.CurrentPage - 1;
        _suppressThumbSelection = false;
    }

    private async Task LoadThumbnailsAsync(DocumentTabState tab)
    {
        _thumbnails.Clear();
        int cap = Math.Min(tab.PageCount, 120);
        for (int i = 0; i < cap; i++)
        {
            int idx = i;
            if (_activeTab != tab) return;
            var thumb = await Task.Run(() => _renderer.RenderThumbnail(tab.FilePath, idx));
            _thumbnails.Add(new ThumbnailItem(idx + 1, $"Page {idx + 1}", thumb));
        }
    }

    private void SetStatus(string message) => StatusText.Text = message;

    private bool RequireActiveDocument()
    {
        if (_activeTab != null && HomeOverlay.Visibility != Visibility.Visible) return true;
        if (_activeTab != null) { ActivateTab(_activeTab); return true; }
        System.Windows.MessageBox.Show("Please open a PDF file first.", "Lunaris PDF", MessageBoxButton.OK, MessageBoxImage.Information);
        return false;
    }

    // --- Menu, Home & Window Actions ---

    private void HomeTab_Click(object sender, RoutedEventArgs e) => ShowHomeView();
    private void Exit_Click(object sender, RoutedEventArgs e) => Close();
    private void FocusSearch_Click(object sender, RoutedEventArgs e) { SearchBox.Focus(); SearchBox.SelectAll(); }

    private void RecentFilesList_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (RecentFilesList.SelectedItem is string path && File.Exists(path))
            OpenPdfFile(path);
    }

    private void CloseActiveTab_Click(object sender, RoutedEventArgs e) { if (_activeTab != null) CloseTab(_activeTab); }
    private void CloseAllTabs_Click(object sender, RoutedEventArgs e) { _tabs.Clear(); _activeTab = null; ShowHomeView(); }

    private void PrevTab_Click(object sender, RoutedEventArgs e)
    {
        if (_tabs.Count < 2 || _activeTab == null) return;
        int idx = (_tabs.IndexOf(_activeTab) - 1 + _tabs.Count) % _tabs.Count;
        ActivateTab(_tabs[idx]);
    }

    private void NextTab_Click(object sender, RoutedEventArgs e)
    {
        if (_tabs.Count < 2 || _activeTab == null) return;
        int idx = (_tabs.IndexOf(_activeTab) + 1) % _tabs.Count;
        ActivateTab(_tabs[idx]);
    }

    private void Properties_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var meta = _tools.ReadMetadata(_activeTab!.FilePath);
        new DocumentPropertiesDialog(meta) { Owner = this }.ShowDialog();
    }

    private void Preferences_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new PreferencesDialog(_settings) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            AutoUpdateMenuItem.IsChecked = _settings.AutoCheckUpdates;
            UpdateSpreadButtonLabel();
            if (dlg.RecentCleared) RefreshRecentFilesUi();
            RenderActivePage();
        }
    }

    private void ToggleAutoUpdate_Click(object sender, RoutedEventArgs e) { _settings.AutoCheckUpdates = AutoUpdateMenuItem.IsChecked; _settings.Save(); }
    private async void CheckUpdatesMenu_Click(object sender, RoutedEventArgs e) => await CheckForUpdatesAsync(silentIfUpToDate: false);
    private void DownloadUpdate_Click(object sender, RoutedEventArgs e) => SecurityService.OpenTrustedUrl(_pendingUpdate?.DownloadPageUrl ?? App.ReleasesUrl);
    private void DismissUpdate_Click(object sender, RoutedEventArgs e) => UpdateBanner.Visibility = Visibility.Collapsed;
    private void WhatsNew_Click(object sender, RoutedEventArgs e) => new WhatsNewDialog { Owner = this }.ShowDialog();

    private async void About_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new AboutDialog { Owner = this };
        dlg.ShowDialog();
        if (dlg.RequestUpdateCheck) await CheckForUpdatesAsync(silentIfUpToDate: false);
    }

    // --- File, Export & Copy Actions ---

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "PDF Documents (*.pdf)|*.pdf", Multiselect = true };
        if (dlg.ShowDialog() == true)
            foreach (var f in dlg.FileNames) OpenPdfFile(f);
    }

    private void SaveAsCopy_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = $"{Path.GetFileNameWithoutExtension(_activeTab!.FilePath)}_copy.pdf" };
        if (save.ShowDialog() != true) return;
        File.Copy(_activeTab.FilePath, save.FileName, overwrite: true);
        SetStatus($"Saved copy to {Path.GetFileName(save.FileName)}");
    }

    private void CopyPageText_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        string txt = _search.GetPageText(_activeTab!.FilePath, _activeTab.CurrentPage);
        System.Windows.Clipboard.SetText(txt);
        SetStatus($"Copied text from page {_activeTab.CurrentPage} to clipboard.");
    }

    private async void ExportPng_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        using var folderDlg = new System.Windows.Forms.FolderBrowserDialog { Description = "Select folder for exported PNG pages" };
        if (folderDlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;

        SetStatus("Exporting PDF pages to PNG...");
        int count = await Task.Run(() => _renderer.ExportAllPagesToPng(_activeTab!.FilePath, folderDlg.SelectedPath));
        SetStatus($"Exported {count} page(s) to {folderDlg.SelectedPath}");
        System.Windows.MessageBox.Show($"Exported {count} PNG image(s) to:\n{folderDlg.SelectedPath}", "Export Complete", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ExtractText_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var save = new Microsoft.Win32.SaveFileDialog { Filter = "Text File (*.txt)|*.txt", FileName = $"{Path.GetFileNameWithoutExtension(_activeTab!.FilePath)}.txt" };
        if (save.ShowDialog() != true) return;
        _search.ExtractAllTextToFile(_activeTab.FilePath, save.FileName);
        SetStatus($"Extracted all text to {Path.GetFileName(save.FileName)}");
    }

    // --- Open-Source Comment & Markup Tools ---

    private void AddText_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var dlg = new AddTextDialog { Owner = this };
        if (dlg.ShowDialog() != true) return;

        var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = $"{Path.GetFileNameWithoutExtension(_activeTab!.FilePath)}_annotated.pdf" };
        if (save.ShowDialog() != true) return;

        _tools.AddTextAnnotation(_activeTab.FilePath, _activeTab.CurrentPage, dlg.TextValue, dlg.FontSizeValue, dlg.SelectedColor, dlg.SelectedPosition, save.FileName);
        OpenPdfFile(save.FileName, _activeTab.CurrentPage);
        SetStatus($"Added text annotation onto page {_activeTab.CurrentPage}.");
    }

    private void Highlight_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var dlg = new HighlightDialog { Owner = this };
        if (dlg.ShowDialog() != true) return;

        var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = $"{Path.GetFileNameWithoutExtension(_activeTab!.FilePath)}_highlighted.pdf" };
        if (save.ShowDialog() != true) return;

        _tools.AddHighlightBand(_activeTab.FilePath, _activeTab.CurrentPage, dlg.VerticalPercent, 26, dlg.SelectedColor, save.FileName);
        OpenPdfFile(save.FileName, _activeTab.CurrentPage);
        SetStatus($"Applied {dlg.SelectedColor.ToLower()} highlight onto page {_activeTab.CurrentPage}.");
    }

    private void StickyNote_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var dlg = new StickyNoteDialog { Owner = this };
        if (dlg.ShowDialog() != true) return;

        var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = $"{Path.GetFileNameWithoutExtension(_activeTab!.FilePath)}_noted.pdf" };
        if (save.ShowDialog() != true) return;

        _tools.AddStickyNote(_activeTab.FilePath, _activeTab.CurrentPage, dlg.AuthorName, dlg.NoteText, dlg.Corner, save.FileName);
        OpenPdfFile(save.FileName, _activeTab.CurrentPage);
        SetStatus($"Added sticky note onto page {_activeTab.CurrentPage}.");
    }

    // --- Core PDF Toolkit Commands ---

    private void Merge_Click(object sender, RoutedEventArgs e)
    {
        var open = new Microsoft.Win32.OpenFileDialog { Title = "Select 2 or more PDFs to merge", Filter = "PDF Documents (*.pdf)|*.pdf", Multiselect = true };
        if (open.ShowDialog() != true || open.FileNames.Length < 2) return;
        var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = "Merged_Lunaris.pdf" };
        if (save.ShowDialog() != true) return;
        _tools.MergePdfs(open.FileNames, save.FileName);
        OpenPdfFile(save.FileName);
        SetStatus($"Merged {open.FileNames.Length} files into {Path.GetFileName(save.FileName)}");
    }

    private void Split_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var prompt = new InputPromptDialog("Extract / Split Pages", $"Enter page ranges (1-{_activeTab!.PageCount}), e.g. 1-3, 5:", "1") { Owner = this };
        if (prompt.ShowDialog() != true) return;
        var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = $"{Path.GetFileNameWithoutExtension(_activeTab.FilePath)}_extracted.pdf" };
        if (save.ShowDialog() != true) return;
        try
        {
            _tools.ExtractPages(_activeTab.FilePath, prompt.ResponseText, save.FileName);
            OpenPdfFile(save.FileName);
            SetStatus($"Extracted pages ({prompt.ResponseText}) to {Path.GetFileName(save.FileName)}");
        }
        catch (Exception ex) { System.Windows.MessageBox.Show(ex.Message, "Split Failed", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private async void Optimize_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var dlg = new OptimizeDialog { Owner = this };
        if (dlg.ShowDialog() != true) return;
        var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = $"{Path.GetFileNameWithoutExtension(_activeTab!.FilePath)}_optimized.pdf" };
        if (save.ShowDialog() != true) return;

        SetStatus("Optimizing PDF locally...");
        var result = await Task.Run(() => _optimizer.Optimize(_activeTab.FilePath, save.FileName, dlg.SelectedPreset));
        OpenPdfFile(result.OutputPath);
        string msg = $"Optimized: {result.OriginalBytes / 1024.0:F1} KB → {result.OptimizedBytes / 1024.0:F1} KB ({result.SavingsPercent:F1}% smaller)";
        SetStatus(msg);
        System.Windows.MessageBox.Show(msg, "PDF Optimized — Lunaris PDF", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void Watermark_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var prompt = new InputPromptDialog("Add Watermark & Page Numbers", "Watermark text (leave blank for page numbers only):", "CONFIDENTIAL") { Owner = this };
        if (prompt.ShowDialog() != true) return;
        var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = $"{Path.GetFileNameWithoutExtension(_activeTab!.FilePath)}_watermarked.pdf" };
        if (save.ShowDialog() != true) return;
        _tools.AddWatermarkAndPageNumbers(_activeTab.FilePath, prompt.ResponseText, true, save.FileName);
        OpenPdfFile(save.FileName);
        SetStatus("Applied watermark and page numbers.");
    }

    private void Sign_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var pickImg = new Microsoft.Win32.OpenFileDialog { Title = "Select Signature Image (PNG/JPG)", Filter = "Images (*.png;*.jpg)|*.png;*.jpg" };
        if (pickImg.ShowDialog() != true) return;
        var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = $"{Path.GetFileNameWithoutExtension(_activeTab!.FilePath)}_signed.pdf" };
        if (save.ShowDialog() != true) return;
        _tools.StampSignatureImage(_activeTab.FilePath, _activeTab.CurrentPage, pickImg.FileName, save.FileName);
        OpenPdfFile(save.FileName, _activeTab.CurrentPage);
        SetStatus($"Stamped signature onto page {_activeTab.CurrentPage}.");
    }

    private void Protect_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var dlg = new ProtectDialog { Owner = this };
        if (dlg.ShowDialog() != true) return;
        var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = $"{Path.GetFileNameWithoutExtension(_activeTab!.FilePath)}_protected.pdf" };
        if (save.ShowDialog() != true) return;
        _tools.ProtectPdf(_activeTab.FilePath, dlg.Password, dlg.Password, dlg.AllowPrint, dlg.AllowCopy, save.FileName);
        SetStatus($"Saved encrypted PDF: {Path.GetFileName(save.FileName)}");
    }

    private void ImagesToPdf_Click(object sender, RoutedEventArgs e)
    {
        var open = new Microsoft.Win32.OpenFileDialog { Title = "Select Images to Convert to PDF", Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp", Multiselect = true };
        if (open.ShowDialog() != true || open.FileNames.Length == 0) return;
        var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = "Images_Lunaris.pdf" };
        if (save.ShowDialog() != true) return;
        _tools.ImagesToPdf(open.FileNames, save.FileName);
        OpenPdfFile(save.FileName);
        SetStatus($"Converted {open.FileNames.Length} image(s) to PDF.");
    }

    private void PrintToPdf_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var save = new Microsoft.Win32.SaveFileDialog { Title = "Print to PDF", Filter = "PDF Document (*.pdf)|*.pdf", FileName = $"{Path.GetFileNameWithoutExtension(_activeTab!.FilePath)}_printed.pdf" };
        if (save.ShowDialog() != true) return;
        try
        {
            _printer.PrintToPdf(_activeTab.FilePath, save.FileName, (ReadingMode)ReadingModeCombo.SelectedIndex == ReadingMode.InkSaver);
            SetStatus($"Printed to PDF: {Path.GetFileName(save.FileName)}");
        }
        catch (Exception ex) { System.Windows.MessageBox.Show(ex.Message, "Print to PDF", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        _printer.PrintDocumentInteractive(_activeTab!.FilePath, (ReadingMode)ReadingModeCombo.SelectedIndex == ReadingMode.InkSaver);
    }

    private void Search_Click(object sender, RoutedEventArgs e) => RunSearch();
    private void SearchBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e) { if (e.Key == Key.Enter) RunSearch(); }

    private void RunSearch()
    {
        if (!RequireActiveDocument()) return;
        string q = SearchBox.Text.Trim();
        if (string.IsNullOrEmpty(q)) return;

        var hits = _search.Search(_activeTab!.FilePath, q);
        _searchHits.Clear();
        foreach (var h in hits) _searchHits.Add(h);
        if (hits.Count == 0) { SetStatus($"No matches for '{q}'."); return; }

        _settings.ShowThumbnails = true;
        SidebarColumn.Width = new GridLength(215);
        LeftSidebarTabs.SelectedIndex = 1;
        _activeTab.CurrentPage = hits[0].PageNumber;
        RenderActivePage();
        SetStatus($"Found {hits.Count} match(es) for '{q}'.");
    }

    private void SearchResultsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_activeTab == null || SearchResultsList.SelectedItem is not SearchHit hit) return;
        _activeTab.CurrentPage = hit.PageNumber;
        RenderActivePage();
    }

    // --- View, Zoom, Spread & Rotation ---

    private void ToggleSidebar_Click(object sender, RoutedEventArgs e) { _settings.ShowThumbnails = !_settings.ShowThumbnails; SidebarColumn.Width = _settings.ShowThumbnails ? new GridLength(215) : new GridLength(0); }
    private void ToggleToolsPanel_Click(object sender, RoutedEventArgs e) { _settings.ShowToolsPanel = !_settings.ShowToolsPanel; ToolsColumn.Width = _settings.ShowToolsPanel ? new GridLength(236) : new GridLength(0); }
    private void SinglePage_Click(object sender, RoutedEventArgs e) { _settings.TwoPageView = false; UpdateSpreadButtonLabel(); RenderActivePage(); }
    private void TwoPage_Click(object sender, RoutedEventArgs e) { _settings.TwoPageView = true; UpdateSpreadButtonLabel(); RenderActivePage(); }
    private void ToggleTwoPage_Click(object sender, RoutedEventArgs e) { _settings.TwoPageView = !_settings.TwoPageView; UpdateSpreadButtonLabel(); RenderActivePage(); }

    private void FitWidth_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTab == null) return;
        double avail = Math.Max(400, PageScroller.ActualWidth - 64);
        if (_settings.TwoPageView) avail /= 2.05;
        _activeTab.Zoom = Math.Clamp(avail / 1100.0, 0.5, 2.5);
        RenderActivePage();
    }

    private void FitPage_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTab == null) return;
        double availH = Math.Max(400, PageScroller.ActualHeight - 56);
        _activeTab.Zoom = Math.Clamp(availH / 1550.0, 0.5, 2.5);
        RenderActivePage();
    }

    private void FullScreen_Click(object sender, RoutedEventArgs e)
    {
        _isFullScreen = !_isFullScreen;
        WindowStyle = _isFullScreen ? WindowStyle.None : WindowStyle.SingleBorderWindow;
        WindowState = _isFullScreen ? WindowState.Maximized : WindowState.Normal;
    }

    private void PageJumpBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Enter || _activeTab == null) return;
        if (int.TryParse(PageJumpBox.Text.Trim(), out int target))
        {
            _activeTab.CurrentPage = Math.Clamp(target, 1, _activeTab.PageCount);
            RenderActivePage();
        }
    }

    private void PrevPage_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTab == null || _activeTab.CurrentPage <= 1) return;
        _activeTab.CurrentPage = Math.Max(1, _activeTab.CurrentPage - (_settings.TwoPageView ? 2 : 1));
        RenderActivePage();
    }

    private void NextPage_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTab == null || _activeTab.CurrentPage >= _activeTab.PageCount) return;
        _activeTab.CurrentPage = Math.Min(_activeTab.PageCount, _activeTab.CurrentPage + (_settings.TwoPageView ? 2 : 1));
        RenderActivePage();
    }

    private void ZoomIn_Click(object sender, RoutedEventArgs e) { if (_activeTab == null) return; _activeTab.Zoom = Math.Min(3.0, _activeTab.Zoom + 0.2); RenderActivePage(); }
    private void ZoomOut_Click(object sender, RoutedEventArgs e) { if (_activeTab == null) return; _activeTab.Zoom = Math.Max(0.5, _activeTab.Zoom - 0.2); RenderActivePage(); }
    private void ResetZoom_Click(object sender, RoutedEventArgs e) { if (_activeTab == null) return; _activeTab.Zoom = 1.0; RenderActivePage(); }

    private void RotatePage_Click(object sender, RoutedEventArgs e) => RotateCurrentPage(90);
    private void RotatePageCcw_Click(object sender, RoutedEventArgs e) => RotateCurrentPage(-90);

    private void RotateCurrentPage(int degrees)
    {
        if (!RequireActiveDocument()) return;
        string tempOut = SecurityService.CreatePrivateTempPdfPath();
        try
        {
            _tools.RotatePage(_activeTab!.FilePath, _activeTab.CurrentPage, degrees, tempOut);
            SecurityService.AtomicReplaceFile(tempOut, _activeTab.FilePath);
            RenderActivePage();
            SetStatus($"Rotated page {_activeTab.CurrentPage} by {degrees}°.");
        }
        finally { SecurityService.SafeDeleteFile(tempOut); }
    }

    private void DeletePage_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        if (System.Windows.MessageBox.Show($"Delete page {_activeTab!.CurrentPage} from {_activeTab.Title}?", "Confirm Page Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        string tempOut = SecurityService.CreatePrivateTempPdfPath();
        try
        {
            _tools.DeletePage(_activeTab.FilePath, _activeTab.CurrentPage, tempOut);
            SecurityService.AtomicReplaceFile(tempOut, _activeTab.FilePath);
            _activeTab.PageCount = _renderer.GetPageCount(_activeTab.FilePath);
            _activeTab.CurrentPage = Math.Min(_activeTab.CurrentPage, _activeTab.PageCount);
            RenderActivePage();
            _ = LoadThumbnailsAsync(_activeTab);
            SetStatus("Deleted page and updated document.");
        }
        catch (Exception ex) { System.Windows.MessageBox.Show(ex.Message, "Lunaris PDF", MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { SecurityService.SafeDeleteFile(tempOut); }
    }

    private void ReadingModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        _settings.ReadingMode = (ReadingMode)Math.Max(0, ReadingModeCombo.SelectedIndex);
        RenderActivePage();
    }

    private void ThumbnailList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressThumbSelection || _activeTab == null || ThumbnailList.SelectedItem is not ThumbnailItem item) return;
        _activeTab.CurrentPage = item.PageNumber;
        RenderActivePage();
    }

    private void Window_DragOver(object sender, System.Windows.DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop) ? System.Windows.DragDropEffects.Copy : System.Windows.DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, System.Windows.DragEventArgs e)
    {
        if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] files)
            foreach (var f in files.Where(x => x.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))) OpenPdfFile(f);
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.F11) { FullScreen_Click(sender, e); return; }
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.O: Open_Click(sender, e); break;
                case Key.F: FocusSearch_Click(sender, e); break;
                case Key.P: Print_Click(sender, e); break;
                case Key.D: Properties_Click(sender, e); break;
                case Key.K: Preferences_Click(sender, e); break;
                case Key.W: CloseActiveTab_Click(sender, e); break;
                case Key.OemPlus or Key.Add: ZoomIn_Click(sender, e); break;
                case Key.OemMinus or Key.Subtract: ZoomOut_Click(sender, e); break;
                case Key.D0: ResetZoom_Click(sender, e); break;
            }
        }
        else if (e.Key == Key.PageDown || e.Key == Key.Right) NextPage_Click(sender, e);
        else if (e.Key == Key.PageUp || e.Key == Key.Left) PrevPage_Click(sender, e);
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _settings.LastOpenTabs = _tabs.Select(t => new DocumentSessionItem { FilePath = t.FilePath, CurrentPage = t.CurrentPage, Zoom = t.Zoom }).ToList();
        _settings.Save();
    }
}
