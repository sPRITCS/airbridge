// Parts.cs: building blocks shared by the home screen and the setup guide.
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace AirBridge
{
    static class Parts
    {
        public static readonly FontFamily Glyphs = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

        public static Style Style(string key) { return (Style)Application.Current.Resources[key]; }
        public static Brush Resource(string key) { return (Brush)Application.Current.Resources[key]; }

        public static TextBlock Glyph(string glyph, double size, Color color)
        {
            return new TextBlock
            {
                Text = glyph,
                FontFamily = Glyphs,
                FontSize = size,
                Foreground = new SolidColorBrush(color),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
        }

        public static TextBlock Text(string text, string style)
        {
            return new TextBlock { Text = text, Style = Style(style) };
        }

        public static void OpenSettings(string uri, PhoneBridge bridge)
        {
            try { System.Diagnostics.Process.Start(uri); } catch { }
            bridge.CheckSoon();
        }

        sealed class Target { public string Text; }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBlock, Target> targets =
            new System.Runtime.CompilerServices.ConditionalWeakTable<TextBlock, Target>();

        // Swaps text with a quick fade, so status changes don't just snap. Compares against
        // the text it's heading to (not what's on screen mid-fade), and only the latest
        // change gets applied, so quick back-and-forth changes can't leave stale text.
        public static void SetText(TextBlock block, string text)
        {
            var target = targets.GetOrCreateValue(block);
            if (target.Text == null) target.Text = block.Text;
            if (target.Text == text) return;
            target.Text = text;

            if (!block.IsLoaded || !block.IsVisible)
            {
                block.BeginAnimation(UIElement.OpacityProperty, null);
                block.Opacity = 1;
                block.Text = text;
                return;
            }
            var fadeOut = Theme.To(0, 90);
            fadeOut.Completed += (s, e) =>
            {
                if (target.Text != text) return;   // a newer change took over
                block.Text = text;
                block.BeginAnimation(UIElement.OpacityProperty, Theme.To(1, 200));
            };
            block.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }
    }

    // The path the sound takes: phone -> this PC -> output, with real device names.
    sealed class RouteView : Border
    {
        readonly PhoneBridge bridge;
        readonly Grid grid = new Grid();
        readonly Canvas wire = new Canvas { IsHitTestVisible = false };
        readonly Rectangle line = new Rectangle { Width = 1.5, Fill = new SolidColorBrush(Color.FromArgb(0x3A, 255, 255, 255)) };
        readonly Ellipse pulse = new Ellipse { Width = 7, Height = 7, Opacity = 0, Fill = new SolidColorBrush(Theme.Live) };
        readonly TranslateTransform pulseMove = new TranslateTransform();
        readonly Node phoneNode, pcNode, outputNode;
        readonly TextBlock phoneName, pcState, outputName;
        readonly Button phoneAction;
        readonly Popup picker = new Popup();
        readonly StackPanel pickerList = new StackPanel();
        double top, bottom, pulseTop, pulseBottom;
        bool moving, playing, pulsing;

        sealed class Node
        {
            public readonly Border Circle;
            public readonly SolidColorBrush Ink = new SolidColorBrush(Theme.Tertiary);
            Color? shown;
            public Node(string glyph)
            {
                var icon = Parts.Glyph(glyph, 12, Theme.Text);
                icon.Foreground = Ink;
                Circle = new Border
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = new CornerRadius(14),
                    BorderThickness = new Thickness(1.2),
                    BorderBrush = Ink,
                    Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x1D, 0x20)),
                    Child = icon,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center,
                };
            }
            public void Light(Color c, bool animate)
            {
                if (shown == c) return;   // refreshes come every second; only animate real changes
                shown = c;
                if (animate) Theme.Recolor(Ink, c, 300);
                else { Ink.BeginAnimation(SolidColorBrush.ColorProperty, null); Ink.Color = c; }
            }
        }

        public RouteView(PhoneBridge bridge)
        {
            this.bridge = bridge;
            Style = Parts.Style("Row");
            Padding = new Thickness(14, 4, 12, 4);

            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            for (int i = 0; i < 3; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid.SetRowSpan(wire, 3);
            wire.Children.Add(line);
            pulse.RenderTransform = pulseMove;
            wire.Children.Add(pulse);
            grid.Children.Add(wire);

            phoneNode = new Node("");
            pcNode = new Node("");
            outputNode = new Node("");

            phoneName = Value();
            phoneAction = Link("Change");
            phoneAction.Click += (s, e) => OnPhoneAction();
            AddRow(0, phoneNode, "Phone", phoneName, phoneAction);

            var pcName = Value();
            pcName.Text = PhoneBridge.PcName;
            pcState = Parts.Text("", "Label");
            pcState.VerticalAlignment = VerticalAlignment.Center;
            pcState.Margin = new Thickness(0, 0, 2, 0);
            AddRow(1, pcNode, "Through", pcName, pcState);

            outputName = Value();
            var change = Link("Change");
            change.Click += (s, e) => Parts.OpenSettings("ms-settings:sound", bridge);
            AddRow(2, outputNode, "Plays on", outputName, change);

            Child = grid;
            grid.SizeChanged += (s, e) => PlaceWire();
            BuildPicker();
        }

        static TextBlock Value()
        {
            return new TextBlock
            {
                FontSize = 13.5,
                Foreground = Parts.Resource("TextBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1, 8, 0),
            };
        }

        static Button Link(string text)
        {
            return new Button { Content = text, Style = Parts.Style("LinkButton"), VerticalAlignment = VerticalAlignment.Center };
        }

        void AddRow(int row, Node node, string label, TextBlock value, FrameworkElement right)
        {
            Grid.SetRow(node.Circle, row);
            grid.Children.Add(node.Circle);

            var text = new StackPanel { Margin = new Thickness(0, 11, 0, 11), VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(Parts.Text(label, "Label"));
            text.Children.Add(value);
            Grid.SetRow(text, row);
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);

            Grid.SetRow(right, row);
            Grid.SetColumn(right, 2);
            grid.Children.Add(right);
        }

        // The wire runs between the first and last node centres.
        void PlaceWire()
        {
            double h0 = grid.RowDefinitions[0].ActualHeight, h1 = grid.RowDefinitions[1].ActualHeight, h2 = grid.RowDefinitions[2].ActualHeight;
            top = h0 / 2;
            bottom = h0 + h1 + h2 / 2;
            Canvas.SetLeft(line, 13.25);
            Canvas.SetTop(line, top);
            line.Height = Math.Max(0, bottom - top);
            Canvas.SetLeft(pulse, 10.5);
            ApplyMotion();
        }

        public void Refresh(bool animate)
        {
            var state = bridge.State;
            bool linked = state == BridgeState.Connected || state == BridgeState.Playing;
            playing = state == BridgeState.Playing;

            string name = bridge.Selected != null ? bridge.Selected.Name : "None paired";
            if (phoneName.Text != name) phoneName.Text = name;
            phoneAction.Content = bridge.Phones.Count == 0 ? "Pair" : "Change";
            pcState.Text = linked ? "Linked" : state == BridgeState.Searching ? "Searching" : "Not linked";
            pcState.Foreground = new SolidColorBrush(linked ? Theme.Secondary : Theme.Tertiary);
            string output = bridge.OutputName.Length > 0 ? bridge.OutputName : "No output";
            if (outputName.Text != output) outputName.Text = output;

            phoneNode.Light(linked ? (playing ? Theme.Live : Theme.Text) : bridge.Selected != null ? Theme.Secondary : Theme.Tertiary, animate);
            pcNode.Light(linked ? (playing ? Theme.Live : Theme.Text) : Theme.Secondary, animate);
            outputNode.Light(bridge.OutputName.Length > 0 ? (playing ? Theme.Live : Theme.Text) : Theme.Tertiary, animate);
            ApplyMotion();
        }

        public void StartMotion() { moving = true; ApplyMotion(); }
        public void StopMotion() { moving = false; ApplyMotion(); }

        void ApplyMotion()
        {
            bool want = moving && playing && bottom > top;
            // Leave a running pulse alone: restarting it on every refresh made it jump back
            // to the top each second instead of travelling the whole way.
            if (want && pulsing && pulseTop == top && pulseBottom == bottom) return;
            if (!want && !pulsing) return;
            pulsing = want;
            pulseTop = top;
            pulseBottom = bottom;

            if (want)
            {
                var period = TimeSpan.FromSeconds(1.6);
                pulseMove.BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(top - 3.5, bottom - 3.5, period) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Theme.EaseInOut });
                var fade = new DoubleAnimationUsingKeyFrames { Duration = period, RepeatBehavior = RepeatBehavior.Forever };
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0.15)));
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0.8)));
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
                pulse.BeginAnimation(OpacityProperty, fade);
            }
            else
            {
                pulseMove.BeginAnimation(TranslateTransform.YProperty, null);
                pulse.BeginAnimation(OpacityProperty, null);
                pulse.Opacity = 0;
            }
        }

        // ------------------------------------------------------------------ phone picker

        void BuildPicker()
        {
            picker.PlacementTarget = phoneAction;
            picker.Placement = PlacementMode.Bottom;
            picker.HorizontalOffset = -150;
            picker.StaysOpen = false;
            picker.AllowsTransparency = true;
            picker.PopupAnimation = PopupAnimation.Fade;
            picker.Child = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x24, 0x25, 0x28)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(4),
                Margin = new Thickness(8, 4, 8, 12),
                MinWidth = 200,
                Child = pickerList,
                Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Opacity = 0.45 },
            };
        }

        void OnPhoneAction()
        {
            if (bridge.Phones.Count == 0)
            {
                Parts.OpenSettings("ms-settings:bluetooth", bridge);
                return;
            }
            pickerList.Children.Clear();
            foreach (var phone in bridge.Phones)
            {
                var p = phone;
                bool current = bridge.Selected != null && bridge.Selected.Id == p.Id;
                pickerList.Children.Add(MenuItem(current ? "" : null, p.Name, () =>
                {
                    bridge.Select(p);
                    Settings.PhoneId = p.Id;
                    Settings.Save();
                }));
            }
            pickerList.Children.Add(new Rectangle { Height = 1, Fill = Parts.Resource("HairlineBrush"), Margin = new Thickness(6, 4, 6, 4) });
            pickerList.Children.Add(MenuItem("", "Pair a new phone…", () => Parts.OpenSettings("ms-settings:bluetooth", bridge)));
            picker.IsOpen = true;
        }

        Button MenuItem(string glyph, string text, Action act)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var mark = Parts.Glyph(glyph ?? "", 11, Theme.Text);
            mark.Width = 16;
            mark.Margin = new Thickness(0, 1, 8, 0);
            row.Children.Add(mark);
            row.Children.Add(new TextBlock { Text = text });
            var button = new Button { Content = row, Style = Parts.Style("MenuRow"), HorizontalAlignment = HorizontalAlignment.Stretch };
            button.Click += (s, e) => { picker.IsOpen = false; act(); };
            return button;
        }
    }

    // A one-line live status for each setup step: a pulsing dot while waiting, a tick when
    // done, an amber dot when something needs fixing.
    sealed class StatusLine : Border
    {
        public enum Kind { Waiting, Done, Warning }

        readonly Ellipse dot = new Ellipse { Width = 8, Height = 8 };
        readonly TextBlock tick;
        readonly SolidColorBrush dotBrush = new SolidColorBrush(Theme.Tertiary);
        readonly TextBlock message;
        Kind? kind;

        public StatusLine()
        {
            Style = Parts.Style("Row");
            Margin = new Thickness(0, 14, 0, 0);
            dot.Fill = dotBrush;
            tick = Parts.Glyph("", 12, Theme.Live);
            tick.Opacity = 0;
            var indicator = new Grid { Width = 16, Margin = new Thickness(0, 2, 10, 0), VerticalAlignment = VerticalAlignment.Top };
            indicator.Children.Add(dot);
            indicator.Children.Add(tick);
            message = new TextBlock
            {
                Style = Parts.Style("Body"),
                Foreground = Parts.Resource("TextBrush"),
            };
            var row = new DockPanel();
            DockPanel.SetDock(indicator, Dock.Left);
            row.Children.Add(indicator);
            row.Children.Add(message);
            Child = row;
        }

        public void Set(Kind newKind, string text, bool animate)
        {
            if (message.Text != text) message.Text = text;
            if (kind == newKind) return;
            kind = newKind;

            int ms = animate ? 250 : 0;
            Show(dot, newKind != Kind.Done, ms);
            Show(tick, newKind == Kind.Done, ms);
            Color c = newKind == Kind.Warning ? Theme.Warning : Theme.Secondary;
            if (animate) Theme.Recolor(dotBrush, c, ms); else dotBrush.Color = c;

            if (newKind == Kind.Waiting)
            {
                var breathe = new DoubleAnimation(1, 0.25, TimeSpan.FromSeconds(0.8))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = Theme.EaseInOut,
                };
                dot.BeginAnimation(OpacityProperty, breathe);
            }
        }

        static void Show(UIElement element, bool visible, int ms)
        {
            double to = visible ? 1 : 0;
            if (ms > 0) Theme.Fade(element, to, ms);
            else { element.BeginAnimation(OpacityProperty, null); element.Opacity = to; }
        }
    }
}
