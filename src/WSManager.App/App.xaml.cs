using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SocWsManager.App.Services;
using SocWsManager.Cli;
using SocWsManager.Localization;
using SocWsManager.Scm;
using SocWsManager.Services;

namespace SocWsManager.App;

/// <summary>
/// Arranque (ARQUITECTURA §4): gestor de excepciones → modo aislado → lote elevado, línea de
/// órdenes, ventana de administrador o la aplicación normal con bandeja e instancia única.
/// </summary>
public partial class App : Application
{
    private TrayIcon? _tray;
    private DispatcherTimer? _timer;
    private bool _showingError;

    public static MainWindow? MainView { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        GuardAgainstCrashes();
        Sandbox.Apply();
        var args = e.Args.ToList();

        // --lang xx: el proceso elevado habla el idioma de quien lo lanzó.
        var langAt = args.FindIndex(a => a == "--lang");
        if (langAt >= 0 && langAt + 1 < args.Count)
        {
            Loc.Use(args[langAt + 1]);
            args.RemoveRange(langAt, 2);
        }

        WsmContext.Initialize();
        if (langAt < 0 && WsmContext.Settings.Language is { } saved)
            Loc.Use(saved);
        ThemeManager.Apply();
        TextMenu.Install(Loc.Get);
        TextScale.Register();

        // 1. Lote elevado (una operación con UAC): lo hace y se va, sin ventanas ni bandeja.
        if (args.Count >= 3 && args[0] == "--elevated")
        {
            var code = 1;
            try { code = Ops.RunBatchFile(args[1], args[2]); }
            catch (Exception ex) { AppLog.Write($"lote elevado: {ex}"); }
            Shutdown(code);
            return;
        }

        // 2. Línea de órdenes (compatible con el original).
        if (CliParser.IsCommand(args))
        {
            Shutdown(RunCommandLine(args));
            return;
        }

        // 3. Ventana de administrador: elevada, sin bandeja; al cerrarla se va (RF-51).
        if (args.Contains("--admin"))
        {
            WsmContext.AdminWindow = true;
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            ShowMain();
            StartRefresh();
            return;
        }

        // 4. La aplicación normal.
        if (!Sandbox.IsOn && !SingleInstance.Claim())
        {
            Shutdown();
            return;
        }
        WindowsStartup.Refresh();
        Loc.LanguageChanged += OnLanguageChanged;
        ServiceActions.Changed += Refresh;
        if (!Sandbox.IsOn || Sandbox.WithTray)
            _tray = new TrayIcon(BuildTrayMenu, ShowMain);
        if (Sandbox.IsOn)
            ShutdownMode = ShutdownMode.OnMainWindowClose;   // cerrar la ventana cierra la prueba
#if DEBUG
        if (Sandbox.WithTray)
            TrayDemo.Start(this, _tray);
#endif
        StartRefresh();
        Task.Run(WsmContext.RefreshAutoImportState);

        var size = args.FindIndex(a => a == "--size");
        if (!args.Contains("--tray") || Sandbox.IsOn)
        {
            ShowMain();
            if (size >= 0 && size + 1 < args.Count && args[size + 1].Split('x') is [var w, var h] && double.TryParse(w, out var pw) && double.TryParse(h, out var ph))
            {
                MainView!.Width = pw;
                MainView.Height = ph;
            }
            MainView!.Dispatcher.BeginInvoke(ShowFirstRunWindows, DispatcherPriority.ApplicationIdle);
        }
    }

    /// <summary>La guía sale sola la primera vez; las novedades al cambiar de versión (§6.7, §6.10).</summary>
    internal void ShowFirstRunWindows()
    {
        var settings = WsmContext.Settings;
        var current = CliRunner.Version();
        var (guide, news) = WhatsNew.OnStartup(settings, current);
        settings.GuideShown = true;
        settings.LastSeenVersion = current;
        settings.Save();
        if (guide)
            Dialogs.Show(new GuideWindow { Owner = MainView });
        else if (news)
            Dialogs.Show(new WhatsNewWindow { Owner = MainView });
    }

