using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;
using SocWsManager.App.Services;
using SocWsManager.Cli;
using SocWsManager.Localization;
using SocWsManager.Model;
using SocWsManager.Registry;
using SocWsManager.Scm;
using SocWsManager.Services;
using SocWsManager.Supervision;

namespace SocWsManager.App;

/// <summary>
/// Alta y edición de un servicio con las pestañas del original (RF-34). Lo escrito se valida al
/// salir de cada casilla y al guardar (General §6.8): lo que no vale se dice y no se guarda. Guardar
/// se traduce a órdenes de la línea de órdenes (<see cref="Operations"/>).
/// </summary>
public partial class ServiceEditorWindow : Window
{
    private readonly ServiceConfig _before;
    private readonly bool _isNew;
    private readonly Dictionary<string, TextBox> _hooks = [];

    private ServiceEditorWindow(ServiceConfig config, bool isNew)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => ThemeManager.ApplyToWindow(this);
        _before = config;
        _isNew = isNew;
        Title = isNew ? Loc.Get("EditorNewTitle") : Loc.Format("EditorEditTitle", config.DisplayName);
        Fill();
        Load(config);
    }

    /// <summary>Abre el editor: <paramref name="service"/> para editar, o nuevo (con el nombre propuesto). True si se guardó.</summary>
    public static bool Open(Window? owner, string? service, string? newName)
    {
        ServiceConfig config;
        var isNew = service is null;
        if (isNew)
        {
            config = new ServiceConfig { Name = newName ?? string.Empty };
        }
        else
        {
            var read = ConfigStore.Read(WsmContext.Registry, service!);
            if (read is null)
            {
                PromptWindow.Alert(owner, Loc.Get("ErrorTitle"), Loc.Format("ErrServiceNotFound", service!));
                return false;
            }
            config = read;
        }
        var w = new ServiceEditorWindow(config, isNew);
        if (owner is { IsVisible: true })
            w.Owner = owner;
        else
            w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        return Dialogs.Show(w) == true;
    }

    // ------------------------------------------------------------------ rellenar

    private static ComboBoxItem Item(string text, object tag) => new() { Content = text, Tag = tag };

    private void Fill()
    {
        StartCombo.ItemsSource = new[]
        {
            Item(Loc.Get("StartAuto"), StartType.Auto), Item(Loc.Get("StartDelayed"), StartType.DelayedAuto),
            Item(Loc.Get("StartDemand"), StartType.Demand), Item(Loc.Get("StartDisabled"), StartType.Disabled),
        };
        PriorityCombo.ItemsSource = Priorities.All.Select(p => Item(Loc.Get("Priority" + p), p)).ToArray();
        DefaultActionCombo.ItemsSource = ActionItems();
        ComboBoxItem[] Dispositions() =>
        [
            Item(Loc.Get("Disposition4"), 4), Item(Loc.Get("Disposition2"), 2), Item(Loc.Get("Disposition1"), 1),
            Item(Loc.Get("Disposition3"), 3), Item(Loc.Get("Disposition5"), 5),
        ];
        StdoutDispositionCombo.ItemsSource = Dispositions();
        StderrDispositionCombo.ItemsSource = Dispositions();
        RotateOnlineCombo.ItemsSource = new[] { Item(Loc.Get("RotateOnline0"), 0), Item(Loc.Get("RotateOnline1"), 1), Item(Loc.Get("RotateOnline2"), 2) };
        AffinityHint.Text = Loc.Format("HintAffinity", Environment.ProcessorCount, Environment.ProcessorCount - 1);
        PasswordPanel.Visibility = WsmContext.Elevated ? Visibility.Visible : Visibility.Collapsed;
        PasswordHint.Text = Loc.Get(WsmContext.Elevated ? "HintPasswordHere" : "HintPasswordUac");

        foreach (var hook in HookEvents.All)
        {
            HooksPanel.Children.Add(new TextBlock { Text = Loc.Get("Hook_" + hook.Replace('/', '_')), Style = (Style)FindResource("FieldLabel") });
            var box = new TextBox { Style = (Style)FindResource("Field") };
            AutomationProperties.SetAutomationId(box, "Hook_" + hook.Replace('/', '_'));
            AutomationProperties.SetName(box, hook);
            _hooks[hook] = box;
            HooksPanel.Children.Add(box);
        }
    }

    private static ComboBoxItem[] ActionItems() =>
    [
        Item(Loc.Get("ActionRestartApp"), ExitAction.Restart), Item(Loc.Get("ActionIgnore"), ExitAction.Ignore),
        Item(Loc.Get("ActionExit"), ExitAction.Exit), Item(Loc.Get("ActionSuicide"), ExitAction.Suicide),
    ];

    private static void Select(ComboBox combo, object value) =>
        combo.SelectedItem = combo.Items.Cast<ComboBoxItem>().FirstOrDefault(i => Equals(i.Tag, value)) ?? combo.Items[0];

    private static T Value<T>(ComboBox combo) => (T)((ComboBoxItem)combo.SelectedItem).Tag;

    private void Load(ServiceConfig c)
    {
        var f = EditorForm.FromConfig(c);
        NameBox.Text = f.Name;
        NameBox.IsEnabled = _isNew;
        AppBox.Text = f.Application;
        DirBox.Text = f.AppDirectory;
        ArgsBox.Text = f.AppParameters;

        DisplayNameBox.Text = f.DisplayName;
        DescriptionBox.Text = f.Description;
        Select(StartCombo, f.Start);

        AccountSystem.IsChecked = f.Account == AccountKind.LocalSystem;
        AccountLocal.IsChecked = f.Account == AccountKind.LocalService;
        AccountNetwork.IsChecked = f.Account == AccountKind.NetworkService;
        AccountUser.IsChecked = f.Account == AccountKind.User;
        AccountBox.Text = f.AccountName;
        InteractiveCheck.IsChecked = c.Interactive;
        OnAccountChanged(this, new RoutedEventArgs());

        DependServicesBox.Text = f.DependServices;
        DependGroupsBox.Text = f.DependGroups;

        Select(PriorityCombo, f.Priority);
        AllCpusCheck.IsChecked = f.AllCpus;
        AffinityBox.Text = f.Affinity;
        OnAllCpusChanged(this, new RoutedEventArgs());
        NoConsoleCheck.IsChecked = f.NoConsole;

        StopConsoleCheck.IsChecked = f.StopConsole;
        StopWindowCheck.IsChecked = f.StopWindow;
        StopThreadsCheck.IsChecked = f.StopThreads;
        StopTerminateCheck.IsChecked = f.StopTerminate;
        StopConsoleBox.Text = f.StopConsoleMs;
        StopWindowBox.Text = f.StopWindowMs;
        StopThreadsBox.Text = f.StopThreadsMs;
        KillTreeCheck.IsChecked = f.KillTree;

        ThrottleBox.Text = f.Throttle;
        Select(DefaultActionCombo, f.DefaultAction);
        RestartDelayBox.Text = f.RestartDelay;
        foreach (var row in f.ExitCodes)
            AddExitCodeRow(row.Code, row.Action);

        StdinBox.Text = f.Stdin;
        StdoutBox.Text = f.Stdout;
        StderrBox.Text = f.Stderr;
        Select(StdoutDispositionCombo, f.StdoutDisposition);
        Select(StderrDispositionCombo, f.StderrDisposition);
        TimestampCheck.IsChecked = f.Timestamp;

        RotateCheck.IsChecked = f.Rotate;
        Select(RotateOnlineCombo, f.RotateOnline);
        RotateSecondsBox.Text = f.RotateSeconds;
        RotateBytesBox.Text = f.RotateBytes;

        EnvBox.Text = f.Environment;
        EnvExtraBox.Text = f.EnvironmentExtra;
        foreach (var (hook, box) in _hooks)
            box.Text = f.Hooks.TryGetValue(hook, out var cmd) ? cmd : string.Empty;

        if (_isNew && c.Name.Length > 0)
            Loaded += (_, _) => AppBox.Focus();
    }

    // ------------------------------------------------------------------ códigos de salida

    private void OnAddExitCode(object sender, RoutedEventArgs e) => AddExitCodeRow(string.Empty, ExitAction.Exit);

    private void AddExitCodeRow(string code, ExitAction action)
    {
        var row = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var codeBox = new TextBox { Style = (Style)FindResource("Field"), Text = code, ToolTip = Loc.Get("FieldExitCode"), Margin = new Thickness(0, 0, 8, 0) };
        AutomationProperties.SetName(codeBox, Loc.Get("FieldExitCode"));
        codeBox.LostFocus += OnFieldLostFocus;
        var combo = new ComboBox { Style = (Style)FindResource("Combo"), ItemsSource = ActionItems() };
        Select(combo, action);
        var remove = new Button { Style = (Style)FindResource("GhostDangerIconButton"), Content = "", ToolTip = Loc.Get("RemoveExitCode") };
        AutomationProperties.SetName(remove, Loc.Get("RemoveExitCode"));
        remove.Click += (_, _) => ExitCodesPanel.Children.Remove(row);
        Grid.SetColumn(combo, 1);
        Grid.SetColumn(remove, 2);
        row.Children.Add(codeBox);
        row.Children.Add(combo);
        row.Children.Add(remove);
        row.Tag = (codeBox, combo);
        ExitCodesPanel.Children.Add(row);
    }

    // ------------------------------------------------------------------ casillas

    private void OnAccountChanged(object sender, RoutedEventArgs e)
    {
        if (UserPanel is null)
            return;
        UserPanel.IsEnabled = AccountUser.IsChecked == true;
        InteractiveCheck.IsEnabled = AccountSystem.IsChecked == true;
        if (AccountSystem.IsChecked != true)
            InteractiveCheck.IsChecked = false;
    }

    private void OnAllCpusChanged(object sender, RoutedEventArgs e)
    {
        if (AffinityBox is not null)
            AffinityBox.IsEnabled = AllCpusCheck.IsChecked != true;
    }

    private void OnFieldLostFocus(object sender, RoutedEventArgs e)
    {
        var (_, error) = Collect();
        ErrorText.Text = error ?? string.Empty;
    }

    private void OnBrowseApp(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = Loc.Get("FilterPrograms"), CheckFileExists = true };
        if (dlg.ShowDialog(this) != true)
            return;
        AppBox.Text = dlg.FileName;
        if (DirBox.Text.Trim().Length == 0)
            DirBox.Text = Path.GetDirectoryName(dlg.FileName) ?? string.Empty;
        if (NameBox.IsEnabled && NameBox.Text.Trim().Length == 0)
            NameBox.Text = Path.GetFileNameWithoutExtension(dlg.FileName);
        OnFieldLostFocus(sender, e);
    }

    private void OnBrowseDir(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { InitialDirectory = Directory.Exists(DirBox.Text) ? DirBox.Text : string.Empty };
        if (dlg.ShowDialog(this) == true)
            DirBox.Text = dlg.FolderName;
    }

    private void OnBrowseIo(object sender, RoutedEventArgs e)
    {
        var which = (string)((Button)sender).Tag;
        var box = which switch { "stdin" => StdinBox, "stdout" => StdoutBox, _ => StderrBox };
        FileDialog dlg = which == "stdin"
            ? new OpenFileDialog { CheckFileExists = false }
            : new SaveFileDialog { OverwritePrompt = false, Filter = Loc.Get("FilterLogs") };
        if (dlg.ShowDialog(this) == true)
            box.Text = dlg.FileName;
    }

    // ------------------------------------------------------------------ guardar

    /// <summary>Lo que hay escrito en las casillas, sin WPF.</summary>
    private EditorForm Form() => new()
    {
        Name = NameBox.Text,
        Application = AppBox.Text,
        AppDirectory = DirBox.Text,
        AppParameters = ArgsBox.Text,
        DisplayName = DisplayNameBox.Text,
        Description = DescriptionBox.Text,
        Start = Value<StartType>(StartCombo),
        Account = AccountSystem.IsChecked == true ? AccountKind.LocalSystem
            : AccountLocal.IsChecked == true ? AccountKind.LocalService
            : AccountNetwork.IsChecked == true ? AccountKind.NetworkService
            : AccountKind.User,
        AccountName = AccountBox.Text,
        Interactive = InteractiveCheck.IsChecked == true,
        Password = PasswordBox.Password,
        PasswordConfirm = PasswordConfirmBox.Password,
        DependServices = DependServicesBox.Text,
        DependGroups = DependGroupsBox.Text,
        Priority = Value<PriorityClass>(PriorityCombo),
        AllCpus = AllCpusCheck.IsChecked == true,
        Affinity = AffinityBox.Text,
        NoConsole = NoConsoleCheck.IsChecked == true,
        StopConsole = StopConsoleCheck.IsChecked == true,
        StopWindow = StopWindowCheck.IsChecked == true,
        StopThreads = StopThreadsCheck.IsChecked == true,
        StopTerminate = StopTerminateCheck.IsChecked == true,
        StopConsoleMs = StopConsoleBox.Text,
        StopWindowMs = StopWindowBox.Text,
        StopThreadsMs = StopThreadsBox.Text,
        KillTree = KillTreeCheck.IsChecked == true,
        Throttle = ThrottleBox.Text,
        DefaultAction = Value<ExitAction>(DefaultActionCombo),
        RestartDelay = RestartDelayBox.Text,
        ExitCodes = [.. ExitCodesPanel.Children.OfType<Grid>().Select(ExitCodeOf)],
        Stdin = StdinBox.Text,
        Stdout = StdoutBox.Text,
        Stderr = StderrBox.Text,
        StdoutDisposition = Value<int>(StdoutDispositionCombo),
        StderrDisposition = Value<int>(StderrDispositionCombo),
        Timestamp = TimestampCheck.IsChecked == true,
        Rotate = RotateCheck.IsChecked == true,
        RotateOnline = Value<int>(RotateOnlineCombo),
        RotateSeconds = RotateSecondsBox.Text,
        RotateBytes = RotateBytesBox.Text,
        Environment = EnvBox.Text,
        EnvironmentExtra = EnvExtraBox.Text,
        Hooks = _hooks.ToDictionary(h => h.Key, h => h.Value.Text),
    };

    private static ExitCodeRow ExitCodeOf(Grid row)
    {
        var (codeBox, combo) = ((TextBox, ComboBox))row.Tag;
        return new ExitCodeRow(codeBox.Text, Value<ExitAction>(combo));
    }

    /// <summary>Lee las casillas a una configuración; si algo no vale, devuelve el texto del error (y en qué pestaña).</summary>
    private (ServiceConfig Config, string? Error) Collect() =>
        Form().Collect(_before, _isNew, WsmContext.Scm.Exists, WsmContext.Elevated);

    private async void OnSave(object sender, RoutedEventArgs e)
    {
        var (config, error) = Collect();
        if (error is not null)
        {
            ErrorText.Text = error;
            PromptWindow.Alert(this, Loc.Get("ErrorTitle"), error);
            return;
        }
        var expanded = EnvironmentBuilder.Expand(config.Application, EnvironmentBuilder.Current());
        if (!Sandbox.IsOn && !File.Exists(expanded)
            && !PromptWindow.Confirm(this, Loc.Get("ConfirmTitle"), Loc.Format("ConfirmAppMissing", expanded), danger: false))
            return;

        var commands = EditorForm.SaveCommands(_before, config, _isNew, Form().PasswordToSend(WsmContext.Elevated));

        SaveButton.IsEnabled = false;
        try
        {
            var ok = await ServiceActions.Run(this, commands, _isNew ? "StatusCreated" : "StatusSaved",
                new ServiceRow(config.Name, config.DisplayName, ServiceState.Unknown, config.Start, config.ObjectName, 0, 0, 0, string.Empty, string.Empty, string.Empty, false));
            if (!ok)
                return;
            if (!_isNew && WsmContext.Scm.Exists(config.Name) && WsmContext.Scm.Status(config.Name).State != ServiceState.Stopped)
                PromptWindow.Alert(this, Loc.Get("SavedTitle"), Loc.Get("SavedRestartHint"));
            Dialogs.Close(this, true);
        }
        finally
        {
            SaveButton.IsEnabled = true;
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Dialogs.Close(this, false);
}
