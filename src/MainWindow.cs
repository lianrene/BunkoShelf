using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using Microsoft.Win32;
using ShapePath = System.Windows.Shapes.Path;

namespace BunkoShelf
{
    public class MainWindow : Window
    {
        private readonly LibraryManager _library;
        private readonly List<string> _startupEpubs;
        private GalleryPalette _palette;

        private readonly Border _windowFrame;
        private readonly Grid _canvasHost;
        private readonly Border _paperGrainLayer;

        // Unified single 48px frameless top bar (shared with ReaderView — ZERO double header!)
        private readonly Grid _headerBar;
        private readonly StackPanel _brandGroup;
        private readonly TextBlock _brandTitle;
        private readonly Border _brandRule;
        private readonly TextBlock _brandCount;
        private readonly Border _navTrack;
        private readonly Button _navShelfBtn;
        private readonly Button _navWallBtn;
        private bool _wallActive;
        private readonly StackPanel _shelfActionsGroup;
        private readonly Border _searchHost;
        private readonly TextBox _shelfSearchBox;
        private readonly Button _shelfSearchBtn;
        private readonly ShapePath _shelfSearchIcon;
        private readonly Button _sortBtn;
        private readonly TextBlock _sortText;
        private readonly Button _atmosphereBtn;
        private readonly ShapePath _atmosphereIcon;
        private readonly Button _importBtn;
        private readonly TextBlock _importText;
        private readonly StackPanel _winCtrlRow;
        private readonly Button _minBtn;
        private readonly Button _maxBtn;
        private readonly ShapePath _maxIcon;
        private readonly Button _closeBtn;

        private readonly Grid _stageRoot;
        private readonly BookshelfView _shelfView;
        private readonly CommonplaceWallView _quoteWall;
        private readonly PostcardModalOverlay _postcardOverlay;
        private readonly BlurEffect _shelfBlurEffect;
        private readonly ReaderView _readerView;
        private readonly Book3DStage _stage3D;

        // Frameless Magazine Editorial Spec Sheet (responsive layout synced to 3D book bounds)
        private readonly Grid _inspectOverlay;
        private readonly StackPanel _editorialSpecPanel;
        private readonly TextBlock _specImprint;
        private readonly VermilionSealElement _specSeal;
        private readonly TextBlock _specTitle;
        private readonly TextBlock _specAuthor;
        private readonly TextBlock _specObiQuote;
        private readonly Border _specRule;
        private readonly TextBlock _specPagesVal;
        private readonly TextBlock _specThickVal;
        private readonly TextBlock _specProgVal;
        private readonly TextBlock _specPagesLbl;
        private readonly TextBlock _specThickLbl;
        private readonly TextBlock _specProgLbl;
        private readonly TextBlock _specDesc;
        private readonly Button _specOpenBtn;
        private readonly Button _specGalleryLink;
        private readonly Button _specEditLink;
        private readonly Button _specReturnLink;

        // Inline Linen Confirmation / Notice Sheet
        private readonly Grid _modalBackdrop;
        private readonly Border _modalSheet;
        private readonly TextBlock _modalTitle;
        private readonly TextBlock _modalMessage;
        private readonly Button _modalConfirmBtn;
        private readonly Button _modalCancelBtn;
        private Action _pendingModalConfirm;

        // Inline Book Metadata & Appearance Editor Modal
        private readonly Grid _editBackdrop;
        private readonly Border _editSheet;
        private readonly TextBlock _editHeader;
        private readonly TextBox _editTitleBox;
        private readonly TextBox _editAuthorBox;
        private readonly TextBox _editPublisherBox;
        private readonly TextBox _editSeriesBox;
        private readonly TextBox _editSealBox;
        private readonly TextBox _editObiBox;
        private readonly TextBox _editDescBox;
        private readonly Border _editStyleTrack;
        private readonly Button[] _editStyleBtns;
        private readonly StackPanel _editSwatchesRow;
        private readonly TextBox _editHexBox;
        private readonly Button _editCoverBtn;
        private readonly Button _editFinishedBtn;
        private readonly Button _editCancelBtn;
        private readonly Button _editSaveBtn;
        private BookItem _editingBook;
        private int _editSelectedStyle;
        private bool _editIsFinished;

        // Drag-and-drop overlay
        private readonly Border _dropOverlay;
        private readonly Border _dropInnerBox;
        private readonly TextBlock _dropLabel;

        private BookItem _activeBook;
        private BitmapSource _activeSpine3DTex;
        private BitmapSource _activeFrontCoverTex;
        private BitmapSource _activeBackCoverTex;
        private BitmapSource _activeEndpaperTex;
        private BitmapSource _activeTitlePageTex;
        private int _pendingFlipTargetPage;
        private bool _autoOpenAfterPullOut;
        private bool _openGalleryAfterOpen;
        private ReadingAnchor? _pendingQuoteAnchor;
        private bool _isFullscreen;
        private WindowState _preFullscreenState;
        private bool _isImporting;

        private static readonly string[] SortLabels = new[] { "手动排序", "最近阅读", "书名", "最近添加", "阅读进度" };
        private static readonly string[] SpinePresetHexes = new[] { "#304878", "#5F6977", "#9F6B64", "#4A6B5C", "#E7D7D1", "#4C3B6E", "#2F3640", "#8A6542" };

        public MainWindow() : this(null)
        {
        }

        public MainWindow(List<string> startupEpubs)
        {
            _startupEpubs = startupEpubs ?? new List<string>();

            Title = "轻书柜 · BunkoShelf";
            Width = 1240;
            Height = 790;
            MinWidth = 640;
            MinHeight = 520;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            ResizeMode = ResizeMode.CanResize;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            AllowDrop = true;
            Icon = BookTextureFactory.RenderAppIcon();

            WindowChrome chrome = new WindowChrome
            {
                CaptionHeight = 48,
                ResizeBorderThickness = new Thickness(6),
                GlassFrameThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0),
                UseAeroCaptionButtons = false
            };
            WindowChrome.SetWindowChrome(this, chrome);

            string appDir = AppDomain.CurrentDomain.BaseDirectory;
            _library = new LibraryManager(appDir);

            if (!_library.State.DemoSeeded && _library.State.Books.Count == 0)
            {
                try
                {
                    List<string> demoPaths = DemoBookGenerator.EnsureDemoBooks(_library.DemoDir);
                    foreach (string p in demoPaths)
                    {
                        _library.ImportEpub(p, false);
                    }
                    _library.State.DemoSeeded = true;
                    _library.SaveState();
                }
                catch
                {
                }
            }

            // Sweep orphaned cover PNGs left from prior deletions/re-imports
            _library.CleanupOrphanCovers();

            RestoreWindowBounds();
            _palette = GalleryPalette.For((GalleryAtmosphere)_library.State.AtmosphereIndex);

            _windowFrame = new Border
            {
                BorderThickness = new Thickness(1),
                UseLayoutRounding = true,
                SnapsToDevicePixels = true
            };
            Content = _windowFrame;

            _canvasHost = new Grid
            {
                UseLayoutRounding = true,
                SnapsToDevicePixels = true
            };
            _canvasHost.RowDefinitions.Add(new RowDefinition { Height = new GridLength(48) });
            _canvasHost.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _windowFrame.Child = _canvasHost;

            _paperGrainLayer = new Border { IsHitTestVisible = false };
            Grid.SetRowSpan(_paperGrainLayer, 2);
            _canvasHost.Children.Add(_paperGrainLayer);

            // ===================== MAIN CONTENT STAGE (Spans Row 0 + Row 1 for unified 48px top bar!) =====================
            _stageRoot = new Grid();
            Grid.SetRow(_stageRoot, 0);
            Grid.SetRowSpan(_stageRoot, 2);
            _canvasHost.Children.Add(_stageRoot);

            // Layer 0: No-Cabinet Gallery Shelf (starts 48px down below shelf header)
            _shelfBlurEffect = new BlurEffect { Radius = 0.0, RenderingBias = RenderingBias.Quality };
            _shelfView = new BookshelfView
            {
                Margin = new Thickness(0, 48, 0, 0),
                Effect = _shelfBlurEffect
            };
            _shelfView.BookSelected += OnShelfBookSelected;
            _shelfView.DirectOpenRequested += OnDirectOpenRequested;
            _shelfView.EditBookRequested += OpenEditBookModal;
            _shelfView.RelinkBookRequested += OnRelinkBookRequested;
            _shelfView.RemoveBookRequested += OnRemoveBookRequested;
            _shelfView.BookReordered += OnShelfBookReordered;
            _shelfView.ImportRequested += OnImportRequested;
            _stageRoot.Children.Add(_shelfView);

            // Layer 0b: Global Cross-Book Commonplace Wall (全库案头书摘墙)
            _quoteWall = new CommonplaceWallView
            {
                Margin = new Thickness(0, 48, 0, 0)
            };
            _quoteWall.OpenQuoteRequested += OnOpenQuoteFromWall;
            _quoteWall.DeleteQuoteRequested += OnDeleteQuoteFromWall;
            _quoteWall.PostcardRequested += OnPostcardRequested;
            _stageRoot.Children.Add(_quoteWall);

            // Layer 1: Stacked Page-Block Reader View (spans full window, shares single 48px caption bar!)
            _readerView = new ReaderView();
            _readerView.ConfigureExtendedPreferences(_library.State);
            _readerView.CloseRequested += OnReaderCloseRequested;
            _readerView.PageFlipRequested += OnReaderPageFlipRequested;
            _readerView.InterruptFlipRequested += delegate { _stage3D.InterruptSingleFlipIfActive(); };
            _readerView.ProgressChanged += OnReaderProgressChanged;
            _readerView.BookmarksChanged += delegate { _library.SaveState(); };
            _readerView.HighlightsChanged += delegate { _library.SaveState(); };
            _readerView.BookProfileChanged += delegate { _library.SaveState(); };
            _readerView.PostcardRequested += OnPostcardRequested;
            _readerView.ReadTimeUpdated += delegate { _library.RequestSave(); };
            _readerView.SettingsChanged += OnReaderSettingsChanged;
            _readerView.ExtendedSettingsChanged += OnReaderExtendedSettingsChanged;
            _readerView.FullscreenToggleRequested += ToggleFullscreen;
            _stageRoot.Children.Add(_readerView);

            // Layer 2: Watertight 22° Telephoto 3D Book Stage (full window coordinates = exact 1:1 match!)
            _stage3D = new Book3DStage();
            _stage3D.InspectEntered += OnStageInspectEntered;
            _stage3D.ReturnCompleted += OnStageReturnCompleted;
            _stage3D.OpenReadyForReader += OnStageOpenReadyForReader;
            _stage3D.SingleFlipCompleted += OnStageSingleFlipCompleted;
            _stage3D.BookClickedWhileInspecting += OnOpenInspectedBook;
            _stage3D.BackdropClickedWhileInspecting += OnReturnInspectedBook;
            _stage3D.BackgroundBlurProgressChanged += OnStageBlurProgressChanged;
            _stageRoot.Children.Add(_stage3D);

