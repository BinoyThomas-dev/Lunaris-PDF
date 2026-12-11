using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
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
    private readonly DispatcherTimer _autoSaveTimer = new();

    private DocumentTabState? _activeTab;
    private AppSettings _settings = new();
    private UpdateInfo? _pendingUpdate;
    private CancellationTokenSource? _thumbCts;
    private bool _suppressThumbSelection;
    private bool _suppressZoomSlider;
    private bool _isFullScreen;
    private bool _isReaderMode;

    // Interactive Select & Edit Text Mode state
    private bool _isSelectEditMode;
    private bool _isDraggingSelection;
    private System.Windows.Point _dragStart;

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
        UpdateThemeButtonLabel();
        UpdateAutoSaveUi();
        ConfigureAutoSaveTimer();
        UpdateSpreadButtonLabel();
        UpdateReadingModeButtonLabel();
        RefreshRecentFilesUi();
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindowTheme(this, _settings.Theme == AppThemeMode.Dark);
    }

    private void ConfigureStoreAwareUi()
    {
        bool isStore = StoreEnvironmentService.IsMicrosoftStoreInstall;
        string hwHint = StoreEnvironmentService.IsLowHardwareMachine ? " \u2022 Eco Mode" : "";
        VersionStatusText.Text = isStore
            ? $"Blue Moon Foundation \u2022 v{App.CurrentVersion} \u2022 Microsoft Store{hwHint}"
            : $"Blue Moon Foundation \u2022 v{App.CurrentVersion}{hwHint}";

        HomeSubtitleText.Text = isStore
            ? "Blue Moon Foundation \u2022 Microsoft Store Edition (Automatic Background Updates)"
            : "Blue Moon Foundation \u2022 100% Offline PDF Reader, Converter & Studio";

        if (isStore)
        {
            AutoUpdateMenuItem.Visibility = Visibility.Collapsed;
            CheckUpdatesMenuItem.Header = "Updates Managed by Microsoft Store...";
            UpdateBanner.Visibility = Visibility.Collapsed;
        }
    }

    // =========================================================================
    // Ribbon Tab Switching & Light / Dark Display Mode
    // =========================================================================

    private void RibbonTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button clicked) return;

        var tabs = new[] { TabHomeBtn, TabEditBtn, TabConvertBtn, TabOrganizeBtn, TabProtectBtn, TabViewBtn };
        foreach (var b in tabs) b.Tag = b == clicked ? "Active" : null;

        RibbonHome.Visibility = clicked == TabHomeBtn ? Visibility.Visible : Visibility.Collapsed;
        RibbonEdit.Visibility = clicked == TabEditBtn ? Visibility.Visible : Visibility.Collapsed;
        RibbonConvert.Visibility = clicked == TabConvertBtn ? Visibility.Visible : Visibility.Collapsed;
        RibbonOrganize.Visibility = clicked == TabOrganizeBtn ? Visibility.Visible : Visibility.Collapsed;
        RibbonProtect.Visibility = clicked == TabProtectBtn ? Visibility.Visible : Visibility.Collapsed;
        RibbonView.Visibility = clicked == TabViewBtn ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ToggleTheme_Click(object sender, RoutedEventArgs e)
    {
        _settings.Theme = _settings.Theme == AppThemeMode.Dark ? AppThemeMode.Light : AppThemeMode.Dark;
        _settings.Save();
        App.ApplyTheme(_settings.Theme);
        UpdateThemeButtonLabel();
        RebuildTabStrip();
        SetStatus(_settings.Theme == AppThemeMode.Light ? "Switched to Light Mode." : "Switched to Dark Mode.");
    }

    private void UpdateThemeButtonLabel()
    {
        ThemeToggleBtn.Content = _settings.Theme == AppThemeMode.Dark
            ? "\u2600 Light Mode"
            : "\u263E Dark Mode";
    }

    // =========================================================================
    // Local AutoSave with Configurable Interval
    // =========================================================================

    private void ConfigureAutoSaveTimer()
    {
        _autoSaveTimer.Stop();
        _autoSaveTimer.Tick -= AutoSaveTimer_Tick;
        _autoSaveTimer.Tick += AutoSaveTimer_Tick;

        if (_settings.AutoSaveEnabled)
        {
            int mins = Math.Clamp(_settings.AutoSaveIntervalMinutes, 1, 60);
            _autoSaveTimer.Interval = TimeSpan.FromMinutes(mins);
            _autoSaveTimer.Start();
        }
    }

    private void AutoSaveTimer_Tick(object? sender, EventArgs e)
    {
        if (!_settings.AutoSaveEnabled || _activeTab == null || !File.Exists(_activeTab.FilePath)) return;
        string? saved = AutoSaveService.SaveLocalSnapshot(_activeTab.FilePath);
        if (saved != null)
            AutoSaveStatusText.Text = $"AutoSaved {DateTime.Now:HH:mm}";
    }

    private void ToggleAutoSave_Click(object sender, RoutedEventArgs e)
    {
        _settings.AutoSaveEnabled = !_settings.AutoSaveEnabled;
        _settings.Save();
        UpdateAutoSaveUi();
        ConfigureAutoSaveTimer();
        SetStatus(_settings.AutoSaveEnabled
            ? $"Local AutoSave enabled (every {_settings.AutoSaveIntervalMinutes} min)."
            : "Local AutoSave turned off.");
    }

    private void CycleAutoSaveInterval_Click(object sender, RoutedEventArgs e)
    {
        int[] presets = { 1, 2, 5, 10, 15 };
        int idx = Array.IndexOf(presets, _settings.AutoSaveIntervalMinutes);
        _settings.AutoSaveIntervalMinutes = presets[(idx + 1) % presets.Length];
        _settings.AutoSaveEnabled = true;
        _settings.Save();
        UpdateAutoSaveUi();
        ConfigureAutoSaveTimer();
        SetStatus($"Local AutoSave interval set to {_settings.AutoSaveIntervalMinutes} minute(s).");
    }

    private void UpdateAutoSaveUi()
    {
        AutoSaveToggleBtn.Content = _settings.AutoSaveEnabled ? "ON" : "OFF";
        AutoSaveToggleBtn.Background = _settings.AutoSaveEnabled
            ? (System.Windows.Media.Brush)FindResource("SuccessBrush")
            : (System.Windows.Media.Brush)FindResource("BgElevatedBrush");
        AutoSaveToggleBtn.Foreground = _settings.AutoSaveEnabled
            ? System.Windows.Media.Brushes.Black
            : (System.Windows.Media.Brush)FindResource("TextMutedBrush");

        AutoSaveIntervalBtn.Content = $"{_settings.AutoSaveIntervalMinutes}m";
        AutoSaveStatusText.Text = _settings.AutoSaveEnabled
            ? $"AutoSave: On ({_settings.AutoSaveIntervalMinutes}m)"
            : "AutoSave: Off";
    }

    // =========================================================================
    // Interactive Select-Text-in-PDF & Edit Directly
    // =========================================================================

    private void ToggleSelectEditMode_Click(object sender, RoutedEventArgs e)
    {
        if (!_isSelectEditMode && !RequireActiveDocument()) return;
        _isSelectEditMode = !_isSelectEditMode;
        HomeSelectEditBtn.Tag = _isSelectEditMode ? "Active" : null;
        EditTabSelectBtn.Tag = _isSelectEditMode ? "Active" : null;
        SelectionCanvas.IsHitTestVisible = _isSelectEditMode;
        SelectionCanvas.Cursor = _isSelectEditMode ? System.Windows.Input.Cursors.Cross : System.Windows.Input.Cursors.Arrow;
        SelectionRect.Visibility = Visibility.Collapsed;
        SetStatus(_isSelectEditMode
            ? "Select & Edit Text active \u2014 drag a box over any text on the PDF page to edit, copy, or highlight it."
            : "Select & Edit Text mode turned off.");
    }

    private void SelectionCanvas_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!_isSelectEditMode || _activeTab == null || PageImage.ActualWidth < 10) return;
        _isDraggingSelection = true;
        _dragStart = e.GetPosition(SelectionCanvas);
        Canvas.SetLeft(SelectionRect, _dragStart.X);
        Canvas.SetTop(SelectionRect, _dragStart.Y);
        SelectionRect.Width = 0;
        SelectionRect.Height = 0;
        SelectionRect.Visibility = Visibility.Visible;
        SelectionCanvas.CaptureMouse();
    }

    private void SelectionCanvas_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isDraggingSelection) return;
        var pos = e.GetPosition(SelectionCanvas);
        double x = Math.Clamp(Math.Min(pos.X, _dragStart.X), 0, SelectionCanvas.ActualWidth);
        double y = Math.Clamp(Math.Min(pos.Y, _dragStart.Y), 0, SelectionCanvas.ActualHeight);
        double r = Math.Clamp(Math.Max(pos.X, _dragStart.X), 0, SelectionCanvas.ActualWidth);
        double b = Math.Clamp(Math.Max(pos.Y, _dragStart.Y), 0, SelectionCanvas.ActualHeight);
        Canvas.SetLeft(SelectionRect, x);
        Canvas.SetTop(SelectionRect, y);
        SelectionRect.Width = Math.Max(1, r - x);
        SelectionRect.Height = Math.Max(1, b - y);
    }

    private void SelectionCanvas_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDraggingSelection) return;
        _isDraggingSelection = false;
        SelectionCanvas.ReleaseMouseCapture();

        double w = SelectionRect.Width;
        double h = SelectionRect.Height;
        double x = Canvas.GetLeft(SelectionRect);
        double y = Canvas.GetTop(SelectionRect);
        SelectionRect.Visibility = Visibility.Collapsed;

        if (_activeTab == null || PageImage.ActualWidth < 10 || PageImage.ActualHeight < 10 || w < 8 || h < 8)
            return;

        double normLeft = Math.Clamp(x / PageImage.ActualWidth, 0, 1);
        double normTop = Math.Clamp(y / PageImage.ActualHeight, 0, 1);
        double normRight = Math.Clamp((x + w) / PageImage.ActualWidth, 0, 1);
        double normBottom = Math.Clamp((y + h) / PageImage.ActualHeight, 0, 1);

        var (extracted, fontPt) = _tools.ExtractSelectedRegionText(
            _activeTab.FilePath, _activeTab.CurrentPage, normLeft, normTop, normRight, normBottom);

        var dlg = new EditSelectedTextDialog(extracted, fontPt, _activeTab.CurrentPage) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        if (dlg.Action == SelectedTextAction.CopyOnly)
        {
            if (!string.IsNullOrEmpty(dlg.EditedText)) System.Windows.Clipboard.SetText(dlg.EditedText);
            SetStatus("Copied selected text to clipboard.");
            return;
        }

        string tmp = SecurityService.CreatePrivateTempPdfPath();
        try
        {
            if (_undoBackups.TryGetValue(_activeTab.FilePath, out var oldB)) SecurityService.SafeDeleteFile(oldB);
            _undoBackups[_activeTab.FilePath] = SecurityService.CreateUndoBackup(_activeTab.FilePath);

            if (dlg.Action == SelectedTextAction.HighlightOnly)
            {
                _tools.HighlightNormalizedRegion(_activeTab.FilePath, _activeTab.CurrentPage, normLeft, normTop, normRight, normBottom, tmp);
                SetStatus($"Highlighted selected text on page {_activeTab.CurrentPage}. Press Ctrl+Z to undo.");
            }
            else
            {
                _tools.ReplaceTextInNormalizedRegion(
                    _activeTab.FilePath, _activeTab.CurrentPage,
                    normLeft, normTop, normRight, normBottom,
                    dlg.EditedText, dlg.FontSizePt, dlg.TextColorName, dlg.BackgroundFillName, tmp);
                SetStatus($"Updated selected text on page {_activeTab.CurrentPage}. Press Ctrl+Z to undo.");
            }

            SecurityService.AtomicReplaceFile(tmp, _activeTab.FilePath);
            _renderer.InvalidateFileCache(_activeTab.FilePath);
            RenderActivePage();
            _ = LoadThumbnailsAsync(_activeTab);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"Could not apply text edit:\n{ex.Message}", "Edit Selected Text", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { SecurityService.SafeDeleteFile(tmp); }
    }

    // =========================================================================
    // Startup, Reading Mode, Updates & Document Lifecycle
    // =========================================================================

    public void RunPostStartupChecks()
    {
        if (string.IsNullOrWhiteSpace(_settings.FirstLaunchUtc))
        {
            _settings.FirstLaunchUtc = DateTime.UtcNow.ToString("O");
            _settings.Save();
        }

        // One-time polite prompt to make Lunaris PDF the default PDF reader (Windows 10/11 & Store compliant)
        if (!_settings.DefaultPdfPromptShown)
        {
            _settings.DefaultPdfPromptShown = true;
            _settings.Save();
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(PromptDefaultPdfReaderOnce));
        }

        // Polite, optional 10th-day "Buy Me a Coffee" prompt (never blocks features, permanently dismissible)
        ScheduleSupportCoffeeCheck();
        SecurityService.CleanupStaleTempFiles();
        AutoSaveService.CleanupOldSnapshots();

        if (!string.Equals(_settings.LastSeenVersion, App.CurrentVersion, StringComparison.OrdinalIgnoreCase))
        {
            _settings.LastSeenVersion = App.CurrentVersion;
            _settings.Save();
            Dispatcher.BeginInvoke(() => new WhatsNewDialog { Owner = this }.ShowDialog());
        }

        if (!StoreEnvironmentService.IsMicrosoftStoreInstall && _settings.AutoCheckUpdates)
            _ = CheckForUpdatesAsync(silentIfUpToDate: true);
    }

    private void RefreshRecentFilesUi()
    {
        _recentFiles.Clear();
        foreach (var f in _settings.RecentFiles.Where(File.Exists)) _recentFiles.Add(f);
        if (_recentFiles.Count == 0)
            _recentFiles.Add("(No recent PDF files yet \u2014 drag & drop a PDF or Office document anywhere, or click Open PDF)");
    }

    private void UpdateSpreadButtonLabel() => SpreadBtn.Content = _settings.TwoPageView ? "1-Page" : "2-Page";

    private void UpdateReadingModeButtonLabel()
    {
        ReadingModeCycleBtn.Content = _settings.ReadingMode switch
        {
            ReadingMode.Sepia => "\u2615 Sepia",
            ReadingMode.SmartDark => "\u263E Smart Dark",
            ReadingMode.InkSaver => "\u2399 Ink Saver",
            _ => "\u2600 Daylight"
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
                Zoom = Math.Clamp(zoom, 0.5, 2.5)
            };
            _tabs.Add(tab);
            _settings.RecordRecentFile(fullPath);
            RefreshRecentFilesUi();
            RebuildTabStrip();
            ActivateTab(tab);
            SetStatus($"Opened {tab.Title} \u2022 {count} pages \u2022 {tab.FileSizeBytes / 1024.0:F1} KB");
        }
        catch (Exception ex) { System.Windows.MessageBox.Show($"Could not open PDF:\n{ex.Message}", "Lunaris PDF", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void RebuildTabStrip()
    {
        TabStrip.Children.Clear();
        bool onHome = HomeOverlay.Visibility == Visibility.Visible;
        HomeTabBtn.Background = onHome ? (System.Windows.Media.Brush)FindResource("BgRibbonBrush") : System.Windows.Media.Brushes.Transparent;

        foreach (var tab in _tabs)
        {
            bool isActive = !onHome && tab == _activeTab;

            var container = new Border
            {
                Background = isActive ? (System.Windows.Media.Brush)FindResource("BgRibbonBrush") : System.Windows.Media.Brushes.Transparent,
                BorderBrush = isActive ? (System.Windows.Media.Brush)FindResource("AccentBrush") : (System.Windows.Media.Brush)FindResource("BorderSubtleBrush"),
                BorderThickness = new Thickness(0, 0, 0, isActive ? 2 : 0),
                CornerRadius = new CornerRadius(8, 8, 0, 0),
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
                Content = "\u00D7",
                Style = (Style)FindResource("TabCloseButton"),
                ToolTip = $"Close {tab.Title}"
            };
            closeBtn.Click += (_, args) => { args.Handled = true; CloseTab(tab); };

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

    private void ShowHomeView() { HomeOverlay.Visibility = Visibility.Visible; Title = "Lunaris PDF \u2014 Home"; RebuildTabStrip(); }

    private void ActivateTab(DocumentTabState tab)
    {
        _activeTab = tab;
        HomeOverlay.Visibility = Visibility.Collapsed;
        Title = $"{tab.Title} \u2014 Lunaris PDF";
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
        int pct = (int)Math.Round(_activeTab.Zoom * 100);
        ZoomIndicator.Text = $"{pct}%";
        _suppressZoomSlider = true;
        ZoomSlider.Value = Math.Clamp(pct, 50, 250);
        _suppressZoomSlider = false;

        _suppressThumbSelection = true;
        if (_activeTab.CurrentPage - 1 < _thumbnails.Count) ThumbnailList.SelectedIndex = _activeTab.CurrentPage - 1;
        _suppressThumbSelection = false;
    }

    private void ZoomSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressZoomSlider || _activeTab == null) return;
        _activeTab.Zoom = Math.Clamp(e.NewValue / 100.0, 0.5, 2.5);
        RenderActivePage();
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
            try { thumb = await Task.Run(() => _renderer.RenderThumbnail(tab.FilePath, idx), token); }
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
    // Office / Image Conversions & Organize Studio
    // =========================================================================

    private async void ConvertHub_Click(object sender, RoutedEventArgs e)
    {
        var hub = new ConvertHubDialog(_activeTab?.FilePath) { Owner = this };
        if (hub.ShowDialog() != true) return;

        switch (hub.SelectedAction)
        {
            case ConvertActionKind.WordToPdf: await RunOfficeToPdfAsync("Word Documents (*.docx;*.doc)|*.docx;*.doc", "Select Word Document"); break;
            case ConvertActionKind.ExcelToPdf: await RunOfficeToPdfAsync("Excel Workbooks (*.xlsx;*.xls)|*.xlsx;*.xls", "Select Excel Workbook"); break;
            case ConvertActionKind.PowerPointToPdf: await RunOfficeToPdfAsync("PowerPoint Presentations (*.pptx;*.ppt)|*.pptx;*.ppt", "Select PowerPoint Presentation"); break;
            case ConvertActionKind.ImagesToPdf: RunImagesToPdf(hub.FitImagesToA4); break;
            case ConvertActionKind.PdfToWordEditable: await RunPdfToOfficeAsync("docx_editable"); break;
            case ConvertActionKind.PdfToWordExact: await RunPdfToOfficeAsync("docx_exact"); break;
            case ConvertActionKind.PdfToExcel: await RunPdfToOfficeAsync("xlsx"); break;
            case ConvertActionKind.PdfToPowerPoint: await RunPdfToOfficeAsync("pptx"); break;
            case ConvertActionKind.PdfToPng: await RunPdfToImagesAsync("png"); break;
            case ConvertActionKind.PdfToJpg: await RunPdfToImagesAsync("jpg"); break;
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

        var save = new Microsoft.Win32.SaveFileDialog { Title = "Save Converted PDF", Filter = "PDF Document (*.pdf)|*.pdf", FileName = $"{Path.GetFileNameWithoutExtension(inputPath)}.pdf" };
        if (save.ShowDialog() != true) return;

        try
        {
            SetStatus($"Converting {Path.GetFileName(inputPath)} \u2192 PDF...");
            var res = await Task.Run(() => _converter.ConvertOfficeToPdf(inputPath, save.FileName));
            OpenPdfFile(res.OutputPath);
            SetStatus($"Converted to PDF ({res.PagesProcessed} pages) via {res.EngineUsed}.");
        }
        catch (Exception ex)
        {
            SetStatus("Conversion failed.");
            System.Windows.MessageBox.Show($"Could not convert file:\n{ex.Message}", "Office to PDF Conversion", MessageBoxButton.OK, MessageBoxImage.Warning);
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
            SetStatus($"Exporting {Path.GetFileName(srcPdf)} \u2192 {label}...");
            var res = await Task.Run(() => mode switch
            {
                "xlsx" => _converter.ConvertPdfToExcel(srcPdf, save.FileName),
                "pptx" => _converter.ConvertPdfToPowerPoint(srcPdf, save.FileName),
                "docx_exact" => _converter.ConvertPdfToWord(srcPdf, save.FileName, preserveVisualLayoutAsImages: true),
                _ => _converter.ConvertPdfToWord(srcPdf, save.FileName, preserveVisualLayoutAsImages: false)
            });
            SetStatus($"Exported {res.PagesProcessed} page(s) \u2192 {Path.GetFileName(res.OutputPath)}");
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

    private async void OrganizePages_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireActiveDocument()) return;
        var meta = _tools.ReadMetadata(_activeTab!.FilePath);
        var dlg = new OrganizePagesDialog(_activeTab.FilePath, _activeTab.PageCount, meta, _renderer) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        string targetPath = _activeTab.FilePath;
        if (!dlg.ApplyInPlace)
        {
            var save = new Microsoft.Win32.SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = $"{Path.GetFileNameWithoutExtension(_activeTab.FilePath)}_restructured.pdf" };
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
                if (_undoBackups.TryGetValue(_activeTab.FilePath, out var oldBackup)) SecurityService.SafeDeleteFile(oldBackup);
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
        finally { SecurityService.SafeDeleteFile(tempOut); SecurityService.SafeDeleteFile(tempOpt); }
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
        catch (Exception ex) { System.Windows.MessageBox.Show($"Undo failed:\n{ex.Message}", "Undo", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    // =========================================================================
    // Core Tools & Navigation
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
        if (!vA.IsValid || !vB.IsValid) { System.Windows.MessageBox.Show(!vA.IsValid ? vA.Message : vB.Message, "Security Check", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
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
        System.Windows.MessageBox.Show($"Created both files:\n\u2022 {htmlPath}\n\u2022 {pdfPath}", "Web Form & PDF Ready", MessageBoxButton.OK, MessageBoxImage.Information);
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
            SetStatus($"OCR completed ({pages} page(s)) \u2192 saved editable PDF & .txt");
            System.Windows.MessageBox.Show($"Offline OCR complete for {pages} page(s)!\n\u2022 {outPdf}\n\u2022 {outTxt}", "OCR Complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { SetStatus("OCR failed."); System.Windows.MessageBox.Show(ex.Message, "Offline OCR", MessageBoxButton.OK, MessageBoxImage.Warning); }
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
        if (dlg.ShowDialog() == true)
        {
            AutoUpdateMenuItem.IsChecked = _settings.AutoCheckUpdates;
            UpdateThemeButtonLabel();
            UpdateAutoSaveUi();
            ConfigureAutoSaveTimer();
            UpdateSpreadButtonLabel();
            if (dlg.RecentCleared) RefreshRecentFilesUi();
            RebuildTabStrip();
            RenderActivePage();
        }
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
        string msg = $"Optimized: {res.OriginalBytes / 1024.0:F1} KB \u2192 {res.OptimizedBytes / 1024.0:F1} KB ({res.SavingsPercent:F1}% smaller)";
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
    private void ZoomIn_Click(object sender, RoutedEventArgs e) { if (_activeTab != null) { _activeTab.Zoom = Math.Min(2.5, _activeTab.Zoom + 0.2); RenderActivePage(); } }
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
        if (e.Key == Key.Escape && _isReaderMode) { ToggleReaderMode_Click(sender, e); return; }
        if (e.Key == Key.R && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) { ToggleReaderMode_Click(sender, e); return; }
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
        _autoSaveTimer.Stop();
        _thumbCts?.Cancel();
        foreach (var b in _undoBackups.Values) SecurityService.SafeDeleteFile(b);
        _renderer.ClearCache();
        _settings.LastOpenTabs = _tabs.Select(t => new DocumentSessionItem { FilePath = t.FilePath, CurrentPage = t.CurrentPage, Zoom = t.Zoom }).ToList();
        _settings.Save();
    }

    // =========================================================================
    // Voluntary 10-Day Support ("Buy Me a Coffee"), Default PDF App & Clean Reader Mode
    // =========================================================================

    private void BuyCoffee_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SupportCoffeeDialog { Owner = this };
        dlg.ShowDialog();
        ApplySupportDialogChoice(dlg);
    }

    private void ScheduleSupportCoffeeCheck()
    {
        if (_settings.SupportPromptDismissed) return;
        if (!DateTime.TryParse(_settings.FirstLaunchUtc, null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime firstUtc))
            return;
        if ((DateTime.UtcNow - firstUtc).TotalDays < 10.0) return;

        if (!string.IsNullOrWhiteSpace(_settings.SupportPromptSnoozedUntilUtc) &&
            DateTime.TryParse(_settings.SupportPromptSnoozedUntilUtc, null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime snoozeUntil) &&
            DateTime.UtcNow < snoozeUntil)
            return;

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (!IsLoaded || _settings.SupportPromptDismissed) return;
            var dlg = new SupportCoffeeDialog { Owner = this };
            dlg.ShowDialog();
            ApplySupportDialogChoice(dlg);
        };
        timer.Start();
    }

    private void ApplySupportDialogChoice(SupportCoffeeDialog dlg)
    {
        if (dlg.DontShowAgain)
        {
            _settings.SupportPromptDismissed = true;
            _settings.Save();
        }
        else if (dlg.RemindLater)
        {
            _settings.SupportPromptSnoozedUntilUtc = DateTime.UtcNow.AddDays(14).ToString("O");
            _settings.Save();
        }
    }

    private void PromptDefaultPdfReaderOnce()
    {
        var res = System.Windows.MessageBox.Show(
            "Allow Lunaris PDF to be your default PDF application?\n\nWindows will open Default Apps so you can set Lunaris PDF for .pdf files in one click.",
            "Set Default PDF Application",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (res == MessageBoxResult.Yes)
            SecurityService.OpenTrustedUrl("ms-settings:defaultapps");
    }

    private void SetDefaultPdfApp_Click(object sender, RoutedEventArgs e)
    {
        SecurityService.OpenTrustedUrl("ms-settings:defaultapps");
        SetStatus("Opened Windows Default Apps \u2014 select Lunaris PDF for .pdf files.");
    }

    private void ToggleReaderMode_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTab == null && !_isReaderMode)
        {
            SetStatus("Open a PDF first to enter Clean Reader View.");
            return;
        }

        _isReaderMode = !_isReaderMode;
        var chromeVis = _isReaderMode ? Visibility.Collapsed : Visibility.Visible;
        TopQuickBar.Visibility = chromeVis;
        RibbonTabsBar.Visibility = chromeVis;
        RibbonCardBar.Visibility = chromeVis;
        DocumentTabStripBar.Visibility = chromeVis;

        if (_isReaderMode)
        {
            SidebarColumn.Width = new GridLength(0);
            ToolsColumn.Width = new GridLength(0);
            FloatingReaderBar.Visibility = Visibility.Visible;
            ReaderModeBtn.Content = "Exit Reader";
            SetStatus("Clean Reader View active \u2014 press Esc or Ctrl+Shift+R to return.");
        }
        else
        {
            SidebarColumn.Width = _settings.ShowThumbnails ? new GridLength(216) : new GridLength(0);
            ToolsColumn.Width = _settings.ShowToolsPanel ? new GridLength(258) : new GridLength(0);
            FloatingReaderBar.Visibility = Visibility.Collapsed;
            ReaderModeBtn.Content = "Reader View";
            SetStatus("Exited Clean Reader View.");
        }
    }

}
