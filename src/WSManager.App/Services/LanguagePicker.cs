using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using SocWsManager.Localization;

namespace SocWsManager.App.Services;

/// <summary>
/// El selector de idioma (General §7): los cinco, cada uno con su bandera plana y su nombre en su
/// propio idioma. Van uno debajo de otro para que ninguno se corte con letra grande. El mismo fichero
/// en sOC Scanner, ScreenShare, WSManager y Window Mover.
/// </summary>
public sealed class LanguagePicker : StackPanel
{
    /// <summary>Código, nombre en su idioma y nombre del botón (también su AutomationId).</summary>
    public static readonly IReadOnlyList<(string Code, string Name, string Button)> Options =
    [
        ("es", "Español", "SpanishButton"),
        ("en", "English", "EnglishButton"),
        ("fr", "Français", "FrenchButton"),
        ("it", "Italiano", "ItalianButton"),
        ("pt-BR", "Português (Brasil)", "PortugueseButton"),
    ];

    /// <summary>Se ha pulsado un idioma (también el que ya estaba).</summary>
    public event Action<string>? Picked;

    public LanguagePicker()
    {
        HorizontalAlignment = HorizontalAlignment.Center;
        foreach (var (code, name, button) in Options)
            Children.Add(Row(code, name, button));
    }

    public Button this[string code] => Children.OfType<Button>().First(b => (string)b.Tag == code);

    private Button Row(string code, string name, string id)
    {
        var flag = new Image { Width = 24, Height = 16, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        flag.SetResourceReference(Image.SourceProperty, "Flag." + code);
        var content = new StackPanel { Orientation = Orientation.Horizontal, MinWidth = 160 };
        content.Children.Add(flag);
        content.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });

        var button = new Button { Name = id, Tag = code, Content = content, Margin = new Thickness(0, 3, 0, 3) };
        button.SetResourceReference(StyleProperty, "OutlineButton");
        // El idioma activo, relleno de marca; los otros, de contorno.
        if (code == Loc.Language)
        {
            button.SetResourceReference(Control.BackgroundProperty, "Primary");
            button.SetResourceReference(Control.ForegroundProperty, "OnPrimary");
        }
        AutomationProperties.SetAutomationId(button, id);
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => Picked?.Invoke(code);
        return button;
    }
}
