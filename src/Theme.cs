// Theme.cs: colours, fonts, control styles, and animation helpers.
//
// A quiet, native look: neutral greys, hairline borders, small radii, a solid white primary
// button, and one green used only for "live". The styles are XAML parsed at startup (the
// compiler that ships with Windows can't compile .xaml files); attribute values use single
// quotes so the XAML can sit in a C# verbatim string.
using System;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AirBridge
{
    static class Theme
    {
        public static readonly Color Text = Color.FromRgb(0xF2, 0xF2, 0xF2);
        public static readonly Color Secondary = Color.FromRgb(0x9E, 0x9E, 0xA2);
        public static readonly Color Tertiary = Color.FromRgb(0x86, 0x86, 0x8C);
        public static readonly Color Live = LogoMark.Live;
        public static readonly Color Warning = LogoMark.Seeking;

        public static Color StateColor(BridgeState state)
        {
            switch (state)
            {
                case BridgeState.Playing: return Live;
                case BridgeState.Searching: return Warning;
                case BridgeState.Connected: return Text;
                default: return Tertiary;
            }
        }

        public static Color WithAlpha(Color c, byte alpha)
        {
            return Color.FromArgb(alpha, c.R, c.G, c.B);
        }

        public static void Install(Application app)
        {
            app.Resources = (ResourceDictionary)XamlReader.Parse(Styles);
        }

        // ------------------------------------------------------------------ animation helpers

        public static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        public static readonly IEasingFunction EaseInOut = new SineEase { EasingMode = EasingMode.EaseInOut };

        public static DoubleAnimation To(double value, int ms)
        {
            return new DoubleAnimation(value, TimeSpan.FromMilliseconds(ms)) { EasingFunction = EaseOut };
        }

        public static DoubleAnimation FromTo(double from, double to, int ms)
        {
            return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = EaseOut };
        }

        public static void Fade(UIElement element, double to, int ms)
        {
            element.BeginAnimation(UIElement.OpacityProperty, To(to, ms));
        }

        public static void Recolor(SolidColorBrush brush, Color to, int ms)
        {
            brush.BeginAnimation(SolidColorBrush.ColorProperty,
                new ColorAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = EaseOut });
        }

        // ------------------------------------------------------------------ styles

        const string Styles = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>

  <FontFamily x:Key='Ui'>Segoe UI Variable Text, Segoe UI</FontFamily>
  <FontFamily x:Key='Display'>Segoe UI Variable Display, Segoe UI</FontFamily>
  <FontFamily x:Key='Glyphs'>Segoe Fluent Icons, Segoe MDL2 Assets</FontFamily>

  <SolidColorBrush x:Key='TextBrush' Color='#FFF2F2F2'/>
  <SolidColorBrush x:Key='SecondaryBrush' Color='#FF9E9EA2'/>
  <SolidColorBrush x:Key='TertiaryBrush' Color='#FF86868C'/>
  <SolidColorBrush x:Key='RowBrush' Color='#0CFFFFFF'/>
  <SolidColorBrush x:Key='RowBorderBrush' Color='#12FFFFFF'/>
  <SolidColorBrush x:Key='HairlineBrush' Color='#1AFFFFFF'/>

  <Style x:Key='Row' TargetType='Border'>
    <Setter Property='Background' Value='{StaticResource RowBrush}'/>
    <Setter Property='BorderBrush' Value='{StaticResource RowBorderBrush}'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='CornerRadius' Value='6'/>
    <Setter Property='Padding' Value='14,11'/>
    <Setter Property='Margin' Value='0,0,0,3'/>
  </Style>

  <Style x:Key='Section' TargetType='TextBlock'>
    <Setter Property='FontFamily' Value='{StaticResource Ui}'/>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
    <Setter Property='Foreground' Value='{StaticResource TextBrush}'/>
    <Setter Property='Margin' Value='1,20,0,8'/>
  </Style>

  <Style x:Key='Body' TargetType='TextBlock'>
    <Setter Property='FontFamily' Value='{StaticResource Ui}'/>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='Foreground' Value='{StaticResource SecondaryBrush}'/>
    <Setter Property='TextWrapping' Value='Wrap'/>
    <Setter Property='LineHeight' Value='19'/>
  </Style>

  <Style x:Key='Label' TargetType='TextBlock'>
    <Setter Property='FontFamily' Value='{StaticResource Ui}'/>
    <Setter Property='FontSize' Value='11.5'/>
    <Setter Property='Foreground' Value='{StaticResource TertiaryBrush}'/>
  </Style>

  <Style x:Key='PrimaryButton' TargetType='Button'>
    <Setter Property='Background' Value='#FFF2F2F2'/>
    <Setter Property='Foreground' Value='#FF111214'/>
    <Setter Property='FontFamily' Value='{StaticResource Ui}'/>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
    <Setter Property='Height' Value='34'/>
    <Setter Property='Padding' Value='18,0'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Grid x:Name='Root'>
            <Border CornerRadius='6' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'/>
            <Border x:Name='Shade' CornerRadius='6' Background='Black' Opacity='0'/>
            <Border x:Name='Press' CornerRadius='6' Background='Black' Opacity='0'/>
            <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Trigger.EnterActions><BeginStoryboard><Storyboard>
                <DoubleAnimation Storyboard.TargetName='Shade' Storyboard.TargetProperty='Opacity' To='0.07' Duration='0:0:0.1'/>
              </Storyboard></BeginStoryboard></Trigger.EnterActions>
              <Trigger.ExitActions><BeginStoryboard><Storyboard>
                <DoubleAnimation Storyboard.TargetName='Shade' Storyboard.TargetProperty='Opacity' To='0' Duration='0:0:0.15'/>
              </Storyboard></BeginStoryboard></Trigger.ExitActions>
            </Trigger>
            <Trigger Property='IsPressed' Value='True'>
              <Setter TargetName='Press' Property='Opacity' Value='0.1'/>
            </Trigger>
            <Trigger Property='IsEnabled' Value='False'>
              <Setter TargetName='Root' Property='Opacity' Value='0.35'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key='SecondaryButton' TargetType='Button' BasedOn='{StaticResource PrimaryButton}'>
    <Setter Property='Background' Value='#08FFFFFF'/>
    <Setter Property='Foreground' Value='{StaticResource TextBrush}'/>
    <Setter Property='BorderBrush' Value='#2EFFFFFF'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='FontWeight' Value='Normal'/>
    <Setter Property='Padding' Value='14,0'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Grid x:Name='Root'>
            <Border CornerRadius='6' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'/>
            <Border x:Name='Shade' CornerRadius='6' Background='White' Opacity='0'/>
            <Border x:Name='Press' CornerRadius='6' Background='Black' Opacity='0'/>
            <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Trigger.EnterActions><BeginStoryboard><Storyboard>
                <DoubleAnimation Storyboard.TargetName='Shade' Storyboard.TargetProperty='Opacity' To='0.06' Duration='0:0:0.1'/>
              </Storyboard></BeginStoryboard></Trigger.EnterActions>
              <Trigger.ExitActions><BeginStoryboard><Storyboard>
                <DoubleAnimation Storyboard.TargetName='Shade' Storyboard.TargetProperty='Opacity' To='0' Duration='0:0:0.15'/>
              </Storyboard></BeginStoryboard></Trigger.ExitActions>
            </Trigger>
            <Trigger Property='IsPressed' Value='True'>
              <Setter TargetName='Press' Property='Opacity' Value='0.18'/>
            </Trigger>
            <Trigger Property='IsEnabled' Value='False'>
              <Setter TargetName='Root' Property='Opacity' Value='0.35'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key='LinkButton' TargetType='Button'>
    <Setter Property='Foreground' Value='{StaticResource SecondaryBrush}'/>
    <Setter Property='FontFamily' Value='{StaticResource Ui}'/>
    <Setter Property='FontSize' Value='12.5'/>
    <Setter Property='Padding' Value='2,4'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Border Background='Transparent' Padding='{TemplateBinding Padding}'>
            <ContentPresenter x:Name='Content' HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter Property='Foreground' Value='{StaticResource TextBrush}'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key='IconButton' TargetType='Button'>
    <Setter Property='Foreground' Value='{StaticResource SecondaryBrush}'/>
    <Setter Property='Width' Value='30'/>
    <Setter Property='Height' Value='30'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Grid Background='Transparent'>
            <Border x:Name='Hover' CornerRadius='6' Background='White' Opacity='0'/>
            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='Hover' Property='Opacity' Value='0.07'/>
              <Setter Property='Foreground' Value='{StaticResource TextBrush}'/>
            </Trigger>
            <Trigger Property='IsPressed' Value='True'>
              <Setter TargetName='Hover' Property='Opacity' Value='0.12'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType='ToolTip'>
    <Setter Property='Background' Value='#FF2A2B2E'/>
    <Setter Property='Foreground' Value='{StaticResource TextBrush}'/>
    <Setter Property='BorderBrush' Value='#30FFFFFF'/>
    <Setter Property='FontFamily' Value='{StaticResource Ui}'/>
    <Setter Property='FontSize' Value='12'/>
    <Setter Property='Padding' Value='8,4'/>
    <Setter Property='HasDropShadow' Value='False'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ToolTip'>
          <Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}'
                  BorderThickness='1' CornerRadius='4' Padding='{TemplateBinding Padding}'>
            <ContentPresenter/>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key='MenuRow' TargetType='Button'>
    <Setter Property='Foreground' Value='{StaticResource TextBrush}'/>
    <Setter Property='FontFamily' Value='{StaticResource Ui}'/>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='HorizontalContentAlignment' Value='Left'/>
    <Setter Property='Padding' Value='10,7'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Border x:Name='Face' CornerRadius='4' Background='Transparent' Padding='{TemplateBinding Padding}'>
            <ContentPresenter HorizontalAlignment='Left' VerticalAlignment='Center'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='Face' Property='Background' Value='#14FFFFFF'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key='ChromeButton' TargetType='Button'>
    <Setter Property='Foreground' Value='{StaticResource SecondaryBrush}'/>
    <Setter Property='FontFamily' Value='{StaticResource Glyphs}'/>
    <Setter Property='FontSize' Value='10'/>
    <Setter Property='Width' Value='44'/>
    <Setter Property='Height' Value='32'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Grid Background='Transparent'>
            <Border x:Name='Hover' Background='White' Opacity='0'/>
            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='Hover' Property='Opacity' Value='0.07'/>
              <Setter Property='Foreground' Value='{StaticResource TextBrush}'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key='CloseButton' TargetType='Button' BasedOn='{StaticResource ChromeButton}'>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Grid Background='Transparent'>
            <Border x:Name='Hover' Background='#FFC42B1C' Opacity='0'/>
            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='Hover' Property='Opacity' Value='1'/>
              <Setter Property='Foreground' Value='White'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Uses visual states: the starting position is applied instantly (no slide when the
       window opens), and only real clicks animate. Light and dark knobs cross-fade in step
       with the track, so the knob never vanishes mid-slide. -->
  <Style x:Key='Switch' TargetType='ToggleButton'>
    <Setter Property='Foreground' Value='{StaticResource TextBrush}'/>
    <Setter Property='FontFamily' Value='{StaticResource Ui}'/>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ToggleButton'>
          <Grid Background='Transparent'>
            <VisualStateManager.VisualStateGroups>
              <VisualStateGroup x:Name='CheckStates'>
                <VisualStateGroup.Transitions>
                  <VisualTransition GeneratedDuration='0:0:0.18'>
                    <VisualTransition.GeneratedEasingFunction><CubicEase EasingMode='EaseOut'/></VisualTransition.GeneratedEasingFunction>
                  </VisualTransition>
                </VisualStateGroup.Transitions>
                <VisualState x:Name='Checked'>
                  <Storyboard>
                    <DoubleAnimation Storyboard.TargetName='Knob' Storyboard.TargetProperty='(UIElement.RenderTransform).(TranslateTransform.X)' To='20' Duration='0'/>
                    <DoubleAnimation Storyboard.TargetName='On' Storyboard.TargetProperty='Opacity' To='1' Duration='0'/>
                    <DoubleAnimation Storyboard.TargetName='KnobDark' Storyboard.TargetProperty='Opacity' To='1' Duration='0'/>
                  </Storyboard>
                </VisualState>
                <VisualState x:Name='Unchecked'>
                  <Storyboard>
                    <DoubleAnimation Storyboard.TargetName='Knob' Storyboard.TargetProperty='(UIElement.RenderTransform).(TranslateTransform.X)' To='0' Duration='0'/>
                    <DoubleAnimation Storyboard.TargetName='On' Storyboard.TargetProperty='Opacity' To='0' Duration='0'/>
                    <DoubleAnimation Storyboard.TargetName='KnobDark' Storyboard.TargetProperty='Opacity' To='0' Duration='0'/>
                  </Storyboard>
                </VisualState>
                <VisualState x:Name='Indeterminate'/>
              </VisualStateGroup>
            </VisualStateManager.VisualStateGroups>
            <Grid.ColumnDefinitions>
              <ColumnDefinition/>
              <ColumnDefinition Width='Auto'/>
            </Grid.ColumnDefinitions>
            <ContentPresenter VerticalAlignment='Center'/>
            <Grid Grid.Column='1' Width='40' Height='20' Margin='12,0,0,0'>
              <Border CornerRadius='10' BorderBrush='#FF8A8A8E' BorderThickness='1'/>
              <Border x:Name='On' CornerRadius='10' Background='#FFF2F2F2' Opacity='0'/>
              <Grid x:Name='Knob' Width='12' Height='12' HorizontalAlignment='Left' Margin='4,0,0,0'>
                <Grid.RenderTransform><TranslateTransform/></Grid.RenderTransform>
                <Ellipse Fill='#FFC8C8CC'/>
                <Ellipse x:Name='KnobDark' Fill='#FF111214' Opacity='0'/>
              </Grid>
            </Grid>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>";
    }
}
