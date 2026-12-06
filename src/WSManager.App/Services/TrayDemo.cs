#if DEBUG
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SocWsManager.Cli;
using SocWsManager.Registry;

namespace SocWsManager.App.Services;

/// <summary>
/// Solo Debug, con <c>SOC_SANDBOX_TRAY</c>: órdenes para mirar a ojo la bandeja y las ventanas sin
/// ratón ni teclado. Se escriben, una por línea, en <c>demo.txt</c> de la carpeta del modo aislado;
/// la aplicación las lee cada 300 ms y borra el fichero:
/// <c>cli &lt;orden de la línea de órdenes&gt;</c> (p. ej. <c>cli stop Web</c>: una parada que la
/// aplicación no ha pedido), <c>import &lt;servicio&gt;</c> (lo marca como importado),
/// <c>menu</c>, <c>submenu &lt;n&gt;</c>, <c>theme dark|light</c>, <c>editor &lt;servicio&gt;</c>,
/// <c>tab &lt;n&gt;</c> (pestaña del editor), <c>guide</c>, <c>click &lt;AutomationId&gt;</c>,
/// <c>close</c> y <c>exit</c>.
/// </summary>
internal static class TrayDemo
{
    private static ContextMenu? _menu;

    public static string CommandFile => Path.Combine(Sandbox.Folder!, "demo.txt");

    public static void Start(App app, TrayIcon? tray)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        timer.Tick += (_, _) =>
        {
            if (!File.Exists(CommandFile))
                return;
            string[] lines;
            try
            {
                lines = File.ReadAllLines(CommandFile);
                File.Delete(CommandFile);
            }
            catch (IOException)
            {
                return;   // aún se está escribiendo
            }
            foreach (var line in lines.Where(l => l.Trim().Length > 0))
                Execute(app, tray, line.Trim());
        };
        timer.Start();
    }

    internal static void Execute(App app, TrayIcon? tray, string line)
    {
        var space = line.IndexOf(' ');
        var verb = space < 0 ? line : line[..space];
        var arg = space < 0 ? string.Empty : line[(space + 1)..].Trim();
        switch (verb)
        {
            case "cli":
                new CliRunner(WsmContext.Cli(new StringWriter(), null)).Run(arg.Split(' ', StringSplitOptions.RemoveEmptyEntries));
                app.Refresh();
                break;
            case "import":
                WsmContext.Registry.Set(Names.Parameters(arg), Names.ImportedFrom, RegValue.Expand(@"C:\tools\nssm.exe"));
                app.Refresh();
                break;
            case "menu":
                _menu = tray?.ShowMenu();
                break;
            case "submenu":
                if (_menu?.Items.OfType<MenuItem>().Where(i => i.HasItems).ElementAtOrDefault(int.Parse(arg)) is { } item)
                    item.IsSubmenuOpen = true;
                break;
            case "theme":
                ThemeManager.Apply(arg == "dark");
                break;
            case "editor":
                var row = WsmContext.List.Rows.First(r => r.Name == arg);
                // Las modales, fuera del tic: si no, el reloj se queda esperando a que se cierren.
                Application.Current.Dispatcher.BeginInvoke(() => ServiceActions.Edit(App.MainView, row));
                break;
            case "guide":
                Application.Current.Dispatcher.BeginInvoke(() => Dialogs.Show(new GuideWindow { Owner = App.MainView }));
                break;
            case "tab":
                foreach (var editor in Application.Current.Windows.OfType<ServiceEditorWindow>())
                    editor.Tabs.SelectedIndex = int.Parse(arg);
                break;
            case "click":
                foreach (var w in Application.Current.Windows.OfType<Window>().ToList())
                    if (Find(w, arg) is System.Windows.Controls.Primitives.ButtonBase button)
                        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                break;
            case "close":
                if (_menu is not null)
                    _menu.IsOpen = false;
                _menu = null;
                foreach (var w in Application.Current.Windows.OfType<Window>().Where(w => w != App.MainView).ToList())
                    w.Close();
                break;
            case "exit":
                app.ExitApp();
                break;
        }
    }

    private static DependencyObject? Find(DependencyObject root, string id)
    {
        if (System.Windows.Automation.AutomationProperties.GetAutomationId(root) == id)
            return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            if (Find(child, id) is { } found)
                return found;
        return null;
    }
}
#endif
