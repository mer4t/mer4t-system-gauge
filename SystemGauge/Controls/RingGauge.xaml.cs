using System;
using System.Windows;
using System.Windows.Media;

namespace SystemGauge.Controls
{
    public partial class RingGauge : System.Windows.Controls.UserControl
    {
        private const double Diameter = 200.0;
        private const double StrokeThickness = 14.0;
        private const double StartAngleDegrees = -90.0;
        private const double MaxSweepDegrees = 359.5;

        public static readonly DependencyProperty ValueProperty =
            DependencyProperty.Register(
                nameof(Value),
                typeof(double),
                typeof(RingGauge),
                new PropertyMetadata(0.0, OnValueChanged));

        public RingGauge()
        {
            InitializeComponent();
        }

        public double Value
        {
            get => (double)GetValue(ValueProperty);
            set => SetValue(ValueProperty, value);
        }

        public SolidColorBrush ArcBrush => ArcColorBrush;

        private static void OnValueChanged(
            DependencyObject d,
            DependencyPropertyChangedEventArgs e)
        {
            ((RingGauge)d).UpdateArc((double)e.NewValue);
        }

        private void UpdateArc(
            double value)
        {
            double clamped = Math.Clamp(value, 0, 100);
            double sweep = Math.Min(clamped / 100.0 * 360.0, MaxSweepDegrees);

            if (sweep <= 0.5)
            {
                ArcPath.Data = null;
                return;
            }

            double radius = (Diameter - StrokeThickness) / 2.0;
            Point center = new(Diameter / 2.0, Diameter / 2.0);

            double endAngle = StartAngleDegrees + sweep;
            Point start = PointOnCircle(center, radius, StartAngleDegrees);
            Point end = PointOnCircle(center, radius, endAngle);
            bool isLargeArc = sweep > 180.0;

            PathFigure figure = new()
            {
                StartPoint = start,
                IsClosed = false
            };

            figure.Segments.Add(
                new ArcSegment(
                    end,
                    new Size(radius, radius),
                    0,
                    isLargeArc,
                    SweepDirection.Clockwise,
                    true));

            PathGeometry geometry = new();
            geometry.Figures.Add(figure);

            ArcPath.Data = geometry;
        }

        private static Point PointOnCircle(
            Point center,
            double radius,
            double angleDegrees)
        {
            double radians = angleDegrees * Math.PI / 180.0;

            return new Point(
                center.X + (radius * Math.Cos(radians)),
                center.Y + (radius * Math.Sin(radians)));
        }
    }
}
