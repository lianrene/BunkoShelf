using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

namespace BunkoShelf
{
    internal class PageSurfaceElement : FrameworkElement
    {
        private PaginatedBook _book;
        private int _pageIndex;
        private ReaderTheme _theme;
        private bool _isLeft;
        private bool _drawGutter;

        public PaginatedBook Book { get { return _book; } }
        public int PageIndex { get { return _pageIndex; } }

        public void Update(PaginatedBook book, int pageIndex, ReaderTheme theme, bool isLeft, bool drawGutter)
        {
            _book = book;
            _pageIndex = pageIndex;
            _theme = theme;
            _isLeft = isLeft;
            _drawGutter = drawGutter;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (_book == null) return;
            _book.DrawPage(dc, _pageIndex, _theme, _isLeft, _drawGutter);
        }
    }

    internal class StackedPageEdgeCanvas : FrameworkElement
    {
        private ReaderTheme _theme;
        private int _leftLayers;
        private int _rightLayers;

        public StackedPageEdgeCanvas()
        {
            IsHitTestVisible = false;
            _leftLayers = 2;
            _rightLayers = 4;
        }

        public void Update(ReaderTheme theme, double progressRatio, bool isVerticalRtl)
        {
            _theme = theme;
            double r = Math.Max(0.0, Math.Min(1.0, progressRatio));
            double leftWeight = isVerticalRtl ? (1.0 - r) : r;
            _leftLayers = Math.Max(1, Math.Min(4, 1 + (int)Math.Round(leftWeight * 3.0)));
            _rightLayers = Math.Max(1, Math.Min(4, 1 + (int)Math.Round((1.0 - leftWeight) * 3.0)));
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth;
            double h = ActualHeight;
            if (w < 40 || h < 40) return;

            bool night = _theme == ReaderTheme.QuietNight;
            Color basePaper = BookTextureFactory.GetPaperColor(_theme);
            Color sheetTint = night ? ColorUtil.Darken(basePaper, 0.14) : ColorUtil.Darken(basePaper, 0.035);
            Color lineCol = night ? Color.FromArgb(62, 0, 0, 0) : Color.FromArgb(42, 118, 108, 94);

            Brush sheetBrush = ColorUtil.FrozenBrush(sheetTint);
            Pen hairPen = new Pen(ColorUtil.FrozenBrush(lineCol), 0.75);
            hairPen.Freeze();

            const double step = 2.0;

            for (int i = _leftLayers; i >= 1; i--)
            {
                double x = -i * step;
                double yOff = i * 0.75;
                Rect r = new Rect(x, yOff, step + 1.0, h - yOff * 0.5);
                dc.DrawRectangle(sheetBrush, null, r);
                dc.DrawLine(hairPen, new Point(x, yOff), new Point(x, h + yOff * 0.5));
                dc.DrawLine(hairPen, new Point(x, h + yOff * 0.5), new Point(0, h + yOff * 0.5));
            }

            for (int i = _rightLayers; i >= 1; i--)
            {
                double x = w + (i - 1) * step;
                double yOff = i * 0.75;
                Rect r = new Rect(x - 1.0, yOff, step + 1.0, h - yOff * 0.5);
                dc.DrawRectangle(sheetBrush, null, r);
                dc.DrawLine(hairPen, new Point(x + step, yOff), new Point(x + step, h + yOff * 0.5));
                dc.DrawLine(hairPen, new Point(w, h + yOff * 0.5), new Point(x + step, h + yOff * 0.5));
            }

            for (int i = 3; i >= 1; i--)
            {
                double y = h + (i - 1) * 1.4;
                double inset = i * 1.0;
                dc.DrawRectangle(sheetBrush, null, new Rect(inset, y, w - inset * 2.0, 1.5));
                dc.DrawLine(hairPen, new Point(inset, y + 1.4), new Point(w - inset, y + 1.4));
            }
        }
    }

    internal class MinimalProgressBar : FrameworkElement
    {
        private double _value;
        private List<double> _chapterTicks;
        private Color _trackColor;
        private Color _fillColor;
        private Color _thumbColor;
        private bool _isHovered;
        private bool _isDragging;
        private bool _rightToLeft;

        public event Action<double> SeekRequested;

        public MinimalProgressBar()
        {
            Height = 20;
            Cursor = Cursors.Hand;
            _chapterTicks = new List<double>();
            _trackColor = Color.FromArgb(40, 122, 116, 107);
            _fillColor = Color.FromRgb(158, 90, 60);
            _thumbColor = Color.FromRgb(158, 90, 60);

            MouseEnter += delegate { _isHovered = true; InvalidateVisual(); };
            MouseLeave += delegate { _isHovered = false; InvalidateVisual(); };
            MouseLeftButtonDown += OnMouseDown;
            MouseMove += OnMouseMove;
            MouseLeftButtonUp += OnMouseUp;
        }

        public void UpdateStyle(Color track, Color fill, Color thumb, bool rightToLeft)
        {
            _trackColor = track;
            _fillColor = fill;
            _thumbColor = thumb;
            _rightToLeft = rightToLeft;
            InvalidateVisual();
        }

