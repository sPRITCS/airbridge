// Logo.cs: the AirBridge mark (a figure inside broadcast rings), as vector shapes.
//
// Traced from the original artwork. Coordinates are centred on the figure's head, y points
// down, and the whole mark fits a 196 x 196 square. Angles are clockwise from 3 o'clock.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace AirBridge
{
    static class LogoGeometry
    {
        public const double Size = 196, Half = 98;

        public struct Arc
        {
            public readonly double Radius, Thickness, Start, Sweep;
            public Arc(double radius, double thickness, double start, double sweep)
            {
                Radius = radius; Thickness = thickness; Start = start; Sweep = sweep;
            }
        }

        // Broadcast rings, innermost first. All open at the bottom.
        public static readonly Arc Halo = new Arc(35.5, 17, 211.4, 117.2);
        public static readonly Arc Middle = new Arc(62.5, 17, 129, 282);
        public static readonly Arc Outer = new Arc(89, 18, 116.6, 306.8);

        // The figure: head, raised arms (the lower half of the halo's circle), torso, legs.
        public const double HeadRadius = 17;
        public static readonly Arc Arms = new Arc(35.5, 17, 14, 152);
        public static readonly Rect Torso = new Rect(-20.5, 27, 41, 48);
        public static readonly Rect LeftLeg = new Rect(-20.5, 60, 16.5, 37);
        public static readonly Rect RightLeg = new Rect(4, 60, 16.5, 37);
        public const double LegRound = 8.25;

        public static Geometry ArcPath(Arc a)
        {
            double s = a.Start * Math.PI / 180, e = (a.Start + a.Sweep) * Math.PI / 180;
            var figure = new PathFigure
            {
                StartPoint = new Point(a.Radius * Math.Cos(s), a.Radius * Math.Sin(s)),
                IsClosed = false,
                IsFilled = false,
            };
            figure.Segments.Add(new ArcSegment(new Point(a.Radius * Math.Cos(e), a.Radius * Math.Sin(e)),
                new Size(a.Radius, a.Radius), 0, a.Sweep > 180, SweepDirection.Clockwise, true));
            var geometry = new PathGeometry();
            geometry.Figures.Add(figure);
            return geometry;
        }
    }

    // The mark as a WPF element. The rings can show the app's state:
    //   Playing    rings in green, rippling outwards
    //   Connected  rings in white, still
    //   Searching  rings in amber, slowly sweeping
    //   Off        everything dimmed
    sealed class LogoMark : Viewbox
    {
        public static readonly Color Live = Color.FromRgb(0x3D, 0xD6, 0x8C);
        public static readonly Color Seeking = Color.FromRgb(0xF2, 0xB5, 0x4A);
        public static readonly Color Ink = Color.FromRgb(0xF2, 0xF2, 0xF2);
        public static readonly Color Dim = Color.FromRgb(0x6E, 0x6E, 0x70);

        readonly SolidColorBrush figureBrush = new SolidColorBrush(Ink);
        readonly SolidColorBrush ringBrush = new SolidColorBrush(Ink);
        readonly Path[] rings = new Path[3];
        readonly bool showsState;
        BridgeState state = BridgeState.Connected;
        bool moving;

        public LogoMark(double size, bool showsState)
        {
            this.showsState = showsState;
            Width = size;
            Height = size;
            var canvas = new Canvas { Width = LogoGeometry.Size, Height = LogoGeometry.Size };

            var arcs = new[] { LogoGeometry.Halo, LogoGeometry.Middle, LogoGeometry.Outer };
            for (int i = 0; i < 3; i++)
            {
                rings[i] = Stroke(arcs[i], ringBrush);
                canvas.Children.Add(rings[i]);
            }
            canvas.Children.Add(Stroke(LogoGeometry.Arms, figureBrush));
            var head = new Ellipse { Width = LogoGeometry.HeadRadius * 2, Height = LogoGeometry.HeadRadius * 2, Fill = figureBrush };
            Place(head, -LogoGeometry.HeadRadius, -LogoGeometry.HeadRadius);
            canvas.Children.Add(head);
            canvas.Children.Add(Block(LogoGeometry.Torso, 0));
            canvas.Children.Add(Block(LogoGeometry.LeftLeg, LogoGeometry.LegRound));
            canvas.Children.Add(Block(LogoGeometry.RightLeg, LogoGeometry.LegRound));
            Child = canvas;
        }

        Path Stroke(LogoGeometry.Arc arc, Brush brush)
        {
            var path = new Path
            {
                Data = LogoGeometry.ArcPath(arc),
                Stroke = brush,
                StrokeThickness = arc.Thickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
            };
            Place(path, 0, 0);
            return path;
        }

        Rectangle Block(Rect r, double round)
        {
            var block = new Rectangle { Width = r.Width, Height = r.Height, RadiusX = round, RadiusY = round, Fill = figureBrush };
            Place(block, r.X, r.Y);
            return block;
        }

        static void Place(UIElement e, double x, double y)
        {
            Canvas.SetLeft(e, LogoGeometry.Half + x);
            Canvas.SetTop(e, LogoGeometry.Half + y);
        }

        public void SetState(BridgeState newState, bool animate)
        {
            if (!showsState) return;
            state = newState;
            bool off = newState == BridgeState.Off || newState == BridgeState.NoPhone;
            Color figure = off ? Dim : Ink;
            Color ring = newState == BridgeState.Playing ? Live
                : newState == BridgeState.Searching ? Seeking
                : off ? Dim : Ink;
            if (animate)
            {
                Theme.Recolor(figureBrush, figure, 400);
                Theme.Recolor(ringBrush, ring, 400);
            }
            else
            {
                figureBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
                ringBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
                figureBrush.Color = figure;
                ringBrush.Color = ring;
            }
            ApplyMotion(animate);
        }

        public void StartMotion() { moving = true; ApplyMotion(false); }

        public void StopMotion()
        {
            moving = false;
            foreach (var ring in rings) ring.BeginAnimation(OpacityProperty, null);
            ApplyMotion(false);
        }

        void ApplyMotion(bool animate)
        {
            bool ripple = moving && (state == BridgeState.Playing || state == BridgeState.Searching);
            for (int i = 0; i < rings.Length; i++)
            {
                if (ripple)
                {
                    // A pulse that travels outwards ring by ring, like a signal.
                    bool live = state == BridgeState.Playing;
                    double period = live ? 1.8 : 2.6, low = live ? 0.3 : 0.2;
                    var pulse = new DoubleAnimationUsingKeyFrames
                    {
                        Duration = TimeSpan.FromSeconds(period),
                        RepeatBehavior = RepeatBehavior.Forever,
                        BeginTime = TimeSpan.FromSeconds(i * (live ? 0.22 : 0.4)),
                    };
                    pulse.KeyFrames.Add(new LinearDoubleKeyFrame(low, KeyTime.FromPercent(0)));
                    pulse.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(0.18), Theme.EaseOut));
                    pulse.KeyFrames.Add(new EasingDoubleKeyFrame(low, KeyTime.FromPercent(0.62), Theme.EaseInOut));
                    pulse.KeyFrames.Add(new LinearDoubleKeyFrame(low, KeyTime.FromPercent(1)));
                    rings[i].Opacity = low;
                    rings[i].BeginAnimation(OpacityProperty, pulse);
                }
                else
                {
                    double still = state == BridgeState.Connected ? 0.55 : state == BridgeState.Playing ? 1 : 0.45;
                    if (!showsState) still = 1;
                    if (animate) rings[i].BeginAnimation(OpacityProperty, Theme.To(still, 400));
                    else { rings[i].BeginAnimation(OpacityProperty, null); rings[i].Opacity = still; }
                }
            }
        }
    }
}
