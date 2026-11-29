using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using TehranWidget.Models;

namespace TehranWidget.Controls
{
    public sealed class WeatherIconControl : UserControl
    {
        public static readonly DependencyProperty IconKindProperty =
            DependencyProperty.Register(
                nameof(IconKind),
                typeof(WeatherIconKind),
                typeof(WeatherIconControl),
                new PropertyMetadata(WeatherIconKind.ClearDay, OnIconPropertyChanged));

        public static readonly DependencyProperty IconSizeProperty =
            DependencyProperty.Register(
                nameof(IconSize),
                typeof(double),
                typeof(WeatherIconControl),
                new PropertyMetadata(48.0, OnSizePropertyChanged));

        private readonly Viewbox _viewbox;
        private readonly Canvas _canvas;

        public WeatherIconKind IconKind
        {
            get => (WeatherIconKind)GetValue(IconKindProperty);
            set => SetValue(IconKindProperty, value);
        }

        public double IconSize
        {
            get => (double)GetValue(IconSizeProperty);
            set => SetValue(IconSizeProperty, value);
        }

        public WeatherIconControl()
        {
            _canvas = new Canvas { Width = 48, Height = 48 };
            _viewbox = new Viewbox
            {
                Width = 48,
                Height = 48,
                Stretch = Stretch.Uniform,
                Child = _canvas
            };
            Content = _viewbox;
            IsHitTestVisible = false;
            RenderIcon();
        }

