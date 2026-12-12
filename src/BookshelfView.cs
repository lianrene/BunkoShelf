using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace BunkoShelf
{
    /// <summary>
    /// Standard 2: "No-Cabinet" Gallery Wall Spine Display.
    /// Zero per-book live BlurEffect/DropShadowEffect overhead (uses frozen gradient brushes for silky 60fps
    /// even with 100+ books), viewport-fixed Museum Caption, and tactile drag-to-reorder spines!
    /// </summary>
    public class BookshelfView : Grid
    {
        private readonly ScrollViewer _scrollViewer;
        private readonly Grid _centerHost;
        private readonly StackPanel _rowsPanel;
        private readonly Border _captionBar;
        private readonly TextBlock _museumCaption;

        private readonly Dictionary<string, Border> _slotMap;
        private readonly Dictionary<string, Border> _contactShadowMap;
        private readonly Dictionary<string, BitmapSource> _spine2DCache;
        private readonly Dictionary<string, BitmapSource> _spine3DCache;
        private readonly Dictionary<string, int> _catalogIndexMap;

        private readonly RadialGradientBrush _contactBrush;
        private readonly LinearGradientBrush _spineSideShadowBrush;

        private List<BookItem> _books;
        private GalleryPalette _palette;
        private string _pulledOutBookId;
        private double _lastLayoutWidth;
        private bool _allowReorder;
        private bool _isFilteredEmpty;

        // Spine drag-to-reorder state
        private BookItem _dragBook;
        private Point _dragStartPt;
        private bool _isDragging;
        private Border _dragHighlightSlot;
        private BookItem _dragTargetBook;
        private bool _dragInsertAfter;

        public event Action<BookItem, Rect, BitmapSource> BookSelected;
        public event Action<BookItem> DirectOpenRequested;
        public event Action<BookItem> EditBookRequested;
        public event Action<BookItem> RelinkBookRequested;
        public event Action<BookItem> RemoveBookRequested;
        public event Action<BookItem, BookItem, bool> BookReordered;
        public event Action ImportRequested;

        public BookshelfView()
        {
            _books = new List<BookItem>();
            _palette = GalleryPalette.For(GalleryAtmosphere.DaylightGallery);
            _slotMap = new Dictionary<string, Border>();
            _contactShadowMap = new Dictionary<string, Border>();
            _spine2DCache = new Dictionary<string, BitmapSource>();
            _spine3DCache = new Dictionary<string, BitmapSource>();
            _catalogIndexMap = new Dictionary<string, int>();
            _allowReorder = true;

            // Pre-built frozen radial contact shadow brush (replaces expensive per-book BlurEffect!)
            _contactBrush = new RadialGradientBrush
            {
                Center = new Point(0.5, 0.5),
                GradientOrigin = new Point(0.5, 0.5),
                RadiusX = 0.50,
                RadiusY = 0.50
            };
            _contactBrush.GradientStops.Add(new GradientStop(Color.FromArgb(200, 18, 15, 12), 0.0));
            _contactBrush.GradientStops.Add(new GradientStop(Color.FromArgb(110, 18, 15, 12), 0.60));
            _contactBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 18, 15, 12), 1.0));
            _contactBrush.Freeze();

            _spineSideShadowBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0.5),
                EndPoint = new Point(1, 0.5)
            };
            _spineSideShadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(36, 18, 15, 12), 0.0));
            _spineSideShadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 18, 15, 12), 1.0));
            _spineSideShadowBrush.Freeze();

            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            Background = Brushes.Transparent;

            _scrollViewer = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Background = Brushes.Transparent,
                Padding = new Thickness(0, 0, 0, 44)
            };

            _centerHost = new Grid
            {
                VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };

            _rowsPanel = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 20, 0, 24)
            };
            _centerHost.Children.Add(_rowsPanel);
            _scrollViewer.Content = _centerHost;
            Children.Add(_scrollViewer);

            // Viewport-fixed Museum Caption (always visible at bottom center regardless of how many rows!)
            _museumCaption = new TextBlock
            {
                FontFamily = new FontFamily("Noto Serif SC, Georgia, Segoe UI Variable Text"),
                FontSize = 12.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _captionBar = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(24, 0, 24, 18),
                Padding = new Thickness(14, 5, 14, 5),
                CornerRadius = new CornerRadius(6),
                Opacity = 0.0,
                IsHitTestVisible = false,
                Child = _museumCaption
            };
            Children.Add(_captionBar);

            SizeChanged += OnViewSizeChanged;
            MouseMove += OnShelfMouseMove;
            MouseLeftButtonUp += OnShelfMouseUp;
        }

        public void SetPalette(GalleryPalette palette)
        {
            _palette = palette ?? GalleryPalette.For(GalleryAtmosphere.DaylightGallery);
            _museumCaption.Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk);
            _captionBar.Background = ColorUtil.FrozenBrush(ColorUtil.WithAlpha(_palette.Canvas, 225));
            RebuildGallery();
        }

        public void SetBooks(List<BookItem> books, bool allowReorder, bool isFilteredEmpty)
        {
            _books = books ?? new List<BookItem>();
            _allowReorder = allowReorder;
            _isFilteredEmpty = isFilteredEmpty;
            _spine2DCache.Clear();
            _spine3DCache.Clear();
            _catalogIndexMap.Clear();
            for (int i = 0; i < _books.Count; i++)
            {
                _catalogIndexMap[_books[i].Id] = i + 1;
            }
            RebuildGallery();
        }

        public void InvalidateBookTexture(string bookId)
        {
            if (string.IsNullOrEmpty(bookId)) return;
            _spine2DCache.Remove(bookId);
            _spine3DCache.Remove(bookId);
        }

        public void SetPulledOutBook(string bookId)
        {
            _pulledOutBookId = bookId;
            foreach (KeyValuePair<string, Border> kv in _slotMap)
            {
                bool isPulled = !string.IsNullOrEmpty(bookId) && kv.Key == bookId;
                Border slot = kv.Value;
                if (slot.Child != null)
                {
                    slot.Child.Opacity = isPulled ? 0.0 : 1.0;
                    slot.Child.IsHitTestVisible = !isPulled;
                }
                slot.Background = Brushes.Transparent;

                Border shadow;
                if (_contactShadowMap.TryGetValue(kv.Key, out shadow))
                {
                    shadow.Opacity = isPulled ? 0.10 : (_palette.IsDark ? 0.65 : 0.45);
                }
            }
        }

        public Rect GetBookScreenRect(string bookId, Visual relativeTo)
        {
            Border slot;
            if (!string.IsNullOrEmpty(bookId) && _slotMap.TryGetValue(bookId, out slot))
            {
                try
                {
                    Point topLeft = slot.TransformToAncestor(relativeTo).Transform(new Point(0, 0));
                    if (slot.ActualWidth > 5 && slot.ActualHeight > 20)
                    {
                        return new Rect(topLeft.X, topLeft.Y, slot.ActualWidth, slot.ActualHeight);
                    }
                }
                catch
                {
                }
            }
            return new Rect(300, 180, 44, 240);
        }

        public BitmapSource GetCachedSpineTexture(BookItem book, bool for3D)
        {
            if (book == null) return null;
            Dictionary<string, BitmapSource> cache = for3D ? _spine3DCache : _spine2DCache;
            BitmapSource tex;
            if (cache.TryGetValue(book.Id, out tex)) return tex;

            int num;
            if (!_catalogIndexMap.TryGetValue(book.Id, out num)) num = 1;
            double w = book.ComputeShelfThicknessDip();
            double h = book.ComputeShelfHeightDip(244.0);
            tex = BookTextureFactory.RenderSpineTexture(book, w, h, num, for3D);
            cache[book.Id] = tex;
            return tex;
        }

        private void OnViewSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (Math.Abs(e.NewSize.Width - _lastLayoutWidth) > 18.0)
            {
                _lastLayoutWidth = e.NewSize.Width;
                RebuildGallery();
            }
            UpdateVerticalCentering();
        }

        private void UpdateVerticalCentering()
        {
            double vh = ActualHeight > 100 ? ActualHeight : 720.0;
            _centerHost.MinHeight = Math.Max(380.0, vh - 48.0);
        }

        private void RebuildGallery()
        {
            _rowsPanel.Children.Clear();
            _slotMap.Clear();
            _contactShadowMap.Clear();
            _museumCaption.Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk);
            _captionBar.Background = ColorUtil.FrozenBrush(ColorUtil.WithAlpha(_palette.Canvas, 225));
            UpdateVerticalCentering();

            if (_books.Count == 0)
            {
                _rowsPanel.Children.Add(_isFilteredEmpty ? BuildNoSearchMatchNotice() : BuildEmptyInvitation());
                return;
            }

            double winW = ActualWidth > 200 ? ActualWidth : 1220.0;
            double maxRowW = Math.Max(300.0, Math.Min(920.0, winW - 140.0));
            const double microGutter = 1.8;
            const double baseBookH = 244.0;

            List<List<BookItem>> rows = new List<List<BookItem>>();
            List<BookItem> cur = new List<BookItem>();
            double used = 0.0;

            foreach (BookItem b in _books)
            {
                double w = b.ComputeShelfThicknessDip();
                if (cur.Count > 0 && used + microGutter + w > maxRowW - 48.0)
                {
                    rows.Add(cur);
                    cur = new List<BookItem>();
                    used = 0.0;
                }
                if (cur.Count > 0) used += microGutter;
                cur.Add(b);
                used += w;
            }
            if (cur.Count > 0) rows.Add(cur);

            for (int r = 0; r < rows.Count; r++)
            {
                UIElement rowVisual = BuildGalleryRow(rows[r], maxRowW, baseBookH, microGutter, r > 0);
                _rowsPanel.Children.Add(rowVisual);
            }

            if (!string.IsNullOrEmpty(_pulledOutBookId))
            {
                SetPulledOutBook(_pulledOutBookId);
            }
        }

        private UIElement BuildGalleryRow(List<BookItem> rowBooks, double datumWidth, double baseBookH, double microGutter, bool addTopSpacing)
        {
            StackPanel rowStack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, addTopSpacing ? 84.0 : 0.0, 0, 0)
            };

            StackPanel spinesPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom
            };

            int i = 0;
            while (i < rowBooks.Count)
            {
                string ser = (rowBooks[i].SeriesName ?? string.Empty).Trim();
                int runEnd = i;
                if (!string.IsNullOrEmpty(ser))
                {
                    while (runEnd + 1 < rowBooks.Count
                        && string.Equals((rowBooks[runEnd + 1].SeriesName ?? string.Empty).Trim(), ser, StringComparison.OrdinalIgnoreCase))
                    {
                        runEnd++;
                    }
                }

                if (runEnd > i)
                {
                    // Authentic architectural Collector's Slipcase (精装系列书盒 / 函套) around consecutive series volumes
                    StackPanel boxSpines = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        VerticalAlignment = VerticalAlignment.Bottom
                    };
                    double totalMm = 0;
                    for (int k = i; k <= runEnd; k++)
                    {
                        boxSpines.Children.Add(BuildBookSpineUnit(rowBooks[k], baseBookH, k > i ? 1.2 : 0.0));
                        totalMm += rowBooks[k].ComputePhysicalThicknessMm();
                    }

                    Color boxFill = _palette.IsDark ? Color.FromRgb(32, 34, 40) : Color.FromRgb(233, 228, 218);
                    Color boxEdge = _palette.IsDark ? Color.FromRgb(64, 68, 78) : Color.FromRgb(196, 189, 176);

                    Grid slipcaseGrid = new Grid
                    {
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Margin = new Thickness(i > 0 ? 10.0 : 0.0, 0, 6.0, 0)
                    };

                    Border boxFrame = new Border
                    {
                        Background = ColorUtil.FrozenBrush(boxFill),
                        BorderBrush = ColorUtil.FrozenBrush(boxEdge),
                        BorderThickness = new Thickness(3.5, 4.5, 3.5, 3.5),
                        CornerRadius = new CornerRadius(3, 3, 1, 1),
                        Padding = new Thickness(2.0, 4.0, 2.0, 0.0),
                        Child = boxSpines,
                        ToolTip = string.Format("精装书盒《{0}》 · 收录 {1} 卷 · 总厚 {2:F1} mm", ser, runEnd - i + 1, totalMm)
                    };

                    Border plaque = new Border
                    {
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(0, -18, 0, 0),
                        Padding = new Thickness(7, 1.5, 7, 1.5),
                        CornerRadius = new CornerRadius(3),
                        Background = ColorUtil.FrozenBrush(_palette.IsDark ? Color.FromRgb(38, 40, 47) : Color.FromRgb(248, 245, 238)),
                        BorderBrush = ColorUtil.FrozenBrush(boxEdge),
                        BorderThickness = new Thickness(0.8),
                        IsHitTestVisible = false,
                        Child = new TextBlock
                        {
                            Text = string.Format("{0} · {1}卷", ser.Length > 10 ? ser.Substring(0, 9) + "…" : ser, runEnd - i + 1),
                            FontFamily = new FontFamily("Noto Serif SC, Segoe UI Variable Text"),
                            FontSize = 9.5,
                            Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk)
                        }
                    };

                    slipcaseGrid.Children.Add(boxFrame);
                    slipcaseGrid.Children.Add(plaque);
                    spinesPanel.Children.Add(slipcaseGrid);
                    i = runEnd + 1;
                }
                else
                {
                    spinesPanel.Children.Add(BuildBookSpineUnit(rowBooks[i], baseBookH, i > 0 ? microGutter : 0.0));
                    i++;
                }
            }
            rowStack.Children.Add(spinesPanel);

            LinearGradientBrush horizonBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0.5),
                EndPoint = new Point(1, 0.5)
            };
            Color hCol = _palette.Hairline;
            horizonBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, hCol.R, hCol.G, hCol.B), 0.0));
            horizonBrush.GradientStops.Add(new GradientStop(hCol, 0.15));
            horizonBrush.GradientStops.Add(new GradientStop(hCol, 0.85));
            horizonBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, hCol.R, hCol.G, hCol.B), 1.0));
            horizonBrush.Freeze();

            Border horizonLine = new Border
            {
                Width = datumWidth,
                Height = 1.0,
                Background = horizonBrush,
                SnapsToDevicePixels = true
            };
            rowStack.Children.Add(horizonLine);

            RadialGradientBrush plinthGlow = new RadialGradientBrush
            {
                Center = new Point(0.5, 0.0),
                GradientOrigin = new Point(0.5, 0.0),
                RadiusX = 0.44,
                RadiusY = 0.92
            };
            byte plinthAlpha = _palette.IsDark ? (byte)42 : (byte)22;
            plinthGlow.GradientStops.Add(new GradientStop(Color.FromArgb(plinthAlpha, 20, 16, 12), 0.0));
            plinthGlow.GradientStops.Add(new GradientStop(Color.FromArgb(0, 20, 16, 12), 1.0));
            plinthGlow.Freeze();

            Border plinthShadow = new Border
            {
                Width = datumWidth,
                Height = 18.0,
                Background = plinthGlow,
                IsHitTestVisible = false
            };
            rowStack.Children.Add(plinthShadow);

            return rowStack;
        }

        private UIElement BuildBookSpineUnit(BookItem book, double baseBookH, double leftMargin)
        {
            double w = book.ComputeShelfThicknessDip();
            double h = book.ComputeShelfHeightDip(baseBookH);
            BitmapSource spine2D = GetCachedSpineTexture(book, false);

            Grid unit = new Grid
            {
                Width = w,
                Height = h,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(leftMargin, 0, 0, 0)
            };

            // Layer 1: Soft gradient contact shadow directly at datum line (ZERO BlurEffect cost!)
            Border contactShadow = new Border
            {
                Width = w + 5.0,
                Height = 6.0,
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(-2.5, 0, -2.5, -3.0),
                Background = _contactBrush,
                Opacity = _palette.IsDark ? 0.65 : 0.45,
                IsHitTestVisible = false
            };
            unit.Children.Add(contactShadow);
            _contactShadowMap[book.Id] = contactShadow;

            // Subtle inter-book right cast shadow (ZERO DropShadowEffect cost!)
            Border sideShadow = new Border
            {
                Width = 4.0,
                Height = h - 2.0,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, -4.0, 0),
                Background = _spineSideShadowBrush,
                Opacity = _palette.IsDark ? 0.85 : 0.55,
                IsHitTestVisible = false
            };
            unit.Children.Add(sideShadow);

            // Stationary slot (stays completely transparent when pulled out; shows accent line during drag-reorder)
            Border slot = new Border
            {
                Width = w,
                Height = h,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Tag = book
            };

            Border bookBody = new Border
            {
                Width = w,
                Height = h,
                CornerRadius = new CornerRadius(1.5, 1.5, 0.5, 0.5),
                ClipToBounds = true,
                Cursor = Cursors.Hand,
                RenderTransform = new TranslateTransform(0, 0)
            };

            Image img = new Image
            {
                Source = spine2D,
                Stretch = Stretch.Fill,
                SnapsToDevicePixels = true
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            bookBody.Child = img;

            bookBody.MouseEnter += delegate
            {
                if (_isDragging) return;
                ShowMuseumCaption(book);
                AnimateLift(bookBody, -6.0);
                contactShadow.Opacity = _palette.IsDark ? 0.35 : 0.22;
            };
            bookBody.MouseLeave += delegate
            {
                if (_isDragging) return;
                ShowMuseumCaption(null);
                AnimateLift(bookBody, 0.0);
                bool isPulled = !string.IsNullOrEmpty(_pulledOutBookId) && _pulledOutBookId == book.Id;
                contactShadow.Opacity = isPulled ? 0.10 : (_palette.IsDark ? 0.65 : 0.45);
            };

            bookBody.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                _dragBook = book;
                _dragStartPt = e.GetPosition(this);
                _isDragging = false;
                _dragTargetBook = null;
                if (_allowReorder) CaptureMouse();
            };

            bookBody.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (_isDragging) return;
                e.Handled = true;
                if (IsMouseCaptured) ReleaseMouseCapture();
                _dragBook = null;
                TriggerSelectBook(book);
            };

            ContextMenu menu = new ContextMenu();
            if (book.IsMissing)
            {
                MenuItem miRelink = new MenuItem { Header = "重新定位电子书文件…" };
                miRelink.Click += delegate { if (RelinkBookRequested != null) RelinkBookRequested(book); };
                menu.Items.Add(miRelink);
            }
            else
            {
                MenuItem miOpen = new MenuItem { Header = "翻开阅读" };
                miOpen.Click += delegate { if (DirectOpenRequested != null) DirectOpenRequested(book); };
                menu.Items.Add(miOpen);
            }

            MenuItem miEdit = new MenuItem { Header = "编辑书目与外观…" };
            miEdit.Click += delegate { if (EditBookRequested != null) EditBookRequested(book); };
            menu.Items.Add(miEdit);
            menu.Items.Add(new Separator());

            MenuItem miRemove = new MenuItem { Header = "从书架移除" };
            miRemove.Click += delegate { if (RemoveBookRequested != null) RemoveBookRequested(book); };
            menu.Items.Add(miRemove);
            bookBody.ContextMenu = menu;

            slot.Child = bookBody;
            unit.Children.Add(slot);
            _slotMap[book.Id] = slot;
            return unit;
        }

        private void TriggerSelectBook(BookItem book)
        {
            if (book.IsMissing)
            {
                if (RelinkBookRequested != null) RelinkBookRequested(book);
                return;
            }
            Visual root = (this.Parent as Visual) ?? this;
            Rect rect = GetBookScreenRect(book.Id, root);
            BitmapSource spine3D = GetCachedSpineTexture(book, true);
            if (BookSelected != null)
            {
                BookSelected(book, rect, spine3D);
            }
        }

        private void OnShelfMouseMove(object sender, MouseEventArgs e)
        {
            if (_dragBook == null || !_allowReorder || e.LeftButton != MouseButtonState.Pressed) return;
            Point pt = e.GetPosition(this);
            if (!_isDragging)
            {
                if (Math.Abs(pt.X - _dragStartPt.X) < 7.0 && Math.Abs(pt.Y - _dragStartPt.Y) < 7.0) return;
                _isDragging = true;
                Cursor = Cursors.SizeWE;
                Border draggedSlot;
                if (_slotMap.TryGetValue(_dragBook.Id, out draggedSlot) && draggedSlot.Child != null)
                {
                    draggedSlot.Child.Opacity = 0.45;
                }
            }

            ClearDragHighlight();
            BookItem best = null;
            Border bestSlot = null;
            bool after = false;
            double bestDist = double.MaxValue;

            foreach (KeyValuePair<string, Border> kv in _slotMap)
            {
                Border sl = kv.Value;
                BookItem bi = sl.Tag as BookItem;
                if (bi == null || bi.Id == _dragBook.Id) continue;
                try
                {
                    Point tl = sl.TransformToAncestor(this).Transform(new Point(0, 0));
                    Rect r = new Rect(tl.X, tl.Y, sl.ActualWidth, sl.ActualHeight);
                    if (pt.Y < r.Top - 36 || pt.Y > r.Bottom + 36) continue;
                    double cx = r.Left + r.Width * 0.5;
                    double d = Math.Abs(pt.X - cx);
                    if (d < bestDist && d < 120.0)
                    {
                        bestDist = d;
                        best = bi;
                        bestSlot = sl;
                        after = pt.X > cx;
                    }
                }
                catch
                {
                }
            }

            if (bestSlot != null && best != null)
            {
                _dragTargetBook = best;
                _dragInsertAfter = after;
                _dragHighlightSlot = bestSlot;
                bestSlot.BorderBrush = ColorUtil.FrozenBrush(_palette.Accent);
                bestSlot.BorderThickness = after ? new Thickness(0, 0, 2.5, 0) : new Thickness(2.5, 0, 0, 0);
            }
        }

        private void OnShelfMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_dragBook == null) return;
            BookItem dragged = _dragBook;
            BookItem target = _dragTargetBook;
            bool after = _dragInsertAfter;
            bool wasDragging = _isDragging;

            _dragBook = null;
            _dragTargetBook = null;
            _isDragging = false;
            Cursor = Cursors.Arrow;
            if (IsMouseCaptured) ReleaseMouseCapture();
            ClearDragHighlight();

            Border draggedSlot;
            if (_slotMap.TryGetValue(dragged.Id, out draggedSlot) && draggedSlot.Child != null)
            {
                draggedSlot.Child.Opacity = 1.0;
            }

            if (wasDragging)
            {
                if (target != null && BookReordered != null)
                {
                    BookReordered(dragged, target, after);
                }
            }
            else
            {
                TriggerSelectBook(dragged);
            }
        }

        private void ClearDragHighlight()
        {
            if (_dragHighlightSlot != null)
            {
                _dragHighlightSlot.BorderThickness = new Thickness(0);
                _dragHighlightSlot.BorderBrush = null;
                _dragHighlightSlot = null;
            }
        }

        private UIElement BuildEmptyInvitation()
        {
            Border card = new Border
            {
                Width = 420,
                Padding = new Thickness(36, 40, 36, 40),
                CornerRadius = new CornerRadius(10),
                BorderBrush = ColorUtil.FrozenBrush(_palette.Hairline),
                BorderThickness = new Thickness(1),
                Background = ColorUtil.FrozenBrush(_palette.ElevatedSurface),
                Cursor = Cursors.Hand
            };
            StackPanel sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(new TextBlock
            {
                Text = "书架尚空",
                FontFamily = new FontFamily("Noto Serif SC, STSong"),
                FontSize = 18,
                Foreground = ColorUtil.FrozenBrush(_palette.PrimaryInk),
                HorizontalAlignment = HorizontalAlignment.Center
            });
            sp.Children.Add(new TextBlock
            {
                Text = "点击此处或拖入 EPUB / TXT / PDF / MOBI / AZW3 / DOCX / MD / CBZ 等电子书上架",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 12.5,
                Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 10, 0, 0)
            });
            card.Child = sp;
            card.MouseLeftButtonUp += delegate { if (ImportRequested != null) ImportRequested(); };
            return card;
        }

        private UIElement BuildNoSearchMatchNotice()
        {
            StackPanel sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(new TextBlock
            {
                Text = "未找到匹配的藏书",
                FontFamily = new FontFamily("Noto Serif SC, STSong"),
                FontSize = 16,
                Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk),
                HorizontalAlignment = HorizontalAlignment.Center
            });
            return sp;
        }

        private void ShowMuseumCaption(BookItem book)
        {
            _captionBar.BeginAnimation(UIElement.OpacityProperty, null);
            if (book == null)
            {
                DoubleAnimation fadeOut = new DoubleAnimation
                {
                    To = 0.0,
                    Duration = TimeSpan.FromMilliseconds(180),
                    FillBehavior = FillBehavior.Stop
                };
                fadeOut.Completed += delegate { _captionBar.Opacity = 0.0; };
                _captionBar.BeginAnimation(UIElement.OpacityProperty, fadeOut);
                return;
            }

            string prog = book.IsMissing
                ? "　·　原文件缺失（点击重新定位）"
                : ((book.IsFinished || book.ReadingProgress >= 0.985)
                    ? "　·　[阅毕]"
                    : (book.ReadingProgress > 0.005 ? string.Format("　·　已读 {0:P0}", book.ReadingProgress) : string.Empty));
            string fmt = string.IsNullOrWhiteSpace(book.Format) ? "EPUB" : book.Format.ToUpperInvariant();
            string pub = string.IsNullOrWhiteSpace(book.Publisher) ? "轻文库" : book.Publisher;
            string pubAndFmt = pub.IndexOf(fmt, StringComparison.OrdinalIgnoreCase) >= 0
                ? pub
                : string.Format("{0} · {1}", pub, fmt);
            string obiExtra = string.IsNullOrWhiteSpace(book.ObiQuote) ? string.Empty : string.Format("　·　「{0}」", book.ObiQuote.Trim());
            _museumCaption.Text = string.Format("《{0}》　{1} 著　·　{2}　·　{3} 页 / {4:F1} mm{5}{6}",
                book.Title,
                string.IsNullOrWhiteSpace(book.Author) ? "佚名" : book.Author,
                pubAndFmt,
                book.PageCount,
                book.ComputePhysicalThicknessMm(),
                prog,
                obiExtra);

            DoubleAnimation fadeIn = new DoubleAnimation
            {
                From = _captionBar.Opacity,
                To = 0.96,
                Duration = TimeSpan.FromMilliseconds(180),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };
            fadeIn.Completed += delegate { _captionBar.Opacity = 0.96; };
            _captionBar.BeginAnimation(UIElement.OpacityProperty, fadeIn);
        }

        private static void AnimateLift(Border card, double targetY)
        {
            TranslateTransform tt = card.RenderTransform as TranslateTransform;
            if (tt == null) return;
            DoubleAnimation anim = new DoubleAnimation
            {
                To = targetY,
                Duration = TimeSpan.FromMilliseconds(200),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            tt.BeginAnimation(TranslateTransform.YProperty, anim);
        }
    }
}
