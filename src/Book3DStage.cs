using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace BunkoShelf
{
    public enum StageMode
    {
        Hidden,
        PullingOut,
        Inspecting,
        Returning,
        Opening,
        FadingOutToReader,
        Closing,
        SinglePageFlip
    }

    public class Book3DStage : Grid
    {
        private const double CameraFovDeg = 22.0;
        private const int PageSegments = 28;

        private readonly Border _backdropVeil;
        private readonly SolidColorBrush _veilBrush;
        private readonly Viewport3D _viewport;
        private readonly PerspectiveCamera _camera;
        private readonly ModelVisual3D _sceneRoot;
        private readonly Model3DGroup _worldGroup;

        // Reused floating backdrop shadow material (ZERO per-frame brush/material allocations!)
        private readonly GeometryModel3D _floatingShadowModel;
        private readonly TranslateTransform3D _floatingShadowTranslate;
        private readonly ScaleTransform3D _floatingShadowScale;
        private readonly ImageBrush _floatingShadowBrush;
        private readonly DiffuseMaterial _floatingShadowMaterial;

        // Articulated 3D book transforms
        private readonly Model3DGroup _bookRootGroup;
        private readonly ScaleTransform3D _bookScale;
        private readonly AxisAngleRotation3D _bookRotX;
        private readonly AxisAngleRotation3D _bookRotY;
        private readonly AxisAngleRotation3D _bookRotZ;
        private readonly TranslateTransform3D _bookTranslate;

        private readonly Model3DGroup _frontCoverGroup;
        private readonly AxisAngleRotation3D _coverHingeRot;
        private GeometryModel3D _frontInnerModel;
        private Material _frontInnerMaterial;

        private readonly GeometryModel3D _rightBedModel;
        private readonly GeometryModel3D _leftBedModel;

        // Reused dynamic cast shadow under turning page (ZERO per-frame brush/material allocations!)
        private readonly MeshGeometry3D _flipShadowMesh;
        private readonly GeometryModel3D _flipShadowModel;
        private readonly LinearGradientBrush _flipShadowBrush;
        private readonly GradientStop _flipShadowPeakStop;
        private readonly DiffuseMaterial _flipShadowMaterial;

        // Single double-sided curved turning page mesh (Material + BackMaterial = 0.0 Z-Fighting!)
        private readonly MeshGeometry3D _turningPageMesh;
        private readonly GeometryModel3D _turningPageModel;

        private readonly Model3DGroup _bodyStaticGroup;

        private StageMode _mode;
        private readonly Stopwatch _clock;
        private double _animStartSec;
        private double _animDurationSec;
        private double _lastFrameSec;
        private bool _renderingHooked;

        private GalleryPalette _palette;

        private bool _rightBound; // true = Japanese Bunkobon 右開き (spine on right, cover opens L->R)
        private double _bookW;
        private double _bookH;
        private double _bookT;
        private Rect _shelfRect;
        private Rect _spreadRect;
        private double _inspectScale;
        private double _inspectCenterX;
        private double _inspectCenterY;

        private double _targetTiltY;
        private double _targetTiltX;
        private double _curTiltY;
        private double _curTiltX;

        private double _openStartX;
        private double _openStartY;
        private double _openStartZ;
        private double _openStartScaleX;
        private double _openStartScaleY;
        private double _openStartScaleZ;
        private double _openStartRotY;
        private double _openStartRotX;

        private bool _flipRightToLeft;

        public event Action InspectEntered;
        public event Action ReturnCompleted;
        public event Action OpenReadyForReader;
        public event Action SingleFlipCompleted;
        public event Action BookClickedWhileInspecting;
        public event Action BackdropClickedWhileInspecting;
        public event Action<double> BackgroundBlurProgressChanged;

        public StageMode Mode
        {
            get { return _mode; }
        }

        public Book3DStage()
        {
            _mode = StageMode.Hidden;
            _clock = Stopwatch.StartNew();
            _palette = GalleryPalette.For(GalleryAtmosphere.DaylightGallery);
            Visibility = Visibility.Collapsed;
            IsHitTestVisible = false;
            Opacity = 1.0;

            _veilBrush = new SolidColorBrush(Color.FromArgb(0, 244, 241, 234));
            _backdropVeil = new Border
            {
                Background = _veilBrush,
                IsHitTestVisible = true
            };
            _backdropVeil.MouseLeftButtonDown += OnBackdropMouseDown;
            Children.Add(_backdropVeil);

            _viewport = new Viewport3D
            {
                ClipToBounds = true,
                IsHitTestVisible = true
            };

            _camera = new PerspectiveCamera
            {
                Position = new Point3D(0, 0, 3200),
                LookDirection = new Vector3D(0, 0, -1),
                UpDirection = new Vector3D(0, 1, 0),
                FieldOfView = CameraFovDeg,
                NearPlaneDistance = 800,
                FarPlaneDistance = 8000
            };
            _viewport.Camera = _camera;

            _worldGroup = new Model3DGroup();
            _worldGroup.Children.Add(new AmbientLight(Color.FromRgb(186, 183, 178)));
            _worldGroup.Children.Add(new DirectionalLight(Color.FromRgb(92, 90, 86), new Vector3D(-0.28, -0.36, -0.89)));
            _worldGroup.Children.Add(new DirectionalLight(Color.FromRgb(42, 43, 48), new Vector3D(0.50, 0.22, -0.84)));

            // Reusable floating shadow behind 3D book
            BitmapSource radialShadowTex = CreateSoftShadowTexture();
            _floatingShadowBrush = new ImageBrush(radialShadowTex)
            {
                Stretch = Stretch.Fill,
                Opacity = 0.0
            };
            _floatingShadowMaterial = new DiffuseMaterial(_floatingShadowBrush);
            _floatingShadowScale = new ScaleTransform3D(1, 1, 1);
            _floatingShadowTranslate = new TranslateTransform3D(0, 0, -165);
            Transform3DGroup shadowTf = new Transform3DGroup();
            shadowTf.Children.Add(_floatingShadowScale);
            shadowTf.Children.Add(_floatingShadowTranslate);
            _floatingShadowModel = new GeometryModel3D
            {
                Geometry = BuildFlatQuad(-0.65, 0.65, -0.62, 0.62, 0.0),
                Material = null,
                Transform = shadowTf
            };
            _worldGroup.Children.Add(_floatingShadowModel);

            // Book transform stack
            _bookScale = new ScaleTransform3D(1, 1, 1);
            _bookRotX = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 0);
            _bookRotY = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 90);
            _bookRotZ = new AxisAngleRotation3D(new Vector3D(0, 0, 1), 0);
            _bookTranslate = new TranslateTransform3D(0, 0, 0);

            Transform3DGroup bookTransform = new Transform3DGroup();
            bookTransform.Children.Add(_bookScale);
            bookTransform.Children.Add(new RotateTransform3D(_bookRotX));
            bookTransform.Children.Add(new RotateTransform3D(_bookRotY));
            bookTransform.Children.Add(new RotateTransform3D(_bookRotZ));
            bookTransform.Children.Add(_bookTranslate);

            _bookRootGroup = new Model3DGroup { Transform = bookTransform };
            _bodyStaticGroup = new Model3DGroup();
            _bookRootGroup.Children.Add(_bodyStaticGroup);

            _rightBedModel = new GeometryModel3D();
            _leftBedModel = new GeometryModel3D();
            _bookRootGroup.Children.Add(_rightBedModel);
            _bookRootGroup.Children.Add(_leftBedModel);

            // Reusable dynamic cast shadow sliding under turning page
            _flipShadowMesh = new MeshGeometry3D
            {
                Positions = new Point3DCollection { new Point3D(0, -1, 0), new Point3D(1, -1, 0), new Point3D(1, 1, 0), new Point3D(0, 1, 0) },
                TextureCoordinates = new PointCollection { new Point(0, 1), new Point(1, 1), new Point(1, 0), new Point(0, 0) },
                TriangleIndices = new Int32Collection { 0, 1, 2, 0, 2, 3 }
            };
            _flipShadowPeakStop = new GradientStop(Color.FromArgb(0, 26, 20, 14), 0.5);
            _flipShadowBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0.5),
                EndPoint = new Point(1, 0.5)
            };
            _flipShadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 26, 20, 14), 0.0));
            _flipShadowBrush.GradientStops.Add(_flipShadowPeakStop);
            _flipShadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 26, 20, 14), 1.0));
            _flipShadowMaterial = new DiffuseMaterial(_flipShadowBrush);
            _flipShadowModel = new GeometryModel3D { Geometry = _flipShadowMesh, Material = null };
            _bookRootGroup.Children.Add(_flipShadowModel);

            _coverHingeRot = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0);
            _frontCoverGroup = new Model3DGroup();
            _bookRootGroup.Children.Add(_frontCoverGroup);

            _turningPageMesh = new MeshGeometry3D();
            InitializeTurningMeshTopology();
            _turningPageModel = new GeometryModel3D { Geometry = _turningPageMesh };
            _bookRootGroup.Children.Add(_turningPageModel);

            _worldGroup.Children.Add(_bookRootGroup);
            _sceneRoot = new ModelVisual3D { Content = _worldGroup };
            _viewport.Children.Add(_sceneRoot);
            _viewport.MouseMove += OnViewportMouseMove;
            _viewport.MouseLeftButtonDown += OnViewportMouseDown;
            Children.Add(_viewport);

            SizeChanged += OnStageSizeChanged;
        }

        public void SetPalette(GalleryPalette palette)
        {
            _palette = palette ?? GalleryPalette.For(GalleryAtmosphere.DaylightGallery);
        }

        /// <summary>
        /// Always reads real parent stage size even while Book3DStage itself is Collapsed (ActualWidth == 0),
        /// fixing the 20px vertical offset on SinglePageFlip and window-resize misalignment!
        /// </summary>
        private void GetViewportSize(out double w, out double h)
        {
            if (ActualWidth > 10 && ActualHeight > 10)
            {
                w = ActualWidth;
                h = ActualHeight;
                return;
            }
            FrameworkElement parent = Parent as FrameworkElement;
            if (parent != null && parent.ActualWidth > 10 && parent.ActualHeight > 10)
            {
                w = parent.ActualWidth;
                h = parent.ActualHeight;
                return;
            }
            w = 1238.0;
            h = 740.0;
        }

        public void GetInspectBookBounds(out double bookRightX)
        {
            double viewW, viewH;
            GetViewportSize(out viewW, out viewH);
            double centerGap = Math.Min(48.0, viewW * 0.038);
            bookRightX = viewW * 0.5 - centerGap;
        }

        private void InitializeTurningMeshTopology()
        {
            PointCollection uv = new PointCollection((PageSegments + 1) * 2);
            Int32Collection idx = new Int32Collection(PageSegments * 6);

            for (int i = 0; i <= PageSegments; i++)
            {
                double u = (double)i / PageSegments;
                uv.Add(new Point(u, 1.0));
                uv.Add(new Point(u, 0.0));
            }

            for (int i = 0; i < PageSegments; i++)
            {
                int b0 = i * 2;
                int t0 = b0 + 1;
                int b1 = b0 + 2;
                int t1 = b0 + 3;

                idx.Add(b0); idx.Add(b1); idx.Add(t1);
                idx.Add(b0); idx.Add(t1); idx.Add(t0);
            }

            uv.Freeze();
            idx.Freeze();
            _turningPageMesh.TextureCoordinates = uv;
            _turningPageMesh.TriangleIndices = idx;
        }

        private void EnsureRenderingLoop(bool active)
        {
            if (active && !_renderingHooked)
            {
                CompositionTarget.Rendering += OnFrame;
                _renderingHooked = true;
                _lastFrameSec = _clock.Elapsed.TotalSeconds;
            }
            else if (!active && _renderingHooked)
            {
                CompositionTarget.Rendering -= OnFrame;
                _renderingHooked = false;
            }
        }

        private void OnStageSizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateCameraProjection();
            if (_mode == StageMode.Inspecting && _bookH > 10)
            {
                ComputeInspectTarget();
                _bookTranslate.OffsetX = _inspectCenterX;
                _bookTranslate.OffsetY = _inspectCenterY;
                _bookScale.ScaleX = _bookScale.ScaleY = _bookScale.ScaleZ = _inspectScale;
                PositionFloatingShadow(1.0);
            }
            else if (_mode == StageMode.SinglePageFlip && _spreadRect.Width > 20)
            {
                Point3D center = ScreenCenterToWorld(
                    _spreadRect.X + _spreadRect.Width * 0.5,
                    _spreadRect.Y + _spreadRect.Height * 0.5);
                _bookTranslate.OffsetX = center.X;
                _bookTranslate.OffsetY = center.Y;
            }
        }

        public void UpdateShelfRect(Rect latestShelfRect)
        {
            if (latestShelfRect.Width > 5 && latestShelfRect.Height > 20)
            {
                _shelfRect = latestShelfRect;
            }
        }

        private void UpdateCameraProjection()
        {
            double w, h;
            GetViewportSize(out w, out h);
            double rad = CameraFovDeg * Math.PI / 180.0;
            double zCam = (w * 0.5) / Math.Tan(rad * 0.5);
            _camera.Position = new Point3D(0, 0, zCam);
            // Tight near/far planes maximize 24-bit depth buffer precision!
            _camera.NearPlaneDistance = Math.Max(80.0, zCam * 0.25);
            _camera.FarPlaneDistance = zCam * 2.6;
        }

        private Point3D ScreenCenterToWorld(double screenX, double screenY)
        {
            double w, h;
            GetViewportSize(out w, out h);
            return new Point3D(screenX - w * 0.5, h * 0.5 - screenY, 0.0);
        }

        private void ComputeInspectTarget()
        {
            double viewW, viewH;
            GetViewportSize(out viewW, out viewH);
            double maxBookW = Math.Max(180.0, viewW * 0.34);
            double targetH = Math.Min(viewH * 0.56, 450.0);
            if (targetH * 0.705 > maxBookW) targetH = maxBookW / 0.705;
            _inspectScale = targetH / _bookH;
            double scaledW = _bookW * _inspectScale;
            double centerGap = Math.Min(48.0, viewW * 0.038);
            // Both left-bound [0, +w] and right-bound [-w, 0] land in the exact same left-half visual frame!
            _inspectCenterX = _rightBound ? -centerGap : (-scaledW - centerGap);
            _inspectCenterY = 0.0;
        }

        private void PositionFloatingShadow(double strength)
        {
            if (strength <= 0.01)
            {
                _floatingShadowModel.Material = null;
                return;
            }
            double scaledW = _bookW * _bookScale.ScaleX;
            double scaledH = _bookH * _bookScale.ScaleY;
            _floatingShadowScale.ScaleX = scaledW * 1.48;
            _floatingShadowScale.ScaleY = scaledH * 1.38;

            double bookMidOffset = _rightBound ? (-scaledW * 0.50) : (scaledW * 0.50);
            double baseTilt = _rightBound ? -16.0 : 16.0;
            _floatingShadowTranslate.OffsetX = _bookTranslate.OffsetX + bookMidOffset + (_curTiltY - baseTilt) * 0.65;
            _floatingShadowTranslate.OffsetY = _bookTranslate.OffsetY - 14.0 - _curTiltX * 0.9;
            _floatingShadowTranslate.OffsetZ = -165.0;

            _floatingShadowBrush.Opacity = (_palette.IsDark ? 0.55 : 0.28) * strength;
            if (_floatingShadowModel.Material == null)
            {
                _floatingShadowModel.Material = _floatingShadowMaterial;
            }
        }

        public void StartPullOut(
            BookItem book,
            Rect shelfSpineRect,
            BitmapSource spine3DTex,
            BitmapSource frontCoverTex,
            BitmapSource backCoverTex,
            BitmapSource endpaperTex,
            BitmapSource titlePageTex,
            bool rightBound)
        {
            BeginAnimation(UIElement.OpacityProperty, null);
            Opacity = 1.0;

            _rightBound = rightBound;
            UpdateCameraProjection();
            _shelfRect = shelfSpineRect;
            _bookT = Math.Max(18.0, shelfSpineRect.Width);
            _bookH = Math.Max(150.0, shelfSpineRect.Height);
            _bookW = Math.Round(_bookH * 0.705, 1);

            BuildWatertightBookMeshes(book, spine3DTex, frontCoverTex, backCoverTex, endpaperTex, titlePageTex, true);
            ComputeInspectTarget();

            double baseTiltY = _rightBound ? -17.0 : 17.0;
            _curTiltY = baseTiltY;
            _targetTiltY = baseTiltY;
            _curTiltX = -1.5;
            _targetTiltX = -1.5;

            _leftBedModel.Material = null;
            _rightBedModel.Material = null;
            _turningPageModel.Material = null;
            _turningPageModel.BackMaterial = null;
            _flipShadowModel.Material = null;
            _floatingShadowModel.Material = null;
            _coverHingeRot.Angle = 0.0;

            Point3D startPos = ScreenCenterToWorld(
                _shelfRect.X + _shelfRect.Width * 0.5,
                _shelfRect.Y + _shelfRect.Height * 0.5);
            _bookTranslate.OffsetX = startPos.X;
            _bookTranslate.OffsetY = startPos.Y;
            _bookTranslate.OffsetZ = 0.0;
            _bookScale.ScaleX = _bookScale.ScaleY = _bookScale.ScaleZ = 1.0;
            _bookRotY.Angle = _rightBound ? -90.0 : 90.0;
            _bookRotX.Angle = 0.0;
            _bookRotZ.Angle = 0.0;

            _veilBrush.Color = Color.FromArgb(0, _palette.VeilColor.R, _palette.VeilColor.G, _palette.VeilColor.B);
            Visibility = Visibility.Visible;
            IsHitTestVisible = true;

            _mode = StageMode.PullingOut;
            _animStartSec = _clock.Elapsed.TotalSeconds;
            _animDurationSec = 0.60;
            EnsureRenderingLoop(true);
        }

        public void StartReturnToShelf(Rect updatedShelfRect)
        {
            if (_mode != StageMode.Inspecting && _mode != StageMode.PullingOut) return;
            UpdateShelfRect(updatedShelfRect);

            _openStartX = _bookTranslate.OffsetX;
            _openStartY = _bookTranslate.OffsetY;
            _openStartZ = _bookTranslate.OffsetZ;
            _openStartScaleX = _bookScale.ScaleX;
            _openStartScaleY = _bookScale.ScaleY;
            _openStartScaleZ = _bookScale.ScaleZ;
            _openStartRotY = _bookRotY.Angle;
            _openStartRotX = _bookRotX.Angle;

            _mode = StageMode.Returning;
            _animStartSec = _clock.Elapsed.TotalSeconds;
            _animDurationSec = 0.48;
            EnsureRenderingLoop(true);
        }

        public void StartOpenBook(
            Rect readerSpreadRect,
            BitmapSource titlePageTex,
            BitmapSource leftSpreadTex,
            BitmapSource rightSpreadTex)
        {
            BeginAnimation(UIElement.OpacityProperty, null);
            Opacity = 1.0;

            UpdateCameraProjection();
            _spreadRect = readerSpreadRect;

            _openStartX = _bookTranslate.OffsetX;
            _openStartY = _bookTranslate.OffsetY;
            _openStartZ = _bookTranslate.OffsetZ;
            _openStartScaleX = _bookScale.ScaleX;
            _openStartScaleY = _bookScale.ScaleY;
            _openStartScaleZ = _bookScale.ScaleZ;
            _openStartRotY = _bookRotY.Angle;
            _openStartRotX = _bookRotX.Angle;

            _floatingShadowModel.Material = null;
            if (_frontInnerModel != null) _frontInnerModel.Material = _frontInnerMaterial;

            if (_rightBound)
            {
                // Authentic Japanese Bunkobon 右開き: cover opens L->R (+179.5°), title page flips L->R (p: 1 -> 0)
                _flipRightToLeft = false;
                _leftBedModel.Material = CreatePaperMaterial(leftSpreadTex);
                _rightBedModel.Material = null;
                _turningPageModel.Material = CreatePaperMaterial(rightSpreadTex);
                _turningPageModel.BackMaterial = CreatePaperMaterial(ColorUtil.MirrorHorizontal(titlePageTex));
                UpdateCurvedPageMesh(1.0, true, false);
            }
            else
            {
                // Western / Horizontal 左開き: cover opens R->L (-179.5°), title page flips R->L (p: 0 -> 1)
                _flipRightToLeft = true;
                _rightBedModel.Material = CreatePaperMaterial(rightSpreadTex);
                _leftBedModel.Material = null;
                _turningPageModel.Material = CreatePaperMaterial(titlePageTex);
                _turningPageModel.BackMaterial = CreatePaperMaterial(ColorUtil.MirrorHorizontal(leftSpreadTex));
                UpdateCurvedPageMesh(0.0, true, true);
            }

            _mode = StageMode.Opening;
            _animStartSec = _clock.Elapsed.TotalSeconds;
            _animDurationSec = 1.02;
            EnsureRenderingLoop(true);
        }

        public void StartCloseAndReturn(
            BookItem book,
            Rect shelfSpineRect,
            Rect readerSpreadRect,
            BitmapSource spine3DTex,
            BitmapSource frontCoverTex,
            BitmapSource backCoverTex,
            BitmapSource endpaperTex,
            BitmapSource leftSpreadTex,
            BitmapSource rightSpreadTex,
            bool rightBound)
        {
            BeginAnimation(UIElement.OpacityProperty, null);
            Opacity = 1.0;

            _rightBound = rightBound;
            UpdateCameraProjection();
            _shelfRect = shelfSpineRect;
            _spreadRect = readerSpreadRect;
            _bookT = Math.Max(18.0, shelfSpineRect.Width);
            _bookH = Math.Max(150.0, shelfSpineRect.Height);
            _bookW = Math.Round(_bookH * 0.705, 1);

            BuildWatertightBookMeshes(book, spine3DTex, frontCoverTex, backCoverTex, endpaperTex,
                _rightBound ? leftSpreadTex : rightSpreadTex, false);

            _rightBedModel.Material = CreatePaperMaterial(rightSpreadTex);
            _leftBedModel.Material = CreatePaperMaterial(leftSpreadTex);
            _turningPageModel.Material = null;
            _turningPageModel.BackMaterial = null;
            _flipShadowModel.Material = null;
            _floatingShadowModel.Material = null;

            double spreadScaleX = (readerSpreadRect.Width * 0.5) / _bookW;
            double spreadScaleY = readerSpreadRect.Height / _bookH;
            double spreadScaleZ = Math.Min(spreadScaleX, spreadScaleY);
            Point3D spreadCenter = ScreenCenterToWorld(
                readerSpreadRect.X + readerSpreadRect.Width * 0.5,
                readerSpreadRect.Y + readerSpreadRect.Height * 0.5);

            double startOpenZ = -(_bookT * 0.5 - 0.65) * spreadScaleZ;
            _bookTranslate.OffsetX = spreadCenter.X;
            _bookTranslate.OffsetY = spreadCenter.Y;
            _bookTranslate.OffsetZ = startOpenZ;
            _bookScale.ScaleX = spreadScaleX;
            _bookScale.ScaleY = spreadScaleY;
            _bookScale.ScaleZ = spreadScaleZ;
            _bookRotY.Angle = 0.0;
            _bookRotX.Angle = 0.0;
            _bookRotZ.Angle = 0.0;
            _coverHingeRot.Angle = _rightBound ? 179.5 : -179.5;

            _openStartX = spreadCenter.X;
            _openStartY = spreadCenter.Y;
            _openStartZ = startOpenZ;
            _openStartScaleX = spreadScaleX;
            _openStartScaleY = spreadScaleY;
            _openStartScaleZ = spreadScaleZ;

            _veilBrush.Color = Color.FromArgb(_palette.VeilColor.A, _palette.VeilColor.R, _palette.VeilColor.G, _palette.VeilColor.B);
            Visibility = Visibility.Visible;
            IsHitTestVisible = true;

            _mode = StageMode.Closing;
            _animStartSec = _clock.Elapsed.TotalSeconds;
            _animDurationSec = 0.84;
            EnsureRenderingLoop(true);
        }

        public void StartSinglePageFlip(
            Rect readerSpreadRect,
            BitmapSource leftUnderTex,
            BitmapSource rightUnderTex,
            BitmapSource turningRightFaceTex,
            BitmapSource turningLeftFaceTex,
            bool rightToLeft,
            double durationSec)
        {
            BeginAnimation(UIElement.OpacityProperty, null);
            Opacity = 1.0;

            UpdateCameraProjection();
            _spreadRect = readerSpreadRect;
            _flipRightToLeft = rightToLeft;

            _bookW = readerSpreadRect.Width * 0.5;
            _bookH = readerSpreadRect.Height;
            _bookT = 10.0;

            _bodyStaticGroup.Children.Clear();
            _frontCoverGroup.Children.Clear();
            _frontInnerModel = null;
            _floatingShadowModel.Material = null;

            _leftBedModel.Geometry = BuildFlatQuad(-_bookW, 0.0, -_bookH * 0.5, _bookH * 0.5, 0.0);
            _leftBedModel.Material = CreatePaperMaterial(leftUnderTex);

            _rightBedModel.Geometry = BuildFlatQuad(0.0, _bookW, -_bookH * 0.5, _bookH * 0.5, 0.0);
            _rightBedModel.Material = CreatePaperMaterial(rightUnderTex);

            _turningPageModel.Material = CreatePaperMaterial(turningRightFaceTex);
            _turningPageModel.BackMaterial = CreatePaperMaterial(ColorUtil.MirrorHorizontal(turningLeftFaceTex));

            Point3D center = ScreenCenterToWorld(
                readerSpreadRect.X + readerSpreadRect.Width * 0.5,
                readerSpreadRect.Y + readerSpreadRect.Height * 0.5);
            _bookTranslate.OffsetX = center.X;
            _bookTranslate.OffsetY = center.Y;
            _bookTranslate.OffsetZ = 0.0;
            _bookScale.ScaleX = _bookScale.ScaleY = _bookScale.ScaleZ = 1.0;
            _bookRotX.Angle = 0.0;
            _bookRotY.Angle = 0.0;
            _bookRotZ.Angle = 0.0;

            UpdateCurvedPageMesh(rightToLeft ? 0.0 : 1.0, false, rightToLeft);

            _veilBrush.Color = Color.FromArgb(0, 0, 0, 0);
            Visibility = Visibility.Visible;
            IsHitTestVisible = true;

            _mode = StageMode.SinglePageFlip;
            _animStartSec = _clock.Elapsed.TotalSeconds;
            _animDurationSec = Math.Max(0.14, durationSec);
            EnsureRenderingLoop(true);
        }

        /// <summary>Allows rapid key/wheel turning or Escape close to immediately complete an in-flight page flip.</summary>
        public void InterruptSingleFlipIfActive()
        {
            if (_mode != StageMode.SinglePageFlip) return;
            HideImmediate();
            if (SingleFlipCompleted != null) SingleFlipCompleted();
        }

        public void HideImmediate()
        {
            _mode = StageMode.Hidden;
            EnsureRenderingLoop(false);
            BeginAnimation(UIElement.OpacityProperty, null);
            Opacity = 1.0;
            _floatingShadowModel.Material = null;
            _flipShadowModel.Material = null;
            Visibility = Visibility.Collapsed;
            IsHitTestVisible = false;
            NotifyBlur(0.0);
        }

        private void NotifyBlur(double factor)
        {
            if (BackgroundBlurProgressChanged != null)
            {
                BackgroundBlurProgressChanged(Clamp01(factor));
            }
        }

        /// <summary>
        /// Watertight 0-gap 3D book geometry supporting BOTH Left-Bound (左開き) and Right-Bound (右開き).
        /// Inner page beds and endpapers stay hidden while closed so zero white pixels ever bleed around dark covers!
        /// </summary>
        private void BuildWatertightBookMeshes(
            BookItem book,
            BitmapSource spineTex,
            BitmapSource frontCoverTex,
            BitmapSource backCoverTex,
            BitmapSource endpaperTex,
            BitmapSource innerPageTex,
            bool startClosed)
        {
            _bodyStaticGroup.Children.Clear();
            _frontCoverGroup.Children.Clear();

            double w = _bookW;
            double h = _bookH;
            double t = _bookT;
            double halfH = h * 0.5;
            double halfT = t * 0.5;
            double inset = Math.Min(4.2, Math.Max(3.2, t * 0.10));
            double board = 0.22;

            BitmapSource foreEdgeTex = BookResourceCache.GetPageEdge(book.PageCount, true);
            BitmapSource topBottomTex = BookResourceCache.GetPageEdge(book.PageCount, false);
            double hIn = halfH - inset;
            double tTop = halfT - board;
            double tBot = -halfT + board;

            _frontInnerMaterial = CreatePaperMaterial(endpaperTex);
            _frontCoverGroup.Transform = new RotateTransform3D(_coverHingeRot, new Point3D(0, 0, halfT - 0.50));

            if (!_rightBound)
            {
                // LEFT-BOUND (左開き): spine at x=0 facing -X, book body in [0, +w]
                MeshGeometry3D spineMesh = CreateQuadMesh(
                    new Point3D(0, -halfH, -halfT),
                    new Point3D(0, -halfH, +halfT),
                    new Point3D(0, +halfH, +halfT),
                    new Point3D(0, +halfH, -halfT));
                _bodyStaticGroup.Children.Add(new GeometryModel3D(spineMesh, CreateMatteCoverMaterial(spineTex)));

                MeshGeometry3D backMesh = CreateQuadMesh(
                    new Point3D(w, -halfH, -halfT),
                    new Point3D(0, -halfH, -halfT),
                    new Point3D(0, +halfH, -halfT),
                    new Point3D(w, +halfH, -halfT));
                _bodyStaticGroup.Children.Add(new GeometryModel3D(backMesh, CreateMatteCoverMaterial(backCoverTex)));

                double wIn = w - inset;
                MeshGeometry3D foreMesh = CreateQuadMesh(
                    new Point3D(wIn, -hIn, tTop),
                    new Point3D(wIn, -hIn, tBot),
                    new Point3D(wIn, +hIn, tBot),
                    new Point3D(wIn, +hIn, tTop));
                _bodyStaticGroup.Children.Add(new GeometryModel3D(foreMesh, CreatePaperMaterial(foreEdgeTex)));

                MeshGeometry3D topMesh = CreateQuadMesh(
                    new Point3D(0.0, +hIn, tTop),
                    new Point3D(wIn, +hIn, tTop),
                    new Point3D(wIn, +hIn, tBot),
                    new Point3D(0.0, +hIn, tBot));
                _bodyStaticGroup.Children.Add(new GeometryModel3D(topMesh, CreatePaperMaterial(topBottomTex)));

                MeshGeometry3D botMesh = CreateQuadMesh(
                    new Point3D(0.0, -hIn, tBot),
                    new Point3D(wIn, -hIn, tBot),
                    new Point3D(wIn, -hIn, tTop),
                    new Point3D(0.0, -hIn, tTop));
                _bodyStaticGroup.Children.Add(new GeometryModel3D(botMesh, CreatePaperMaterial(topBottomTex)));

                _rightBedModel.Geometry = BuildFlatQuad(0.0, w, -halfH, +halfH, halfT - 0.90);
                _rightBedModel.Material = startClosed ? null : CreatePaperMaterial(innerPageTex);

                _leftBedModel.Geometry = BuildFlatQuad(-w, 0.0, -halfH, +halfH, halfT - 0.45);
                _leftBedModel.Material = null;

                MeshGeometry3D frontOuter = CreateQuadMesh(
                    new Point3D(0, -halfH, halfT),
                    new Point3D(w, -halfH, halfT),
                    new Point3D(w, +halfH, halfT),
                    new Point3D(0, +halfH, halfT));
                _frontCoverGroup.Children.Add(new GeometryModel3D(frontOuter, CreateMatteCoverMaterial(frontCoverTex)));

                MeshGeometry3D frontInner = CreateQuadMesh(
                    new Point3D(w, -halfH, halfT - 0.15),
                    new Point3D(0, -halfH, halfT - 0.15),
                    new Point3D(0, +halfH, halfT - 0.15),
                    new Point3D(w, +halfH, halfT - 0.15));
                _frontInnerModel = new GeometryModel3D(frontInner, startClosed ? null : _frontInnerMaterial);
                _frontCoverGroup.Children.Add(_frontInnerModel);
            }
            else
            {
                // RIGHT-BOUND (右開き · Japanese Bunkobon): spine at x=0 facing +X, book body in [-w, 0]
                MeshGeometry3D spineMesh = CreateQuadMesh(
                    new Point3D(0, -halfH, +halfT),
                    new Point3D(0, -halfH, -halfT),
                    new Point3D(0, +halfH, -halfT),
                    new Point3D(0, +halfH, +halfT));
                _bodyStaticGroup.Children.Add(new GeometryModel3D(spineMesh, CreateMatteCoverMaterial(spineTex)));

                MeshGeometry3D backMesh = CreateQuadMesh(
                    new Point3D(0, -halfH, -halfT),
                    new Point3D(-w, -halfH, -halfT),
                    new Point3D(-w, +halfH, -halfT),
                    new Point3D(0, +halfH, -halfT));
                _bodyStaticGroup.Children.Add(new GeometryModel3D(backMesh, CreateMatteCoverMaterial(backCoverTex)));

                double wIn = -(w - inset);
                // Fore-edge on -X side (normal -X)
                MeshGeometry3D foreMesh = CreateQuadMesh(
                    new Point3D(wIn, -hIn, tBot),
                    new Point3D(wIn, -hIn, tTop),
                    new Point3D(wIn, +hIn, tTop),
                    new Point3D(wIn, +hIn, tBot));
                _bodyStaticGroup.Children.Add(new GeometryModel3D(foreMesh, CreatePaperMaterial(foreEdgeTex)));

                // Top (+Y normal) & Bottom (-Y normal)
                MeshGeometry3D topMesh = CreateQuadMesh(
                    new Point3D(wIn, +hIn, tTop),
                    new Point3D(0.0, +hIn, tTop),
                    new Point3D(0.0, +hIn, tBot),
                    new Point3D(wIn, +hIn, tBot));
                _bodyStaticGroup.Children.Add(new GeometryModel3D(topMesh, CreatePaperMaterial(topBottomTex)));

                MeshGeometry3D botMesh = CreateQuadMesh(
                    new Point3D(wIn, -hIn, tBot),
                    new Point3D(0.0, -hIn, tBot),
                    new Point3D(0.0, -hIn, tTop),
                    new Point3D(wIn, -hIn, tTop));
                _bodyStaticGroup.Children.Add(new GeometryModel3D(botMesh, CreatePaperMaterial(topBottomTex)));

                _leftBedModel.Geometry = BuildFlatQuad(-w, 0.0, -halfH, +halfH, halfT - 0.90);
                _leftBedModel.Material = startClosed ? null : CreatePaperMaterial(innerPageTex);

                _rightBedModel.Geometry = BuildFlatQuad(0.0, w, -halfH, +halfH, halfT - 0.45);
                _rightBedModel.Material = null;

                MeshGeometry3D frontOuter = CreateQuadMesh(
                    new Point3D(-w, -halfH, halfT),
                    new Point3D(0, -halfH, halfT),
                    new Point3D(0, +halfH, halfT),
                    new Point3D(-w, +halfH, halfT));
                _frontCoverGroup.Children.Add(new GeometryModel3D(frontOuter, CreateMatteCoverMaterial(frontCoverTex)));

                MeshGeometry3D frontInner = CreateQuadMesh(
                    new Point3D(0, -halfH, halfT - 0.15),
                    new Point3D(-w, -halfH, halfT - 0.15),
                    new Point3D(-w, +halfH, halfT - 0.15),
                    new Point3D(0, +halfH, halfT - 0.15));
                _frontInnerModel = new GeometryModel3D(frontInner, startClosed ? null : _frontInnerMaterial);
                _frontCoverGroup.Children.Add(_frontInnerModel);
            }
        }

        private void UpdateCurvedPageMesh(double posOnZeroToOne, bool useBookBlockOffset, bool movingRightToLeft)
        {
            double p = Clamp01(posOnZeroToOne);
            double w = _bookW;
            double halfH = _bookH * 0.5;
            double zBase = useBookBlockOffset ? (_bookT * 0.5 - 0.45) : 0.65;

            int vCount = (PageSegments + 1) * 2;
            double[] xs = new double[PageSegments + 1];
            double[] zs = new double[PageSegments + 1];

            double eased = EaseInOutCubic(p);
            double sinMid = Math.Sin(Math.PI * p);
            double flexSign = movingRightToLeft ? 1.0 : -1.0;

            for (int i = 0; i <= PageSegments; i++)
            {
                double u = (double)i / PageSegments;
                double r = u * w;

                double lag = flexSign * sinMid * 0.34 * (u * u);
                double theta = -Math.PI * eased + lag;
                if (theta > 0.0) theta = 0.0;
                if (theta < -Math.PI) theta = -Math.PI;

                double lift = sinMid * Math.Sin(Math.PI * u) * (w * 0.038);
                xs[i] = r * Math.Cos(theta);
                zs[i] = zBase - r * Math.Sin(theta) + lift;
            }

            Point3DCollection pos = new Point3DCollection(vCount);
            Vector3DCollection norms = new Vector3DCollection(vCount);

            for (int i = 0; i <= PageSegments; i++)
            {
                int iPrev = Math.Max(0, i - 1);
                int iNext = Math.Min(PageSegments, i + 1);
                double tx = xs[iNext] - xs[iPrev];
                double tz = zs[iNext] - zs[iPrev];
                double len = Math.Sqrt(tx * tx + tz * tz);
                if (len < 1e-6) { tx = 1.0; tz = 0.0; len = 1.0; }
                Vector3D n = new Vector3D(-tz / len, 0, tx / len);

                pos.Add(new Point3D(xs[i], -halfH, zs[i]));
                pos.Add(new Point3D(xs[i], +halfH, zs[i]));
                norms.Add(n);
                norms.Add(n);
            }

            _turningPageMesh.Positions = pos;
            _turningPageMesh.Normals = norms;

            // Update sliding soft feathered cast shadow strip (reusing single brush/material!)
            if (sinMid > 0.04)
            {
                double tipX = xs[PageSegments];
                double shLeft = Math.Max(-w, Math.Min(0.0, tipX) - w * 0.09);
                double shRight = Math.Min(w, Math.Max(0.0, tipX) + w * 0.09);
                if (shRight - shLeft > 6.0)
                {
                    double shZ = zBase - 0.16;
                    _flipShadowMesh.Positions = new Point3DCollection
                    {
                        new Point3D(shLeft, -halfH, shZ),
                        new Point3D(shRight, -halfH, shZ),
                        new Point3D(shRight, +halfH, shZ),
                        new Point3D(shLeft, +halfH, shZ)
                    };
                    byte peakAlpha = (byte)(28 * sinMid);
                    _flipShadowPeakStop.Color = Color.FromArgb(peakAlpha, 26, 20, 14);
                    if (_flipShadowModel.Material == null) _flipShadowModel.Material = _flipShadowMaterial;
                }
            }
            else
            {
                _flipShadowModel.Material = null;
            }
        }

        private void OnFrame(object sender, EventArgs e)
        {
            double now = _clock.Elapsed.TotalSeconds;
            double dt = Math.Min(0.05, Math.Max(0.001, now - _lastFrameSec));
            _lastFrameSec = now;

            double shelfRotY = _rightBound ? -90.0 : 90.0;
            double inspectRotY = _rightBound ? -17.0 : 17.0;

            if (_mode == StageMode.PullingOut)
            {
                double t = Clamp01((now - _animStartSec) / _animDurationSec);
                Point3D startPos = ScreenCenterToWorld(
                    _shelfRect.X + _shelfRect.Width * 0.5,
                    _shelfRect.Y + _shelfRect.Height * 0.5);

                double pullOutEased = EaseOutCubic(Clamp01(t / 0.45));
                double glideEased = EaseOutQuint(Clamp01((t - 0.14) / 0.86));
                double turnEased = EaseInOutCubic(Clamp01((t - 0.18) / 0.82));

                double zPull = Math.Sin(Math.PI * Clamp01(t / 0.72)) * 90.0 + glideEased * 28.0;

                _bookTranslate.OffsetX = Lerp(startPos.X, _inspectCenterX, glideEased);
                _bookTranslate.OffsetY = Lerp(startPos.Y, _inspectCenterY, glideEased);
                _bookTranslate.OffsetZ = Lerp(0.0, zPull, pullOutEased);

                double sc = Lerp(1.0, _inspectScale, glideEased);
                _bookScale.ScaleX = _bookScale.ScaleY = _bookScale.ScaleZ = sc;

                _bookRotY.Angle = Lerp(shelfRotY, inspectRotY, turnEased);
                _bookRotX.Angle = Lerp(0.0, -1.5, turnEased);

                double veilEased = EaseOutCubic(t);
                byte alpha = (byte)(_palette.VeilColor.A * veilEased);
                _veilBrush.Color = Color.FromArgb(alpha, _palette.VeilColor.R, _palette.VeilColor.G, _palette.VeilColor.B);
                NotifyBlur(veilEased);
                PositionFloatingShadow(glideEased);

                if (t >= 1.0)
                {
                    _mode = StageMode.Inspecting;
                    if (InspectEntered != null) InspectEntered();
                }
            }
            else if (_mode == StageMode.Inspecting)
            {
                double damp = 1.0 - Math.Exp(-7.0 * dt);
                _curTiltY += (_targetTiltY - _curTiltY) * damp;
                _curTiltX += (_targetTiltX - _curTiltX) * damp;

                bool settled = Math.Abs(_targetTiltY - _curTiltY) < 0.015 && Math.Abs(_targetTiltX - _curTiltX) < 0.015;
                if (settled)
                {
                    _curTiltY = _targetTiltY;
                    _curTiltX = _targetTiltX;
                }

                _bookTranslate.OffsetY = _inspectCenterY;
                _bookRotY.Angle = _curTiltY;
                _bookRotX.Angle = _curTiltX;
                PositionFloatingShadow(1.0);

                // Stop 60fps loop once mouse parallax settles (0% idle CPU/GPU!)
                if (settled)
                {
                    EnsureRenderingLoop(false);
                }
            }
            else if (_mode == StageMode.Returning)
            {
                double t = Clamp01((now - _animStartSec) / _animDurationSec);
                Point3D endPos = ScreenCenterToWorld(
                    _shelfRect.X + _shelfRect.Width * 0.5,
                    _shelfRect.Y + _shelfRect.Height * 0.5);

                double moveEased = EaseInOutCubic(Clamp01(t / 0.85));
                double turnEased = EaseInOutCubic(Clamp01(t / 0.78));
                double pushInZ = Math.Sin(Math.PI * t) * 65.0;

                _bookTranslate.OffsetX = Lerp(_openStartX, endPos.X, moveEased);
                _bookTranslate.OffsetY = Lerp(_openStartY, endPos.Y, moveEased);
                _bookTranslate.OffsetZ = Lerp(_openStartZ, 0.0, EaseInOutCubic(t)) + pushInZ * (1.0 - t);

                _bookScale.ScaleX = Lerp(_openStartScaleX, 1.0, moveEased);
                _bookScale.ScaleY = Lerp(_openStartScaleY, 1.0, moveEased);
                _bookScale.ScaleZ = Lerp(_openStartScaleZ, 1.0, moveEased);

                _bookRotY.Angle = Lerp(_openStartRotY, shelfRotY, turnEased);
                _bookRotX.Angle = Lerp(_openStartRotX, 0.0, turnEased);

                double inv = 1.0 - EaseOutCubic(t);
                byte alpha = (byte)(_palette.VeilColor.A * inv);
                _veilBrush.Color = Color.FromArgb(alpha, _palette.VeilColor.R, _palette.VeilColor.G, _palette.VeilColor.B);
                NotifyBlur(inv);
                PositionFloatingShadow(inv);

                if (t >= 1.0)
                {
                    HideImmediate();
                    if (ReturnCompleted != null) ReturnCompleted();
                }
            }
            else if (_mode == StageMode.Opening)
            {
                double t = Clamp01((now - _animStartSec) / _animDurationSec);

                Point3D targetSpread = ScreenCenterToWorld(
                    _spreadRect.X + _spreadRect.Width * 0.5,
                    _spreadRect.Y + _spreadRect.Height * 0.5);
                double targetScaleX = (_spreadRect.Width * 0.5) / _bookW;
                double targetScaleY = _spreadRect.Height / _bookH;
                double targetScaleZ = Math.Min(targetScaleX, targetScaleY);

                double targetOpenZ = -(_bookT * 0.5 - 0.65) * targetScaleZ;
                double alignT = EaseInOutCubic(Clamp01(t / 0.42));
                double scaleT = EaseInOutCubic(Clamp01(t / 0.58));
                _bookTranslate.OffsetX = Lerp(_openStartX, targetSpread.X, alignT);
                _bookTranslate.OffsetY = Lerp(_openStartY, targetSpread.Y, alignT);
                _bookTranslate.OffsetZ = Lerp(_openStartZ, targetOpenZ, scaleT);
                _bookScale.ScaleX = Lerp(_openStartScaleX, targetScaleX, scaleT);
                _bookScale.ScaleY = Lerp(_openStartScaleY, targetScaleY, scaleT);
                _bookScale.ScaleZ = Lerp(_openStartScaleZ, targetScaleZ, scaleT);
                _bookRotY.Angle = Lerp(_openStartRotY, 0.0, alignT);
                _bookRotX.Angle = Lerp(_openStartRotX, 0.0, alignT);

                double coverT = EaseInOutCubic(Clamp01((t - 0.16) / 0.46));
                _coverHingeRot.Angle = (_rightBound ? 179.5 : -179.5) * coverT;

                double pageT = Clamp01((t - 0.44) / 0.52);
                double p = _flipRightToLeft ? pageT : (1.0 - pageT);
                UpdateCurvedPageMesh(p, true, _flipRightToLeft);

                byte alpha = (byte)Lerp(_palette.VeilColor.A, 245, EaseOutCubic(Clamp01(t / 0.55)));
                _veilBrush.Color = Color.FromArgb(alpha, _palette.Canvas.R, _palette.Canvas.G, _palette.Canvas.B);

                if (t >= 1.0)
                {
                    if (OpenReadyForReader != null) OpenReadyForReader();
                    _mode = StageMode.FadingOutToReader;
                    _animStartSec = now;
                    _animDurationSec = 0.09;
                }
            }
            else if (_mode == StageMode.FadingOutToReader)
            {
                double t = Clamp01((now - _animStartSec) / _animDurationSec);
                Opacity = 1.0 - t;
                if (t >= 1.0)
                {
                    HideImmediate();
                }
            }
            else if (_mode == StageMode.Closing)
            {
                double t = Clamp01((now - _animStartSec) / _animDurationSec);
                Point3D endPos = ScreenCenterToWorld(
                    _shelfRect.X + _shelfRect.Width * 0.5,
                    _shelfRect.Y + _shelfRect.Height * 0.5);

                double closeT = EaseInOutCubic(Clamp01(t / 0.42));
                _coverHingeRot.Angle = Lerp(_rightBound ? 179.5 : -179.5, 0.0, closeT);
                if (closeT > 0.18)
                {
                    if (_rightBound) _rightBedModel.Material = null;
                    else _leftBedModel.Material = null;
                }
                if (closeT > 0.92)
                {
                    // Hide inner faces as soon as cover seals so zero white edges appear during return glide
                    _leftBedModel.Material = null;
                    _rightBedModel.Material = null;
                    if (_frontInnerModel != null) _frontInnerModel.Material = null;
                }

                double returnT = EaseInOutCubic(Clamp01((t - 0.28) / 0.72));
                double turnT = EaseInOutCubic(Clamp01((t - 0.30) / 0.58));

                _bookTranslate.OffsetX = Lerp(_openStartX, endPos.X, returnT);
                _bookTranslate.OffsetY = Lerp(_openStartY, endPos.Y, returnT);
                _bookTranslate.OffsetZ = Lerp(_openStartZ, 0.0, returnT) + Math.Sin(Math.PI * returnT) * 70.0;

                _bookScale.ScaleX = Lerp(_openStartScaleX, 1.0, returnT);
                _bookScale.ScaleY = Lerp(_openStartScaleY, 1.0, returnT);
                _bookScale.ScaleZ = Lerp(_openStartScaleZ, 1.0, returnT);

                _bookRotY.Angle = Lerp(0.0, shelfRotY, turnT);
                _bookRotX.Angle = 0.0;

                double inv = 1.0 - EaseOutCubic(Clamp01((t - 0.12) / 0.88));
                byte alpha = (byte)(_palette.VeilColor.A * inv);
                _veilBrush.Color = Color.FromArgb(alpha, _palette.VeilColor.R, _palette.VeilColor.G, _palette.VeilColor.B);
                NotifyBlur(inv);

                if (t >= 1.0)
                {
                    HideImmediate();
                    if (ReturnCompleted != null) ReturnCompleted();
                }
            }
            else if (_mode == StageMode.SinglePageFlip)
            {
                double t = Clamp01((now - _animStartSec) / _animDurationSec);
                double p = _flipRightToLeft ? t : (1.0 - t);
                UpdateCurvedPageMesh(p, false, _flipRightToLeft);

                if (t >= 1.0)
                {
                    HideImmediate();
                    if (SingleFlipCompleted != null) SingleFlipCompleted();
                }
            }
        }

        private void OnViewportMouseMove(object sender, MouseEventArgs e)
        {
            if (_mode != StageMode.Inspecting) return;
            double w, h;
            GetViewportSize(out w, out h);
            Point pt = e.GetPosition(this);
            double nx = (pt.X / Math.Max(1.0, w)) * 2.0 - 1.0;
            double ny = (pt.Y / Math.Max(1.0, h)) * 2.0 - 1.0;

            double baseTilt = _rightBound ? -16.0 : 16.0;
            _targetTiltY = baseTilt - nx * 16.0;
            _targetTiltX = ny * 5.5;
            EnsureRenderingLoop(true);
        }

        private void OnViewportMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_mode != StageMode.Inspecting) return;
            Point pt = e.GetPosition(_viewport);
            HitTestResult hit = VisualTreeHelper.HitTest(_viewport, pt);
            RayMeshGeometry3DHitTestResult meshHit = hit as RayMeshGeometry3DHitTestResult;
            if (meshHit != null && meshHit.ModelHit != _floatingShadowModel)
            {
                e.Handled = true;
                if (BookClickedWhileInspecting != null) BookClickedWhileInspecting();
            }
            else
            {
                if (BackdropClickedWhileInspecting != null) BackdropClickedWhileInspecting();
            }
        }

        private void OnBackdropMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_mode != StageMode.Inspecting) return;
            if (BackdropClickedWhileInspecting != null) BackdropClickedWhileInspecting();
        }

        private static Material CreateMatteCoverMaterial(BitmapSource tex)
        {
            MaterialGroup mg = new MaterialGroup();
            ImageBrush brush = new ImageBrush(tex) { Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
            brush.Freeze();
            mg.Children.Add(new DiffuseMaterial(brush));
            mg.Children.Add(new SpecularMaterial(ColorUtil.FrozenBrush(Color.FromArgb(14, 255, 253, 248)), 16.0));
            mg.Freeze();
            return mg;
        }

        private static Material CreatePaperMaterial(BitmapSource tex)
        {
            if (tex == null)
            {
                DiffuseMaterial fallback = new DiffuseMaterial(ColorUtil.FrozenBrush(Color.FromRgb(251, 249, 244)));
                fallback.Freeze();
                return fallback;
            }
            ImageBrush brush = new ImageBrush(tex) { Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
            brush.Freeze();
            DiffuseMaterial mat = new DiffuseMaterial(brush);
            mat.Freeze();
            return mat;
        }

        private static BitmapSource CreateSoftShadowTexture()
        {
            const int sz = 256;
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                RadialGradientBrush rgb = new RadialGradientBrush
                {
                    Center = new Point(0.5, 0.5),
                    GradientOrigin = new Point(0.5, 0.5),
                    RadiusX = 0.48,
                    RadiusY = 0.48
                };
                rgb.GradientStops.Add(new GradientStop(Color.FromArgb(200, 18, 15, 12), 0.0));
                rgb.GradientStops.Add(new GradientStop(Color.FromArgb(110, 18, 15, 12), 0.48));
                rgb.GradientStops.Add(new GradientStop(Color.FromArgb(24, 18, 15, 12), 0.78));
                rgb.GradientStops.Add(new GradientStop(Color.FromArgb(0, 18, 15, 12), 1.0));
                rgb.Freeze();
                dc.DrawRectangle(rgb, null, new Rect(0, 0, sz, sz));
            }
            RenderTargetBitmap rtb = new RenderTargetBitmap(sz, sz, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        private static MeshGeometry3D CreateQuadMesh(Point3D bl, Point3D br, Point3D tr, Point3D tl)
        {
            MeshGeometry3D m = new MeshGeometry3D();
            m.Positions = new Point3DCollection { bl, br, tr, tl };
            m.TextureCoordinates = new PointCollection
            {
                new Point(0, 1),
                new Point(1, 1),
                new Point(1, 0),
                new Point(0, 0)
            };
            m.TriangleIndices = new Int32Collection { 0, 1, 2, 0, 2, 3 };
            m.Freeze();
            return m;
        }

        private static MeshGeometry3D BuildFlatQuad(double x0, double x1, double y0, double y1, double z)
        {
            return CreateQuadMesh(
                new Point3D(x0, y0, z),
                new Point3D(x1, y0, z),
                new Point3D(x1, y1, z),
                new Point3D(x0, y1, z));
        }

        private static double Clamp01(double v)
        {
            if (v < 0.0) return 0.0;
            if (v > 1.0) return 1.0;
            return v;
        }

        private static double Lerp(double a, double b, double t)
        {
            return a + (b - a) * t;
        }

        private static double EaseOutCubic(double t)
        {
            double inv = 1.0 - t;
            return 1.0 - inv * inv * inv;
        }

        private static double EaseOutQuint(double t)
        {
            double inv = 1.0 - t;
            return 1.0 - inv * inv * inv * inv * inv;
        }

        private static double EaseInOutCubic(double t)
        {
            return t < 0.5 ? 4.0 * t * t * t : 1.0 - Math.Pow(-2.0 * t + 2.0, 3.0) / 2.0;
        }
    }
}