            // Layer 3: Frameless Magazine Editorial Spec Sheet (responsive layout!)
            _inspectOverlay = new Grid
            {
                Visibility = Visibility.Collapsed,
                Opacity = 0.0,
                Background = null
            };

            _editorialSpecPanel = new StackPanel
            {
                Width = 356,
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };

            DockPanel specTopRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            _specSeal = new VermilionSealElement { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            _specSeal.Clicked += ToggleActiveBookFinishedSeal;
            DockPanel.SetDock(_specSeal, Dock.Right);
            specTopRow.Children.Add(_specSeal);

            _specImprint = new TextBlock
            {
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center
            };
            specTopRow.Children.Add(_specImprint);
            _editorialSpecPanel.Children.Add(specTopRow);

            _specTitle = new TextBlock
            {
                FontFamily = new FontFamily("Noto Serif SC, STZhongsong, SimSun"),
                FontSize = 26,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 36
            };
            _editorialSpecPanel.Children.Add(_specTitle);

            _specAuthor = new TextBlock
            {
                FontFamily = new FontFamily("Noto Serif SC, STSong"),
                FontSize = 13.5,
                Margin = new Thickness(0, 8, 0, 12)
            };
            _editorialSpecPanel.Children.Add(_specAuthor);

            _specObiQuote = new TextBlock
            {
                FontFamily = new FontFamily("Noto Serif SC, STSong"),
                FontSize = 12.2,
                FontStyle = FontStyles.Italic,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 14),
                Visibility = Visibility.Collapsed
            };
            _editorialSpecPanel.Children.Add(_specObiQuote);

            _specRule = new Border { Height = 1, Margin = new Thickness(0, 0, 0, 18) };
            _editorialSpecPanel.Children.Add(_specRule);

            Grid metricsRow = new Grid { Margin = new Thickness(0, 0, 0, 20) };
            metricsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            metricsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            metricsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            metricsRow.Children.Add(BuildFramelessMetric("页数", out _specPagesVal, out _specPagesLbl, 0));
            metricsRow.Children.Add(BuildFramelessMetric("书脊纸厚", out _specThickVal, out _specThickLbl, 1));
            metricsRow.Children.Add(BuildFramelessMetric("阅读进度", out _specProgVal, out _specProgLbl, 2));
            _editorialSpecPanel.Children.Add(metricsRow);

            _specDesc = new TextBlock
            {
                FontFamily = new FontFamily("Noto Serif SC, STSong"),
                FontSize = 13.2,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 23.8,
                MaxHeight = 96,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 0, 26)
            };
            _editorialSpecPanel.Children.Add(_specDesc);

            StackPanel actionRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _specOpenBtn = CreatePrimarySquareButton("翻开阅读");
            _specOpenBtn.Margin = new Thickness(0, 0, 14, 0);
            _specOpenBtn.Click += delegate { OnOpenInspectedBook(); };

            _specGalleryLink = CreateTextLinkButton("彩插画廊");
            _specGalleryLink.Margin = new Thickness(0, 0, 12, 0);
            _specGalleryLink.ToolTip = "打开本书并直接浏览全书彩插画廊 (G)";
            _specGalleryLink.Click += delegate
            {
                _openGalleryAfterOpen = true;
                OnOpenInspectedBook();
            };

            _specEditLink = CreateTextLinkButton("编辑书目");
            _specEditLink.Margin = new Thickness(0, 0, 12, 0);
            _specEditLink.Click += delegate { if (_activeBook != null) OpenEditBookModal(_activeBook); };

            _specReturnLink = CreateTextLinkButton("放回原位  Esc");
            _specReturnLink.Click += delegate { OnReturnInspectedBook(); };

            actionRow.Children.Add(_specOpenBtn);
            actionRow.Children.Add(_specGalleryLink);
            actionRow.Children.Add(_specEditLink);
            actionRow.Children.Add(_specReturnLink);
            _editorialSpecPanel.Children.Add(actionRow);

            _inspectOverlay.Children.Add(_editorialSpecPanel);
            _stageRoot.Children.Add(_inspectOverlay);

            // ===================== UNIFIED 48px QUIET TOP BAR (Sits in Row 0 ABOVE _stageRoot) =====================
            _headerBar = new Grid
            {
                Margin = new Thickness(28, 0, 8, 0),
                Background = null // null Background lets clicks pass through to ReaderView._topBar when reading!
            };
            _headerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _headerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _headerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _brandGroup = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _brandTitle = new TextBlock
            {
                Text = "轻书柜",
                FontFamily = new FontFamily("Noto Serif SC, STZhongsong, SimSun"),
                FontSize = 19,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            _brandRule = new Border
            {
                Width = 1,
                Height = 13,
                Margin = new Thickness(12, 1, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _brandCount = new TextBlock
            {
                FontFamily = new FontFamily("Georgia, Noto Serif SC"),
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 1, 0, 0)
            };
            _brandGroup.Children.Add(_brandTitle);
            _brandGroup.Children.Add(_brandRule);
            _brandGroup.Children.Add(_brandCount);

            // Quiet 2-Segment Top Switcher: 书架 | 书摘墙
            _navTrack = new Border
            {
                Height = 30,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(2.5),
                Margin = new Thickness(18, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            WindowChrome.SetIsHitTestVisibleInChrome(_navTrack, true);
            Grid navGrid = new Grid();
            navGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            navGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
            _navShelfBtn = CreateSimpleSegment("书架");
            _navShelfBtn.Height = 25;
            _navShelfBtn.Click += delegate { SwitchTopView(false); };
            WindowChrome.SetIsHitTestVisibleInChrome(_navShelfBtn, true);
            Grid.SetColumn(_navShelfBtn, 0);
            navGrid.Children.Add(_navShelfBtn);
            _navWallBtn = CreateSimpleSegment("书摘墙");
            _navWallBtn.Height = 25;
            _navWallBtn.ToolTip = "汇集全库划线、批注与实体和纸明信片";
            _navWallBtn.Click += delegate { SwitchTopView(true); };
            WindowChrome.SetIsHitTestVisibleInChrome(_navWallBtn, true);
            Grid.SetColumn(_navWallBtn, 1);
            navGrid.Children.Add(_navWallBtn);
            _navTrack.Child = navGrid;
            _brandGroup.Children.Add(_navTrack);

            Grid.SetColumn(_brandGroup, 0);
            _headerBar.Children.Add(_brandGroup);

            _shelfActionsGroup = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            };

            // Quiet collapsible shelf search input
            _searchHost = new Border
            {
                Height = 30,
                Width = 170,
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 8, 0),
                Padding = new Thickness(8, 0, 8, 0),
                Visibility = Visibility.Collapsed
            };
            WindowChrome.SetIsHitTestVisibleInChrome(_searchHost, true);
            _shelfSearchBox = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 12,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            WindowChrome.SetIsHitTestVisibleInChrome(_shelfSearchBox, true);
            _shelfSearchBox.TextChanged += delegate { RefreshBookCountAndShelf(); };
            _shelfSearchBox.KeyDown += delegate(object s, KeyEventArgs ke)
            {
                if (ke.Key == Key.Escape)
                {
                    CloseShelfSearch();
                    ke.Handled = true;
                }
            };
            _searchHost.Child = _shelfSearchBox;

            _shelfSearchIcon = Make1PxIcon("M 5,1 A 4,4 0 1 1 4.99,1 Z M 8.2,8.2 L 11.2,11.2", 12, 12);
            _shelfSearchBtn = CreateHairlineGhostButton(_shelfSearchIcon, 30);
            _shelfSearchBtn.Width = 30;
            _shelfSearchBtn.Padding = new Thickness(0);
            _shelfSearchBtn.Margin = new Thickness(0, 0, 8, 0);
            _shelfSearchBtn.ToolTip = "搜索藏书 (Ctrl+F)";
            _shelfSearchBtn.Click += delegate
            {
                if (_searchHost.Visibility == Visibility.Visible && string.IsNullOrEmpty(_shelfSearchBox.Text))
                {
                    CloseShelfSearch();
                }
                else
                {
                    OpenShelfSearch();
                }
            };
            WindowChrome.SetIsHitTestVisibleInChrome(_shelfSearchBtn, true);

            _sortText = new TextBlock
            {
                Text = SortLabels[0],
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11.8,
                VerticalAlignment = VerticalAlignment.Center
            };
            _sortBtn = CreateHairlineGhostButton(_sortText, 30);
            _sortBtn.Padding = new Thickness(10, 0, 10, 0);
            _sortBtn.Margin = new Thickness(0, 0, 8, 0);
            _sortBtn.ToolTip = "切换书架排序方式（手动排序时可拖动书脊换序）";
            _sortBtn.Click += delegate { CycleSortMode(); };
            WindowChrome.SetIsHitTestVisibleInChrome(_sortBtn, true);

            _atmosphereIcon = Make1PxIcon("M 6,1.2 V 2.8 M 6,9.2 V 10.8 M 1.2,6 H 2.8 M 9.2,6 H 10.8 M 2.6,2.6 L 3.7,3.7 M 8.3,8.3 L 9.4,9.4 M 9.4,2.6 L 8.3,3.7 M 3.7,8.3 L 2.6,9.4 M 6,3.8 A 2.2,2.2 0 1 1 5.99,3.8 Z", 12, 12);
            _atmosphereBtn = CreateHairlineGhostButton(_atmosphereIcon, 30);
            _atmosphereBtn.Width = 30;
            _atmosphereBtn.Padding = new Thickness(0);
            _atmosphereBtn.Margin = new Thickness(0, 0, 8, 0);
            _atmosphereBtn.ToolTip = "切换昼夜光境";
            _atmosphereBtn.Click += delegate { ToggleAtmosphere(); };
            WindowChrome.SetIsHitTestVisibleInChrome(_atmosphereBtn, true);

            _importText = new TextBlock
            {
                Text = "＋ 导入藏书",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            };
            _importBtn = CreateHairlineGhostButton(_importText, 30);
            _importBtn.Padding = new Thickness(12, 0, 13, 0);
            _importBtn.Click += delegate { OnImportRequested(); };
            WindowChrome.SetIsHitTestVisibleInChrome(_importBtn, true);

            _shelfActionsGroup.Children.Add(_searchHost);
            _shelfActionsGroup.Children.Add(_shelfSearchBtn);
            _shelfActionsGroup.Children.Add(_sortBtn);
            _shelfActionsGroup.Children.Add(_atmosphereBtn);
            _shelfActionsGroup.Children.Add(_importBtn);
            Grid.SetColumn(_shelfActionsGroup, 1);
            _headerBar.Children.Add(_shelfActionsGroup);

            _winCtrlRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _minBtn = CreateMinimalWindowBtn(Make1PxIcon("M 1,5.5 H 11", 12, 11), false);
            _minBtn.ToolTip = "最小化";
            _minBtn.Click += delegate { WindowState = WindowState.Minimized; };

            _maxIcon = Make1PxIcon("M 1,1 H 10 V 10 H 1 Z", 11, 11);
            _maxBtn = CreateMinimalWindowBtn(_maxIcon, false);
            _maxBtn.ToolTip = "最大化 / 还原";
            _maxBtn.Click += delegate
            {
                if (_isFullscreen) { ToggleFullscreen(); return; }
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            };

            _closeBtn = CreateMinimalWindowBtn(Make1PxIcon("M 1,1 L 10,10 M 10,1 L 1,10", 11, 11), true);
            _closeBtn.ToolTip = "关闭";
            _closeBtn.Click += delegate { Close(); };

            _winCtrlRow.Children.Add(_minBtn);
            _winCtrlRow.Children.Add(_maxBtn);
            _winCtrlRow.Children.Add(_closeBtn);
            Grid.SetColumn(_winCtrlRow, 2);
            _headerBar.Children.Add(_winCtrlRow);

            Grid.SetRow(_headerBar, 0);
            _canvasHost.Children.Add(_headerBar);

            // ===================== INLINE LINEN NOTICE / CONFIRM MODAL =====================
            _modalBackdrop = new Grid
            {
                Visibility = Visibility.Collapsed,
                Background = ColorUtil.FrozenBrush(Color.FromArgb(95, 20, 18, 16))
            };
            Grid.SetRowSpan(_modalBackdrop, 2);

            _modalSheet = new Border
            {
                Width = 370,
                Padding = new Thickness(26, 24, 26, 22),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Effect = new DropShadowEffect { Color = Color.FromRgb(18, 15, 12), BlurRadius = 32, ShadowDepth = 10, Direction = 270, Opacity = 0.16 }
            };
            StackPanel modalStack = new StackPanel();
            _modalTitle = new TextBlock
            {
                FontFamily = new FontFamily("Noto Serif SC, STSong"),
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 10)
            };
            _modalMessage = new TextBlock
            {
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 21,
                Margin = new Thickness(0, 0, 0, 22)
            };
            StackPanel modalBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            _modalCancelBtn = CreateTextLinkButton("取消");
            _modalCancelBtn.Margin = new Thickness(0, 0, 16, 0);
            _modalCancelBtn.Click += delegate { CloseInlineModal(); };
            _modalConfirmBtn = CreatePrimarySquareButton("确认");
            _modalConfirmBtn.Click += delegate
            {
                Action cb = _pendingModalConfirm;
                CloseInlineModal();
                if (cb != null) cb();
            };
            modalBtns.Children.Add(_modalCancelBtn);
            modalBtns.Children.Add(_modalConfirmBtn);
            modalStack.Children.Add(_modalTitle);
            modalStack.Children.Add(_modalMessage);
            modalStack.Children.Add(modalBtns);
            _modalSheet.Child = modalStack;
            _modalBackdrop.Children.Add(_modalSheet);
            _canvasHost.Children.Add(_modalBackdrop);

            // ===================== INLINE BOOK METADATA & SPINE EDITOR MODAL =====================
            _editBackdrop = new Grid
            {
                Visibility = Visibility.Collapsed,
                Background = ColorUtil.FrozenBrush(Color.FromArgb(95, 20, 18, 16))
            };
            Grid.SetRowSpan(_editBackdrop, 2);

            _editSheet = new Border
            {
                Width = 440,
                Padding = new Thickness(26, 22, 26, 22),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Effect = new DropShadowEffect { Color = Color.FromRgb(18, 15, 12), BlurRadius = 32, ShadowDepth = 10, Direction = 270, Opacity = 0.18 }
            };
            StackPanel editStack = new StackPanel();
            _editHeader = new TextBlock
            {
                Text = "编辑书目与外观",
                FontFamily = new FontFamily("Noto Serif SC, STSong"),
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 14)
            };
            editStack.Children.Add(_editHeader);

