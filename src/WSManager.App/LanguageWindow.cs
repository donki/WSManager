using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using SocWsManager.App.Services;
using SocWsManager.Localization;

namespace SocWsManager.App;

/// <summary>El diálogo del botón de idioma de la cabecera: los cinco idiomas; elegir uno lo cierra.</summary>
public sealed class LanguageWindow : Window
{
    /// <summary>El idioma elegido; null si se ha cerrado sin elegir.</summary>
    public string? Picked { get; private set; }

    public LanguageWindow()
    {
        Title = Loc.Get("LanguageTitle");
        Width = 340;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)FindResource("PageBackground");
        SourceInitialized += (_, _) => ThemeManager.ApplyToWindow(this);

        var picker = new LanguagePicker();
        picker.Picked += language =>
        {
            Picked = language;
            Close();
        };
        var close = new Button
        {
            Name = "CloseButton",
            Style = (Style)FindResource("GhostIconButton"),
            Content = "\uE711",
            ToolTip = Loc.Get("Close"),
            IsCancel = true,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0),
        };
        AutomationProperties.SetName(close, Loc.Get("Close"));
        close.Click += (_, _) => Close();

        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(new Border { Style = (Style)FindResource("Card"), Padding = new Thickness(18, 14, 18, 14), Child = picker });
        root.Children.Add(close);
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
    }
}