    private int RunCommandLine(List<string> args)
    {
        // install sin programa y edit abren la ventana del editor, como el original.
        var verb = args[0].ToLowerInvariant();
        if ((verb == "install" && args.Count == 2) || (verb == "edit" && args.Count == 2))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var ok = verb == "install"
                ? ServiceEditorWindow.Open(null, null, args[1])
                : ServiceEditorWindow.Open(null, args[1], null);
            return ok ? ExitCodes.Ok : ExitCodes.Error;
        }
        AttachConsole(-1);
        var stdout = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
        var stderr = new StreamWriter(Console.OpenStandardError()) { AutoFlush = true };
        var ctx = WsmContext.Cli(stdout, new WpfUi(null));
        var runner = new CliRunner(new CliContext
        {
            Scm = ctx.Scm, Registry = ctx.Registry, Deployer = ctx.Deployer, Out = stdout, Err = stderr, Ui = ctx.Ui, StateFolder = ctx.StateFolder, Rights = ctx.Rights,
        });
        return runner.Run(args);
    }

    public void ShowMain()
    {
        if (MainView is null)
        {
            MainView = new MainWindow();
            MainView.Closed += (_, _) => MainView = null;
            if (WsmContext.AdminWindow || Sandbox.IsOn)
                MainWindow = MainView;
        }
        MainView.Show();
        if (MainView.WindowState == WindowState.Minimized)
            MainView.WindowState = WindowState.Normal;
        if (!Sandbox.IsOn)
            MainView.Activate();
        Refresh();
    }

    internal void OnLanguageChanged()
    {
        WsmContext.Settings.Language = Loc.Language;
        WsmContext.Settings.Save();
        // Los textos del XAML se fijan al construir: la ventana se vuelve a abrir ya traducida.
        if (MainView is { IsVisible: true } old)
        {
            var bounds = new Rect(old.Left, old.Top, old.Width, old.Height);
            var state = old.WindowState;
            MainView = null;
            ShowMain();
            MainView!.Left = bounds.Left;
            MainView.Top = bounds.Top;
            MainView.Width = bounds.Width;
            MainView.Height = bounds.Height;
            MainView.WindowState = state;
            old.Close();
        }
    }

    // ------------------------------------------------------------------ lista y bandeja

    internal void StartRefresh()
    {
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += (_, _) =>
        {
            // Sondeo ligero (RF-32): cada 2 s a la vista, cada 10 s escondida.
            var visible = MainView is { IsVisible: true };
            _timer.Interval = TimeSpan.FromSeconds(visible ? 2 : 10);
            Refresh();
        };
        _timer.Start();
    }

    internal void Refresh()
    {
        IReadOnlyList<string> unexpected;
        try
        {
            unexpected = WsmContext.List.Refresh();
        }
        catch (Exception ex)
        {
            AppLog.Write($"refrescar la lista: {ex}");
            return;
        }
        MainView?.ShowRows(WsmContext.List.Rows);
        if (_tray is null)
            return;
        var rows = WsmContext.List.Rows;
        _tray.SetTip(ServiceTexts.TrayTip(rows));
        foreach (var name in unexpected)
            _tray.Notify(Loc.Get("TrayStoppedTitle"), Loc.Format("TrayStoppedText", name));
        if (WsmContext.List.NewlyImported.Count > 0)
            _tray.Notify(Loc.Get("TrayImportedTitle"), Loc.Format("TrayImportedText", string.Join(", ", WsmContext.List.NewlyImported)), warning: false);
        RunAutoImportIfNeeded();
    }

    private DateTime _lastAutoImportRun = DateTime.MinValue;

    /// <summary>
    /// Con la importación automática activada, un servicio nuevo del otro gestor no espera a la
    /// próxima vuelta de la tarea: se lanza ya (sin elevar: la tarea lo permite), como mucho una
    /// vez por minuto.
    /// </summary>
    internal void RunAutoImportIfNeeded()
    {
        if (!WsmContext.AutoImportState.Enabled || WsmContext.List.NssmServices.Count == 0
            || DateTime.UtcNow - _lastAutoImportRun < TimeSpan.FromMinutes(1))
            return;
        _lastAutoImportRun = DateTime.UtcNow;
        Task.Run(() =>
        {
            try { new SocWsManager.Import.AutoImport(WsmContext.Scheduler).RunNow(); }
            catch (Exception ex) { AppLog.Write($"lanzar la importación automática: {ex.Message}"); }
        });
    }

    internal ContextMenu BuildTrayMenu()
    {
        Refresh();
        var menu = new ContextMenu { Style = (Style)FindResource("TrayMenu") };
        foreach (var entry in TrayMenu.Build(WsmContext.List.Rows))
            menu.Items.Add(ToControl(entry));
        return menu;
    }

    /// <summary>Un elemento del menú de <see cref="TrayMenu"/> hecho control de WPF.</summary>
    private object ToControl(TrayEntry entry)
    {
        if (entry.IsSeparator)
            return TrayIcon.Separator();
        if (entry.Children is null)
            return TrayIcon.Item(entry.Text, entry.Glyph, () => Execute(entry), entry.Enabled, entry.Danger);
        var header = new StackPanel { Orientation = Orientation.Horizontal };
        header.Children.Add(new TextBlock { Text = entry.Text });
        header.Children.Add(new TextBlock
        {
            Text = "  " + entry.StateText,
            Foreground = (System.Windows.Media.Brush)FindResource("TextSecondary"),
        });
        var item = new MenuItem { Header = header, Style = (Style)FindResource("TrayItem"), Icon = TrayIcon.Dot(entry.Row!.State, WsmContext.List.StoppedUnexpectedly(entry.Row.Name)) };
        foreach (var child in entry.Children)
            item.Items.Add(ToControl(child));
        return item;
    }

    internal void Execute(TrayEntry entry)
    {
        var row = entry.Row;
        switch (entry.Command)
        {
            case TrayCommand.Start: _ = ServiceActions.Start(MainView, row!); break;
            case TrayCommand.Stop: _ = ServiceActions.Stop(MainView, row!); break;
            case TrayCommand.Pause: _ = ServiceActions.Pause(MainView, row!); break;
            case TrayCommand.Continue: _ = ServiceActions.Continue(MainView, row!); break;
            case TrayCommand.Restart: _ = ServiceActions.Restart(MainView, row!); break;
            case TrayCommand.Edit: ServiceActions.Edit(MainView, row!); break;
            case TrayCommand.Stdout: ServiceActions.OpenLog(MainView, row!, stderr: false); break;
            case TrayCommand.Stderr: ServiceActions.OpenLog(MainView, row!, stderr: true); break;
            case TrayCommand.Remove: _ = ServiceActions.Remove(MainView, row!); break;
            case TrayCommand.New: ServiceActions.New(MainView); break;
            case TrayCommand.Import: Dialogs.Show(new ImportWindow { Owner = MainView }); break;
            case TrayCommand.Open: ShowMain(); break;
            case TrayCommand.Exit: ExitApp(); break;
        }
    }

    public void ExitApp()
    {
        _timer?.Stop();
        _tray?.Dispose();
        _tray = null;
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        base.OnExit(e);
    }

    // ------------------------------------------------------------------ errores

    /// <summary>
    /// Gestor global de excepciones (General §6.12): un error inesperado se apunta con su traza y
    /// se avisa en el idioma del usuario, y la aplicación sigue abierta.
    /// </summary>
    internal void GuardAgainstCrashes()
    {
        DispatcherUnhandledException += (_, ex) =>
        {
            AppLog.Write($"error no controlado: {ex.Exception}");
            ex.Handled = true;
            ShowUnexpectedError();
        };
        TaskScheduler.UnobservedTaskException += (_, ex) =>
        {
            AppLog.Write($"error no controlado en tarea: {ex.Exception}");
            ex.SetObserved();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => AppLog.Write($"error fatal: {ex.ExceptionObject}");
    }

    internal void ShowUnexpectedError()
    {
        if (_showingError)
            return;
        _showingError = true;
        try
        {
            PromptWindow.Alert(MainView is { IsVisible: true } w ? w : null, Loc.Get("UnexpectedErrorTitle"), Loc.Format("UnexpectedErrorText", AppLog.FilePath));
        }
        catch (Exception ex)
        {
            AppLog.Write($"no se pudo enseñar el aviso de error: {ex}");
        }
        finally
        {
            _showingError = false;
        }
    }

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);
}