        public void UpdateProgress(double ratio, List<double> chapterTicks)
        {
            _value = Math.Max(0.0, Math.Min(1.0, ratio));
            _chapterTicks = chapterTicks ?? new List<double>();
            InvalidateVisual();
        }

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            _isDragging = true;
            CaptureMouse();
            EmitFromPoint(e.GetPosition(this).X);
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (_isDragging) EmitFromPoint(e.GetPosition(this).X);
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_isDragging)
            {
                _isDragging = false;
                ReleaseMouseCapture();
                EmitFromPoint(e.GetPosition(this).X);
            }
        }

        private void EmitFromPoint(double x)
        {
            double pad = 6.0;
            double usable = Math.Max(1.0, ActualWidth - pad * 2.0);
            double norm = Math.Max(0.0, Math.Min(1.0, (x - pad) / usable));
            double ratio = _rightToLeft ? (1.0 - norm) : norm;
            _value = ratio;
            InvalidateVisual();
            if (SeekRequested != null) SeekRequested(ratio);
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth;
            double h = ActualHeight;
            if (w < 20) return;

            double pad = 6.0;
            double trackW = w - pad * 2.0;
            double cy = h * 0.5;
            double trackH = _isHovered || _isDragging ? 2.8 : 1.8;
            double r = trackH * 0.5;

            dc.DrawRoundedRectangle(ColorUtil.FrozenBrush(_trackColor), null,
                new Rect(pad, cy - r, trackW, trackH), r, r);

            Brush tickBrush = ColorUtil.FrozenBrush(Color.FromArgb(72, _fillColor.R, _fillColor.G, _fillColor.B));
            foreach (double tick in _chapterTicks)
            {
                if (tick <= 0.01 || tick >= 0.99) continue;
                double pos = _rightToLeft ? (1.0 - tick) : tick;
                double tx = pad + pos * trackW;
                dc.DrawRectangle(tickBrush, null, new Rect(tx - 0.4, cy - 2.6, 0.8, 5.2));
            }

            double fillW = Math.Max(0.0, trackW * _value);
            double thumbX;
            if (_rightToLeft)
            {
                double startX = pad + trackW - fillW;
                if (fillW > 0.5)
                {
                    dc.DrawRoundedRectangle(ColorUtil.FrozenBrush(_fillColor), null,
                        new Rect(startX, cy - r, fillW, trackH), r, r);
                }
                thumbX = startX;
            }
            else
            {
                if (fillW > 0.5)
                {
                    dc.DrawRoundedRectangle(ColorUtil.FrozenBrush(_fillColor), null,
                        new Rect(pad, cy - r, fillW, trackH), r, r);
                }
                thumbX = pad + fillW;
            }

            double thumbR = _isDragging ? 5.0 : (_isHovered ? 4.2 : 3.0);
            dc.DrawEllipse(ColorUtil.FrozenBrush(_thumbColor), null, new Point(thumbX, cy), thumbR, thumbR);
        }
    }

    public class PageFlipRequest
    {
        public Rect SpreadRect;
        public BitmapSource LeftUnder;
        public BitmapSource RightUnder;
        public BitmapSource TurningRightFace;
        public BitmapSource TurningLeftFace;
        public bool RightToLeft;
        public int TargetBasePage;
        public double DurationSec;
    }

    public class ReaderView : Grid
    {
        private readonly Border _grainOverlay;
        private readonly Grid _topBar;
        private readonly Button _backBtn;
        private readonly System.Windows.Shapes.Path _backChevron;
        private readonly TextBlock _backLabel;
        private readonly TextBlock _headerTitle;
        private readonly Border _toolCluster;
        private readonly Button _bookmarkBtn;
        private readonly System.Windows.Shapes.Path _bookmarkIcon;
        private readonly Button _searchBtn;
        private readonly System.Windows.Shapes.Path _searchIcon;
        private readonly Button _tocBtn;
        private readonly System.Windows.Shapes.Path _tocIcon;
        private readonly Button _aaBtn;
        private readonly TextBlock _aaLabel;

        private readonly Grid _bookAreaGrid;
        private readonly Grid _bookStackContainer;
        private readonly StackedPageEdgeCanvas _stackedEdges;
        private readonly Border _bookSheetShadow;
        private readonly Border _bookSheetClip;
        private readonly Grid _spreadGrid;
        private readonly ColumnDefinition _leftCol;
        private readonly ColumnDefinition _rightCol;
        private readonly PageSurfaceElement _leftSurface;
        private readonly PageSurfaceElement _rightSurface;
        private readonly Border _centerCrease;

        private readonly Grid _bottomBar;
        private readonly MinimalProgressBar _progressBar;
        private readonly TextBlock _progressLabel;

        // Opaque 10px Aa Popover
        private readonly Border _popoverBackdrop;
        private readonly Border _aaPopover;
        private readonly Border _dirTrack;
        private readonly Button _layoutVerticalBtn;
        private readonly Button _layoutHorizontalBtn;
        private readonly Border _pageModeTrack;
        private readonly Button _dualPageBtn;
        private readonly Button _singlePageBtn;
        private readonly Button _swatchWhiteBtn;
        private readonly Button _swatchWarmBtn;
        private readonly Button _swatchNightBtn;
        private readonly Border _fontTrack;
        private readonly Button _fontSerifBtn;
        private readonly Button _fontSansBtn;
        private readonly Button _fontKaiBtn;
        private readonly Border _sizeTrack;
        private readonly Button _fontDecBtn;
        private readonly TextBlock _fontSizeLabel;
        private readonly Button _fontIncBtn;

        // Opaque TOC + Bookmarks Drawer
        private readonly Border _tocBackdrop;
        private readonly Border _tocDrawer;
        private readonly Border _drawerTabTrack;
        private readonly Button _tabTocBtn;
        private readonly Button _tabBookmarksBtn;
        private readonly ScrollViewer _tocScroll;
        private readonly StackPanel _tocItemsHost;
        private bool _showingBookmarksTab;

        // In-Book Full-Text Search Panel (Ctrl+F)
        private readonly Border _searchBackdrop;
        private readonly Border _searchPopover;
        private readonly TextBox _searchBox;
        private readonly TextBlock _searchCountLabel;
        private readonly StackPanel _searchResultsHost;

        // Illustration Click-to-Zoom Lightbox (彩插灯箱)
        private readonly Grid _lightboxOverlay;
        private readonly Image _lightboxImage;
        private readonly ScaleTransform _lightboxScale;
        private readonly TranslateTransform _lightboxTranslate;
        private readonly TextBlock _lightboxHint;
        private string _lightboxImageKey;
        private bool _lightboxPanning;
        private Point _lightboxPanStart;
        private Point _lightboxPanOrigin;

        private readonly DispatcherTimer _idleTimer;
        private readonly DispatcherTimer _resizeDebounceTimer;
        private bool _chromeDimmed;

        private BookItem _bookItem;
        private ParsedEpub _parsedEpub;
        private PaginatedBook _paginated;
        private ReaderTheme _theme;
        private int _fontIndex;
        private double _fontSize;
        private bool _isVertical;
        private bool _preferSinglePage;
        private bool _effectiveSinglePage;
        private int _spreadBaseIndex;
        private bool _isFlipping;
        private long _lastFlipTicks;
        private double _lastSpreadW;
        private double _lastSpreadH;
        private double _pendingResizeW;
        private double _pendingResizeH;

        public event Action CloseRequested;
        public event Action<PageFlipRequest> PageFlipRequested;
        public event Action InterruptFlipRequested;
        public event Action<BookItem, int, double, ReadingAnchor> ProgressChanged;
        public event Action<BookItem> BookmarksChanged;
        public event Action<ReaderTheme, double, int, bool> SettingsChanged;
        public event Action FullscreenToggleRequested;

        public bool IsVerticalLayout { get { return _isVertical; } }
        public bool IsSinglePageActive { get { return _effectiveSinglePage; } }
        public bool IsOverlayOpen
        {
            get
            {
                return _lightboxOverlay.Visibility == Visibility.Visible
                    || _searchPopover.Visibility == Visibility.Visible
                    || _tocDrawer.Visibility == Visibility.Visible
                    || _aaPopover.Visibility == Visibility.Visible;
            }
        }

        public ReaderView()
        {
            _theme = ReaderTheme.PaperWhite;
            _fontIndex = 0;
            _fontSize = 17.5;
            _isVertical = true;
            Visibility = Visibility.Collapsed;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            RowDefinitions.Add(new RowDefinition { Height = new GridLength(48) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) });

            _grainOverlay = new Border { IsHitTestVisible = false };
            Grid.SetRowSpan(_grainOverlay, 3);
            Children.Add(_grainOverlay);

            // 1. Unified 48px Single Top Bar (merged directly into WindowChrome caption strip — ZERO double header!)
            _topBar = new Grid { Margin = new Thickness(22, 0, 144, 0) };
            _topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel backStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _backChevron = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 6,1 L 1,6 L 6,11"),
                StrokeThickness = 1.35,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 8,
                Height = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            _backLabel = new TextBlock
            {
                Text = "书架",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            backStack.Children.Add(_backChevron);
            backStack.Children.Add(_backLabel);

            _backBtn = CreateGhostSquareButton(backStack);
            _backBtn.Height = 30;
            _backBtn.Padding = new Thickness(10, 0, 12, 0);
            _backBtn.VerticalAlignment = VerticalAlignment.Center;
            WindowChrome.SetIsHitTestVisibleInChrome(_backBtn, true);
            _backBtn.Click += delegate
            {
                ClosePopovers();
                if (CloseRequested != null) CloseRequested();
            };
            Grid.SetColumn(_backBtn, 0);
            _topBar.Children.Add(_backBtn);

            _headerTitle = new TextBlock
            {
                FontFamily = new FontFamily("Noto Serif SC, Georgia"),
                FontSize = 12.2,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Opacity = 0.62,
                Margin = new Thickness(16, 0, 16, 0)
            };
            Grid.SetColumn(_headerTitle, 1);
            _topBar.Children.Add(_headerTitle);

            // Refined 6px hairline tool cluster: Bookmark | Search | TOC | Aa
            _toolCluster = new Border
            {
                Height = 30,
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(3, 0, 3, 0)
            };
            WindowChrome.SetIsHitTestVisibleInChrome(_toolCluster, true);
            StackPanel clusterRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            _bookmarkIcon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 2,1 H 10 V 12 L 6,9 L 2,12 Z"),
                StrokeThickness = 1.2,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 12,
                Height = 13,
                VerticalAlignment = VerticalAlignment.Center
            };
            _bookmarkBtn = CreateGhostSquareButton(_bookmarkIcon);
            _bookmarkBtn.ToolTip = "添加 / 移除书签 (Ctrl+D)";
            _bookmarkBtn.Height = 24;
            _bookmarkBtn.Padding = new Thickness(7, 0, 7, 0);
            WindowChrome.SetIsHitTestVisibleInChrome(_bookmarkBtn, true);
            _bookmarkBtn.Click += delegate { ToggleCurrentBookmark(); };

            _searchIcon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 5.5,1 A 4.5,4.5 0 1 1 5.49,1 Z M 9,9 L 12.5,12.5"),
                StrokeThickness = 1.2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Width = 13,
                Height = 13,
                VerticalAlignment = VerticalAlignment.Center
            };
            _searchBtn = CreateGhostSquareButton(_searchIcon);
            _searchBtn.ToolTip = "全书搜索 (Ctrl+F)";
            _searchBtn.Height = 24;
            _searchBtn.Padding = new Thickness(7, 0, 7, 0);
            WindowChrome.SetIsHitTestVisibleInChrome(_searchBtn, true);
            _searchBtn.Click += delegate
            {
                ToggleAaPopover(false);
                ToggleToc(false);
                ToggleSearchPopover(_searchPopover.Visibility != Visibility.Visible);
            };

            _tocIcon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 1,2 H 13 M 1,6 H 13 M 1,10 H 9"),
                StrokeThickness = 1.25,
                StrokeStartLineCap = PenLineCap.Round,
                Width = 14,
                Height = 12,
                VerticalAlignment = VerticalAlignment.Center
            };
            _tocBtn = CreateGhostSquareButton(_tocIcon);
            _tocBtn.ToolTip = "目录与书签";
            _tocBtn.Height = 24;
            _tocBtn.Padding = new Thickness(8, 0, 8, 0);
            WindowChrome.SetIsHitTestVisibleInChrome(_tocBtn, true);
            _tocBtn.Click += delegate
            {
                ToggleAaPopover(false);
                ToggleSearchPopover(false);
                ToggleToc(_tocDrawer.Visibility != Visibility.Visible);
            };

            _aaLabel = new TextBlock
            {
                Text = "Aa",
                FontFamily = new FontFamily("Georgia, Noto Serif SC"),
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center
            };
            _aaBtn = CreateGhostSquareButton(_aaLabel);
            _aaBtn.ToolTip = "排版与纸色";
            _aaBtn.Height = 24;
            _aaBtn.Padding = new Thickness(9, 0, 9, 0);
            WindowChrome.SetIsHitTestVisibleInChrome(_aaBtn, true);
            _aaBtn.Click += delegate
            {
                ToggleToc(false);
                ToggleSearchPopover(false);
                ToggleAaPopover(_aaPopover.Visibility != Visibility.Visible);
            };

            clusterRow.Children.Add(_bookmarkBtn);
            clusterRow.Children.Add(MakeClusterDivider());
            clusterRow.Children.Add(_searchBtn);
            clusterRow.Children.Add(MakeClusterDivider());
            clusterRow.Children.Add(_tocBtn);
            clusterRow.Children.Add(MakeClusterDivider());
            clusterRow.Children.Add(_aaBtn);
            _toolCluster.Child = clusterRow;
            Grid.SetColumn(_toolCluster, 2);
            _topBar.Children.Add(_toolCluster);

            Grid.SetRow(_topBar, 0);
            Children.Add(_topBar);

            // 2. Stacked Page-Block Open Book Spread
            _bookAreaGrid = new Grid { Margin = new Thickness(28, 6, 28, 6) };

            _bookStackContainer = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            _stackedEdges = new StackedPageEdgeCanvas();
            _bookStackContainer.Children.Add(_stackedEdges);

            _bookSheetShadow = new Border
            {
                CornerRadius = new CornerRadius(2),
                BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(26, 22, 18),
                    BlurRadius = 36,
                    ShadowDepth = 10,
                    Direction = 270,
                    Opacity = 0.14
                }
            };

            _bookSheetClip = new Border
            {
                CornerRadius = new CornerRadius(2),
                ClipToBounds = true
            };

            _spreadGrid = new Grid { ClipToBounds = true };
            _leftCol = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
            _rightCol = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
            _spreadGrid.ColumnDefinitions.Add(_leftCol);
            _spreadGrid.ColumnDefinitions.Add(_rightCol);

            _leftSurface = new PageSurfaceElement { Cursor = Cursors.Hand };
            _leftSurface.MouseMove += OnSurfaceMouseMove;
            _leftSurface.MouseLeftButtonUp += OnLeftSurfaceClick;
            Grid.SetColumn(_leftSurface, 0);
            _spreadGrid.Children.Add(_leftSurface);

            _rightSurface = new PageSurfaceElement { Cursor = Cursors.Hand };
            _rightSurface.MouseMove += OnSurfaceMouseMove;
            _rightSurface.MouseLeftButtonUp += OnRightSurfaceClick;
            Grid.SetColumn(_rightSurface, 1);
            _spreadGrid.Children.Add(_rightSurface);

            _centerCrease = new Border
            {
                Width = 1,
                HorizontalAlignment = HorizontalAlignment.Right,
                IsHitTestVisible = false
            };
            Grid.SetColumn(_centerCrease, 0);
            _spreadGrid.Children.Add(_centerCrease);

            _bookSheetClip.Child = _spreadGrid;
            _bookSheetShadow.Child = _bookSheetClip;
            _bookStackContainer.Children.Add(_bookSheetShadow);

            _bookAreaGrid.Children.Add(_bookStackContainer);
            Grid.SetRow(_bookAreaGrid, 1);
            Children.Add(_bookAreaGrid);

            // 3. Auto-Hiding Hairline Bottom Scrubber
            _bottomBar = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 4)
            };
            _bottomBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _bottomBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _progressBar = new MinimalProgressBar
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 16, 0)
            };
            _progressBar.SeekRequested += OnProgressBarSeek;
            Grid.SetColumn(_progressBar, 0);
            _bottomBar.Children.Add(_progressBar);

            _progressLabel = new TextBlock
            {
                FontFamily = new FontFamily("Georgia, Segoe UI Variable Text"),
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.72
            };
            Grid.SetColumn(_progressLabel, 1);
            _bottomBar.Children.Add(_progressLabel);

            Grid.SetRow(_bottomBar, 2);
            Children.Add(_bottomBar);

            // 4. Opaque 10px Aa Popover (Zero text bleed-through!)
            _popoverBackdrop = new Border { Background = Brushes.Transparent, Visibility = Visibility.Collapsed };
            _popoverBackdrop.MouseLeftButtonDown += delegate { ToggleAaPopover(false); };
            Grid.SetRowSpan(_popoverBackdrop, 3);
            Children.Add(_popoverBackdrop);

            _aaPopover = new Border
            {
                Width = 276,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 46, 144, 0),
                Padding = new Thickness(18, 16, 18, 18),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Visibility = Visibility.Collapsed,
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(20, 16, 12),
                    BlurRadius = 28,
                    ShadowDepth = 8,
                    Direction = 270,
                    Opacity = 0.16
                }
            };
            StackPanel popStack = new StackPanel();

            popStack.Children.Add(MakeSectionCaption("版式方向"));
            _dirTrack = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(3), Margin = new Thickness(0, 7, 0, 13) };
            Grid dirGrid = new Grid();
            dirGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            dirGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _layoutVerticalBtn = CreateTrackSegment("日系竖排", "Noto Serif SC");
            _layoutVerticalBtn.Click += delegate { SetVerticalLayout(true); };
            Grid.SetColumn(_layoutVerticalBtn, 0);
            dirGrid.Children.Add(_layoutVerticalBtn);
            _layoutHorizontalBtn = CreateTrackSegment("现代横排", "Segoe UI Variable Text, Noto Sans SC");
            _layoutHorizontalBtn.Click += delegate { SetVerticalLayout(false); };
            Grid.SetColumn(_layoutHorizontalBtn, 1);
            dirGrid.Children.Add(_layoutHorizontalBtn);
            _dirTrack.Child = dirGrid;
            popStack.Children.Add(_dirTrack);

            popStack.Children.Add(MakeSectionCaption("页面排布"));
            _pageModeTrack = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(3), Margin = new Thickness(0, 7, 0, 13) };
            Grid pmGrid = new Grid();
            pmGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pmGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _dualPageBtn = CreateTrackSegment("双页对开", "Segoe UI Variable Text, Noto Sans SC");
            _dualPageBtn.Click += delegate { SetSinglePageMode(false); };
            Grid.SetColumn(_dualPageBtn, 0);
            pmGrid.Children.Add(_dualPageBtn);
            _singlePageBtn = CreateTrackSegment("单页专注", "Segoe UI Variable Text, Noto Sans SC");
            _singlePageBtn.Click += delegate { SetSinglePageMode(true); };
            Grid.SetColumn(_singlePageBtn, 1);
            pmGrid.Children.Add(_singlePageBtn);
            _pageModeTrack.Child = pmGrid;
            popStack.Children.Add(_pageModeTrack);

            popStack.Children.Add(MakeSectionCaption("阅读纸色"));
            StackPanel swatchRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 8, 0, 14)
            };
            _swatchWhiteBtn = CreateConcentricSwatch(Color.FromRgb(251, 249, 244), "宣白");
            _swatchWhiteBtn.Click += delegate { SetReaderTheme(ReaderTheme.PaperWhite, true); };
            _swatchWarmBtn = CreateConcentricSwatch(Color.FromRgb(242, 234, 223), "暖米");
            _swatchWarmBtn.Margin = new Thickness(14, 0, 14, 0);
            _swatchWarmBtn.Click += delegate { SetReaderTheme(ReaderTheme.WarmBunko, true); };
            _swatchNightBtn = CreateConcentricSwatch(Color.FromRgb(29, 31, 36), "墨夜");
            _swatchNightBtn.Click += delegate { SetReaderTheme(ReaderTheme.QuietNight, true); };
            swatchRow.Children.Add(_swatchWhiteBtn);
            swatchRow.Children.Add(_swatchWarmBtn);
            swatchRow.Children.Add(_swatchNightBtn);
            popStack.Children.Add(swatchRow);

            popStack.Children.Add(MakeSectionCaption("正文字体"));
            _fontTrack = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(3), Margin = new Thickness(0, 7, 0, 13) };
            Grid fontGrid = new Grid();
            fontGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            fontGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            fontGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _fontSerifBtn = CreateTrackSegment("宋体", "Noto Serif SC");
            _fontSerifBtn.Click += delegate { SetFontFamilyIndex(0); };
            Grid.SetColumn(_fontSerifBtn, 0);
            fontGrid.Children.Add(_fontSerifBtn);
            _fontSansBtn = CreateTrackSegment("黑体", "Noto Sans SC");
            _fontSansBtn.Click += delegate { SetFontFamilyIndex(1); };
            Grid.SetColumn(_fontSansBtn, 1);
            fontGrid.Children.Add(_fontSansBtn);
            _fontKaiBtn = CreateTrackSegment("楷体", "STKaiti, KaiTi");
            _fontKaiBtn.Click += delegate { SetFontFamilyIndex(2); };
            Grid.SetColumn(_fontKaiBtn, 2);
            fontGrid.Children.Add(_fontKaiBtn);
            _fontTrack.Child = fontGrid;
            popStack.Children.Add(_fontTrack);

            popStack.Children.Add(MakeSectionCaption("字号"));
            _sizeTrack = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(3), Margin = new Thickness(0, 7, 0, 0) };
            Grid sizeGrid = new Grid();
            sizeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sizeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
            sizeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _fontDecBtn = CreateTrackSegment("A−", "Georgia");
            _fontDecBtn.Click += delegate { AdjustFontSize(-1.0); };
            Grid.SetColumn(_fontDecBtn, 0);
            sizeGrid.Children.Add(_fontDecBtn);
            _fontSizeLabel = new TextBlock
            {
                Text = "17.5",
                FontFamily = new FontFamily("Georgia, Segoe UI Variable Text"),
                FontSize = 12.2,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_fontSizeLabel, 1);
            sizeGrid.Children.Add(_fontSizeLabel);
            _fontIncBtn = CreateTrackSegment("A+", "Georgia");
            _fontIncBtn.Click += delegate { AdjustFontSize(1.0); };
            Grid.SetColumn(_fontIncBtn, 2);
            sizeGrid.Children.Add(_fontIncBtn);
            _sizeTrack.Child = sizeGrid;
            popStack.Children.Add(_sizeTrack);

            _aaPopover.Child = popStack;
            Grid.SetRowSpan(_aaPopover, 3);
            Children.Add(_aaPopover);

            // 5. Opaque TOC & Bookmarks Drawer
            _tocBackdrop = new Border { Background = ColorUtil.FrozenBrush(Color.FromArgb(65, 16, 15, 14)), Visibility = Visibility.Collapsed };
            _tocBackdrop.MouseLeftButtonDown += delegate { ToggleToc(false); };
            Grid.SetRowSpan(_tocBackdrop, 3);
            Children.Add(_tocBackdrop);

            _tocDrawer = new Border
            {
                Width = 310,
                HorizontalAlignment = HorizontalAlignment.Left,
                Visibility = Visibility.Collapsed,
                CornerRadius = new CornerRadius(0, 10, 10, 0),
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(20, 20, 16, 20),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 28, ShadowDepth = 6, Opacity = 0.16 }
            };
            DockPanel tocDock = new DockPanel();
            _drawerTabTrack = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(3), Margin = new Thickness(0, 0, 0, 14) };
            Grid tabGrid = new Grid();
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _tabTocBtn = CreateTrackSegment("目录", "Noto Serif SC");
            _tabTocBtn.Click += delegate { _showingBookmarksTab = false; RefreshDrawerContent(); ApplyThemeColors(); };
            Grid.SetColumn(_tabTocBtn, 0);
            tabGrid.Children.Add(_tabTocBtn);
            _tabBookmarksBtn = CreateTrackSegment("书签", "Noto Serif SC");
            _tabBookmarksBtn.Click += delegate { _showingBookmarksTab = true; RefreshDrawerContent(); ApplyThemeColors(); };
            Grid.SetColumn(_tabBookmarksBtn, 1);
            tabGrid.Children.Add(_tabBookmarksBtn);
            _drawerTabTrack.Child = tabGrid;
            DockPanel.SetDock(_drawerTabTrack, Dock.Top);
            tocDock.Children.Add(_drawerTabTrack);

            _tocScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            _tocItemsHost = new StackPanel();
            _tocScroll.Content = _tocItemsHost;
            tocDock.Children.Add(_tocScroll);
            _tocDrawer.Child = tocDock;
            Grid.SetRowSpan(_tocDrawer, 3);
            Children.Add(_tocDrawer);

            // 6. Full-Text Search Popover (Ctrl+F)
            _searchBackdrop = new Border { Background = Brushes.Transparent, Visibility = Visibility.Collapsed };
            _searchBackdrop.MouseLeftButtonDown += delegate { ToggleSearchPopover(false); };
            Grid.SetRowSpan(_searchBackdrop, 3);
            Children.Add(_searchBackdrop);

            _searchPopover = new Border
            {
                Width = 340,
                MaxHeight = 460,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 46, 144, 0),
                Padding = new Thickness(14),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Visibility = Visibility.Collapsed,
                Effect = new DropShadowEffect { Color = Color.FromRgb(20, 16, 12), BlurRadius = 28, ShadowDepth = 8, Direction = 270, Opacity = 0.16 }
            };
            DockPanel searchDock = new DockPanel();
            StackPanel searchTop = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            _searchBox = new TextBox
            {
                Height = 32,
                Padding = new Thickness(9, 5, 9, 5),
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 12.8,
                BorderThickness = new Thickness(1),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            _searchBox.KeyDown += delegate(object s, KeyEventArgs ke)
            {
                if (ke.Key == Key.Enter)
                {
                    RunBookSearch(_searchBox.Text);
                    ke.Handled = true;
                }
                else if (ke.Key == Key.Escape)
                {
                    ToggleSearchPopover(false);
                    ke.Handled = true;
                }
            };
            _searchCountLabel = new TextBlock
            {
                Text = "输入关键词后按回车搜索全书",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11,
                Margin = new Thickness(2, 6, 2, 0)
            };
            searchTop.Children.Add(_searchBox);
            searchTop.Children.Add(_searchCountLabel);
            DockPanel.SetDock(searchTop, Dock.Top);
            searchDock.Children.Add(searchTop);

            ScrollViewer searchScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, MaxHeight = 350 };
            _searchResultsHost = new StackPanel();
            searchScroll.Content = _searchResultsHost;
            searchDock.Children.Add(searchScroll);
            _searchPopover.Child = searchDock;
            Grid.SetRowSpan(_searchPopover, 3);
            Children.Add(_searchPopover);

            // 7. Illustration Click-to-Zoom Lightbox (彩插灯箱)
            _lightboxOverlay = new Grid
            {
                Visibility = Visibility.Collapsed,
                Background = ColorUtil.FrozenBrush(Color.FromArgb(232, 16, 17, 20)),
                ClipToBounds = true
            };
            _lightboxScale = new ScaleTransform(1.0, 1.0);
            _lightboxTranslate = new TranslateTransform(0.0, 0.0);
            TransformGroup lbTf = new TransformGroup();
            lbTf.Children.Add(_lightboxScale);
            lbTf.Children.Add(_lightboxTranslate);

            _lightboxImage = new Image
            {
                Stretch = Stretch.Uniform,
                Margin = new Thickness(48, 52, 48, 56),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = lbTf,
                Cursor = Cursors.SizeAll
            };
            RenderOptions.SetBitmapScalingMode(_lightboxImage, BitmapScalingMode.HighQuality);
            _lightboxImage.MouseLeftButtonDown += OnLightboxImageMouseDown;
            _lightboxImage.MouseMove += OnLightboxImageMouseMove;
            _lightboxImage.MouseLeftButtonUp += OnLightboxImageMouseUp;
            _lightboxOverlay.Children.Add(_lightboxImage);

            _lightboxOverlay.MouseWheel += OnLightboxMouseWheel;
            _lightboxOverlay.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.OriginalSource == _lightboxOverlay) CloseLightbox();
            };

            StackPanel lbBar = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 18)
            };
            _lightboxHint = new TextBlock
            {
                Text = "滚轮缩放 · 拖动平移 · Esc 关闭",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11.8,
                Foreground = ColorUtil.FrozenBrush(Color.FromArgb(190, 232, 228, 220)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 16, 0)
            };
            Button lbSaveBtn = CreateGhostSquareButton(new TextBlock
            {
                Text = "保存插画",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 12,
                Foreground = ColorUtil.FrozenBrush(Color.FromRgb(236, 232, 224))
            });
            lbSaveBtn.BorderBrush = ColorUtil.FrozenBrush(Color.FromArgb(70, 236, 232, 224));
            lbSaveBtn.BorderThickness = new Thickness(1);
            lbSaveBtn.Padding = new Thickness(12, 5, 12, 5);
            lbSaveBtn.Margin = new Thickness(0, 0, 10, 0);
            lbSaveBtn.Click += delegate { SaveLightboxImage(); };

            Button lbCloseBtn = CreateGhostSquareButton(new TextBlock
            {
                Text = "关闭",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 12,
                Foreground = ColorUtil.FrozenBrush(Color.FromRgb(236, 232, 224))
            });
            lbCloseBtn.Padding = new Thickness(12, 5, 12, 5);
            lbCloseBtn.Click += delegate { CloseLightbox(); };

            lbBar.Children.Add(_lightboxHint);
            lbBar.Children.Add(lbSaveBtn);
            lbBar.Children.Add(lbCloseBtn);
            _lightboxOverlay.Children.Add(lbBar);
            Grid.SetRowSpan(_lightboxOverlay, 3);
            Children.Add(_lightboxOverlay);

            // Auto-hiding chrome timer
            _idleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            _idleTimer.Tick += delegate
            {
                _idleTimer.Stop();
                if (Visibility == Visibility.Visible && !IsOverlayOpen)
                {
                    SetChromeDimmed(true);
                }
            };

            // Debounced resize repagination (prevents synchronous UI stalls while dragging window edge!)
            _resizeDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
            _resizeDebounceTimer.Tick += delegate
            {
                _resizeDebounceTimer.Stop();
                if (Visibility != Visibility.Visible || _parsedEpub == null) return;
                bool single = _preferSinglePage || _pendingResizeW < 780.0;
                double sw, sh;
                ComputeTargetSpreadSize(_pendingResizeW, _pendingResizeH, single, out sw, out sh);
                if (single != _effectiveSinglePage || Math.Abs(sw - _lastSpreadW) > 12.0 || Math.Abs(sh - _lastSpreadH) > 12.0)
                {
                    _effectiveSinglePage = single;
                    RepaginateKeepingAnchor(sw, sh);
                }
            };

            MouseMove += delegate { WakeChrome(); };
            MouseWheel += OnReaderMouseWheel;
            SizeChanged += OnReaderSizeChanged;
            ApplyThemeColors();
        }

        private static Border MakeClusterDivider()
        {
            return new Border
            {
                Width = 1,
                Height = 13,
                Margin = new Thickness(2, 0, 2, 0),
                Background = ColorUtil.FrozenBrush(Color.FromArgb(26, 122, 116, 107))
            };
        }

        public void WakeChrome()
        {
            if (_chromeDimmed) SetChromeDimmed(false);
            if (Visibility == Visibility.Visible)
            {
                _idleTimer.Stop();
                _idleTimer.Start();
            }
        }

        private void SetChromeDimmed(bool dim)
        {
            _chromeDimmed = dim;
            double target = dim ? 0.08 : 1.0;
            Duration dur = TimeSpan.FromMilliseconds(dim ? 420 : 200);
            AnimateOpacityClean(_topBar, target, dur);
            AnimateOpacityClean(_bottomBar, target, dur);
        }

        private static void AnimateOpacityClean(UIElement el, double toVal, Duration dur)
        {
            el.BeginAnimation(UIElement.OpacityProperty, null);
            DoubleAnimation anim = new DoubleAnimation
            {
                From = el.Opacity,
                To = toVal,
                Duration = dur,
                FillBehavior = FillBehavior.Stop
            };
            anim.Completed += delegate { el.Opacity = toVal; };
            el.BeginAnimation(UIElement.OpacityProperty, anim);
        }

        public void ConfigurePreferences(ReaderTheme theme, double fontSize, int fontIndex, bool isVertical)
        {
            _theme = theme;
            _fontSize = Math.Max(13.5, Math.Min(24.0, fontSize));
            _fontIndex = Math.Max(0, Math.Min(2, fontIndex));
            _isVertical = isVertical;
            ApplyThemeColors();
        }

        private int PageStep { get { return _effectiveSinglePage ? 1 : 2; } }
        private int LeftPageIndex { get { return _effectiveSinglePage ? _spreadBaseIndex : (_isVertical ? (_spreadBaseIndex + 1) : _spreadBaseIndex); } }
        private int RightPageIndex { get { return _isVertical ? _spreadBaseIndex : (_spreadBaseIndex + 1); } }

        private int AlignBasePage(int page)
        {
            if (_paginated == null || _paginated.Pages.Count == 0) return 0;
            int clamped = Math.Max(0, Math.Min(_paginated.Pages.Count - 1, page));
            return _effectiveSinglePage ? clamped : (clamped - (clamped % 2));
        }

        private double ComputeProgressRatio()
        {
            if (_paginated == null || _paginated.Pages.Count <= 1) return 1.0;
            int total = _paginated.Pages.Count;
            if (_effectiveSinglePage)
            {
                return Math.Max(0.0, Math.Min(1.0, (double)_spreadBaseIndex / (total - 1)));
            }
            // Last reachable even spread reaches 100% cleanly!
            int lastSpreadBase = Math.Max(0, (total - 1) - ((total - 1) % 2));
            if (lastSpreadBase <= 0) return 1.0;
            return Math.Max(0.0, Math.Min(1.0, (double)_spreadBaseIndex / lastSpreadBase));
        }

        public void PrepareBook(
            BookItem bookItem,
            ParsedEpub epub,
            Visual rootVisual,
            out Rect spreadRect,
            out BitmapSource leftTex,
            out BitmapSource rightTex)
        {
            _bookItem = bookItem;
            _parsedEpub = epub;
            _isFlipping = false;
            ClosePopovers();
            CloseLightbox();
            _topBar.Opacity = 1.0;
            _bottomBar.Opacity = 1.0;
            _chromeDimmed = false;

            double w = ActualWidth > 100 ? ActualWidth : (rootVisual is FrameworkElement ? ((FrameworkElement)rootVisual).ActualWidth : 1238.0);
            double h = ActualHeight > 100 ? ActualHeight : (rootVisual is FrameworkElement ? ((FrameworkElement)rootVisual).ActualHeight : 788.0);
            _effectiveSinglePage = _preferSinglePage || w < 780.0;
            double sw, sh;
            ComputeTargetSpreadSize(w, h, _effectiveSinglePage, out sw, out sh);
            ApplySpreadSize(sw, sh);

            double ppd = ColorUtil.GetPixelsPerDip(rootVisual);
            double singlePageW = _effectiveSinglePage ? sw : sw * 0.5;
            _paginated = new PaginatedBook(_parsedEpub, singlePageW, sh, _fontSize, _fontIndex, _isVertical, ppd);

            int startPage;
            if (_bookItem.AnchorVersion >= 1)
            {
                startPage = _paginated.FindPageForAnchor(new ReadingAnchor(_bookItem.CurrentChapterIndex, _bookItem.CurrentBlockIndex, _bookItem.CurrentCharOffset));
            }
            else if (_bookItem.ReadingProgress > 0.001 && _paginated.Pages.Count > 1)
            {
                startPage = (int)Math.Round(_bookItem.ReadingProgress * (_paginated.Pages.Count - 1));
            }
            else
            {
                startPage = Math.Max(0, Math.Min(_paginated.Pages.Count - 1, _bookItem.CurrentPageInBook));
            }
            _spreadBaseIndex = AlignBasePage(startPage);

            bool fixedLayout = _parsedEpub != null && _parsedEpub.IsFixedPageBook;
            _layoutVerticalBtn.Content = fixedLayout ? "右翻 · 日漫" : "日系竖排";
            _layoutHorizontalBtn.Content = fixedLayout ? "左翻 · 常规" : "现代横排";
            _fontTrack.IsEnabled = !fixedLayout;
            _fontTrack.Opacity = fixedLayout ? 0.38 : 1.0;
            _sizeTrack.IsEnabled = !fixedLayout;
            _sizeTrack.Opacity = fixedLayout ? 0.38 : 1.0;

            RefreshDrawerContent();
            RenderCurrentSpread();
            UpdateHeaderAndProgress();
            ApplyThemeColors();

            spreadRect = ComputeExactSpreadRect(rootVisual);
            leftTex = _paginated.RenderPageToBitmap(LeftPageIndex, _theme, true, 2.0);
            rightTex = _effectiveSinglePage
                ? _paginated.RenderPageToBitmap(LeftPageIndex, _theme, false, 2.0)
                : _paginated.RenderPageToBitmap(RightPageIndex, _theme, false, 2.0);
        }

        public void NotifyOpened()
        {
            _idleTimer.Stop();
            _idleTimer.Start();
        }

        public void NotifyClosed()
        {
            _idleTimer.Stop();
            _resizeDebounceTimer.Stop();
            ClosePopovers();
            CloseLightbox();
            _topBar.BeginAnimation(UIElement.OpacityProperty, null);
            _bottomBar.BeginAnimation(UIElement.OpacityProperty, null);
            _topBar.Opacity = 1.0;
            _bottomBar.Opacity = 1.0;
            _chromeDimmed = false;
        }

        public Rect ComputeExactSpreadRect(Visual rootVisual)
        {
            double winW = ActualWidth > 100 ? ActualWidth : (rootVisual is FrameworkElement ? ((FrameworkElement)rootVisual).ActualWidth : 1238.0);
            double winH = ActualHeight > 100 ? ActualHeight : (rootVisual is FrameworkElement ? ((FrameworkElement)rootVisual).ActualHeight : 788.0);

            double spreadW = _spreadGrid.Width;
            double spreadH = _spreadGrid.Height;
            if (double.IsNaN(spreadW) || spreadW < 100) ComputeTargetSpreadSize(winW, winH, _effectiveSinglePage, out spreadW, out spreadH);

            if (Visibility == Visibility.Visible && _spreadGrid.ActualWidth > 100)
            {
                try
                {
                    Point p = _spreadGrid.TransformToAncestor(rootVisual).Transform(new Point(0, 0));
                    return new Rect(p.X, p.Y, _spreadGrid.ActualWidth, _spreadGrid.ActualHeight);
                }
                catch
                {
                }
            }

            double areaTop = 48.0 + 6.0;
            double areaH = Math.Max(200.0, winH - 48.0 - 38.0 - 12.0);
            double x = (winW - spreadW) * 0.5;
            double y = areaTop + (areaH - spreadH) * 0.5;
            return new Rect(x, y, spreadW, spreadH);
        }

        public void CaptureCurrentSpreadBitmaps(out BitmapSource leftTex, out BitmapSource rightTex)
        {
            if (_paginated == null)
            {
                leftTex = null;
                rightTex = null;
                return;
            }
            leftTex = _paginated.RenderPageToBitmap(LeftPageIndex, _theme, true, 2.0);
            rightTex = _effectiveSinglePage
                ? leftTex
                : _paginated.RenderPageToBitmap(RightPageIndex, _theme, false, 2.0);
        }

        public void CompletePageFlip(int newBasePage)
        {
            _isFlipping = false;
            _spreadBaseIndex = AlignBasePage(newBasePage);
            RenderCurrentSpread();
            UpdateHeaderAndProgress();
            NotifyProgress();
        }

        private void OnSurfaceMouseMove(object sender, MouseEventArgs e)
        {
            PageSurfaceElement surf = sender as PageSurfaceElement;
            if (surf == null || surf.Book == null) return;
            string hitKey = surf.Book.HitTestIllustration(surf.PageIndex, e.GetPosition(surf));
            if (hitKey != null)
            {
                surf.ToolTip = "点击放大查看插画";
            }
            else if (surf.ToolTip != null)
            {
                surf.ToolTip = null;
            }
        }

        private void OnLeftSurfaceClick(object sender, MouseButtonEventArgs e)
        {
            Point pt = e.GetPosition(_leftSurface);
            if (_paginated != null)
            {
                string illusKey = _paginated.HitTestIllustration(LeftPageIndex, pt);
                if (illusKey != null)
                {
                    OpenLightbox(illusKey);
                    e.Handled = true;
                    return;
                }
            }
            if (_effectiveSinglePage)
            {
                bool clickedLeftHalf = pt.X < _leftSurface.ActualWidth * 0.45;
                if (_isVertical)
                {
                    if (clickedLeftHalf) TurnNextSpread(); else TurnPreviousSpread();
                }
                else
                {
                    if (clickedLeftHalf) TurnPreviousSpread(); else TurnNextSpread();
                }
                return;
            }
            if (_isVertical) TurnNextSpread();
            else TurnPreviousSpread();
        }

        private void OnRightSurfaceClick(object sender, MouseButtonEventArgs e)
        {
            Point pt = e.GetPosition(_rightSurface);
            if (_paginated != null)
            {
                string illusKey = _paginated.HitTestIllustration(RightPageIndex, pt);
                if (illusKey != null)
                {
                    OpenLightbox(illusKey);
                    e.Handled = true;
                    return;
                }
            }
            if (_isVertical) TurnPreviousSpread();
            else TurnNextSpread();
        }

        public void TurnNextSpread()
        {
            if (_paginated == null) return;
            ClosePopovers();
            if (_isFlipping && InterruptFlipRequested != null) InterruptFlipRequested();

            int nextBase = _spreadBaseIndex + PageStep;
            if (nextBase >= _paginated.Pages.Count) return;

            long now = DateTime.UtcNow.Ticks;
            double msSinceLast = (now - _lastFlipTicks) / 10000.0;
            _lastFlipTicks = now;

            if (_effectiveSinglePage || PageFlipRequested == null)
            {
                CompletePageFlip(nextBase);
                return;
            }

            Visual root = (this.Parent as Visual) ?? this;
            Rect spreadRect = ComputeExactSpreadRect(root);
            double dur = msSinceLast < 480.0 ? 0.21 : 0.36;

            _isFlipping = true;
            PageFlipRequest req = _isVertical
                ? new PageFlipRequest
                {
                    SpreadRect = spreadRect,
                    LeftUnder = _paginated.RenderPageToBitmap(nextBase + 1, _theme, true, 2.0),
                    RightUnder = _paginated.RenderPageToBitmap(_spreadBaseIndex, _theme, false, 2.0),
                    TurningRightFace = _paginated.RenderPageToBitmap(nextBase, _theme, false, 2.0),
                    TurningLeftFace = _paginated.RenderPageToBitmap(_spreadBaseIndex + 1, _theme, true, 2.0),
                    RightToLeft = false,
                    TargetBasePage = nextBase,
                    DurationSec = dur
                }
                : new PageFlipRequest
                {
                    SpreadRect = spreadRect,
                    LeftUnder = _paginated.RenderPageToBitmap(_spreadBaseIndex, _theme, true, 2.0),
                    RightUnder = _paginated.RenderPageToBitmap(nextBase + 1, _theme, false, 2.0),
                    TurningRightFace = _paginated.RenderPageToBitmap(_spreadBaseIndex + 1, _theme, false, 2.0),
                    TurningLeftFace = _paginated.RenderPageToBitmap(nextBase, _theme, true, 2.0),
                    RightToLeft = true,
                    TargetBasePage = nextBase,
                    DurationSec = dur
                };
            PageFlipRequested(req);
        }

        public void TurnPreviousSpread()
        {
            if (_paginated == null) return;
            ClosePopovers();
            if (_isFlipping && InterruptFlipRequested != null) InterruptFlipRequested();

            int prevBase = _spreadBaseIndex - PageStep;
            if (prevBase < 0) return;

            long now = DateTime.UtcNow.Ticks;
            double msSinceLast = (now - _lastFlipTicks) / 10000.0;
            _lastFlipTicks = now;

            if (_effectiveSinglePage || PageFlipRequested == null)
            {
                CompletePageFlip(prevBase);
                return;
            }

            Visual root = (this.Parent as Visual) ?? this;
            Rect spreadRect = ComputeExactSpreadRect(root);
            double dur = msSinceLast < 480.0 ? 0.21 : 0.36;

            _isFlipping = true;
            PageFlipRequest req = _isVertical
                ? new PageFlipRequest
                {
                    SpreadRect = spreadRect,
                    LeftUnder = _paginated.RenderPageToBitmap(_spreadBaseIndex + 1, _theme, true, 2.0),
                    RightUnder = _paginated.RenderPageToBitmap(prevBase, _theme, false, 2.0),
                    TurningRightFace = _paginated.RenderPageToBitmap(_spreadBaseIndex, _theme, false, 2.0),
                    TurningLeftFace = _paginated.RenderPageToBitmap(prevBase + 1, _theme, true, 2.0),
                    RightToLeft = true,
                    TargetBasePage = prevBase,
                    DurationSec = dur
                }
                : new PageFlipRequest
                {
                    SpreadRect = spreadRect,
                    LeftUnder = _paginated.RenderPageToBitmap(prevBase, _theme, true, 2.0),
                    RightUnder = _paginated.RenderPageToBitmap(_spreadBaseIndex + 1, _theme, false, 2.0),
                    TurningRightFace = _paginated.RenderPageToBitmap(prevBase + 1, _theme, false, 2.0),
                    TurningLeftFace = _paginated.RenderPageToBitmap(_spreadBaseIndex, _theme, true, 2.0),
                    RightToLeft = false,
                    TargetBasePage = prevBase,
                    DurationSec = dur
                };
            PageFlipRequested(req);
        }

        public void HandleKeyDown(KeyEventArgs e)
        {
            if (Visibility != Visibility.Visible) return;

            if (_lightboxOverlay.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.Escape) { CloseLightbox(); e.Handled = true; }
                return;
            }

            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                if (e.Key == Key.F)
                {
                    OpenSearchPanel();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.D)
                {
                    ToggleCurrentBookmark();
                    e.Handled = true;
                    return;
                }
            }

            if (e.Key == Key.F11)
            {
                if (FullscreenToggleRequested != null) FullscreenToggleRequested();
                e.Handled = true;
                return;
            }

            if (_searchPopover.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.Escape)
                {
                    ToggleSearchPopover(false);
                    e.Handled = true;
                }
                return;
            }

            if ((_tocDrawer.Visibility == Visibility.Visible || _aaPopover.Visibility == Visibility.Visible) && e.Key == Key.Escape)
            {
                ClosePopovers();
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Space || e.Key == Key.PageDown || e.Key == Key.Down)
            {
                TurnNextSpread();
                e.Handled = true;
            }
            else if (e.Key == Key.PageUp || e.Key == Key.Up)
            {
                TurnPreviousSpread();
                e.Handled = true;
            }
            else if (e.Key == Key.Left)
            {
                if (_isVertical) TurnNextSpread(); else TurnPreviousSpread();
                e.Handled = true;
            }
            else if (e.Key == Key.Right)
            {
                if (_isVertical) TurnPreviousSpread(); else TurnNextSpread();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                if (CloseRequested != null) CloseRequested();
                e.Handled = true;
            }
        }

        private void OnReaderMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (IsOverlayOpen) return;
            if (e.Delta < 0) TurnNextSpread();
            else if (e.Delta > 0) TurnPreviousSpread();
        }

        private void OnReaderSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (Visibility != Visibility.Visible || _parsedEpub == null) return;
            _pendingResizeW = e.NewSize.Width;
            _pendingResizeH = e.NewSize.Height;
            _resizeDebounceTimer.Stop();
            _resizeDebounceTimer.Start();
        }

        private void RepaginateKeepingAnchor(double sw, double sh)
        {
            ReadingAnchor anchor = _paginated != null
                ? _paginated.GetAnchorForPage(_spreadBaseIndex)
                : new ReadingAnchor(0, 0, 0);

            ApplySpreadSize(sw, sh);
            double ppd = ColorUtil.GetPixelsPerDip(this);
            double singleW = _effectiveSinglePage ? sw : sw * 0.5;
            _paginated = new PaginatedBook(_parsedEpub, singleW, sh, _fontSize, _fontIndex, _isVertical, ppd);

            int page = _paginated.FindPageForAnchor(anchor);
            _spreadBaseIndex = AlignBasePage(page);
            RenderCurrentSpread();
            UpdateHeaderAndProgress();
            RefreshDrawerContent();
            NotifyProgress();
        }

        private static void ComputeTargetSpreadSize(double winW, double winH, bool singlePage, out double spreadW, out double spreadH)
        {
            double availW = Math.Max(340.0, winW - 96.0);
            double availH = Math.Max(340.0, winH - 98.0);
            double ratio = singlePage ? 0.71 : 1.42;
            spreadH = Math.Min(availH, 820.0);
            spreadW = spreadH * ratio;
            if (spreadW > availW)
            {
                spreadW = availW;
                spreadH = spreadW / ratio;
            }
            spreadW = Math.Round(spreadW / 2.0) * 2.0;
            spreadH = Math.Round(spreadH);
        }

        private void ApplySpreadSize(double sw, double sh)
        {
            _lastSpreadW = sw;
            _lastSpreadH = sh;
            _bookStackContainer.Width = sw;
            _bookStackContainer.Height = sh;
            _stackedEdges.Width = sw;
            _stackedEdges.Height = sh;
            _spreadGrid.Width = sw;
            _spreadGrid.Height = sh;

            if (_effectiveSinglePage)
            {
                _leftCol.Width = new GridLength(1, GridUnitType.Star);
                _rightCol.Width = new GridLength(0);
                _rightSurface.Visibility = Visibility.Collapsed;
                _centerCrease.Visibility = Visibility.Collapsed;
                _leftSurface.Width = sw;
                _leftSurface.Height = sh;
            }
            else
            {
                _leftCol.Width = new GridLength(1, GridUnitType.Star);
                _rightCol.Width = new GridLength(1, GridUnitType.Star);
                _rightSurface.Visibility = Visibility.Visible;
                _centerCrease.Visibility = Visibility.Visible;
                _leftSurface.Width = sw * 0.5;
                _leftSurface.Height = sh;
                _rightSurface.Width = sw * 0.5;
                _rightSurface.Height = sh;
            }
            _bottomBar.Width = Math.Max(320.0, sw);
        }

        private void RenderCurrentSpread()
        {
            if (_paginated == null) return;
            if (_effectiveSinglePage)
            {
                _leftSurface.Update(_paginated, LeftPageIndex, _theme, !_isVertical, false);
            }
            else
            {
                _leftSurface.Update(_paginated, LeftPageIndex, _theme, true, true);
                _rightSurface.Update(_paginated, RightPageIndex, _theme, false, true);
            }

            _stackedEdges.Update(_theme, ComputeProgressRatio(), _isVertical);
            UpdateBookmarkButtonVisual();
        }

        private void UpdateHeaderAndProgress()
        {
            if (_paginated == null || _bookItem == null) return;
            int total = Math.Max(1, _paginated.Pages.Count);
            string chapterTitle = _spreadBaseIndex < _paginated.Pages.Count
                ? _paginated.Pages[_spreadBaseIndex].ChapterTitle
                : string.Empty;
            _headerTitle.Text = string.IsNullOrEmpty(chapterTitle)
                ? _bookItem.Title
                : string.Format("{0}　·　{1}", _bookItem.Title, chapterTitle);

            double ratio = ComputeProgressRatio();
            if (_effectiveSinglePage)
            {
                _progressLabel.Text = string.Format("{0} / {1}  ·  {2:P0}", _spreadBaseIndex + 1, total, ratio);
            }
            else
            {
                int secondDisp = Math.Min(total, _spreadBaseIndex + 2);
                _progressLabel.Text = string.Format("{0}–{1} / {2}  ·  {3:P0}", _spreadBaseIndex + 1, secondDisp, total, ratio);
            }

            List<double> ticks = new List<double>();
            if (total > 2)
            {
                foreach (KeyValuePair<int, int> kv in _paginated.ChapterStartPage)
                {
                    ticks.Add((double)kv.Value / (total - 1));
                }
            }
            _progressBar.UpdateProgress(ratio, ticks);
            _fontSizeLabel.Text = string.Format("{0:0.#}", _fontSize);
        }

        private void NotifyProgress()
        {
            if (_bookItem == null || _paginated == null) return;
            ReadingAnchor anchor = _paginated.GetAnchorForPage(_spreadBaseIndex);
            if (ProgressChanged != null) ProgressChanged(_bookItem, _spreadBaseIndex, ComputeProgressRatio(), anchor);
        }

        private void OnProgressBarSeek(double ratio)
        {
            if (_paginated == null) return;
            int total = _paginated.Pages.Count;
            int maxStart = _effectiveSinglePage ? Math.Max(0, total - 1) : Math.Max(0, (total - 1) - ((total - 1) % 2));
            int target = AlignBasePage((int)Math.Round(ratio * maxStart));
            if (target != _spreadBaseIndex)
            {
                _spreadBaseIndex = target;
                RenderCurrentSpread();
                UpdateHeaderAndProgress();
                NotifyProgress();
            }
        }

        #region Bookmarks & TOC Drawer

        private BookmarkEntry FindBookmarkOnCurrentSpread()
        {
            if (_bookItem == null || _bookItem.Bookmarks == null || _paginated == null) return null;
            int lo = _spreadBaseIndex;
            int hi = _spreadBaseIndex + PageStep - 1;
            foreach (BookmarkEntry bm in _bookItem.Bookmarks)
            {
                int p = _paginated.FindPageForAnchor(bm.ToAnchor());
                if (p >= lo && p <= hi) return bm;
            }
            return null;
        }

        private void ToggleCurrentBookmark()
        {
            if (_bookItem == null || _paginated == null) return;
            if (_bookItem.Bookmarks == null) _bookItem.Bookmarks = new List<BookmarkEntry>();

            BookmarkEntry existing = FindBookmarkOnCurrentSpread();
            if (existing != null)
            {
                _bookItem.Bookmarks.Remove(existing);
            }
            else
            {
                ReadingAnchor a = _paginated.GetAnchorForPage(_spreadBaseIndex);
                string chTitle = _spreadBaseIndex < _paginated.Pages.Count ? _paginated.Pages[_spreadBaseIndex].ChapterTitle : string.Empty;
                string snippet = ExtractSnippetAt(a);
                _bookItem.Bookmarks.Insert(0, new BookmarkEntry
                {
                    ChapterIndex = a.Chapter,
                    BlockIndex = a.Block,
                    CharOffset = a.Offset,
                    ChapterTitle = chTitle,
                    Label = string.IsNullOrEmpty(snippet) ? string.Format("第 {0} 页", _spreadBaseIndex + 1) : snippet,
                    CreatedUtc = DateTime.UtcNow.ToString("o")
                });
            }

            UpdateBookmarkButtonVisual();
            if (_showingBookmarksTab) RefreshDrawerContent();
            if (BookmarksChanged != null) BookmarksChanged(_bookItem);
        }

        private string ExtractSnippetAt(ReadingAnchor a)
        {
            if (_parsedEpub == null || a.Chapter < 0 || a.Chapter >= _parsedEpub.Chapters.Count) return string.Empty;
            ChapterData ch = _parsedEpub.Chapters[a.Chapter];
            if (a.Block < 0 || a.Block >= ch.Blocks.Count) return string.Empty;
            string plain = RubyText.Strip(ch.Blocks[a.Block].Text ?? string.Empty).Replace('\n', ' ').Trim();
            if (plain.Length == 0) return string.Empty;
            int start = Math.Max(0, Math.Min(plain.Length - 1, a.Offset));
            string sub = plain.Substring(start);
            return sub.Length > 26 ? sub.Substring(0, 25) + "…" : sub;
        }

        private void UpdateBookmarkButtonVisual()
        {
            bool active = FindBookmarkOnCurrentSpread() != null;
            bool night = _theme == ReaderTheme.QuietNight;
            Color ink = night ? Color.FromRgb(214, 211, 203) : Color.FromRgb(35, 33, 30);
            Color accent = night ? Color.FromRgb(200, 141, 98) : Color.FromRgb(158, 90, 60);
            _bookmarkIcon.Stroke = ColorUtil.FrozenBrush(active ? accent : ink);
            _bookmarkIcon.Fill = active ? ColorUtil.FrozenBrush(accent) : Brushes.Transparent;
        }

        private void RefreshDrawerContent()
        {
            _tocItemsHost.Children.Clear();
            if (_showingBookmarksTab) PopulateBookmarksList();
            else PopulateTocList();
        }

        private void PopulateTocList()
        {
            if (_parsedEpub == null) return;
            int activeChapter = (_paginated != null && _spreadBaseIndex < _paginated.Pages.Count)
                ? _paginated.Pages[_spreadBaseIndex].ChapterIndex
                : 0;

            bool night = _theme == ReaderTheme.QuietNight;
            Color ink = night ? Color.FromRgb(214, 211, 203) : Color.FromRgb(35, 33, 30);
            Color accent = night ? Color.FromRgb(200, 141, 98) : Color.FromRgb(158, 90, 60);

            foreach (ChapterData ch in _parsedEpub.Chapters)
            {
                ChapterData captured = ch;
                bool isCurrent = ch.Index == activeChapter;

                StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                Ellipse dot = new Ellipse
                {
                    Width = 5,
                    Height = 5,
                    Margin = new Thickness(0, 0, 10, 0),
                    Fill = isCurrent ? ColorUtil.FrozenBrush(accent) : Brushes.Transparent,
                    VerticalAlignment = VerticalAlignment.Center
                };
                TextBlock label = new TextBlock
                {
                    Text = ch.Title,
                    FontFamily = new FontFamily("Noto Serif SC, STSong"),
                    FontSize = 13.2,
                    FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = ColorUtil.FrozenBrush(isCurrent ? accent : ink),
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                row.Children.Add(dot);
                row.Children.Add(label);

                Button btn = CreateGhostSquareButton(row);
                btn.HorizontalContentAlignment = HorizontalAlignment.Left;
                btn.HorizontalAlignment = HorizontalAlignment.Stretch;
                btn.Padding = new Thickness(10, 9, 10, 9);
                btn.Margin = new Thickness(0, 1, 0, 1);
                btn.Click += delegate
                {
                    int pageIdx;
                    if (_paginated != null && _paginated.ChapterStartPage.TryGetValue(captured.Index, out pageIdx))
                    {
                        JumpToPage(pageIdx);
                    }
                    ToggleToc(false);
                };
                _tocItemsHost.Children.Add(btn);
            }
        }

        private void PopulateBookmarksList()
        {
            bool night = _theme == ReaderTheme.QuietNight;
            Color ink = night ? Color.FromRgb(214, 211, 203) : Color.FromRgb(35, 33, 30);
            Color muted = night ? Color.FromRgb(138, 141, 150) : Color.FromRgb(122, 116, 107);
            Color accent = night ? Color.FromRgb(200, 141, 98) : Color.FromRgb(158, 90, 60);

            if (_bookItem == null || _bookItem.Bookmarks == null || _bookItem.Bookmarks.Count == 0)
            {
                _tocItemsHost.Children.Add(new TextBlock
                {
                    Text = "尚无书签\n点击右上角书签图标或按 Ctrl+D 添加",
                    FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                    FontSize = 12.2,
                    Foreground = ColorUtil.FrozenBrush(muted),
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 20,
                    Margin = new Thickness(10, 18, 10, 0)
                });
                return;
            }

            foreach (BookmarkEntry bm in _bookItem.Bookmarks.ToArray())
            {
                BookmarkEntry captured = bm;
                Grid rowGrid = new Grid();
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                StackPanel textCol = new StackPanel();
                textCol.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrEmpty(bm.ChapterTitle) ? "书签" : bm.ChapterTitle,
                    FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                    FontSize = 10.8,
                    Foreground = ColorUtil.FrozenBrush(accent),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                textCol.Children.Add(new TextBlock
                {
                    Text = bm.Label,
                    FontFamily = new FontFamily("Noto Serif SC, STSong"),
                    FontSize = 12.6,
                    Foreground = ColorUtil.FrozenBrush(ink),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 3, 0, 0)
                });

                Button jumpBtn = CreateGhostSquareButton(textCol);
                jumpBtn.HorizontalContentAlignment = HorizontalAlignment.Left;
                jumpBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
                jumpBtn.Padding = new Thickness(8, 7, 8, 7);
                jumpBtn.Click += delegate
                {
                    if (_paginated != null) JumpToPage(_paginated.FindPageForAnchor(captured.ToAnchor()));
                    ToggleToc(false);
                };
                Grid.SetColumn(jumpBtn, 0);
                rowGrid.Children.Add(jumpBtn);

                Button delBtn = CreateGhostSquareButton(new TextBlock
                {
                    Text = "×",
                    FontSize = 14,
                    Foreground = ColorUtil.FrozenBrush(muted)
                });
                delBtn.ToolTip = "删除书签";
                delBtn.Padding = new Thickness(7, 4, 7, 4);
                delBtn.Click += delegate
                {
                    _bookItem.Bookmarks.Remove(captured);
                    UpdateBookmarkButtonVisual();
                    RefreshDrawerContent();
                    if (BookmarksChanged != null) BookmarksChanged(_bookItem);
                };
                Grid.SetColumn(delBtn, 1);
                rowGrid.Children.Add(delBtn);

                _tocItemsHost.Children.Add(rowGrid);
            }
        }

        private void JumpToPage(int pageIndex)
        {
            if (_paginated == null) return;
            _spreadBaseIndex = AlignBasePage(pageIndex);
            RenderCurrentSpread();
            UpdateHeaderAndProgress();
            NotifyProgress();
        }

        #endregion

        #region Full-Text Search (Ctrl+F)

        public void OpenSearchPanel()
        {
            ToggleAaPopover(false);
            ToggleToc(false);
            ToggleSearchPopover(true);
            if (_parsedEpub != null && _parsedEpub.IsFixedPageBook)
            {
                _searchResultsHost.Children.Clear();
                _searchCountLabel.Text = "固定版式文档（PDF / 漫画）暂不支持正文检索，请使用目录或进度条跳转";
            }
        }

        private void ToggleSearchPopover(bool show)
        {
            if (show) WakeChrome();
            _searchBackdrop.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _searchPopover.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (show)
            {
                _searchBox.Focus();
                _searchBox.SelectAll();
            }
        }

        private void RunBookSearch(string query)
        {
            _searchResultsHost.Children.Clear();
            if (_parsedEpub != null && _parsedEpub.IsFixedPageBook)
            {
                _searchCountLabel.Text = "固定版式文档（PDF / 漫画）暂不支持正文检索，请使用目录或进度条跳转";
                return;
            }
            string q = (query ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(q) || _parsedEpub == null || _paginated == null)
            {
                _searchCountLabel.Text = "输入关键词后按回车搜索全书";
                return;
            }

            bool night = _theme == ReaderTheme.QuietNight;
            Color ink = night ? Color.FromRgb(214, 211, 203) : Color.FromRgb(35, 33, 30);
            Color accent = night ? Color.FromRgb(200, 141, 98) : Color.FromRgb(158, 90, 60);

            int totalMatches = 0;
            const int maxShown = 60;

            for (int c = 0; c < _parsedEpub.Chapters.Count; c++)
            {
                ChapterData ch = _parsedEpub.Chapters[c];
                for (int b = 0; b < ch.Blocks.Count; b++)
                {
                    ContentBlock blk = ch.Blocks[b];
                    if (blk.Type == ContentBlockType.Illustration || string.IsNullOrEmpty(blk.Text)) continue;
                    string plain = RubyText.Strip(blk.Text).Replace('\n', ' ');
                    int pos = 0;
                    while (pos < plain.Length)
                    {
                        int hit = plain.IndexOf(q, pos, StringComparison.OrdinalIgnoreCase);
                        if (hit < 0) break;
                        totalMatches++;
                        if (totalMatches <= maxShown)
                        {
                            int s0 = Math.Max(0, hit - 10);
                            int len = Math.Min(plain.Length - s0, q.Length + 24);
                            string snippet = (s0 > 0 ? "…" : "") + plain.Substring(s0, len) + (s0 + len < plain.Length ? "…" : "");
                            ReadingAnchor anchor = new ReadingAnchor(c, b, hit);

                            StackPanel itemSp = new StackPanel();
                            itemSp.Children.Add(new TextBlock
                            {
                                Text = ch.Title,
                                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                                FontSize = 10.5,
                                Foreground = ColorUtil.FrozenBrush(accent),
                                TextTrimming = TextTrimming.CharacterEllipsis
                            });
                            itemSp.Children.Add(new TextBlock
                            {
                                Text = snippet,
                                FontFamily = new FontFamily("Noto Serif SC, STSong"),
                                FontSize = 12.2,
                                Foreground = ColorUtil.FrozenBrush(ink),
                                TextTrimming = TextTrimming.CharacterEllipsis,
                                Margin = new Thickness(0, 2, 0, 0)
                            });

                            Button btn = CreateGhostSquareButton(itemSp);
                            btn.HorizontalContentAlignment = HorizontalAlignment.Left;
                            btn.HorizontalAlignment = HorizontalAlignment.Stretch;
                            btn.Padding = new Thickness(8, 6, 8, 6);
                            btn.Click += delegate
                            {
                                JumpToPage(_paginated.FindPageForAnchor(anchor));
                                ToggleSearchPopover(false);
                            };
                            _searchResultsHost.Children.Add(btn);
                        }
                        pos = hit + q.Length;
                    }
                }
            }

            _searchCountLabel.Text = totalMatches == 0
                ? string.Format("未找到「{0}」", q)
                : (totalMatches > maxShown
                    ? string.Format("共找到 {0} 处匹配（显示前 {1} 处）", totalMatches, maxShown)
                    : string.Format("共找到 {0} 处匹配", totalMatches));
        }

        #endregion

        #region Illustration Lightbox (彩插点击放大灯箱)

        private void OpenLightbox(string imageKey)
        {
            if (_parsedEpub == null || string.IsNullOrEmpty(imageKey)) return;
            BitmapSource bmp = _parsedEpub.GetIllustration(imageKey);
            if (bmp == null) return;
            ClosePopovers();
            _lightboxImageKey = imageKey;
            _lightboxImage.Source = bmp;
            _lightboxScale.ScaleX = _lightboxScale.ScaleY = 1.0;
            _lightboxTranslate.X = _lightboxTranslate.Y = 0.0;
            _lightboxOverlay.Visibility = Visibility.Visible;
        }

        private void CloseLightbox()
        {
            _lightboxOverlay.Visibility = Visibility.Collapsed;
            _lightboxImage.Source = null;
            _lightboxImageKey = null;
            _lightboxPanning = false;
        }

        private void OnLightboxMouseWheel(object sender, MouseWheelEventArgs e)
        {
            double factor = e.Delta > 0 ? 1.18 : (1.0 / 1.18);
            double next = Math.Max(1.0, Math.Min(4.5, _lightboxScale.ScaleX * factor));
            _lightboxScale.ScaleX = _lightboxScale.ScaleY = next;
            if (next <= 1.01)
            {
                _lightboxTranslate.X = 0;
                _lightboxTranslate.Y = 0;
            }
            e.Handled = true;
        }

        private void OnLightboxImageMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                bool zoomIn = _lightboxScale.ScaleX < 1.5;
                _lightboxScale.ScaleX = _lightboxScale.ScaleY = zoomIn ? 2.0 : 1.0;
                if (!zoomIn) { _lightboxTranslate.X = 0; _lightboxTranslate.Y = 0; }
                e.Handled = true;
                return;
            }
            _lightboxPanning = true;
            _lightboxPanStart = e.GetPosition(_lightboxOverlay);
            _lightboxPanOrigin = new Point(_lightboxTranslate.X, _lightboxTranslate.Y);
            _lightboxImage.CaptureMouse();
            e.Handled = true;
        }

        private void OnLightboxImageMouseMove(object sender, MouseEventArgs e)
        {
            if (!_lightboxPanning) return;
            Point cur = e.GetPosition(_lightboxOverlay);
            _lightboxTranslate.X = _lightboxPanOrigin.X + (cur.X - _lightboxPanStart.X);
            _lightboxTranslate.Y = _lightboxPanOrigin.Y + (cur.Y - _lightboxPanStart.Y);
        }

        private void OnLightboxImageMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_lightboxPanning) return;
            _lightboxPanning = false;
            _lightboxImage.ReleaseMouseCapture();
        }

        private void SaveLightboxImage()
        {
            if (_parsedEpub == null || string.IsNullOrEmpty(_lightboxImageKey)) return;
            byte[] raw = _parsedEpub.GetRawIllustrationBytes(_lightboxImageKey);
            if (raw == null || raw.Length == 0) return;

            string ext = EpubParser.SniffImageExtension(raw, null);
            SaveFileDialog sfd = new SaveFileDialog
            {
                Title = "保存轻小说插画",
                FileName = System.IO.Path.GetFileNameWithoutExtension(_lightboxImageKey) + ext,
                Filter = "图片文件 (*" + ext + ")|*" + ext + "|所有文件 (*.*)|*.*"
            };
            if (sfd.ShowDialog() == true)
            {
                try { File.WriteAllBytes(sfd.FileName, raw); } catch { }
            }
        }

        #endregion

        #region Settings Controls

        public void SetVerticalLayout(bool vertical)
        {
            if (_isVertical == vertical || _parsedEpub == null) return;
            _isVertical = vertical;
            ApplyThemeColors();
            RepaginateKeepingAnchor(_spreadGrid.Width, _spreadGrid.Height);
            if (SettingsChanged != null) SettingsChanged(_theme, _fontSize, _fontIndex, _isVertical);
        }

        public void SetSinglePageMode(bool single)
        {
            if (_preferSinglePage == single || _parsedEpub == null) return;
            _preferSinglePage = single;
            double w = ActualWidth > 100 ? ActualWidth : 1238.0;
            double h = ActualHeight > 100 ? ActualHeight : 788.0;
            _effectiveSinglePage = _preferSinglePage || w < 780.0;
            double sw, sh;
            ComputeTargetSpreadSize(w, h, _effectiveSinglePage, out sw, out sh);
            ApplyThemeColors();
            RepaginateKeepingAnchor(sw, sh);
        }

        private void AdjustFontSize(double delta)
        {
            double next = Math.Max(13.5, Math.Min(23.5, _fontSize + delta));
            if (Math.Abs(next - _fontSize) < 0.1 || _parsedEpub == null) return;
            _fontSize = next;
            RepaginateKeepingAnchor(_spreadGrid.Width, _spreadGrid.Height);
            if (SettingsChanged != null) SettingsChanged(_theme, _fontSize, _fontIndex, _isVertical);
        }

        private void SetFontFamilyIndex(int idx)
        {
            if (idx == _fontIndex || _parsedEpub == null) return;
            _fontIndex = idx;
            ApplyThemeColors();
            RepaginateKeepingAnchor(_spreadGrid.Width, _spreadGrid.Height);
            if (SettingsChanged != null) SettingsChanged(_theme, _fontSize, _fontIndex, _isVertical);
        }

        private void SetReaderTheme(ReaderTheme theme, bool notify)
        {
            _theme = theme;
            ApplyThemeColors();
            RenderCurrentSpread();
            if (notify && SettingsChanged != null) SettingsChanged(_theme, _fontSize, _fontIndex, _isVertical);
        }

        private void ToggleToc(bool show)
        {
            if (show) { RefreshDrawerContent(); WakeChrome(); }
            _tocBackdrop.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _tocDrawer.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        public void ShowAaPopoverForCheck(bool show)
        {
            ToggleAaPopover(show);
        }

        private void ToggleAaPopover(bool show)
        {
            if (show) WakeChrome();
            _popoverBackdrop.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _aaPopover.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ClosePopovers()
        {
            ToggleToc(false);
            ToggleAaPopover(false);
            ToggleSearchPopover(false);
        }

        private void ApplyThemeColors()
        {
            bool night = _theme == ReaderTheme.QuietNight;
            bool white = _theme == ReaderTheme.PaperWhite;

            Color canvasCol = night
                ? Color.FromRgb(22, 23, 26)
                : (white ? Color.FromRgb(244, 241, 234) : Color.FromRgb(234, 226, 214));
            Background = ColorUtil.FrozenBrush(canvasCol);
            _grainOverlay.Background = BookTextureFactory.GetPaperGrainBrush(night);

            Color ink = night ? Color.FromRgb(214, 211, 203) : Color.FromRgb(35, 33, 30);
            Color muted = night ? Color.FromRgb(138, 141, 150) : Color.FromRgb(122, 116, 107);
            Color accent = night ? Color.FromRgb(200, 141, 98) : Color.FromRgb(158, 90, 60);
            // Solid opaque surfaces so book text NEVER bleeds through Aa/TOC/Search popovers!
            Color surface = night ? Color.FromRgb(34, 36, 41) : Color.FromRgb(250, 248, 244);
            Color hairline = night ? Color.FromRgb(50, 54, 62) : Color.FromRgb(216, 211, 200);
            Color trackBg = night ? Color.FromRgb(44, 47, 54) : Color.FromRgb(236, 233, 226);

            _backChevron.Stroke = ColorUtil.FrozenBrush(ink);
            _backLabel.Foreground = ColorUtil.FrozenBrush(ink);
            _headerTitle.Foreground = ColorUtil.FrozenBrush(ink);
            _searchIcon.Stroke = ColorUtil.FrozenBrush(ink);
            _tocIcon.Stroke = ColorUtil.FrozenBrush(ink);
            _aaLabel.Foreground = ColorUtil.FrozenBrush(ink);
            _progressLabel.Foreground = ColorUtil.FrozenBrush(muted);
            UpdateBookmarkButtonVisual();

            _toolCluster.Background = ColorUtil.FrozenBrush(surface);
            _toolCluster.BorderBrush = ColorUtil.FrozenBrush(hairline);

            Color paper = BookTextureFactory.GetPaperColor(_theme);
            _bookSheetShadow.Background = ColorUtil.FrozenBrush(paper);
            _bookSheetShadow.BorderBrush = ColorUtil.FrozenBrush(night ? Color.FromArgb(32, 255, 255, 255) : Color.FromArgb(36, 122, 114, 102));
            _centerCrease.Background = ColorUtil.FrozenBrush(night ? Color.FromArgb(52, 0, 0, 0) : Color.FromArgb(28, 60, 48, 36));

            _progressBar.UpdateStyle(
                night ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(36, 122, 116, 107),
                accent, accent, _isVertical);

            _aaPopover.Background = ColorUtil.FrozenBrush(surface);
            _aaPopover.BorderBrush = ColorUtil.FrozenBrush(hairline);
            _tocDrawer.Background = ColorUtil.FrozenBrush(surface);
            _tocDrawer.BorderBrush = ColorUtil.FrozenBrush(hairline);
            _drawerTabTrack.Background = ColorUtil.FrozenBrush(trackBg);
            _searchPopover.Background = ColorUtil.FrozenBrush(surface);
            _searchPopover.BorderBrush = ColorUtil.FrozenBrush(hairline);
            _searchBox.Background = ColorUtil.FrozenBrush(night ? Color.FromRgb(26, 28, 32) : Colors.White);
            _searchBox.Foreground = ColorUtil.FrozenBrush(ink);
            _searchBox.CaretBrush = ColorUtil.FrozenBrush(ink);
            _searchBox.BorderBrush = ColorUtil.FrozenBrush(hairline);
            _searchCountLabel.Foreground = ColorUtil.FrozenBrush(muted);
            _fontSizeLabel.Foreground = ColorUtil.FrozenBrush(ink);

            _dirTrack.Background = ColorUtil.FrozenBrush(trackBg);
            _pageModeTrack.Background = ColorUtil.FrozenBrush(trackBg);
            _fontTrack.Background = ColorUtil.FrozenBrush(trackBg);
            _sizeTrack.Background = ColorUtil.FrozenBrush(trackBg);

            Color activePillBg = night ? Color.FromRgb(56, 60, 68) : Color.FromRgb(255, 254, 251);
            StyleTrackSegment(_layoutVerticalBtn, _isVertical, activePillBg, ink, muted);
            StyleTrackSegment(_layoutHorizontalBtn, !_isVertical, activePillBg, ink, muted);
            StyleTrackSegment(_dualPageBtn, !_preferSinglePage, activePillBg, ink, muted);
            StyleTrackSegment(_singlePageBtn, _preferSinglePage, activePillBg, ink, muted);
            StyleTrackSegment(_tabTocBtn, !_showingBookmarksTab, activePillBg, ink, muted);
            StyleTrackSegment(_tabBookmarksBtn, _showingBookmarksTab, activePillBg, ink, muted);
            StyleTrackSegment(_fontSerifBtn, _fontIndex == 0, activePillBg, ink, muted);
            StyleTrackSegment(_fontSansBtn, _fontIndex == 1, activePillBg, ink, muted);
            StyleTrackSegment(_fontKaiBtn, _fontIndex == 2, activePillBg, ink, muted);
            StyleTrackSegment(_fontDecBtn, false, activePillBg, ink, ink);
            StyleTrackSegment(_fontIncBtn, false, activePillBg, ink, ink);

            UpdateConcentricSwatchActive(_swatchWhiteBtn, _theme == ReaderTheme.PaperWhite, accent, hairline);
            UpdateConcentricSwatchActive(_swatchWarmBtn, _theme == ReaderTheme.WarmBunko, accent, hairline);
            UpdateConcentricSwatchActive(_swatchNightBtn, _theme == ReaderTheme.QuietNight, accent, hairline);
        }

        private static void StyleTrackSegment(Button btn, bool active, Color activeBg, Color ink, Color muted)
        {
            btn.Background = active ? ColorUtil.FrozenBrush(activeBg) : Brushes.Transparent;
            btn.Foreground = ColorUtil.FrozenBrush(active ? ink : muted);
            btn.FontWeight = active ? FontWeights.Medium : FontWeights.Normal;
        }

        private static TextBlock MakeSectionCaption(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11,
                Foreground = ColorUtil.FrozenBrush(Color.FromRgb(122, 116, 107))
            };
        }

        private static Button CreateConcentricSwatch(Color paperFill, string tooltip)
        {
            Grid host = new Grid { Width = 34, Height = 34 };
            Ellipse outerRing = new Ellipse { Width = 32, Height = 32, StrokeThickness = 1.5, Fill = Brushes.Transparent };
            Ellipse innerDot = new Ellipse
            {
                Width = 24,
                Height = 24,
                Fill = ColorUtil.FrozenBrush(paperFill),
                Stroke = ColorUtil.FrozenBrush(Color.FromArgb(32, 80, 74, 66)),
                StrokeThickness = 0.8
            };
            host.Children.Add(outerRing);
            host.Children.Add(innerDot);

            Button btn = new Button
            {
                Content = host,
                ToolTip = tooltip,
                Tag = outerRing,
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0)
            };
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            btn.Template = new ControlTemplate(typeof(Button)) { VisualTree = cp };
            return btn;
        }

        private static void UpdateConcentricSwatchActive(Button btn, bool active, Color accent, Color subtleRing)
        {
            Ellipse outer = btn.Tag as Ellipse;
            if (outer == null) return;
            outer.Stroke = ColorUtil.FrozenBrush(active ? accent : Color.FromArgb(40, subtleRing.R, subtleRing.G, subtleRing.B));
            outer.StrokeThickness = active ? 1.6 : 0.8;
        }

        private static Button CreateTrackSegment(string label, string fontFam)
        {
            Button btn = new Button
            {
                Content = label,
                Height = 28,
                Cursor = Cursors.Hand,
                FontFamily = new FontFamily(fontFam),
                FontSize = 12,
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

        private static Button CreateGhostSquareButton(object content)
        {
            Button btn = new Button
            {
                Content = content,
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(8, 4, 8, 4)
            };

            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "HoverBd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            bd.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            bd.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetBinding(ContentPresenter.HorizontalAlignmentProperty, new System.Windows.Data.Binding("HorizontalContentAlignment") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);

            ControlTemplate tpl = new ControlTemplate(typeof(Button)) { VisualTree = bd };
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, ColorUtil.FrozenBrush(Color.FromArgb(16, 122, 116, 107)), "HoverBd"));
            tpl.Triggers.Add(hover);
            btn.Template = tpl;
            return btn;
        }

        #endregion
    }
}
