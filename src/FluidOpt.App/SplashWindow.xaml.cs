using System.Windows;
using System.Windows.Media.Animation;

namespace FluidOpt.App;

public partial class SplashWindow : Window
{
    public SplashWindow()
    {
        InitializeComponent();
        Loaded += SplashWindow_Loaded;
    }

    private void SplashWindow_Loaded(object sender, RoutedEventArgs e)
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        var sb = new Storyboard();

        AddDoubleAnim(sb, SplashCard, OpacityProperty, 0, 1, 0, 380, ease);
        AddDoubleAnim(sb, CardScale, System.Windows.Media.ScaleTransform.ScaleXProperty, 0.90, 1.0, 0, 420, ease);
        AddDoubleAnim(sb, CardScale, System.Windows.Media.ScaleTransform.ScaleYProperty, 0.90, 1.0, 0, 420, ease);
        AddDoubleAnim(sb, CardTranslate, System.Windows.Media.TranslateTransform.YProperty, 18, 0, 0, 420, ease);

        AddDoubleAnim(sb, LogoImage, OpacityProperty, 0, 1, 90, 360, ease);
        AddDoubleAnim(sb, LogoScale, System.Windows.Media.ScaleTransform.ScaleXProperty, 0.72, 1.0, 90, 450, new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 });
        AddDoubleAnim(sb, LogoScale, System.Windows.Media.ScaleTransform.ScaleYProperty, 0.72, 1.0, 90, 450, new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 });

        AddDoubleAnim(sb, LogoHalo, OpacityProperty, 0, 0.95, 160, 520, ease);
        AddDoubleAnim(sb, HaloScale, System.Windows.Media.ScaleTransform.ScaleXProperty, 0.7, 1.35, 160, 700, ease);
        AddDoubleAnim(sb, HaloScale, System.Windows.Media.ScaleTransform.ScaleYProperty, 0.7, 1.35, 160, 700, ease);

        AddDoubleAnim(sb, TitleBlock, OpacityProperty, 0, 1, 180, 360, ease);
        AddDoubleAnim(sb, TitleTranslate, System.Windows.Media.TranslateTransform.YProperty, 12, 0, 180, 380, ease);

        AddDoubleAnim(sb, TaglineBlock, OpacityProperty, 0, 1, 280, 380, ease);
        AddDoubleAnim(sb, TaglineTranslate, System.Windows.Media.TranslateTransform.YProperty, 10, 0, 280, 380, ease);

        AddDoubleAnim(sb, ProgressFill, WidthProperty, 0, 310, 220, 980, new QuadraticEase { EasingMode = EasingMode.EaseInOut });

        sb.Begin(this);
    }

    public void SetStatus(string text)
    {
        Dispatcher.Invoke(() => SplashStatusText.Text = text);
    }

    public Task FadeOutAndCloseAsync()
    {
        var tcs = new TaskCompletionSource();
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var anim = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease };
        anim.Completed += (_, _) =>
        {
            Close();
            tcs.TrySetResult();
        };
        SplashCard.BeginAnimation(OpacityProperty, anim);
        return tcs.Task;
    }

    private static void AddDoubleAnim(
        Storyboard sb,
        DependencyObject target,
        DependencyProperty prop,
        double from,
        double to,
        int beginMs,
        int durationMs,
        IEasingFunction easing)
    {
        var anim = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(durationMs))
        {
            BeginTime = TimeSpan.FromMilliseconds(beginMs),
            EasingFunction = easing
        };
        Storyboard.SetTarget(anim, target);
        Storyboard.SetTargetProperty(anim, new PropertyPath(prop));
        sb.Children.Add(anim);
    }
}
