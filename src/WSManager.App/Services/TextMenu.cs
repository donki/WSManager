using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace SocWsManager.App.Services;

/// <summary>
/// El menú de los cuadros de texto (constitución General 6.14): Cortar, Copiar, Pegar y
/// Seleccionar todo, con sus iconos y en el idioma de la aplicación, con el aspecto común de los
/// menús sOC (estilos <c>TrayMenu</c>, <c>TrayItem</c> y <c>TraySeparator</c>) en vez del menú gris
/// del sistema. Se pone solo a todo <see cref="TextBox"/>, <see cref="PasswordBox"/> y
/// <see cref="RichTextBox"/> que no tenga ya un menú propio, al cargarse. Es el mismo fichero en
/// todas las apps WPF del catálogo (modelo: sOC RC Manager): si se toca uno, tocar los demás.
/// Los elementos van por órdenes de WPF: se apagan solos cuando no hay nada que cortar, copiar o
/// pegar (y en una contraseña no se puede ni cortar ni copiar).
/// </summary>
public static class TextMenu
{
    public const string GlyphCut = "";        // Cut
    public const string GlyphCopy = "";       // Copy
    public const string GlyphPaste = "";      // Paste
    public const string GlyphSelectAll = "";  // SelectAll

    /// <summary>Las claves de texto, por orden: cortar, copiar, pegar y seleccionar todo.</summary>
    public static readonly string[] Keys = ["TextCut", "TextCopy", "TextPaste", "TextSelectAll"];

    private static bool _installed;

    /// <summary>El texto de cada clave en el idioma actual (el <c>Loc.Get</c> de la aplicación).</summary>
    public static Func<string, string> Text { get; private set; } = key => key;

    /// <summary>Una vez al arrancar, con el traductor de la aplicación.</summary>
    public static void Install(Func<string, string> text)
    {
        Text = text;
        if (_installed)
            return;
        _installed = true;
        foreach (var type in new[] { typeof(TextBox), typeof(PasswordBox), typeof(RichTextBox) })
            EventManager.RegisterClassHandler(type, FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) => Attach((Control)s)));
    }

    /// <summary>Le pone el menú común si no tiene uno propio.</summary>
    public static void Attach(Control box)
    {
        if (box.ContextMenu is null)
            box.ContextMenu = Build(box);
    }

    /// <summary>El menú para ese cuadro; los textos se ponen al día cada vez que se abre (cambio de idioma en caliente).</summary>
    public static ContextMenu Build(Control box)
    {
        var menu = new ContextMenu();
        menu.SetResourceReference(FrameworkElement.StyleProperty, "TrayMenu");
        AutomationProperties.SetAutomationId(menu, "TextMenu");
        menu.Items.Add(Item(ApplicationCommands.Cut, Keys[0], GlyphCut, box));
        menu.Items.Add(Item(ApplicationCommands.Copy, Keys[1], GlyphCopy, box));
        menu.Items.Add(Item(ApplicationCommands.Paste, Keys[2], GlyphPaste, box));
        var separator = new Separator();
        separator.SetResourceReference(FrameworkElement.StyleProperty, "TraySeparator");
        menu.Items.Add(separator);
        menu.Items.Add(Item(ApplicationCommands.SelectAll, Keys[3], GlyphSelectAll, box));
        menu.Opened += (_, _) => Refresh(menu);
        return menu;
    }

    /// <summary>Los textos en el idioma actual.</summary>
    public static void Refresh(ContextMenu menu)
    {
        foreach (var item in menu.Items.OfType<MenuItem>())
            if (item.Tag is string key)
                item.Header = Text(key);
    }

    private static MenuItem Item(RoutedUICommand command, string key, string glyph, IInputElement target)
    {
        var icon = new TextBlock { Text = glyph, FontSize = 14 };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        icon.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryText");
        // El destino antes que la orden: al poner la orden se mira si se puede (y sin destino, no).
        var item = new MenuItem { Header = Text(key), Tag = key, Icon = icon, CommandTarget = target, Command = command };
        item.SetResourceReference(FrameworkElement.StyleProperty, "TrayItem");
        AutomationProperties.SetAutomationId(item, key);
        return item;
    }
}
