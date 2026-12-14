using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace FluidOpt.App;

public partial class GlassDialog : Window
{
    private MessageBoxResult _result = MessageBoxResult.None;
    private readonly MessageBoxButton _buttons;

    private GlassDialog(
        string message,
        string title,
        MessageBoxButton buttons,
        MessageBoxImage icon)
    {
        InitializeComponent();
        _buttons = buttons;

        Title = title;
        TitleText.Text = string.IsNullOrWhiteSpace(title) ? "Flash Optimizer" : title;
        MessageText.Text = message;

        ConfigureIcon(icon);
        ConfigureButtons(buttons);

        Loaded += (_, _) =>
        {
            var anim = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            BeginAnimation(OpacityProperty, anim);
        };
    }

    private void ConfigureIcon(MessageBoxImage icon)
    {
        var (glyph, fgHex, bgHex, borderHex) = icon switch
        {
            MessageBoxImage.Warning => ("!", "#FFFBBF24", "#28F59E0B", "#77F59E0B"),
            MessageBoxImage.Error => ("×", "#FFF87171", "#28EF4444", "#77EF4444"),
            MessageBoxImage.Question => ("?", "#FF818CF8", "#286366F1", "#77818CF8"),
            _ => ("i", "#FF22D3EE", "#2822D3EE", "#7722D3EE")
        };

        IconGlyph.Text = glyph;
        IconGlyph.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(fgHex));
        IconBadge.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(bgHex));
        IconBadge.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(borderHex));
    }

    private void ConfigureButtons(MessageBoxButton buttons)
    {
        switch (buttons)
        {
            case MessageBoxButton.YesNo:
                SecondaryBtn.Content = "No";
                SecondaryBtn.Visibility = Visibility.Visible;
                PrimaryBtn.Content = "Yes";
                break;
            case MessageBoxButton.OKCancel:
                SecondaryBtn.Content = "Cancel";
                SecondaryBtn.Visibility = Visibility.Visible;
                PrimaryBtn.Content = "OK";
                break;
            default:
                SecondaryBtn.Visibility = Visibility.Collapsed;
                PrimaryBtn.Content = "OK";
                break;
        }
    }

    private void PrimaryBtn_Click(object sender, RoutedEventArgs e)
    {
        _result = _buttons == MessageBoxButton.YesNo ? MessageBoxResult.Yes : MessageBoxResult.OK;
        Close();
    }

    private void SecondaryBtn_Click(object sender, RoutedEventArgs e)
    {
        _result = _buttons == MessageBoxButton.YesNo ? MessageBoxResult.No : MessageBoxResult.Cancel;
        Close();
    }

    private void CloseXBtn_Click(object sender, RoutedEventArgs e)
    {
        _result = _buttons switch
        {
            MessageBoxButton.YesNo => MessageBoxResult.No,
            MessageBoxButton.OKCancel => MessageBoxResult.Cancel,
            _ => MessageBoxResult.OK
        };
        Close();
    }

    private void RootBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            PrimaryBtn_Click(this, new RoutedEventArgs());
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseXBtn_Click(this, new RoutedEventArgs());
        }
    }

    public static MessageBoxResult Show(
        Window? owner,
        string message,
        string title = "Flash Optimizer",
        MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage icon = MessageBoxImage.Information)
    {
        var resolvedOwner = ResolveOwner(owner);
        var dlg = new GlassDialog(message, title, buttons, icon);
        if (resolvedOwner != null)
        {
            dlg.Owner = resolvedOwner;
            dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        dlg.ShowDialog();
        return dlg._result;
    }

    public static MessageBoxResult Show(
        string message,
        string title = "Flash Optimizer",
        MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage icon = MessageBoxImage.Information)
        => Show(null, message, title, buttons, icon);

    private static Window? ResolveOwner(Window? explicitOwner)
    {
        if (explicitOwner != null && explicitOwner.IsVisible)
            return explicitOwner;
        var active = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive && w.IsVisible);
        if (active != null)
            return active;
        var main = Application.Current?.MainWindow;
        return main != null && main.IsVisible ? main : null;
    }
}