            _editTitleBox = AddEditorField(editStack, "书名", false);
            Grid metaTwoCol = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            metaTwoCol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            metaTwoCol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            metaTwoCol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            StackPanel aCol = new StackPanel();
            _editAuthorBox = AddEditorField(aCol, "作者", false);
            Grid.SetColumn(aCol, 0);
            metaTwoCol.Children.Add(aCol);
            StackPanel pCol = new StackPanel();
            _editPublisherBox = AddEditorField(pCol, "文库 / 出版社", false);
            Grid.SetColumn(pCol, 2);
            metaTwoCol.Children.Add(pCol);
            editStack.Children.Add(metaTwoCol);

            _editDescBox = AddEditorField(editStack, "简介", true);

            Grid craftTwoCol = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            craftTwoCol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
            craftTwoCol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            craftTwoCol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
            StackPanel serCol = new StackPanel();
            _editSeriesBox = AddEditorField(serCol, "系列书盒名（同系列自动归入精装函套）", false);
            Grid.SetColumn(serCol, 0);
            craftTwoCol.Children.Add(serCol);
            StackPanel sealCol = new StackPanel();
            _editSealBox = AddEditorField(sealCol, "藏书印落款（1–4字）", false);
            Grid.SetColumn(sealCol, 2);
            craftTwoCol.Children.Add(sealCol);
            editStack.Children.Add(craftTwoCol);

            _editObiBox = AddEditorField(editStack, "自定义书腰评语（印于实体书脊与 3D 封面腰封）", false);

