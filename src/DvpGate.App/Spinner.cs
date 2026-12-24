using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DvpGate.App
{
    /// <summary>Vòng chờ: đậm ở đầu, mờ dần về đuôi, quay liên tục khi đang hiện.</summary>
    public sealed class Spinner : FrameworkElement
    {
        public static readonly DependencyProperty BrushProperty = DependencyProperty.Register(
            nameof(Brush), typeof(Brush), typeof(Spinner), new FrameworkPropertyMetadata(Brushes.SteelBlue, FrameworkPropertyMetadataOptions.AffectsRender));

        private readonly RotateTransform _spin = new RotateTransform();

        public Spinner()
        {
            RenderTransformOrigin = new Point(0.5, 0.5);
            RenderTransform = _spin;
            // Ẩn thì dừng quay, khỏi tốn máy.
            IsVisibleChanged += (s, e) => _spin.BeginAnimation(RotateTransform.AngleProperty, IsVisible
                ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever }
                : null);
        }

        public Brush Brush
        {
            get => (Brush)GetValue(BrushProperty);
            set => SetValue(BrushProperty, value);
        }

        protected override void OnRender(DrawingContext dc)
        {
            const int parts = 40;
            const double sweep = 320;
            var size = Math.Min(ActualWidth, ActualHeight);
            var thick = size * 0.13;
            var radius = (size - thick) / 2;
            var centre = new Point(ActualWidth / 2, ActualHeight / 2);
            Point At(double degrees)
            {
                var a = degrees * Math.PI / 180;
                return new Point(centre.X + radius * Math.Sin(a), centre.Y - radius * Math.Cos(a));
            }

            // WPF không có dải màu theo vòng tròn: ghép nhiều cung ngắn, độ đậm tăng dần.
            for (var i = 0; i < parts; i++)
            {
                var figure = new PathFigure { StartPoint = At(sweep * i / parts) };
                figure.Segments.Add(new ArcSegment(At(sweep * (i + 1.25) / parts), new Size(radius, radius), 0, false, SweepDirection.Clockwise, true));
                dc.PushOpacity((i + 1.0) / parts);
                dc.DrawGeometry(null, new Pen(Brush, thick), new PathGeometry(new[] { figure }));
                dc.Pop();
            }
            // Đầu vòng bo tròn.
            dc.DrawEllipse(Brush, null, At(sweep), thick / 2, thick / 2);
        }
    }
}
