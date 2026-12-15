using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace RadialConvert
{
    public sealed class RadialOverlayWindow : Window
    {
        private const double CanvasSize = 460.0;
        private const double CenterXY = CanvasSize / 2.0; // 230
        private const double HubDiameter = 186.0;
        private const double OrbitRadius = 148.0;
        private const double NodeDiameter = 74.0;

        private readonly SelectionInfo _selection;
        private readonly List<FormatOption> _formats;
        private readonly AppSettings _settings;
        private QualityPreset _quality;
        private bool _isConverting;

        private Canvas _rootCanvas;
        private Grid _hubGrid;
        private StackPanel _hubIdlePanel;
        private StackPanel _hubStatusPanel;
        private TextBlock _statusTitleText;
        private TextBlock _statusSubText;
        private System.Windows.Shapes.Path _spinnerArc;
        private System.Windows.Shapes.Path _checkMark;
        private Border _previewPill;
        private TextBlock _previewPillText;

        private readonly Dictionary<QualityPreset, Border> _presetPills = new Dictionary<QualityPreset, Border>();
        private readonly Dictionary<QualityPreset, TextBlock> _presetLabels = new Dictionary<QualityPreset, TextBlock>();
        private readonly List<Grid> _nodeElements = new List<Grid>();

        public event Action<ConversionResult> ConversionCompleted;

        public RadialOverlayWindow(SelectionInfo selection, AppSettings settings, Point? anchorScreenDip = null)
        {
            _selection = selection;
            _settings = settings;
            _quality = settings.GetQualityPreset();
            _formats = ConversionEngine.GetTargetFormats(selection);

            Title = "RadialConvert";
            Width = CanvasSize;
            Height = CanvasSize;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            AllowDrop = true;

            BuildUi();
            PositionWindow(anchorScreenDip);

            KeyDown += OnWindowKeyDown;
            Deactivated += (s, e) => { if (!_isConverting) SafeClose(); };
            Loaded += OnWindowLoaded;
            Drop += OnFileDrop;
        }

        private void BuildUi()
        {
            _rootCanvas = new Canvas
            {
                Width = CanvasSize,
                Height = CanvasSize,
                Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)) // Hit-testable click-outside catcher
            };
            _rootCanvas.MouseLeftButtonDown += (s, e) =>
            {
                if (e.Source == _rootCanvas && !_isConverting) SafeClose();
            };
            _rootCanvas.MouseRightButtonDown += (s, e) =>
            {
                if (!_isConverting) SafeClose();
            };

            // 1. Faint dashed orbit ring
            var orbitRing = new Ellipse
            {
                Width = OrbitRadius * 2,
                Height = OrbitRadius * 2,
                Stroke = new SolidColorBrush(Color.FromArgb(75, 148, 163, 184)),
                StrokeThickness = 1.25,
                StrokeDashArray = new DoubleCollection { 4.5, 5.5 },
                IsHitTestVisible = false
            };
            Canvas.SetLeft(orbitRing, CenterXY - OrbitRadius);
            Canvas.SetTop(orbitRing, CenterXY - OrbitRadius);
            _rootCanvas.Children.Add(orbitRing);

            // 2. Center Hub Circle
            _hubGrid = new Grid
            {
                Width = HubDiameter,
                Height = HubDiameter,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new ScaleTransform(0.86, 0.86),
                Opacity = 0
            };
            Canvas.SetLeft(_hubGrid, CenterXY - HubDiameter / 2.0);
            Canvas.SetTop(_hubGrid, CenterXY - HubDiameter / 2.0);

            var hubBg = new Ellipse
            {
                Width = HubDiameter,
                Height = HubDiameter,
                Fill = new RadialGradientBrush(
                    Color.FromArgb(246, 20, 30, 50),
                    Color.FromArgb(246, 10, 16, 29))
                {
                    GradientOrigin = new Point(0.5, 0.3),
                    Center = new Point(0.5, 0.4)
                },
                Stroke = new SolidColorBrush(Color.FromArgb(200, 44, 62, 90)),
                StrokeThickness = 1.4,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 32,
                    ShadowDepth = 6,
                    Opacity = 0.65
                }
            };
            _hubGrid.Children.Add(hubBg);

            // Idle content inside hub
            _hubIdlePanel = new StackPanel
            {
                Orientation = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(12, 8, 12, 6)
            };

            // Circular glowing icon badge (matching screenshot)
            var iconBadge = new Border
            {
                Width = 38,
                Height = 38,
                CornerRadius = new CornerRadius(19),
                Background = new SolidColorBrush(Color.FromArgb(46, 14, 165, 233)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(105, 56, 189, 248)),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 8),
                Child = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse(GetCategoryIconData(_selection.Category)),
                    Stroke = new SolidColorBrush(Color.FromRgb(56, 189, 248)),
                    StrokeThickness = 1.6,
                    StrokeLineJoin = PenLineJoin.Round,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    Width = 17,
                    Height = 17,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            _hubIdlePanel.Children.Add(iconBadge);

            // File name
            var fileNameText = new TextBlock
            {
                Text = _selection.DisplayName,
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Segoe UI"),
                FontWeight = FontWeights.SemiBold,
                FontSize = 12.5,
                MaxWidth = 152,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                ToolTip = string.Join("\n", _selection.Paths)
            };
            _hubIdlePanel.Children.Add(fileNameText);

            // Type · Category
            var typeText = new TextBlock
            {
                Text = _selection.TypeAndCategory,
                Foreground = new SolidColorBrush(Color.FromRgb(56, 189, 248)),
                FontFamily = new FontFamily("Segoe UI"),
                FontWeight = FontWeights.SemiBold,
                FontSize = 11.0,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 3, 0, 1)
            };
            _hubIdlePanel.Children.Add(typeText);

            // File size
            var sizeText = new TextBlock
            {
                Text = _selection.SizeText,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 10.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 9)
            };
            _hubIdlePanel.Children.Add(sizeText);

            // Fast | Bal | HQ segmented pill
            var pillTrack = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(22, 32, 51)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(42, 57, 82)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(2),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            var pillStack = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (QualityPreset preset in new[] { QualityPreset.Fast, QualityPreset.Bal, QualityPreset.HQ })
            {
                var p = preset;
                var lbl = new TextBlock
                {
                    Text = p.ToString(),
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 10.0,
                    FontWeight = FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                var btn = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(9, 3, 9, 3),
                    Cursor = Cursors.Hand,
                    ToolTip = p == QualityPreset.Fast
                        ? "Fast: Quick conversion, lighter output (Key: 1)"
                        : (p == QualityPreset.Bal
                            ? "Bal: Balanced speed and quality (Key: 2)"
                            : "HQ: Highest quality styling and compression (Key: 3)"),
                    Child = lbl
                };
                btn.MouseLeftButtonDown += (s, e) =>
                {
                    e.Handled = true;
                    SetPreset(p);
                };
                _presetPills[p] = btn;
                _presetLabels[p] = lbl;
                pillStack.Children.Add(btn);
            }
            pillTrack.Child = pillStack;
            _hubIdlePanel.Children.Add(pillTrack);
            UpdatePresetVisuals();

            _hubGrid.Children.Add(_hubIdlePanel);

            // Status / Progress overlay panel inside hub
            _hubStatusPanel = new StackPanel
            {
                Orientation = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            var spinnerGrid = new Grid
            {
                Width = 44,
                Height = 44,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 10)
            };
            var spinnerTrack = new Ellipse
            {
                Width = 42,
                Height = 42,
                Stroke = new SolidColorBrush(Color.FromArgb(40, 56, 189, 248)),
                StrokeThickness = 3
            };
            _spinnerArc = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 22,2 A 20,20 0 0 1 42,22"),
                Stroke = new SolidColorBrush(Color.FromRgb(14, 165, 233)),
                StrokeThickness = 3,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Width = 44,
                Height = 44,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new RotateTransform(0)
            };
            _checkMark = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 13,23 L 19,29 L 31,15"),
                Stroke = new SolidColorBrush(Color.FromRgb(34, 197, 94)),
                StrokeThickness = 3.2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 44,
                Height = 44,
                Visibility = Visibility.Collapsed
            };
            spinnerGrid.Children.Add(spinnerTrack);
            spinnerGrid.Children.Add(_spinnerArc);
            spinnerGrid.Children.Add(_checkMark);
            _hubStatusPanel.Children.Add(spinnerGrid);

            _statusTitleText = new TextBlock
            {
                Text = "Converting...",
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Segoe UI"),
                FontWeight = FontWeights.SemiBold,
                FontSize = 13,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _statusSubText = new TextBlock
            {
                Text = "",
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 10.5,
                MaxWidth = 152,
                TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0)
            };
            _hubStatusPanel.Children.Add(_statusTitleText);
            _hubStatusPanel.Children.Add(_statusSubText);
            _hubGrid.Children.Add(_hubStatusPanel);

            _rootCanvas.Children.Add(_hubGrid);

            // 3. Close ('×') button on upper-right perimeter of the center hub
            double closeAngleRad = -42.0 * Math.PI / 180.0;
            double hubRadius = HubDiameter / 2.0;
            double closeCx = CenterXY + (hubRadius - 2) * Math.Cos(closeAngleRad);
            double closeCy = CenterXY + (hubRadius - 2) * Math.Sin(closeAngleRad);
            const double closeSize = 26.0;

            var closeBorder = new Border
            {
                Width = closeSize,
                Height = closeSize,
                CornerRadius = new CornerRadius(closeSize / 2.0),
                Background = new SolidColorBrush(Color.FromRgb(39, 49, 66)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                BorderThickness = new Thickness(1.2),
                Cursor = Cursors.Hand,
                ToolTip = "Close (Esc)",
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 10, ShadowDepth = 2, Opacity = 0.5 },
                Child = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M 0,0 L 8,8 M 8,0 L 0,8"),
                    Stroke = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                    StrokeThickness = 1.6,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            closeBorder.MouseEnter += (s, e) =>
            {
                closeBorder.Background = new SolidColorBrush(Color.FromRgb(55, 65, 81));
                closeBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(248, 113, 113));
            };
            closeBorder.MouseLeave += (s, e) =>
            {
                closeBorder.Background = new SolidColorBrush(Color.FromRgb(39, 49, 66));
                closeBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105));
            };
            closeBorder.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                SafeClose();
            };
            Canvas.SetLeft(closeBorder, closeCx - closeSize / 2.0);
            Canvas.SetTop(closeBorder, closeCy - closeSize / 2.0);
            _rootCanvas.Children.Add(closeBorder);

            // 4. Preview filename pill (shown on hover)
            _previewPill = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(235, 15, 23, 42)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(140, 56, 189, 248)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 4, 10, 4),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            _previewPillText = new TextBlock
            {
                Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 10.5
            };
            _previewPill.Child = _previewPillText;
            Canvas.SetTop(_previewPill, CenterXY + hubRadius + 10);
            _rootCanvas.Children.Add(_previewPill);

            // 5. Outer Radial Format Nodes
            int count = _formats.Count;
            for (int i = 0; i < count; i++)
            {
                var fmt = _formats[i];
                double angleDeg = -90.0 + (360.0 / count) * i;
                double angleRad = angleDeg * Math.PI / 180.0;
                double nx = CenterXY + OrbitRadius * Math.Cos(angleRad);
                double ny = CenterXY + OrbitRadius * Math.Sin(angleRad);

                var node = CreateFormatNode(fmt);
                Canvas.SetLeft(node, nx - NodeDiameter / 2.0);
                Canvas.SetTop(node, ny - NodeDiameter / 2.0);
                _rootCanvas.Children.Add(node);
                _nodeElements.Add(node);
            }

            Content = _rootCanvas;
        }

        private Grid CreateFormatNode(FormatOption fmt)
        {
            var nodeGrid = new Grid
            {
                Width = NodeDiameter,
                Height = NodeDiameter,
                Cursor = Cursors.Hand,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new ScaleTransform(0.55, 0.55),
                Opacity = 0,
                ToolTip = fmt.Description
            };

            var circle = new Ellipse
            {
                Width = NodeDiameter,
                Height = NodeDiameter,
                Fill = new LinearGradientBrush(
                    Color.FromArgb(236, 44, 54, 72),
                    Color.FromArgb(236, 28, 36, 50),
                    90.0),
                Stroke = new SolidColorBrush(Color.FromArgb(190, 62, 78, 102)),
                StrokeThickness = 1.2,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 18,
                    ShadowDepth = 4,
                    Opacity = 0.50
                }
            };

            var stack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            double extFontSize = fmt.Label.Length >= 7 ? 10.5 : (fmt.Label.Length >= 5 ? 11.5 : 13.0);
            var extText = new TextBlock
            {
                Text = fmt.Label,
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Segoe UI"),
                FontWeight = FontWeights.Bold,
                FontSize = extFontSize,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            var catText = new TextBlock
            {
                Text = fmt.CategoryLabel,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                FontFamily = new FontFamily("Segoe UI"),
                FontWeight = FontWeights.SemiBold,
                FontSize = 8.2,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0)
            };

            stack.Children.Add(extText);
            stack.Children.Add(catText);
            nodeGrid.Children.Add(circle);
            nodeGrid.Children.Add(stack);

            nodeGrid.MouseEnter += (s, e) =>
            {
                if (_isConverting) return;
                circle.Stroke = new SolidColorBrush(Color.FromRgb(56, 189, 248));
                circle.StrokeThickness = 1.8;
                circle.Fill = new LinearGradientBrush(
                    Color.FromRgb(48, 63, 86),
                    Color.FromRgb(32, 43, 60),
                    90.0);
                AnimateScale(nodeGrid, 1.12, 110);

                string previewText = fmt.IsExtract
                    ? "Extract to folder/"
                    : (_selection.IsMulti
                        ? string.Format("Convert {0} items -> {1}", _selection.Paths.Length, fmt.Label)
                        : ("-> " + _selection.DisplayName + fmt.OutputExtension));
                _previewPillText.Text = previewText;
                _previewPill.Visibility = Visibility.Visible;
                _previewPill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Canvas.SetLeft(_previewPill, CenterXY - _previewPill.DesiredSize.Width / 2.0);
            };

            nodeGrid.MouseLeave += (s, e) =>
            {
                if (_isConverting) return;
                circle.Stroke = new SolidColorBrush(Color.FromArgb(185, 58, 74, 98));
                circle.StrokeThickness = 1.2;
                circle.Fill = new LinearGradientBrush(
                    Color.FromRgb(42, 52, 69),
                    Color.FromRgb(28, 36, 49),
                    90.0);
                AnimateScale(nodeGrid, 1.0, 110);
                _previewPill.Visibility = Visibility.Collapsed;
            };

            nodeGrid.MouseLeftButtonDown += async (s, e) =>
            {
                e.Handled = true;
                if (_isConverting) return;
                await ExecuteConversionAsync(fmt);
            };

            return nodeGrid;
        }

        private async Task ExecuteConversionAsync(FormatOption fmt)
        {
            _isConverting = true;
            _previewPill.Visibility = Visibility.Collapsed;
            _hubIdlePanel.Visibility = Visibility.Collapsed;
            _hubStatusPanel.Visibility = Visibility.Visible;
            _checkMark.Visibility = Visibility.Collapsed;
            _spinnerArc.Visibility = Visibility.Visible;
            _statusTitleText.Text = fmt.IsExtract ? "Extracting..." : ("Converting to " + fmt.Label);
            _statusSubText.Text = _quality + " preset";

            var spinAnim = new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(750))
            {
                RepeatBehavior = RepeatBehavior.Forever
            };
            ((RotateTransform)_spinnerArc.RenderTransform).BeginAnimation(RotateTransform.AngleProperty, spinAnim);

            ConversionResult result = await ConversionEngine.ConvertAsync(_selection, fmt, _quality);

            ((RotateTransform)_spinnerArc.RenderTransform).BeginAnimation(RotateTransform.AngleProperty, null);
            _spinnerArc.Visibility = Visibility.Collapsed;

            if (result.Success)
            {
                _checkMark.Visibility = Visibility.Visible;
                _statusTitleText.Text = "Done!";
                _statusSubText.Text = result.Message;

                if (_settings.SelectOutputInExplorer && !string.IsNullOrEmpty(result.OutputPath))
                {
                    ExplorerHelper.SelectInExplorer(result.OutputPath);
                }

                if (ConversionCompleted != null) ConversionCompleted(result);

                await Task.Delay(850);
                SafeClose();
            }
            else
            {
                _statusTitleText.Text = "Failed";
                _statusSubText.Text = result.Message;
                _isConverting = false;
                await Task.Delay(1800);
                _hubStatusPanel.Visibility = Visibility.Collapsed;
                _hubIdlePanel.Visibility = Visibility.Visible;
            }
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            AnimateScale(_hubGrid, 1.0, 170);
            _hubGrid.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));

            for (int i = 0; i < _nodeElements.Count; i++)
            {
                var node = _nodeElements[i];
                var delay = TimeSpan.FromMilliseconds(25 * i);
                var scale = (ScaleTransform)node.RenderTransform;
                var sx = new DoubleAnimation(0.55, 1.0, TimeSpan.FromMilliseconds(200))
                {
                    BeginTime = delay,
                    EasingFunction = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut }
                };
                var op = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)) { BeginTime = delay };
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, sx);
                node.BeginAnimation(OpacityProperty, op);
            }
        }

        private void SetPreset(QualityPreset preset)
        {
            _quality = preset;
            _settings.SetQualityPreset(preset);
            UpdatePresetVisuals();
        }

        private void UpdatePresetVisuals()
        {
            foreach (var kv in _presetPills)
            {
                bool active = kv.Key == _quality;
                kv.Value.Background = active
                    ? new SolidColorBrush(Color.FromRgb(0, 149, 255))
                    : Brushes.Transparent;
                _presetLabels[kv.Key].Foreground = active
                    ? Brushes.White
                    : new SolidColorBrush(Color.FromRgb(148, 163, 184));
            }
        }

        private void PositionWindow(Point? anchorScreenPx)
        {
            // Determine target center in screen pixels, then convert to WPF DIPs
            System.Drawing.Point pxPt;
            if (anchorScreenPx.HasValue)
            {
                pxPt = new System.Drawing.Point((int)anchorScreenPx.Value.X, (int)anchorScreenPx.Value.Y);
            }
            else
            {
                pxPt = System.Windows.Forms.Cursor.Position;
            }

            var screen = System.Windows.Forms.Screen.FromPoint(pxPt);
            var work = screen.WorkingArea;

            double dpiScaleX = 1.0, dpiScaleY = 1.0;
            try
            {
                using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
                {
                    dpiScaleX = g.DpiX / 96.0;
                    dpiScaleY = g.DpiY / 96.0;
                }
            }
            catch { }

            double targetCenterX = pxPt.X / dpiScaleX;
            double targetCenterY = pxPt.Y / dpiScaleY;

            double left = targetCenterX - CanvasSize / 2.0;
            double top = targetCenterY - CanvasSize / 2.0;

            double minLeft = work.Left / dpiScaleX;
            double minTop = work.Top / dpiScaleY;
            double maxLeft = (work.Right / dpiScaleX) - CanvasSize;
            double maxTop = (work.Bottom / dpiScaleY) - CanvasSize;

            if (left < minLeft) left = minLeft;
            if (left > maxLeft) left = maxLeft;
            if (top < minTop) top = minTop;
            if (top > maxTop) top = maxTop;

            Left = left;
            Top = top;
        }

        private void OnWindowKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && !_isConverting) SafeClose();
            else if (e.Key == Key.D1 || e.Key == Key.NumPad1) SetPreset(QualityPreset.Fast);
            else if (e.Key == Key.D2 || e.Key == Key.NumPad2) SetPreset(QualityPreset.Bal);
            else if (e.Key == Key.D3 || e.Key == Key.NumPad3) SetPreset(QualityPreset.HQ);
        }

        private void OnFileDrop(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                var dropped = e.Data.GetData(DataFormats.FileDrop) as string[];
                var info = ConversionEngine.InspectSelection(dropped);
                if (info != null)
                {
                    var next = new RadialOverlayWindow(info, _settings, new Point(Left + CanvasSize / 2.0, Top + CanvasSize / 2.0));
                    next.Show();
                    next.Activate();
                    SafeClose();
                }
            }
        }

        private void SafeClose()
        {
            try { Close(); } catch { }
        }

        private static void AnimateScale(UIElement element, double to, int ms)
        {
            var st = (ScaleTransform)element.RenderTransform;
            var anim = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
        }

        private static string GetCategoryIconData(FileCategory category)
        {
            switch (category)
            {
                case FileCategory.Image:
                    return "M 3,5 C 3,3.9 3.9,3 5,3 L 19,3 C 20.1,3 21,3.9 21,5 L 21,19 C 21,20.1 20.1,21 19,21 L 5,21 C 3.9,21 3,20.1 3,19 Z M 8.5,10 A 1.5,1.5 0 1 0 8.5,7 A 1.5,1.5 0 1 0 8.5,10 Z M 21,15 L 16,10 L 5,21";
                case FileCategory.Archive:
                    return "M 4,4 L 20,4 L 20,8 L 4,8 Z M 5,8 L 19,8 L 19,20 L 5,20 Z M 10,12 L 14,12";
                case FileCategory.Data:
                    return "M 8,4 C 6,4 6,6 6,8 L 6,10 C 6,11 4.5,12 4.5,12 C 4.5,12 6,13 6,14 L 6,16 C 6,18 6,20 8,20 M 16,4 C 18,4 18,6 18,8 L 18,10 C 18,11 19.5,12 19.5,12 C 19.5,12 18,13 18,14 L 18,16 C 18,18 18,20 16,20";
                case FileCategory.Audio:
                    return "M 9,18 L 9,5 L 20,3 L 20,16 M 6,21 A 3,3 0 1 0 9,18 A 3,3 0 1 0 6,21 Z M 17,19 A 3,3 0 1 0 20,16 A 3,3 0 1 0 17,19 Z";
                case FileCategory.Video:
                    return "M 3,6 C 3,4.9 3.9,4 5,4 L 19,4 C 20.1,4 21,4.9 21,6 L 21,18 C 21,19.1 20.1,20 19,20 L 5,20 C 3.9,20 3,19.1 3,18 Z M 10,9 L 15,12 L 10,15 Z";
                case FileCategory.Folder:
                    return "M 3,6 C 3,4.9 3.9,4 5,4 L 9.5,4 L 11.5,6.5 L 19,6.5 C 20.1,6.5 21,7.4 21,8.5 L 21,18 C 21,19.1 20.1,20 19,20 L 5,20 C 3.9,20 3,19.1 3,18 Z";
                default:
                    // Document page with folded corner & text lines (matches screenshot!)
                    return "M 6,2 L 14,2 L 19,7 L 19,21 C 19,21.6 18.6,22 18,22 L 6,22 C 5.4,22 5,21.6 5,21 L 5,3 C 5,2.4 5.4,2 6,2 Z M 14,2 L 14,7 L 19,7 M 9,12 L 15,12 M 9,16 L 15,16 M 9,8 L 11,8";
            }
        }
    }
}