            editStack.Children.Add(MakeEditCaption("书脊版式"));
            _editStyleTrack = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(3), Margin = new Thickness(0, 5, 0, 12) };
            Grid stGrid = new Grid();
            stGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            stGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            stGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _editStyleBtns = new Button[3];
            string[] styleNames = new[] { "经典书腰", "典藏双线", "现代色标" };
            for (int si = 0; si < 3; si++)
            {
                int capturedIdx = si;
                Button sb = CreateSimpleSegment(styleNames[si]);
                sb.Click += delegate { _editSelectedStyle = capturedIdx; StyleEditModalTheme(); };
                Grid.SetColumn(sb, si);
                stGrid.Children.Add(sb);
                _editStyleBtns[si] = sb;
            }
            _editStyleTrack.Child = stGrid;
            editStack.Children.Add(_editStyleTrack);

            editStack.Children.Add(MakeEditCaption("书脊色与封面"));
            Grid colorRow = new Grid { Margin = new Thickness(0, 6, 0, 18) };
            colorRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            colorRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            colorRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _editSwatchesRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (string hex in SpinePresetHexes)
            {
                string capturedHex = hex;
                Border sw = new Border
                {
                    Width = 20,
                    Height = 20,
                    CornerRadius = new CornerRadius(10),
                    Margin = new Thickness(0, 0, 6, 0),
                    Background = ColorUtil.FrozenBrush(ColorUtil.ParseHex(hex, Colors.SlateGray)),
                    BorderBrush = ColorUtil.FrozenBrush(Color.FromArgb(60, 0, 0, 0)),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    ToolTip = hex
                };
                sw.MouseLeftButtonUp += delegate { _editHexBox.Text = capturedHex; };
                _editSwatchesRow.Children.Add(sw);
            }
            Grid.SetColumn(_editSwatchesRow, 0);
            colorRow.Children.Add(_editSwatchesRow);

            _editHexBox = new TextBox
            {
                Width = 76,
                Height = 28,
                Margin = new Thickness(6, 0, 8, 0),
                Padding = new Thickness(6, 3, 6, 3),
                FontFamily = new FontFamily("Consolas, Segoe UI Variable Text"),
                FontSize = 11.5,
                BorderThickness = new Thickness(1),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_editHexBox, 1);
            colorRow.Children.Add(_editHexBox);

            _editCoverBtn = CreateHairlineGhostButton(new TextBlock
            {
                Text = "更换封面…",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11.8
            }, 28);
            _editCoverBtn.Padding = new Thickness(10, 0, 10, 0);
            _editCoverBtn.Click += OnReplaceCoverClicked;
            Grid.SetColumn(_editCoverBtn, 2);
            colorRow.Children.Add(_editCoverBtn);
            editStack.Children.Add(colorRow);

            DockPanel editBottomRow = new DockPanel();
            _editFinishedBtn = CreateHairlineGhostButton(new TextBlock
            {
                Text = "加盖「阅毕」朱砂章",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11.8
            }, 34);
            _editFinishedBtn.Padding = new Thickness(12, 0, 12, 0);
            _editFinishedBtn.Click += delegate { _editIsFinished = !_editIsFinished; StyleEditModalTheme(); };
            DockPanel.SetDock(_editFinishedBtn, Dock.Left);
            editBottomRow.Children.Add(_editFinishedBtn);

            StackPanel editBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            _editCancelBtn = CreateTextLinkButton("取消");
            _editCancelBtn.Margin = new Thickness(0, 0, 16, 0);
            _editCancelBtn.Click += delegate { CloseEditBookModal(); };
            _editSaveBtn = CreatePrimarySquareButton("保存修改");
            _editSaveBtn.Click += delegate { SaveEditBookModal(); };
            editBtns.Children.Add(_editCancelBtn);
            editBtns.Children.Add(_editSaveBtn);
            editBottomRow.Children.Add(editBtns);
            editStack.Children.Add(editBottomRow);

            _editSheet.Child = editStack;
            _editBackdrop.Children.Add(_editSheet);
            _canvasHost.Children.Add(_editBackdrop);

            // ===================== DRAG-AND-DROP OVERLAY =====================
            _dropOverlay = new Border { Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            Grid.SetRowSpan(_dropOverlay, 2);
            _dropInnerBox = new Border
            {
                Width = 460,
                Height = 172,
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _dropLabel = new TextBlock
            {
                Text = "松开鼠标，将电子书陈列上架（支持 EPUB / TXT / PDF / MOBI / DOCX / MD / CBZ 等）",
                FontFamily = new FontFamily("Noto Serif SC, STSong"),
                FontSize = 14.5,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(28, 0, 28, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _dropInnerBox.Child = _dropLabel;
            _dropOverlay.Child = _dropInnerBox;
            _canvasHost.Children.Add(_dropOverlay);

            // ===================== TOP-LEVEL WASHI POSTCARD PREVIEW MODAL =====================
            _postcardOverlay = new PostcardModalOverlay();
            Grid.SetRowSpan(_postcardOverlay, 2);
            _canvasHost.Children.Add(_postcardOverlay);

            StateChanged += OnWindowStateChanged;
            SizeChanged += delegate { UpdateInspectLayout(); };
            Loaded += OnWindowLoaded;
            Closing += OnWindowClosing;
            PreviewKeyDown += OnWindowKeyDown;
            DragEnter += OnWindowDragEnter;
            DragLeave += OnWindowDragLeave;
            Drop += OnWindowDrop;

            ApplyAtmospherePalette();
            RefreshBookCountAndShelf();
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            if (_library.State.WindowMaximized)
            {
                WindowState = WindowState.Maximized;
            }
            if (_startupEpubs.Count > 0)
            {
                ImportEpubFilesAsync(_startupEpubs.ToArray(), true);
            }
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            SaveWindowBounds();
            _library.SaveState();
            _readerView.DisposeResources();
            BookResourceCache.DisposeAll();
        }

        private void RestoreWindowBounds()
        {
            LibraryState st = _library.State;
            if (st.WindowWidth >= MinWidth && st.WindowHeight >= MinHeight)
            {
                double vw = SystemParameters.VirtualScreenWidth;
                double vh = SystemParameters.VirtualScreenHeight;
                double vl = SystemParameters.VirtualScreenLeft;
                double vt = SystemParameters.VirtualScreenTop;

                double w = Math.Min(st.WindowWidth, vw);
                double h = Math.Min(st.WindowHeight, vh);
                Width = w;
                Height = h;

                if (st.WindowLeft >= vl - 80 && st.WindowLeft <= vl + vw - 120
                    && st.WindowTop >= vt - 40 && st.WindowTop <= vt + vh - 120)
                {
                    WindowStartupLocation = WindowStartupLocation.Manual;
                    Left = st.WindowLeft;
                    Top = st.WindowTop;
                }
            }
        }

        private void SaveWindowBounds()
        {
            if (_isFullscreen) return;
            _library.State.WindowMaximized = (WindowState == WindowState.Maximized);
            Rect r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            if (r.Width >= MinWidth && r.Height >= MinHeight && !double.IsInfinity(r.Left))
            {
                _library.State.WindowLeft = r.Left;
                _library.State.WindowTop = r.Top;
                _library.State.WindowWidth = r.Width;
                _library.State.WindowHeight = r.Height;
            }
        }

        private void ToggleFullscreen()
        {
            if (!_isFullscreen)
            {
                _preFullscreenState = WindowState;
                _isFullscreen = true;
                WindowState = WindowState.Maximized;
                _windowFrame.Padding = new Thickness(0);
                _windowFrame.BorderThickness = new Thickness(0);
            }
            else
            {
                _isFullscreen = false;
                WindowState = _preFullscreenState == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal;
                ApplyMaximizePadding();
            }
        }

        private void ApplyMaximizePadding()
        {
            if (_isFullscreen)
            {
                _windowFrame.Padding = new Thickness(0);
                _windowFrame.BorderThickness = new Thickness(0);
                return;
            }
            if (WindowState == WindowState.Maximized)
            {
                Thickness rb = SystemParameters.WindowResizeBorderThickness;
                double pad = Math.Max(6.0, Math.Round(rb.Left + 2.0));
                _windowFrame.Padding = new Thickness(pad);
                _windowFrame.BorderThickness = new Thickness(0);
                _maxIcon.Data = Geometry.Parse("M 3,1 H 11 V 9 H 9 M 1,3 H 9 V 11 H 1 Z");
            }
            else
            {
                _windowFrame.Padding = new Thickness(0);
                _windowFrame.BorderThickness = new Thickness(1);
                _maxIcon.Data = Geometry.Parse("M 1,1 H 10 V 10 H 1 Z");
            }
        }

        private void UpdateInspectLayout()
        {
            double bookRightX;
            _stage3D.GetInspectBookBounds(out bookRightX);
            double stageW = _stageRoot.ActualWidth > 100 ? _stageRoot.ActualWidth : Width;
            double gap = Math.Max(28.0, Math.Min(56.0, stageW * 0.042));
            double leftMargin = bookRightX + gap;
            double maxPanelW = Math.Max(220.0, Math.Min(368.0, stageW - leftMargin - 36.0));
            _editorialSpecPanel.Width = maxPanelW;
            _editorialSpecPanel.Margin = new Thickness(leftMargin, 24, 0, 0);
        }

        private void ApplyAtmospherePalette()
        {
            _palette = GalleryPalette.For((GalleryAtmosphere)_library.State.AtmosphereIndex);

            Background = ColorUtil.FrozenBrush(_palette.Canvas);
            _windowFrame.Background = ColorUtil.FrozenBrush(_palette.Canvas);
            _windowFrame.BorderBrush = ColorUtil.FrozenBrush(_palette.Hairline);
            _paperGrainLayer.Background = BookTextureFactory.GetPaperGrainBrush(_palette.IsDark);

            _brandTitle.Foreground = ColorUtil.FrozenBrush(_palette.PrimaryInk);
            _brandRule.Background = ColorUtil.FrozenBrush(_palette.Hairline);
            _brandCount.Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk);

            Color navTrackBg = _palette.IsDark ? Color.FromRgb(42, 45, 52) : Color.FromRgb(234, 230, 222);
            Color navActiveBg = _palette.IsDark ? Color.FromRgb(58, 62, 70) : Color.FromRgb(255, 254, 251);
            _navTrack.Background = ColorUtil.FrozenBrush(navTrackBg);
            _navShelfBtn.Background = !_wallActive ? ColorUtil.FrozenBrush(navActiveBg) : Brushes.Transparent;
            _navShelfBtn.Foreground = ColorUtil.FrozenBrush(!_wallActive ? _palette.PrimaryInk : _palette.SecondaryInk);
            _navShelfBtn.FontWeight = !_wallActive ? FontWeights.Medium : FontWeights.Normal;
            _navWallBtn.Background = _wallActive ? ColorUtil.FrozenBrush(navActiveBg) : Brushes.Transparent;
            _navWallBtn.Foreground = ColorUtil.FrozenBrush(_wallActive ? _palette.PrimaryInk : _palette.SecondaryInk);
            _navWallBtn.FontWeight = _wallActive ? FontWeights.Medium : FontWeights.Normal;

            _searchHost.Background = ColorUtil.FrozenBrush(_palette.ElevatedSurface);
            _searchHost.BorderBrush = ColorUtil.FrozenBrush(_palette.Hairline);
            _shelfSearchBox.Foreground = ColorUtil.FrozenBrush(_palette.PrimaryInk);
            _shelfSearchBox.CaretBrush = ColorUtil.FrozenBrush(_palette.PrimaryInk);
            _shelfSearchIcon.Stroke = ColorUtil.FrozenBrush(_palette.SecondaryInk);
            _shelfSearchBtn.BorderBrush = ColorUtil.FrozenBrush(_palette.Hairline);

            _sortText.Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk);
            _sortBtn.BorderBrush = ColorUtil.FrozenBrush(_palette.Hairline);

            _atmosphereIcon.Data = _palette.IsDark
                ? Geometry.Parse("M 6,1.2 V 2.8 M 6,9.2 V 10.8 M 1.2,6 H 2.8 M 9.2,6 H 10.8 M 2.6,2.6 L 3.7,3.7 M 8.3,8.3 L 9.4,9.4 M 9.4,2.6 L 8.3,3.7 M 3.7,8.3 L 2.6,9.4 M 6,3.8 A 2.2,2.2 0 1 1 5.99,3.8 Z")
                : Geometry.Parse("M 9.6,7.6 A 4.4,4.4 0 1 1 4.8,1.8 A 3.4,3.4 0 0 0 9.6,7.6 Z");
            _atmosphereIcon.Stroke = ColorUtil.FrozenBrush(_palette.SecondaryInk);
            _atmosphereBtn.BorderBrush = ColorUtil.FrozenBrush(_palette.Hairline);

            _importText.Foreground = ColorUtil.FrozenBrush(_palette.PrimaryInk);
            _importBtn.BorderBrush = ColorUtil.FrozenBrush(_palette.Hairline);

            SetWindowControlStroke(_palette.PrimaryInk);

            _specImprint.Foreground = ColorUtil.FrozenBrush(_palette.Accent);
            _specTitle.Foreground = ColorUtil.FrozenBrush(_palette.PrimaryInk);
            _specAuthor.Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk);
            _specObiQuote.Foreground = ColorUtil.FrozenBrush(_palette.Accent);
            _specRule.Background = ColorUtil.FrozenBrush(_palette.Hairline);
            _specPagesVal.Foreground = ColorUtil.FrozenBrush(_palette.PrimaryInk);
            _specThickVal.Foreground = ColorUtil.FrozenBrush(_palette.PrimaryInk);
            _specProgVal.Foreground = ColorUtil.FrozenBrush(_palette.PrimaryInk);
            _specPagesLbl.Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk);
            _specThickLbl.Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk);
            _specProgLbl.Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk);
            _specDesc.Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk);

            _specOpenBtn.Background = ColorUtil.FrozenBrush(_palette.IsDark ? Color.FromRgb(214, 211, 203) : Color.FromRgb(35, 33, 30));
            _specOpenBtn.Foreground = ColorUtil.FrozenBrush(_palette.IsDark ? Color.FromRgb(22, 23, 26) : Color.FromRgb(251, 249, 244));
            _specGalleryLink.Foreground = ColorUtil.FrozenBrush(_palette.Accent);
            _specEditLink.Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk);
            _specReturnLink.Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk);

            _modalSheet.Background = ColorUtil.FrozenBrush(_palette.ElevatedSurface);
            _modalSheet.BorderBrush = ColorUtil.FrozenBrush(_palette.Hairline);
            _modalTitle.Foreground = ColorUtil.FrozenBrush(_palette.PrimaryInk);
            _modalMessage.Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk);
            _modalCancelBtn.Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk);
            _modalConfirmBtn.Background = ColorUtil.FrozenBrush(_palette.Accent);
            _modalConfirmBtn.Foreground = ColorUtil.FrozenBrush(Color.FromRgb(251, 249, 244));

            StyleEditModalTheme();

            _dropOverlay.Background = ColorUtil.FrozenBrush(Color.FromArgb(215, _palette.Canvas.R, _palette.Canvas.G, _palette.Canvas.B));
            _dropInnerBox.Background = ColorUtil.FrozenBrush(_palette.ElevatedSurface);
            _dropInnerBox.BorderBrush = ColorUtil.FrozenBrush(_palette.Accent);
            _dropLabel.Foreground = ColorUtil.FrozenBrush(_palette.PrimaryInk);

            _shelfView.SetPalette(_palette);
            _stage3D.SetPalette(_palette);
            _postcardOverlay.ApplyTheme(_palette);
            if (_wallActive) _quoteWall.SetData(_library.State.Books, _palette, _library.State.OwnerSealName);
        }

        private void StyleEditModalTheme()
        {
            _editSheet.Background = ColorUtil.FrozenBrush(_palette.ElevatedSurface);
            _editSheet.BorderBrush = ColorUtil.FrozenBrush(_palette.Hairline);
            _editHeader.Foreground = ColorUtil.FrozenBrush(_palette.PrimaryInk);
            Color inputBg = _palette.IsDark ? Color.FromRgb(24, 26, 30) : Colors.White;
            foreach (TextBox tb in new[] { _editTitleBox, _editAuthorBox, _editPublisherBox, _editSeriesBox, _editSealBox, _editObiBox, _editDescBox, _editHexBox })
            {
                tb.Background = ColorUtil.FrozenBrush(inputBg);
                tb.Foreground = ColorUtil.FrozenBrush(_palette.PrimaryInk);
                tb.CaretBrush = ColorUtil.FrozenBrush(_palette.PrimaryInk);
                tb.BorderBrush = ColorUtil.FrozenBrush(_palette.Hairline);
            }
            _editCoverBtn.BorderBrush = ColorUtil.FrozenBrush(_palette.Hairline);
            TextBlock covLbl = _editCoverBtn.Content as TextBlock;
            if (covLbl != null) covLbl.Foreground = ColorUtil.FrozenBrush(_palette.PrimaryInk);

            Color vermilion = Color.FromRgb(168, 56, 44);
            _editFinishedBtn.Background = _editIsFinished ? ColorUtil.FrozenBrush(vermilion) : Brushes.Transparent;
            _editFinishedBtn.BorderBrush = ColorUtil.FrozenBrush(_editIsFinished ? vermilion : _palette.Hairline);
            TextBlock finLbl = _editFinishedBtn.Content as TextBlock;
            if (finLbl != null)
            {
                finLbl.Text = _editIsFinished ? "已加盖「阅毕」朱砂章 ✓" : "加盖「阅毕」朱砂章";
                finLbl.Foreground = ColorUtil.FrozenBrush(_editIsFinished ? Colors.White : _palette.PrimaryInk);
            }

            Color trackBg = _palette.IsDark ? Color.FromRgb(44, 47, 54) : Color.FromRgb(236, 233, 226);
            Color activeBg = _palette.IsDark ? Color.FromRgb(58, 62, 70) : Color.FromRgb(255, 254, 251);
            _editStyleTrack.Background = ColorUtil.FrozenBrush(trackBg);
            for (int i = 0; i < _editStyleBtns.Length; i++)
            {
                bool active = (i == _editSelectedStyle);
                _editStyleBtns[i].Background = active ? ColorUtil.FrozenBrush(activeBg) : Brushes.Transparent;
                _editStyleBtns[i].Foreground = ColorUtil.FrozenBrush(active ? _palette.PrimaryInk : _palette.SecondaryInk);
                _editStyleBtns[i].FontWeight = active ? FontWeights.Medium : FontWeights.Normal;
            }
            _editCancelBtn.Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk);
            _editSaveBtn.Background = ColorUtil.FrozenBrush(_palette.Accent);
            _editSaveBtn.Foreground = ColorUtil.FrozenBrush(Color.FromRgb(251, 249, 244));
        }

        private void SwitchTopView(bool showWall)
        {
            if (_readerView.Visibility == Visibility.Visible || _stage3D.Mode != StageMode.Hidden) return;
            _wallActive = showWall;
            _shelfView.Visibility = showWall ? Visibility.Collapsed : Visibility.Visible;
            _quoteWall.Visibility = showWall ? Visibility.Visible : Visibility.Collapsed;
            _searchHost.Visibility = Visibility.Collapsed;
            _shelfSearchBtn.Visibility = showWall ? Visibility.Collapsed : Visibility.Visible;
            _sortBtn.Visibility = showWall ? Visibility.Collapsed : Visibility.Visible;
            if (showWall)
            {
                _quoteWall.SetData(_library.State.Books, _palette, _library.State.OwnerSealName);
            }
            else
            {
                RefreshBookCountAndShelf();
            }
            ApplyAtmospherePalette();
        }

        private void OnOpenQuoteFromWall(BookItem book, HighlightEntry hl)
        {
            if (book == null || hl == null) return;
            SwitchTopView(false);
            _pendingQuoteAnchor = hl.StartAnchor();
            UpdateLayout();
            OnDirectOpenRequested(book);
        }

        private void OnDeleteQuoteFromWall(BookItem book, HighlightEntry hl)
        {
            if (book != null && book.Highlights != null)
            {
                book.Highlights.Remove(hl);
                _library.SaveState();
            }
        }

        private void OnPostcardRequested(BookItem book, HighlightEntry hl)
        {
            _postcardOverlay.Show(book, hl, _palette, _library.State.OwnerSealName);
        }

        private void ToggleActiveBookFinishedSeal()
        {
            if (_activeBook == null) return;
            _activeBook.IsFinished = !_activeBook.IsFinished;
            _library.SaveState();
            _shelfView.InvalidateBookTexture(_activeBook.Id);
            BookResourceCache.EvictCovers(_activeBook.Id);
            PopulateEditorialSpec(_activeBook);
            RefreshBookCountAndShelf();
            _shelfView.SetPulledOutBook(_activeBook.Id);
        }

        private void OpenShelfSearch()
        {
            _searchHost.Visibility = Visibility.Visible;
            _shelfSearchBox.Focus();
            _shelfSearchBox.SelectAll();
        }

        private void CloseShelfSearch()
        {
            _shelfSearchBox.Text = string.Empty;
            _searchHost.Visibility = Visibility.Collapsed;
            RefreshBookCountAndShelf();
        }

        private void CycleSortMode()
        {
            int next = (_library.State.SortMode + 1) % SortLabels.Length;
            _library.State.SortMode = next;
            _library.SaveState();
            RefreshBookCountAndShelf();
        }

        private List<BookItem> GetDisplayedBooks(out bool isFiltered)
        {
            string q = (_shelfSearchBox.Text ?? string.Empty).Trim();
            isFiltered = !string.IsNullOrEmpty(q);
            IEnumerable<BookItem> seq = _library.State.Books;
            if (isFiltered)
            {
                seq = seq.Where(b =>
                    (b.Title ?? string.Empty).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                    || (b.Author ?? string.Empty).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                    || (b.Publisher ?? string.Empty).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
            }

            ShelfSortMode mode = (ShelfSortMode)(_library.State.SortMode % SortLabels.Length);
            if (mode == ShelfSortMode.RecentlyRead)
            {
                seq = seq.OrderByDescending(b => b.ParseUtc(b.LastReadUtc)).ThenByDescending(b => b.ParseUtc(b.AddedUtc));
            }
            else if (mode == ShelfSortMode.Title)
            {
                seq = seq.OrderBy(b => b.Title ?? string.Empty, StringComparer.CurrentCultureIgnoreCase);
            }
            else if (mode == ShelfSortMode.RecentlyAdded)
            {
                seq = seq.OrderByDescending(b => b.ParseUtc(b.AddedUtc));
            }
            else if (mode == ShelfSortMode.Progress)
            {
                seq = seq.OrderByDescending(b => b.ReadingProgress).ThenByDescending(b => b.ParseUtc(b.LastReadUtc));
            }
            return seq.ToList();
        }

        private void RefreshBookCountAndShelf()
        {
            int modeIdx = Math.Max(0, Math.Min(SortLabels.Length - 1, _library.State.SortMode));
            _sortText.Text = SortLabels[modeIdx];

            bool isFiltered;
            List<BookItem> displayed = GetDisplayedBooks(out isFiltered);
            _brandCount.Text = isFiltered
                ? string.Format("{0} / {1} 册", displayed.Count, _library.State.Books.Count)
                : string.Format("{0} 册", _library.State.Books.Count);
            bool allowReorder = !isFiltered && modeIdx == (int)ShelfSortMode.Manual;
            _shelfView.SetBooks(displayed, allowReorder, isFiltered && displayed.Count == 0);
        }

        private void OnShelfBookReordered(BookItem dragged, BookItem target, bool after)
        {
            _library.MoveBook(dragged, target, after);
            RefreshBookCountAndShelf();
        }

        private void ToggleAtmosphere()
        {
            GalleryAtmosphere next = _library.State.AtmosphereIndex == 0
                ? GalleryAtmosphere.QuietObsidian
                : GalleryAtmosphere.DaylightGallery;
            _library.State.AtmosphereIndex = (int)next;
            _library.SaveState();
            ApplyAtmospherePalette();
        }

        private void OnWindowStateChanged(object sender, EventArgs e)
        {
            ApplyMaximizePadding();
        }

        private void SetWindowControlStroke(Color col)
        {
            Brush b = ColorUtil.FrozenBrush(col);
            foreach (Button btn in new[] { _minBtn, _maxBtn, _closeBtn })
            {
                ShapePath p = btn.Content as ShapePath;
                if (p != null) p.Stroke = b;
            }
        }

        private void UpdateHeaderVisibilityForReader(bool reading)
        {
            _brandGroup.Visibility = reading ? Visibility.Collapsed : Visibility.Visible;
            _shelfActionsGroup.Visibility = reading ? Visibility.Collapsed : Visibility.Visible;
            if (reading)
            {
                ReaderTheme rt = (ReaderTheme)_library.State.ReaderThemeIndex;
                bool night = rt == ReaderTheme.QuietNight;
                Color bg = night ? Color.FromRgb(22, 23, 26)
                    : (rt == ReaderTheme.SageMist ? Color.FromRgb(218, 227, 217)
                    : (rt == ReaderTheme.PaperWhite ? Color.FromRgb(244, 241, 234) : Color.FromRgb(234, 226, 214)));
                _windowFrame.Background = ColorUtil.FrozenBrush(bg);
                SetWindowControlStroke(night ? Color.FromRgb(214, 211, 203) : Color.FromRgb(35, 33, 30));
            }
            else
            {
                _windowFrame.Background = ColorUtil.FrozenBrush(_palette.Canvas);
                SetWindowControlStroke(_palette.PrimaryInk);
            }
        }

        private void OnStageBlurProgressChanged(double factor)
        {
            _shelfBlurEffect.Radius = Math.Round(14.0 * factor, 1);
        }

        private void OnShelfBookSelected(BookItem book, Rect spineRect, BitmapSource spine3DTex)
        {
            if (_stage3D.Mode != StageMode.Hidden || _readerView.Visibility == Visibility.Visible) return;
            BeginPullOutBook(book, spineRect, spine3DTex, false);
        }

        private void OnDirectOpenRequested(BookItem book)
        {
            if (_stage3D.Mode != StageMode.Hidden || _readerView.Visibility == Visibility.Visible) return;
            if (book.IsMissing) { OnRelinkBookRequested(book); return; }
            Rect rect = _shelfView.GetBookScreenRect(book.Id, _stageRoot);
            BitmapSource spine3D = _shelfView.GetCachedSpineTexture(book, true);
            BeginPullOutBook(book, rect, spine3D, true);
        }

        private void BeginPullOutBook(BookItem book, Rect spineRect, BitmapSource spine3DTex, bool autoOpen)
        {
            _activeBook = book;
            _activeSpine3DTex = spine3DTex ?? _shelfView.GetCachedSpineTexture(book, true);
            _autoOpenAfterPullOut = autoOpen;

            // Background prefetch while the 3D pull-out & inspection happen!
            BookResourceCache.PrefetchEpub(book);

            bool rightBound = _library.State.VerticalLayout;
            ReaderTheme rTheme = (ReaderTheme)_library.State.ReaderThemeIndex;
            _activeFrontCoverTex = BookResourceCache.GetFrontCover(book, rightBound);
            _activeBackCoverTex = BookResourceCache.GetBackCover(book);
            _activeEndpaperTex = BookTextureFactory.RenderInnerEndpaperTexture(book, rTheme, 640, 910, rightBound);
            _activeTitlePageTex = BookTextureFactory.RenderTitlePageTexture(book, rTheme, 640, 910, rightBound, _library.State.OwnerSealName);

            PopulateEditorialSpec(book);
            UpdateInspectLayout();

            _shelfView.SetPulledOutBook(book.Id);
            _stage3D.StartPullOut(
                book,
                spineRect,
                _activeSpine3DTex,
                _activeFrontCoverTex,
                _activeBackCoverTex,
                _activeEndpaperTex,
                _activeTitlePageTex,
                rightBound);
        }

        private void PopulateEditorialSpec(BookItem book)
        {
            string pub = string.IsNullOrWhiteSpace(book.Publisher) ? "轻文库" : book.Publisher.Trim();
            string fmt = string.IsNullOrWhiteSpace(book.Format) ? "EPUB" : book.Format.ToUpperInvariant();
            string seriesTag = string.IsNullOrWhiteSpace(book.SeriesName) ? "" : ("   ·   " + book.SeriesName.Trim() + " 系列");
            _specImprint.Text = (pub.IndexOf(fmt, StringComparison.OrdinalIgnoreCase) >= 0
                ? SpaceOutLabel(pub)
                : (SpaceOutLabel(pub) + "   ·   " + fmt)) + seriesTag;
            string sealLbl = book.IsFinished ? "阅毕" : (string.IsNullOrWhiteSpace(_library.State.OwnerSealName) ? "藏书" : _library.State.OwnerSealName);
            _specSeal.Update(sealLbl, book.IsFinished);
            _specTitle.Text = book.Title;
            _specAuthor.Text = (string.IsNullOrWhiteSpace(book.Author) ? "佚名" : book.Author) + "　著";

            if (!string.IsNullOrWhiteSpace(book.ObiQuote))
            {
                _specObiQuote.Text = "「" + book.ObiQuote.Trim() + "」";
                _specObiQuote.Visibility = Visibility.Visible;
            }
            else
            {
                _specObiQuote.Visibility = Visibility.Collapsed;
            }

            _specPagesVal.Text = string.Format("{0}", book.PageCount);
            _specThickVal.Text = string.Format("{0:F1} mm", book.ComputePhysicalThicknessMm());
            string progBase = book.ReadingProgress >= 0.995
                ? "已读完"
                : (book.ReadingProgress > 0.005 ? string.Format("{0:P0}", book.ReadingProgress) : "未阅");
            _specProgVal.Text = book.TotalReadSeconds >= 60
                ? string.Format("{0} · {1}", progBase, NotesExporter.FormatDuration(book.TotalReadSeconds))
                : progBase;

            _specDesc.Text = string.IsNullOrWhiteSpace(book.Description)
                ? "点击书封或按钮，即可翻页进入文库本阅读空间。"
                : book.Description;

            _specOpenBtn.Content = book.ReadingProgress > 0.005 ? "继续阅读" : "翻开阅读";
        }

        private static string SpaceOutLabel(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return string.Join(" ", Enumerable.Select(s, c => c.ToString()).ToArray());
        }

        private void OnStageInspectEntered()
        {
            if (_autoOpenAfterPullOut)
            {
                _autoOpenAfterPullOut = false;
                OnOpenInspectedBook();
                return;
            }
            UpdateInspectLayout();
            ShowInspectOverlay(true);
        }

        private void OnOpenInspectedBook()
        {
            if (_activeBook == null || _stage3D.Mode != StageMode.Inspecting) return;
            ShowInspectOverlay(false);

            try
            {
                ParsedEpub epub = BookResourceCache.GetOrParseEpub(_activeBook);
                Rect spreadRect;
                BitmapSource leftTex;
                BitmapSource rightTex;
                _readerView.PrepareBook(_activeBook, epub, _stageRoot, out spreadRect, out leftTex, out rightTex);

                ReaderTheme rTheme = (ReaderTheme)_library.State.ReaderThemeIndex;
                _activeTitlePageTex = BookTextureFactory.RenderTitlePageTexture(_activeBook, rTheme, 640, 910, _readerView.IsVerticalLayout, _library.State.OwnerSealName);

                _stage3D.StartOpenBook(spreadRect, _activeTitlePageTex, leftTex, rightTex);
            }
            catch (Exception ex)
            {
                Rect latestRect = _shelfView.GetBookScreenRect(_activeBook.Id, _stageRoot);
                _stage3D.StartReturnToShelf(latestRect);
                ShowInlineNotice("无法打开书籍", "解析书籍文件时遇到问题：" + ex.Message);
            }
        }

        private void OnReturnInspectedBook()
        {
            if (_stage3D.Mode != StageMode.Inspecting || _activeBook == null) return;
            ShowInspectOverlay(false);
            Rect latestRect = _shelfView.GetBookScreenRect(_activeBook.Id, _stageRoot);
            _stage3D.StartReturnToShelf(latestRect);
        }

        private void OnStageOpenReadyForReader()
        {
            _readerView.Opacity = 1.0;
            _readerView.Visibility = Visibility.Visible;
            _readerView.NotifyOpened();
            UpdateHeaderVisibilityForReader(true);
            if (_pendingQuoteAnchor.HasValue)
            {
                ReadingAnchor target = _pendingQuoteAnchor.Value;
                _pendingQuoteAnchor = null;
                _readerView.JumpToAnchor(target);
            }
            if (_openGalleryAfterOpen)
            {
                _openGalleryAfterOpen = false;
                _readerView.OpenIllustrationGallery();
            }
        }

        private void OnReaderCloseRequested()
        {
            if (_activeBook == null) return;
            // Allow closing even while a page flip is mid-animation!
            if (_stage3D.Mode == StageMode.SinglePageFlip)
            {
                _stage3D.InterruptSingleFlipIfActive();
            }
            if (_stage3D.Mode != StageMode.Hidden) return;

            _library.FlushPendingSave();

            BitmapSource leftTex;
            BitmapSource rightTex;
            _readerView.CaptureCurrentSpreadBitmaps(out leftTex, out rightTex);
            Rect spreadRect = _readerView.ComputeExactSpreadRect(_stageRoot);
            bool rightBound = _readerView.IsVerticalLayout;

            // Ensure close cover matches current layout direction even if toggled during reading
            ReaderTheme rTheme = (ReaderTheme)_library.State.ReaderThemeIndex;
            _activeFrontCoverTex = BookResourceCache.GetFrontCover(_activeBook, rightBound);
            _activeEndpaperTex = BookTextureFactory.RenderInnerEndpaperTexture(_activeBook, rTheme, 640, 910, rightBound);

            _readerView.NotifyClosed();
            _readerView.Visibility = Visibility.Collapsed;
            UpdateHeaderVisibilityForReader(false);

            RefreshBookCountAndShelf();
            _shelfView.UpdateLayout();
            Rect latestShelfRect = _shelfView.GetBookScreenRect(_activeBook.Id, _stageRoot);
            _shelfView.SetPulledOutBook(_activeBook.Id);

            // In single-page mode, expand virtual spread target neatly so closing feels balanced
            if (_readerView.IsSinglePageActive)
            {
                double dw = spreadRect.Width;
                spreadRect = new Rect(spreadRect.X - dw * 0.5, spreadRect.Y, dw * 2.0, spreadRect.Height);
            }

            _stage3D.StartCloseAndReturn(
                _activeBook,
                latestShelfRect,
                spreadRect,
                _activeSpine3DTex,
                _activeFrontCoverTex,
                _activeBackCoverTex,
                _activeEndpaperTex,
                leftTex,
                rightTex,
                rightBound);
        }

        private void OnStageReturnCompleted()
        {
            _shelfView.SetPulledOutBook(null);
            _activeBook = null;
        }

        private void OnReaderPageFlipRequested(PageFlipRequest req)
        {
            _pendingFlipTargetPage = req.TargetBasePage;
            _stage3D.StartSinglePageFlip(
                req.SpreadRect,
                req.LeftUnder,
                req.RightUnder,
                req.TurningRightFace,
                req.TurningLeftFace,
                req.RightToLeft,
                req.DurationSec > 0 ? req.DurationSec : 0.36);
        }

        private void OnStageSingleFlipCompleted()
        {
            _readerView.CompletePageFlip(_pendingFlipTargetPage);
        }

        private void OnReaderProgressChanged(BookItem book, int pageIndex, double ratio, ReadingAnchor anchor)
        {
            _library.UpdateProgress(book, pageIndex, ratio, anchor);
        }

        private void OnReaderSettingsChanged(ReaderTheme theme, double fontSize, int fontIndex, bool isVertical)
        {
            _library.State.ReaderThemeIndex = (int)theme;
            _library.State.ReaderFontSize = fontSize;
            _library.State.ReaderFontIndex = fontIndex;
            _library.State.VerticalLayout = isVertical;
            _library.SaveState();
            if (_readerView.Visibility == Visibility.Visible)
            {
                UpdateHeaderVisibilityForReader(true);
            }
        }

        private void OnReaderExtendedSettingsChanged(LibraryState snap)
        {
            if (snap == null) return;
            _library.State.ReaderThemeIndex = snap.ReaderThemeIndex;
            _library.State.ReaderFontSize = snap.ReaderFontSize;
            _library.State.ReaderFontIndex = snap.ReaderFontIndex;
            _library.State.ReaderLineHeightScale = snap.ReaderLineHeightScale;
            _library.State.ReaderMarginLevel = snap.ReaderMarginLevel;
            _library.State.ReaderBoldText = snap.ReaderBoldText;
            _library.State.ReaderCustomFontFamily = snap.ReaderCustomFontFamily ?? string.Empty;
            _library.State.ChineseScriptMode = snap.ChineseScriptMode;
            _library.State.DarkInvertFixedPages = snap.DarkInvertFixedPages;
            _library.State.DeskLightMode = snap.DeskLightMode;
            _library.State.AmbientSoundMode = snap.AmbientSoundMode;
            _library.State.TtsRate = snap.TtsRate;
            _library.State.VerticalLayout = snap.VerticalLayout;
            _library.SaveState();
            if (_readerView.Visibility == Visibility.Visible)
            {
                UpdateHeaderVisibilityForReader(true);
            }
        }

        #region Background Async Import & Relink

        private void OnImportRequested()
        {
            OpenFileDialog dlg = new OpenFileDialog
            {
                Title = "导入轻小说与电子书",
                Filter = BookImporter.OpenFileDialogFilter,
                Multiselect = true
            };
            if (dlg.ShowDialog(this) == true)
            {
                ImportEpubFilesAsync(dlg.FileNames, false);
            }
        }

        private void ImportEpubFilesAsync(string[] paths, bool openFirstAfter)
        {
            if (_isImporting || paths == null || paths.Length == 0) return;
            string[] supported = paths.Where(p => !string.IsNullOrEmpty(p) && File.Exists(p) && BookImporter.IsSupportedFile(p)).ToArray();
            if (supported.Length == 0) return;

            _isImporting = true;
            _importText.Text = "导入中…";
            _importBtn.IsEnabled = false;
            HashSet<string> knownHashes = _library.SnapshotKnownHashes();

            Task.Factory.StartNew(delegate
            {
                List<ImportPrep> preps = new List<ImportPrep>();
                List<string> errors = new List<string>();
                foreach (string path in supported)
                {
                    try
                    {
                        preps.Add(_library.PrepareImport(path, true, knownHashes));
                    }
                    catch (Exception ex)
                    {
                        errors.Add(Path.GetFileName(path) + "：" + ex.Message);
                    }
                }
                return new Tuple<List<ImportPrep>, List<string>>(preps, errors);
            }).ContinueWith(delegate(Task<Tuple<List<ImportPrep>, List<string>>> t)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _isImporting = false;
                    _importText.Text = "＋ 导入藏书";
                    _importBtn.IsEnabled = true;

                    if (t.IsFaulted || t.Result == null) return;
                    List<ImportPrep> preps = t.Result.Item1;
                    List<string> errors = t.Result.Item2;

                    int added = 0;
                    int duplicates = 0;
                    BookItem firstBook = null;
                    foreach (ImportPrep prep in preps)
                    {
                        bool wasDup = prep.Duplicate || _library.FindByHash(prep.Hash) != null;
                        BookItem b = _library.CommitImport(prep);
                        if (firstBook == null) firstBook = b;
                        if (wasDup) duplicates++;
                        else if (b != null) added++;
                    }

                    if (added > 0) RefreshBookCountAndShelf();

                    if (errors.Count > 0)
                    {
                        ShowInlineNotice("部分文件未能导入", string.Join("\n", errors.ToArray()));
                    }
                    else if (duplicates > 0 && added == 0 && !openFirstAfter)
                    {
                        ShowInlineNotice("藏书已在书架中", string.Format("跳过 {0} 本重复的书籍文件。", duplicates));
                    }

                    if (openFirstAfter && firstBook != null && !firstBook.IsMissing)
                    {
                        UpdateLayout();
                        OnDirectOpenRequested(firstBook);
                    }
                }));
            });
        }

        private void OnRelinkBookRequested(BookItem book)
        {
            if (book == null) return;
            OpenFileDialog dlg = new OpenFileDialog
            {
                Title = string.Format("为《{0}》重新指定书籍文件", book.Title),
                Filter = BookImporter.OpenFileDialogFilter
            };
            if (dlg.ShowDialog(this) == true)
            {
                try
                {
                    _library.RelinkBook(book, dlg.FileName);
                    _shelfView.InvalidateBookTexture(book.Id);
                    RefreshBookCountAndShelf();
                }
                catch (Exception ex)
                {
                    ShowInlineNotice("重新定位失败", ex.Message);
                }
            }
        }

        #endregion

        #region Edit Metadata & Spine Appearance Modal

        private void OpenEditBookModal(BookItem book)
        {
            if (book == null) return;
            _editingBook = book;
            _editTitleBox.Text = book.Title ?? string.Empty;
            _editAuthorBox.Text = book.Author ?? string.Empty;
            _editPublisherBox.Text = book.Publisher ?? string.Empty;
            _editSeriesBox.Text = book.SeriesName ?? string.Empty;
            _editSealBox.Text = string.IsNullOrWhiteSpace(_library.State.OwnerSealName) ? "藏书" : _library.State.OwnerSealName;
            _editObiBox.Text = book.ObiQuote ?? string.Empty;
            _editDescBox.Text = book.Description ?? string.Empty;
            _editHexBox.Text = book.SpineBgHex ?? "#304878";
            _editSelectedStyle = ((book.SpineStyle % 3) + 3) % 3;
            _editIsFinished = book.IsFinished;
            StyleEditModalTheme();
            _editBackdrop.Visibility = Visibility.Visible;
            _editTitleBox.Focus();
        }

        private void CloseEditBookModal()
        {
            _editBackdrop.Visibility = Visibility.Collapsed;
            _editingBook = null;
        }

        private void OnReplaceCoverClicked(object sender, RoutedEventArgs e)
        {
            if (_editingBook == null) return;
            OpenFileDialog dlg = new OpenFileDialog
            {
                Title = "选择新封面图片",
                Filter = "图片文件 (*.png;*.jpg;*.jpeg;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.webp;*.bmp|所有文件 (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) == true)
            {
                try
                {
                    _library.ReplaceCover(_editingBook, dlg.FileName);
                    _editHexBox.Text = _editingBook.SpineBgHex;
                    _shelfView.InvalidateBookTexture(_editingBook.Id);
                    RefreshBookCountAndShelf();
                }
                catch (Exception ex)
                {
                    ShowInlineNotice("无法更换封面", ex.Message);
                }
            }
        }

        private void SaveEditBookModal()
        {
            if (_editingBook == null) return;
            BookItem b = _editingBook;
            string t = (_editTitleBox.Text ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(t)) b.Title = t;
            b.Author = (_editAuthorBox.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(b.Author)) b.Author = "佚名";
            b.Publisher = (_editPublisherBox.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(b.Publisher)) b.Publisher = "轻文库";
            b.SeriesName = (_editSeriesBox.Text ?? string.Empty).Trim();
            b.ObiQuote = (_editObiBox.Text ?? string.Empty).Trim();
            b.IsFinished = _editIsFinished;
            string sealTxt = (_editSealBox.Text ?? string.Empty).Trim();
            _library.State.OwnerSealName = string.IsNullOrEmpty(sealTxt) ? "藏书" : (sealTxt.Length > 4 ? sealTxt.Substring(0, 4) : sealTxt);
            b.Description = (_editDescBox.Text ?? string.Empty).Trim();
            b.SpineStyle = _editSelectedStyle;

            Color parsedBg = ColorUtil.ParseHex(_editHexBox.Text.Trim(), ColorUtil.ParseHex(b.SpineBgHex, Color.FromRgb(48, 62, 82)));
            b.SpineBgHex = ColorUtil.ToHex(parsedBg);
            b.SpineTextHex = ColorUtil.RelativeLuminance(parsedBg) > 0.58 ? "#24262C" : "#FAF8F2";

            BookResourceCache.EvictCovers(b.Id);
            _shelfView.InvalidateBookTexture(b.Id);
            _library.SaveState();
            CloseEditBookModal();
            RefreshBookCountAndShelf();

            if (_activeBook != null && _activeBook.Id == b.Id && _stage3D.Mode == StageMode.Inspecting)
            {
                PopulateEditorialSpec(b);
            }
        }

        #endregion

        private void OnRemoveBookRequested(BookItem book)
        {
            if (book == null) return;
            ShowInlineConfirm(
                "移除藏书",
                string.Format("确定将《{0}》从书架中移除吗？", book.Title),
                "移除",
                delegate
                {
                    _library.RemoveBook(book);
                    RefreshBookCountAndShelf();
                });
        }

        private void ShowInlineConfirm(string title, string message, string confirmLabel, Action onConfirm)
        {
            _modalTitle.Text = title;
            _modalMessage.Text = message;
            _modalConfirmBtn.Content = confirmLabel;
            _modalCancelBtn.Visibility = Visibility.Visible;
            _pendingModalConfirm = onConfirm;
            _modalBackdrop.Visibility = Visibility.Visible;
        }

        private void ShowInlineNotice(string title, string message)
        {
            _modalTitle.Text = title;
            _modalMessage.Text = message;
            _modalConfirmBtn.Content = "知道了";
            _modalCancelBtn.Visibility = Visibility.Collapsed;
            _pendingModalConfirm = null;
            _modalBackdrop.Visibility = Visibility.Visible;
        }

        private void CloseInlineModal()
        {
            _modalBackdrop.Visibility = Visibility.Collapsed;
            _pendingModalConfirm = null;
        }

        private void OnWindowKeyDown(object sender, KeyEventArgs e)
        {
            if (_postcardOverlay.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.Escape) { _postcardOverlay.Hide(); e.Handled = true; }
                return;
            }
            if (_editBackdrop.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.Escape) { CloseEditBookModal(); e.Handled = true; }
                return;
            }
            if (_modalBackdrop.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.Escape) { CloseInlineModal(); e.Handled = true; }
                return;
            }
            if (e.Key == Key.F11)
            {
                ToggleFullscreen();
                e.Handled = true;
                return;
            }
            if (_stage3D.Mode == StageMode.Inspecting)
            {
                if (e.Key == Key.Escape) { OnReturnInspectedBook(); e.Handled = true; }
                else if (e.Key == Key.Enter || e.Key == Key.Space) { OnOpenInspectedBook(); e.Handled = true; }
                return;
            }
            if (_readerView.Visibility == Visibility.Visible)
            {
                _readerView.HandleKeyDown(e);
                return;
            }
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control && e.Key == Key.F)
            {
                OpenShelfSearch();
                e.Handled = true;
            }
        }

        private void OnWindowDragEnter(object sender, DragEventArgs e)
        {
            if (_readerView.Visibility == Visibility.Visible || _stage3D.Mode != StageMode.Hidden)
            {
                e.Effects = DragDropEffects.None;
                return;
            }
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && HasEpub(files))
                {
                    e.Effects = DragDropEffects.Copy;
                    _dropOverlay.Visibility = Visibility.Visible;
                    return;
                }
            }
            e.Effects = DragDropEffects.None;
        }

        private void OnWindowDragLeave(object sender, DragEventArgs e)
        {
            _dropOverlay.Visibility = Visibility.Collapsed;
        }

        private void OnWindowDrop(object sender, DragEventArgs e)
        {
            _dropOverlay.Visibility = Visibility.Collapsed;
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && HasEpub(files)) ImportEpubFilesAsync(files, false);
            }
        }

        private static bool HasEpub(string[] files)
        {
            foreach (string f in files)
            {
                if (!string.IsNullOrEmpty(f) && BookImporter.IsSupportedFile(f)) return true;
            }
            return false;
        }

        private void ShowInspectOverlay(bool show)
        {
            _inspectOverlay.BeginAnimation(UIElement.OpacityProperty, null);
            if (show)
            {
                _inspectOverlay.Opacity = 0.0;
                _inspectOverlay.Visibility = Visibility.Visible;
                DoubleAnimation fadeIn = new DoubleAnimation
                {
                    From = 0.0,
                    To = 1.0,
                    Duration = TimeSpan.FromMilliseconds(240),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop
                };
                fadeIn.Completed += delegate
                {
                    if (_stage3D.Mode == StageMode.Inspecting) _inspectOverlay.Opacity = 1.0;
                };
                _inspectOverlay.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            }
            else
            {
                _inspectOverlay.Opacity = 0.0;
                _inspectOverlay.Visibility = Visibility.Collapsed;
            }
        }

        public void RunAutomatedVisualCheck(string outDir, Action onFinished)
        {
            System.Windows.Threading.DispatcherTimer timer = new System.Windows.Threading.DispatcherTimer();
            int step = 0;
            timer.Interval = TimeSpan.FromMilliseconds(420);
            timer.Tick += delegate
            {
                int w = Math.Max(900, (int)Math.Round(_windowFrame.ActualWidth));
                int h = Math.Max(600, (int)Math.Round(_windowFrame.ActualHeight));

                if (step == 0)
                {
                    Program.SaveVisualPng(_windowFrame, w, h, Path.Combine(outDir, "01_gallery_daylight.png"));

                    // Capture Commonplace Wall + Excerpt Postcard Modal
                    SwitchTopView(true);
                    UpdateLayout();
                    Program.SaveVisualPng(_windowFrame, w, h, Path.Combine(outDir, "01b_commonplace_wall.png"));

                    BookItem sampleB = _library.State.Books.FirstOrDefault(b => b.Highlights != null && b.Highlights.Count > 0)
                        ?? _library.State.Books.FirstOrDefault();
                    HighlightEntry sampleH = (sampleB != null && sampleB.Highlights != null && sampleB.Highlights.Count > 0)
                        ? sampleB.Highlights[0]
                        : new HighlightEntry
                        {
                            ChapterTitle = "序章 · 初遇之风",
                            Quote = "每一本被认真翻阅过的书，都会在折痕与留白里记住读者当时的呼吸。",
                            Note = "把真正打动自己的句子留在案头，才算是把一本书读成了自己的一部分。"
                        };
                    OnPostcardRequested(sampleB, sampleH);
                    UpdateLayout();
                    Program.SaveVisualPng(_windowFrame, w, h, Path.Combine(outDir, "01c_excerpt_postcard.png"));
                    _postcardOverlay.Hide();
                    SwitchTopView(false);
                    UpdateLayout();

                    if (_library.State.Books.Count > 1)
                    {
                        BookItem b1 = _library.State.Books[1];
                        Rect r1 = _shelfView.GetBookScreenRect(b1.Id, _stageRoot);
                        BeginPullOutBook(b1, r1, _shelfView.GetCachedSpineTexture(b1, true), false);
                    }
                    timer.Interval = TimeSpan.FromMilliseconds(950);
                    step = 1;
                }
                else if (step == 1)
                {
                    Program.SaveVisualPng(_windowFrame, w, h, Path.Combine(outDir, "02_inspect_editorial.png"));
                    OnOpenInspectedBook();
                    timer.Interval = TimeSpan.FromMilliseconds(1400);
                    step = 2;
                }
                else if (step == 2)
                {
                    // Fold real 3D dog-ear corner bookmark + cast subtle morning window light
                    _readerView.EnsureBookmarkFoldedForCheck();
                    _readerView.SetDeskLightForCheck(1);
                    UpdateLayout();
                    Program.SaveVisualPng(_windowFrame, w, h, Path.Combine(outDir, "03_vertical_bunko_reader.png"));
                    _readerView.TurnNextSpread();
                    timer.Interval = TimeSpan.FromMilliseconds(190);
                    step = 3;
                }
                else if (step == 3)
                {
                    Program.SaveVisualPng(_windowFrame, w, h, Path.Combine(outDir, "04_telephoto_pageflip.png"));
                    timer.Interval = TimeSpan.FromMilliseconds(360);
                    step = 4;
                }
                else if (step == 4)
                {
                    _readerView.SetDeskLightForCheck(0);
                    _readerView.SetVerticalLayout(false);
                    _readerView.SetFontSize(22.0, false);
                    _readerView.ShowAaPopoverForCheck(true);
                    UpdateLayout();
                    Program.SaveVisualPng(_windowFrame, w, h, Path.Combine(outDir, "05_horizontal_largefont_aa.png"));
                    _readerView.ShowAaPopoverForCheck(false);

                    // Zero-Spoiler Term Recall Card
                    _readerView.ShowRecallForCheck("星屑");
                    UpdateLayout();
                    Program.SaveVisualPng(_windowFrame, w, h, Path.Combine(outDir, "05b_spoiler_safe_recall.png"));
                    _readerView.ShowRecallForCheck(null);

                    // Dismiss recall & showcase Optical Reading Loupe
                    _readerView.ShowAaPopoverForCheck(false);
                    _readerView.SetFontSize(17.5, false);
                    _readerView.SetLoupeForCheck(true);
                    UpdateLayout();
                    Program.SaveVisualPng(_windowFrame, w, h, Path.Combine(outDir, "05c_optical_loupe.png"));
                    _readerView.SetLoupeForCheck(false);

                    // Full-Book Color Insert Gallery
                    _readerView.ShowGalleryForCheck(true);
                    UpdateLayout();
                    Program.SaveVisualPng(_windowFrame, w, h, Path.Combine(outDir, "05d_color_insert_gallery.png"));
                    _readerView.ShowGalleryForCheck(false);

                    // Quiet Night + Desk Lamp + 145% Zoom
                    _readerView.SetThemeForCheck(ReaderTheme.QuietNight);
                    _readerView.SetDeskLightForCheck(3);
                    _readerView.SetZoomScale(1.45, true);
                    UpdateLayout();
                    Program.SaveVisualPng(_windowFrame, w, h, Path.Combine(outDir, "05e_night_zoom145.png"));

                    _readerView.ResetZoomAndPan(false);
                    _readerView.SetDeskLightForCheck(0);
                    _readerView.SetThemeForCheck(ReaderTheme.PaperWhite);
                    _readerView.SetVerticalLayout(true);
                    OnReaderCloseRequested();
                    timer.Interval = TimeSpan.FromMilliseconds(1200);
                    step = 5;
                }
                else if (step == 5)
                {
                    ToggleAtmosphere();
                    UpdateLayout();
                    Program.SaveVisualPng(_windowFrame, w, h, Path.Combine(outDir, "06_gallery_obsidian.png"));
                    if (_library.State.Books.Count > 3)
                    {
                        BookItem b2 = _library.State.Books[3];
                        Rect r2 = _shelfView.GetBookScreenRect(b2.Id, _stageRoot);
                        BeginPullOutBook(b2, r2, _shelfView.GetCachedSpineTexture(b2, true), false);
                    }
                    timer.Interval = TimeSpan.FromMilliseconds(950);
                    step = 6;
                }
                else if (step == 6)
                {
                    Program.SaveVisualPng(_windowFrame, w, h, Path.Combine(outDir, "07_second_book_obsidian_inspect.png"));
                    OnReturnInspectedBook();
                    ToggleAtmosphere();
                    timer.Interval = TimeSpan.FromMilliseconds(700);
                    step = 7;
                }
                else
                {
                    timer.Stop();
                    if (onFinished != null) onFinished();
                }
            };
            timer.Start();
        }

        #region UI Factory Helpers

        private static TextBlock MakeEditCaption(string label)
        {
            return new TextBlock
            {
                Text = label,
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11.2,
                Foreground = ColorUtil.FrozenBrush(Color.FromRgb(122, 116, 107)),
                Margin = new Thickness(0, 0, 0, 4)
            };
        }

        private static TextBox AddEditorField(StackPanel parent, string label, bool multiline)
        {
            parent.Children.Add(MakeEditCaption(label));
            TextBox tb = new TextBox
            {
                Height = multiline ? 68 : 30,
                Padding = new Thickness(8, 4, 8, 4),
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 12.5,
                BorderThickness = new Thickness(1),
                TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
                AcceptsReturn = multiline,
                VerticalContentAlignment = multiline ? VerticalAlignment.Top : VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 10)
            };
            parent.Children.Add(tb);
            return tb;
        }

        private static Button CreateSimpleSegment(string label)
        {
            Button btn = new Button
            {
                Content = label,
                Height = 26,
                Cursor = Cursors.Hand,
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11.8,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent
            };
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            btn.Template = new ControlTemplate(typeof(Button)) { VisualTree = bd };
            return btn;
        }

        private static StackPanel BuildFramelessMetric(string label, out TextBlock valText, out TextBlock lblText, int col)
        {
            StackPanel sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
            valText = new TextBlock
            {
                FontFamily = new FontFamily("Georgia, Noto Serif SC"),
                FontSize = 16.5,
                FontWeight = FontWeights.Normal
            };
            lblText = new TextBlock
            {
                Text = label,
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11,
                Margin = new Thickness(0, 3, 0, 0)
            };
            sp.Children.Add(valText);
            sp.Children.Add(lblText);
            Grid.SetColumn(sp, col);
            return sp;
        }

        private static ShapePath Make1PxIcon(string data, double w, double h)
        {
            return new ShapePath
            {
                Data = Geometry.Parse(data),
                Stroke = ColorUtil.FrozenBrush(Color.FromRgb(35, 33, 30)),
                StrokeThickness = 1.0,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Width = w,
                Height = h,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private static Button CreateHairlineGhostButton(object content, double height)
        {
            Button btn = new Button
            {
                Content = content,
                Height = height,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };

            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "GhostBd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            bd.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            bd.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);

            ControlTemplate tpl = new ControlTemplate(typeof(Button)) { VisualTree = bd };
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, ColorUtil.FrozenBrush(Color.FromArgb(14, 122, 116, 107)), "GhostBd"));
            tpl.Triggers.Add(hover);
            btn.Template = tpl;
            return btn;
        }

        private static Button CreateMinimalWindowBtn(ShapePath icon, bool isClose)
        {
            Button btn = new Button
            {
                Content = icon,
                Width = 42,
                Height = 36,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Opacity = 0.48,
                Cursor = Cursors.Hand
            };
            WindowChrome.SetIsHitTestVisibleInChrome(btn, true);

            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "WinBd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);

            ControlTemplate tpl = new ControlTemplate(typeof(Button)) { VisualTree = bd };
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(UIElement.OpacityProperty, 1.0));
            hover.Setters.Add(new Setter(Border.BackgroundProperty,
                ColorUtil.FrozenBrush(isClose ? Color.FromArgb(24, 158, 90, 60) : Color.FromArgb(16, 122, 116, 107)),
                "WinBd"));
            tpl.Triggers.Add(hover);
            btn.Template = tpl;
            return btn;
        }

        private static Button CreatePrimarySquareButton(string text)
        {
            Button btn = new Button
            {
                Content = text,
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                Height = 36,
                Padding = new Thickness(24, 0, 24, 0),
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(0)
            };

            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);

            ControlTemplate tpl = new ControlTemplate(typeof(Button)) { VisualTree = bd };
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.85));
            tpl.Triggers.Add(hover);
            btn.Template = tpl;
            return btn;
        }

        private static Button CreateTextLinkButton(string text)
        {
            Button btn = new Button
            {
                Content = text,
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 12.5,
                Height = 36,
                Padding = new Thickness(6, 0, 6, 0),
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0)
            };

            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "LinkBd";
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(0, 0, 0, 1));
            bd.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);

            ControlTemplate tpl = new ControlTemplate(typeof(Button)) { VisualTree = bd };
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, ColorUtil.FrozenBrush(Color.FromArgb(120, 122, 116, 107)), "LinkBd"));
            tpl.Triggers.Add(hover);
            btn.Template = tpl;
            return btn;
        }

        #endregion
    }
}
