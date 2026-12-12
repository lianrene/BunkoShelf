using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace BunkoShelf
{
    /// <summary>
    /// Interactive 3D folded paper corner bookmark (真实折页角书签) perched on the outer top corner of the book spread.
    /// Click to fold/unfold with physical paper shadow and crease depth.
    /// </summary>
    internal class DogEarCornerElement : FrameworkElement
    {
        private bool _isFolded;
        private bool _isHovered;
        private bool _onLeftCorner;
        private ReaderTheme _theme;

        public event Action FoldToggleRequested;

        public DogEarCornerElement()
        {
            Width = 54;
            Height = 54;
            Cursor = Cursors.Hand;
            ToolTip = "点击折起 / 展开纸角书签 (Ctrl+D)";

            MouseEnter += delegate { _isHovered = true; InvalidateVisual(); };
            MouseLeave += delegate { _isHovered = false; InvalidateVisual(); };
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (FoldToggleRequested != null) FoldToggleRequested();
                e.Handled = true;
            };
        }

        public void Update(bool folded, bool onLeftCorner, ReaderTheme theme)
        {
            _isFolded = folded;
            _onLeftCorner = onLeftCorner;
            _theme = theme;
            HorizontalAlignment = onLeftCorner ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            VerticalAlignment = VerticalAlignment.Top;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (!_isFolded && !_isHovered) return;

            double w = ActualWidth;
            double size = _isFolded ? (_isHovered ? 38.0 : 34.0) : 20.0;
            bool night = _theme == ReaderTheme.QuietNight;
            Color paper = BookTextureFactory.GetPaperColor(_theme);
            Color underSheet = night ? ColorUtil.Darken(paper, 0.28) : ColorUtil.Darken(paper, 0.085);
            Color flapLight = night ? ColorUtil.Lighten(paper, 0.09) : ColorUtil.Lighten(paper, 0.02);
            Color flapDark = night ? ColorUtil.Darken(paper, 0.06) : ColorUtil.Darken(paper, 0.065);
            Color accentSeal = night ? Color.FromArgb(145, 200, 141, 98) : Color.FromArgb(135, 158, 90, 60);

            if (_onLeftCorner)
            {
                // Underlying exposed corner triangle (next sheet beneath)
                StreamGeometry cutGeo = new StreamGeometry();
                using (StreamGeometryContext ctx = cutGeo.Open())
                {
                    ctx.BeginFigure(new Point(0, 0), true, true);
                    ctx.LineTo(new Point(size, 0), true, false);
                    ctx.LineTo(new Point(0, size), true, false);
                }
                cutGeo.Freeze();
                dc.DrawGeometry(ColorUtil.FrozenBrush(underSheet), null, cutGeo);

                // Cast shadow triangle below folded flap
                StreamGeometry shGeo = new StreamGeometry();
                using (StreamGeometryContext ctx = shGeo.Open())
                {
                    ctx.BeginFigure(new Point(size, 0), true, true);
                    ctx.LineTo(new Point(size + 3.5, size + 4.5), true, false);
                    ctx.LineTo(new Point(0, size), true, false);
                }
                shGeo.Freeze();
                dc.DrawGeometry(ColorUtil.FrozenBrush(Color.FromArgb(night ? (byte)95 : (byte)42, 16, 12, 8)), null, shGeo);

                // Folded-back paper flap
                StreamGeometry flapGeo = new StreamGeometry();
                using (StreamGeometryContext ctx = flapGeo.Open())
                {
                    ctx.BeginFigure(new Point(size, 0), true, true);
                    ctx.LineTo(new Point(size, size), true, false);
                    ctx.LineTo(new Point(0, size), true, false);
                }
                flapGeo.Freeze();
                LinearGradientBrush flapGrad = new LinearGradientBrush(flapDark, flapLight, new Point(0, 0), new Point(1, 1));
                flapGrad.Freeze();
                Pen creasePen = new Pen(ColorUtil.FrozenBrush(_isFolded ? accentSeal : Color.FromArgb(75, 120, 112, 102)), 0.9);
                creasePen.Freeze();
                dc.DrawGeometry(flapGrad, creasePen, flapGeo);
            }
            else
            {
                // Outer top-right corner fold
                StreamGeometry cutGeo = new StreamGeometry();
                using (StreamGeometryContext ctx = cutGeo.Open())
                {
                    ctx.BeginFigure(new Point(w, 0), true, true);
                    ctx.LineTo(new Point(w - size, 0), true, false);
                    ctx.LineTo(new Point(w, size), true, false);
                }
                cutGeo.Freeze();
                dc.DrawGeometry(ColorUtil.FrozenBrush(underSheet), null, cutGeo);

                StreamGeometry shGeo = new StreamGeometry();
                using (StreamGeometryContext ctx = shGeo.Open())
                {
                    ctx.BeginFigure(new Point(w - size, 0), true, true);
                    ctx.LineTo(new Point(w - size - 3.5, size + 4.5), true, false);
                    ctx.LineTo(new Point(w, size), true, false);
                }
                shGeo.Freeze();
                dc.DrawGeometry(ColorUtil.FrozenBrush(Color.FromArgb(night ? (byte)95 : (byte)42, 16, 12, 8)), null, shGeo);

                StreamGeometry flapGeo = new StreamGeometry();
                using (StreamGeometryContext ctx = flapGeo.Open())
                {
                    ctx.BeginFigure(new Point(w - size, 0), true, true);
                    ctx.LineTo(new Point(w - size, size), true, false);
                    ctx.LineTo(new Point(w, size), true, false);
                }
                flapGeo.Freeze();
                LinearGradientBrush flapGrad = new LinearGradientBrush(flapDark, flapLight, new Point(1, 0), new Point(0, 1));
                flapGrad.Freeze();
                Pen creasePen = new Pen(ColorUtil.FrozenBrush(_isFolded ? accentSeal : Color.FromArgb(75, 120, 112, 102)), 0.9);
                creasePen.Freeze();
                dc.DrawGeometry(flapGrad, creasePen, flapGeo);
            }
        }
    }

    /// <summary>
    /// Tactile woven silk bookmark ribbon draped down the book's center spine gutter
    /// with lightweight damped pendulum physics whenever a page turns or the cursor brushes past.
    /// </summary>
    internal class SilkRibbonElement : FrameworkElement
    {
        private double _angleDeg;
        private double _angularVel;
        private long _lastTicks;
        private bool _animating;
        private ReaderTheme _theme;
        private bool _hasBookmark;

        public SilkRibbonElement()
        {
            Width = 34;
            Height = 168;
            HorizontalAlignment = HorizontalAlignment.Center;
            VerticalAlignment = VerticalAlignment.Top;
            IsHitTestVisible = false;
        }

        public void UpdateStyle(ReaderTheme theme, bool hasBookmark, bool visible)
        {
            _theme = theme;
            _hasBookmark = hasBookmark;
            Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            InvalidateVisual();
        }

        public void Impulse(double kickVelocity)
        {
            if (Visibility != Visibility.Visible) return;
            _angularVel += kickVelocity;
            if (!_animating)
            {
                _animating = true;
                _lastTicks = DateTime.UtcNow.Ticks;
                CompositionTarget.Rendering += OnRenderTick;
            }
        }

        public void StopAnimation()
        {
            if (_animating)
            {
                _animating = false;
                CompositionTarget.Rendering -= OnRenderTick;
            }
            _angleDeg = 0;
            _angularVel = 0;
        }

        private void OnRenderTick(object sender, EventArgs e)
        {
            long now = DateTime.UtcNow.Ticks;
            double dt = Math.Min(0.035, Math.Max(0.004, (now - _lastTicks) / 10000000.0));
            _lastTicks = now;

            // Damped harmonic pendulum (gentle silk motion)
            const double stiffness = 36.0;
            const double damping = 3.8;
            double acc = -stiffness * _angleDeg - damping * _angularVel;
            _angularVel += acc * dt;
            _angleDeg += _angularVel * dt;
            _angleDeg = Math.Max(-14.0, Math.Min(14.0, _angleDeg));

            InvalidateVisual();

            if (Math.Abs(_angleDeg) < 0.04 && Math.Abs(_angularVel) < 0.08)
            {
                _angleDeg = 0;
                _angularVel = 0;
                _animating = false;
                CompositionTarget.Rendering -= OnRenderTick;
                InvalidateVisual();
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double cx = ActualWidth * 0.5;
            double rw = 8.5;
            double len = _hasBookmark ? 148.0 : 96.0;
            bool night = _theme == ReaderTheme.QuietNight;

            dc.PushTransform(new RotateTransform(_angleDeg, cx, 0));

            // Cast shadow onto paper gutter
            StreamGeometry sh = BuildRibbonGeo(cx + 2.2, 0, rw, len + 2.0);
            dc.DrawGeometry(ColorUtil.FrozenBrush(Color.FromArgb(night ? (byte)90 : (byte)36, 12, 8, 6)), null, sh);

            // Woven crimson-terracotta silk body
            Color cBase = _hasBookmark
                ? (night ? Color.FromRgb(184, 96, 74) : Color.FromRgb(154, 66, 54))
                : (night ? Color.FromRgb(126, 86, 68) : Color.FromRgb(156, 114, 92));
            Color cLight = ColorUtil.Lighten(cBase, 0.16);
            Color cDark = ColorUtil.Darken(cBase, 0.18);

            LinearGradientBrush silk = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
            silk.GradientStops.Add(new GradientStop(cDark, 0.0));
            silk.GradientStops.Add(new GradientStop(cLight, 0.34));
            silk.GradientStops.Add(new GradientStop(cBase, 0.68));
            silk.GradientStops.Add(new GradientStop(cDark, 1.0));
            silk.Freeze();

            StreamGeometry body = BuildRibbonGeo(cx, 0, rw, len);
            dc.DrawGeometry(silk, null, body);

            // Delicate center stitched sheen thread
            Pen stitch = new Pen(ColorUtil.FrozenBrush(Color.FromArgb(45, 255, 245, 230)), 0.6);
            stitch.Freeze();
            dc.DrawLine(stitch, new Point(cx, 2), new Point(cx, len - 14));

            dc.Pop();
        }

        private static StreamGeometry BuildRibbonGeo(double cx, double top, double w, double len)
        {
            double hw = w * 0.5;
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext ctx = g.Open())
            {
                ctx.BeginFigure(new Point(cx - hw, top), true, true);
                ctx.LineTo(new Point(cx + hw, top), true, false);
                ctx.LineTo(new Point(cx + hw, top + len), true, false);
                ctx.LineTo(new Point(cx, top + len - 9.0), true, false); // classic V-cut swallowtail notch
                ctx.LineTo(new Point(cx - hw, top + len), true, false);
            }
            g.Freeze();
            return g;
        }
    }

    /// <summary>
    /// Subtle architectural desk atmosphere lighting (晨窗斜光 / 黄昏暖阳 / 雨夜台灯) cast across the reading space.
    /// Zero distraction, low opacity, 100% Warm Mineral &amp; Washi faithful.
    /// </summary>
    internal class DeskLightOverlayElement : FrameworkElement
    {
        private int _mode; // 0=none, 1=morning window shafts, 2=sunset warm wash, 3=night study lamp
        private ReaderTheme _theme;

        public DeskLightOverlayElement()
        {
            IsHitTestVisible = false;
        }

        public void Update(int mode, ReaderTheme theme)
        {
            _mode = mode;
            _theme = theme;
            Visibility = mode == 0 ? Visibility.Collapsed : Visibility.Visible;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth;
            double h = ActualHeight;
            if (w < 100 || h < 100 || _mode == 0) return;
            bool night = _theme == ReaderTheme.QuietNight;

            if (_mode == 1)
            {
                // Morning diagonal window-mullion sun shafts (ultra subtle warm sunlit panes)
                byte a = night ? (byte)11 : (byte)26;
                LinearGradientBrush shaft = new LinearGradientBrush(
                    Color.FromArgb(a, 255, 246, 224),
                    Color.FromArgb(0, 255, 246, 224),
                    new Point(0.0, 0.0), new Point(0.85, 0.85));
                shaft.Freeze();

                StreamGeometry g1 = new StreamGeometry();
                using (StreamGeometryContext ctx = g1.Open())
                {
                    ctx.BeginFigure(new Point(w * 0.04, 0), true, true);
                    ctx.LineTo(new Point(w * 0.26, 0), true, false);
                    ctx.LineTo(new Point(w * 0.62, h), true, false);
                    ctx.LineTo(new Point(w * 0.34, h), true, false);
                }
                g1.Freeze();
                dc.DrawGeometry(shaft, null, g1);

                StreamGeometry g2 = new StreamGeometry();
                using (StreamGeometryContext ctx = g2.Open())
                {
                    ctx.BeginFigure(new Point(w * 0.34, 0), true, true);
                    ctx.LineTo(new Point(w * 0.50, 0), true, false);
                    ctx.LineTo(new Point(w * 0.86, h), true, false);
                    ctx.LineTo(new Point(w * 0.68, h), true, false);
                }
                g2.Freeze();
                dc.DrawGeometry(shaft, null, g2);
            }
            else if (_mode == 2)
            {
                // Warm golden-hour sunset glow from upper-right
                RadialGradientBrush sun = new RadialGradientBrush
                {
                    Center = new Point(0.84, 0.14),
                    GradientOrigin = new Point(0.84, 0.14),
                    RadiusX = 0.72,
                    RadiusY = 0.78
                };
                sun.GradientStops.Add(new GradientStop(Color.FromArgb(night ? (byte)22 : (byte)32, 232, 168, 102), 0.0));
                sun.GradientStops.Add(new GradientStop(Color.FromArgb(0, 232, 168, 102), 1.0));
                sun.Freeze();
                dc.DrawRectangle(sun, null, new Rect(0, 0, w, h));
            }
            else if (_mode == 3)
            {
                // Warm desk-lamp pool centered over the open book with soft outer vignette
                RadialGradientBrush lamp = new RadialGradientBrush
                {
                    Center = new Point(0.5, 0.48),
                    GradientOrigin = new Point(0.5, 0.44),
                    RadiusX = 0.62,
                    RadiusY = 0.66
                };
                lamp.GradientStops.Add(new GradientStop(Color.FromArgb(night ? (byte)20 : (byte)14, 248, 212, 152), 0.0));
                lamp.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.58));
                lamp.GradientStops.Add(new GradientStop(Color.FromArgb(night ? (byte)96 : (byte)38, 14, 12, 10), 1.0));
                lamp.Freeze();
                dc.DrawRectangle(lamp, null, new Rect(0, 0, w, h));
            }
        }
    }

    /// <summary>
    /// Precision Optical Reading Loupe (光学放大镜透镜, shortcut 'L') designed specifically for
    /// inspecting dense footnotes, diagrams, and scanned EPUB / PDF pages without breaking the spread!
    /// </summary>
    internal class OpticalLoupeOverlay : Border
    {
        private readonly VisualBrush _brush;
        private readonly TextBlock _magBadge;
        private double _magnification;

        public double Magnification { get { return _magnification; } }

        public OpticalLoupeOverlay(Visual targetSpread)
        {
            _magnification = 2.25;
            Width = 286;
            Height = 196;
            CornerRadius = new CornerRadius(10);
            BorderThickness = new Thickness(1.5);
            BorderBrush = ColorUtil.FrozenBrush(Color.FromRgb(158, 90, 60));
            HorizontalAlignment = HorizontalAlignment.Left;
            VerticalAlignment = VerticalAlignment.Top;
            IsHitTestVisible = false;
            Visibility = Visibility.Collapsed;
            Effect = new DropShadowEffect
            {
                Color = Color.FromRgb(18, 15, 12),
                BlurRadius = 26,
                ShadowDepth = 8,
                Opacity = 0.28
            };

            _brush = new VisualBrush(targetSpread)
            {
                ViewboxUnits = BrushMappingMode.Absolute,
                Stretch = Stretch.Fill
            };
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

            Grid inner = new Grid { ClipToBounds = true };
            Border lensGlass = new Border
            {
                CornerRadius = new CornerRadius(8.5),
                Background = _brush
            };
            inner.Children.Add(lensGlass);

            // Subtle optical hairline reticle + magnification indicator
            _magBadge = new TextBlock
            {
                Text = "2.2× 透镜 · 滚轮调倍 · L 关闭",
                FontFamily = new FontFamily("Segoe UI Variable Text, Noto Sans SC"),
                FontSize = 9.8,
                Foreground = ColorUtil.FrozenBrush(Color.FromRgb(250, 248, 244)),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 8, 6),
                Padding = new Thickness(6, 2, 6, 2),
                Background = ColorUtil.FrozenBrush(Color.FromArgb(165, 28, 26, 24))
            };
            inner.Children.Add(_magBadge);
            Child = inner;
        }

        public void SetMagnification(double mag)
        {
            _magnification = Math.Max(1.6, Math.Min(3.8, Math.Round(mag, 2)));
            _magBadge.Text = string.Format("{0:0.0}× 透镜 · 滚轮调倍 · L 关闭", _magnification);
        }

        public void UpdateAt(Point ptInArea, Point ptInSpread, double areaW, double areaH)
        {
            double vw = Width / _magnification;
            double vh = Height / _magnification;
            _brush.Viewbox = new Rect(ptInSpread.X - vw * 0.5, ptInSpread.Y - vh * 0.5, vw, vh);

            double lx = Math.Max(10.0, Math.Min(areaW - Width - 10.0, ptInArea.X - Width * 0.5));
            double ly = Math.Max(10.0, Math.Min(areaH - Height - 10.0, ptInArea.Y - Height * 0.5));
            Margin = new Thickness(lx, ly, 0, 0);
        }
    }

    /// <summary>
    /// Interactive carved cinnabar-red Ex Libris / "阅毕" seal displayed on the 3D Editorial Spec Sheet.
    /// Click to stamp or clear the finished seal!
    /// </summary>
    internal class VermilionSealElement : FrameworkElement
    {
        private string _text;
        private bool _solid;

        public event Action Clicked;

        public VermilionSealElement()
        {
            Width = 36;
            Height = 36;
            _text = "藏书";
            Cursor = Cursors.Hand;
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (Clicked != null) Clicked();
                e.Handled = true;
            };
        }

        public void Update(string text, bool solidFinished)
        {
            _text = string.IsNullOrWhiteSpace(text) ? "藏书" : text.Trim();
            _solid = solidFinished;
            ToolTip = solidFinished ? "已加盖「阅毕」朱砂章（点击可撤销）" : "点击加盖「阅毕」朱砂章";
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (ActualWidth < 8 || ActualHeight < 8) return;
            ExcerptPostcardRenderer.DrawVermilionSeal(dc, new Rect(0, 0, ActualWidth, ActualHeight), _text, _solid);
        }
    }
}
