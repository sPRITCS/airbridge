// SetupView.cs: the first-run guide, shown inside the main window. Each step checks itself
// live, so people can see when it's done without knowing anything about Bluetooth audio.
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace AirBridge
{
    sealed class SetupView : Grid
    {
        const int Pages = 4;
        static string Pc { get { return PhoneBridge.PcName; } }

        readonly PhoneBridge bridge;
        readonly TextBlock stepLabel;
        readonly ScaleTransform[] progress = new ScaleTransform[3];
        readonly Grid pageHost = new Grid();
        readonly Button back, next, skip;
        FrameworkElement page;
        StatusLine status;
        LogoMark welcomeMark;
        ToggleButton startup;
        int index = -1;
        bool moving;

        public event EventHandler Finished;

        public SetupView(PhoneBridge bridge)
        {
            this.bridge = bridge;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var header = new StackPanel { Margin = new Thickness(0, 4, 0, 22) };
            stepLabel = Parts.Text("", "Label");
            stepLabel.Margin = new Thickness(0, 0, 0, 8);
            header.Children.Add(stepLabel);
            var bars = new UniformGrid { Columns = 3, Height = 2 };
            for (int i = 0; i < 3; i++)
            {
                var cell = new Grid { Margin = new Thickness(i == 0 ? 0 : 2, 0, i == 2 ? 0 : 2, 0) };
                cell.Children.Add(new Rectangle { Fill = new SolidColorBrush(Color.FromArgb(0x24, 255, 255, 255)) });
                progress[i] = new ScaleTransform(0, 1);
                cell.Children.Add(new Rectangle { Fill = Parts.Resource("TextBrush"), RenderTransform = progress[i] });
                bars.Children.Add(cell);
            }
            header.Children.Add(bars);
            SetRow(header, 0);
            Children.Add(header);

            SetRow(pageHost, 1);
            Children.Add(pageHost);

            var nav = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 12, 0, 0) };
            back = new Button { Content = "Back", Style = Parts.Style("LinkButton"), VerticalAlignment = VerticalAlignment.Center };
            back.Click += (s, e) => ShowPage(index - 1, true);
            skip = new Button { Content = "Skip setup", Style = Parts.Style("LinkButton"), VerticalAlignment = VerticalAlignment.Center };
            skip.Click += (s, e) => Finish(false);
            next = new Button { Content = "Next", Style = Parts.Style("PrimaryButton"), MinWidth = 120 };
            next.Click += (s, e) =>
            {
                if (index == Pages - 1) Finish(startup != null && startup.IsChecked == true);
                else ShowPage(index + 1, true);
            };
            DockPanel.SetDock(back, Dock.Left);
            DockPanel.SetDock(skip, Dock.Left);
            DockPanel.SetDock(next, Dock.Right);
            nav.Children.Add(back);
            nav.Children.Add(skip);
            nav.Children.Add(next);
            SetRow(nav, 2);
            Children.Add(nav);

            bridge.Changed += (s, e) => UpdateStatus(true);
        }

        public void StartMotion()
        {
            moving = true;
            if (welcomeMark != null) welcomeMark.StartMotion();
        }

        public void StopMotion()
        {
            moving = false;
            if (welcomeMark != null) welcomeMark.StopMotion();
        }

        public void ShowPage(int i, bool animate)
        {
            i = Math.Max(0, Math.Min(Pages - 1, i));
            bool forward = i >= index;
            index = i;
            if (index == Pages - 1 && !bridge.Enabled) bridge.SetEnabled(true);

            stepLabel.Text = index == 0 ? "Welcome" : "Step " + index + " of 3";
            for (int b = 0; b < 3; b++)
            {
                double fill = index > b ? 1 : 0;
                if (animate) progress[b].BeginAnimation(ScaleTransform.ScaleXProperty, Theme.To(fill, 320));
                else { progress[b].BeginAnimation(ScaleTransform.ScaleXProperty, null); progress[b].ScaleX = fill; }
            }
            back.Visibility = index > 0 ? Visibility.Visible : Visibility.Collapsed;
            skip.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
            next.Content = index == Pages - 1 ? "Done" : index == 0 ? "Get started" : "Continue";

            if (welcomeMark != null) welcomeMark.StopMotion();
            welcomeMark = null;
            status = null;
            startup = null;
            var incoming = BuildPage(index);
            UpdateStatus(false);

            var outgoing = page;
            page = incoming;
            pageHost.Children.Add(incoming);
            if (moving && welcomeMark != null) welcomeMark.StartMotion();

            if (!animate || outgoing == null)
            {
                if (outgoing != null) pageHost.Children.Remove(outgoing);
                return;
            }
            double dir = forward ? 1 : -1;
            var fadeOut = Theme.To(0, 120);
            fadeOut.Completed += (s, e) => pageHost.Children.Remove(outgoing);
            outgoing.BeginAnimation(OpacityProperty, fadeOut);

            var shift = new TranslateTransform(16 * dir, 0);
            incoming.RenderTransform = shift;
            incoming.Opacity = 0;
            var slide = Theme.FromTo(16 * dir, 0, 280);
            slide.BeginTime = TimeSpan.FromMilliseconds(80);
            shift.BeginAnimation(TranslateTransform.XProperty, slide);
            var fadeIn = Theme.To(1, 240);
            fadeIn.BeginTime = TimeSpan.FromMilliseconds(80);
            incoming.BeginAnimation(OpacityProperty, fadeIn);
        }

        FrameworkElement BuildPage(int i)
        {
            var stack = new StackPanel();
            switch (i)
            {
                case 0:
                    welcomeMark = new LogoMark(64, true) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 22) };
                    welcomeMark.SetState(BridgeState.Playing, false);
                    stack.Children.Add(welcomeMark);
                    stack.Children.Add(Title("Set up AirBridge"));
                    stack.Children.Add(Paragraph("Headphones can only connect to one device at a time. AirBridge connects yours to " +
                        "this PC and lets your phone play through it, so you hear both."));
                    stack.Children.Add(Small("You'll need", new Thickness(0, 6, 0, 6)));
                    stack.Children.Add(Line("Bluetooth on this PC"));
                    stack.Children.Add(Line("Your phone, iPhone or Android"));
                    stack.Children.Add(Line("Your Bluetooth headphones"));
                    stack.Children.Add(Small("Phone audio runs a little behind, because it crosses Bluetooth twice. Music and calls " +
                        "are fine; videos on the phone will be slightly out of sync.", new Thickness(0, 18, 0, 0)));
                    break;

                case 1:
                    stack.Children.Add(Title("Connect your headphones"));
                    stack.Children.Add(Step(1, "Open Bluetooth settings and choose Add device › Bluetooth."));
                    stack.Children.Add(Step(2, "Put your headphones in pairing mode. For AirPods, open the lid and hold the button on the back until the light flashes white."));
                    stack.Children.Add(Step(3, "Select them. If Windows lists them twice, use “Headphones”, not “Hands-Free”."));
                    stack.Children.Add(Buttons(new[] { "Bluetooth settings", "ms-settings:bluetooth", "Sound settings", "ms-settings:sound" }));
                    stack.Children.Add(status = new StatusLine());
                    break;

                case 2:
                    stack.Children.Add(Title("Pair your phone"));
                    stack.Children.Add(Step(1, "On the phone, open Bluetooth settings and leave that screen open."));
                    stack.Children.Add(Step(2, "On this PC, choose Add device › Bluetooth and select your phone."));
                    stack.Children.Add(Step(3, "Confirm the code on both. You don't need to share contacts."));
                    stack.Children.Add(Small("iPhone with AirPods: in Settings › Bluetooth, tap (i) next to the AirPods and set Connect to This iPhone " +
                        "to When Last Connected to This iPhone. Otherwise the iPhone takes them back.", new Thickness(0, 4, 0, 2)));
                    stack.Children.Add(Buttons(new[] { "Bluetooth settings", "ms-settings:bluetooth" }));
                    stack.Children.Add(status = new StatusLine());
                    break;

                default:
                    stack.Children.Add(Title("Play something on your phone"));
                    stack.Children.Add(Paragraph("If it still plays on the phone, choose " + Pc + " as the phone's audio output:"));
                    stack.Children.Add(Step(0, "iPhone: Control Center, then the AirPlay icon on the music controls."));
                    stack.Children.Add(Step(0, "Android: the output button in the media controls."));
                    stack.Children.Add(Small("Keep the phone's volume high and set the loudness on the PC.", new Thickness(0, 2, 0, 0)));
                    stack.Children.Add(status = new StatusLine());
                    startup = new ToggleButton { Content = "Start with Windows", Style = Parts.Style("Switch"), IsChecked = true };
                    stack.Children.Add(new Border { Style = Parts.Style("Row"), Margin = new Thickness(0, 3, 0, 0), Child = startup });
                    break;
            }
            return stack;
        }

        void UpdateStatus(bool animate)
        {
            if (status == null) return;
            animate = animate && status.IsLoaded;
            switch (index)
            {
                case 1:
                    string output = bridge.OutputName;
                    if (output.Length == 0)
                        status.Set(StatusLine.Kind.Waiting, "No sound output yet.", animate);
                    else if (output.IndexOf("Hands-Free", StringComparison.OrdinalIgnoreCase) >= 0)
                        status.Set(StatusLine.Kind.Warning, "Sound is going to " + output + ", the low-quality calls mode. Choose “Headphones” in Sound settings.", animate);
                    else
                        status.Set(StatusLine.Kind.Done, "Sound plays on " + output + ".", animate);
                    break;
                case 2:
                    if (bridge.Phones.Count > 0)
                        status.Set(StatusLine.Kind.Done, "Paired: " + string.Join(", ", bridge.Phones.Select(p => p.Name).ToArray()) + ".", animate);
                    else
                        status.Set(StatusLine.Kind.Waiting, "No phone paired yet.", animate);
                    break;
                case 3:
                    if (bridge.State == BridgeState.Playing)
                        status.Set(StatusLine.Kind.Done, "Working. You're hearing your phone through this PC.", animate);
                    else if (bridge.State == BridgeState.Searching)
                        status.Set(StatusLine.Kind.Warning, bridge.Detail, animate);
                    else
                        status.Set(StatusLine.Kind.Waiting, "Connected. Waiting for audio…", animate);
                    break;
            }
        }

        void Finish(bool startWithWindows)
        {
            if (startWithWindows) Startup.Set(true);
            Settings.SetupDone = true;
            Settings.Save();
            var handler = Finished;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        // ------------------------------------------------------------------ page pieces

        static TextBlock Title(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontFamily = (FontFamily)Application.Current.Resources["Display"],
                FontSize = 22,
                FontWeight = FontWeights.SemiBold,
                Foreground = Parts.Resource("TextBrush"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12),
            };
        }

        static TextBlock Paragraph(string text)
        {
            var block = Parts.Text(text, "Body");
            block.Margin = new Thickness(0, 0, 0, 12);
            return block;
        }

        static TextBlock Small(string text, Thickness margin)
        {
            var block = Parts.Text(text, "Label");
            block.TextWrapping = TextWrapping.Wrap;
            block.LineHeight = 17;
            block.Margin = margin;
            return block;
        }

        static TextBlock Line(string text)
        {
            var block = Parts.Text(text, "Body");
            block.Foreground = Parts.Resource("TextBrush");
            block.Margin = new Thickness(0, 0, 0, 3);
            return block;
        }

        // A numbered step, or (number 0) an either/or option marked with a dash.
        static FrameworkElement Step(int number, string text)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 9) };
            var mark = Parts.Text(number > 0 ? number + "." : "–", "Body");
            mark.Foreground = Parts.Resource("TertiaryBrush");
            mark.Width = 20;
            DockPanel.SetDock(mark, Dock.Left);
            row.Children.Add(mark);
            var body = Parts.Text(text, "Body");
            body.Foreground = Parts.Resource("TextBrush");
            row.Children.Add(body);
            return row;
        }

        FrameworkElement Buttons(string[] items)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            for (int a = 0; a + 1 < items.Length; a += 2)
            {
                string uri = items[a + 1];
                var button = new Button { Content = items[a], Style = Parts.Style("SecondaryButton"), Margin = new Thickness(0, 0, 8, 0) };
                button.Click += (s, e) => Parts.OpenSettings(uri, bridge);
                row.Children.Add(button);
            }
            return row;
        }
    }
}
