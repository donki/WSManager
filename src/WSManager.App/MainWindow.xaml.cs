using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SocWsManager.App.Services;
using SocWsManager.Localization;
using SocWsManager.Scm;
using SocWsManager.Services;

namespace SocWsManager.App;

/// <summary>Una fila de la lista, ya con sus textos (RF-33).</summary>
public sealed class RowView(ServiceRow row)
{
    public ServiceRow Row { get; } = row;
    public string Name => Row.Name;
    public string DisplayName => Row.DisplayName;
    public string NameLine => ServiceTexts.NameLine(Row);
    public string StateText => ServiceTexts.State(Row.State, Row.Phase);
    public Brush Dot => (Brush)Application.Current.FindResource(ServiceTexts.StateColorKey(Row.State, WsmContext.List?.StoppedUnexpectedly(Row.Name) == true));
    public string StartText => ServiceTexts.Start(Row.Start);
    public string AccountText => ServiceTexts.Account(Row.Account);
    public string ServicePid => ServiceTexts.Pid(Row.ServicePid);
    public string AppPid => ServiceTexts.Pid(Row.AppPid);
    public string Restarts => ServiceTexts.Restarts(Row);
}

/// <summary>La ventana principal: lista de servicios de WSManager y sus acciones (RF-33).</summary>
public partial class MainWindow : Window
{
    private IReadOnlyList<ServiceRow> _rows = [];
    private bool _painted;

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => ThemeManager.ApplyToWindow(this);
        LogoImage.Source = new BitmapImage(new Uri("pack://application:,,,/Assets/logo.png"));
        if (Sandbox.IsOn)
            Title += " [SOC_SANDBOX]";
        if (WsmContext.AdminWindow)
            Title += " — " + Loc.Get("AdminTitleSuffix");
        AdminButton.Visibility = WsmContext.Elevated ? Visibility.Collapsed : Visibility.Visible;
        StartupToggle.Visibility = WsmContext.AdminWindow || Sandbox.IsOn ? Visibility.Collapsed : Visibility.Visible;
        StartupToggle.IsChecked = WindowsStartup.IsEnabled();
        ModeText.Text = Sandbox.IsOn ? Loc.Get("ModeSandbox") : WsmContext.Elevated ? Loc.Get("ModeElevated") : Loc.Get("ModeNormal");
        if (WsmContext.Settings.WindowWidth > 400 && WsmContext.Settings.WindowHeight > 300)
        {
            Width = WsmContext.Settings.WindowWidth;
            Height = WsmContext.Settings.WindowHeight;
        }
        ServiceActions.Status += ShowStatus;
        Closed += (_, _) => ServiceActions.Status -= ShowStatus;
        Closing += (_, _) =>
        {
            if (WindowState == WindowState.Normal)
            {
                WsmContext.Settings.WindowWidth = Width;
                WsmContext.Settings.WindowHeight = Height;
                WsmContext.Settings.Save();
            }
        };
        ShowRows(WsmContext.List.Rows);
    }

    private void ShowStatus(string text) => StatusText.Text = text;

    /// <summary>Pinta la lista conservando la selección (se llama en cada sondeo).</summary>
    public void ShowRows(IReadOnlyList<ServiceRow> rows)
    {
        if (_painted && rows.SequenceEqual(_rows))
            return;
        _painted = true;
        var selected = Selected?.Name;
        _rows = rows;
        var views = rows.Select(r => new RowView(r)).ToList();
        ServiceList.ItemsSource = views;
        ServiceList.SelectedItem = views.FirstOrDefault(v => v.Name == selected);
        EmptyPanel.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ServiceList.Visibility = rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        UpdateButtons();
    }

    private ServiceRow? Selected => (ServiceList.SelectedItem as RowView)?.Row;

    private void UpdateButtons()
    {
        var b = ServiceButtons.For(Selected);
        EditButton.IsEnabled = b.Edit;
        RemoveButton.IsEnabled = b.Remove;
        LogsButton.IsEnabled = b.Logs;
        StartButton.IsEnabled = b.Start;
        PauseButton.IsEnabled = b.Pause;
        StopButton.IsEnabled = b.Stop;
        RestartButton.IsEnabled = b.Restart;
        RotateButton.IsEnabled = b.Rotate;
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateButtons();

    private void OnNew(object sender, RoutedEventArgs e) => ServiceActions.New(this);

    private void OnEdit(object sender, RoutedEventArgs e)
    {
        if (Selected is { } row)
            ServiceActions.Edit(this, row);
    }

    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e) => OnEdit(sender, e);

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) OnEdit(sender, e);
        else if (e.Key == Key.Delete) OnRemove(sender, e);
    }

    private async void OnStart(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } row)
            return;
        if (row.State == ServiceState.Paused)
            await ServiceActions.Continue(this, row);
        else
            await ServiceActions.Start(this, row);
    }

    private async void OnPause(object sender, RoutedEventArgs e)
    {
        if (Selected is { } row) await ServiceActions.Pause(this, row);
    }

    private async void OnStop(object sender, RoutedEventArgs e)
    {
        if (Selected is { } row) await ServiceActions.Stop(this, row);
    }

    private async void OnRestart(object sender, RoutedEventArgs e)
    {
        if (Selected is { } row) await ServiceActions.Restart(this, row);
    }

    private async void OnRotate(object sender, RoutedEventArgs e)
    {
        if (Selected is { } row) await ServiceActions.Rotate(this, row);
    }

    private async void OnRemove(object sender, RoutedEventArgs e)
    {
        if (Selected is { } row) await ServiceActions.Remove(this, row);
    }

    private void OnLogs(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } row)
            return;
        var menu = new ContextMenu { Style = (Style)FindResource("TrayMenu"), PlacementTarget = LogsButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        menu.Items.Add(TrayIcon.Item(Loc.Get("ActionStdout"), "", () => ServiceActions.OpenLog(this, row, stderr: false), row.Stdout.Length > 0));
        menu.Items.Add(TrayIcon.Item(Loc.Get("ActionStderr"), "", () => ServiceActions.OpenLog(this, row, stderr: true), row.Stderr.Length > 0));
        menu.IsOpen = true;
    }

    private void OnImport(object sender, RoutedEventArgs e) => Dialogs.Show(new ImportWindow { Owner = this });

    private void OnAdmin(object sender, RoutedEventArgs e) => Ops.OpenAdminWindow();

    private void OnStartupToggle(object sender, RoutedEventArgs e)
    {
        WindowsStartup.Set(StartupToggle.IsChecked == true);
        StartupToggle.IsChecked = WindowsStartup.IsEnabled();
        ShowStatus(Loc.Get(StartupToggle.IsChecked == true ? "StartupOn" : "StartupOff"));
    }

    private void OnGuide(object sender, RoutedEventArgs e) => Dialogs.Show(new GuideWindow { Owner = this });

    private void OnNews(object sender, RoutedEventArgs e) => Dialogs.Show(new WhatsNewWindow { Owner = this });

    private void OnLanguage(object sender, RoutedEventArgs e)
    {
        var picker = new LanguageWindow { Owner = this };
        Dialogs.Show(picker);
        // Con el diálogo ya cerrado: cambiar el idioma rehace esta ventana.
        if (picker.Picked is { } language)
            Loc.Use(language);
    }

    private void OnAbout(object sender, RoutedEventArgs e) => Dialogs.Show(new AboutWindow { Owner = this });
}
