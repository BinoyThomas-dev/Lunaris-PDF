using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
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
    private readonly PdfOcrService _ocr = new();
    private readonly OfficeConversionService _converter = new();
    private readonly UpdateService _updater = new();

    private readonly List<DocumentTabState> _tabs = new();
    private readonly ObservableCollection<ThumbnailItem> _thumbnails = new();
    private readonly ObservableCollection<SearchHit> _searchHits = new();
    private readonly ObservableCollection<string> _recentFiles = new();
    private readonly Dictionary<string, string> _undoBackups = new(StringComparer.OrdinalIgnoreCase);

    private DocumentTabState? _activeTab;
    private AppSettings _settings = new();
    private UpdateInfo? _pendingUpdate;
    private CancellationTokenSource? _thumbCts;
    private bool _suppressThumbSelection;
    private bool _isFullScreen;

    public MainWindow()
    {
        InitializeComponent();
        ThumbnailList.ItemsSource = _thumbnails;
        SearchResultsList.ItemsSource = _searchHits;
        RecentFilesList.ItemsSource = _recentFiles;

        _settings = AppSettings.Load();
        SidebarColumn.Width = _settings.ShowThumbnails ? new GridLength(216) : new GridLength(0);
        ToolsColumn.Width = _settings.ShowToolsPanel ? new GridLength(258) : new GridLength(0);
        AutoUpdateMenuItem.IsChecked = _settings.AutoCheckUpdates;

        ConfigureStoreAwareUi();
        UpdateSpreadButtonLabel();
        UpdateReadingModeButtonLabel();
        RefreshRecentFilesUi();
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindows11DarkChrome(this);
    }

    private void ConfigureStoreAwareUi()
    {
        bool isStore = StoreEnvironmentService.IsMicrosoftStoreInstall;
        string hwHint = StoreEnvironmentService.IsLowHardwareMachine ? " â€¢ Eco Mode" : "";
        VersionStatusText.Text = isStore
            ? $"Blue Moon Foundation â€¢ v{App.CurrentVersion} â€¢ Microsoft Store{hwHint}"
            : $"Blue Moon Foundation â€¢ v{App.CurrentVersion}{hwHint}";

        HomeSubtitleText.Text = isStore
            ? "Blue Moon Foundation â€¢ Microsoft Store Edition (Automatic Background Updates)"
            : "Blue Moon Foundation â€¢ 100% Offline PDF Reader, Converter & Studio";

        if (isStore)
        {
            AutoUpdateMenuItem.Visibility = Visibility.Collapsed;
            CheckUpdatesMenuItem.Header = "Updates Managed by Microsoft Store...";
            UpdateBanner.Visibility = Visibility.Collapsed;
        }
    }

    public void RunPostStartupChecks()
    {
        SecurityService.CleanupStaleTempFiles();
        if (!string.Equals(_settings.LastSeenVersion, App.CurrentVersion, StringComparison.OrdinalIgnoreCase))
        {
            _settings.LastSeenVersion = App.CurrentVersion;
            _settings.Save();
            Dispatcher.BeginInvoke(() => new WhatsNewDialog { Owner = this }.ShowDialog());
        }

        // Only poll GitHub Releases for standalone installs; Store installs update silently via Windows Store.
        if (!StoreEnvironmentService.IsMicrosoftStoreInstall && _settings.AutoCheckUpdates)
            _ = CheckForUpdatesAsync(silentIfUpToDate: true);
    }

    private void RefreshRecentFilesUi()
    {
        _recentFiles.Clear();
        foreach (var f in _settings.RecentFiles.Where(File.Exists)) _recentFiles.Add(f);
        if (_recentFiles.Count == 0)
            _recentFiles.Add("(No recent PDF files yet â€” drag & drop a PDF or Office document anywhere, or click Open PDF)");
    }

    private void UpdateSpreadButtonLabel() => SpreadBtn.Content = _settings.TwoPageView ? "1-Page" : "2-Page";

    private void UpdateReadingModeButtonLabel()
    {
        ReadingModeCycleBtn.Content = _settings.ReadingMode switch
        {
            ReadingMode.Sepia => "ðŸ“œ Sepia",
            ReadingMode.SmartDark => "â˜¾ Smart Dark",
            ReadingMode.InkSaver => "ðŸ–¨ Ink Saver",
            _ => "â˜€ Daylight"
        };
    }

    private void CycleReadingMode_Click(object sender, RoutedEventArgs e)
    {
        _settings.ReadingMode = (ReadingMode)(((int)_settings.ReadingMode + 1) % 4);
        UpdateReadingModeButtonLabel();
        RenderActivePage();
    }

    private void SearchBox_GotFocus(object sender, RoutedEventArgs e) =>
        SearchPillBorder.BorderBrush = (System.Windows.Media.Brush)FindResource("BorderFocusBrush");

    private void SearchBox_LostFocus(object sender, RoutedEventArgs e) =>
        SearchPillBorder.BorderBrush = (System.Windows.Media.Brush)FindResource("BorderSubtleBrush");

    private async Task CheckForUpdatesAsync(bool silentIfUpToDate)
    {
        if (StoreEnvironmentService.IsMicrosoftStoreInstall)
        {
            if (!silentIfUpToDate)
            {
                var res = System.Windows.MessageBox.Show(
                    $"Lunaris PDF v{App.CurrentVersion} is installed from the Microsoft Store.\n\n" +
                    "Windows Store delivers updates automatically and silently in the background. Would you like to open the Microsoft Store listing now?",
                    "Microsoft Store Updates",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);
                if (res == MessageBoxResult.Yes)
                    SecurityService.OpenTrustedUrl(StoreEnvironmentService.StoreProductUri);
            }
            return;
        }

        var info = await _updater.CheckForUpdatesAsync();
        if (info == null)
        {
            if (!silentIfUpToDate) System.Windows.MessageBox.Show("Could not reach GitHub Releases.", "Update Check", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (info.IsUpdateAvailable)
        {
            _pendingUpdate = info;
            UpdateBannerText.Text = $"Lunaris PDF v{info.LatestVersion} is available! Click Download Update to install.";
            UpdateBanner.Visibility = Visibility.Visible;
        }
        else if (!silentIfUpToDate)
        {
            System.Windows.MessageBox.Show($"You are running the latest version (v{App.CurrentVersion}).", "Up to Date", MessageBoxButton.OK, MessageBoxImage.Information);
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
        if (!validation.IsValid) { System.Windows.MessageBox.Show(validation.Message, "Security Check", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        if (validation.IsLargeFile && System.Windows.MessageBox.Show("This PDF is larger than 250 MB. Continue opening?", "Large File", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        string fullPath = Path.GetFullPath(filePath);
        var existing = _tabs.FirstOrDefault(t => t.FilePath.Equals(fullPath, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            _renderer.InvalidateFileCache(fullPath);
            existing.PageCount = _renderer.GetPageCount(fullPath);
            existing.CurrentPage = Math.Clamp(startPage, 1, Math.Max(1, existing.PageCount));
            ActivateTab(existing);
            return;
        }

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
            SetStatus($"Opened {tab.Title} â€¢ {count} pages â€¢ {tab.FileSizeBytes / 1024.0:F1} KB");
        }
        catch (Exception ex) { System.Windows.MessageBox.Show($"Could not open PDF:\n{ex.Message}", "Lunaris PDF", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void RebuildTabStrip()
    {
        TabStrip.Children.Clear();
        bool onHome = HomeOverlay.Visibility == Visibility.Visible;
        HomeTabBtn.Background = onHome ? (System.Windows.Media.Brush)FindResource("BgElevatedBrush") : System.Windows.Media.Brushes.Transparent;

        foreach (var tab in _tabs)
        {
            bool isActive = !onHome && tab == _activeTab;

            var container = new Border
            {
                Background = isActive ? (System.Windows.Media.Brush)FindResource("BgElevatedBrush") : System.Windows.Media.Brushes.Transparent,
                BorderBrush = isActive ? (System.Windows.Media.Brush)FindResource("AccentBrush") : (System.Windows.Media.Brush)FindResource("BorderSubtleBrush"),
                BorderThickness = new Thickness(0, 0, 0, isActive ? 2 : 0),
                CornerRadius = new CornerRadius(7, 7, 0, 0),
                Padding = new Thickness(6, 2, 4, 2),
                Margin = new Thickness(0, 0, 5, 0)
            };

            var row = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var titleBtn = new System.Windows.Controls.Button
            {
                Content = tab.Title,
                Style = (Style)FindResource("ToolbarButton"),
                MinHeight = 24,
                Padding = new Thickness(4, 2, 6, 2),
                Margin = new Thickness(0)
            };
            titleBtn.Click += (_, _) => ActivateTab(tab);
            titleBtn.MouseDown += (_, args) => { if (args.ChangedButton == MouseButton.Middle) CloseTab(tab); };

            var closeBtn = new System.Windows.Controls.Button
            {
                Content = "Ã—",
                Style = (Style)FindResource("TabCloseButton"),
                ToolTip = $"Close {tab.Title}"
            };
            closeBtn.Click += (_, args) =>
            {
                args.Handled = true;
                CloseTab(tab);
            };

            row.Children.Add(titleBtn);
            row.Children.Add(closeBtn);
            container.Child = row;
            TabStrip.Children.Add(container);
        }
    }

    private void CloseTab(DocumentTabState tab)
    {
        _renderer.InvalidateFileCache(tab.FilePath);
        _tabs.Remove(tab);
        if (_activeTab == tab) _activeTab = _tabs.LastOrDefault();
        if (_activeTab != null) ActivateTab(_activeTab);
        else
        {
            _thumbCts?.Cancel();
            PageImage.Source = null;
            SecondPageImage.Source = null;
            SecondPageBorder.Visibility = Visibility.Collapsed;
            _thumbnails.Clear();
            _searchHits.Clear();
            PageJumpBox.Text = "0";
            TotalPagesText.Text = "/ 0";
            ShowHomeView();
            GC.Collect(0, GCCollectionMode.Optimized);
        }
    }

    private void ShowHomeView() { HomeOverlay.Visibility = Visibility.Visible; Title = "Lunaris PDF â€” Home"; RebuildTabStrip(); }

    private void ActivateTab(DocumentTabState tab)
    {
        _activeTab = tab;
        HomeOverlay.Visibility = Visibility.Collapsed;
        Title = $"{tab.Title} â€” Lunaris PDF";
        RebuildTabStrip();
        RenderActivePage();
        _ = LoadThumbnailsAsync(tab);
    }

    private void RenderActivePage()
    {
        if (_activeTab == null || _activeTab.PageCount == 0) return;
        PageImage.Source = _renderer.RenderPage(_activeTab.FilePath, _activeTab.CurrentPage - 1, _activeTab.Zoom, _settings.ReadingMode);

        if (_settings.TwoPageView && _activeTab.CurrentPage < _activeTab.PageCount)
        {
            SecondPageImage.Source = _renderer.RenderPage(_activeTab.FilePath, _activeTab.CurrentPage, _activeTab.Zoom, _settings.ReadingMode);
            SecondPageBorder.Visibility = Visibility.Visible;
        }
        else { SecondPageImage.Source = null; SecondPageBorder.Visibility = Visibility.Collapsed; }

        PageJumpBox.Text = _activeTab.CurrentPage.ToString();
        TotalPagesText.Text = $"/ {_activeTab.PageCount}";
        ZoomIndicator.Text = $"{(int)(_activeTab.Zoom * 100)}%";
        _suppressThumbSelection = true;
        if (_activeTab.CurrentPage - 1 < _thumbnails.Count) ThumbnailList.SelectedIndex = _activeTab.CurrentPage - 1;
        _suppressThumbSelection = false;
    }

    private async Task LoadThumbnailsAsync(DocumentTabState tab)
    {
        _thumbCts?.Cancel();
        _thumbCts = new CancellationTokenSource();
        var token = _thumbCts.Token;

        _thumbnails.Clear();
        int cap = Math.Min(tab.PageCount, StoreEnvironmentService.IsLowHardwareMachine ? 40 : 100);
        for (int i = 0; i < cap; i++)
        {
            if (token.IsCancellationRequested || _activeTab != tab) return;
            int idx = i;
            BitmapSource? thumb = null;
            try
            {
                thumb = await Task.Run(() => _renderer.RenderThumbnail(tab.FilePath, idx), token);
            }
            catch (OperationCanceledException) { return; }
            catch { continue; }

            if (token.IsCancellationRequested || _activeTab != tab) return;
            _thumbnails.Add(new ThumbnailItem(idx + 1, $"Page {idx + 1}", thumb));
            if (StoreEnvironmentService.IsLowHardwareMachine && i % 4 == 3)
                await Task.Delay(12, token).ContinueWith(_ => { }, TaskScheduler.Default);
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

    // =========================================================================
    // NEW v1.4.0: Bidirectional Office / Image Conversion Hub
    // =========================================================================

    private async void ConvertHub_Click(object sender, RoutedEventArgs e)
    {
        var hub = new ConvertHubDialog(_activeTab?.FilePath) { Owner = this };
        if (hub.ShowDialog() != true) return;

        switch (hub.SelectedAction)
        {
            case ConvertActionKind.WordToPdf:
                await RunOfficeToPdfAsync("Word Documents (*.docx;*.doc)|*.docx;*.doc", "Select Word Document");
                break;
            case ConvertActionKind.ExcelToPdf:
                await RunOfficeToPdfAsync("Excel Workbooks (*.xlsx;*.xls)|*.xlsx;*.xls", "Select Excel Workbook");
                break;
            case ConvertActionKind.PowerPointToPdf:
                await RunOfficeToPdfAsync("PowerPoint Presentations (*.pptx;*.ppt)|*.pptx;*.ppt", "Select PowerPoint Presentation");
                break;
            case ConvertActionKind.ImagesToPdf:
                RunImagesToPdf(hub.FitImagesToA4);
                break;
            case ConvertActionKind.PdfToWordEditable:
                await RunPdfToOfficeAsync("docx_editable");
                break;
            case ConvertActionKind.PdfToWordExact:
                await RunPdfToOfficeAsync("docx_exact");
                break;
            case ConvertActionKind.PdfToExcel:
                await RunPdfToOfficeAsync("xlsx");
                break;
            case ConvertActionKind.PdfToPowerPoint:
                await RunPdfToOfficeAsync("pptx");
                break;
            case ConvertActionKind.PdfToPng:
                await RunPdfToImagesAsync("png");
                break;
            case ConvertActionKind.PdfToJpg:
                await RunPdfToImagesAsync("jpg");
                break;
        }
    }

    private async void ConvertOfficeToPdf_Click(object sender, RoutedEventArgs e) =>
        await RunOfficeToPdfAsync("Office Files (*.docx;*.doc;*.xlsx;*.xls;*.pptx;*.ppt)|*.docx;*.doc;*.xlsx;*.xls;*.pptx;*.ppt", "Select Word, Excel, or PowerPoint File");

    private async void ExportWord_Click(object sender, RoutedEventArgs e) => await RunPdfToOfficeAsync("docx_editable");
    private async void ExportExcel_Click(object sender, RoutedEventArgs e) => await RunPdfToOfficeAsync("xlsx");
    private async void ExportPowerPoint_Click(object sender, RoutedEventArgs e) => await RunPdfToOfficeAsync("pptx");

    private async Task RunOfficeToPdfAsync(string filter, string title)
    {
        var open = new Microsoft.Win32.OpenFileDialog { Title = title, Filter = filter };
        if (open.ShowDialog() != true) return;
        await ConvertSingleOfficeFileToPdfAsync(open.FileName);
    }

    private async Task ConvertSingleOfficeFileToPdfAsync(string inputPath)
    {
        var check = SecurityService.ValidateOfficeFile(inputPath);
        if (!check.IsValid) { System.Windows.MessageBox.Show(check.Message, "Security Check", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

        var save = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save Converted PDF",
            Filter = "PDF Document (*.pdf)|*.pdf",
            FileName = $"{Path.GetFileNameWithoutExtension(inputPath)}.pdf"
        };
        if (save.ShowDialog() != true) return;

        try
        {
            SetStatus($"Converting {Path.GetFileName(inputPath)} â†’ PDF...");
            var res = await Task.Run(() => _converter.ConvertOfficeToPdf(inputPath, save.FileName));
            OpenPdfFile(res.OutputPath);
            SetStatus($"Converted to PDF ({res.PagesProcessed} pages) via {res.EngineUsed}.");
        }
        catch (Exception ex)
        {
            SetStatus("Conversion failed.");
            System.Windows.MessageBox.Show($"Could not convert file:\n{ex.Message}", "Office â†’ PDF Conversion", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async Task RunPdfToOfficeAsync(string mode)
    {
        string? srcPdf = _activeTab?.FilePath;
        if (string.IsNullOrEmpty(srcPdf))
        {
            var pick = new Microsoft.Win32.OpenFileDialog { Title = "Select PDF to Convert", Filter = "PDF Documents (*.pdf)|*.pdf" };
            if (pick.ShowDialog() != true) return;
            srcPdf = pick.FileName;
        }

        string stem = Path.GetFileNameWithoutExtension(srcPdf);
        (string filter, string ext, string label) = mode switch
        {
            "xlsx" => ("Excel Workbook (*.xlsx)|*.xlsx", ".xlsx", "Excel (.xlsx)"),
            "pptx" => ("PowerPoint Presentation (*.pptx)|*.pptx", ".pptx", "PowerPoint (.pptx)"),
            _ => ("Word Document (*.docx)|*.docx", ".docx", "Word (.docx)")
        };

        var save = new Microsoft.Win32.SaveFileDialog { Title = $"Export PDF to {label}", Filter = filter, FileName = $"{stem}{ext}" };
        if (save.ShowDialog() != true) return;

        try
        {
            SetStatus($"Exporting {Path.GetFileName(srcPdf)} â†’ {label}...");
            var res = await Task.Run(() => mode switch
            {
                "xlsx" => _converter.ConvertPdfToExcel(srcPdf, save.FileName),
                "pptx" => _converter.ConvertPdfToPowerPoint(srcPdf, save.FileName),
                "docx_exact" => _converter.ConvertPdfToWord(srcPdf, save.FileName, preserveVisualLayoutAsImages: true),
                _ => _converter.ConvertPdfToWord(srcPdf, save.FileName, preserveVisualLayoutAsImages: false)
            });
            SetStatus($"Exported {res.PagesProcessed} page(s) â†’ {Path.GetFileName(res.OutputPath)}");
            System.Windows.MessageBox.Show($"Export complete!\n\nFile: {res.OutputPath}\nEngine: {res.EngineUsed}\nPages: {res.PagesProcessed}", "Export Complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            SetStatus("Export failed.");
            System.Windows.MessageBox.Show($"Export failed:\n{ex.Message}", "PDF Export", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async Task RunPdfToImagesAsync(string format)
    {
        if (!RequireActiveDocument()) return;
        using var folderDlg = new System.Windows.Forms.FolderBrowserDialog { Description = $"Select folder for exported {format.ToUpperInvariant()} pages" };
        if (folderDlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        SetStatus($"Exporting PDF pages to {format.ToUpperInvariant()}...");
        int count = await Task.Run(() => _renderer.ExportAllPagesToImages(_activeTab!.FilePath, folderDlg.SelectedPath, format, 200));
        SetStatus($"Exported {count} {format.ToUpperInvariant()} page(s).");
        System.Windows.MessageBox.Show($"Exported {count} {format.ToUpperInvariant()} image(s) to:\n{folderDlg.SelectedPath}", "Export Complete", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // =========================================================================
    // NEW v1.4.0: Update, Restructure & Optimize PDF Studio + Undo (Ctrl+Z)
    // =========================================================================

    private async void OrganizePages_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var meta = _tools.ReadMetadata(_activeTab!.FilePath);
        var dlg = new OrganizePagesDialog(_activeTab.FilePath, _activeTab.PageCount, meta, _renderer) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        string targetPath = _activeTab.FilePath;
        if (!dlg.ApplyInPlace)
        {
            var save = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "PDF Document (*.pdf)|*.pdf",
                FileName = $"{Path.GetFileNameWithoutExtension(_activeTab.FilePath)}_restructured.pdf"
            };
            if (save.ShowDialog() != true) return;
            targetPath = save.FileName;
        }

        string tempOut = SecurityService.CreatePrivateTempPdfPath();
        string tempOpt = SecurityService.CreatePrivateTempPdfPath();
        try
        {
            SetStatus("Restructuring & updating PDF...");
            await Task.Run(() =>
            {
                _tools.RestructurePdf(dlg.ResultPlan, tempOut, dlg.NewTitle, dlg.NewAuthor, dlg.NewSubject);
                if (dlg.OptimizeOutput)
                {
                    _optimizer.Optimize(tempOut, tempOpt, OptimizationPreset.LosslessStructural);
                    SecurityService.AtomicReplaceFile(tempOpt, tempOut);
                }
            });

            if (dlg.ApplyInPlace)
            {
                if (_undoBackups.TryGetValue(_activeTab.FilePath, out var oldBackup))
                    SecurityService.SafeDeleteFile(oldBackup);
                _undoBackups[_activeTab.FilePath] = SecurityService.CreateUndoBackup(_activeTab.FilePath);

                SecurityService.AtomicReplaceFile(tempOut, _activeTab.FilePath);
                _renderer.InvalidateFileCache(_activeTab.FilePath);
                _activeTab.PageCount = _renderer.GetPageCount(_activeTab.FilePath);
                _activeTab.FileSizeBytes = new FileInfo(_activeTab.FilePath).Length;
                _activeTab.CurrentPage = Math.Clamp(_activeTab.CurrentPage, 1, Math.Max(1, _activeTab.PageCount));
                RenderActivePage();
                _ = LoadThumbnailsAsync(_activeTab);
                SetStatus($"Updated {_activeTab.Title} in place ({_activeTab.PageCount} pages). Press Ctrl+Z to undo.");
            }
            else
            {
                SecurityService.AtomicReplaceFile(tempOut, targetPath);
                OpenPdfFile(targetPath);
                SetStatus($"Saved restructured PDF: {Path.GetFileName(targetPath)}");
            }
        }
        catch (Exception ex)
        {
            SetStatus("Restructure failed.");
            System.Windows.MessageBox.Show($"Could not restructure PDF:\n{ex.Message}", "Organize Pages", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            SecurityService.SafeDeleteFile(tempOut);
            SecurityService.SafeDeleteFile(tempOpt);
        }
    }

    private void UndoLastEdit_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        if (!_undoBackups.TryGetValue(_activeTab!.FilePath, out var backupPath) || !File.Exists(backupPath))
        {
            SetStatus("No in-place edit available to undo for this document.");
            return;
        }
        try
        {
            File.Copy(backupPath, _activeTab.FilePath, overwrite: true);
            SecurityService.SafeDeleteFile(backupPath);
            _undoBackups.Remove(_activeTab.FilePath);
            _renderer.InvalidateFileCache(_activeTab.FilePath);
            _activeTab.PageCount = _renderer.GetPageCount(_activeTab.FilePath);
            _activeTab.CurrentPage = Math.Clamp(_activeTab.CurrentPage, 1, Math.Max(1, _activeTab.PageCount));
            RenderActivePage();
            _ = LoadThumbnailsAsync(_activeTab);
            SetStatus($"Restored previous version of {_activeTab.Title}.");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"Undo failed:\n{ex.Message}", "Undo", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // =========================================================================
    // Core Tools & Features
    // =========================================================================

    private void CreatePdf_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new CreatePdfDialog { Owner = this };
        if (dlg.ShowDialog() != true) return;
        var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = "NewDocument_Lunaris.pdf" };
        if (save.ShowDialog() != true) return;
        _tools.CreatePdfFromText(dlg.DocTitle, dlg.DocBody, save.FileName, dlg.DocAuthor, dlg.SelectedPageSize, dlg.SelectedFont);
        OpenPdfFile(save.FileName);
        SetStatus($"Created new PDF: {Path.GetFileName(save.FileName)}");
    }

    private void ComparePdfs_Click(object sender, RoutedEventArgs e)
    {
        string? fileA = _activeTab?.FilePath;
        if (string.IsNullOrEmpty(fileA))
        {
            var pickA = new Microsoft.Win32.OpenFileDialog { Title = "Select First PDF (Left)", Filter = "PDF Documents (*.pdf)|*.pdf" };
            if (pickA.ShowDialog() != true) return;
            fileA = pickA.FileName;
        }
        var pickB = new Microsoft.Win32.OpenFileDialog { Title = "Select Second PDF to Compare (Right)", Filter = "PDF Documents (*.pdf)|*.pdf" };
        if (pickB.ShowDialog() != true) return;
        var vA = SecurityService.ValidatePdfFile(fileA);
        var vB = SecurityService.ValidatePdfFile(pickB.FileName);
        if (!vA.IsValid || !vB.IsValid)
        {
            System.Windows.MessageBox.Show(!vA.IsValid ? vA.Message : vB.Message, "Security Check", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        new CompareDialog(fileA, pickB.FileName) { Owner = this }.ShowDialog();
    }

    private void Redact_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var dlg = new RedactDialog { Owner = this };
        if (dlg.ShowDialog() != true) return;
        var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = $"{Path.GetFileNameWithoutExtension(_activeTab!.FilePath)}_redacted.pdf" };
        if (save.ShowDialog() != true) return;

        _tools.RedactPagePermanently(_activeTab.FilePath, _activeTab.CurrentPage, dlg.TopPercent, dlg.HeightPercent, save.FileName);
        OpenPdfFile(save.FileName, _activeTab.CurrentPage);
        SetStatus($"Permanently redacted page {_activeTab.CurrentPage} and saved copy.");
    }

    private void SignatureTracker_Click(object sender, RoutedEventArgs e) =>
        new SignatureTrackerDialog(_settings, _activeTab?.Title ?? "Document.pdf") { Owner = this }.ShowDialog();

    private void WebForm_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new WebFormBuilderDialog { Owner = this };
        if (dlg.ShowDialog() != true) return;
        using var folderDlg = new System.Windows.Forms.FolderBrowserDialog { Description = "Select folder to save Web Form (.html) and PDF Form" };
        if (folderDlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;

        string safeName = string.Concat(dlg.FormTitle.Split(Path.GetInvalidFileNameChars())).Replace(" ", "_");
        if (string.IsNullOrWhiteSpace(safeName)) safeName = "LunarisForm";
        string htmlPath = Path.Combine(folderDlg.SelectedPath, $"{safeName}.html");
        string pdfPath = Path.Combine(folderDlg.SelectedPath, $"{safeName}.pdf");

        _tools.CreateWebFormAndPdf(dlg.FormTitle, dlg.FieldLabels, htmlPath, pdfPath);
        OpenPdfFile(pdfPath);
        SetStatus($"Generated {Path.GetFileName(htmlPath)} and {Path.GetFileName(pdfPath)}");
        System.Windows.MessageBox.Show($"Created both files:\nâ€¢ {htmlPath}\nâ€¢ {pdfPath}", "Web Form & PDF Ready", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async void OcrScan_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        using var folderDlg = new System.Windows.Forms.FolderBrowserDialog { Description = "Select folder for OCR Editable PDF & .txt output" };
        if (folderDlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;

        string stem = Path.GetFileNameWithoutExtension(_activeTab!.FilePath);
        string outPdf = Path.Combine(folderDlg.SelectedPath, $"{stem}_editable_ocr.pdf");
        string outTxt = Path.Combine(folderDlg.SelectedPath, $"{stem}_ocr.txt");

        try
        {
            SetStatus("Running offline Windows OCR on scanned PDF...");
            var (_, pages) = await _ocr.RunOfflineOcrToEditablePdfAsync(_activeTab.FilePath, outPdf, outTxt);
            OpenPdfFile(outPdf);
            SetStatus($"OCR completed ({pages} page(s)) â†’ saved editable PDF & .txt");
            System.Windows.MessageBox.Show($"Offline OCR complete for {pages} page(s)!\nâ€¢ {outPdf}\nâ€¢ {outTxt}", "OCR Complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            SetStatus("OCR failed.");
            System.Windows.MessageBox.Show(ex.Message, "Offline OCR", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void HomeTab_Click(object sender, RoutedEventArgs e) => ShowHomeView();
    private void Exit_Click(object sender, RoutedEventArgs e) => Close();
    private void FocusSearch_Click(object sender, RoutedEventArgs e) { SearchBox.Focus(); SearchBox.SelectAll(); }
    private void RecentFilesList_DoubleClick(object sender, MouseButtonEventArgs e) { if (RecentFilesList.SelectedItem is string p && File.Exists(p)) OpenPdfFile(p); }
    private void CloseActiveTab_Click(object sender, RoutedEventArgs e) { if (_activeTab != null) CloseTab(_activeTab); }
    private void CloseAllTabs_Click(object sender, RoutedEventArgs e) { _renderer.ClearCache(); _tabs.Clear(); _activeTab = null; ShowHomeView(); }
    private void PrevTab_Click(object sender, RoutedEventArgs e) { if (_tabs.Count > 1 && _activeTab != null) ActivateTab(_tabs[(_tabs.IndexOf(_activeTab) - 1 + _tabs.Count) % _tabs.Count]); }
    private void NextTab_Click(object sender, RoutedEventArgs e) { if (_tabs.Count > 1 && _activeTab != null) ActivateTab(_tabs[(_tabs.IndexOf(_activeTab) + 1) % _tabs.Count]); }
    private void Properties_Click(object sender, RoutedEventArgs e) { if (RequireActiveDocument()) new DocumentPropertiesDialog(_tools.ReadMetadata(_activeTab!.FilePath)) { Owner = this }.ShowDialog(); }

    private void Preferences_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new PreferencesDialog(_settings) { Owner = this };
        if (dlg.ShowDialog() == true) { AutoUpdateMenuItem.IsChecked = _settings.AutoCheckUpdates; UpdateSpreadButtonLabel(); if (dlg.RecentCleared) RefreshRecentFilesUi(); RenderActivePage(); }
    }

    private void ToggleAutoUpdate_Click(object sender, RoutedEventArgs e) { _settings.AutoCheckUpdates = AutoUpdateMenuItem.IsChecked; _settings.Save(); }
    private async void CheckUpdatesMenu_Click(object sender, RoutedEventArgs e) => await CheckForUpdatesAsync(false);
    private void DownloadUpdate_Click(object sender, RoutedEventArgs e) => SecurityService.OpenTrustedUrl(_pendingUpdate?.DownloadPageUrl ?? App.ReleasesUrl);
    private void DismissUpdate_Click(object sender, RoutedEventArgs e) => UpdateBanner.Visibility = Visibility.Collapsed;
    private void WhatsNew_Click(object sender, RoutedEventArgs e) => new WhatsNewDialog { Owner = this }.ShowDialog();
    private async void About_Click(object sender, RoutedEventArgs e) { var dlg = new AboutDialog { Owner = this }; dlg.ShowDialog(); if (dlg.RequestUpdateCheck) await CheckForUpdatesAsync(false); }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "PDF Documents (*.pdf)|*.pdf", Multiselect = true };
        if (dlg.ShowDialog() == true) foreach (var f in dlg.FileNames) OpenPdfFile(f);
    }

    private void SaveAsCopy_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = $"{Path.GetFileNameWithoutExtension(_activeTab!.FilePath)}_copy.pdf" };
        if (save.ShowDialog() != true) return;
        File.Copy(_activeTab.FilePath, save.FileName, overwrite: true);
        SetStatus($"Saved copy: {Path.GetFileName(save.FileName)}");
    }

    private void CopyPageText_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        System.Windows.Clipboard.SetText(_search.GetPageText(_activeTab!.FilePath, _activeTab.CurrentPage));
        SetStatus($"Copied text from page {_activeTab.CurrentPage}.");
    }

    private async void ExportPng_Click(object sender, RoutedEventArgs e) => await RunPdfToImagesAsync("png");

    private void ExtractText_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var save = new Microsoft.Win32.SaveFileDialog { Filter = "Text File (*.txt)|*.txt", FileName = $"{Path.GetFileNameWithoutExtension(_activeTab!.FilePath)}.txt" };
        if (save.ShowDialog() != true) return;
        _search.ExtractAllTextToFile(_activeTab.FilePath, save.FileName);
        SetStatus($"Extracted text to {Path.GetFileName(save.FileName)}");
    }

    private void AddText_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var dlg = new AddTextDialog { Owner = this };
        if (dlg.ShowDialog() != true) return;
        var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = $"{Path.GetFileNameWithoutExtension(_activeTab!.FilePath)}_annotated.pdf" };
        if (save.ShowDialog() != true) return;
        _tools.AddTextAnnotation(_activeTab.FilePath, _activeTab.CurrentPage, dlg.TextValue, dlg.FontSizeValue, dlg.SelectedColor, dlg.SelectedPosition, save.FileName);
        OpenPdfFile(save.FileName, _activeTab.CurrentPage);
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
    }

    private void Sign_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var pad = new SignaturePadDialog { Owner = this };
        if (pad.ShowDialog() != true) return;
        var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = $"{Path.GetFileNameWithoutExtension(_activeTab!.FilePath)}_signed.pdf" };
        if (save.ShowDialog() != true) return;
        var imgCheck = SecurityService.ValidateImageFile(pad.SignatureImagePath);
        if (!imgCheck.IsValid) { System.Windows.MessageBox.Show(imgCheck.Message, "Security Check", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        _tools.StampSignatureImage(_activeTab.FilePath, _activeTab.CurrentPage, pad.SignatureImagePath, pad.SignerLabel, save.FileName);
        OpenPdfFile(save.FileName, _activeTab.CurrentPage);
        SetStatus($"Signed page {_activeTab.CurrentPage}.");
    }

    private void Merge_Click(object sender, RoutedEventArgs e)
    {
        var open = new Microsoft.Win32.OpenFileDialog { Title = "Select 2+ PDFs to merge", Filter = "PDF Documents (*.pdf)|*.pdf", Multiselect = true };
        if (open.ShowDialog() != true || open.FileNames.Length < 2) return;
        var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = "Merged_Lunaris.pdf" };
        if (save.ShowDialog() != true) return;
        foreach (var f in open.FileNames)
        {
            var v = SecurityService.ValidatePdfFile(f);
            if (!v.IsValid) { System.Windows.MessageBox.Show($"{Path.GetFileName(f)}: {v.Message}", "Security Check", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        }
        _tools.MergePdfs(open.FileNames, save.FileName);
        OpenPdfFile(save.FileName);
    }

    private void Split_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var prompt = new InputPromptDialog("Extract Pages", $"Enter ranges (1-{_activeTab!.PageCount}), e.g. 1-3, 5:", "1") { Owner = this };
        if (prompt.ShowDialog() != true) return;
        var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = $"{Path.GetFileNameWithoutExtension(_activeTab.FilePath)}_extracted.pdf" };
        if (save.ShowDialog() != true) return;
        try { _tools.ExtractPages(_activeTab.FilePath, prompt.ResponseText, save.FileName); OpenPdfFile(save.FileName); }
        catch (Exception ex) { System.Windows.MessageBox.Show(ex.Message, "Split Failed", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private async void Optimize_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var dlg = new OptimizeDialog { Owner = this };
        if (dlg.ShowDialog() != true) return;
        var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = $"{Path.GetFileNameWithoutExtension(_activeTab!.FilePath)}_optimized.pdf" };
        if (save.ShowDialog() != true) return;
        SetStatus("Optimizing PDF...");
        var res = await Task.Run(() => _optimizer.Optimize(_activeTab.FilePath, save.FileName, dlg.SelectedPreset));
        OpenPdfFile(res.OutputPath);
        string msg = $"Optimized: {res.OriginalBytes / 1024.0:F1} KB â†’ {res.OptimizedBytes / 1024.0:F1} KB ({res.SavingsPercent:F1}% smaller)";
        SetStatus(msg);
        System.Windows.MessageBox.Show(msg, "PDF Optimized", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void Watermark_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var prompt = new InputPromptDialog("Watermark & Page Numbers", "Watermark text:", "CONFIDENTIAL") { Owner = this };
        if (prompt.ShowDialog() != true) return;
        var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = $"{Path.GetFileNameWithoutExtension(_activeTab!.FilePath)}_watermarked.pdf" };
        if (save.ShowDialog() != true) return;
        _tools.AddWatermarkAndPageNumbers(_activeTab.FilePath, prompt.ResponseText, true, save.FileName);
        OpenPdfFile(save.FileName);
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

    private void ImagesToPdf_Click(object sender, RoutedEventArgs e) => RunImagesToPdf(fitToA4: true);

    private void RunImagesToPdf(bool fitToA4)
    {
        var open = new Microsoft.Win32.OpenFileDialog { Title = "Select Images", Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff)|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff", Multiselect = true };
        if (open.ShowDialog() != true || open.FileNames.Length == 0) return;
        var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = "Images_Lunaris.pdf" };
        if (save.ShowDialog() != true) return;
        foreach (var f in open.FileNames)
        {
            var v = SecurityService.ValidateImageFile(f);
            if (!v.IsValid) { System.Windows.MessageBox.Show($"{Path.GetFileName(f)}: {v.Message}", "Security Check", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        }
        _tools.ImagesToPdf(open.FileNames, save.FileName, fitToA4);
        OpenPdfFile(save.FileName);
    }

    private void PrintToPdf_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var save = new Microsoft.Win32.SaveFileDialog { Title = "Print to PDF", Filter = "PDF Document (*.pdf)|*.pdf", FileName = $"{Path.GetFileNameWithoutExtension(_activeTab!.FilePath)}_printed.pdf" };
        if (save.ShowDialog() != true) return;
        try { _printer.PrintToPdf(_activeTab.FilePath, save.FileName, _settings.ReadingMode == ReadingMode.InkSaver); SetStatus($"Printed to PDF: {Path.GetFileName(save.FileName)}"); }
        catch (Exception ex) { System.Windows.MessageBox.Show(ex.Message, "Print to PDF", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void Print_Click(object sender, RoutedEventArgs e) { if (RequireActiveDocument()) _printer.PrintDocumentInteractive(_activeTab!.FilePath, _settings.ReadingMode == ReadingMode.InkSaver); }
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
        SidebarColumn.Width = new GridLength(216);
        LeftSidebarTabs.SelectedIndex = 1;
        _activeTab.CurrentPage = hits[0].PageNumber;
        RenderActivePage();
        SetStatus($"Found {hits.Count} match(es) for '{q}'.");
    }

    private void SearchResultsList_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (_activeTab != null && SearchResultsList.SelectedItem is SearchHit hit) { _activeTab.CurrentPage = hit.PageNumber; RenderActivePage(); } }
    private void ToggleSidebar_Click(object sender, RoutedEventArgs e) { _settings.ShowThumbnails = !_settings.ShowThumbnails; SidebarColumn.Width = _settings.ShowThumbnails ? new GridLength(216) : new GridLength(0); }
    private void ToggleToolsPanel_Click(object sender, RoutedEventArgs e) { _settings.ShowToolsPanel = !_settings.ShowToolsPanel; ToolsColumn.Width = _settings.ShowToolsPanel ? new GridLength(258) : new GridLength(0); }
    private void SinglePage_Click(object sender, RoutedEventArgs e) { _settings.TwoPageView = false; UpdateSpreadButtonLabel(); RenderActivePage(); }
    private void TwoPage_Click(object sender, RoutedEventArgs e) { _settings.TwoPageView = true; UpdateSpreadButtonLabel(); RenderActivePage(); }
    private void ToggleTwoPage_Click(object sender, RoutedEventArgs e) { _settings.TwoPageView = !_settings.TwoPageView; UpdateSpreadButtonLabel(); RenderActivePage(); }
    private void FitWidth_Click(object sender, RoutedEventArgs e) { if (_activeTab == null) return; double avail = Math.Max(400, PageScroller.ActualWidth - 64); if (_settings.TwoPageView) avail /= 2.05; _activeTab.Zoom = Math.Clamp(avail / 1100.0, 0.5, 2.5); RenderActivePage(); }
    private void FitPage_Click(object sender, RoutedEventArgs e) { if (_activeTab == null) return; _activeTab.Zoom = Math.Clamp(Math.Max(400, PageScroller.ActualHeight - 56) / 1550.0, 0.5, 2.5); RenderActivePage(); }
    private void FullScreen_Click(object sender, RoutedEventArgs e) { _isFullScreen = !_isFullScreen; WindowStyle = _isFullScreen ? WindowStyle.None : WindowStyle.SingleBorderWindow; WindowState = _isFullScreen ? WindowState.Maximized : WindowState.Normal; }
    private void PageJumpBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e) { if (e.Key == Key.Enter && _activeTab != null && int.TryParse(PageJumpBox.Text.Trim(), out int t)) { _activeTab.CurrentPage = Math.Clamp(t, 1, _activeTab.PageCount); RenderActivePage(); } }
    private void PrevPage_Click(object sender, RoutedEventArgs e) { if (_activeTab != null && _activeTab.CurrentPage > 1) { _activeTab.CurrentPage = Math.Max(1, _activeTab.CurrentPage - (_settings.TwoPageView ? 2 : 1)); RenderActivePage(); } }
    private void NextPage_Click(object sender, RoutedEventArgs e) { if (_activeTab != null && _activeTab.CurrentPage < _activeTab.PageCount) { _activeTab.CurrentPage = Math.Min(_activeTab.PageCount, _activeTab.CurrentPage + (_settings.TwoPageView ? 2 : 1)); RenderActivePage(); } }
    private void ZoomIn_Click(object sender, RoutedEventArgs e) { if (_activeTab != null) { _activeTab.Zoom = Math.Min(3.0, _activeTab.Zoom + 0.2); RenderActivePage(); } }
    private void ZoomOut_Click(object sender, RoutedEventArgs e) { if (_activeTab != null) { _activeTab.Zoom = Math.Max(0.5, _activeTab.Zoom - 0.2); RenderActivePage(); } }
    private void ResetZoom_Click(object sender, RoutedEventArgs e) { if (_activeTab != null) { _activeTab.Zoom = 1.0; RenderActivePage(); } }
    private void RotatePage_Click(object sender, RoutedEventArgs e) => RotateCurrentPage(90);
    private void RotatePageCcw_Click(object sender, RoutedEventArgs e) => RotateCurrentPage(-90);

    private void RotateCurrentPage(int degrees)
    {
        if (!RequireActiveDocument()) return;
        string tmp = SecurityService.CreatePrivateTempPdfPath();
        try
        {
            if (_undoBackups.TryGetValue(_activeTab!.FilePath, out var oldB)) SecurityService.SafeDeleteFile(oldB);
            _undoBackups[_activeTab.FilePath] = SecurityService.CreateUndoBackup(_activeTab.FilePath);

            _tools.RotatePage(_activeTab.FilePath, _activeTab.CurrentPage, degrees, tmp);
            SecurityService.AtomicReplaceFile(tmp, _activeTab.FilePath);
            _renderer.InvalidateFileCache(_activeTab.FilePath);
            RenderActivePage();
            _ = LoadThumbnailsAsync(_activeTab);
        }
        finally { SecurityService.SafeDeleteFile(tmp); }
    }

    private void DeletePage_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        if (System.Windows.MessageBox.Show($"Delete page {_activeTab!.CurrentPage}?", "Confirm", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        string tmp = SecurityService.CreatePrivateTempPdfPath();
        try
        {
            if (_undoBackups.TryGetValue(_activeTab.FilePath, out var oldB)) SecurityService.SafeDeleteFile(oldB);
            _undoBackups[_activeTab.FilePath] = SecurityService.CreateUndoBackup(_activeTab.FilePath);

            _tools.DeletePage(_activeTab.FilePath, _activeTab.CurrentPage, tmp);
            SecurityService.AtomicReplaceFile(tmp, _activeTab.FilePath);
            _renderer.InvalidateFileCache(_activeTab.FilePath);
            _activeTab.PageCount = _renderer.GetPageCount(_activeTab.FilePath);
            _activeTab.CurrentPage = Math.Min(_activeTab.CurrentPage, _activeTab.PageCount);
            RenderActivePage();
            _ = LoadThumbnailsAsync(_activeTab);
        }
        catch (Exception ex) { System.Windows.MessageBox.Show(ex.Message, "Lunaris PDF", MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { SecurityService.SafeDeleteFile(tmp); }
    }

    private void ThumbnailList_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (!_suppressThumbSelection && _activeTab != null && ThumbnailList.SelectedItem is ThumbnailItem item) { _activeTab.CurrentPage = item.PageNumber; RenderActivePage(); } }
    private void Window_DragOver(object sender, System.Windows.DragEventArgs e) { e.Effects = e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop) ? System.Windows.DragDropEffects.Copy : System.Windows.DragDropEffects.None; e.Handled = true; }

    private async void Window_Drop(object sender, System.Windows.DragEventArgs e)
    {
        if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is not string[] files) return;
        foreach (var f in files)
        {
            string ext = Path.GetExtension(f).ToLowerInvariant();
            if (ext == ".pdf") OpenPdfFile(f);
            else if (ext is ".docx" or ".doc" or ".xlsx" or ".xls" or ".pptx" or ".ppt")
                await ConvertSingleOfficeFileToPdfAsync(f);
        }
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
                case Key.Z: UndoLastEdit_Click(sender, e); break;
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
        _thumbCts?.Cancel();
        foreach (var b in _undoBackups.Values) SecurityService.SafeDeleteFile(b);
        _renderer.ClearCache();
        _settings.LastOpenTabs = _tabs.Select(t => new DocumentSessionItem { FilePath = t.FilePath, CurrentPage = t.CurrentPage, Zoom = t.Zoom }).ToList();
        _settings.Save();
    }
}