        private static void OnIconPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is WeatherIconControl ctrl)
            {
                ctrl.RenderIcon();
            }
        }

        private static void OnSizePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is WeatherIconControl ctrl && e.NewValue is double sz)
            {
                ctrl._viewbox.Width = sz;
                ctrl._viewbox.Height = sz;
                ctrl.Width = sz;
                ctrl.Height = sz;
            }
        }

        private void RenderIcon()
        {
            _canvas.Children.Clear();

            switch (IconKind)
            {
                case WeatherIconKind.ClearDay:
                    DrawSun(cx: 24, cy: 24, radius: 10.5, rayInner: 14.5, rayOuter: 19.0, haloRadius: 21.0);
                    break;

                case WeatherIconKind.ClearNight:
                    DrawMoon(cx: 23, cy: 24, scale: 1.0, withHalo: true);
                    DrawStar(36, 13, 3.2, "#FDE68A");
                    DrawStar(12, 16, 2.2, "#BAE6FD");
                    break;

                case WeatherIconKind.PartlyCloudyDay:
                    DrawSun(cx: 32, cy: 17, radius: 8.0, rayInner: 10.8, rayOuter: 14.0, haloRadius: 15.0);
                    DrawCloud(offsetX: 3, offsetY: 13, scale: 0.92, topHex: "#FFFFFF", bottomHex: "#CBD5E1", strokeHex: "#55FFFFFF");
                    break;

                case WeatherIconKind.PartlyCloudyNight:
                    DrawMoon(cx: 32, cy: 16, scale: 0.72, withHalo: true);
                    DrawStar(14, 12, 2.4, "#E0E7FF");
                    DrawCloud(offsetX: 3, offsetY: 13, scale: 0.92, topHex: "#E2E8F0", bottomHex: "#94A3B8", strokeHex: "#44FFFFFF");
                    break;

                case WeatherIconKind.Cloudy:
                    DrawCloud(offsetX: 11, offsetY: 8, scale: 0.76, topHex: "#94A3B8", bottomHex: "#64748B", strokeHex: "#30FFFFFF");
                    DrawCloud(offsetX: 2, offsetY: 14, scale: 0.92, topHex: "#F1F5F9", bottomHex: "#94A3B8", strokeHex: "#55FFFFFF");
                    break;

                case WeatherIconKind.Fog:
                    DrawCloud(offsetX: 4, offsetY: 6, scale: 0.88, topHex: "#E2E8F0", bottomHex: "#94A3B8", strokeHex: "#44FFFFFF");
                    DrawMistLine(9, 32, 30, "#94A3B8", 0.9);
                    DrawMistLine(12, 37, 26, "#CBD5E1", 0.75);
                    DrawMistLine(7, 42, 28, "#64748B", 0.65);
                    break;

                case WeatherIconKind.Drizzle:
                    DrawCloud(offsetX: 4, offsetY: 5, scale: 0.88, topHex: "#E2E8F0", bottomHex: "#94A3B8", strokeHex: "#44FFFFFF");
                    DrawRainDrop(15, 32, 6.0, "#7DD3FC", "#0EA5E9");
                    DrawRainDrop(25, 34, 6.0, "#7DD3FC", "#0EA5E9");
                    DrawRainDrop(34, 31, 6.0, "#7DD3FC", "#0EA5E9");
                    break;

                case WeatherIconKind.Rain:
                    DrawCloud(offsetX: 4, offsetY: 4, scale: 0.88, topHex: "#CBD5E1", bottomHex: "#64748B", strokeHex: "#44FFFFFF");
                    DrawRainDrop(14, 31, 8.5, "#38BDF8", "#0284C7");
                    DrawRainDrop(24, 33, 9.0, "#38BDF8", "#0284C7");
                    DrawRainDrop(33, 30, 8.5, "#38BDF8", "#0284C7");
                    break;

                case WeatherIconKind.HeavyRain:
                    DrawCloud(offsetX: 4, offsetY: 3, scale: 0.88, topHex: "#94A3B8", bottomHex: "#475569", strokeHex: "#38FFFFFF");
                    DrawRainDrop(12, 30, 9.5, "#38BDF8", "#0284C7");
                    DrawRainDrop(20, 33, 10.5, "#7DD3FC", "#0284C7");
                    DrawRainDrop(28, 30, 9.5, "#38BDF8", "#0284C7");
                    DrawRainDrop(36, 33, 9.5, "#7DD3FC", "#0284C7");
                    break;

                case WeatherIconKind.Snow:
                    DrawCloud(offsetX: 4, offsetY: 4, scale: 0.88, topHex: "#F1F5F9", bottomHex: "#94A3B8", strokeHex: "#55FFFFFF");
                    DrawSnowflake(15, 34, 2.5, "#E0F2FE");
                    DrawSnowflake(25, 37, 2.8, "#FFFFFF");
                    DrawSnowflake(34, 33, 2.4, "#BAE6FD");
                    DrawSnowflake(20, 41, 1.9, "#7DD3FC");
                    DrawSnowflake(31, 41, 1.9, "#E0F2FE");
                    break;

                case WeatherIconKind.Storm:
                    DrawCloud(offsetX: 4, offsetY: 3, scale: 0.88, topHex: "#94A3B8", bottomHex: "#475569", strokeHex: "#38FFFFFF");
                    DrawLightningBolt(22, 27);
                    DrawRainDrop(13, 33, 7.5, "#38BDF8", "#0284C7");
                    DrawRainDrop(35, 33, 7.5, "#38BDF8", "#0284C7");
                    break;
            }
        }

        private void DrawSun(double cx, double cy, double radius, double rayInner, double rayOuter, double haloRadius)
        {
            var halo = new Ellipse
            {
                Width = haloRadius * 2,
                Height = haloRadius * 2,
                Fill = new RadialGradientBrush
                {
                    GradientStops =
                    {
                        new GradientStop(ColorFromHex("#66FBBF24"), 0.0),
                        new GradientStop(ColorFromHex("#22F59E0B"), 0.55),
                        new GradientStop(ColorFromHex("#00F59E0B"), 1.0)
                    }
                }
            };
            Canvas.SetLeft(halo, cx - haloRadius);
            Canvas.SetTop(halo, cy - haloRadius);
            _canvas.Children.Add(halo);

            var rayBrush = new SolidColorBrush(ColorFromHex("#FCD34D"));
            for (int i = 0; i < 8; i++)
            {
                double angle = i * Math.PI / 4.0;
                double x1 = cx + Math.Cos(angle) * rayInner;
                double y1 = cy + Math.Sin(angle) * rayInner;
                double x2 = cx + Math.Cos(angle) * rayOuter;
                double y2 = cy + Math.Sin(angle) * rayOuter;

                var ray = new Line
                {
                    X1 = x1,
                    Y1 = y1,
                    X2 = x2,
                    Y2 = y2,
                    Stroke = rayBrush,
                    StrokeThickness = 2.4,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
                _canvas.Children.Add(ray);
            }

            var sun = new Ellipse
            {
                Width = radius * 2,
                Height = radius * 2,
                Fill = new LinearGradientBrush(
                    ColorFromHex("#FEF08A"),
                    ColorFromHex("#F59E0B"),
                    new Point(0.15, 0.1),
                    new Point(0.85, 0.9))
            };
            Canvas.SetLeft(sun, cx - radius);
            Canvas.SetTop(sun, cy - radius);
            _canvas.Children.Add(sun);
        }

        private void DrawMoon(double cx, double cy, double scale, bool withHalo)
        {
            if (withHalo)
            {
                double hr = 19.0 * scale;
                var halo = new Ellipse
                {
                    Width = hr * 2,
                    Height = hr * 2,
                    Fill = new RadialGradientBrush
                    {
                        GradientStops =
                        {
                            new GradientStop(ColorFromHex("#44818CF8"), 0.0),
                            new GradientStop(ColorFromHex("#006366F1"), 1.0)
                        }
                    }
                };
                Canvas.SetLeft(halo, cx - hr);
                Canvas.SetTop(halo, cy - hr);
                _canvas.Children.Add(halo);
            }

            double r = 12.0 * scale;
            var outer = new EllipseGeometry(new Point(cx, cy), r, r);
            var cutout = new EllipseGeometry(new Point(cx + 5.2 * scale, cy - 3.6 * scale), r * 0.88, r * 0.88);
            var crescent = new CombinedGeometry(GeometryCombineMode.Exclude, outer, cutout);

            var moonPath = new Path
            {
                Data = crescent,
                Fill = new LinearGradientBrush(
                    ColorFromHex("#F8FAFC"),
                    ColorFromHex("#93C5FD"),
                    new Point(0, 0),
                    new Point(1, 1))
            };
            _canvas.Children.Add(moonPath);
        }

        private void DrawStar(double cx, double cy, double size, string hex)
        {
            var geom = new PathGeometry();
            var fig = new PathFigure { StartPoint = new Point(cx, cy - size), IsClosed = true };
            double inner = size * 0.34;
            fig.Segments.Add(new LineSegment(new Point(cx + inner, cy - inner), true));
            fig.Segments.Add(new LineSegment(new Point(cx + size, cy), true));
            fig.Segments.Add(new LineSegment(new Point(cx + inner, cy + inner), true));
            fig.Segments.Add(new LineSegment(new Point(cx, cy + size), true));
            fig.Segments.Add(new LineSegment(new Point(cx - inner, cy + inner), true));
            fig.Segments.Add(new LineSegment(new Point(cx - size, cy), true));
            fig.Segments.Add(new LineSegment(new Point(cx - inner, cy - inner), true));
            geom.Figures.Add(fig);

            var star = new Path
            {
                Data = geom,
                Fill = new SolidColorBrush(ColorFromHex(hex))
            };
            _canvas.Children.Add(star);
        }

        private void DrawCloud(double offsetX, double offsetY, double scale, string topHex, string bottomHex, string strokeHex)
        {
            Geometry cloudGeom = Geometry.Parse(
                "M 11,24 C 6.6,24 3,20.4 3,16 C 3,11.9 6.1,8.5 10.1,8.1 C 11.7,3.4 16.1,0 21.3,0 " +
                "C 27.6,0 32.8,4.9 33.3,11.1 C 36.6,11.8 39,14.7 39,18.1 C 39,21.9 35.9,24 32,24 Z");

            var transform = new TransformGroup();
            transform.Children.Add(new ScaleTransform(scale, scale));
            transform.Children.Add(new TranslateTransform(offsetX, offsetY));

            var path = new Path
            {
                Data = cloudGeom,
                RenderTransform = transform,
                Fill = new LinearGradientBrush(
                    ColorFromHex(topHex),
                    ColorFromHex(bottomHex),
                    new Point(0.3, 0),
                    new Point(0.7, 1)),
                Stroke = new SolidColorBrush(ColorFromHex(strokeHex)),
                StrokeThickness = 0.8
            };
            _canvas.Children.Add(path);
        }

        private void DrawMistLine(double x, double y, double length, string hex, double opacity)
        {
            var line = new Line
            {
                X1 = x,
                Y1 = y,
                X2 = x + length,
                Y2 = y,
                Stroke = new SolidColorBrush(ColorFromHex(hex)) { Opacity = opacity },
                StrokeThickness = 2.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            _canvas.Children.Add(line);
        }

        private void DrawRainDrop(double x, double y, double length, string topHex, string bottomHex)
        {
            var drop = new Line
            {
                X1 = x,
                Y1 = y,
                X2 = x - 2.6,
                Y2 = y + length,
                Stroke = new LinearGradientBrush(
                    ColorFromHex(topHex),
                    ColorFromHex(bottomHex),
                    new Point(0, 0),
                    new Point(0, 1)),
                StrokeThickness = 2.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            _canvas.Children.Add(drop);
        }

        private void DrawSnowflake(double cx, double cy, double radius, string hex)
        {
            var dot = new Ellipse
            {
                Width = radius * 2,
                Height = radius * 2,
                Fill = new SolidColorBrush(ColorFromHex(hex))
            };
            Canvas.SetLeft(dot, cx - radius);
            Canvas.SetTop(dot, cy - radius);
            _canvas.Children.Add(dot);
        }

        private void DrawLightningBolt(double x, double y)
        {
            Geometry bolt = Geometry.Parse("M 4,0 L 0,9 L 4.5,9 L 2.2,17 L 10,6.5 L 5.2,6.5 Z");

            var path = new Path
            {
                Data = bolt,
                RenderTransform = new TranslateTransform(x - 1, y),
                Fill = new LinearGradientBrush(
                    ColorFromHex("#FEF08A"),
                    ColorFromHex("#F59E0B"),
                    new Point(0, 0),
                    new Point(1, 1))
            };
            _canvas.Children.Add(path);
        }

        private static Color ColorFromHex(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }
    }
}
