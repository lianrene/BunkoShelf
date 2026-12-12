using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace BunkoShelf
{
    /// <summary>
    /// Global Cross-Book Commonplace Wall ("案头书摘墙") — collects every highlight and annotation
    /// across the entire library as tactile Washi cards, with direct book jump and 1-click Excerpt Postcard export.
    /// </summary>
    public class CommonplaceWallView : Grid
    {
        private readonly Border _grainOverlay;
        private readonly TextBox _filterBox;
        private readonly TextBlock _filterPlaceholder;
        private readonly TextBlock _summaryLabel;
        private readonly Button _filterAllBtn;
        private readonly Button _filterTerraBtn;
        private readonly Button _filterAmberBtn;
        private readonly Button _filterMossBtn;
        private readonly Button _exportAllBtn;
        private readonly WrapPanel _cardsWrap;

        // Postcard Preview Modal (Washi sheet)
        private readonly Border _postcardBackdrop;
        private readonly Border _postcardModal;
        private readonly Image _postcardPreviewImg;
        private readonly Button _pcToggleThemeBtn;
        private readonly Button _pcCopyBtn;
        private readonly Button _pcSaveBtn;
        private BookItem _previewBook;
        private HighlightEntry _previewHighlight;
        private bool _previewDark;
        private BitmapSource _previewBitmap;

        private GalleryPalette _palette;
        private List<BookItem> _books;
        private string _ownerSealName;
        private int _colorFilter; // -1 = all, 0/1/2

        public event Action<BookItem, HighlightEntry> OpenQuoteRequested;
        public event Action<BookItem, HighlightEntry> DeleteQuoteRequested;
        public event Action<BookItem, HighlightEntry> PostcardRequested;

        public CommonplaceWallView()
        {
            _palette = GalleryPalette.For(GalleryAtmosphere.DaylightGallery);
            _books = new List<BookItem>();
            _ownerSealName = "藏书";
            _colorFilter = -1;
            Visibility = Visibility.Collapsed;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            _grainOverlay = new Border { IsHitTestVisible = false };
            Children.Add(_grainOverlay);

            DockPanel mainDock = new DockPanel { Margin = new Thickness(56, 20, 56, 24) };

            // Top quiet filter bar
            DockPanel filterBar = new DockPanel { Margin = new Thickness(0, 0, 0, 20) };

            StackPanel leftFilters = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Grid boxHost = new Grid { Width = 240, Height = 30 };
            _filterBox = new TextBox
            {
                Height = 30,
                Padding = new Thickness(10, 4, 10, 4),
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 12,
                BorderThickness = new Thickness(1),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            _filterPlaceholder = new TextBlock
            {
                Text = "检索全库书摘、批注或书名…",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11.6,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0),
                IsHitTestVisible = false,
                Opacity = 0.55
            };
            _filterBox.TextChanged += delegate
            {
                _filterPlaceholder.Visibility = string.IsNullOrEmpty(_filterBox.Text) ? Visibility.Visible : Visibility.Collapsed;
                RebuildCards();
            };
            boxHost.Children.Add(_filterBox);
            boxHost.Children.Add(_filterPlaceholder);
            leftFilters.Children.Add(boxHost);

            _filterAllBtn = MakeChipButton("全部", null, delegate { _colorFilter = -1; RebuildCards(); ApplyPalette(); });
            _filterAllBtn.Margin = new Thickness(12, 0, 0, 0);
            _filterTerraBtn = MakeChipButton("赤陶", Color.FromRgb(158, 90, 60), delegate { _colorFilter = 0; RebuildCards(); ApplyPalette(); });
            _filterTerraBtn.Margin = new Thickness(6, 0, 0, 0);
            _filterAmberBtn = MakeChipButton("琥珀", Color.FromRgb(196, 146, 52), delegate { _colorFilter = 1; RebuildCards(); ApplyPalette(); });
            _filterAmberBtn.Margin = new Thickness(6, 0, 0, 0);
            _filterMossBtn = MakeChipButton("苔藓", Color.FromRgb(86, 134, 98), delegate { _colorFilter = 2; RebuildCards(); ApplyPalette(); });
            _filterMossBtn.Margin = new Thickness(6, 0, 0, 0);

            leftFilters.Children.Add(_filterAllBtn);
            leftFilters.Children.Add(_filterTerraBtn);
            leftFilters.Children.Add(_filterAmberBtn);
            leftFilters.Children.Add(_filterMossBtn);

            DockPanel.SetDock(leftFilters, Dock.Left);
            filterBar.Children.Add(leftFilters);

            StackPanel rightBar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            _summaryLabel = new TextBlock
            {
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 14, 0)
            };
            _exportAllBtn = MakeChipButton("导出全库书摘 (.md)", null, delegate { ExportAllMarkdown(); });
            rightBar.Children.Add(_summaryLabel);
            rightBar.Children.Add(_exportAllBtn);
            DockPanel.SetDock(rightBar, Dock.Right);
            filterBar.Children.Add(rightBar);

            DockPanel.SetDock(filterBar, Dock.Top);
            mainDock.Children.Add(filterBar);

            ScrollViewer scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            _cardsWrap = new WrapPanel { Orientation = Orientation.Horizontal };
            scroll.Content = _cardsWrap;
            mainDock.Children.Add(scroll);

            Children.Add(mainDock);

            // Postcard Preview Modal
            _postcardBackdrop = new Border
            {
                Background = ColorUtil.FrozenBrush(Color.FromArgb(128, 16, 15, 14)),
                Visibility = Visibility.Collapsed
            };
            _postcardBackdrop.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.OriginalSource == _postcardBackdrop) ClosePostcardModal();
            };

            _postcardModal = new Border
            {
                Width = 440,
                Padding = new Thickness(20, 18, 20, 18),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 36, ShadowDepth = 10, Opacity = 0.28 }
            };
            StackPanel pcStack = new StackPanel();
            DockPanel pcHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            TextBlock pcTitle = new TextBlock
            {
                Text = "实体书摘明信片",
                FontFamily = new FontFamily("Noto Serif SC"),
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            Button pcClose = MakeChipButton("关闭", null, delegate { ClosePostcardModal(); });
            DockPanel.SetDock(pcClose, Dock.Right);
            pcHeader.Children.Add(pcClose);
            pcHeader.Children.Add(pcTitle);
            pcStack.Children.Add(pcHeader);

            Border imgFrame = new Border
            {
                Height = 468,
                CornerRadius = new CornerRadius(4),
                ClipToBounds = true,
                Margin = new Thickness(0, 0, 0, 14),
                Effect = new DropShadowEffect { Color = Color.FromRgb(18, 16, 14), BlurRadius = 18, ShadowDepth = 5, Opacity = 0.16 }
            };
            _postcardPreviewImg = new Image { Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(_postcardPreviewImg, BitmapScalingMode.HighQuality);
            imgFrame.Child = _postcardPreviewImg;
            pcStack.Children.Add(imgFrame);

            StackPanel pcActions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            _pcToggleThemeBtn = MakeChipButton("切换暗夜纸卡", null, delegate { _previewDark = !_previewDark; RefreshPostcardPreview(); });
            _pcCopyBtn = MakeChipButton("复制到剪贴板", null, delegate { CopyPostcardToClipboard(); });
            _pcCopyBtn.Margin = new Thickness(8, 0, 8, 0);
            _pcSaveBtn = MakeChipButton("保存高清 PNG", null, delegate { SavePostcardPng(); });
            pcActions.Children.Add(_pcToggleThemeBtn);
            pcActions.Children.Add(_pcCopyBtn);
            pcActions.Children.Add(_pcSaveBtn);
            pcStack.Children.Add(pcActions);

            _postcardModal.Child = pcStack;
            _postcardBackdrop.Child = _postcardModal;
            Children.Add(_postcardBackdrop);

            ApplyPalette();
        }

        public void SetData(List<BookItem> books, GalleryPalette palette, string ownerSealName)
        {
            _books = books ?? new List<BookItem>();
            _palette = palette ?? GalleryPalette.For(GalleryAtmosphere.DaylightGallery);
            _ownerSealName = string.IsNullOrWhiteSpace(ownerSealName) ? "藏书" : ownerSealName;
            ApplyPalette();
            RebuildCards();
        }

        public void OpenPostcardModal(BookItem book, HighlightEntry hl)
        {
            _previewBook = book;
            _previewHighlight = hl;
            _previewDark = _palette.IsDark;
            RefreshPostcardPreview();
            _postcardBackdrop.Visibility = Visibility.Visible;
        }

        public void ClosePostcardModal()
        {
            _postcardBackdrop.Visibility = Visibility.Collapsed;
            _postcardPreviewImg.Source = null;
            _previewBitmap = null;
        }

        public bool IsModalOpen { get { return _postcardBackdrop.Visibility == Visibility.Visible; } }

        private void RefreshPostcardPreview()
        {
            _previewBitmap = ExcerptPostcardRenderer.RenderPostcard(_previewBook, _previewHighlight, _ownerSealName, _previewDark);
            _postcardPreviewImg.Source = _previewBitmap;
            _pcToggleThemeBtn.Content = BuildChipInner(_previewDark ? "切换素宣纸卡" : "切换暗夜纸卡", null);
        }

        private void CopyPostcardToClipboard()
        {
            if (_previewBitmap == null) return;
            try
            {
                Clipboard.SetImage(_previewBitmap);
                _pcCopyBtn.Content = BuildChipInner("已复制图片 ✓", null);
            }
            catch { }
        }

        private void SavePostcardPng()
        {
            if (_previewBitmap == null) return;
            string name = (_previewBook != null ? _previewBook.Title : "轻书柜") + "_书摘明信片.png";
            SaveFileDialog sfd = new SaveFileDialog
            {
                Title = "保存书摘明信片",
                FileName = name,
                Filter = "PNG 图片 (*.png)|*.png"
            };
            if (sfd.ShowDialog() == true)
            {
                try
                {
                    PngBitmapEncoder enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(_previewBitmap));
                    using (FileStream fs = new FileStream(sfd.FileName, FileMode.Create, FileAccess.Write)) enc.Save(fs);
                }
                catch { }
            }
        }

        private void ApplyPalette()
        {
            Background = ColorUtil.FrozenBrush(_palette.Canvas);
            _grainOverlay.Background = BookTextureFactory.GetPaperGrainBrush(_palette.IsDark);
            _filterBox.Background = ColorUtil.FrozenBrush(_palette.ElevatedSurface);
            _filterBox.Foreground = ColorUtil.FrozenBrush(_palette.PrimaryInk);
            _filterBox.CaretBrush = ColorUtil.FrozenBrush(_palette.PrimaryInk);
            _filterBox.BorderBrush = ColorUtil.FrozenBrush(_palette.Hairline);
            _filterPlaceholder.Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk);
            _summaryLabel.Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk);

            _postcardModal.Background = ColorUtil.FrozenBrush(_palette.ElevatedSurface);
            _postcardModal.BorderBrush = ColorUtil.FrozenBrush(_palette.Hairline);
            System.Windows.Documents.TextElement.SetForeground(_postcardModal, ColorUtil.FrozenBrush(_palette.PrimaryInk));

            StyleChip(_filterAllBtn, _colorFilter == -1);
            StyleChip(_filterTerraBtn, _colorFilter == 0);
            StyleChip(_filterAmberBtn, _colorFilter == 1);
            StyleChip(_filterMossBtn, _colorFilter == 2);
            StyleChip(_exportAllBtn, false);
            StyleChip(_pcToggleThemeBtn, false);
            StyleChip(_pcCopyBtn, false);
            StyleChip(_pcSaveBtn, true);
        }

        private void StyleChip(Button btn, bool active)
        {
            btn.Background = active ? ColorUtil.FrozenBrush(_palette.Accent) : ColorUtil.FrozenBrush(_palette.ElevatedSurface);
            btn.BorderBrush = ColorUtil.FrozenBrush(active ? _palette.Accent : _palette.Hairline);
            btn.Foreground = ColorUtil.FrozenBrush(active ? Colors.White : _palette.PrimaryInk);
        }

        private void RebuildCards()
        {
            _cardsWrap.Children.Clear();
            string q = (_filterBox.Text ?? string.Empty).Trim();

            List<Tuple<BookItem, HighlightEntry>> items = new List<Tuple<BookItem, HighlightEntry>>();
            foreach (BookItem b in _books)
            {
                if (b.Highlights == null) continue;
                foreach (HighlightEntry h in b.Highlights)
                {
                    if (_colorFilter >= 0 && h.ColorIndex != _colorFilter) continue;
                    if (!string.IsNullOrEmpty(q))
                    {
                        bool match = (h.Quote ?? string.Empty).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                            || (h.Note ?? string.Empty).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                            || (b.Title ?? string.Empty).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                            || (b.Author ?? string.Empty).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                        if (!match) continue;
                    }
                    items.Add(new Tuple<BookItem, HighlightEntry>(b, h));
                }
            }

            _summaryLabel.Text = string.Format("共收录 {0} 条案头书摘", items.Count);

            if (items.Count == 0)
            {
                _cardsWrap.Children.Add(BuildEmptyWallInvitation());
                return;
            }

            Color[] dotCols = new Color[]
            {
                Color.FromRgb(158, 90, 60),
                Color.FromRgb(196, 146, 52),
                Color.FromRgb(86, 134, 98)
            };

            foreach (Tuple<BookItem, HighlightEntry> pair in items)
            {
                BookItem book = pair.Item1;
                HighlightEntry hl = pair.Item2;
                int ci = Math.Max(0, Math.Min(2, hl.ColorIndex));
                Color spineCol = ColorUtil.ParseHex(book.SpineBgHex, Color.FromRgb(46, 64, 87));

                Border card = new Border
                {
                    Width = 340,
                    Margin = new Thickness(0, 0, 18, 18),
                    CornerRadius = new CornerRadius(10),
                    Background = ColorUtil.FrozenBrush(_palette.ElevatedSurface),
                    BorderBrush = ColorUtil.FrozenBrush(_palette.Hairline),
                    BorderThickness = new Thickness(1),
                    ClipToBounds = true,
                    Effect = new DropShadowEffect { Color = Color.FromRgb(22, 18, 14), BlurRadius = 18, ShadowDepth = 4, Opacity = _palette.IsDark ? 0.24 : 0.08 }
                };

                StackPanel sp = new StackPanel();
                // Thin book-cloth top stripe echoing the source book's spine color!
                sp.Children.Add(new Border { Height = 4, Background = ColorUtil.FrozenBrush(spineCol) });

                StackPanel body = new StackPanel { Margin = new Thickness(18, 14, 18, 14) };

                // Book title + highlight dot
                DockPanel head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
                Ellipse dot = new Ellipse { Width = 7, Height = 7, Fill = ColorUtil.FrozenBrush(dotCols[ci]), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                DockPanel.SetDock(dot, Dock.Left);
                head.Children.Add(dot);
                head.Children.Add(new TextBlock
                {
                    Text = string.Format("《{0}》{1}", book.Title, string.IsNullOrWhiteSpace(hl.ChapterTitle) ? "" : (" · " + hl.ChapterTitle)),
                    FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                    FontSize = 11.2,
                    Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                body.Children.Add(head);

                // Serif Excerpt Quote
                body.Children.Add(new TextBlock
                {
                    Text = hl.Quote,
                    FontFamily = new FontFamily("Noto Serif SC, STSong"),
                    FontSize = 13.8,
                    LineHeight = 23,
                    Foreground = ColorUtil.FrozenBrush(_palette.PrimaryInk),
                    TextWrapping = TextWrapping.Wrap,
                    MaxHeight = 140,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });

                // Optional Annotation Note
                if (!string.IsNullOrWhiteSpace(hl.Note))
                {
                    Border noteBox = new Border
                    {
                        Margin = new Thickness(0, 10, 0, 0),
                        Padding = new Thickness(10, 4, 0, 4),
                        BorderBrush = ColorUtil.FrozenBrush(dotCols[ci]),
                        BorderThickness = new Thickness(2.2, 0, 0, 0),
                        Child = new TextBlock
                        {
                            Text = hl.Note,
                            FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                            FontSize = 12,
                            LineHeight = 19,
                            Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk),
                            TextWrapping = TextWrapping.Wrap
                        }
                    };
                    body.Children.Add(noteBox);
                }

                // Footer hairline actions: Jump to book | Excerpt Postcard | Remove
                Border sep = new Border { Height = 1, Background = ColorUtil.FrozenBrush(_palette.Hairline), Margin = new Thickness(0, 14, 0, 10), Opacity = 0.6 };
                body.Children.Add(sep);

                DockPanel foot = new DockPanel();
                Button delBtn = MakeGhostTextButton("移除", _palette.SecondaryInk, delegate
                {
                    if (DeleteQuoteRequested != null) DeleteQuoteRequested(book, hl);
                    RebuildCards();
                });
                DockPanel.SetDock(delBtn, Dock.Right);
                foot.Children.Add(delBtn);

                StackPanel leftActs = new StackPanel { Orientation = Orientation.Horizontal };
                Button jumpBtn = MakeGhostTextButton("直达原文 →", _palette.Accent, delegate
                {
                    if (OpenQuoteRequested != null) OpenQuoteRequested(book, hl);
                });
                Button cardBtn = MakeGhostTextButton("生成明信片", _palette.PrimaryInk, delegate
                {
                    if (PostcardRequested != null) PostcardRequested(book, hl);
                    else OpenPostcardModal(book, hl);
                });
                cardBtn.Margin = new Thickness(10, 0, 0, 0);
                leftActs.Children.Add(jumpBtn);
                leftActs.Children.Add(cardBtn);
                foot.Children.Add(leftActs);
                body.Children.Add(foot);

                sp.Children.Add(body);
                card.Child = sp;
                _cardsWrap.Children.Add(card);
            }
        }

        private UIElement BuildEmptyWallInvitation()
        {
            Border b = new Border
            {
                Width = 520,
                Padding = new Thickness(32, 28, 32, 28),
                Margin = new Thickness(0, 48, 0, 0),
                CornerRadius = new CornerRadius(10),
                Background = ColorUtil.FrozenBrush(_palette.ElevatedSurface),
                BorderBrush = ColorUtil.FrozenBrush(_palette.Hairline),
                BorderThickness = new Thickness(1)
            };
            StackPanel sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = "案头书摘墙尚待落墨",
                FontFamily = new FontFamily("Noto Serif SC"),
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Foreground = ColorUtil.FrozenBrush(_palette.PrimaryInk)
            });
            sp.Children.Add(new TextBlock
            {
                Text = "在阅读任意藏书时，用鼠标拖选一段文字即可添加三色高亮与批注；\n所有跨书摘录会自动汇集于此，并可一键印制成带原书腰封配色与朱砂藏书印的实体明信片。",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 12.6,
                LineHeight = 22,
                Foreground = ColorUtil.FrozenBrush(_palette.SecondaryInk),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 16)
            });
            Button sampleBtn = MakeChipButton("预览示例明信片", null, delegate
            {
                BookItem sampleBook = _books.FirstOrDefault() ?? new BookItem { Title = "星屑图书馆的管理员", Author = "苍井 朔夜", Publisher = "电击文库", ObiQuote = "案头常读常新" };
                HighlightEntry sampleHl = new HighlightEntry
                {
                    ChapterTitle = "序章 · 初遇之风",
                    Quote = "每一本被认真翻阅过的书，都会在折痕与留白里记住读者当时的呼吸。",
                    Note = "把真正打动自己的句子留在案头，才算是把一本书读成了自己的一部分。"
                };
                if (PostcardRequested != null) PostcardRequested(sampleBook, sampleHl);
                else OpenPostcardModal(sampleBook, sampleHl);
            });
            sampleBtn.HorizontalAlignment = HorizontalAlignment.Left;
            StyleChip(sampleBtn, false);
            sp.Children.Add(sampleBtn);
            b.Child = sp;
            return b;
        }

        private void ExportAllMarkdown()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("# 轻书柜 · 全库案头书摘录\r\n\r\n");
            int count = 0;
            foreach (BookItem b in _books)
            {
                if ((b.Highlights != null && b.Highlights.Count > 0) || (b.Bookmarks != null && b.Bookmarks.Count > 0))
                {
                    sb.Append(NotesExporter.BuildMarkdown(b));
                    sb.Append("\r\n---\r\n\r\n");
                    count++;
                }
            }
            if (count == 0) return;

            SaveFileDialog sfd = new SaveFileDialog
            {
                Title = "导出全库书摘录",
                FileName = "轻书柜_全库书摘.md",
                Filter = "Markdown 文档 (*.md)|*.md"
            };
            if (sfd.ShowDialog() == true)
            {
                try { File.WriteAllText(sfd.FileName, sb.ToString(), Encoding.UTF8); } catch { }
            }
        }

        private static object BuildChipInner(string label, Color? dotColor)
        {
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (dotColor.HasValue)
            {
                sp.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = ColorUtil.FrozenBrush(dotColor.Value), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            }
            sp.Children.Add(new TextBlock
            {
                Text = label,
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11.8,
                VerticalAlignment = VerticalAlignment.Center
            });
            return sp;
        }

        private static Button MakeChipButton(string label, Color? dotColor, Action onClick)
        {
            Button btn = new Button
            {
                Content = BuildChipInner(label, dotColor),
                Height = 30,
                Padding = new Thickness(12, 0, 12, 0),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            bd.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            bd.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            bd.AppendChild(cp);
            btn.Template = new ControlTemplate(typeof(Button)) { VisualTree = bd };
            btn.Click += delegate { if (onClick != null) onClick(); };
            return btn;
        }

        private static Button MakeGhostTextButton(string label, Color fg, Action onClick)
        {
            Button btn = new Button
            {
                Content = new TextBlock
                {
                    Text = label,
                    FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                    FontSize = 11.6,
                    Foreground = ColorUtil.FrozenBrush(fg)
                },
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(4, 2, 4, 2),
                Cursor = Cursors.Hand
            };
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            btn.Template = new ControlTemplate(typeof(Button)) { VisualTree = cp };
            btn.Click += delegate { if (onClick != null) onClick(); };
            btn.MouseEnter += delegate { btn.Opacity = 0.72; };
            btn.MouseLeave += delegate { btn.Opacity = 1.0; };
            return btn;
        }
    }

    /// <summary>
    /// Top-level Washi Excerpt Postcard preview &amp; export modal that floats cleanly above
    /// the Bookshelf, Commonplace Wall, or live open ReaderView.
    /// </summary>
    public class PostcardModalOverlay : Border
    {
        private readonly Border _modal;
        private readonly Image _previewImg;
        private readonly Button _toggleThemeBtn;
        private readonly Button _copyBtn;
        private readonly Button _saveBtn;
        private readonly Button _closeBtn;
        private BookItem _book;
        private HighlightEntry _hl;
        private string _ownerSealName;
        private bool _darkCard;
        private BitmapSource _bitmap;
        private GalleryPalette _palette;

        public PostcardModalOverlay()
        {
            _palette = GalleryPalette.For(GalleryAtmosphere.DaylightGallery);
            Background = ColorUtil.FrozenBrush(Color.FromArgb(128, 16, 15, 14));
            Visibility = Visibility.Collapsed;
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.OriginalSource == this) Hide();
            };

            _modal = new Border
            {
                Width = 440,
                Padding = new Thickness(20, 18, 20, 18),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 36, ShadowDepth = 10, Opacity = 0.28 }
            };
            StackPanel sp = new StackPanel();
            DockPanel hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            _closeBtn = MakeBtn("关闭", delegate { Hide(); });
            DockPanel.SetDock(_closeBtn, Dock.Right);
            hdr.Children.Add(_closeBtn);
            hdr.Children.Add(new TextBlock
            {
                Text = "实体和纸 · 书摘明信片",
                FontFamily = new FontFamily("Noto Serif SC"),
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });
            sp.Children.Add(hdr);

            Border frame = new Border
            {
                Height = 468,
                CornerRadius = new CornerRadius(4),
                ClipToBounds = true,
                Margin = new Thickness(0, 0, 0, 14),
                Effect = new DropShadowEffect { Color = Color.FromRgb(18, 16, 14), BlurRadius = 18, ShadowDepth = 5, Opacity = 0.16 }
            };
            _previewImg = new Image { Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(_previewImg, BitmapScalingMode.HighQuality);
            frame.Child = _previewImg;
            sp.Children.Add(frame);

            StackPanel acts = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            _toggleThemeBtn = MakeBtn("切换暗夜纸卡", delegate { _darkCard = !_darkCard; RenderPreview(); });
            _copyBtn = MakeBtn("复制到剪贴板", delegate { CopyToClipboard(); });
            _copyBtn.Margin = new Thickness(8, 0, 8, 0);
            _saveBtn = MakeBtn("保存高清 PNG", delegate { SavePng(); });
            acts.Children.Add(_toggleThemeBtn);
            acts.Children.Add(_copyBtn);
            acts.Children.Add(_saveBtn);
            sp.Children.Add(acts);

            _modal.Child = sp;
            Child = _modal;
            ApplyTheme(_palette);
        }

        public void ApplyTheme(GalleryPalette pal)
        {
            _palette = pal ?? GalleryPalette.For(GalleryAtmosphere.DaylightGallery);
            _modal.Background = ColorUtil.FrozenBrush(_palette.ElevatedSurface);
            _modal.BorderBrush = ColorUtil.FrozenBrush(_palette.Hairline);
            System.Windows.Documents.TextElement.SetForeground(_modal, ColorUtil.FrozenBrush(_palette.PrimaryInk));
            StyleBtn(_closeBtn, false);
            StyleBtn(_toggleThemeBtn, false);
            StyleBtn(_copyBtn, false);
            StyleBtn(_saveBtn, true);
        }

        public void Show(BookItem book, HighlightEntry hl, GalleryPalette pal, string ownerSealName)
        {
            _book = book;
            _hl = hl;
            _ownerSealName = string.IsNullOrWhiteSpace(ownerSealName) ? "藏书" : ownerSealName;
            ApplyTheme(pal);
            _darkCard = _palette.IsDark;
            _copyBtn.Content = "复制到剪贴板";
            RenderPreview();
            Visibility = Visibility.Visible;
        }

        public void Hide()
        {
            Visibility = Visibility.Collapsed;
            _previewImg.Source = null;
            _bitmap = null;
        }

        private void RenderPreview()
        {
            _bitmap = ExcerptPostcardRenderer.RenderPostcard(_book, _hl, _ownerSealName, _darkCard);
            _previewImg.Source = _bitmap;
            _toggleThemeBtn.Content = _darkCard ? "切换素宣纸卡" : "切换暗夜纸卡";
        }

        private void CopyToClipboard()
        {
            if (_bitmap == null) return;
            try
            {
                Clipboard.SetImage(_bitmap);
                _copyBtn.Content = "已复制图片 ✓";
            }
            catch { }
        }

        private void SavePng()
        {
            if (_bitmap == null) return;
            SaveFileDialog sfd = new SaveFileDialog
            {
                Title = "保存书摘明信片",
                FileName = (_book != null ? _book.Title : "轻书柜") + "_书摘明信片.png",
                Filter = "PNG 图片 (*.png)|*.png"
            };
            if (sfd.ShowDialog() == true)
            {
                try
                {
                    PngBitmapEncoder enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(_bitmap));
                    using (FileStream fs = new FileStream(sfd.FileName, FileMode.Create, FileAccess.Write)) enc.Save(fs);
                }
                catch { }
            }
        }

        private void StyleBtn(Button b, bool primary)
        {
            b.Background = ColorUtil.FrozenBrush(primary ? _palette.Accent : _palette.ElevatedSurface);
            b.BorderBrush = ColorUtil.FrozenBrush(primary ? _palette.Accent : _palette.Hairline);
            b.Foreground = ColorUtil.FrozenBrush(primary ? Colors.White : _palette.PrimaryInk);
        }

        private static Button MakeBtn(string text, Action onClick)
        {
            Button btn = new Button
            {
                Content = text,
                Height = 30,
                Padding = new Thickness(12, 0, 12, 0),
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 11.8,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            bd.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            bd.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            bd.AppendChild(cp);
            btn.Template = new ControlTemplate(typeof(Button)) { VisualTree = bd };
            btn.Click += delegate { if (onClick != null) onClick(); };
            return btn;
        }
    }
}
