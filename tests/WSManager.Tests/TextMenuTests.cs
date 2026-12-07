using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SocWsManager.Localization;
using SocWsManager.App.Services;

namespace SocWsManager.Tests;

/// <summary>El menu comun de los cuadros de texto (constitucion General 6.14): el mismo en todas las apps WPF.</summary>
[Collection("Wpf")]
public sealed class TextMenuTests(WpfFixture ui)
{
    [Fact]
    public void Los_cuadros_de_texto_llevan_cortar_copiar_pegar_y_seleccionar_todo_en_su_idioma()
    {
        ui.Run(() =>
        {
            TextMenu.Install(Loc.Get);
            Loc.Use("es");
            var box = new TextBox { Text = "hola" };
            TextMenu.Attach(box);
            var menu = box.ContextMenu!;
            var items = menu.Items.OfType<MenuItem>().ToList();
            Assert.Equal(["Cortar", "Copiar", "Pegar", "Seleccionar todo"], items.Select(i => (string)i.Header));
            Assert.Equal([ApplicationCommands.Cut, ApplicationCommands.Copy, ApplicationCommands.Paste, ApplicationCommands.SelectAll], items.Select(i => i.Command));
            Assert.All(items, i => Assert.Same(box, i.CommandTarget));
            Assert.Equal([TextMenu.GlyphCut, TextMenu.GlyphCopy, TextMenu.GlyphPaste, TextMenu.GlyphSelectAll], items.Select(i => ((TextBlock)i.Icon).Text));
            Assert.Single(menu.Items.OfType<Separator>());
            Loc.Use("en");
            TextMenu.Refresh(menu);
            Assert.Equal(["Cut", "Copy", "Paste", "Select all"], items.Select(i => (string)i.Header));
            TextMenu.Attach(box);   // ya tiene menu: no lo cambia
            Assert.Same(menu, box.ContextMenu);

            // Al cargarse, cualquier cuadro lo recibe solo (tambien las contraseñas).
            var password = new PasswordBox();
            password.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            Assert.Equal("Cut", (string)((MenuItem)password.ContextMenu!.Items[0]).Header);

            Loc.Use("es");
            MenuShots.Save("WSManager", () =>
            {
                var sample = new TextBox { Text = "Texto de ejemplo" };
                sample.SelectAll();
                return TextMenu.Build(sample);
            });
        });
    }
}

/// <summary>
/// Capturas del menú de los cuadros de texto en claro y oscuro, dibujadas fuera de pantalla (sin abrir
/// ningún menú de verdad ni tocar el foco): solo con <c>SOC_MENU_SHOTS=carpeta</c>.
/// </summary>
internal static class MenuShots
{
    private static readonly (string Key, string Light, string Dark)[] Palette =
    [
        ("CardBackground", "#FFFFFF", "#201F27"),
        ("Separator", "#C7C4D8", "#48454F"),
        ("TextPrimary", "#191C1D", "#E6E1E9"),
        ("SelectionSurface", "#E4E1FF", "#2E2A55"),
        ("PrimaryText", "#3525CD", "#A9A3FF"),
    ];

    public static void Save(string app, Func<System.Windows.Controls.ContextMenu> make)
    {
        if (Environment.GetEnvironmentVariable("SOC_MENU_SHOTS") is not { Length: > 0 } folder)
            return;
        Directory.CreateDirectory(folder);
        var resources = System.Windows.Application.Current.Resources;
        var saved = Palette.ToDictionary(p => p.Key, p => resources[p.Key]);
        try
        {
            foreach (var dark in new[] { false, true })
            {
                foreach (var p in Palette)
                    resources[p.Key] = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(dark ? p.Dark : p.Light));
                var menu = make();
                menu.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
                menu.Arrange(new System.Windows.Rect(menu.DesiredSize));
                menu.UpdateLayout();
                // El segundo elemento, resaltado como si pasara el ratón.
                var items = menu.Items.OfType<System.Windows.Controls.MenuItem>().ToList();
                typeof(System.Windows.Controls.MenuItem).GetProperty("IsHighlighted")!.SetValue(items[1], true);
                menu.UpdateLayout();
                var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(menu.ActualWidth * 1.5), (int)Math.Ceiling(menu.ActualHeight * 1.5), 144, 144, System.Windows.Media.PixelFormats.Pbgra32);
                bmp.Render(menu);
                var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
                png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                using var file = File.Create(Path.Combine(folder, $"{app}-{(dark ? "oscuro" : "claro")}.png"));
                png.Save(file);
            }
        }
        finally
        {
            foreach (var (key, value) in saved)
                resources[key] = value;
        }
    }
}
