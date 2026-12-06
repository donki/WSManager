using System.Windows;
using System.Windows.Media;

namespace SocWsManager.App.Services;

/// <summary>
/// Letra grande (General §6.5): WPF no hace caso de «Tamaño del texto» de Windows
/// (HKCU\Software\Microsoft\Accessibility, TextScaleFactor, de 100 a 225), así que cada ventana,
/// menú y desplegable se amplía entero con ese factor al cargarse, y la ventana crece lo mismo (sin
/// pasar del área de trabajo): nada se corta que no se cortara al 100 %.
/// </summary>
public static class TextScale
{
    private const string AccessibilityKey = @"Software\Microsoft\Accessibility";

    /// <summary>El factor vigente (1 = sin ampliar). Se vuelve a leer si cambia la configuración de Windows.</summary>
    public static double Factor { get; internal set; } = 1;

    /// <summary>El factor que dice el registro: TextScaleFactor/100, entre 1 y 2,25.</summary>
    public static double Read()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(AccessibilityKey);
            return FromPercent(key?.GetValue("TextScaleFactor"));
        }
        catch (Exception)
        {
            return 1;
        }
    }

    internal static double FromPercent(object? value) =>
        value is int percent && percent > 100 ? Math.Min(percent, 225) / 100.0 : 1;

    /// <summary>
    /// Se engancha a la carga de toda ventana; los menús y desplegables (cada uno en su propia
    /// ventana emergente) toman la ampliación del recurso <c>TextScaleTransform</c> de App.xaml.
    /// </summary>
    public static void Register()
    {
        Use(Read());
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnLoaded));
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, _) => Application.Current?.Dispatcher.BeginInvoke(() => Use(Read()));
    }

    internal static void Use(double factor)
    {
        Factor = factor;
        Application.Current.Resources["TextScaleTransform"] = new ScaleTransform(factor, factor);
    }

    internal static void OnLoaded(object sender, RoutedEventArgs? e)
    {
        if (Factor > 1 && sender is Window window)
            Apply(window, Factor, SystemParameters.WorkArea);
    }

    /// <summary>Amplía lo de dentro de la ventana y la ventana, sin salirse de <paramref name="area"/>.</summary>
    internal static void Apply(Window window, double factor, Rect area)
    {
        if (window.Content is not FrameworkElement root || !Scale(root, factor))
            return;
        var width = window.ActualWidth > 0 ? window.ActualWidth : window.Width;
        var height = window.ActualHeight > 0 ? window.ActualHeight : window.Height;
        window.MinWidth = Math.Min(window.MinWidth * factor, area.Width);
        window.MinHeight = Math.Min(window.MinHeight * factor, area.Height);
        if (!double.IsNaN(width) && window.SizeToContent is SizeToContent.Manual or SizeToContent.Height)
            window.Width = Math.Min(width * factor, area.Width);
        if (!double.IsNaN(height) && window.SizeToContent == SizeToContent.Manual)
            window.Height = Math.Min(height * factor, area.Height);
        if (window.WindowState != WindowState.Normal)
            return;
        // Ha crecido desde el centro de donde estaba (o del dueño), sin salirse de la pantalla.
        var newWidth = double.IsNaN(window.Width) ? width * factor : window.Width;
        var newHeight = double.IsNaN(window.Height) ? height : window.Height;
        var center = window.Owner is { } owner && window.WindowStartupLocation == WindowStartupLocation.CenterOwner
            ? new Point(owner.Left + owner.ActualWidth / 2, owner.Top + owner.ActualHeight / 2)
            : window.WindowStartupLocation == WindowStartupLocation.CenterScreen || double.IsNaN(window.Left)
                ? new Point(area.Left + area.Width / 2, area.Top + area.Height / 2)
                : new Point(window.Left + width / 2, window.Top + height / 2);
        if (!double.IsNaN(newHeight))
            window.Top = Math.Clamp(center.Y - newHeight / 2, area.Top, Math.Max(area.Top, area.Bottom - newHeight));
        if (!double.IsNaN(newWidth))
            window.Left = Math.Clamp(center.X - newWidth / 2, area.Left, Math.Max(area.Left, area.Right - newWidth));
    }

    /// <summary>Pone la ampliación (una sola vez por elemento). Devuelve si la ha puesto.</summary>
    internal static bool Scale(FrameworkElement element, double factor)
    {
        if (element.LayoutTransform is ScaleTransform)
            return false;
        element.LayoutTransform = new ScaleTransform(factor, factor);
        return true;
    }
}
