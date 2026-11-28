// HomeView.cs: the everyday screen: status, the sound's route, and options.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AirBridge
{
    sealed class HomeView : Grid
    {
        const string Layout = @"
<StackPanel xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
            xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <DockPanel Margin='2,4,2,2'>
    <ContentControl x:Name='Mark' DockPanel.Dock='Left' Margin='0,0,20,0' VerticalAlignment='Center' Focusable='False'/>
    <StackPanel VerticalAlignment='Center'>
      <TextBlock x:Name='Headline' FontFamily='{StaticResource Display}' FontSize='26' FontWeight='SemiBold'
                 Foreground='{StaticResource TextBrush}'/>
      <TextBlock x:Name='Detail' Style='{StaticResource Body}' Margin='0,2,0,0' MinHeight='38'/>
    </StackPanel>
  </DockPanel>

  <DockPanel Margin='1,20,0,8'>
    <Button x:Name='Refresh' DockPanel.Dock='Right' Style='{StaticResource IconButton}'
            ToolTip='Refresh connection' AutomationProperties.Name='Refresh connection' Margin='0,-8,-6,-8'/>
    <TextBlock Text='Devices' Style='{StaticResource Section}' Margin='0' VerticalAlignment='Center'/>
  </DockPanel>
  <ContentControl x:Name='RouteHost' Focusable='False'/>

  <TextBlock Text='Options' Style='{StaticResource Section}'/>
  <Border Style='{StaticResource Row}'>
    <ToggleButton x:Name='AutoConnect' Style='{StaticResource Switch}' Content='Connect automatically'/>
  </Border>
  <Border Style='{StaticResource Row}'>
    <ToggleButton x:Name='StartWithWindows' Style='{StaticResource Switch}' Content='Start with Windows'/>
  </Border>

  <DockPanel Margin='0,20,0,0' LastChildFill='False'>
    <Button x:Name='Connect' DockPanel.Dock='Right' Style='{StaticResource PrimaryButton}' MinWidth='120' Content='Connect'/>
    <Button x:Name='Guide' DockPanel.Dock='Left' Style='{StaticResource LinkButton}' Content='Setup guide' VerticalAlignment='Center'/>
    <Button x:Name='Quit' DockPanel.Dock='Left' Style='{StaticResource LinkButton}' Content='Quit' Margin='16,0,0,0' VerticalAlignment='Center'/>
  </DockPanel>
</StackPanel>";

        readonly PhoneBridge bridge;
        readonly LogoMark mark = new LogoMark(76, true);
        readonly RouteView route;
        readonly TextBlock headline, detail;
        readonly ToggleButton autoConnect, startWithWindows;
        readonly Button connect;
        BridgeState? shownState;
        bool updating;

        public event EventHandler GuideRequested;
        public event EventHandler QuitRequested;

        public HomeView(PhoneBridge bridge)
        {
            this.bridge = bridge;
            var layout = (FrameworkElement)XamlReader.Parse(Layout);
            Children.Add(layout);

            ((ContentControl)layout.FindName("Mark")).Content = mark;
            route = new RouteView(bridge);
            ((ContentControl)layout.FindName("RouteHost")).Content = route;
            headline = (TextBlock)layout.FindName("Headline");
            detail = (TextBlock)layout.FindName("Detail");
            autoConnect = (ToggleButton)layout.FindName("AutoConnect");
            startWithWindows = (ToggleButton)layout.FindName("StartWithWindows");
            connect = (Button)layout.FindName("Connect");

            // Refresh: the arrow spins once while the link is rebuilt.
            var spin = new RotateTransform();
            var refresh = (Button)layout.FindName("Refresh");
            refresh.Content = new TextBlock
            {
                Text = "",
                FontFamily = Parts.Glyphs,
                FontSize = 13,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = spin,
            };
            refresh.Click += (s, e) =>
            {
                spin.BeginAnimation(RotateTransform.AngleProperty,
                    new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(650)) { EasingFunction = Theme.EaseOut });
                bridge.Refresh();
            };

            ((Button)layout.FindName("Guide")).Click += (s, e) => Raise(GuideRequested);
            ((Button)layout.FindName("Quit")).Click += (s, e) => Raise(QuitRequested);
            connect.Click += (s, e) => bridge.SetEnabled(!bridge.Enabled);

            autoConnect.IsChecked = Settings.AutoConnect;
            autoConnect.Checked += (s, e) => SaveAutoConnect();
            autoConnect.Unchecked += (s, e) => SaveAutoConnect();
            RefreshStartup();
            startWithWindows.Checked += (s, e) => { if (!updating) Startup.Set(true); };
            startWithWindows.Unchecked += (s, e) => { if (!updating) Startup.Set(false); };

            bridge.Changed += (s, e) => Refresh();
            Refresh();
        }

        public void StartMotion() { mark.StartMotion(); route.StartMotion(); }
        public void StopMotion() { mark.StopMotion(); route.StopMotion(); }

        public void RefreshStartup()
        {
            updating = true;
            startWithWindows.IsChecked = Startup.IsEnabled();
            updating = false;
        }

        void SaveAutoConnect()
        {
            Settings.AutoConnect = autoConnect.IsChecked == true;
            Settings.Save();
        }

        void Refresh()
        {
            updating = true;
            try
            {
                bool animate = shownState.HasValue && IsLoaded;
                if (shownState != bridge.State)
                {
                    mark.SetState(bridge.State, animate);
                    shownState = bridge.State;
                }
                route.Refresh(animate);
                Parts.SetText(headline, bridge.Headline);
                Parts.SetText(detail, bridge.Detail);

                bool on = bridge.Enabled && bridge.Selected != null;
                string label = on ? "Disconnect" : "Connect";
                if (!Equals(connect.Content, label))
                {
                    connect.Content = label;
                    connect.Style = Parts.Style(on ? "SecondaryButton" : "PrimaryButton");
                }
                connect.IsEnabled = bridge.Selected != null;
            }
            finally
            {
                updating = false;
            }
        }

        void Raise(EventHandler handler)
        {
            if (handler != null) handler(this, EventArgs.Empty);
        }
    }
}
