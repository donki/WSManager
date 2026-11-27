using System.Windows;

namespace SocWsManager.App.Services;

/// <summary>
/// Por aquí se abren y se cierran todas las ventanas modales de la aplicación. Las pruebas del banco
/// cambian estas dos funciones para contestar a los diálogos sin enseñar ninguna ventana (no roban
/// el foco); en la aplicación son <see cref="Window.ShowDialog"/> y <see cref="Window.DialogResult"/>.
/// </summary>
public static class Dialogs
{
    /// <summary>Enseña <c>window</c> como modal y devuelve su resultado.</summary>
    internal static Func<Window, bool?> Show { get; set; } = w => w.ShowDialog();

    /// <summary>Cierra la modal <c>window</c> con su resultado.</summary>
    internal static Action<Window, bool?> Close { get; set; } = (w, result) => w.DialogResult = result;
}
