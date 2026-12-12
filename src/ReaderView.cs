using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        private PageRenderOverlay _overlay;

        public PaginatedBook Book { get { return _book; } }
        public int PageIndex { get { return _pageIndex; } }

        public void Update(PaginatedBook book, int pageIndex, ReaderTheme theme, bool isLeft, bool drawGutter, PageRenderOverlay overlay)
        {
            _book = book;
            _pageIndex = pageIndex;
            _theme = theme;
            _isLeft = isLeft;
            _drawGutter = drawGutter;
            _overlay = overlay;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (_book == null) return;
            _book.DrawPage(dc, _pageIndex, _theme, _isLeft, _drawGutter, _overlay);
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

    /// <summary>Warm-hairline custom slider matching BunkoShelf's Warm Mineral &amp; Washi design tokens.</summary>
    internal class WashiSlider : FrameworkElement
    {
        private double _min;
        private double _max;
        private double _val;
        private Color _trackColor;
        private Color _fillColor;
        private Color _thumbColor;
        private bool _dragging;
        private bool _hovered;

        public event Action<double> ValueChanged;
        public event Action<double> DragCompleted;

        public WashiSlider(double min, double max, double initial)
        {
            _min = min;
            _max = max;
            _val = initial;
            Height = 20;
            Cursor = Cursors.Hand;
            _trackColor = Color.FromArgb(46, 122, 116, 107);
            _fillColor = Color.FromRgb(158, 90, 60);
            _thumbColor = Color.FromRgb(158, 90, 60);

            MouseEnter += delegate { _hovered = true; InvalidateVisual(); };
            MouseLeave += delegate { _hovered = false; InvalidateVisual(); };
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                _dragging = true;
                CaptureMouse();
                UpdateFromX(e.GetPosition(this).X, false);
                e.Handled = true;
            };
            MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (_dragging) UpdateFromX(e.GetPosition(this).X, false);
            };
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (_dragging)
                {
                    _dragging = false;
                    ReleaseMouseCapture();
                    UpdateFromX(e.GetPosition(this).X, true);
                    e.Handled = true;
                }
            };
        }

        public void SetRangeAndValue(double min, double max, double val)
        {
            _min = min;
            _max = Math.Max(min + 0.01, max);
            _val = Math.Max(_min, Math.Min(_max, val));
            InvalidateVisual();
        }

        public void UpdateStyle(Color track, Color fill, Color thumb)
        {
            _trackColor = track;
            _fillColor = fill;
            _thumbColor = thumb;
            InvalidateVisual();
        }

        private void UpdateFromX(double x, bool completed)
        {
            double pad = 7.0;
            double usable = Math.Max(1.0, ActualWidth - pad * 2.0);
            double norm = Math.Max(0.0, Math.Min(1.0, (x - pad) / usable));
            double next = _min + (_max - _min) * norm;
            _val = next;
            InvalidateVisual();
            if (ValueChanged != null) ValueChanged(next);
            if (completed && DragCompleted != null) DragCompleted(next);
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth;
            double h = ActualHeight;
            if (w < 24) return;
            double pad = 7.0;
            double trackW = w - pad * 2.0;
            double cy = h * 0.5;
            double ratio = (_val - _min) / Math.Max(0.001, _max - _min);
            ratio = Math.Max(0.0, Math.Min(1.0, ratio));

            dc.DrawRoundedRectangle(ColorUtil.FrozenBrush(_trackColor), null, new Rect(pad, cy - 1.2, trackW, 2.4), 1.2, 1.2);
            double fillW = trackW * ratio;
            if (fillW > 0.5)
            {
                dc.DrawRoundedRectangle(ColorUtil.FrozenBrush(_fillColor), null, new Rect(pad, cy - 1.2, fillW, 2.4), 1.2, 1.2);
            }
            double r = _dragging ? 5.6 : (_hovered ? 4.8 : 4.2);
            dc.DrawEllipse(ColorUtil.FrozenBrush(_thumbColor), null, new Point(pad + fillW, cy), r, r);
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
        private readonly Button _histBackBtn;
        private readonly TextBlock _histBackLabel;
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
        private readonly Button _moreBtn;
        private readonly TextBlock _moreLabel;

        // Zoomable & pannable spread container
        private readonly Grid _bookAreaGrid;
        private readonly Grid _bookStackContainer;
        private readonly ScaleTransform _zoomScaleTf;
        private readonly TranslateTransform _zoomPanTf;
        private readonly StackedPageEdgeCanvas _stackedEdges;
        private readonly Border _bookSheetShadow;
        private readonly Border _bookSheetClip;
        private readonly Grid _bookSheetHost;
        private readonly Grid _spreadGrid;
        private readonly SilkRibbonElement _silkRibbon;
        private readonly DogEarCornerElement _dogEarCorner;
        private readonly DeskLightOverlayElement _deskLightOverlay;
        private readonly OpticalLoupeOverlay _loupeOverlay;
        private readonly StudyAudioEngine _audio;
        private readonly ColumnDefinition _leftCol;
        private readonly ColumnDefinition _rightCol;
        private readonly PageSurfaceElement _leftSurface;
        private readonly PageSurfaceElement _rightSurface;
        private readonly Border _centerCrease;

        // Bottom bar + clickable jump-to-page + quiet status pill
        private readonly Grid _bottomBar;
        private readonly MinimalProgressBar _progressBar;
        private readonly Button _progressBtn;
        private readonly TextBlock _progressLabel;
        private readonly TextBlock _readStatsLabel;

        // Quiet floating scale / toast pill
        private readonly Border _toastPill;
        private readonly TextBlock _toastLabel;
        private readonly Button _toastResetBtn;
        private readonly DispatcherTimer _toastTimer;

        // Inline Jump-to-Page popover
        private readonly Border _jumpBackdrop;
        private readonly Border _jumpPopover;
        private readonly TextBox _jumpPageBox;
        private readonly TextBlock _jumpHintLabel;

        // Opaque 10px Minimalist Aa Popover (3 Mood Presets + Core Controls + Collapsible Fine Tuning)
        private readonly Border _popoverBackdrop;
        private readonly Border _aaPopover;
        private readonly Border _presetTrack;
        private readonly Button _preset1Btn;
        private readonly Button _preset2Btn;
        private readonly Button _preset3Btn;
        private readonly TextBlock _profileBadge;
        private readonly StackPanel _fontSizeCoreHost;
        private readonly Border _deskLightTrack;
        private readonly Button[] _deskLightBtns;
        private readonly Border _audioTrack;
        private readonly Button[] _audioBtns;
        private readonly Button _advancedToggleBtn;
        private readonly StackPanel _advancedPanel;
        private bool _advancedExpanded;
        private readonly Border _dirTrack;
        private readonly Button _layoutVerticalBtn;
        private readonly Button _layoutHorizontalBtn;
        private readonly Border _pageModeTrack;
        private readonly Button _dualPageBtn;
        private readonly Button _singlePageBtn;
        private readonly Button _swatchWhiteBtn;
        private readonly Button _swatchWarmBtn;
        private readonly Button _swatchSageBtn;
        private readonly Button _swatchNightBtn;

        // Adaptive Font Size section (reflowable) vs HD Page Zoom section (PDF/CBZ/scanned EPUB)
        private readonly StackPanel _reflowControlsHost;
        private readonly Border _sizeTrack;
        private readonly Button _fontDecBtn;
        private readonly TextBlock _fontSizeLabel;
        private readonly Button _fontIncBtn;
        private readonly WashiSlider _fontSlider;
        private readonly Border _lineTrack;
        private readonly Button _lineTightBtn;
        private readonly Button _lineMedBtn;
        private readonly Button _lineWideBtn;
        private readonly Border _marginTrack;
        private readonly Button _marginWideBtn;
        private readonly Button _marginStdBtn;
        private readonly Button _marginBunkoBtn;
        private readonly Border _fontTrack;
        private readonly Button _fontSerifBtn;
        private readonly Button _fontSansBtn;
        private readonly Button _fontKaiBtn;
        private readonly Button _fontFangBtn;
        private readonly ComboBox _systemFontCombo;
        private readonly Border _weightTrack;
        private readonly Button _weightNormBtn;
        private readonly Button _weightBoldBtn;
        private readonly Border _scriptTrack;
        private readonly Button _scriptOrigBtn;
        private readonly Button _scriptSimpBtn;
        private readonly Button _scriptTradBtn;

        // Universal / Image-book Zoom section inside Aa
        private readonly StackPanel _zoomControlsHost;
        private readonly TextBlock _zoomCaption;
        private readonly Border _zoomTrack;
        private readonly Button _zoomOutBtn;
        private readonly TextBlock _zoomPctLabel;
        private readonly Button _zoomInBtn;
        private readonly WashiSlider _zoomSlider;
        private readonly Border _zoomPresetTrack;
        private readonly Button _zoomFitBtn;
        private readonly Button _zoom140Btn;
        private readonly Button _zoom200Btn;
        private readonly Border _darkInvertRow;
        private readonly Border _darkInvertTrack;
        private readonly Button _darkInvertOnBtn;
        private readonly Button _darkInvertOffBtn;

        // More utilities popover (TTS, Auto-Turn, Jump, Export, Shortcuts)
        private readonly Border _moreBackdrop;
        private readonly Border _morePopover;
        private readonly StackPanel _moreItemsHost;

        // Floating TTS Read-Aloud & Auto-Turn Micro-Bar
        private readonly Border _assistBar;
        private readonly StackPanel _assistBarContent;

        // Opaque TOC + Bookmarks + Notes Drawer (3 tabs + TOC live filter!)
        private readonly Border _tocBackdrop;
        private readonly Border _tocDrawer;
        private readonly Border _drawerTabTrack;
        private readonly Button _tabTocBtn;
        private readonly Button _tabBookmarksBtn;
        private readonly Button _tabNotesBtn;
        private readonly TextBox _tocFilterBox;
        private readonly Button _exportNotesBtn;
        private readonly ScrollViewer _tocScroll;
        private readonly StackPanel _tocItemsHost;
        private int _drawerTabIndex; // 0 = TOC, 1 = Bookmarks, 2 = Notes

        // In-Book Full-Text Search Panel (Ctrl+F)
        private readonly Border _searchBackdrop;
        private readonly Border _searchPopover;
        private readonly TextBox _searchBox;
        private readonly TextBlock _searchCountLabel;
        private readonly StackPanel _searchResultsHost;

        // Floating Text Selection Action Bar & Inline Note Sheet
        private readonly Border _selectionBar;
        private readonly Border _noteBackdrop;
        private readonly Border _noteSheet;
        private readonly TextBlock _noteQuotePreview;
        private readonly TextBox _noteInputBox;
        private readonly Button _noteDeleteBtn;
        private readonly Button _noteSaveBtn;
        private HighlightEntry _editingHighlight;
        private int _pendingNoteColor;

        // Shortcuts Help Card (? / F1)
        private readonly Border _helpBackdrop;
        private readonly Border _helpCard;

        // Zero-Spoiler Term & Character Recall Popover (绝不剧透 · 已读回溯索引)
        private readonly Border _recallBackdrop;
        private readonly Border _recallPopover;
        private readonly TextBox _recallBox;
        private readonly Button _recallGoBtn;
        private readonly Border _recallShieldBadge;
        private readonly TextBlock _recallShieldLabel;
        private readonly StackPanel _recallResultsHost;

        // Full-Book Color Insert & Plates Gallery (全书彩插画廊, G)
        private readonly Grid _galleryOverlay;
        private readonly TextBlock _galleryTitle;
        private readonly TextBlock _gallerySubtitle;
        private readonly WrapPanel _galleryWrap;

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
        private readonly DispatcherTimer _zoomRedrawTimer;
        private readonly DispatcherTimer _readClockTimer;
        private readonly DispatcherTimer _autoTurnTimer;
        private readonly NativeTtsEngine _tts;
        private bool _chromeDimmed;

        // Book & Typography state
        private BookItem _bookItem;
        private ParsedEpub _parsedEpub;
        private PaginatedBook _paginated;
        private ReaderTheme _theme;
        private int _fontIndex;
        private double _fontSize;
        private double _lineHeightScale;
        private int _marginLevel;
        private bool _boldText;
        private string _customFontFamily;
        private int _scriptMode;
        private bool _darkInvertFixed;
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
        private bool _updatingFontCombo;

        // Zoom & Pan state
        private double _zoomScale;
        private double _panX;
        private double _panY;
        private bool _isPanning;
        private bool _panMoved;
        private Point _panStartPt;
        private Point _panStartOrigin;

        // Text Selection & Search Highlight state
        private bool _isSelectingText;
        private bool _selectionMoved;
        private Point _selMouseDownPt;
        private bool _hasSelection;
        private ReadingAnchor _selStart;
        private ReadingAnchor _selEnd;
        private string _activeSearchQuery;

        // Navigation History Stack (Alt+Left / Alt+Right)
        private readonly List<int> _navBackStack = new List<int>();
        private readonly List<int> _navForwardStack = new List<int>();

        // Auto-turn, TTS, Desk Light, Study Audio & Loupe state
        private bool _ttsSessionActive;
        private bool _autoTurnActive;
        private int _autoTurnSeconds;
        private int _deskLightMode;
        private int _ambientSoundMode;
        private bool _loupeActive;
        private bool _applyingBookProfile;
        private ReaderTheme _globalTheme;
        private double _globalFontSize;
        private double _globalLineHeight;
        private int _globalMarginLevel;
        private bool _globalVertical;
        private bool _globalDarkInvert;

        public event Action CloseRequested;
        public event Action<PageFlipRequest> PageFlipRequested;
        public event Action InterruptFlipRequested;
        public event Action<BookItem, int, double, ReadingAnchor> ProgressChanged;
        public event Action<BookItem> BookmarksChanged;
        public event Action<BookItem> HighlightsChanged;
        public event Action<BookItem> ReadTimeUpdated;
        public event Action<BookItem> BookProfileChanged;
        public event Action<BookItem, HighlightEntry> PostcardRequested;
        public event Action<ReaderTheme, double, int, bool> SettingsChanged;
        public event Action<LibraryState> ExtendedSettingsChanged;
        public event Action FullscreenToggleRequested;

        public bool IsVerticalLayout { get { return _isVertical; } }
        public bool IsSinglePageActive { get { return _effectiveSinglePage; } }
        public double CurrentFontSize { get { return _fontSize; } }
        public double CurrentZoomScale { get { return _zoomScale; } }
        public int TotalPages { get { return _paginated != null ? _paginated.Pages.Count : 0; } }

        public bool IsOverlayOpen
        {
            get
            {
                return _lightboxOverlay.Visibility == Visibility.Visible
                    || _galleryOverlay.Visibility == Visibility.Visible
                    || _recallPopover.Visibility == Visibility.Visible
                    || _searchPopover.Visibility == Visibility.Visible
                    || _tocDrawer.Visibility == Visibility.Visible
                    || _aaPopover.Visibility == Visibility.Visible
                    || _morePopover.Visibility == Visibility.Visible
                    || _jumpPopover.Visibility == Visibility.Visible
                    || _noteSheet.Visibility == Visibility.Visible
                    || _helpCard.Visibility == Visibility.Visible;
            }
        }

        public ReaderView()
        {
            _theme = ReaderTheme.PaperWhite;
            _fontIndex = 0;
            _fontSize = 17.5;
            _lineHeightScale = 1.85;
            _marginLevel = 1;
            _boldText = false;
            _customFontFamily = string.Empty;
            _scriptMode = 0;
            _darkInvertFixed = true;
            _isVertical = true;
            _zoomScale = 1.0;
            _autoTurnSeconds = 12;
            _deskLightMode = 0;
            _ambientSoundMode = 0;
            _globalTheme = _theme;
            _globalFontSize = _fontSize;
            _globalLineHeight = _lineHeightScale;
            _globalMarginLevel = _marginLevel;
            _globalVertical = _isVertical;
            _globalDarkInvert = _darkInvertFixed;

            Visibility = Visibility.Collapsed;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            _audio = new StudyAudioEngine();
            _tts = new NativeTtsEngine();
            _tts.UtteranceCompleted += OnTtsUtteranceCompleted;

            RowDefinitions.Add(new RowDefinition { Height = new GridLength(48) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) });

            _grainOverlay = new Border { IsHitTestVisible = false };
            Grid.SetRowSpan(_grainOverlay, 3);
            Children.Add(_grainOverlay);

            // 1. Unified 48px Top Bar (merged directly into WindowChrome)
            _topBar = new Grid { Margin = new Thickness(22, 0, 144, 0) };
            _topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel leftNav = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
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
            leftNav.Children.Add(_backBtn);

            _histBackLabel = new TextBlock
            {
                Text = "↩ 返回原位",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            _histBackBtn = CreateGhostSquareButton(_histBackLabel);
            _histBackBtn.Height = 26;
            _histBackBtn.Padding = new Thickness(8, 0, 8, 0);
            _histBackBtn.Margin = new Thickness(6, 0, 0, 0);
            _histBackBtn.ToolTip = "返回跳转前的位置 (Alt+←)";
            _histBackBtn.Visibility = Visibility.Collapsed;
            WindowChrome.SetIsHitTestVisibleInChrome(_histBackBtn, true);
            _histBackBtn.Click += delegate { NavigateHistoryBack(); };
            leftNav.Children.Add(_histBackBtn);

            Grid.SetColumn(leftNav, 0);
            _topBar.Children.Add(leftNav);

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

            // Refined 6px hairline tool cluster: Bookmark | Search | TOC/Notes | Aa | More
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
                bool show = _searchPopover.Visibility != Visibility.Visible;
                ClosePopovers();
                ToggleSearchPopover(show);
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
            _tocBtn.ToolTip = "目录、书签与划线笔记";
            _tocBtn.Height = 24;
            _tocBtn.Padding = new Thickness(8, 0, 8, 0);
            WindowChrome.SetIsHitTestVisibleInChrome(_tocBtn, true);
            _tocBtn.Click += delegate
            {
                bool show = _tocDrawer.Visibility != Visibility.Visible;
                ClosePopovers();
                ToggleToc(show);
            };

            _aaLabel = new TextBlock
            {
                Text = "Aa",
                FontFamily = new FontFamily("Georgia, Noto Serif SC"),
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center
            };
            _aaBtn = CreateGhostSquareButton(_aaLabel);
            _aaBtn.ToolTip = "排版、字号与页面缩放 (Ctrl+滚轮)";
            _aaBtn.Height = 24;
            _aaBtn.Padding = new Thickness(9, 0, 9, 0);
            WindowChrome.SetIsHitTestVisibleInChrome(_aaBtn, true);
            _aaBtn.Click += delegate
            {
                bool show = _aaPopover.Visibility != Visibility.Visible;
                ClosePopovers();
                ToggleAaPopover(show);
            };

            _moreLabel = new TextBlock
            {
                Text = "···",
                FontFamily = new FontFamily("Segoe UI Variable Text"),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            _moreBtn = CreateGhostSquareButton(_moreLabel);
            _moreBtn.ToolTip = "听书朗读、自动翻页、跳页与导出";
            _moreBtn.Height = 24;
            _moreBtn.Padding = new Thickness(7, 0, 7, 0);
            WindowChrome.SetIsHitTestVisibleInChrome(_moreBtn, true);
            _moreBtn.Click += delegate
            {
                bool show = _morePopover.Visibility != Visibility.Visible;
                ClosePopovers();
                ToggleMorePopover(show);
            };

            clusterRow.Children.Add(_bookmarkBtn);
            clusterRow.Children.Add(MakeClusterDivider());
            clusterRow.Children.Add(_searchBtn);
            clusterRow.Children.Add(MakeClusterDivider());
            clusterRow.Children.Add(_tocBtn);
            clusterRow.Children.Add(MakeClusterDivider());
            clusterRow.Children.Add(_aaBtn);
            clusterRow.Children.Add(MakeClusterDivider());
            clusterRow.Children.Add(_moreBtn);
            _toolCluster.Child = clusterRow;
            Grid.SetColumn(_toolCluster, 2);
            _topBar.Children.Add(_toolCluster);

            Grid.SetRow(_topBar, 0);
            Children.Add(_topBar);

            // 2. Zoomable & Pannable Stacked Page-Block Open Book Spread
            _bookAreaGrid = new Grid
            {
                Margin = new Thickness(24, 6, 24, 6),
                ClipToBounds = true,
                Background = Brushes.Transparent
            };

            _zoomScaleTf = new ScaleTransform(1.0, 1.0);
            _zoomPanTf = new TranslateTransform(0.0, 0.0);
            TransformGroup spreadTf = new TransformGroup();
            spreadTf.Children.Add(_zoomScaleTf);
            spreadTf.Children.Add(_zoomPanTf);

            _bookStackContainer = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = spreadTf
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
            WireSurfaceEvents(_leftSurface, true);
            Grid.SetColumn(_leftSurface, 0);
            _spreadGrid.Children.Add(_leftSurface);

            _rightSurface = new PageSurfaceElement { Cursor = Cursors.Hand };
            WireSurfaceEvents(_rightSurface, false);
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

            _bookSheetHost = new Grid { ClipToBounds = true };
            _bookSheetHost.Children.Add(_spreadGrid);

            // Physical woven silk ribbon draped in the center spine gutter
            _silkRibbon = new SilkRibbonElement();
            _bookSheetHost.Children.Add(_silkRibbon);

            // Interactive 3D folded dog-ear corner bookmark on leading outer corner
            _dogEarCorner = new DogEarCornerElement();
            _dogEarCorner.FoldToggleRequested += delegate { ToggleCurrentBookmark(); };
            _bookSheetHost.Children.Add(_dogEarCorner);

            _bookSheetClip.Child = _bookSheetHost;
            _bookSheetShadow.Child = _bookSheetClip;
            _bookStackContainer.Children.Add(_bookSheetShadow);
            _bookAreaGrid.Children.Add(_bookStackContainer);

            // Precision Optical Reading Loupe (L key) — inspects footnotes/scans at 2.25x without disturbing spread
            _loupeOverlay = new OpticalLoupeOverlay(_spreadGrid);
            _bookAreaGrid.Children.Add(_loupeOverlay);
            _bookAreaGrid.MouseMove += OnBookAreaMouseMove;

            // Floating Quiet Scale / Status Pill (bottom-center of reading stage)
            _toastPill = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 14),
                Padding = new Thickness(12, 5, 12, 5),
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Visibility = Visibility.Collapsed,
                Effect = new DropShadowEffect { Color = Color.FromRgb(20, 16, 12), BlurRadius = 16, ShadowDepth = 4, Opacity = 0.12 }
            };
            StackPanel toastRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _toastLabel = new TextBlock
            {
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11.8,
                VerticalAlignment = VerticalAlignment.Center
            };
            TextBlock toastResetText = new TextBlock
            {
                Text = "复原 100%",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11.2
            };
            _toastResetBtn = CreateGhostSquareButton(toastResetText);
            _toastResetBtn.Tag = toastResetText;
            _toastResetBtn.Padding = new Thickness(6, 1, 6, 1);
            _toastResetBtn.Margin = new Thickness(8, 0, 0, 0);
            _toastResetBtn.Visibility = Visibility.Collapsed;
            _toastResetBtn.Click += delegate { ResetZoomAndPan(true); };
            toastRow.Children.Add(_toastLabel);
            toastRow.Children.Add(_toastResetBtn);
            _toastPill.Child = toastRow;
            _bookAreaGrid.Children.Add(_toastPill);

            // Floating TTS / Auto-Turn Assist Micro-Bar
            _assistBar = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 14),
                Padding = new Thickness(12, 6, 12, 6),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Visibility = Visibility.Collapsed,
                Effect = new DropShadowEffect { Color = Color.FromRgb(20, 16, 12), BlurRadius = 20, ShadowDepth = 5, Opacity = 0.14 }
            };
            _assistBarContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _assistBar.Child = _assistBarContent;
            _bookAreaGrid.Children.Add(_assistBar);

            // Floating Text Selection Washi Action Bar
            _selectionBar = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Padding = new Thickness(6, 4, 6, 4),
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Visibility = Visibility.Collapsed,
                Effect = new DropShadowEffect { Color = Color.FromRgb(20, 16, 12), BlurRadius = 18, ShadowDepth = 4, Opacity = 0.16 }
            };
            BuildSelectionBarContent();
            _bookAreaGrid.Children.Add(_selectionBar);

            Grid.SetRow(_bookAreaGrid, 1);
            Children.Add(_bookAreaGrid);

            // Subtle architectural desk ambient lighting overlay (晨窗斜光 / 黄昏暖阳 / 雨夜台灯)
            _deskLightOverlay = new DeskLightOverlayElement();
            Grid.SetRowSpan(_deskLightOverlay, 3);
            Children.Add(_deskLightOverlay);

            // 3. Auto-Hiding Hairline Bottom Scrubber + Clickable Jump-to-Page + Reading Stats
            _bottomBar = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 4)
            };
            _bottomBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _bottomBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _bottomBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _progressBar = new MinimalProgressBar
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 14, 0)
            };
            _progressBar.SeekRequested += OnProgressBarSeek;
            Grid.SetColumn(_progressBar, 0);
            _bottomBar.Children.Add(_progressBar);

            _progressLabel = new TextBlock
            {
                FontFamily = new FontFamily("Georgia, Segoe UI Variable Text"),
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.78
            };
            _progressBtn = CreateGhostSquareButton(_progressLabel);
            _progressBtn.Padding = new Thickness(6, 2, 6, 2);
            _progressBtn.ToolTip = "点击输入页码直达 (Ctrl+G)";
            _progressBtn.Click += delegate { ToggleJumpPopover(_jumpPopover.Visibility != Visibility.Visible); };
            Grid.SetColumn(_progressBtn, 1);
            _bottomBar.Children.Add(_progressBtn);

            _readStatsLabel = new TextBlock
            {
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 10.8,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0),
                Opacity = 0.55
            };
            Grid.SetColumn(_readStatsLabel, 2);
            _bottomBar.Children.Add(_readStatsLabel);

            Grid.SetRow(_bottomBar, 2);
            Children.Add(_bottomBar);

            // 4. Opaque 10px Minimalist Aa Popover (3 Mood Presets + Core Controls + Collapsible Fine Tuning)
            _popoverBackdrop = new Border { Background = Brushes.Transparent, Visibility = Visibility.Collapsed };
            _popoverBackdrop.MouseLeftButtonDown += delegate { ToggleAaPopover(false); };
            Grid.SetRowSpan(_popoverBackdrop, 3);
            Children.Add(_popoverBackdrop);

            _aaPopover = new Border
            {
                Width = 304,
                MaxHeight = 690,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 48, 144, 0),
                Padding = new Thickness(15, 13, 15, 12),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Visibility = Visibility.Collapsed,
                Effect = new DropShadowEffect { Color = Color.FromRgb(20, 16, 12), BlurRadius = 28, ShadowDepth = 8, Direction = 270, Opacity = 0.16 }
            };
            ScrollViewer aaScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            StackPanel popStack = new StackPanel();

            // 4a. 3 Curated Reading Mood Presets (replaces bloated multi-row controls!)
            DockPanel presetHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            _profileBadge = new TextBlock
            {
                Text = "一书一境",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 10.2,
                Opacity = 0.65,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(_profileBadge, Dock.Right);
            presetHdr.Children.Add(_profileBadge);
            presetHdr.Children.Add(MakeSectionCaption("阅读意境"));
            popStack.Children.Add(presetHdr);

            _presetTrack = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(3), Margin = new Thickness(0, 0, 0, 11) };
            Grid preGrid = MakeEqualGrid(3);
            _preset1Btn = CreateTrackSegment("文库竖读", "Noto Serif SC");
            _preset1Btn.FontSize = 11.4;
            _preset1Btn.Click += delegate { ApplyReadingPreset(0); };
            Grid.SetColumn(_preset1Btn, 0);
            preGrid.Children.Add(_preset1Btn);
            _preset2Btn = CreateTrackSegment("思辨精读", "Segoe UI Variable Text, Noto Sans SC");
            _preset2Btn.FontSize = 11.4;
            _preset2Btn.Click += delegate { ApplyReadingPreset(1); };
            Grid.SetColumn(_preset2Btn, 1);
            preGrid.Children.Add(_preset2Btn);
            _preset3Btn = CreateTrackSegment("深夜静读", "Segoe UI Variable Text, Noto Sans SC");
            _preset3Btn.FontSize = 11.4;
            _preset3Btn.Click += delegate { ApplyReadingPreset(2); };
            Grid.SetColumn(_preset3Btn, 2);
            preGrid.Children.Add(_preset3Btn);
            _presetTrack.Child = preGrid;
            popStack.Children.Add(_presetTrack);

            // 4b. 4 Washi Mineral Paper Swatches
            popStack.Children.Add(MakeSectionCaption("阅读纸色"));
            StackPanel swatchRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 7, 0, 11)
            };
            _swatchWhiteBtn = CreateConcentricSwatch(Color.FromRgb(251, 249, 244), "宣白");
            _swatchWhiteBtn.Click += delegate { SetReaderTheme(ReaderTheme.PaperWhite, true); };
            _swatchWarmBtn = CreateConcentricSwatch(Color.FromRgb(242, 234, 223), "暖米");
            _swatchWarmBtn.Margin = new Thickness(12, 0, 0, 0);
            _swatchWarmBtn.Click += delegate { SetReaderTheme(ReaderTheme.WarmBunko, true); };
            _swatchSageBtn = CreateConcentricSwatch(Color.FromRgb(229, 236, 228), "青瓷护眼");
            _swatchSageBtn.Margin = new Thickness(12, 0, 0, 0);
            _swatchSageBtn.Click += delegate { SetReaderTheme(ReaderTheme.SageMist, true); };
            _swatchNightBtn = CreateConcentricSwatch(Color.FromRgb(29, 31, 36), "墨夜");
            _swatchNightBtn.Margin = new Thickness(12, 0, 0, 0);
            _swatchNightBtn.Click += delegate { SetReaderTheme(ReaderTheme.QuietNight, true); };
            swatchRow.Children.Add(_swatchWhiteBtn);
            swatchRow.Children.Add(_swatchWarmBtn);
            swatchRow.Children.Add(_swatchSageBtn);
            swatchRow.Children.Add(_swatchNightBtn);
            popStack.Children.Add(swatchRow);

            // 4c. Core Font Size Track (always visible on text books)
            _fontSizeCoreHost = new StackPanel();
            _fontSizeCoreHost.Children.Add(MakeSectionCaption("字号（Ctrl + 滚轮快捷缩放）"));
            _sizeTrack = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(3), Margin = new Thickness(0, 6, 0, 4) };
            Grid sizeGrid = new Grid();
            sizeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sizeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
            sizeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _fontDecBtn = CreateTrackSegment("A−", "Georgia");
            _fontDecBtn.Click += delegate { AdjustFontSize(-1.5); };
            Grid.SetColumn(_fontDecBtn, 0);
            sizeGrid.Children.Add(_fontDecBtn);
            _fontSizeLabel = new TextBlock
            {
                Text = "17.5 pt",
                FontFamily = new FontFamily("Georgia, Segoe UI Variable Text"),
                FontSize = 12.0,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_fontSizeLabel, 1);
            sizeGrid.Children.Add(_fontSizeLabel);
            _fontIncBtn = CreateTrackSegment("A+", "Georgia");
            _fontIncBtn.Click += delegate { AdjustFontSize(1.5); };
            Grid.SetColumn(_fontIncBtn, 2);
            sizeGrid.Children.Add(_fontIncBtn);
            _sizeTrack.Child = sizeGrid;
            _fontSizeCoreHost.Children.Add(_sizeTrack);

            _fontSlider = new WashiSlider(12.0, 36.0, _fontSize) { Margin = new Thickness(2, 0, 2, 10) };
            _fontSlider.ValueChanged += delegate(double v)
            {
                _fontSizeLabel.Text = string.Format("{0:0.#} pt", Math.Round(v * 2.0) / 2.0);
            };
            _fontSlider.DragCompleted += delegate(double v)
            {
                SetFontSize(Math.Round(v * 2.0) / 2.0, true);
            };
            _fontSizeCoreHost.Children.Add(_fontSlider);
            popStack.Children.Add(_fontSizeCoreHost);

            // 4d. Universal HD Page Zoom Section (primary on PDF/CBZ/scanned books, revealed under Expand on text books)
            _zoomControlsHost = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            _zoomCaption = MakeSectionCaption("页面高清缩放（拖拽平移 · Ctrl+0 复原）");
            _zoomControlsHost.Children.Add(_zoomCaption);
            _zoomTrack = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(3), Margin = new Thickness(0, 6, 0, 4) };
            Grid zGrid = new Grid();
            zGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            zGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
            zGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _zoomOutBtn = CreateTrackSegment("−", "Georgia");
            _zoomOutBtn.Click += delegate { AdjustZoom(-0.20, true); };
            Grid.SetColumn(_zoomOutBtn, 0);
            zGrid.Children.Add(_zoomOutBtn);
            _zoomPctLabel = new TextBlock
            {
                Text = "100%",
                FontFamily = new FontFamily("Georgia, Segoe UI Variable Text"),
                FontSize = 12.0,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_zoomPctLabel, 1);
            zGrid.Children.Add(_zoomPctLabel);
            _zoomInBtn = CreateTrackSegment("+", "Georgia");
            _zoomInBtn.Click += delegate { AdjustZoom(0.20, true); };
            Grid.SetColumn(_zoomInBtn, 2);
            zGrid.Children.Add(_zoomInBtn);
            _zoomTrack.Child = zGrid;
            _zoomControlsHost.Children.Add(_zoomTrack);

            _zoomSlider = new WashiSlider(0.80, 3.00, 1.0) { Margin = new Thickness(2, 0, 2, 6) };
            _zoomSlider.ValueChanged += delegate(double v) { SetZoomScale(v, false); };
            _zoomSlider.DragCompleted += delegate(double v) { SetZoomScale(v, true); };
            _zoomControlsHost.Children.Add(_zoomSlider);

            _zoomPresetTrack = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(2), Margin = new Thickness(0, 0, 0, 8) };
            Grid zpGrid = MakeEqualGrid(3);
            _zoomFitBtn = CreateTrackSegment("适合 100%", "Segoe UI Variable Text, Noto Sans SC");
            _zoomFitBtn.Height = 25;
            _zoomFitBtn.FontSize = 11;
            _zoomFitBtn.Click += delegate { ResetZoomAndPan(true); };
            Grid.SetColumn(_zoomFitBtn, 0);
            zpGrid.Children.Add(_zoomFitBtn);
            _zoom140Btn = CreateTrackSegment("放大 145%", "Segoe UI Variable Text, Noto Sans SC");
            _zoom140Btn.Height = 25;
            _zoom140Btn.FontSize = 11;
            _zoom140Btn.Click += delegate { SetZoomScale(1.45, true); };
            Grid.SetColumn(_zoom140Btn, 1);
            zpGrid.Children.Add(_zoom140Btn);
            _zoom200Btn = CreateTrackSegment("细节 200%", "Segoe UI Variable Text, Noto Sans SC");
            _zoom200Btn.Height = 25;
            _zoom200Btn.FontSize = 11;
            _zoom200Btn.Click += delegate { SetZoomScale(2.00, true); };
            Grid.SetColumn(_zoom200Btn, 2);
            zpGrid.Children.Add(_zoom200Btn);
            _zoomPresetTrack.Child = zpGrid;
            _zoomControlsHost.Children.Add(_zoomPresetTrack);

            _darkInvertRow = new Border { Margin = new Thickness(0, 2, 0, 0) };
            StackPanel invStack = new StackPanel();
            invStack.Children.Add(MakeSectionCaption("墨夜扫描/PDF 护眼反色"));
            _darkInvertTrack = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(2), Margin = new Thickness(0, 5, 0, 0) };
            Grid invGrid = MakeEqualGrid(2);
            _darkInvertOnBtn = CreateTrackSegment("护眼反色", "Segoe UI Variable Text, Noto Sans SC");
            _darkInvertOnBtn.Height = 25;
            _darkInvertOnBtn.FontSize = 11.2;
            _darkInvertOnBtn.Click += delegate { SetDarkInvertFixed(true); };
            Grid.SetColumn(_darkInvertOnBtn, 0);
            invGrid.Children.Add(_darkInvertOnBtn);
            _darkInvertOffBtn = CreateTrackSegment("保持原图", "Segoe UI Variable Text, Noto Sans SC");
            _darkInvertOffBtn.Height = 25;
            _darkInvertOffBtn.FontSize = 11.2;
            _darkInvertOffBtn.Click += delegate { SetDarkInvertFixed(false); };
            Grid.SetColumn(_darkInvertOffBtn, 1);
            invGrid.Children.Add(_darkInvertOffBtn);
            _darkInvertTrack.Child = invGrid;
            invStack.Children.Add(_darkInvertTrack);
            _darkInvertRow.Child = invStack;
            _zoomControlsHost.Children.Add(_darkInvertRow);
            popStack.Children.Add(_zoomControlsHost);

            // 4e. Desk Ambient Light & Study Audio Micro-Strips (Signature Tactile Craft)
            popStack.Children.Add(MakeSectionCaption("案头光影"));
            _deskLightTrack = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(2), Margin = new Thickness(0, 5, 0, 9) };
            Grid dlGrid = MakeEqualGrid(4);
            string[] lightNames = new[] { "无", "晨窗", "暖阳", "台灯" };
            _deskLightBtns = new Button[4];
            for (int li = 0; li < 4; li++)
            {
                int captured = li;
                Button b = CreateTrackSegment(lightNames[li], "Segoe UI Variable Text, Noto Sans SC");
                b.Height = 24;
                b.FontSize = 11;
                b.Click += delegate { SetDeskLightMode(captured); };
                Grid.SetColumn(b, li);
                dlGrid.Children.Add(b);
                _deskLightBtns[li] = b;
            }
            _deskLightTrack.Child = dlGrid;
            popStack.Children.Add(_deskLightTrack);

            popStack.Children.Add(MakeSectionCaption("书斋声境（零依赖原生合成）"));
            _audioTrack = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(2), Margin = new Thickness(0, 5, 0, 10) };
            Grid auGrid = MakeEqualGrid(4);
            string[] audioNames = new[] { "静音", "纸声", "细雨", "书斋" };
            _audioBtns = new Button[4];
            for (int ai = 0; ai < 4; ai++)
            {
                int captured = ai;
                Button b = CreateTrackSegment(audioNames[ai], "Segoe UI Variable Text, Noto Sans SC");
                b.Height = 24;
                b.FontSize = 11;
                b.Click += delegate { SetAmbientSoundMode(captured); };
                Grid.SetColumn(b, ai);
                auGrid.Children.Add(b);
                _audioBtns[ai] = b;
            }
            _audioTrack.Child = auGrid;
            popStack.Children.Add(_audioTrack);

            // 4f. Collapsible Fine Typography Drawer ("展开排版精调 ▾")
            _advancedToggleBtn = CreateGhostSquareButton(new TextBlock
            {
                Text = "展开排版精调 ▾",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11.4,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            _advancedToggleBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            _advancedToggleBtn.Height = 28;
            _advancedToggleBtn.BorderThickness = new Thickness(1);
            _advancedToggleBtn.Margin = new Thickness(0, 2, 0, 2);
            _advancedToggleBtn.Click += delegate
            {
                _advancedExpanded = !_advancedExpanded;
                AdaptAaPanelForBookType();
                ApplyThemeColors();
            };
            popStack.Children.Add(_advancedToggleBtn);

            _advancedPanel = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 10, 0, 0) };

            // Direction & Page Mode inside collapsible fine-tuning
            _advancedPanel.Children.Add(MakeSectionCaption("版式方向"));
            _dirTrack = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(3), Margin = new Thickness(0, 5, 0, 9) };
            Grid dirGrid = MakeEqualGrid(2);
            _layoutVerticalBtn = CreateTrackSegment("日系竖排", "Noto Serif SC");
            _layoutVerticalBtn.Click += delegate { SetVerticalLayout(true); };
            Grid.SetColumn(_layoutVerticalBtn, 0);
            dirGrid.Children.Add(_layoutVerticalBtn);
            _layoutHorizontalBtn = CreateTrackSegment("现代横排", "Segoe UI Variable Text, Noto Sans SC");
            _layoutHorizontalBtn.Click += delegate { SetVerticalLayout(false); };
            Grid.SetColumn(_layoutHorizontalBtn, 1);
            dirGrid.Children.Add(_layoutHorizontalBtn);
            _dirTrack.Child = dirGrid;
            _advancedPanel.Children.Add(_dirTrack);

            _advancedPanel.Children.Add(MakeSectionCaption("页面排布"));
            _pageModeTrack = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(3), Margin = new Thickness(0, 5, 0, 9) };
            Grid pmGrid = MakeEqualGrid(2);
            _dualPageBtn = CreateTrackSegment("双页对开", "Segoe UI Variable Text, Noto Sans SC");
            _dualPageBtn.Click += delegate { SetSinglePageMode(false); };
            Grid.SetColumn(_dualPageBtn, 0);
            pmGrid.Children.Add(_dualPageBtn);
            _singlePageBtn = CreateTrackSegment("单页专注", "Segoe UI Variable Text, Noto Sans SC");
            _singlePageBtn.Click += delegate { SetSinglePageMode(true); };
            Grid.SetColumn(_singlePageBtn, 1);
            pmGrid.Children.Add(_singlePageBtn);
            _pageModeTrack.Child = pmGrid;
            _advancedPanel.Children.Add(_pageModeTrack);

            // Reflowable fine typography controls inside collapsible section
            _reflowControlsHost = new StackPanel();

            // Line Spacing + Margins
            Grid spacingRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            spacingRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            spacingRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            spacingRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            StackPanel lineCol = new StackPanel();
            lineCol.Children.Add(MakeSectionCaption("行距 / 栏距"));
            _lineTrack = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(2), Margin = new Thickness(0, 5, 0, 0) };
            Grid lg = MakeEqualGrid(3);
            _lineTightBtn = CreateTrackSegment("紧", "Segoe UI Variable Text, Noto Sans SC");
            _lineTightBtn.Height = 25;
            _lineTightBtn.Click += delegate { SetLineHeightScale(1.50); };
            Grid.SetColumn(_lineTightBtn, 0);
            lg.Children.Add(_lineTightBtn);
            _lineMedBtn = CreateTrackSegment("中", "Segoe UI Variable Text, Noto Sans SC");
            _lineMedBtn.Height = 25;
            _lineMedBtn.Click += delegate { SetLineHeightScale(1.85); };
            Grid.SetColumn(_lineMedBtn, 1);
            lg.Children.Add(_lineMedBtn);
            _lineWideBtn = CreateTrackSegment("宽", "Segoe UI Variable Text, Noto Sans SC");
            _lineWideBtn.Height = 25;
            _lineWideBtn.Click += delegate { SetLineHeightScale(2.20); };
            Grid.SetColumn(_lineWideBtn, 2);
            lg.Children.Add(_lineWideBtn);
            _lineTrack.Child = lg;
            lineCol.Children.Add(_lineTrack);
            Grid.SetColumn(lineCol, 0);
            spacingRow.Children.Add(lineCol);

            StackPanel marginCol = new StackPanel();
            marginCol.Children.Add(MakeSectionCaption("页边距"));
            _marginTrack = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(2), Margin = new Thickness(0, 5, 0, 0) };
            Grid mg = MakeEqualGrid(3);
            _marginWideBtn = CreateTrackSegment("宽版", "Segoe UI Variable Text, Noto Sans SC");
            _marginWideBtn.Height = 25;
            _marginWideBtn.FontSize = 11;
            _marginWideBtn.Click += delegate { SetMarginLevel(0); };
            Grid.SetColumn(_marginWideBtn, 0);
            mg.Children.Add(_marginWideBtn);
            _marginStdBtn = CreateTrackSegment("标准", "Segoe UI Variable Text, Noto Sans SC");
            _marginStdBtn.Height = 25;
            _marginStdBtn.FontSize = 11;
            _marginStdBtn.Click += delegate { SetMarginLevel(1); };
            Grid.SetColumn(_marginStdBtn, 1);
            mg.Children.Add(_marginStdBtn);
            _marginBunkoBtn = CreateTrackSegment("文库", "Segoe UI Variable Text, Noto Sans SC");
            _marginBunkoBtn.Height = 25;
            _marginBunkoBtn.FontSize = 11;
            _marginBunkoBtn.Click += delegate { SetMarginLevel(2); };
            Grid.SetColumn(_marginBunkoBtn, 2);
            mg.Children.Add(_marginBunkoBtn);
            _marginTrack.Child = mg;
            marginCol.Children.Add(_marginTrack);
            Grid.SetColumn(marginCol, 2);
            spacingRow.Children.Add(marginCol);
            _reflowControlsHost.Children.Add(spacingRow);

            // Fonts (4 presets + Installed System Font dropdown)
            _reflowControlsHost.Children.Add(MakeSectionCaption("正文字体"));
            _fontTrack = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(3), Margin = new Thickness(0, 6, 0, 6) };
            Grid fontGrid = MakeEqualGrid(4);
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
            _fontFangBtn = CreateTrackSegment("仿宋", "STFangsong, FangSong");
            _fontFangBtn.Click += delegate { SetFontFamilyIndex(3); };
            Grid.SetColumn(_fontFangBtn, 3);
            fontGrid.Children.Add(_fontFangBtn);
            _fontTrack.Child = fontGrid;
            _reflowControlsHost.Children.Add(_fontTrack);

            _systemFontCombo = new ComboBox
            {
                Height = 27,
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11.5,
                Margin = new Thickness(0, 0, 0, 10),
                ToolTip = "选用本机已安装的任意字体"
            };
            PopulateSystemFontsCombo();
            _systemFontCombo.SelectionChanged += OnSystemFontSelectionChanged;
            _reflowControlsHost.Children.Add(_systemFontCombo);

            // Bold Weight + Simplified/Traditional Chinese
            Grid extraRow = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            extraRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            extraRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            extraRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });

            StackPanel wCol = new StackPanel();
            wCol.Children.Add(MakeSectionCaption("字重"));
            _weightTrack = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(2), Margin = new Thickness(0, 5, 0, 0) };
            Grid wg = MakeEqualGrid(2);
            _weightNormBtn = CreateTrackSegment("常规", "Segoe UI Variable Text, Noto Sans SC");
            _weightNormBtn.Height = 25;
            _weightNormBtn.FontSize = 11;
            _weightNormBtn.Click += delegate { SetBoldText(false); };
            Grid.SetColumn(_weightNormBtn, 0);
            wg.Children.Add(_weightNormBtn);
            _weightBoldBtn = CreateTrackSegment("加粗", "Segoe UI Variable Text, Noto Sans SC");
            _weightBoldBtn.Height = 25;
            _weightBoldBtn.FontSize = 11;
            _weightBoldBtn.Click += delegate { SetBoldText(true); };
            Grid.SetColumn(_weightBoldBtn, 1);
            wg.Children.Add(_weightBoldBtn);
            _weightTrack.Child = wg;
            wCol.Children.Add(_weightTrack);
            Grid.SetColumn(wCol, 0);
            extraRow.Children.Add(wCol);

            StackPanel scCol = new StackPanel();
            scCol.Children.Add(MakeSectionCaption("简繁转换"));
            _scriptTrack = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(2), Margin = new Thickness(0, 5, 0, 0) };
            Grid sg = MakeEqualGrid(3);
            _scriptOrigBtn = CreateTrackSegment("原字", "Segoe UI Variable Text, Noto Sans SC");
            _scriptOrigBtn.Height = 25;
            _scriptOrigBtn.FontSize = 11;
            _scriptOrigBtn.Click += delegate { SetChineseScriptMode(0); };
            Grid.SetColumn(_scriptOrigBtn, 0);
            sg.Children.Add(_scriptOrigBtn);
            _scriptSimpBtn = CreateTrackSegment("简体", "Segoe UI Variable Text, Noto Sans SC");
            _scriptSimpBtn.Height = 25;
            _scriptSimpBtn.FontSize = 11;
            _scriptSimpBtn.Click += delegate { SetChineseScriptMode(1); };
            Grid.SetColumn(_scriptSimpBtn, 1);
            sg.Children.Add(_scriptSimpBtn);
            _scriptTradBtn = CreateTrackSegment("繁體", "Segoe UI Variable Text, Noto Sans SC");
            _scriptTradBtn.Height = 25;
            _scriptTradBtn.FontSize = 11;
            _scriptTradBtn.Click += delegate { SetChineseScriptMode(2); };
            Grid.SetColumn(_scriptTradBtn, 2);
            sg.Children.Add(_scriptTradBtn);
            _scriptTrack.Child = sg;
            scCol.Children.Add(_scriptTrack);
            Grid.SetColumn(scCol, 2);
            extraRow.Children.Add(scCol);
            _reflowControlsHost.Children.Add(extraRow);

            _advancedPanel.Children.Add(_reflowControlsHost);
            popStack.Children.Add(_advancedPanel);

            aaScroll.Content = popStack;
            _aaPopover.Child = aaScroll;
            Grid.SetRowSpan(_aaPopover, 3);
            Children.Add(_aaPopover);

            // 5. Opaque More Utilities Popover (···)
            _moreBackdrop = new Border { Background = Brushes.Transparent, Visibility = Visibility.Collapsed };
            _moreBackdrop.MouseLeftButtonDown += delegate { ToggleMorePopover(false); };
            Grid.SetRowSpan(_moreBackdrop, 3);
            Children.Add(_moreBackdrop);

            _morePopover = new Border
            {
                Width = 224,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 48, 144, 0),
                Padding = new Thickness(8),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Visibility = Visibility.Collapsed,
                Effect = new DropShadowEffect { Color = Color.FromRgb(20, 16, 12), BlurRadius = 24, ShadowDepth = 7, Direction = 270, Opacity = 0.16 }
            };
            _moreItemsHost = new StackPanel();
            _morePopover.Child = _moreItemsHost;
            Grid.SetRowSpan(_morePopover, 3);
            Children.Add(_morePopover);

            // 6. Opaque 3-Tab Drawer: 目录 | 书签 | 笔记 (+ Live TOC Search!)
            _tocBackdrop = new Border { Background = ColorUtil.FrozenBrush(Color.FromArgb(65, 16, 15, 14)), Visibility = Visibility.Collapsed };
            _tocBackdrop.MouseLeftButtonDown += delegate { ToggleToc(false); };
            Grid.SetRowSpan(_tocBackdrop, 3);
            Children.Add(_tocBackdrop);

            _tocDrawer = new Border
            {
                Width = 328,
                HorizontalAlignment = HorizontalAlignment.Left,
                Visibility = Visibility.Collapsed,
                CornerRadius = new CornerRadius(0, 10, 10, 0),
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(18, 18, 14, 18),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 28, ShadowDepth = 6, Opacity = 0.16 }
            };
            DockPanel tocDock = new DockPanel();
            _drawerTabTrack = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(3), Margin = new Thickness(0, 0, 0, 10) };
            Grid tabGrid = MakeEqualGrid(3);
            _tabTocBtn = CreateTrackSegment("目录", "Noto Serif SC");
            _tabTocBtn.Click += delegate { _drawerTabIndex = 0; RefreshDrawerContent(); ApplyThemeColors(); };
            Grid.SetColumn(_tabTocBtn, 0);
            tabGrid.Children.Add(_tabTocBtn);
            _tabBookmarksBtn = CreateTrackSegment("书签", "Noto Serif SC");
            _tabBookmarksBtn.Click += delegate { _drawerTabIndex = 1; RefreshDrawerContent(); ApplyThemeColors(); };
            Grid.SetColumn(_tabBookmarksBtn, 1);
            tabGrid.Children.Add(_tabBookmarksBtn);
            _tabNotesBtn = CreateTrackSegment("笔记", "Noto Serif SC");
            _tabNotesBtn.Click += delegate { _drawerTabIndex = 2; RefreshDrawerContent(); ApplyThemeColors(); };
            Grid.SetColumn(_tabNotesBtn, 2);
            tabGrid.Children.Add(_tabNotesBtn);
            _drawerTabTrack.Child = tabGrid;
            DockPanel.SetDock(_drawerTabTrack, Dock.Top);
            tocDock.Children.Add(_drawerTabTrack);

            Grid tocFilterHost = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            _tocFilterBox = new TextBox
            {
                Height = 30,
                Padding = new Thickness(9, 4, 9, 4),
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 12,
                BorderThickness = new Thickness(1),
                VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = "输入章节关键词筛选目录"
            };
            TextBlock tocFilterPlaceholder = new TextBlock
            {
                Text = "筛选章节目录…",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11.8,
                Foreground = ColorUtil.FrozenBrush(Color.FromArgb(135, 122, 116, 107)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(11, 0, 0, 0),
                IsHitTestVisible = false
            };
            _tocFilterBox.Tag = tocFilterHost;
            _tocFilterBox.TextChanged += delegate
            {
                tocFilterPlaceholder.Visibility = string.IsNullOrEmpty(_tocFilterBox.Text) ? Visibility.Visible : Visibility.Collapsed;
                if (_drawerTabIndex == 0 && _tocDrawer.Visibility == Visibility.Visible) RefreshDrawerContent();
            };
            tocFilterHost.Children.Add(_tocFilterBox);
            tocFilterHost.Children.Add(tocFilterPlaceholder);
            DockPanel.SetDock(tocFilterHost, Dock.Top);
            tocDock.Children.Add(tocFilterHost);

            _exportNotesBtn = CreateGhostSquareButton(new TextBlock
            {
                Text = "导出本书笔记与书签 (.md)",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11.8
            });
            _exportNotesBtn.BorderThickness = new Thickness(1);
            _exportNotesBtn.Height = 30;
            _exportNotesBtn.Margin = new Thickness(0, 0, 0, 10);
            _exportNotesBtn.Visibility = Visibility.Collapsed;
            _exportNotesBtn.Click += delegate { ExportCurrentBookNotes(); };
            DockPanel.SetDock(_exportNotesBtn, Dock.Top);
            tocDock.Children.Add(_exportNotesBtn);

            _tocScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            _tocItemsHost = new StackPanel();
            _tocScroll.Content = _tocItemsHost;
            tocDock.Children.Add(_tocScroll);
            _tocDrawer.Child = tocDock;
            Grid.SetRowSpan(_tocDrawer, 3);
            Children.Add(_tocDrawer);

            // 7. Full-Text Search Popover (Ctrl+F)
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
                Margin = new Thickness(0, 48, 144, 0),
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
                if (ke.Key == Key.Enter) { RunBookSearch(_searchBox.Text); ke.Handled = true; }
                else if (ke.Key == Key.Escape) { ToggleSearchPopover(false); ke.Handled = true; }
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

            // 8. Inline Jump-to-Page Popover (Ctrl+G)
            _jumpBackdrop = new Border { Background = Brushes.Transparent, Visibility = Visibility.Collapsed };
            _jumpBackdrop.MouseLeftButtonDown += delegate { ToggleJumpPopover(false); };
            Grid.SetRowSpan(_jumpBackdrop, 3);
            Children.Add(_jumpBackdrop);

            _jumpPopover = new Border
            {
                Width = 236,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 42),
                Padding = new Thickness(14, 12, 14, 12),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Visibility = Visibility.Collapsed,
                Effect = new DropShadowEffect { Color = Color.FromRgb(20, 16, 12), BlurRadius = 22, ShadowDepth = 6, Opacity = 0.16 }
            };
            StackPanel jumpStack = new StackPanel();
            _jumpHintLabel = new TextBlock
            {
                Text = "跳转至指定页码",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11.2,
                Margin = new Thickness(0, 0, 0, 7)
            };
            Grid jumpInputRow = new Grid();
            jumpInputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            jumpInputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _jumpPageBox = new TextBox
            {
                Height = 30,
                Padding = new Thickness(8, 4, 8, 4),
                FontFamily = new FontFamily("Georgia, Segoe UI Variable Text"),
                FontSize = 13,
                BorderThickness = new Thickness(1),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            _jumpPageBox.KeyDown += delegate(object s, KeyEventArgs ke)
            {
                if (ke.Key == Key.Enter) { ExecuteJumpInput(); ke.Handled = true; }
                else if (ke.Key == Key.Escape) { ToggleJumpPopover(false); ke.Handled = true; }
            };
            Button jumpGoBtn = CreateTrackSegment("前往", "Segoe UI Variable Text, Noto Sans SC");
            jumpGoBtn.Padding = new Thickness(12, 0, 12, 0);
            jumpGoBtn.Margin = new Thickness(6, 0, 0, 0);
            jumpGoBtn.Click += delegate { ExecuteJumpInput(); };
            Grid.SetColumn(_jumpPageBox, 0);
            Grid.SetColumn(jumpGoBtn, 1);
            jumpInputRow.Children.Add(_jumpPageBox);
            jumpInputRow.Children.Add(jumpGoBtn);
            jumpStack.Children.Add(_jumpHintLabel);
            jumpStack.Children.Add(jumpInputRow);
            _jumpPopover.Child = jumpStack;
            Grid.SetRowSpan(_jumpPopover, 3);
            Children.Add(_jumpPopover);

            // 9. Inline Highlight Note Sheet (Washi Card)
            _noteBackdrop = new Border { Background = ColorUtil.FrozenBrush(Color.FromArgb(72, 16, 15, 14)), Visibility = Visibility.Collapsed };
            _noteBackdrop.MouseLeftButtonDown += delegate { CloseNoteSheet(); };
            Grid.SetRowSpan(_noteBackdrop, 3);
            Children.Add(_noteBackdrop);

            _noteSheet = new Border
            {
                Width = 390,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(20, 18, 20, 18),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Visibility = Visibility.Collapsed,
                Effect = new DropShadowEffect { Color = Color.FromRgb(18, 16, 14), BlurRadius = 32, ShadowDepth = 10, Opacity = 0.20 }
            };
            StackPanel noteStack = new StackPanel();
            noteStack.Children.Add(new TextBlock
            {
                Text = "摘录与批注",
                FontFamily = new FontFamily("Noto Serif SC"),
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 10)
            });
            _noteQuotePreview = new TextBlock
            {
                FontFamily = new FontFamily("Noto Serif SC, STSong"),
                FontSize = 12.6,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 76,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Opacity = 0.78,
                Margin = new Thickness(0, 0, 0, 10)
            };
            _noteInputBox = new TextBox
            {
                Height = 84,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                Padding = new Thickness(10, 8, 10, 8),
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 12.6,
                BorderThickness = new Thickness(1),
                VerticalContentAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 0, 0, 12)
            };
            DockPanel noteBtnRow = new DockPanel();
            _noteDeleteBtn = CreateGhostSquareButton(new TextBlock { Text = "移除划线", FontSize = 12, Foreground = ColorUtil.FrozenBrush(Color.FromRgb(158, 90, 60)) });
            _noteDeleteBtn.Padding = new Thickness(8, 5, 8, 5);
            _noteDeleteBtn.Click += delegate { DeleteEditingHighlight(); };
            DockPanel.SetDock(_noteDeleteBtn, Dock.Left);
            noteBtnRow.Children.Add(_noteDeleteBtn);

            StackPanel noteRightBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button noteCancelBtn = CreateGhostSquareButton(new TextBlock { Text = "取消", FontSize = 12 });
            noteCancelBtn.Padding = new Thickness(12, 5, 12, 5);
            noteCancelBtn.Margin = new Thickness(0, 0, 6, 0);
            noteCancelBtn.Click += delegate { CloseNoteSheet(); };
            _noteSaveBtn = CreateTrackSegment("保存批注", "Segoe UI Variable Text, Noto Sans SC");
            _noteSaveBtn.Padding = new Thickness(14, 0, 14, 0);
            _noteSaveBtn.Height = 30;
            _noteSaveBtn.Click += delegate { SaveNoteSheet(); };
            noteRightBtns.Children.Add(noteCancelBtn);
            noteRightBtns.Children.Add(_noteSaveBtn);
            noteBtnRow.Children.Add(noteRightBtns);

            noteStack.Children.Add(_noteQuotePreview);
            noteStack.Children.Add(_noteInputBox);
            noteStack.Children.Add(noteBtnRow);
            _noteSheet.Child = noteStack;
            Grid.SetRowSpan(_noteSheet, 3);
            Children.Add(_noteSheet);

            // 10. Keyboard Shortcuts Help Card (? / F1)
            _helpBackdrop = new Border { Background = ColorUtil.FrozenBrush(Color.FromArgb(72, 16, 15, 14)), Visibility = Visibility.Collapsed };
            _helpBackdrop.MouseLeftButtonDown += delegate { ToggleHelpCard(false); };
            Grid.SetRowSpan(_helpBackdrop, 3);
            Children.Add(_helpBackdrop);

            _helpCard = new Border
            {
                Width = 440,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(22, 18, 22, 18),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Visibility = Visibility.Collapsed,
                Effect = new DropShadowEffect { Color = Color.FromRgb(18, 16, 14), BlurRadius = 32, ShadowDepth = 10, Opacity = 0.20 }
            };
            BuildHelpCardContent();
            Grid.SetRowSpan(_helpCard, 3);
            Children.Add(_helpCard);

            // 10b. Zero-Spoiler Term & Character Recall Card (绝不剧透 · 已读回溯索引, Ctrl+Shift+R)
            _recallBackdrop = new Border { Background = ColorUtil.FrozenBrush(Color.FromArgb(62, 16, 15, 14)), Visibility = Visibility.Collapsed };
            _recallBackdrop.MouseLeftButtonDown += delegate { ToggleRecallPopover(false); };
            Grid.SetRowSpan(_recallBackdrop, 3);
            Children.Add(_recallBackdrop);

            _recallPopover = new Border
            {
                Width = 420,
                MaxHeight = 520,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(18, 16, 18, 16),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Visibility = Visibility.Collapsed,
                Effect = new DropShadowEffect { Color = Color.FromRgb(18, 16, 14), BlurRadius = 32, ShadowDepth = 10, Opacity = 0.22 }
            };
            DockPanel recDock = new DockPanel();
            StackPanel recTop = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            DockPanel recTitleRow = new DockPanel { Margin = new Thickness(0, 0, 0, 9) };
            Button recCloseBtn = CreateGhostSquareButton(new TextBlock { Text = "×", FontSize = 15 });
            recCloseBtn.Padding = new Thickness(7, 1, 7, 1);
            recCloseBtn.Click += delegate { ToggleRecallPopover(false); };
            DockPanel.SetDock(recCloseBtn, Dock.Right);
            recTitleRow.Children.Add(recCloseBtn);
            recTitleRow.Children.Add(new TextBlock
            {
                Text = "绝不剧透 · 已读回溯索引",
                FontFamily = new FontFamily("Noto Serif SC"),
                FontSize = 15.2,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });
            recTop.Children.Add(recTitleRow);

            Grid recInputRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            recInputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            recInputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _recallBox = new TextBox
            {
                Height = 32,
                Padding = new Thickness(9, 5, 9, 5),
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 12.6,
                BorderThickness = new Thickness(1),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            _recallBox.KeyDown += delegate(object s, KeyEventArgs ke)
            {
                if (ke.Key == Key.Enter) { RunSpoilerSafeRecall(_recallBox.Text); ke.Handled = true; }
                else if (ke.Key == Key.Escape) { ToggleRecallPopover(false); ke.Handled = true; }
            };
            _recallGoBtn = CreateTrackSegment("回溯", "Segoe UI Variable Text, Noto Sans SC");
            _recallGoBtn.Width = 58;
            _recallGoBtn.Height = 32;
            _recallGoBtn.Margin = new Thickness(6, 0, 0, 0);
            _recallGoBtn.Click += delegate { RunSpoilerSafeRecall(_recallBox.Text); };
            Grid.SetColumn(_recallBox, 0);
            Grid.SetColumn(_recallGoBtn, 1);
            recInputRow.Children.Add(_recallBox);
            recInputRow.Children.Add(_recallGoBtn);
            recTop.Children.Add(recInputRow);

            _recallShieldBadge = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 6, 10, 6),
                BorderThickness = new Thickness(1)
            };
            _recallShieldLabel = new TextBlock
            {
                Text = "仅扫描当前阅读进度之前的内容，严格屏蔽后文未读剧透",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11.2,
                TextWrapping = TextWrapping.Wrap
            };
            _recallShieldBadge.Child = _recallShieldLabel;
            recTop.Children.Add(_recallShieldBadge);

            DockPanel.SetDock(recTop, Dock.Top);
            recDock.Children.Add(recTop);

            ScrollViewer recScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                MaxHeight = 330
            };
            _recallResultsHost = new StackPanel();
            recScroll.Content = _recallResultsHost;
            recDock.Children.Add(recScroll);
            _recallPopover.Child = recDock;
            Grid.SetRowSpan(_recallPopover, 3);
            Children.Add(_recallPopover);

            // 10c. Full-Book Color Insert & Plates Gallery (全书彩插画廊, G)
            _galleryOverlay = new Grid
            {
                Visibility = Visibility.Collapsed,
                Background = ColorUtil.FrozenBrush(Color.FromArgb(242, 22, 23, 26))
            };
            DockPanel galDock = new DockPanel { Margin = new Thickness(46, 56, 46, 28) };
            DockPanel galTop = new DockPanel { Margin = new Thickness(0, 0, 0, 20) };
            Button galCloseBtn = CreateGhostSquareButton(new TextBlock
            {
                Text = "关闭画廊  Esc",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 12,
                Foreground = ColorUtil.FrozenBrush(Color.FromRgb(236, 232, 224))
            });
            galCloseBtn.BorderBrush = ColorUtil.FrozenBrush(Color.FromArgb(75, 236, 232, 224));
            galCloseBtn.BorderThickness = new Thickness(1);
            galCloseBtn.Padding = new Thickness(12, 5, 12, 5);
            galCloseBtn.Click += delegate { CloseIllustrationGallery(); };
            DockPanel.SetDock(galCloseBtn, Dock.Right);
            galTop.Children.Add(galCloseBtn);

            StackPanel galTitles = new StackPanel();
            _galleryTitle = new TextBlock
            {
                Text = "全书彩插画廊",
                FontFamily = new FontFamily("Noto Serif SC"),
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                Foreground = ColorUtil.FrozenBrush(Color.FromRgb(244, 241, 234))
            };
            _gallerySubtitle = new TextBlock
            {
                Text = "点击画幅跳转至所在页 · 右下按钮可高清灯箱放大",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11.8,
                Foreground = ColorUtil.FrozenBrush(Color.FromRgb(158, 154, 146)),
                Margin = new Thickness(0, 4, 0, 0)
            };
            galTitles.Children.Add(_galleryTitle);
            galTitles.Children.Add(_gallerySubtitle);
            galTop.Children.Add(galTitles);
            DockPanel.SetDock(galTop, Dock.Top);
            galDock.Children.Add(galTop);

            ScrollViewer galScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            _galleryWrap = new WrapPanel { Orientation = Orientation.Horizontal };
            galScroll.Content = _galleryWrap;
            galDock.Children.Add(galScroll);
            _galleryOverlay.Children.Add(galDock);
            Grid.SetRowSpan(_galleryOverlay, 3);
            Children.Add(_galleryOverlay);

            // 11. Illustration Click-to-Zoom Lightbox (彩插灯箱)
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
                Text = "滚轮缩放 · 拖动平移 · 双击复原 · Esc 关闭",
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

            // Timers
            _idleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            _idleTimer.Tick += delegate
            {
                _idleTimer.Stop();
                if (Visibility == Visibility.Visible && !IsOverlayOpen && !_ttsSessionActive && !_autoTurnActive)
                {
                    SetChromeDimmed(true);
                }
            };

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

            _zoomRedrawTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
            _zoomRedrawTimer.Tick += delegate
            {
                _zoomRedrawTimer.Stop();
                if (Visibility == Visibility.Visible && _paginated != null) RenderCurrentSpread();
            };

            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) };
            _toastTimer.Tick += delegate
            {
                _toastTimer.Stop();
                if (_zoomScale <= 1.02) _toastPill.Visibility = Visibility.Collapsed;
            };

            _readClockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            _readClockTimer.Tick += delegate
            {
                if (Visibility == Visibility.Visible && _bookItem != null)
                {
                    _bookItem.TotalReadSeconds += 15;
                    UpdateReadStatsLabel();
                    if (ReadTimeUpdated != null) ReadTimeUpdated(_bookItem);
                }
            };

            _autoTurnTimer = new DispatcherTimer();
            _autoTurnTimer.Tick += delegate
            {
                if (Visibility != Visibility.Visible || !_autoTurnActive) { _autoTurnTimer.Stop(); return; }
                if (_paginated != null && _spreadBaseIndex + PageStep < _paginated.Pages.Count)
                {
                    TurnNextSpread();
                }
                else
                {
                    StopAutoTurn();
                    ShowQuietToast("已自动翻阅至末页", false);
                }
            };

            MouseMove += delegate { WakeChrome(); };
            MouseWheel += OnReaderMouseWheel;
            SizeChanged += OnReaderSizeChanged;
            ApplyThemeColors();
        }

        private static Grid MakeEqualGrid(int cols)
        {
            Grid g = new Grid();
            for (int i = 0; i < cols; i++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            return g;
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

        private void PopulateSystemFontsCombo()
        {
            _updatingFontCombo = true;
            _systemFontCombo.Items.Clear();
            _systemFontCombo.Items.Add("默认预设字体（使用上方四选一）");
            try
            {
                List<string> names = Fonts.SystemFontFamilies
                    .Select(f => f.Source)
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(s => s, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
                foreach (string n in names) _systemFontCombo.Items.Add(n);
            }
            catch { }
            _systemFontCombo.SelectedIndex = 0;
            _updatingFontCombo = false;
        }

        private void OnSystemFontSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_updatingFontCombo || _parsedEpub == null) return;
            string sel = _systemFontCombo.SelectedIndex <= 0 ? string.Empty : Convert.ToString(_systemFontCombo.SelectedItem);
            if (string.Equals(sel, _customFontFamily, StringComparison.OrdinalIgnoreCase)) return;
            _customFontFamily = sel ?? string.Empty;
            ApplyThemeColors();
            RepaginateKeepingAnchor(_spreadGrid.Width, _spreadGrid.Height);
            NotifySettingsChanged();
        }

        private void BuildSelectionBarContent()
        {
            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            Button copyBtn = CreateGhostSquareButton(new TextBlock { Text = "复制", FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"), FontSize = 11.8 });
            copyBtn.Padding = new Thickness(9, 4, 9, 4);
            copyBtn.Click += delegate { CopyCurrentSelection(); };
            row.Children.Add(copyBtn);

            row.Children.Add(MakeClusterDivider());

            Color[] hlDots = new Color[]
            {
                Color.FromRgb(158, 90, 60),
                Color.FromRgb(196, 146, 52),
                Color.FromRgb(86, 134, 98)
            };
            string[] hlNames = new string[] { "赤陶划线", "琥珀划线", "苔藓划线" };
            for (int i = 0; i < 3; i++)
            {
                int ci = i;
                Ellipse dot = new Ellipse { Width = 13, Height = 13, Fill = ColorUtil.FrozenBrush(hlDots[i]) };
                Button hb = CreateGhostSquareButton(dot);
                hb.ToolTip = hlNames[i];
                hb.Padding = new Thickness(5, 4, 5, 4);
                hb.Click += delegate { CreateHighlightFromSelection(ci, false); };
                row.Children.Add(hb);
            }

            row.Children.Add(MakeClusterDivider());

            Button noteBtn = CreateGhostSquareButton(new TextBlock { Text = "批注", FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"), FontSize = 11.8 });
            noteBtn.Padding = new Thickness(8, 4, 8, 4);
            noteBtn.Click += delegate { CreateHighlightFromSelection(0, true); };
            row.Children.Add(noteBtn);

            Button cardBtn = CreateGhostSquareButton(new TextBlock { Text = "书摘卡", FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"), FontSize = 11.8 });
            cardBtn.ToolTip = "生成实体和纸书摘明信片";
            cardBtn.Padding = new Thickness(8, 4, 8, 4);
            cardBtn.Click += delegate { CreatePostcardFromSelection(); };
            row.Children.Add(cardBtn);

            Button recallSelBtn = CreateGhostSquareButton(new TextBlock { Text = "回溯索引", FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"), FontSize = 11.8 });
            recallSelBtn.ToolTip = "绝不剧透 · 仅检索当前进度之前的人物与术语提及 (Ctrl+Shift+R)";
            recallSelBtn.Padding = new Thickness(8, 4, 8, 4);
            recallSelBtn.Click += delegate
            {
                if (_hasSelection && _paginated != null)
                {
                    string txt = _paginated.ExtractTextRange(_selStart, _selEnd);
                    ClearTextSelection();
                    if (!string.IsNullOrWhiteSpace(txt))
                    {
                        txt = txt.Trim();
                        if (txt.Length > 18) txt = txt.Substring(0, 18);
                        OpenRecallCard(txt);
                    }
                }
            };
            row.Children.Add(recallSelBtn);

            Button searchSelBtn = CreateGhostSquareButton(new TextBlock { Text = "搜全书", FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"), FontSize = 11.8 });
            searchSelBtn.Padding = new Thickness(8, 4, 8, 4);
            searchSelBtn.Click += delegate
            {
                if (_hasSelection && _paginated != null)
                {
                    string txt = _paginated.ExtractTextRange(_selStart, _selEnd);
                    ClearTextSelection();
                    if (!string.IsNullOrWhiteSpace(txt))
                    {
                        if (txt.Length > 24) txt = txt.Substring(0, 24);
                        OpenSearchPanel();
                        _searchBox.Text = txt;
                        RunBookSearch(txt);
                    }
                }
            };
            row.Children.Add(searchSelBtn);

            _selectionBar.Child = row;
        }

        private void BuildHelpCardContent()
        {
            StackPanel sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = "阅读快捷键一览",
                FontFamily = new FontFamily("Noto Serif SC"),
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 12)
            });
            string[,] pairs = new string[,]
            {
                { "Ctrl + 滚轮 / Ctrl + / −", "放大或缩小字号（PDF/扫描书为高清页面缩放）" },
                { "Ctrl + Shift + 滚轮", "任意书籍页面画幅缩放（80%–300%）" },
                { "Ctrl + 0", "复原缩放与默认字号" },
                { "方向键 / 空格 / 滚轮", "平滑翻页（放大态下滚轮先滚动再翻页）" },
                { "Ctrl + ← / →  或  [ / ]", "切换上一章 / 下一章" },
                { "Alt + ← / →", "返回跳转前原位 / 前进" },
                { "Ctrl + G", "输入页码快速直达" },
                { "Ctrl + F / Ctrl + D", "全书关键词检索 / 添加或取消书签" },
                { "鼠标拖选文字 / Ctrl + C", "划词复制、划线批注、书摘明信片与防剧透回溯" },
                { "L / G", "光学放大镜透镜（扫描/脚注利器） / 全书彩插画廊" },
                { "Ctrl + Shift + R / M", "绝不剧透已读回溯索引 / 切换书斋声境" },
                { "F5 / A / F11", "语音听书朗读 / 自动翻页 / 全屏沉浸" },
                { "Esc", "依次关闭浮层、取消缩放或返回书架" }
            };
            for (int i = 0; i < pairs.GetLength(0); i++)
            {
                Grid r = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                r.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(168) });
                r.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                TextBlock k = new TextBlock
                {
                    Text = pairs[i, 0],
                    FontFamily = new FontFamily("Consolas, Segoe UI Variable Text"),
                    FontSize = 11.5,
                    Opacity = 0.85
                };
                TextBlock v = new TextBlock
                {
                    Text = pairs[i, 1],
                    FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                    FontSize = 11.8,
                    Opacity = 0.72,
                    TextWrapping = TextWrapping.Wrap
                };
                Grid.SetColumn(k, 0);
                Grid.SetColumn(v, 1);
                r.Children.Add(k);
                r.Children.Add(v);
                sp.Children.Add(r);
            }
            Button ok = CreateTrackSegment("知道了", "Segoe UI Variable Text, Noto Sans SC");
            ok.Width = 86;
            ok.Height = 30;
            ok.HorizontalAlignment = HorizontalAlignment.Right;
            ok.Margin = new Thickness(0, 14, 0, 0);
            ok.Click += delegate { ToggleHelpCard(false); };
            sp.Children.Add(ok);
            _helpCard.Child = sp;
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
            _fontSize = Math.Max(12.0, Math.Min(36.0, fontSize));
            _fontIndex = Math.Max(0, Math.Min(3, fontIndex));
            _isVertical = isVertical;
            ApplyThemeColors();
        }

        public void ConfigureExtendedPreferences(LibraryState state)
        {
            if (state == null) return;
            _theme = (ReaderTheme)Math.Max(0, Math.Min(3, state.ReaderThemeIndex));
            _fontSize = Math.Max(12.0, Math.Min(36.0, state.ReaderFontSize));
            _fontIndex = Math.Max(0, Math.Min(3, state.ReaderFontIndex));
            _lineHeightScale = Math.Max(1.4, Math.Min(2.4, state.ReaderLineHeightScale > 0.5 ? state.ReaderLineHeightScale : 1.85));
            _marginLevel = Math.Max(0, Math.Min(2, state.ReaderMarginLevel));
            _boldText = state.ReaderBoldText;
            _customFontFamily = state.ReaderCustomFontFamily ?? string.Empty;
            _scriptMode = Math.Max(0, Math.Min(2, state.ChineseScriptMode));
            _darkInvertFixed = state.DarkInvertFixedPages;
            _isVertical = state.VerticalLayout;
            _deskLightMode = Math.Max(0, Math.Min(3, state.DeskLightMode));
            _ambientSoundMode = Math.Max(0, Math.Min(3, state.AmbientSoundMode));
            _globalTheme = _theme;
            _globalFontSize = _fontSize;
            _globalLineHeight = _lineHeightScale;
            _globalMarginLevel = _marginLevel;
            _globalVertical = _isVertical;
            _globalDarkInvert = _darkInvertFixed;
            _tts.SetRate(state.TtsRate);

            _updatingFontCombo = true;
            if (string.IsNullOrWhiteSpace(_customFontFamily))
            {
                _systemFontCombo.SelectedIndex = 0;
            }
            else
            {
                int found = 0;
                for (int i = 1; i < _systemFontCombo.Items.Count; i++)
                {
                    if (string.Equals(Convert.ToString(_systemFontCombo.Items[i]), _customFontFamily, StringComparison.OrdinalIgnoreCase))
                    {
                        found = i;
                        break;
                    }
                }
                _systemFontCombo.SelectedIndex = found;
            }
            _updatingFontCombo = false;
            ApplyThemeColors();
        }

        private TypographyOptions BuildTypographyOptions()
        {
            return new TypographyOptions
            {
                LineHeightScale = _lineHeightScale,
                MarginLevel = _marginLevel,
                BoldText = _boldText,
                CustomFontFamily = _customFontFamily,
                ScriptMode = _scriptMode
            };
        }

        private PageRenderOverlay BuildRenderOverlay()
        {
            return new PageRenderOverlay
            {
                Highlights = _bookItem != null ? _bookItem.Highlights : null,
                HasSelection = _hasSelection,
                SelStart = _selStart,
                SelEnd = _selEnd,
                SearchQuery = _activeSearchQuery,
                DarkInvertImages = _darkInvertFixed,
                ZoomScale = _zoomScale
            };
        }

        private bool IsImageDominantActive { get { return _parsedEpub != null && _parsedEpub.IsImageDominantBook; } }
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
            _activeSearchQuery = null;
            _navBackStack.Clear();
            _navForwardStack.Clear();
            UpdateHistoryButtonVisibility();
            ClearTextSelection();
            StopTts();
            StopAutoTurn();
            ClosePopovers();
            CloseLightbox();
            _topBar.Opacity = 1.0;
            _bottomBar.Opacity = 1.0;
            _chromeDimmed = false;
            _loupeActive = false;
            _loupeOverlay.Visibility = Visibility.Collapsed;
            _advancedExpanded = false;

            // 「一书一境」Restore per-book independent reading profile if saved, otherwise apply smart defaults
            _applyingBookProfile = true;
            if (_bookItem != null && _bookItem.HasCustomProfile)
            {
                _isVertical = _bookItem.PrefVertical;
                _preferSinglePage = _bookItem.PrefSinglePage;
                _theme = (ReaderTheme)Math.Max(0, Math.Min(3, _bookItem.PrefThemeIndex));
                _fontSize = Math.Max(12.0, Math.Min(36.0, _bookItem.PrefFontSize >= 12.0 ? _bookItem.PrefFontSize : _globalFontSize));
                _lineHeightScale = Math.Max(1.4, Math.Min(2.4, _bookItem.PrefLineHeightScale >= 1.4 ? _bookItem.PrefLineHeightScale : _globalLineHeight));
                _marginLevel = Math.Max(0, Math.Min(2, _bookItem.PrefMarginLevel));
                _darkInvertFixed = _bookItem.PrefDarkInvert;
            }
            else
            {
                _theme = _globalTheme;
                _fontSize = _globalFontSize;
                _lineHeightScale = _globalLineHeight;
                _marginLevel = _globalMarginLevel;
                _darkInvertFixed = _globalDarkInvert;
                _preferSinglePage = false;
                // Fixed PDF / scanned Chinese academic books default cleanly to Left-to-Right
                _isVertical = (epub != null && (epub.IsFixedPageBook || epub.IsImageDominantBook)) ? false : _globalVertical;
            }
            _applyingBookProfile = false;

            _zoomScale = (bookItem != null && bookItem.PreferredZoom >= 0.8 && bookItem.PreferredZoom <= 3.0) ? bookItem.PreferredZoom : 1.0;
            _panX = 0.0;
            _panY = 0.0;
            ApplyZoomTransforms(false);

            double w = ActualWidth > 100 ? ActualWidth : (rootVisual is FrameworkElement ? ((FrameworkElement)rootVisual).ActualWidth : 1238.0);
            double h = ActualHeight > 100 ? ActualHeight : (rootVisual is FrameworkElement ? ((FrameworkElement)rootVisual).ActualHeight : 788.0);
            _effectiveSinglePage = _preferSinglePage || w < 780.0;
            double sw, sh;
            ComputeTargetSpreadSize(w, h, _effectiveSinglePage, out sw, out sh);
            ApplySpreadSize(sw, sh);

            double ppd = ColorUtil.GetPixelsPerDip(rootVisual);
            double singlePageW = _effectiveSinglePage ? sw : sw * 0.5;
            _paginated = new PaginatedBook(_parsedEpub, singlePageW, sh, _fontSize, _fontIndex, _isVertical, ppd, BuildTypographyOptions());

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

            AdaptAaPanelForBookType();
            RefreshDrawerContent();
            RenderCurrentSpread();
            UpdateHeaderAndProgress();
            ApplyThemeColors();

            PageRenderOverlay ov = BuildRenderOverlay();
            spreadRect = ComputeExactSpreadRect(rootVisual);
            leftTex = _paginated.RenderPageToBitmap(LeftPageIndex, _theme, true, 2.0, ov);
            rightTex = _effectiveSinglePage
                ? _paginated.RenderPageToBitmap(LeftPageIndex, _theme, false, 2.0, ov)
                : _paginated.RenderPageToBitmap(RightPageIndex, _theme, false, 2.0, ov);
        }

        private void AdaptAaPanelForBookType()
        {
            bool imageBook = IsImageDominantActive;
            _preset1Btn.Content = imageBook ? "双页全览" : "文库竖读";
            _preset2Btn.Content = imageBook ? "宽幅精读" : "思辨精读";
            _preset3Btn.Content = imageBook ? "墨夜反色" : "深夜静读";
            _profileBadge.Text = (_bookItem != null && _bookItem.HasCustomProfile) ? "一书一境 · 已记忆本书" : "一书一境";

            _fontSizeCoreHost.Visibility = imageBook ? Visibility.Collapsed : Visibility.Visible;
            _zoomControlsHost.Visibility = (imageBook || _advancedExpanded) ? Visibility.Visible : Visibility.Collapsed;
            _zoomCaption.Text = imageBook ? "高清页面缩放（Ctrl + 滚轮 · 拖拽平移）" : "页面画幅缩放（Ctrl + Shift + 滚轮）";
            _zoomPresetTrack.Visibility = imageBook ? Visibility.Visible : Visibility.Collapsed;
            _darkInvertRow.Visibility = imageBook ? Visibility.Visible : Visibility.Collapsed;

            _advancedPanel.Visibility = _advancedExpanded ? Visibility.Visible : Visibility.Collapsed;
            TextBlock advLbl = _advancedToggleBtn.Content as TextBlock;
            if (advLbl != null) advLbl.Text = _advancedExpanded ? "收起排版精调 ▴" : "展开排版精调 ▾";

            _layoutVerticalBtn.Content = imageBook ? "右翻 · 日漫" : "日系竖排";
            _layoutHorizontalBtn.Content = imageBook ? "左翻 · 常规" : "现代横排";
            _reflowControlsHost.Visibility = imageBook ? Visibility.Collapsed : Visibility.Visible;

            _fontSlider.SetRangeAndValue(12.0, 36.0, _fontSize);
            _zoomSlider.SetRangeAndValue(0.80, 3.00, _zoomScale);
        }

        public void NotifyOpened()
        {
            _idleTimer.Stop();
            _idleTimer.Start();
            _readClockTimer.Start();
            if (_ambientSoundMode >= 2) _audio.SetMode(_ambientSoundMode);
        }

        public void NotifyClosed()
        {
            _idleTimer.Stop();
            _resizeDebounceTimer.Stop();
            _zoomRedrawTimer.Stop();
            _toastTimer.Stop();
            _readClockTimer.Stop();
            _audio.StopAmbient();
            _silkRibbon.StopAnimation();
            ToggleOpticalLoupe(false);
            StopTts();
            StopAutoTurn();
            ClearTextSelection();
            ClosePopovers();
            CloseIllustrationGallery();
            CloseLightbox();
            _topBar.BeginAnimation(UIElement.OpacityProperty, null);
            _bottomBar.BeginAnimation(UIElement.OpacityProperty, null);
            _topBar.Opacity = 1.0;
            _bottomBar.Opacity = 1.0;
            _chromeDimmed = false;
        }

        public void DisposeResources()
        {
            if (_tts != null) _tts.Dispose();
            if (_audio != null) _audio.Dispose();
            if (_silkRibbon != null) _silkRibbon.StopAnimation();
        }

        public Rect ComputeExactSpreadRect(Visual rootVisual)
        {
            double winW = ActualWidth > 100 ? ActualWidth : (rootVisual is FrameworkElement ? ((FrameworkElement)rootVisual).ActualWidth : 1238.0);
            double winH = ActualHeight > 100 ? ActualHeight : (rootVisual is FrameworkElement ? ((FrameworkElement)rootVisual).ActualHeight : 788.0);

            double spreadW = _spreadGrid.Width;
            double spreadH = _spreadGrid.Height;
            if (double.IsNaN(spreadW) || spreadW < 100) ComputeTargetSpreadSize(winW, winH, _effectiveSinglePage, out spreadW, out spreadH);

            if (Visibility == Visibility.Visible && _spreadGrid.ActualWidth > 100 && Math.Abs(_zoomScale - 1.0) < 0.02)
            {
                try
                {
                    Point p = _spreadGrid.TransformToAncestor(rootVisual).Transform(new Point(0, 0));
                    return new Rect(p.X, p.Y, _spreadGrid.ActualWidth, _spreadGrid.ActualHeight);
                }
                catch { }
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
            PageRenderOverlay ov = BuildRenderOverlay();
            leftTex = _paginated.RenderPageToBitmap(LeftPageIndex, _theme, true, 2.0, ov);
            rightTex = _effectiveSinglePage
                ? leftTex
                : _paginated.RenderPageToBitmap(RightPageIndex, _theme, false, 2.0, ov);
        }

        public void CompletePageFlip(int newBasePage)
        {
            _isFlipping = false;
            _spreadBaseIndex = AlignBasePage(newBasePage);
            ClearTextSelection();
            RenderCurrentSpread();
            UpdateHeaderAndProgress();
            NotifyProgress();
            if (_ttsSessionActive && !_tts.IsPaused) SpeakCurrentSpread();
        }

        #region Surface Interaction (Zoom Pan, Text Selection, Highlight Click, Page Turn, Lightbox)

        private void WireSurfaceEvents(PageSurfaceElement surface, bool isLeftSide)
        {
            surface.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                OnSurfaceMouseDown(surface, isLeftSide, e);
            };
            surface.MouseMove += delegate(object s, MouseEventArgs e)
            {
                OnSurfaceMouseMove(surface, e);
            };
            surface.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                OnSurfaceMouseUp(surface, isLeftSide, e);
            };
            surface.MouseDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ChangedButton == MouseButton.Middle && _zoomScale > 1.02)
                {
                    _isPanning = true;
                    _panMoved = false;
                    _panStartPt = e.GetPosition(_bookAreaGrid);
                    _panStartOrigin = new Point(_panX, _panY);
                    surface.CaptureMouse();
                    e.Handled = true;
                }
            };
            surface.MouseUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ChangedButton == MouseButton.Middle && _isPanning)
                {
                    _isPanning = false;
                    surface.ReleaseMouseCapture();
                    e.Handled = true;
                }
            };
        }

        private void OnSurfaceMouseDown(PageSurfaceElement surf, bool isLeftSide, MouseButtonEventArgs e)
        {
            if (_paginated == null) return;
            ClosePopovers();

            // Double click: on image-dominant book open lightbox OR reset zoom
            if (e.ClickCount == 2)
            {
                if (_zoomScale > 1.05)
                {
                    ResetZoomAndPan(true);
                    e.Handled = true;
                    return;
                }
                if (IsImageDominantActive && !_parsedEpub.IsFixedPageBook)
                {
                    string illusKey = _paginated.HitTestIllustration(surf.PageIndex, e.GetPosition(surf));
                    if (illusKey != null)
                    {
                        OpenLightbox(illusKey);
                        e.Handled = true;
                        return;
                    }
                }
            }

            Point ptArea = e.GetPosition(_bookAreaGrid);
            Point ptSurf = e.GetPosition(surf);

            // When zoomed in on image/fixed books (or holding Space), drag pans smoothly!
            bool panPreferred = _zoomScale > 1.03 && (IsImageDominantActive || Keyboard.IsKeyDown(Key.Space));
            if (panPreferred)
            {
                ClearTextSelection();
                _isPanning = true;
                _panMoved = false;
                _panStartPt = ptArea;
                _panStartOrigin = new Point(_panX, _panY);
                surf.CaptureMouse();
                e.Handled = true;
                return;
            }

            // On text books, test if pressing on text to allow drag-selection!
            if (!IsImageDominantActive)
            {
                TextHit hit = _paginated.HitTestChar(surf.PageIndex, ptSurf);
                if (hit.Valid)
                {
                    _isSelectingText = true;
                    _selectionMoved = false;
                    _selMouseDownPt = ptArea;
                    _selStart = hit.ToAnchor();
                    _selEnd = _selStart;
                    _selectionBar.Visibility = Visibility.Collapsed;
                    surf.CaptureMouse();
                    e.Handled = true;
                    return;
                }
            }

            // Otherwise, if zoomed > 1.03 even on blank margins of a text book, allow pan!
            if (_zoomScale > 1.03)
            {
                ClearTextSelection();
                _isPanning = true;
                _panMoved = false;
                _panStartPt = ptArea;
                _panStartOrigin = new Point(_panX, _panY);
                surf.CaptureMouse();
                e.Handled = true;
            }
        }

        private void OnSurfaceMouseMove(PageSurfaceElement surf, MouseEventArgs e)
        {
            if (_isPanning)
            {
                Point cur = e.GetPosition(_bookAreaGrid);
                double dx = cur.X - _panStartPt.X;
                double dy = cur.Y - _panStartPt.Y;
                if (Math.Abs(dx) > 4 || Math.Abs(dy) > 4) _panMoved = true;
                _panX = _panStartOrigin.X + dx;
                _panY = _panStartOrigin.Y + dy;
                ClampPan();
                ApplyZoomTransforms(false);
                return;
            }

            if (_isSelectingText && _paginated != null)
            {
                Point curArea = e.GetPosition(_bookAreaGrid);
                if (Math.Abs(curArea.X - _selMouseDownPt.X) > 6 || Math.Abs(curArea.Y - _selMouseDownPt.Y) > 6)
                {
                    _selectionMoved = true;
                    _hasSelection = true;
                }
                if (_selectionMoved)
                {
                    // Support dragging seamlessly across left and right pages!
                    PageSurfaceElement targetSurf = surf;
                    Point ptRight = e.GetPosition(_rightSurface);
                    Point ptLeft = e.GetPosition(_leftSurface);
                    if (!_effectiveSinglePage && ptRight.X >= 0 && ptRight.X <= _rightSurface.ActualWidth && ptRight.Y >= 0 && ptRight.Y <= _rightSurface.ActualHeight)
                    {
                        targetSurf = _rightSurface;
                    }
                    else if (ptLeft.X >= 0 && ptLeft.X <= _leftSurface.ActualWidth && ptLeft.Y >= 0 && ptLeft.Y <= _leftSurface.ActualHeight)
                    {
                        targetSurf = _leftSurface;
                    }
                    TextHit hit = _paginated.HitTestChar(targetSurf.PageIndex, e.GetPosition(targetSurf));
                    if (hit.Valid)
                    {
                        _selEnd = hit.ToAnchor();
                        RenderCurrentSpread();
                    }
                }
                return;
            }

            if (surf == null || surf.Book == null) return;
            if (_zoomScale > 1.03 && IsImageDominantActive)
            {
                surf.Cursor = Cursors.SizeAll;
                surf.ToolTip = null;
                return;
            }

            if (!IsImageDominantActive)
            {
                Point pt = e.GetPosition(surf);
                string hitKey = surf.Book.HitTestIllustration(surf.PageIndex, pt);
                if (hitKey != null)
                {
                    surf.Cursor = Cursors.Hand;
                    surf.ToolTip = "点击放大查看插画";
                    return;
                }
                HighlightEntry hl = _bookItem != null ? surf.Book.HitTestHighlight(surf.PageIndex, pt, _bookItem.Highlights) : null;
                if (hl != null)
                {
                    surf.Cursor = Cursors.Hand;
                    surf.ToolTip = string.IsNullOrWhiteSpace(hl.Note) ? "点击编辑批注或移除划线" : ("批注：" + hl.Note);
                    return;
                }
            }
            surf.Cursor = Cursors.Hand;
            if (surf.ToolTip != null) surf.ToolTip = null;
        }

        private void OnSurfaceMouseUp(PageSurfaceElement surf, bool isLeftSide, MouseButtonEventArgs e)
        {
            if (_isPanning)
            {
                _isPanning = false;
                surf.ReleaseMouseCapture();
                if (_panMoved)
                {
                    e.Handled = true;
                    return;
                }
            }

            if (_isSelectingText)
            {
                _isSelectingText = false;
                surf.ReleaseMouseCapture();
                if (_selectionMoved && _hasSelection)
                {
                    ShowSelectionBarNear(e.GetPosition(_bookAreaGrid));
                    e.Handled = true;
                    return;
                }
                _hasSelection = false;
            }

            // If a selection was open, clicking anywhere dismisses it cleanly before turning pages
            if (_hasSelection)
            {
                ClearTextSelection();
                e.Handled = true;
                return;
            }

            Point pt = e.GetPosition(surf);

            // Click on existing highlight -> open note editor!
            if (_paginated != null && !IsImageDominantActive && _bookItem != null)
            {
                HighlightEntry existingHl = _paginated.HitTestHighlight(surf.PageIndex, pt, _bookItem.Highlights);
                if (existingHl != null)
                {
                    OpenNoteSheetForHighlight(existingHl);
                    e.Handled = true;
                    return;
                }

                // Single-click illustration -> lightbox (ONLY on non-scanned text books!)
                string illusKey = _paginated.HitTestIllustration(surf.PageIndex, pt);
                if (illusKey != null)
                {
                    OpenLightbox(illusKey);
                    e.Handled = true;
                    return;
                }
            }

            // Normal click-to-turn page
            if (_effectiveSinglePage)
            {
                bool clickedLeftHalf = pt.X < surf.ActualWidth * 0.45;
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

            if (isLeftSide)
            {
                if (_isVertical) TurnNextSpread(); else TurnPreviousSpread();
            }
            else
            {
                if (_isVertical) TurnPreviousSpread(); else TurnNextSpread();
            }
        }

        #endregion

        #region Zoom & Pan Engine (80% – 300% HD Zoom)

        public void SetZoomScale(double nextZoom, bool commitHdRedraw)
        {
            double clamped = Math.Max(0.80, Math.Min(3.00, Math.Round(nextZoom, 2)));
            if (Math.Abs(clamped - 1.0) < 0.03) clamped = 1.0;
            _zoomScale = clamped;
            if (_zoomScale <= 1.01)
            {
                _panX = 0.0;
                _panY = 0.0;
            }
            else
            {
                ClampPan();
            }
            ApplyZoomTransforms(commitHdRedraw);
            _zoomPctLabel.Text = string.Format("{0:P0}", _zoomScale);
            _zoomSlider.SetRangeAndValue(0.80, 3.00, _zoomScale);

            if (_bookItem != null && IsImageDominantActive)
            {
                _bookItem.PreferredZoom = _zoomScale;
            }

            if (_zoomScale > 1.02)
            {
                ShowQuietToast(string.Format("缩放 {0:P0}", _zoomScale), true);
            }
            else if (commitHdRedraw)
            {
                ShowQuietToast("缩放 100%", false);
            }
        }

        public void AdjustZoom(double delta, bool commitHdRedraw)
        {
            SetZoomScale(_zoomScale + delta, commitHdRedraw);
        }

        public void ResetZoomAndPan(bool showFeedback)
        {
            _zoomScale = 1.0;
            _panX = 0.0;
            _panY = 0.0;
            ApplyZoomTransforms(true);
            _zoomPctLabel.Text = "100%";
            _zoomSlider.SetRangeAndValue(0.80, 3.00, 1.0);
            if (_bookItem != null) _bookItem.PreferredZoom = 1.0;
            if (showFeedback) ShowQuietToast("已复原 100%", false);
        }

        private void ClampPan()
        {
            double vw = Math.Max(200.0, _bookAreaGrid.ActualWidth);
            double vh = Math.Max(200.0, _bookAreaGrid.ActualHeight);
            double maxX = Math.Max(0.0, (_lastSpreadW * _zoomScale - vw) * 0.5 + 48.0);
            double maxY = Math.Max(0.0, (_lastSpreadH * _zoomScale - vh) * 0.5 + 40.0);
            _panX = Math.Max(-maxX, Math.Min(maxX, _panX));
            _panY = Math.Max(-maxY, Math.Min(maxY, _panY));
        }

        private void ApplyZoomTransforms(bool scheduleHdRedraw)
        {
            _zoomScaleTf.ScaleX = _zoomScale;
            _zoomScaleTf.ScaleY = _zoomScale;
            _zoomPanTf.X = _panX;
            _zoomPanTf.Y = _panY;
            _stackedEdges.Visibility = _zoomScale > 1.05 ? Visibility.Collapsed : Visibility.Visible;
            if (scheduleHdRedraw)
            {
                _zoomRedrawTimer.Stop();
                _zoomRedrawTimer.Start();
            }
        }

        private void ShowQuietToast(string message, bool showResetZoom)
        {
            _toastLabel.Text = message;
            _toastResetBtn.Visibility = showResetZoom ? Visibility.Visible : Visibility.Collapsed;
            _toastPill.Visibility = Visibility.Visible;
            _toastTimer.Stop();
            if (!showResetZoom) _toastTimer.Start();
        }

        #endregion

        #region Text Selection, Highlights & Notes

        private void ClearTextSelection()
        {
            bool had = _hasSelection;
            _hasSelection = false;
            _isSelectingText = false;
            _selectionMoved = false;
            _selectionBar.Visibility = Visibility.Collapsed;
            if (had) RenderCurrentSpread();
        }

        private void ShowSelectionBarNear(Point ptInBookArea)
        {
            double w = Math.Max(300.0, _bookAreaGrid.ActualWidth);
            double h = Math.Max(200.0, _bookAreaGrid.ActualHeight);
            double x = Math.Max(12.0, Math.Min(w - 280.0, ptInBookArea.X - 110.0));
            double y = Math.Max(12.0, ptInBookArea.Y - 46.0);
            if (y < 14.0) y = Math.Min(h - 48.0, ptInBookArea.Y + 22.0);
            _selectionBar.Margin = new Thickness(x, y, 0, 0);
            _selectionBar.Visibility = Visibility.Visible;
        }

        private void CopyCurrentSelection()
        {
            if (!_hasSelection || _paginated == null) return;
            string txt = _paginated.ExtractTextRange(_selStart, _selEnd);
            if (!string.IsNullOrEmpty(txt))
            {
                try { Clipboard.SetText(txt); } catch { }
                ShowQuietToast("已复制到剪贴板", false);
            }
            ClearTextSelection();
        }

        private void CreateHighlightFromSelection(int colorIndex, bool openNoteEditor)
        {
            if (!_hasSelection || _paginated == null || _bookItem == null) return;
            ReadingAnchor a = _selStart.CompareTo(_selEnd) <= 0 ? _selStart : _selEnd;
            ReadingAnchor b = _selStart.CompareTo(_selEnd) <= 0 ? _selEnd : _selStart;
            string quote = _paginated.ExtractTextRange(a, b);
            if (string.IsNullOrWhiteSpace(quote)) { ClearTextSelection(); return; }

            // Normalize to single-block highlight cleanly for precise rendering
            int endOff = (a.Chapter == b.Chapter && a.Block == b.Block)
                ? b.Offset
                : Math.Max(a.Offset, a.Offset + Math.Min(quote.Length, 180) - 1);

            string chTitle = (a.Chapter >= 0 && a.Chapter < _parsedEpub.Chapters.Count)
                ? _parsedEpub.Chapters[a.Chapter].Title
                : string.Empty;

            HighlightEntry entry = new HighlightEntry
            {
                ChapterIndex = a.Chapter,
                BlockIndex = a.Block,
                StartOffset = a.Offset,
                EndOffset = endOff,
                Quote = quote.Length > 260 ? quote.Substring(0, 260) + "…" : quote,
                ColorIndex = colorIndex,
                ChapterTitle = chTitle
            };

            if (_bookItem.Highlights == null) _bookItem.Highlights = new List<HighlightEntry>();
            _bookItem.Highlights.Insert(0, entry);
            ClearTextSelection();
            RenderCurrentSpread();
            if (_drawerTabIndex == 2) RefreshDrawerContent();
            if (HighlightsChanged != null) HighlightsChanged(_bookItem);

            if (openNoteEditor)
            {
                OpenNoteSheetForHighlight(entry);
            }
            else
            {
                ShowQuietToast("已添加划线", false);
            }
        }

        private void CreatePostcardFromSelection()
        {
            if (!_hasSelection || _paginated == null || _bookItem == null) return;
            ReadingAnchor a = _selStart.CompareTo(_selEnd) <= 0 ? _selStart : _selEnd;
            ReadingAnchor b = _selStart.CompareTo(_selEnd) <= 0 ? _selEnd : _selStart;
            string quote = _paginated.ExtractTextRange(a, b);
            if (string.IsNullOrWhiteSpace(quote)) { ClearTextSelection(); return; }

            int endOff = (a.Chapter == b.Chapter && a.Block == b.Block)
                ? b.Offset
                : Math.Max(a.Offset, a.Offset + Math.Min(quote.Length, 180) - 1);
            string chTitle = (a.Chapter >= 0 && a.Chapter < _parsedEpub.Chapters.Count)
                ? _parsedEpub.Chapters[a.Chapter].Title
                : string.Empty;

            HighlightEntry entry = new HighlightEntry
            {
                ChapterIndex = a.Chapter,
                BlockIndex = a.Block,
                StartOffset = a.Offset,
                EndOffset = endOff,
                Quote = quote.Length > 260 ? quote.Substring(0, 260) + "…" : quote,
                ColorIndex = 0,
                ChapterTitle = chTitle
            };
            if (_bookItem.Highlights == null) _bookItem.Highlights = new List<HighlightEntry>();
            _bookItem.Highlights.Insert(0, entry);
            ClearTextSelection();
            RenderCurrentSpread();
            if (HighlightsChanged != null) HighlightsChanged(_bookItem);
            if (PostcardRequested != null) PostcardRequested(_bookItem, entry);
        }

        private void OpenNoteSheetForHighlight(HighlightEntry entry)
        {
            if (entry == null) return;
            ClosePopovers();
            _editingHighlight = entry;
            _pendingNoteColor = entry.ColorIndex;
            _noteQuotePreview.Text = "「" + (entry.Quote ?? string.Empty) + "」";
            _noteInputBox.Text = entry.Note ?? string.Empty;
            _noteBackdrop.Visibility = Visibility.Visible;
            _noteSheet.Visibility = Visibility.Visible;
            _noteInputBox.Focus();
            _noteInputBox.CaretIndex = _noteInputBox.Text.Length;
        }

        private void CloseNoteSheet()
        {
            _editingHighlight = null;
            _noteBackdrop.Visibility = Visibility.Collapsed;
            _noteSheet.Visibility = Visibility.Collapsed;
        }

        private void SaveNoteSheet()
        {
            if (_editingHighlight == null || _bookItem == null) { CloseNoteSheet(); return; }
            _editingHighlight.Note = (_noteInputBox.Text ?? string.Empty).Trim();
            _editingHighlight.ColorIndex = _pendingNoteColor;
            CloseNoteSheet();
            RenderCurrentSpread();
            if (_drawerTabIndex == 2) RefreshDrawerContent();
            if (HighlightsChanged != null) HighlightsChanged(_bookItem);
            ShowQuietToast("批注已保存", false);
        }

        private void DeleteEditingHighlight()
        {
            if (_editingHighlight != null && _bookItem != null && _bookItem.Highlights != null)
            {
                _bookItem.Highlights.Remove(_editingHighlight);
                if (HighlightsChanged != null) HighlightsChanged(_bookItem);
            }
            CloseNoteSheet();
            RenderCurrentSpread();
            if (_drawerTabIndex == 2) RefreshDrawerContent();
            ShowQuietToast("已移除划线", false);
        }

        private void ExportCurrentBookNotes()
        {
            if (_bookItem == null) return;
            string md = NotesExporter.BuildMarkdown(_bookItem);
            SaveFileDialog sfd = new SaveFileDialog
            {
                Title = "导出阅读笔记与书签",
                FileName = (_bookItem.Title ?? "阅读笔记") + "_笔记.md",
                Filter = "Markdown 笔记 (*.md)|*.md|纯文本 (*.txt)|*.txt"
            };
            if (sfd.ShowDialog() == true)
            {
                try
                {
                    File.WriteAllText(sfd.FileName, md, System.Text.Encoding.UTF8);
                    ShowQuietToast("已导出 Markdown 笔记", false);
                }
                catch { }
            }
        }

        #endregion

        #region Page Turning, Chapter Nav & History Stack

        private void PushNavHistory(int fromBasePage)
        {
            if (_navBackStack.Count == 0 || _navBackStack[_navBackStack.Count - 1] != fromBasePage)
            {
                _navBackStack.Add(fromBasePage);
                if (_navBackStack.Count > 24) _navBackStack.RemoveAt(0);
            }
            _navForwardStack.Clear();
            UpdateHistoryButtonVisibility();
        }

        private void UpdateHistoryButtonVisibility()
        {
            _histBackBtn.Visibility = _navBackStack.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void NavigateHistoryBack()
        {
            if (_navBackStack.Count == 0 || _paginated == null) return;
            int target = _navBackStack[_navBackStack.Count - 1];
            _navBackStack.RemoveAt(_navBackStack.Count - 1);
            _navForwardStack.Add(_spreadBaseIndex);
            UpdateHistoryButtonVisibility();
            JumpToPageCore(target, false);
            ShowQuietToast("已返回原阅读位置", false);
        }

        private void NavigateHistoryForward()
        {
            if (_navForwardStack.Count == 0 || _paginated == null) return;
            int target = _navForwardStack[_navForwardStack.Count - 1];
            _navForwardStack.RemoveAt(_navForwardStack.Count - 1);
            _navBackStack.Add(_spreadBaseIndex);
            UpdateHistoryButtonVisibility();
            JumpToPageCore(target, false);
        }

        public void JumpToNextChapter()
        {
            if (_paginated == null || _parsedEpub == null) return;
            int curCh = _spreadBaseIndex < _paginated.Pages.Count ? _paginated.Pages[_spreadBaseIndex].ChapterIndex : 0;
            int nextCh = curCh + 1;
            int pageIdx;
            if (nextCh < _parsedEpub.Chapters.Count && _paginated.ChapterStartPage.TryGetValue(nextCh, out pageIdx))
            {
                JumpToPage(pageIdx);
                ShowQuietToast("下一章：" + _parsedEpub.Chapters[nextCh].Title, false);
            }
        }

        public void JumpToPreviousChapter()
        {
            if (_paginated == null || _parsedEpub == null) return;
            int curCh = _spreadBaseIndex < _paginated.Pages.Count ? _paginated.Pages[_spreadBaseIndex].ChapterIndex : 0;
            int prevCh = Math.Max(0, curCh - 1);
            int curStart;
            if (_paginated.ChapterStartPage.TryGetValue(curCh, out curStart) && _spreadBaseIndex > curStart + PageStep)
            {
                prevCh = curCh; // Jump back to start of current chapter first
            }
            int pageIdx;
            if (_paginated.ChapterStartPage.TryGetValue(prevCh, out pageIdx))
            {
                JumpToPage(pageIdx);
                ShowQuietToast("章节：" + _parsedEpub.Chapters[prevCh].Title, false);
            }
        }

        public void TurnNextSpread()
        {
            if (_paginated == null) return;
            ClosePopovers();
            ClearTextSelection();
            if (_isFlipping && InterruptFlipRequested != null) InterruptFlipRequested();

            int nextBase = _spreadBaseIndex + PageStep;
            if (nextBase >= _paginated.Pages.Count) return;

            _audio.PlayPageTurn();
            _silkRibbon.Impulse(_isVertical ? 32.0 : -32.0);

            long now = DateTime.UtcNow.Ticks;
            double msSinceLast = (now - _lastFlipTicks) / 10000.0;
            _lastFlipTicks = now;

            // When zoomed > 1.03, skip 3D spread flip so the user's zoom magnification stays seamless & top-aligned!
            if (_effectiveSinglePage || _zoomScale > 1.03 || PageFlipRequested == null)
            {
                if (_zoomScale > 1.03)
                {
                    double vh = Math.Max(200.0, _bookAreaGrid.ActualHeight);
                    _panY = Math.Max(0.0, (_lastSpreadH * _zoomScale - vh) * 0.5 + 24.0);
                    ClampPan();
                    ApplyZoomTransforms(false);
                }
                CompletePageFlip(nextBase);
                return;
            }

            Visual root = (this.Parent as Visual) ?? this;
            Rect spreadRect = ComputeExactSpreadRect(root);
            double dur = msSinceLast < 480.0 ? 0.21 : 0.36;
            PageRenderOverlay ov = BuildRenderOverlay();

            _isFlipping = true;
            PageFlipRequest req = _isVertical
                ? new PageFlipRequest
                {
                    SpreadRect = spreadRect,
                    LeftUnder = _paginated.RenderPageToBitmap(nextBase + 1, _theme, true, 2.0, ov),
                    RightUnder = _paginated.RenderPageToBitmap(_spreadBaseIndex, _theme, false, 2.0, ov),
                    TurningRightFace = _paginated.RenderPageToBitmap(nextBase, _theme, false, 2.0, ov),
                    TurningLeftFace = _paginated.RenderPageToBitmap(_spreadBaseIndex + 1, _theme, true, 2.0, ov),
                    RightToLeft = false,
                    TargetBasePage = nextBase,
                    DurationSec = dur
                }
                : new PageFlipRequest
                {
                    SpreadRect = spreadRect,
                    LeftUnder = _paginated.RenderPageToBitmap(_spreadBaseIndex, _theme, true, 2.0, ov),
                    RightUnder = _paginated.RenderPageToBitmap(nextBase + 1, _theme, false, 2.0, ov),
                    TurningRightFace = _paginated.RenderPageToBitmap(_spreadBaseIndex + 1, _theme, false, 2.0, ov),
                    TurningLeftFace = _paginated.RenderPageToBitmap(nextBase, _theme, true, 2.0, ov),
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
            ClearTextSelection();
            if (_isFlipping && InterruptFlipRequested != null) InterruptFlipRequested();

            int prevBase = _spreadBaseIndex - PageStep;
            if (prevBase < 0) return;

            _audio.PlayPageTurn();
            _silkRibbon.Impulse(_isVertical ? -32.0 : 32.0);

            long now = DateTime.UtcNow.Ticks;
            double msSinceLast = (now - _lastFlipTicks) / 10000.0;
            _lastFlipTicks = now;

            if (_effectiveSinglePage || _zoomScale > 1.03 || PageFlipRequested == null)
            {
                if (_zoomScale > 1.03)
                {
                    double vh = Math.Max(200.0, _bookAreaGrid.ActualHeight);
                    _panY = Math.Max(0.0, (_lastSpreadH * _zoomScale - vh) * 0.5 + 24.0);
                    ClampPan();
                    ApplyZoomTransforms(false);
                }
                CompletePageFlip(prevBase);
                return;
            }

            Visual root = (this.Parent as Visual) ?? this;
            Rect spreadRect = ComputeExactSpreadRect(root);
            double dur = msSinceLast < 480.0 ? 0.21 : 0.36;
            PageRenderOverlay ov = BuildRenderOverlay();

            _isFlipping = true;
            PageFlipRequest req = _isVertical
                ? new PageFlipRequest
                {
                    SpreadRect = spreadRect,
                    LeftUnder = _paginated.RenderPageToBitmap(_spreadBaseIndex + 1, _theme, true, 2.0, ov),
                    RightUnder = _paginated.RenderPageToBitmap(prevBase, _theme, false, 2.0, ov),
                    TurningRightFace = _paginated.RenderPageToBitmap(_spreadBaseIndex, _theme, false, 2.0, ov),
                    TurningLeftFace = _paginated.RenderPageToBitmap(prevBase + 1, _theme, true, 2.0, ov),
                    RightToLeft = true,
                    TargetBasePage = prevBase,
                    DurationSec = dur
                }
                : new PageFlipRequest
                {
                    SpreadRect = spreadRect,
                    LeftUnder = _paginated.RenderPageToBitmap(prevBase, _theme, true, 2.0, ov),
                    RightUnder = _paginated.RenderPageToBitmap(_spreadBaseIndex + 1, _theme, false, 2.0, ov),
                    TurningRightFace = _paginated.RenderPageToBitmap(prevBase + 1, _theme, false, 2.0, ov),
                    TurningLeftFace = _paginated.RenderPageToBitmap(_spreadBaseIndex, _theme, true, 2.0, ov),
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

            if (_galleryOverlay.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.Escape || e.Key == Key.G) { CloseIllustrationGallery(); e.Handled = true; }
                return;
            }

            if (_recallPopover.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.Escape) { ToggleRecallPopover(false); e.Handled = true; }
                return;
            }

            if (_noteSheet.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.Escape) { CloseNoteSheet(); e.Handled = true; }
                return;
            }

            if (_helpCard.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.Escape || e.Key == Key.F1) { ToggleHelpCard(false); e.Handled = true; }
                return;
            }

            if (_jumpPopover.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.Escape) { ToggleJumpPopover(false); e.Handled = true; }
                return;
            }

            // Don't hijack typing inside search/recall/TOC filter boxes
            if (_searchBox.IsKeyboardFocused || _tocFilterBox.IsKeyboardFocused || _recallBox.IsKeyboardFocused)
            {
                if (e.Key == Key.Escape) { ClosePopovers(); e.Handled = true; }
                return;
            }

            ModifierKeys mods = Keyboard.Modifiers;
            bool ctrl = (mods & ModifierKeys.Control) == ModifierKeys.Control;
            bool shift = (mods & ModifierKeys.Shift) == ModifierKeys.Shift;
            bool alt = (mods & ModifierKeys.Alt) == ModifierKeys.Alt;

            if (ctrl)
            {
                if (shift && e.Key == Key.R) { OpenRecallCard(string.Empty); e.Handled = true; return; }
                if (e.Key == Key.F) { OpenSearchPanel(); e.Handled = true; return; }
                if (e.Key == Key.D) { ToggleCurrentBookmark(); e.Handled = true; return; }
                if (e.Key == Key.G) { ToggleJumpPopover(true); e.Handled = true; return; }
                if (e.Key == Key.C && _hasSelection) { CopyCurrentSelection(); e.Handled = true; return; }
                if (e.Key == Key.OemPlus || e.Key == Key.Add)
                {
                    if (IsImageDominantActive) AdjustZoom(0.20, true); else AdjustFontSize(1.5);
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.OemMinus || e.Key == Key.Subtract)
                {
                    if (IsImageDominantActive) AdjustZoom(-0.20, true); else AdjustFontSize(-1.5);
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.D0 || e.Key == Key.NumPad0)
                {
                    if (Math.Abs(_zoomScale - 1.0) > 0.03) ResetZoomAndPan(true);
                    else if (!IsImageDominantActive) SetFontSize(17.5, true);
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Left)
                {
                    if (_isVertical) JumpToNextChapter(); else JumpToPreviousChapter();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Right)
                {
                    if (_isVertical) JumpToPreviousChapter(); else JumpToNextChapter();
                    e.Handled = true;
                    return;
                }
            }

            if (alt)
            {
                Key k = e.Key == Key.System ? e.SystemKey : e.Key;
                if (k == Key.Left) { NavigateHistoryBack(); e.Handled = true; return; }
                if (k == Key.Right) { NavigateHistoryForward(); e.Handled = true; return; }
            }

            if (e.Key == Key.F11)
            {
                if (FullscreenToggleRequested != null) FullscreenToggleRequested();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.F5)
            {
                ToggleTtsSession();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.F1 || (e.Key == Key.OemQuestion && (mods & ModifierKeys.Shift) == ModifierKeys.Shift))
            {
                ToggleHelpCard(_helpCard.Visibility != Visibility.Visible);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.A && mods == ModifierKeys.None)
            {
                ToggleAutoTurn();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.L && mods == ModifierKeys.None)
            {
                ToggleOpticalLoupe(!_loupeActive);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.G && mods == ModifierKeys.None)
            {
                OpenIllustrationGallery();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.M && mods == ModifierKeys.None)
            {
                SetAmbientSoundMode((_ambientSoundMode + 1) % 4);
                string[] names = new[] { "书斋声境：静音", "书斋声境：翻页纸声", "书斋声境：细雨打窗", "书斋声境：深夜书斋" };
                ShowQuietToast(names[_ambientSoundMode], false);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.OemOpenBrackets) { JumpToPreviousChapter(); e.Handled = true; return; }
            if (e.Key == Key.OemCloseBrackets) { JumpToNextChapter(); e.Handled = true; return; }

            if (_loupeActive && e.Key == Key.Escape)
            {
                ToggleOpticalLoupe(false);
                e.Handled = true;
                return;
            }

            if (IsOverlayOpen && e.Key == Key.Escape)
            {
                ClosePopovers();
                e.Handled = true;
                return;
            }

            if (_hasSelection && e.Key == Key.Escape)
            {
                ClearTextSelection();
                e.Handled = true;
                return;
            }

            if (_zoomScale > 1.03 && e.Key == Key.Escape)
            {
                ResetZoomAndPan(true);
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

            if (_loupeActive)
            {
                _loupeOverlay.SetMagnification(_loupeOverlay.Magnification + (e.Delta > 0 ? 0.25 : -0.25));
                Point ptArea = e.GetPosition(_bookAreaGrid);
                Point ptSpread = e.GetPosition(_spreadGrid);
                _loupeOverlay.UpdateAt(ptArea, ptSpread, _bookAreaGrid.ActualWidth, _bookAreaGrid.ActualHeight);
                e.Handled = true;
                return;
            }

            ModifierKeys mods = Keyboard.Modifiers;
            bool ctrl = (mods & ModifierKeys.Control) == ModifierKeys.Control;
            bool shift = (mods & ModifierKeys.Shift) == ModifierKeys.Shift;

            // Ctrl + Shift + Wheel -> Viewport Zoom for ANY book
            if (ctrl && shift)
            {
                AdjustZoom(e.Delta > 0 ? 0.15 : -0.15, true);
                e.Handled = true;
                return;
            }

            // Ctrl + Wheel -> Font Size (text books) OR HD Page Zoom (PDF / CBZ / scanned EPUB)!
            if (ctrl)
            {
                if (IsImageDominantActive)
                {
                    AdjustZoom(e.Delta > 0 ? 0.15 : -0.15, true);
                }
                else
                {
                    AdjustFontSize(e.Delta > 0 ? 1.5 : -1.5);
                }
                e.Handled = true;
                return;
            }

            // When zoomed in > 103%, wheel pans smoothly first and turns page when hitting top/bottom edge!
            if (_zoomScale > 1.03)
            {
                if (shift)
                {
                    _panX += e.Delta > 0 ? 90.0 : -90.0;
                    ClampPan();
                    ApplyZoomTransforms(false);
                    e.Handled = true;
                    return;
                }

                double prevY = _panY;
                _panY += e.Delta > 0 ? 110.0 : -110.0;
                ClampPan();
                if (Math.Abs(_panY - prevY) > 1.0)
                {
                    ApplyZoomTransforms(false);
                    e.Handled = true;
                    return;
                }
            }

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
            _paginated = new PaginatedBook(_parsedEpub, singleW, sh, _fontSize, _fontIndex, _isVertical, ppd, BuildTypographyOptions());

            int page = _paginated.FindPageForAnchor(anchor);
            _spreadBaseIndex = AlignBasePage(page);
            ClearTextSelection();
            RenderCurrentSpread();
            UpdateHeaderAndProgress();
            RefreshDrawerContent();
            NotifyProgress();
        }

        private static void ComputeTargetSpreadSize(double winW, double winH, bool singlePage, out double spreadW, out double spreadH)
        {
            double availW = Math.Max(340.0, winW - 76.0);
            double availH = Math.Max(340.0, winH - 94.0);
            double ratio = singlePage ? 0.71 : 1.42;
            spreadH = Math.Min(availH, 1080.0);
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
            _bottomBar.Width = Math.Max(360.0, sw);
        }

        private void RenderCurrentSpread()
        {
            if (_paginated == null) return;
            PageRenderOverlay ov = BuildRenderOverlay();
            if (_effectiveSinglePage)
            {
                _leftSurface.Update(_paginated, LeftPageIndex, _theme, !_isVertical, false, ov);
            }
            else
            {
                _leftSurface.Update(_paginated, LeftPageIndex, _theme, true, true, ov);
                _rightSurface.Update(_paginated, RightPageIndex, _theme, false, true, ov);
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
            string dispTitle = _scriptMode == 0 ? _bookItem.Title : ChineseScriptConverter.Convert(_bookItem.Title, _scriptMode);
            _headerTitle.Text = string.IsNullOrEmpty(chapterTitle)
                ? dispTitle
                : string.Format("{0}　·　{1}", dispTitle, chapterTitle);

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
            _fontSizeLabel.Text = string.Format("{0:0.#} pt", _fontSize);
            _zoomPctLabel.Text = string.Format("{0:P0}", _zoomScale);
            UpdateReadStatsLabel();
        }

        private void UpdateReadStatsLabel()
        {
            if (_bookItem == null || _paginated == null) { _readStatsLabel.Text = string.Empty; return; }
            int mins = _bookItem.TotalReadSeconds / 60;
            int remPages = Math.Max(0, _paginated.Pages.Count - (_spreadBaseIndex + PageStep));
            int estRemMins = Math.Max(1, (int)Math.Round(remPages * 0.9));
            if (mins > 0)
            {
                _readStatsLabel.Text = remPages > 0
                    ? string.Format("已读 {0} · 余约 {1} 分", NotesExporter.FormatDuration(_bookItem.TotalReadSeconds), estRemMins)
                    : string.Format("已读 {0}", NotesExporter.FormatDuration(_bookItem.TotalReadSeconds));
            }
            else if (remPages > 0)
            {
                _readStatsLabel.Text = string.Format("余约 {0} 分", estRemMins);
            }
            else
            {
                _readStatsLabel.Text = string.Empty;
            }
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
                if (Math.Abs(target - _spreadBaseIndex) > PageStep * 2) PushNavHistory(_spreadBaseIndex);
                JumpToPageCore(target, false);
            }
        }

        private void JumpToPage(int pageIndex)
        {
            JumpToPageCore(pageIndex, true);
        }

        private void JumpToPageCore(int pageIndex, bool recordHistory)
        {
            if (_paginated == null) return;
            int aligned = AlignBasePage(pageIndex);
            if (recordHistory && Math.Abs(aligned - _spreadBaseIndex) >= PageStep)
            {
                PushNavHistory(_spreadBaseIndex);
            }
            _spreadBaseIndex = aligned;
            ClearTextSelection();
            RenderCurrentSpread();
            UpdateHeaderAndProgress();
            NotifyProgress();
        }

        #endregion

        #region Jump-to-Page, More Menu, TTS Read-Aloud & Auto-Turn

        private void ToggleJumpPopover(bool show)
        {
            if (show)
            {
                ClosePopovers();
                WakeChrome();
                int total = _paginated != null ? _paginated.Pages.Count : 1;
                _jumpHintLabel.Text = string.Format("跳转至指定页码（1 – {0}）", total);
                _jumpPageBox.Text = (_spreadBaseIndex + 1).ToString();
            }
            _jumpBackdrop.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _jumpPopover.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (show)
            {
                _jumpPageBox.Focus();
                _jumpPageBox.SelectAll();
            }
        }

        private void ExecuteJumpInput()
        {
            int p;
            if (int.TryParse((_jumpPageBox.Text ?? string.Empty).Trim(), out p) && _paginated != null && _paginated.Pages.Count > 0)
            {
                p = Math.Max(1, Math.Min(_paginated.Pages.Count, p));
                ToggleJumpPopover(false);
                JumpToPage(p - 1);
            }
        }

        private void ToggleMorePopover(bool show)
        {
            if (show)
            {
                WakeChrome();
                PopulateMoreMenu();
            }
            _moreBackdrop.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _morePopover.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        private void PopulateMoreMenu()
        {
            _moreItemsHost.Children.Clear();
            bool night = _theme == ReaderTheme.QuietNight;
            Color ink = night ? Color.FromRgb(214, 211, 203) : Color.FromRgb(35, 33, 30);
            Color muted = night ? Color.FromRgb(138, 141, 150) : Color.FromRgb(122, 116, 107);

            Action<string, string, Action> addItem = delegate(string label, string hint, Action act)
            {
                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                TextBlock t1 = new TextBlock { Text = label, FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"), FontSize = 12.2, Foreground = ColorUtil.FrozenBrush(ink), VerticalAlignment = VerticalAlignment.Center };
                TextBlock t2 = new TextBlock { Text = hint, FontFamily = new FontFamily("Consolas, Segoe UI Variable Text"), FontSize = 10.6, Foreground = ColorUtil.FrozenBrush(muted), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
                Grid.SetColumn(t1, 0);
                Grid.SetColumn(t2, 1);
                g.Children.Add(t1);
                g.Children.Add(t2);
                Button b = CreateGhostSquareButton(g);
                b.HorizontalAlignment = HorizontalAlignment.Stretch;
                b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                b.Padding = new Thickness(10, 8, 10, 8);
                b.Click += delegate { ToggleMorePopover(false); act(); };
                _moreItemsHost.Children.Add(b);
            };

            if (!IsImageDominantActive)
            {
                addItem("绝不剧透 · 人物/术语回溯", "Ctrl+Shift+R", delegate { OpenRecallCard(string.Empty); });
            }
            addItem(_loupeActive ? "关闭光学放大镜透镜" : "开启光学放大镜透镜", "L", delegate { ToggleOpticalLoupe(!_loupeActive); });
            addItem("全书彩插与画幅画廊", "G", delegate { OpenIllustrationGallery(); });
            if (!IsImageDominantActive)
            {
                addItem(_ttsSessionActive ? "停止语音听书" : "语音听书朗读", "F5", delegate { ToggleTtsSession(); });
            }
            addItem(_autoTurnActive ? "停止自动翻页" : "开启自动翻页", "A", delegate { ToggleAutoTurn(); });
            addItem("跳转到指定页", "Ctrl+G", delegate { ToggleJumpPopover(true); });
            addItem("上一章 / 下一章", "[ / ]", delegate { JumpToNextChapter(); });
            addItem(_zoomScale > 1.03 ? "复原页面缩放 (100%)" : "放大查看当前页 (150%)", "Ctrl+0", delegate
            {
                if (_zoomScale > 1.03) ResetZoomAndPan(true); else SetZoomScale(1.50, true);
            });
            addItem("导出笔记与书签 (.md)", "", delegate { ExportCurrentBookNotes(); });
            addItem("切换全屏阅读", "F11", delegate { if (FullscreenToggleRequested != null) FullscreenToggleRequested(); });
            addItem("快捷键一览", "F1", delegate { ToggleHelpCard(true); });
        }

        private void ToggleTtsSession()
        {
            if (IsImageDominantActive)
            {
                ShowQuietToast("扫描/PDF 固定版式暂不支持语音朗读", false);
                return;
            }
            if (!_tts.IsAvailable)
            {
                ShowQuietToast("系统未启用 Windows 语音合成服务", false);
                return;
            }
            if (_ttsSessionActive)
            {
                StopTts();
                return;
            }
            StopAutoTurn();
            _ttsSessionActive = true;
            RefreshAssistBar();
            SpeakCurrentSpread();
        }

        private void SpeakCurrentSpread()
        {
            if (!_ttsSessionActive || _paginated == null) return;
            string text;
            if (_effectiveSinglePage)
            {
                text = _paginated.GetPageSpeechText(LeftPageIndex);
            }
            else
            {
                int first = _spreadBaseIndex;
                int second = _spreadBaseIndex + 1;
                string t1 = _paginated.GetPageSpeechText(first);
                string t2 = second < _paginated.Pages.Count ? _paginated.GetPageSpeechText(second) : string.Empty;
                text = (t1 + " " + t2).Trim();
            }
            if (string.IsNullOrWhiteSpace(text))
            {
                OnTtsUtteranceCompleted();
                return;
            }
            _tts.Speak(text);
        }

        private void OnTtsUtteranceCompleted()
        {
            if (!_ttsSessionActive || Visibility != Visibility.Visible || _paginated == null) return;
            if (_spreadBaseIndex + PageStep < _paginated.Pages.Count)
            {
                TurnNextSpread();
            }
            else
            {
                StopTts();
                ShowQuietToast("全书朗读完毕", false);
            }
        }

        private void StopTts()
        {
            _ttsSessionActive = false;
            _tts.Stop();
            RefreshAssistBar();
        }

        private void ToggleAutoTurn()
        {
            if (_autoTurnActive) { StopAutoTurn(); return; }
            StopTts();
            _autoTurnActive = true;
            _autoTurnTimer.Interval = TimeSpan.FromSeconds(_autoTurnSeconds);
            _autoTurnTimer.Start();
            RefreshAssistBar();
        }

        private void StopAutoTurn()
        {
            _autoTurnActive = false;
            _autoTurnTimer.Stop();
            RefreshAssistBar();
        }

        private void RefreshAssistBar()
        {
            _assistBarContent.Children.Clear();
            if (!_ttsSessionActive && !_autoTurnActive)
            {
                _assistBar.Visibility = Visibility.Collapsed;
                return;
            }

            bool night = _theme == ReaderTheme.QuietNight;
            Color ink = night ? Color.FromRgb(214, 211, 203) : Color.FromRgb(35, 33, 30);
            Color accent = night ? Color.FromRgb(200, 141, 98) : Color.FromRgb(158, 90, 60);

            if (_ttsSessionActive)
            {
                _assistBarContent.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = ColorUtil.FrozenBrush(accent), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
                _assistBarContent.Children.Add(new TextBlock { Text = _tts.IsPaused ? "朗读已暂停" : "语音听书中", FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"), FontSize = 11.8, Foreground = ColorUtil.FrozenBrush(ink), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });

                Button pp = CreateGhostSquareButton(new TextBlock { Text = _tts.IsPaused ? "继续" : "暂停", FontSize = 11.5, Foreground = ColorUtil.FrozenBrush(ink) });
                pp.Click += delegate
                {
                    if (_tts.IsPaused) _tts.Resume(); else _tts.Pause();
                    RefreshAssistBar();
                };
                _assistBarContent.Children.Add(pp);

                Button slower = CreateGhostSquareButton(new TextBlock { Text = "慢", FontSize = 11.5, Foreground = ColorUtil.FrozenBrush(ink) });
                slower.Click += delegate { _tts.SetRate(_tts.Rate - 1); NotifySettingsChanged(); RefreshAssistBar(); if (!_tts.IsPaused) SpeakCurrentSpread(); };
                _assistBarContent.Children.Add(slower);

                _assistBarContent.Children.Add(new TextBlock { Text = string.Format("语速 {0:+0;-0;0}", _tts.Rate), FontFamily = new FontFamily("Georgia"), FontSize = 11.2, Foreground = ColorUtil.FrozenBrush(accent), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 2, 0) });

                Button faster = CreateGhostSquareButton(new TextBlock { Text = "快", FontSize = 11.5, Foreground = ColorUtil.FrozenBrush(ink) });
                faster.Click += delegate { _tts.SetRate(_tts.Rate + 1); NotifySettingsChanged(); RefreshAssistBar(); if (!_tts.IsPaused) SpeakCurrentSpread(); };
                _assistBarContent.Children.Add(faster);

                if (_tts.VoiceNames.Count > 1)
                {
                    Button swVoice = CreateGhostSquareButton(new TextBlock { Text = "换声", FontSize = 11.5, Foreground = ColorUtil.FrozenBrush(ink) });
                    swVoice.Click += delegate
                    {
                        _tts.SelectVoice((_tts.VoiceIndex + 1) % _tts.VoiceNames.Count);
                        if (!_tts.IsPaused) SpeakCurrentSpread();
                        ShowQuietToast("语音：" + _tts.VoiceNames[_tts.VoiceIndex], false);
                    };
                    _assistBarContent.Children.Add(swVoice);
                }

                Button stop = CreateGhostSquareButton(new TextBlock { Text = "停止", FontSize = 11.5, Foreground = ColorUtil.FrozenBrush(accent) });
                stop.Click += delegate { StopTts(); };
                _assistBarContent.Children.Add(stop);
            }
            else if (_autoTurnActive)
            {
                _assistBarContent.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = ColorUtil.FrozenBrush(accent), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
                _assistBarContent.Children.Add(new TextBlock { Text = string.Format("自动翻页 · 每 {0} 秒", _autoTurnSeconds), FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"), FontSize = 11.8, Foreground = ColorUtil.FrozenBrush(ink), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });

                Button dec = CreateGhostSquareButton(new TextBlock { Text = "−2s", FontSize = 11.2, Foreground = ColorUtil.FrozenBrush(ink) });
                dec.Click += delegate { _autoTurnSeconds = Math.Max(4, _autoTurnSeconds - 2); _autoTurnTimer.Interval = TimeSpan.FromSeconds(_autoTurnSeconds); RefreshAssistBar(); };
                _assistBarContent.Children.Add(dec);

                Button inc = CreateGhostSquareButton(new TextBlock { Text = "+2s", FontSize = 11.2, Foreground = ColorUtil.FrozenBrush(ink) });
                inc.Click += delegate { _autoTurnSeconds = Math.Min(45, _autoTurnSeconds + 2); _autoTurnTimer.Interval = TimeSpan.FromSeconds(_autoTurnSeconds); RefreshAssistBar(); };
                _assistBarContent.Children.Add(inc);

                Button stop = CreateGhostSquareButton(new TextBlock { Text = "停止", FontSize = 11.5, Foreground = ColorUtil.FrozenBrush(accent) });
                stop.Click += delegate { StopAutoTurn(); };
                _assistBarContent.Children.Add(stop);
            }

            _assistBar.Visibility = Visibility.Visible;
        }

        private void ToggleHelpCard(bool show)
        {
            if (show) { ClosePopovers(); WakeChrome(); }
            _helpBackdrop.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _helpCard.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        #endregion

        #region Bookmarks, Notes & TOC Drawer (with Live TOC Filter)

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
                ShowQuietToast("已取消本页书签", false);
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
                ShowQuietToast("已添加书签", false);
            }

            _audio.PlayDogEarCrease();
            _silkRibbon.Impulse(24.0);
            UpdateBookmarkButtonVisual();
            if (_drawerTabIndex == 1) RefreshDrawerContent();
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
            _dogEarCorner.Update(active, _isVertical, _theme);
            _silkRibbon.UpdateStyle(_theme, active, !_effectiveSinglePage);
        }

        private void RefreshDrawerContent()
        {
            _tocItemsHost.Children.Clear();
            FrameworkElement filterHost = _tocFilterBox.Tag as FrameworkElement;
            if (filterHost != null) filterHost.Visibility = _drawerTabIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
            _exportNotesBtn.Visibility = _drawerTabIndex == 2 ? Visibility.Visible : Visibility.Collapsed;

            if (_drawerTabIndex == 1) PopulateBookmarksList();
            else if (_drawerTabIndex == 2) PopulateNotesList();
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
            Color muted = night ? Color.FromRgb(138, 141, 150) : Color.FromRgb(122, 116, 107);
            Color accent = night ? Color.FromRgb(200, 141, 98) : Color.FromRgb(158, 90, 60);
            string filter = (_tocFilterBox.Text ?? string.Empty).Trim();

            FrameworkElement activeElement = null;
            int shown = 0;

            foreach (ChapterData ch in _parsedEpub.Chapters)
            {
                string disp = _scriptMode == 0 ? ch.Title : ChineseScriptConverter.Convert(ch.Title, _scriptMode);
                if (!string.IsNullOrEmpty(filter) && (disp ?? string.Empty).IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }
                shown++;
                ChapterData captured = ch;
                bool isCurrent = ch.Index == activeChapter;

                DockPanel row = new DockPanel();
                int startP = 0;
                if (_paginated != null) _paginated.ChapterStartPage.TryGetValue(ch.Index, out startP);
                TextBlock pNum = new TextBlock
                {
                    Text = (startP + 1).ToString(),
                    FontFamily = new FontFamily("Georgia"),
                    FontSize = 10.5,
                    Foreground = ColorUtil.FrozenBrush(muted),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 0, 0),
                    Opacity = 0.65
                };
                DockPanel.SetDock(pNum, Dock.Right);
                row.Children.Add(pNum);

                StackPanel leftPart = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                Ellipse dot = new Ellipse
                {
                    Width = 5,
                    Height = 5,
                    Margin = new Thickness(0, 0, 9, 0),
                    Fill = isCurrent ? ColorUtil.FrozenBrush(accent) : Brushes.Transparent,
                    VerticalAlignment = VerticalAlignment.Center
                };
                TextBlock label = new TextBlock
                {
                    Text = disp,
                    FontFamily = new FontFamily("Noto Serif SC, STSong"),
                    FontSize = 12.8,
                    FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = ColorUtil.FrozenBrush(isCurrent ? accent : ink),
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                leftPart.Children.Add(dot);
                leftPart.Children.Add(label);
                row.Children.Add(leftPart);

                Button btn = CreateGhostSquareButton(row);
                btn.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                btn.HorizontalAlignment = HorizontalAlignment.Stretch;
                btn.Padding = new Thickness(8, 8, 8, 8);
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
                if (isCurrent) activeElement = btn;
            }

            if (shown == 0)
            {
                _tocItemsHost.Children.Add(new TextBlock
                {
                    Text = "未找到匹配章节",
                    FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                    FontSize = 12,
                    Foreground = ColorUtil.FrozenBrush(muted),
                    Margin = new Thickness(10, 16, 10, 0)
                });
            }
            else if (activeElement != null && string.IsNullOrEmpty(filter))
            {
                FrameworkElement target = activeElement;
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
                {
                    try { target.BringIntoView(); } catch { }
                }));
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
                    FontSize = 12.5,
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

                Button delBtn = CreateGhostSquareButton(new TextBlock { Text = "×", FontSize = 14, Foreground = ColorUtil.FrozenBrush(muted) });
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

        private void PopulateNotesList()
        {
            bool night = _theme == ReaderTheme.QuietNight;
            Color ink = night ? Color.FromRgb(214, 211, 203) : Color.FromRgb(35, 33, 30);
            Color muted = night ? Color.FromRgb(138, 141, 150) : Color.FromRgb(122, 116, 107);
            Color[] dotCols = new Color[]
            {
                Color.FromRgb(158, 90, 60),
                Color.FromRgb(196, 146, 52),
                Color.FromRgb(86, 134, 98)
            };

            if (_bookItem == null || _bookItem.Highlights == null || _bookItem.Highlights.Count == 0)
            {
                _tocItemsHost.Children.Add(new TextBlock
                {
                    Text = "尚无划线与批注\n在正文中用鼠标拖动选字，即可划线、复制或写下批注",
                    FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                    FontSize = 12.2,
                    Foreground = ColorUtil.FrozenBrush(muted),
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 20,
                    Margin = new Thickness(10, 18, 10, 0)
                });
                return;
            }

            foreach (HighlightEntry hl in _bookItem.Highlights.ToArray())
            {
                HighlightEntry captured = hl;
                int ci = Math.Max(0, Math.Min(2, hl.ColorIndex));

                Grid rowGrid = new Grid { Margin = new Thickness(0, 2, 0, 6) };
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                StackPanel col = new StackPanel();
                StackPanel metaRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                metaRow.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = ColorUtil.FrozenBrush(dotCols[ci]), Margin = new Thickness(0, 0, 6, 0) });
                metaRow.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrEmpty(hl.ChapterTitle) ? "摘录" : hl.ChapterTitle,
                    FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                    FontSize = 10.6,
                    Foreground = ColorUtil.FrozenBrush(muted),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                col.Children.Add(metaRow);

                col.Children.Add(new TextBlock
                {
                    Text = hl.Quote,
                    FontFamily = new FontFamily("Noto Serif SC, STSong"),
                    FontSize = 12.2,
                    Foreground = ColorUtil.FrozenBrush(ink),
                    TextWrapping = TextWrapping.Wrap,
                    MaxHeight = 56,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 4, 0, 0)
                });

                if (!string.IsNullOrWhiteSpace(hl.Note))
                {
                    col.Children.Add(new TextBlock
                    {
                        Text = "注：" + hl.Note,
                        FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                        FontSize = 11.4,
                        Foreground = ColorUtil.FrozenBrush(dotCols[ci]),
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 4, 0, 0)
                    });
                }

                Button jumpBtn = CreateGhostSquareButton(col);
                jumpBtn.HorizontalContentAlignment = HorizontalAlignment.Left;
                jumpBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
                jumpBtn.Padding = new Thickness(8, 7, 8, 7);
                jumpBtn.Click += delegate
                {
                    if (_paginated != null) JumpToPage(_paginated.FindPageForAnchor(captured.StartAnchor()));
                    ToggleToc(false);
                };
                Grid.SetColumn(jumpBtn, 0);
                rowGrid.Children.Add(jumpBtn);

                StackPanel actBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
                Button cardBtn = CreateGhostSquareButton(new TextBlock { Text = "明信片", FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"), FontSize = 10.6, Foreground = ColorUtil.FrozenBrush(dotCols[ci]) });
                cardBtn.ToolTip = "生成实体和纸书摘明信片";
                cardBtn.Padding = new Thickness(5, 4, 5, 4);
                cardBtn.Click += delegate
                {
                    ToggleToc(false);
                    if (PostcardRequested != null) PostcardRequested(_bookItem, captured);
                };
                actBtns.Children.Add(cardBtn);

                Button delBtn = CreateGhostSquareButton(new TextBlock { Text = "×", FontSize = 14, Foreground = ColorUtil.FrozenBrush(muted) });
                delBtn.ToolTip = "删除划线";
                delBtn.Padding = new Thickness(6, 4, 6, 4);
                delBtn.Click += delegate
                {
                    _bookItem.Highlights.Remove(captured);
                    RenderCurrentSpread();
                    RefreshDrawerContent();
                    if (HighlightsChanged != null) HighlightsChanged(_bookItem);
                };
                actBtns.Children.Add(delBtn);
                Grid.SetColumn(actBtns, 1);
                rowGrid.Children.Add(actBtns);

                _tocItemsHost.Children.Add(rowGrid);
            }
        }

        #endregion

        #region Full-Text Search (Ctrl+F)

        public void OpenSearchPanel()
        {
            ClosePopovers();
            ToggleSearchPopover(true);
            if (_parsedEpub != null && _parsedEpub.IsImageDominantBook)
            {
                _searchResultsHost.Children.Clear();
                _searchCountLabel.Text = "扫描/PDF 固定版式暂不支持正文检索，可在目录中按关键词筛选章节";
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
            if (_parsedEpub != null && _parsedEpub.IsImageDominantBook)
            {
                _searchCountLabel.Text = "扫描/PDF 固定版式暂不支持正文检索，可在目录中按关键词筛选章节";
                return;
            }
            string q = (query ?? string.Empty).Trim();
            _activeSearchQuery = q;
            if (string.IsNullOrEmpty(q) || _parsedEpub == null || _paginated == null)
            {
                _searchCountLabel.Text = "输入关键词后按回车搜索全书";
                RenderCurrentSpread();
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
                    if (_scriptMode != 0) plain = ChineseScriptConverter.Convert(plain, _scriptMode);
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

            RenderCurrentSpread();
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
            BitmapSource bmp = _parsedEpub.GetIllustration(imageKey, 3400);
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
            if (next <= 1.01) { _lightboxTranslate.X = 0; _lightboxTranslate.Y = 0; }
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
                Title = "保存插画",
                FileName = System.IO.Path.GetFileNameWithoutExtension(_lightboxImageKey) + ext,
                Filter = "图片文件 (*" + ext + ")|*" + ext + "|所有文件 (*.*)|*.*"
            };
            if (sfd.ShowDialog() == true)
            {
                try { File.WriteAllBytes(sfd.FileName, raw); } catch { }
            }
        }

        #endregion

        #region Signature Desk Craft (Presets, Per-Book Profile, Optical Loupe, Zero-Spoiler Recall, Color Insert Gallery)

        public void JumpToAnchor(ReadingAnchor anchor)
        {
            if (_paginated == null) return;
            JumpToPageCore(_paginated.FindPageForAnchor(anchor), false);
        }

        private void SaveCurrentBookProfile()
        {
            if (_bookItem == null || _applyingBookProfile) return;
            _bookItem.HasCustomProfile = true;
            _bookItem.PrefVertical = _isVertical;
            _bookItem.PrefSinglePage = _preferSinglePage;
            _bookItem.PrefThemeIndex = (int)_theme;
            _bookItem.PrefFontSize = _fontSize;
            _bookItem.PrefLineHeightScale = _lineHeightScale;
            _bookItem.PrefMarginLevel = _marginLevel;
            _bookItem.PrefDarkInvert = _darkInvertFixed;
            _profileBadge.Text = "一书一境 · 已记忆本书";
            if (BookProfileChanged != null) BookProfileChanged(_bookItem);
        }

        private void ApplyReadingPreset(int presetIdx)
        {
            if (_parsedEpub == null) return;
            bool imageBook = IsImageDominantActive;
            bool needRepaginate = false;

            if (imageBook)
            {
                if (presetIdx == 0)
                {
                    // 双页全览
                    if (_preferSinglePage) { _preferSinglePage = false; needRepaginate = true; }
                    _theme = ReaderTheme.PaperWhite;
                    ResetZoomAndPan(false);
                    ShowQuietToast("双页全览", false);
                }
                else if (presetIdx == 1)
                {
                    // 宽幅精读
                    if (!_preferSinglePage) { _preferSinglePage = true; needRepaginate = true; }
                    _theme = ReaderTheme.WarmBunko;
                    SetZoomScale(1.35, true);
                    ShowQuietToast("宽幅精读 · 135%", true);
                }
                else
                {
                    // 墨夜反色
                    _theme = ReaderTheme.QuietNight;
                    _darkInvertFixed = true;
                    ShowQuietToast("墨夜护眼反色", false);
                }
            }
            else
            {
                if (presetIdx == 0)
                {
                    // 文库竖读
                    _isVertical = true;
                    _preferSinglePage = false;
                    _theme = ReaderTheme.WarmBunko;
                    _fontSize = 17.5;
                    _lineHeightScale = 1.85;
                    _marginLevel = 2;
                    _fontIndex = 0;
                    _customFontFamily = string.Empty;
                    needRepaginate = true;
                    ShowQuietToast("已切换：文库竖读", false);
                }
                else if (presetIdx == 1)
                {
                    // 思辨精读 (horizontal wide-margin serif for deep study & annotation)
                    _isVertical = false;
                    _preferSinglePage = false;
                    _theme = ReaderTheme.PaperWhite;
                    _fontSize = 19.0;
                    _lineHeightScale = 2.05;
                    _marginLevel = 1;
                    _fontIndex = 0;
                    _customFontFamily = string.Empty;
                    needRepaginate = true;
                    ShowQuietToast("已切换：思辨精读", false);
                }
                else
                {
                    // 深夜静读
                    _theme = ReaderTheme.QuietNight;
                    _deskLightMode = 3;
                    _fontSize = Math.Max(18.5, _fontSize);
                    _lineHeightScale = 1.95;
                    needRepaginate = true;
                    ShowQuietToast("已切换：深夜静读 · 台灯模式", false);
                }
            }

            if (needRepaginate)
            {
                double w = ActualWidth > 100 ? ActualWidth : 1238.0;
                double h = ActualHeight > 100 ? ActualHeight : 788.0;
                _effectiveSinglePage = _preferSinglePage || w < 780.0;
                double sw, sh;
                ComputeTargetSpreadSize(w, h, _effectiveSinglePage, out sw, out sh);
                RepaginateKeepingAnchor(sw, sh);
            }
            else
            {
                RenderCurrentSpread();
            }

            AdaptAaPanelForBookType();
            ApplyThemeColors();
            NotifySettingsChanged();
        }

        private void SetDeskLightMode(int mode)
        {
            _deskLightMode = Math.Max(0, Math.Min(3, mode));
            _deskLightOverlay.Update(_deskLightMode, _theme);
            ApplyThemeColors();
            NotifySettingsChanged();
        }

        private void SetAmbientSoundMode(int mode)
        {
            _ambientSoundMode = Math.Max(0, Math.Min(3, mode));
            _audio.SetMode(_ambientSoundMode);
            if (_ambientSoundMode == 1) _audio.PlayPageTurn();
            ApplyThemeColors();
            NotifySettingsChanged();
        }

        private void ToggleOpticalLoupe(bool active)
        {
            _loupeActive = active;
            _loupeOverlay.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            if (active)
            {
                ClosePopovers();
                Point ptArea = Mouse.GetPosition(_bookAreaGrid);
                Point ptSpread = Mouse.GetPosition(_spreadGrid);
                if (ptArea.X <= 1 || ptArea.Y <= 1)
                {
                    ptArea = new Point(_bookAreaGrid.ActualWidth * 0.5, _bookAreaGrid.ActualHeight * 0.45);
                    ptSpread = new Point(_spreadGrid.ActualWidth * 0.5, _spreadGrid.ActualHeight * 0.45);
                }
                _loupeOverlay.UpdateAt(ptArea, ptSpread, _bookAreaGrid.ActualWidth, _bookAreaGrid.ActualHeight);
                ShowQuietToast("光学放大镜已开启 · 滚轮调倍 · L 关闭", false);
            }
        }

        private void OnBookAreaMouseMove(object sender, MouseEventArgs e)
        {
            if (!_loupeActive) return;
            _loupeOverlay.UpdateAt(e.GetPosition(_bookAreaGrid), e.GetPosition(_spreadGrid), _bookAreaGrid.ActualWidth, _bookAreaGrid.ActualHeight);
        }

        private ReadingAnchor GetCurrentSpreadEndAnchor()
        {
            if (_paginated == null || _paginated.Pages.Count == 0) return new ReadingAnchor(0, 0, 0);
            int nextIdx = _spreadBaseIndex + PageStep;
            if (nextIdx >= _paginated.Pages.Count)
            {
                return new ReadingAnchor(int.MaxValue, int.MaxValue, int.MaxValue);
            }
            ReadingAnchor nextStart = _paginated.GetAnchorForPage(nextIdx);
            if (nextStart.Offset > 0) return new ReadingAnchor(nextStart.Chapter, nextStart.Block, nextStart.Offset - 1);
            if (nextStart.Block > 0) return new ReadingAnchor(nextStart.Chapter, nextStart.Block - 1, int.MaxValue);
            if (nextStart.Chapter > 0) return new ReadingAnchor(nextStart.Chapter - 1, int.MaxValue, int.MaxValue);
            return new ReadingAnchor(0, 0, 0);
        }

        public void OpenRecallCard(string initialQuery)
        {
            ClosePopovers();
            ToggleRecallPopover(true);
            if (!string.IsNullOrWhiteSpace(initialQuery))
            {
                _recallBox.Text = initialQuery.Trim();
                RunSpoilerSafeRecall(initialQuery.Trim());
            }
            else if (_parsedEpub != null && _parsedEpub.IsImageDominantBook)
            {
                _recallResultsHost.Children.Clear();
                _recallShieldLabel.Text = "扫描/PDF 固定版式不含可索引文本层，可在目录中按关键词检索章节。";
            }
        }

        private void ToggleRecallPopover(bool show)
        {
            if (show) { WakeChrome(); ApplyThemeColors(); }
            _recallBackdrop.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _recallPopover.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (show)
            {
                _recallBox.Focus();
                _recallBox.SelectAll();
            }
        }

        private void RunSpoilerSafeRecall(string query)
        {
            _recallResultsHost.Children.Clear();
            string q = (query ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(q) || _parsedEpub == null || _paginated == null)
            {
                _recallShieldLabel.Text = "输入人物名、地名或专业术语后按回车，严格屏蔽当前页之后的未读剧透";
                return;
            }
            if (_parsedEpub.IsImageDominantBook)
            {
                _recallShieldLabel.Text = "扫描/PDF 固定版式不含可索引文本层。";
                return;
            }

            ReadingAnchor limit = GetCurrentSpreadEndAnchor();
            RecallReport rep = SpoilerSafeRecallEngine.Build(_parsedEpub, q, limit, _scriptMode, 45);

            bool night = _theme == ReaderTheme.QuietNight;
            Color ink = night ? Color.FromRgb(214, 211, 203) : Color.FromRgb(35, 33, 30);
            Color muted = night ? Color.FromRgb(138, 141, 150) : Color.FromRgb(122, 116, 107);
            Color accent = night ? Color.FromRgb(200, 141, 98) : Color.FromRgb(158, 90, 60);
            Color cardBg = night ? Color.FromRgb(40, 43, 50) : Color.FromRgb(245, 241, 234);
            Color hairline = night ? Color.FromRgb(54, 58, 66) : Color.FromRgb(220, 214, 204);

            if (rep.BlockedFutureCount > 0)
            {
                _recallShieldLabel.Text = string.Format("防剧透屏障已锁定 · 已读区间命中 {0} 处 · 已屏蔽后文 {1} 处未读剧透", rep.ReadHitsCount, rep.BlockedFutureCount);
            }
            else
            {
                _recallShieldLabel.Text = string.Format("防剧透屏障已锁定 · 已读区间命中 {0} 处 · 后文暂无未读提及", rep.ReadHitsCount);
            }

            if (rep.Occurrences.Count == 0)
            {
                _recallResultsHost.Children.Add(new TextBlock
                {
                    Text = rep.BlockedFutureCount > 0
                        ? string.Format("「{0}」在当前进度之前尚未登场（已为你拦截后文 {1} 处剧透）。", q, rep.BlockedFutureCount)
                        : string.Format("当前已读进度中未出现「{0}」。", q),
                    FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                    FontSize = 12.2,
                    Foreground = ColorUtil.FrozenBrush(muted),
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 20,
                    Margin = new Thickness(6, 16, 6, 0)
                });
                return;
            }

            foreach (RecallOccurrence occ in rep.Occurrences)
            {
                RecallOccurrence captured = occ;
                Border card = new Border
                {
                    Background = ColorUtil.FrozenBrush(cardBg),
                    BorderBrush = ColorUtil.FrozenBrush(occ.IsFirstAppearance ? accent : hairline),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 0, 0, 7),
                    Cursor = Cursors.Hand
                };
                StackPanel sp = new StackPanel();
                DockPanel head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                if (occ.IsFirstAppearance)
                {
                    Border tag = new Border
                    {
                        Background = ColorUtil.FrozenBrush(accent),
                        CornerRadius = new CornerRadius(4),
                        Padding = new Thickness(6, 1, 6, 1),
                        Margin = new Thickness(0, 0, 7, 0)
                    };
                    tag.Child = new TextBlock { Text = "首次登场", FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"), FontSize = 10, Foreground = Brushes.White };
                    DockPanel.SetDock(tag, Dock.Left);
                    head.Children.Add(tag);
                }
                head.Children.Add(new TextBlock
                {
                    Text = occ.ChapterTitle,
                    FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                    FontSize = 10.8,
                    Foreground = ColorUtil.FrozenBrush(occ.IsFirstAppearance ? accent : muted),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                sp.Children.Add(head);
                sp.Children.Add(new TextBlock
                {
                    Text = occ.Snippet,
                    FontFamily = new FontFamily("Noto Serif SC, STSong"),
                    FontSize = 12.4,
                    Foreground = ColorUtil.FrozenBrush(ink),
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 20
                });
                card.Child = sp;
                card.MouseLeftButtonUp += delegate
                {
                    JumpToPage(_paginated.FindPageForAnchor(new ReadingAnchor(captured.ChapterIndex, captured.BlockIndex, captured.CharOffset)));
                    ToggleRecallPopover(false);
                };
                _recallResultsHost.Children.Add(card);
            }
        }

        public void OpenIllustrationGallery()
        {
            if (_parsedEpub == null || _paginated == null) return;
            ClosePopovers();
            ToggleOpticalLoupe(false);
            _galleryWrap.Children.Clear();
            _galleryTitle.Text = string.Format("《{0}》全书彩插与画幅画廊", _bookItem != null ? _bookItem.Title : _parsedEpub.Title);

            int plateCount = 0;
            if (_parsedEpub.IsFixedPageBook && _parsedEpub.FixedPageProvider != null)
            {
                int total = _parsedEpub.FixedPageProvider.PageCount;
                int limit = Math.Min(total, 36);
                int stride = Math.Max(1, total / Math.Max(1, limit));
                for (int p = 0; p < total && plateCount < 36; p += stride)
                {
                    int capturedP = p;
                    BitmapSource bmp = _parsedEpub.FixedPageProvider.RenderPage(p, 360);
                    if (bmp == null) continue;
                    string label = string.Format("第 {0} 页", p + 1);
                    AddGalleryCard(bmp, label, null, delegate { CloseIllustrationGallery(); JumpToPage(capturedP); });
                    plateCount++;
                }
                _gallerySubtitle.Text = string.Format("固定版式画幅预览（抽样 {0} / 共 {1} 页）· 点击直达该页", plateCount, total);
            }
            else
            {
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int c = 0; c < _parsedEpub.Chapters.Count; c++)
                {
                    ChapterData ch = _parsedEpub.Chapters[c];
                    for (int b = 0; b < ch.Blocks.Count; b++)
                    {
                        ContentBlock blk = ch.Blocks[b];
                        if (blk.Type != ContentBlockType.Illustration || string.IsNullOrEmpty(blk.ImageKey)) continue;
                        if (seen.Contains(blk.ImageKey)) continue;
                        seen.Add(blk.ImageKey);
                        BitmapSource thumb = _parsedEpub.GetIllustration(blk.ImageKey, 460);
                        if (thumb == null) continue;
                        int capC = c;
                        int capB = b;
                        string capKey = blk.ImageKey;
                        string capTitle = string.IsNullOrEmpty(ch.Title) ? string.Format("插画 {0}", plateCount + 1) : ch.Title;
                        AddGalleryCard(thumb, capTitle, capKey, delegate
                        {
                            CloseIllustrationGallery();
                            JumpToPage(_paginated.FindPageForAnchor(new ReadingAnchor(capC, capB, 0)));
                        });
                        plateCount++;
                        if (plateCount >= 48) break;
                    }
                    if (plateCount >= 48) break;
                }
                _gallerySubtitle.Text = plateCount > 0
                    ? string.Format("共收录 {0} 幅彩插 · 点击画幅直达正文，点击右下按钮高清灯箱端详", plateCount)
                    : "本书正文暂未收录独立插画";
            }

            if (plateCount == 0)
            {
                _galleryWrap.Children.Add(new TextBlock
                {
                    Text = "本书正文为纯文字排本，未包含内页插画。",
                    FontFamily = new FontFamily("Noto Serif SC, STSong"),
                    FontSize = 14,
                    Foreground = ColorUtil.FrozenBrush(Color.FromRgb(166, 160, 150)),
                    Margin = new Thickness(4, 32, 0, 0)
                });
            }

            _galleryOverlay.Visibility = Visibility.Visible;
        }

        private void AddGalleryCard(BitmapSource thumb, string caption, string lightboxKey, Action onJump)
        {
            Border card = new Border
            {
                Width = 216,
                Margin = new Thickness(0, 0, 18, 18),
                Padding = new Thickness(10, 10, 10, 9),
                CornerRadius = new CornerRadius(8),
                Background = ColorUtil.FrozenBrush(Color.FromRgb(32, 34, 40)),
                BorderBrush = ColorUtil.FrozenBrush(Color.FromRgb(56, 60, 70)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            StackPanel sp = new StackPanel();
            Border frame = new Border
            {
                Height = 248,
                CornerRadius = new CornerRadius(4),
                Background = ColorUtil.FrozenBrush(Color.FromRgb(22, 23, 27)),
                ClipToBounds = true
            };
            Image img = new Image { Source = thumb, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            frame.Child = img;
            sp.Children.Add(frame);

            DockPanel footer = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            if (!string.IsNullOrEmpty(lightboxKey))
            {
                Button lbBtn = CreateGhostSquareButton(new TextBlock
                {
                    Text = "灯箱",
                    FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                    FontSize = 10.6,
                    Foreground = ColorUtil.FrozenBrush(Color.FromRgb(200, 141, 98))
                });
                lbBtn.Padding = new Thickness(6, 2, 6, 2);
                lbBtn.Click += delegate(object s, RoutedEventArgs e)
                {
                    e.Handled = true;
                    OpenLightbox(lightboxKey);
                };
                DockPanel.SetDock(lbBtn, Dock.Right);
                footer.Children.Add(lbBtn);
            }
            footer.Children.Add(new TextBlock
            {
                Text = caption,
                FontFamily = new FontFamily("Noto Serif SC, STSong"),
                FontSize = 11.8,
                Foreground = ColorUtil.FrozenBrush(Color.FromRgb(224, 220, 212)),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            sp.Children.Add(footer);
            card.Child = sp;
            card.MouseLeftButtonUp += delegate { onJump(); };
            _galleryWrap.Children.Add(card);
        }

        private void CloseIllustrationGallery()
        {
            _galleryOverlay.Visibility = Visibility.Collapsed;
            _galleryWrap.Children.Clear();
        }

        public void ShowRecallForCheck(string query)
        {
            if (query == null) { ToggleRecallPopover(false); return; }
            OpenRecallCard(query);
        }

        public void ShowGalleryForCheck(bool show)
        {
            if (show) OpenIllustrationGallery(); else CloseIllustrationGallery();
        }

        public void SetLoupeForCheck(bool active)
        {
            ToggleOpticalLoupe(active);
            if (active)
            {
                // Position directly over the left page's serif typography & amber highlight for clear magnification demo
                Point spreadPt = new Point(_spreadGrid.ActualWidth * 0.28, _spreadGrid.ActualHeight * 0.42);
                Point areaPt = _spreadGrid.TranslatePoint(spreadPt, _bookAreaGrid);
                _loupeOverlay.UpdateAt(areaPt, spreadPt, _bookAreaGrid.ActualWidth, _bookAreaGrid.ActualHeight);
            }
        }

        public void SetDeskLightForCheck(int mode)
        {
            SetDeskLightMode(mode);
        }

        public void EnsureBookmarkFoldedForCheck()
        {
            if (FindBookmarkOnCurrentSpread() == null) ToggleCurrentBookmark();
            _toastPill.Visibility = Visibility.Collapsed;
        }

        #endregion

        #region Typography & Settings Controls

        public void SetVerticalLayout(bool vertical)
        {
            if (_isVertical == vertical || _parsedEpub == null) return;
            _isVertical = vertical;
            ApplyThemeColors();
            RepaginateKeepingAnchor(_spreadGrid.Width, _spreadGrid.Height);
            NotifySettingsChanged();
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
            SaveCurrentBookProfile();
        }

        public void SetFontSize(double nextSize, bool showToast)
        {
            double clamped = Math.Max(12.0, Math.Min(36.0, Math.Round(nextSize * 2.0) / 2.0));
            if (Math.Abs(clamped - _fontSize) < 0.05 || _parsedEpub == null) return;
            _fontSize = clamped;
            _fontSlider.SetRangeAndValue(12.0, 36.0, _fontSize);
            RepaginateKeepingAnchor(_spreadGrid.Width, _spreadGrid.Height);
            NotifySettingsChanged();
            if (showToast) ShowQuietToast(string.Format("字号 {0:0.#} pt", _fontSize), false);
        }

        private void AdjustFontSize(double delta)
        {
            SetFontSize(_fontSize + delta, true);
        }

        private void SetLineHeightScale(double scale)
        {
            if (Math.Abs(scale - _lineHeightScale) < 0.02 || _parsedEpub == null) return;
            _lineHeightScale = scale;
            ApplyThemeColors();
            RepaginateKeepingAnchor(_spreadGrid.Width, _spreadGrid.Height);
            NotifySettingsChanged();
        }

        private void SetMarginLevel(int lvl)
        {
            if (lvl == _marginLevel || _parsedEpub == null) return;
            _marginLevel = Math.Max(0, Math.Min(2, lvl));
            ApplyThemeColors();
            RepaginateKeepingAnchor(_spreadGrid.Width, _spreadGrid.Height);
            NotifySettingsChanged();
        }

        private void SetBoldText(bool bold)
        {
            if (_boldText == bold || _parsedEpub == null) return;
            _boldText = bold;
            ApplyThemeColors();
            RepaginateKeepingAnchor(_spreadGrid.Width, _spreadGrid.Height);
            NotifySettingsChanged();
        }

        private void SetChineseScriptMode(int mode)
        {
            if (_scriptMode == mode || _parsedEpub == null) return;
            _scriptMode = Math.Max(0, Math.Min(2, mode));
            ApplyThemeColors();
            RepaginateKeepingAnchor(_spreadGrid.Width, _spreadGrid.Height);
            NotifySettingsChanged();
        }

        private void SetDarkInvertFixed(bool invert)
        {
            if (_darkInvertFixed == invert) return;
            _darkInvertFixed = invert;
            ApplyThemeColors();
            RenderCurrentSpread();
            NotifySettingsChanged();
        }

        private void SetFontFamilyIndex(int idx)
        {
            if (_parsedEpub == null) return;
            _fontIndex = idx;
            _customFontFamily = string.Empty;
            _updatingFontCombo = true;
            _systemFontCombo.SelectedIndex = 0;
            _updatingFontCombo = false;
            ApplyThemeColors();
            RepaginateKeepingAnchor(_spreadGrid.Width, _spreadGrid.Height);
            NotifySettingsChanged();
        }

        public void SetThemeForCheck(ReaderTheme theme)
        {
            SetReaderTheme(theme, true);
        }

        private void SetReaderTheme(ReaderTheme theme, bool notify)
        {
            _theme = theme;
            ApplyThemeColors();
            RenderCurrentSpread();
            if (notify) NotifySettingsChanged();
        }

        private void NotifySettingsChanged()
        {
            SaveCurrentBookProfile();
            _globalTheme = _theme;
            _globalFontSize = _fontSize;
            _globalLineHeight = _lineHeightScale;
            _globalMarginLevel = _marginLevel;
            _globalVertical = _isVertical;
            _globalDarkInvert = _darkInvertFixed;

            if (SettingsChanged != null) SettingsChanged(_theme, _fontSize, _fontIndex, _isVertical);
            if (ExtendedSettingsChanged != null)
            {
                ExtendedSettingsChanged(new LibraryState
                {
                    ReaderThemeIndex = (int)_theme,
                    ReaderFontSize = _fontSize,
                    ReaderFontIndex = _fontIndex,
                    ReaderLineHeightScale = _lineHeightScale,
                    ReaderMarginLevel = _marginLevel,
                    ReaderBoldText = _boldText,
                    ReaderCustomFontFamily = _customFontFamily,
                    ChineseScriptMode = _scriptMode,
                    DarkInvertFixedPages = _darkInvertFixed,
                    DeskLightMode = _deskLightMode,
                    AmbientSoundMode = _ambientSoundMode,
                    TtsRate = _tts.Rate,
                    VerticalLayout = _isVertical
                });
            }
        }

        public void ShowDrawerTabForCheck(int tabIndex, bool show)
        {
            _drawerTabIndex = Math.Max(0, Math.Min(2, tabIndex));
            ToggleToc(show);
        }

        private void ToggleToc(bool show)
        {
            if (show) { RefreshDrawerContent(); ApplyThemeColors(); WakeChrome(); }
            _tocBackdrop.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _tocDrawer.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        public void ShowAaPopoverForCheck(bool show)
        {
            ToggleAaPopover(show);
        }

        private void ToggleAaPopover(bool show)
        {
            if (show) { AdaptAaPanelForBookType(); ApplyThemeColors(); WakeChrome(); }
            _popoverBackdrop.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _aaPopover.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ClosePopovers()
        {
            ToggleToc(false);
            ToggleAaPopover(false);
            ToggleSearchPopover(false);
            ToggleRecallPopover(false);
            ToggleMorePopover(false);
            ToggleJumpPopover(false);
            ToggleHelpCard(false);
        }

        private void ApplyThemeColors()
        {
            bool night = _theme == ReaderTheme.QuietNight;
            bool white = _theme == ReaderTheme.PaperWhite;
            bool sage = _theme == ReaderTheme.SageMist;

            Color canvasCol = night
                ? Color.FromRgb(22, 23, 26)
                : (sage ? Color.FromRgb(218, 227, 217)
                : (white ? Color.FromRgb(244, 241, 234) : Color.FromRgb(234, 226, 214)));
            Background = ColorUtil.FrozenBrush(canvasCol);
            _grainOverlay.Background = BookTextureFactory.GetPaperGrainBrush(night);

            Color ink = night ? Color.FromRgb(214, 211, 203) : (sage ? Color.FromRgb(33, 40, 35) : Color.FromRgb(35, 33, 30));
            Color muted = night ? Color.FromRgb(138, 141, 150) : (sage ? Color.FromRgb(104, 118, 108) : Color.FromRgb(122, 116, 107));
            Color accent = night ? Color.FromRgb(200, 141, 98) : Color.FromRgb(158, 90, 60);
            Color surface = night ? Color.FromRgb(34, 36, 41) : (sage ? Color.FromRgb(238, 244, 237) : Color.FromRgb(250, 248, 244));
            Color hairline = night ? Color.FromRgb(50, 54, 62) : (sage ? Color.FromRgb(196, 208, 195) : Color.FromRgb(216, 211, 200));
            Color trackBg = night ? Color.FromRgb(44, 47, 54) : (sage ? Color.FromRgb(222, 231, 221) : Color.FromRgb(236, 233, 226));

            _backChevron.Stroke = ColorUtil.FrozenBrush(ink);
            _backLabel.Foreground = ColorUtil.FrozenBrush(ink);
            _histBackLabel.Foreground = ColorUtil.FrozenBrush(accent);
            _headerTitle.Foreground = ColorUtil.FrozenBrush(ink);
            _searchIcon.Stroke = ColorUtil.FrozenBrush(ink);
            _tocIcon.Stroke = ColorUtil.FrozenBrush(ink);
            _aaLabel.Foreground = ColorUtil.FrozenBrush(ink);
            _moreLabel.Foreground = ColorUtil.FrozenBrush(ink);
            _progressLabel.Foreground = ColorUtil.FrozenBrush(muted);
            _readStatsLabel.Foreground = ColorUtil.FrozenBrush(muted);
            UpdateBookmarkButtonVisual();

            _toolCluster.Background = ColorUtil.FrozenBrush(surface);
            _toolCluster.BorderBrush = ColorUtil.FrozenBrush(hairline);

            Color paper = BookTextureFactory.GetPaperColor(_theme);
            _bookSheetShadow.Background = ColorUtil.FrozenBrush(paper);
            _bookSheetShadow.BorderBrush = ColorUtil.FrozenBrush(night ? Color.FromArgb(32, 255, 255, 255) : Color.FromArgb(36, 122, 114, 102));
            _centerCrease.Background = ColorUtil.FrozenBrush(night ? Color.FromArgb(52, 0, 0, 0) : Color.FromArgb(28, 60, 48, 36));

            _progressBar.UpdateStyle(night ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(36, 122, 116, 107), accent, accent, _isVertical);
            _fontSlider.UpdateStyle(night ? Color.FromArgb(46, 255, 255, 255) : Color.FromArgb(42, 122, 116, 107), accent, accent);
            _zoomSlider.UpdateStyle(night ? Color.FromArgb(46, 255, 255, 255) : Color.FromArgb(42, 122, 116, 107), accent, accent);

            // Style opaque popovers & sheets
            Border[] panels = new Border[] { _aaPopover, _morePopover, _tocDrawer, _searchPopover, _recallPopover, _jumpPopover, _noteSheet, _helpCard, _selectionBar, _toastPill, _assistBar };
            foreach (Border p in panels)
            {
                p.Background = ColorUtil.FrozenBrush(surface);
                p.BorderBrush = ColorUtil.FrozenBrush(hairline);
                System.Windows.Documents.TextElement.SetForeground(p, ColorUtil.FrozenBrush(ink));
            }
            _deskLightOverlay.Update(_deskLightMode, _theme);
            _profileBadge.Foreground = ColorUtil.FrozenBrush(accent);
            _advancedToggleBtn.BorderBrush = ColorUtil.FrozenBrush(hairline);
            _advancedToggleBtn.Foreground = ColorUtil.FrozenBrush(muted);
            _recallShieldBadge.Background = ColorUtil.FrozenBrush(night ? Color.FromArgb(40, 200, 141, 98) : Color.FromArgb(24, 158, 90, 60));
            _recallShieldBadge.BorderBrush = ColorUtil.FrozenBrush(night ? Color.FromArgb(88, 200, 141, 98) : Color.FromArgb(72, 158, 90, 60));
            _recallShieldLabel.Foreground = ColorUtil.FrozenBrush(accent);
            _toastLabel.Foreground = ColorUtil.FrozenBrush(ink);
            TextBlock resetTb = _toastResetBtn.Tag as TextBlock;
            if (resetTb != null) resetTb.Foreground = ColorUtil.FrozenBrush(accent);
            _jumpHintLabel.Foreground = ColorUtil.FrozenBrush(muted);
            _noteQuotePreview.Foreground = ColorUtil.FrozenBrush(ink);
            _exportNotesBtn.BorderBrush = ColorUtil.FrozenBrush(hairline);
            _exportNotesBtn.Foreground = ColorUtil.FrozenBrush(ink);

            Color boxBg = night ? Color.FromRgb(26, 28, 32) : Colors.White;
            TextBox[] boxes = new TextBox[] { _searchBox, _recallBox, _tocFilterBox, _jumpPageBox, _noteInputBox };
            foreach (TextBox tb in boxes)
            {
                tb.Background = ColorUtil.FrozenBrush(boxBg);
                tb.Foreground = ColorUtil.FrozenBrush(ink);
                tb.CaretBrush = ColorUtil.FrozenBrush(ink);
                tb.BorderBrush = ColorUtil.FrozenBrush(hairline);
            }
            _searchCountLabel.Foreground = ColorUtil.FrozenBrush(muted);
            _fontSizeLabel.Foreground = ColorUtil.FrozenBrush(ink);
            _zoomPctLabel.Foreground = ColorUtil.FrozenBrush(ink);

            Border[] tracks = new Border[] { _presetTrack, _deskLightTrack, _audioTrack, _dirTrack, _pageModeTrack, _drawerTabTrack, _sizeTrack, _lineTrack, _marginTrack, _fontTrack, _weightTrack, _scriptTrack, _zoomTrack, _zoomPresetTrack, _darkInvertTrack };
            foreach (Border tr in tracks) tr.Background = ColorUtil.FrozenBrush(trackBg);

            Color activePillBg = night ? Color.FromRgb(56, 60, 68) : Color.FromRgb(255, 254, 251);
            bool imgB = IsImageDominantActive;
            bool p1Act = imgB ? (!_preferSinglePage && _theme != ReaderTheme.QuietNight && Math.Abs(_zoomScale - 1.0) < 0.08) : (_isVertical && _theme == ReaderTheme.WarmBunko);
            bool p2Act = imgB ? (_preferSinglePage && _theme != ReaderTheme.QuietNight) : (!_isVertical && _theme == ReaderTheme.PaperWhite);
            bool p3Act = _theme == ReaderTheme.QuietNight;
            StyleTrackSegment(_preset1Btn, p1Act, activePillBg, ink, muted);
            StyleTrackSegment(_preset2Btn, p2Act, activePillBg, ink, muted);
            StyleTrackSegment(_preset3Btn, p3Act, activePillBg, ink, muted);
            for (int li = 0; li < 4; li++) StyleTrackSegment(_deskLightBtns[li], _deskLightMode == li, activePillBg, ink, muted);
            for (int ai = 0; ai < 4; ai++) StyleTrackSegment(_audioBtns[ai], _ambientSoundMode == ai, activePillBg, ink, muted);
            StyleTrackSegment(_layoutVerticalBtn, _isVertical, activePillBg, ink, muted);
            StyleTrackSegment(_layoutHorizontalBtn, !_isVertical, activePillBg, ink, muted);
            StyleTrackSegment(_dualPageBtn, !_preferSinglePage, activePillBg, ink, muted);
            StyleTrackSegment(_singlePageBtn, _preferSinglePage, activePillBg, ink, muted);
            StyleTrackSegment(_tabTocBtn, _drawerTabIndex == 0, activePillBg, ink, muted);
            StyleTrackSegment(_tabBookmarksBtn, _drawerTabIndex == 1, activePillBg, ink, muted);
            StyleTrackSegment(_tabNotesBtn, _drawerTabIndex == 2, activePillBg, ink, muted);

            bool usingPresetFont = string.IsNullOrWhiteSpace(_customFontFamily);
            StyleTrackSegment(_fontSerifBtn, usingPresetFont && _fontIndex == 0, activePillBg, ink, muted);
            StyleTrackSegment(_fontSansBtn, usingPresetFont && _fontIndex == 1, activePillBg, ink, muted);
            StyleTrackSegment(_fontKaiBtn, usingPresetFont && _fontIndex == 2, activePillBg, ink, muted);
            StyleTrackSegment(_fontFangBtn, usingPresetFont && _fontIndex == 3, activePillBg, ink, muted);

            StyleTrackSegment(_lineTightBtn, _lineHeightScale < 1.65, activePillBg, ink, muted);
            StyleTrackSegment(_lineMedBtn, _lineHeightScale >= 1.65 && _lineHeightScale <= 2.02, activePillBg, ink, muted);
            StyleTrackSegment(_lineWideBtn, _lineHeightScale > 2.02, activePillBg, ink, muted);

            StyleTrackSegment(_marginWideBtn, _marginLevel == 0, activePillBg, ink, muted);
            StyleTrackSegment(_marginStdBtn, _marginLevel == 1, activePillBg, ink, muted);
            StyleTrackSegment(_marginBunkoBtn, _marginLevel == 2, activePillBg, ink, muted);

            StyleTrackSegment(_weightNormBtn, !_boldText, activePillBg, ink, muted);
            StyleTrackSegment(_weightBoldBtn, _boldText, activePillBg, ink, muted);

            StyleTrackSegment(_scriptOrigBtn, _scriptMode == 0, activePillBg, ink, muted);
            StyleTrackSegment(_scriptSimpBtn, _scriptMode == 1, activePillBg, ink, muted);
            StyleTrackSegment(_scriptTradBtn, _scriptMode == 2, activePillBg, ink, muted);

            StyleTrackSegment(_fontDecBtn, false, activePillBg, ink, ink);
            StyleTrackSegment(_fontIncBtn, false, activePillBg, ink, ink);
            StyleTrackSegment(_zoomOutBtn, false, activePillBg, ink, ink);
            StyleTrackSegment(_zoomInBtn, false, activePillBg, ink, ink);
            StyleTrackSegment(_zoomFitBtn, Math.Abs(_zoomScale - 1.0) < 0.05, activePillBg, ink, muted);
            StyleTrackSegment(_zoom140Btn, Math.Abs(_zoomScale - 1.45) < 0.08, activePillBg, ink, muted);
            StyleTrackSegment(_zoom200Btn, Math.Abs(_zoomScale - 2.00) < 0.08, activePillBg, ink, muted);

            StyleTrackSegment(_darkInvertOnBtn, _darkInvertFixed, activePillBg, ink, muted);
            StyleTrackSegment(_darkInvertOffBtn, !_darkInvertFixed, activePillBg, ink, muted);

            StyleTrackSegment(_noteSaveBtn, true, accent, Colors.White, Colors.White);
            StyleTrackSegment(_recallGoBtn, true, accent, Colors.White, Colors.White);

            UpdateConcentricSwatchActive(_swatchWhiteBtn, _theme == ReaderTheme.PaperWhite, accent, hairline);
            UpdateConcentricSwatchActive(_swatchWarmBtn, _theme == ReaderTheme.WarmBunko, accent, hairline);
            UpdateConcentricSwatchActive(_swatchSageBtn, _theme == ReaderTheme.SageMist, accent, hairline);
            UpdateConcentricSwatchActive(_swatchNightBtn, _theme == ReaderTheme.QuietNight, accent, hairline);

            if (_ttsSessionActive || _autoTurnActive) RefreshAssistBar();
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
                FontSize = 10.8,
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
                Height = 27,
                Cursor = Cursors.Hand,
                FontFamily = new FontFamily(fontFam),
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
