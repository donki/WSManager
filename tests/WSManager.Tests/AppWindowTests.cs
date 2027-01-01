using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using SocWsManager.App;
using SocWsManager.App.Services;
using SocWsManager.Cli;
using SocWsManager.Localization;
using SocWsManager.Model;
using SocWsManager.Registry;
using SocWsManager.Scm;
using SocWsManager.Services;
using WpfApplication = System.Windows.Application;

namespace SocWsManager.Tests;

/// <summary>
/// La aplicación WPF dentro del banco (General 8.6): un hilo STA con su <see cref="App"/>, en modo
/// aislado (SCM y registro simulados en una carpeta temporal). Las ventanas se crean pero no se
/// enseñan nunca: <see cref="Dialogs"/> contesta a las modales, así que no roban el foco.
/// </summary>
public sealed class WpfFixture : IDisposable
{
    private readonly Thread _thread;

    public Dispatcher Dispatcher { get; private set; } = null!;
    public string Folder { get; } = Path.Combine(Path.GetTempPath(), "wsm-tests", "wpf-" + Guid.NewGuid().ToString("N"));

    /// <summary>Las modales que se han pedido, en orden.</summary>
    public List<Window> Dialogs { get; } = [];

    /// <summary>Con qué resultado se ha cerrado cada modal.</summary>
    public Dictionary<Window, bool?> Results { get; } = [];

    /// <summary>Qué hacer con cada modal (por defecto, cancelarla).</summary>
    public Func<Window, bool?>? OnDialog { get; set; }

    public WpfFixture()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, "settings.txt"), "language=es\nguideShown=1\nlastSeenVersion=" + CliRunner.Version() + "\n");
        Environment.SetEnvironmentVariable(Sandbox.Variable, Folder);
        using var ready = new ManualResetEventSlim();
        Exception? failure = null;
        _thread = new Thread(() =>
        {
            try
            {
                // Los «pack://application:,,,/» tienen que ir a sOCWSManager y no al testhost.
                if (WpfApplication.ResourceAssembly != typeof(App.App).Assembly)
                    typeof(WpfApplication).GetField("_resourceAssembly", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                        .SetValue(null, typeof(App.App).Assembly);
                var app = new App.App();
                app.InitializeComponent();
                Sandbox.Apply();
                WsmContext.Initialize();
                ThemeManager.Apply();
                SocWsManager.App.Services.Dialogs.Show = w =>
                {
                    Dialogs.Add(w);
                    var r = OnDialog?.Invoke(w) ?? false;
                    Results.TryAdd(w, r);
                    return Results[w];
                };
                SocWsManager.App.Services.Dialogs.Close = (w, r) => Results[w] = r;
                Dispatcher = Dispatcher.CurrentDispatcher;
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            ready.Set();
            if (failure is null)
                Dispatcher.Run();
        })
        { IsBackground = true, Name = "WPF de las pruebas" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait();
        if (failure is not null)
            throw new InvalidOperationException("No arranca la aplicación WPF de las pruebas", failure);
    }

    public void Run(Action action) => Dispatcher.Invoke(() =>
    {
        Lang.Set("es");
        Dialogs.Clear();
        Results.Clear();
        OnDialog = null;
        action();
    });

    public void Dispose()
    {
        try { Dispatcher.InvokeShutdown(); } catch (Exception) { }
        _thread.Join(5000);
        Environment.SetEnvironmentVariable(Sandbox.Variable, null);
        try { Directory.Delete(Folder, true); } catch (Exception) { }
    }

    // ------------------------------------------------------------------ utilidades (en el hilo de WPF)

    /// <summary>Deja correr la cola de WPF hasta que se cumpla la condición (las órdenes van en otra tarea).</summary>
    public static void PumpUntil(Func<bool> condition, int timeoutMs = 15000)
    {
        var clock = Stopwatch.StartNew();
        while (!condition() && clock.ElapsedMilliseconds < timeoutMs)
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => frame.Continue = false);
            Dispatcher.PushFrame(frame);
            Thread.Sleep(5);
        }
        Assert.True(condition(), "no termina a tiempo");
    }

    /// <summary>Deja correr lo que haya en la cola.</summary>
    public static void Pump() => PumpUntil(() => true);

    /// <summary>Le da su ventana nativa sin enseñarla: hace falta para ser dueña de otra.</summary>
    public static T WithHandle<T>(T window) where T : Window
    {
        new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
        return window;
    }

    public static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    public static IEnumerable<DependencyObject> All(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var d in All(child))
                yield return d;
    }

    public static T ById<T>(DependencyObject root, string id) where T : DependencyObject =>
        All(root).OfType<T>().First(e => AutomationProperties.GetAutomationId(e) == id);

    public static string Text(DependencyObject root) =>
        string.Join("\n", All(root).OfType<TextBlock>().Select(t => t.Text));

    /// <summary>Contesta a un aviso o confirmación pulsando su botón; a la de contraseña, escribiéndola antes.</summary>
    public static bool? Answer(PromptWindow prompt, bool ok, string? password = null)
    {
        if (password is not null)
            foreach (var box in All(prompt).OfType<RevealPasswordBox>())
                box.Password = password;
        if (!ok)
            return false;
        Click(ById<Button>(prompt, "OkButton"));
        return null;
    }
}

[CollectionDefinition("Wpf")]
public sealed class WpfCollection : ICollectionFixture<WpfFixture>;

/// <summary>Servicios de prueba en el SCM simulado de la aplicación: se crean con la línea de órdenes y se borran.</summary>
internal static class Seed
{
    public static void Service(string name, string? stdout = null)
    {
        var cli = new CliRunner(WsmContext.Cli(new StringWriter(), null));
        Assert.Equal(ExitCodes.Ok, cli.Run(["install", name, @"C:\apps\" + name + ".exe"]));
        if (stdout is not null)
            Assert.Equal(ExitCodes.Ok, cli.Run(["set", name, "AppStdout", stdout]));
        WsmContext.List.Refresh();
    }

    /// <summary>Un servicio del otro gestor; su ejecutable existe (para poder deshacer la importación).</summary>
    public static void Nssm(string name, string folder)
    {
        var exe = Path.Combine(folder, "nssm.exe");
        File.WriteAllText(exe, "falso");
        var r = WsmContext.Registry;
        r.Set(name, Names.ImagePath, RegValue.Expand(exe));
        r.Set(name, "DisplayName", RegValue.Str("Heredado " + name));
        r.Set(name, "Start", RegValue.DWord(3));
        r.Set(name, "Type", RegValue.DWord(16));
        r.Set(name, "ObjectName", RegValue.Str("LocalSystem"));
        r.Set(name + @"\Parameters", "Application", RegValue.Expand(@"C:\srv\" + name + ".exe"));
    }

    public static void RemoveAll()
    {
        var cli = new CliRunner(WsmContext.Cli(new StringWriter(), null));
        foreach (var s in WsmContext.Scm.Enumerate().Select(e => e.Name).ToList())
        {
            if (cli.Run(["remove", s, "confirm"]) != ExitCodes.Ok)
                WsmContext.Scm.Delete(s);
            if (WsmContext.Registry.KeyExists(s))
                WsmContext.Registry.DeleteKeyTree(s);
        }
        WsmContext.List.Refresh();
    }

    public static ServiceRow Row(string name) => WsmContext.List.Rows.Single(r => r.Name == name);
}

[Collection("Wpf")]
public sealed class AppWindowTests(WpfFixture ui) : IDisposable
{
    public void Dispose() => ui.Run(Seed.RemoveAll);

    private static ServiceConfig? Config(string name) => ConfigStore.Read(WsmContext.Registry, name);

    [Fact]
    public void La_ventana_principal_lista_los_servicios_y_activa_los_botones()
    {
        ui.Run(() =>
        {
            var w = new MainWindow();
            Assert.Contains("[SOC_SANDBOX]", w.Title);
            Assert.Equal(Visibility.Collapsed, w.AdminButton.Visibility);   // aislado = elevado
            Assert.Equal(Visibility.Collapsed, w.StartupToggle.Visibility);
            Assert.Equal(Loc.Get("ModeSandbox"), w.ModeText.Text);
            Assert.Equal(Visibility.Visible, w.EmptyPanel.Visibility);

            Seed.Service("uno", stdout: @"C:\logs\uno.log");
            Seed.Service("dos");
            w.ShowRows(WsmContext.List.Rows);
            Assert.Equal(Visibility.Collapsed, w.EmptyPanel.Visibility);
            var views = ((IEnumerable<RowView>)w.ServiceList.ItemsSource).ToList();
            Assert.Equal(["dos", "uno"], views.Select(v => v.Name).Order());
            var uno = views.Single(v => v.Name == "uno");
            Assert.Equal(Loc.Get("StateStopped"), uno.StateText);
            Assert.Equal(Loc.Get("StartAuto"), uno.StartText);
            Assert.Equal(Loc.Get("AccountSystem"), uno.AccountText);
            Assert.Equal("—", uno.Restarts);
            Assert.Equal("uno", uno.NameLine);
            Assert.NotNull(uno.Dot);
            Assert.Equal("uno", uno.DisplayName);
            _ = uno.ServicePid + uno.AppPid;
            Assert.False(w.EditButton.IsEnabled);

            w.ServiceList.SelectedItem = uno;
            Assert.True(w.EditButton.IsEnabled);
            Assert.True(w.StartButton.IsEnabled);
            Assert.True(w.LogsButton.IsEnabled);
            Assert.False(w.StopButton.IsEnabled);

            // La misma lista no se vuelve a pintar; la selección se conserva al refrescar.
            var source = w.ServiceList.ItemsSource;
            w.ShowRows(WsmContext.List.Rows);
            Assert.Same(source, w.ServiceList.ItemsSource);
            w.Close();
        });
    }

    [Fact]
    public void Arrancar_pausar_seguir_reiniciar_rotar_parar_y_borrar_desde_los_botones()
    {
        ui.Run(() =>
        {
            Seed.Service("acc");
            var w = new MainWindow();
            string? status = null;
            ServiceActions.Status += s => status = s;
            void Select()
            {
                WsmContext.List.Refresh();
                w.ShowRows(WsmContext.List.Rows);
                w.ServiceList.SelectedItem = ((IEnumerable<RowView>)w.ServiceList.ItemsSource).Single(v => v.Name == "acc");
            }
            void Press(Button b, ServiceState expected, string statusKey)
            {
                status = null;
                Select();
                WpfFixture.Click(b);
                WpfFixture.PumpUntil(() => status is not null);
                Assert.Equal(Loc.Format(statusKey, "acc"), status);
                Assert.Equal(expected, WsmContext.Scm.Status("acc").State);
            }

            Press(w.StartButton, ServiceState.Running, "StatusStarted");
            Press(w.PauseButton, ServiceState.Paused, "StatusPaused");
            Press(w.StartButton, ServiceState.Running, "StatusContinued");   // en pausa, «arrancar» es seguir
            Press(w.RestartButton, ServiceState.Running, "StatusRestarted");
            Press(w.RotateButton, ServiceState.Running, "StatusRotated");
            Press(w.StopButton, ServiceState.Stopped, "StatusStopped");

            // Borrar pide confirmación: si se cancela no pasa nada.
            Select();
            WpfFixture.Click(w.RemoveButton);
            WpfFixture.Pump();
            Assert.IsType<PromptWindow>(ui.Dialogs.Single());
            Assert.True(WsmContext.Scm.Exists("acc"));
            ui.OnDialog = d => WpfFixture.Answer((PromptWindow)d, ok: true);
            status = null;
            WpfFixture.Click(w.RemoveButton);
            WpfFixture.PumpUntil(() => status is not null);
            Assert.False(WsmContext.Scm.Exists("acc"));
            w.Close();
        });
    }

    [Fact]
    public void Si_la_orden_falla_se_dice_en_un_aviso()
    {
        ui.Run(() =>
        {
            Seed.Service("falla");
            var scm = (SandboxServiceManager)WsmContext.Scm;
            scm.FailWith = 5;
            try
            {
                var task = ServiceActions.Start(null, Seed.Row("falla"));
                WpfFixture.PumpUntil(() => task.IsCompleted);
                var alert = Assert.IsType<PromptWindow>(ui.Dialogs.Single());
                Assert.Equal(Loc.Get("ErrorTitle"), alert.Title);
            }
            finally
            {
                scm.FailWith = null;
            }
        });
    }

    [Fact]
    public void Abrir_la_salida_sin_fichero_o_que_no_existe_lo_dice()
    {
        ui.Run(() =>
        {
            Seed.Service("log", stdout: Path.Combine(ui.Folder, "no-existe.log"));
            var row = Seed.Row("log");
            ServiceActions.OpenLog(null, row, stderr: true);
            Assert.Contains(Loc.Get("NoStderr"), WpfFixture.Text(ui.Dialogs[^1]));
            ServiceActions.OpenLog(null, row, stderr: false);
            Assert.Contains(Loc.Format("LogMissing", Path.Combine(ui.Folder, "no-existe.log")), WpfFixture.Text(ui.Dialogs[^1]));
        });
    }

    // ------------------------------------------------------------------ editor

    [Fact]
    public void Dar_de_alta_con_el_editor()
    {
        ui.Run(() =>
        {
            ui.OnDialog = d =>
            {
                if (d is not ServiceEditorWindow e)
                    return WpfFixture.Answer((PromptWindow)d, ok: true);
                Assert.Equal("alta", e.NameBox.Text);
                Assert.True(e.NameBox.IsEnabled);
                e.AppBox.Text = @"C:\apps\alta.exe";
                e.DisplayNameBox.Text = "Alta de prueba";
                e.AccountLocal.IsChecked = true;
                Assert.False(e.InteractiveCheck.IsEnabled);
                Assert.False(e.UserPanel.IsEnabled);
                e.AllCpusCheck.IsChecked = false;
                Assert.True(e.AffinityBox.IsEnabled);
                e.AffinityBox.Text = "0";
                WpfFixture.Click(e.AddExitCodeButton);
                var row = e.ExitCodesPanel.Children.OfType<Grid>().Single();
                ((TextBox)row.Children[0]).Text = "7";
                e.HooksPanel.Children.OfType<TextBox>().First().Text = "antes.cmd";
                WpfFixture.Click(e.SaveButton);
                WpfFixture.PumpUntil(() => ui.Results.ContainsKey(e));
                return ui.Results[e];
            };
            Assert.True(ServiceEditorWindow.Open(null, null, "alta"));
            var c = Config("alta")!;
            Assert.Equal(@"C:\apps\alta.exe", c.Application);
            Assert.Equal("Alta de prueba", c.DisplayName);
            Assert.Equal(Accounts.LocalService, Accounts.Normalize(c.ObjectName));
            Assert.Equal("0", c.AppAffinity);
            Assert.Equal(ExitAction.Exit, c.AppExitCodes[7]);
            Assert.Equal("antes.cmd", c.AppEvents["Start/Pre"]);
        });
    }

    [Fact]
    public void El_editor_no_guarda_lo_que_no_vale_y_lo_dice()
    {
        ui.Run(() =>
        {
            Seed.Service("existe");
            ui.OnDialog = d =>
            {
                if (d is PromptWindow)
                    return WpfFixture.Answer((PromptWindow)d, ok: true);
                var e = (ServiceEditorWindow)d;
                e.NameBox.Text = "existe";
                e.AppBox.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));
                Assert.Equal(Loc.Format("ErrServiceExists", "existe"), e.ErrorText.Text);
                WpfFixture.Click(e.SaveButton);
                WpfFixture.Pump();
                Assert.False(ui.Results.ContainsKey(e));
                // Dos códigos iguales y quitar uno.
                WpfFixture.Click(e.AddExitCodeButton);
                WpfFixture.Click(e.AddExitCodeButton);
                Assert.Equal(2, e.ExitCodesPanel.Children.Count);
                var remove = e.ExitCodesPanel.Children.OfType<Grid>().First().Children.OfType<Button>().Single();
                WpfFixture.Click(remove);
                Assert.Single(e.ExitCodesPanel.Children);
                WpfFixture.Click(e.CancelButton);
                return ui.Results[e];
            };
            Assert.False(ServiceEditorWindow.Open(null, null, null));
            var alert = ui.Dialogs.OfType<PromptWindow>().Single();
            Assert.Contains(Loc.Format("ErrServiceExists", "existe"), WpfFixture.Text(alert));
        });
    }

    [Fact]
    public void Editar_carga_la_configuracion_y_guarda_los_cambios()
    {
        ui.Run(() =>
        {
            Seed.Service("edit");
            var cli = new CliRunner(WsmContext.Cli(new StringWriter(), null));
            cli.Run(["set", "edit", "AppExit", "3", "Ignore"]);
            cli.Run(["set", "edit", "AppEvents", "Stop/Pre", "parar.cmd"]);
            cli.Run(["set", "edit", "ObjectName", @".\yo", "x"]);
            Assert.True(WsmContext.Scm.Exists("edit"));
            ui.OnDialog = d =>
            {
                if (d is PromptWindow p)
                    return WpfFixture.Answer(p, ok: true);
                var e = (ServiceEditorWindow)d;
                Assert.False(e.NameBox.IsEnabled);
                Assert.Equal(@".\yo", e.AccountBox.Text);
                Assert.True(e.AccountUser.IsChecked);
                Assert.True(e.UserPanel.IsEnabled);
                Assert.Equal(Visibility.Visible, e.PasswordPanel.Visibility);   // aislado = elevado
                Assert.Single(e.ExitCodesPanel.Children);
                // Contraseñas distintas: no se guarda.
                e.PasswordBox.Password = "a";
                e.PasswordConfirmBox.Password = "b";
                WpfFixture.Click(e.SaveButton);
                WpfFixture.Pump();
                Assert.False(ui.Results.ContainsKey(e));
                e.PasswordConfirmBox.Password = "a";
                e.DescriptionBox.Text = "nueva descripción";
                WpfFixture.Click(e.SaveButton);
                WpfFixture.PumpUntil(() => ui.Results.ContainsKey(e));
                return ui.Results[e];
            };
            Assert.True(ServiceEditorWindow.Open(null, "edit", null));
            Assert.Equal("nueva descripción", Config("edit")!.Description);
            Assert.Equal("a", ((SandboxServiceManager)WsmContext.Scm).PasswordsSeen["edit"]);
        });
    }

    [Fact]
    public void Editar_uno_que_no_existe_avisa()
    {
        ui.Run(() =>
        {
            Assert.False(ServiceEditorWindow.Open(null, "fantasma", null));
            Assert.Contains(Loc.Format("ErrServiceNotFound", "fantasma"), WpfFixture.Text(ui.Dialogs.Single()));
        });
    }

    // ------------------------------------------------------------------ diálogos

    [Fact]
    public void Los_avisos_confirman_y_piden_la_contraseña_dos_veces()
    {
        ui.Run(() =>
        {
            var owner = new MainWindow();
            ui.OnDialog = d => WpfFixture.Answer((PromptWindow)d, ok: true);
            PromptWindow.Alert(owner, "t", "aviso");
            Assert.True(PromptWindow.Confirm(null, "t", "¿seguro?", danger: true));
            Assert.True(PromptWindow.Confirm(null, "t", "¿seguro?", danger: false));
            ui.OnDialog = d => WpfFixture.Answer((PromptWindow)d, ok: false);
            Assert.False(PromptWindow.Confirm(null, "t", "¿seguro?", danger: false));

            // Contraseña vacía o distinta: no se acepta y se dice por qué.
            PromptWindow? asked = null;
            ui.OnDialog = d =>
            {
                asked = (PromptWindow)d;
                WpfFixture.Click(WpfFixture.ById<Button>(asked, "OkButton"));
                Assert.Contains(Loc.Get("PasswordEmpty"), WpfFixture.Text(asked));
                var boxes = WpfFixture.All(asked).OfType<RevealPasswordBox>().ToList();
                boxes[0].Password = "uno";
                boxes[1].Password = "dos";
                WpfFixture.Click(WpfFixture.ById<Button>(asked, "OkButton"));
                Assert.Contains(Loc.Get("PasswordMismatch"), WpfFixture.Text(asked));
                // El ojo enseña la contraseña en claro y la vuelve a esconder.
                var eye = WpfFixture.All(boxes[0]).OfType<ToggleButton>().Single();
                var shown = WpfFixture.All(boxes[0]).OfType<TextBox>().Single();
                eye.IsChecked = true;
                Assert.Equal(Visibility.Visible, shown.Visibility);
                Assert.Equal("uno", shown.Text);
                shown.Text = "dos";
                Assert.Equal("dos", boxes[0].Password);
                boxes[0].Focus();
                eye.IsChecked = false;
                Assert.Equal(Visibility.Collapsed, shown.Visibility);
                return WpfFixture.Answer(asked, ok: true);
            };
            Assert.Equal("dos", PromptWindow.AskPassword(null, "t", "cuenta"));
            ui.OnDialog = d => false;
            Assert.Null(PromptWindow.AskPassword(owner, "t", "cuenta"));
            owner.Close();
        });
    }

    [Fact]
    public void La_interfaz_de_la_linea_de_ordenes_usa_las_ventanas()
    {
        ui.Run(() =>
        {
            var wpf = new WpfUi(null);
            ui.OnDialog = d => d is PromptWindow p ? WpfFixture.Answer(p, ok: true, password: "pw") : false;
            Assert.True(wpf.Confirm("¿seguro?"));
            Assert.Equal("pw", wpf.AskPassword("cuenta"));
            Assert.Equal(ExitCodes.Error, wpf.OpenEditor("nuevo", null, [], install: true));
            Assert.IsType<ServiceEditorWindow>(ui.Dialogs[^1]);
            Assert.Equal(ExitCodes.Error, wpf.OpenEditor("fantasma", null, [], install: false));
        });
    }

    [Fact]
    public void Importar_del_otro_gestor_y_deshacer()
    {
        ui.Run(() =>
        {
            Seed.Nssm("Viejo", ui.Folder);
            var w = new ImportWindow();
            w.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            var check = WpfFixture.ById<CheckBox>(w, "Import_Viejo");
            var import = WpfFixture.ById<Button>(w, "ImportSelectedButton");
            Assert.True(check.IsChecked);
            Assert.True(import.IsEnabled);
            check.IsChecked = false;
            Assert.False(import.IsEnabled);
            check.IsChecked = true;

            // Sin confirmar no importa.
            WpfFixture.Click(import);
            WpfFixture.Pump();
            ui.OnDialog = d => WpfFixture.Answer((PromptWindow)d, ok: true);
            WpfFixture.Click(import);
            WpfFixture.PumpUntil(() => WpfFixture.All(w).OfType<Button>().Any(b => AutomationProperties.GetAutomationId(b) == "Undo_Viejo"));
            Assert.DoesNotContain(WpfFixture.All(w).OfType<CheckBox>(), c => AutomationProperties.GetAutomationId(c) == "Import_Viejo");

            var undo = WpfFixture.ById<Button>(w, "Undo_Viejo");
            WpfFixture.Click(undo);
            WpfFixture.PumpUntil(() => WpfFixture.All(w).OfType<CheckBox>().Any(c => AutomationProperties.GetAutomationId(c) == "Import_Viejo"));

            // La importación automática se activa y se desactiva con su casilla.
            var auto = WpfFixture.ById<CheckBox>(w, "AutoImportCheck");
            var restart = WpfFixture.ById<CheckBox>(w, "AutoImportRestartCheck");
            Assert.False(restart.IsEnabled);
            auto.IsChecked = true;
            WpfFixture.PumpUntil(() => restart.IsEnabled);
            restart.IsChecked = true;
            WpfFixture.PumpUntil(() => WsmContext.AutoImportState.RestartRunning);
            auto.IsChecked = false;
            WpfFixture.PumpUntil(() => !restart.IsEnabled);
            WpfFixture.Click(WpfFixture.ById<Button>(w, "CloseButton"));
        });
    }

    [Fact]
    public void La_guia_avanza_retrocede_y_hace_cada_paso()
    {
        ui.Run(() =>
        {
            var w = WpfFixture.WithHandle(new GuideWindow());
            var next = WpfFixture.ById<Button>(w, "GuideNextButton");
            var back = WpfFixture.ById<Button>(w, "GuideBackButton");
            var action = WpfFixture.ById<Button>(w, "GuideActionButton");
            Assert.Contains(Loc.Format("GuideStep", 1, 4), WpfFixture.Text(w));
            Assert.False(back.IsEnabled);
            string? status = null;
            ServiceActions.Status += s => status = s;
            WpfFixture.Click(action);                       // 1: instalar el host
            WpfFixture.PumpUntil(() => status is not null);
            Assert.Contains(Loc.Get("GuideDone"), WpfFixture.Text(w));
            WpfFixture.Click(next);
            WpfFixture.Click(action);                       // 2: arrancar con Windows (aislado: no toca nada)
            WpfFixture.Pump();
            WpfFixture.Click(next);
            Assert.Contains(Loc.Get("GuidePending"), WpfFixture.Text(w));
            WpfFixture.Click(action);                       // 3: primer servicio (el editor)
            WpfFixture.Pump();
            Assert.IsType<ServiceEditorWindow>(ui.Dialogs[^1]);
            WpfFixture.Click(back);
            Assert.Contains(Loc.Format("GuideStep", 2, 4), WpfFixture.Text(w));
            WpfFixture.Click(next);
            WpfFixture.Click(next);
            Assert.Equal(Loc.Get("GuideFinish"), next.ToolTip);
            WpfFixture.Click(action);                       // 4: importar
            WpfFixture.Pump();
            Assert.IsType<ImportWindow>(ui.Dialogs[^1]);
            WpfFixture.Click(next);                         // terminar cierra
        });
    }

    [Fact]
    public void Novedades_y_acerca_de()
    {
        ui.Run(() =>
        {
            WsmContext.Settings.LastSeenVersion = "0";
            var news = new WhatsNewWindow();
            Assert.Equal(CliRunner.Version(), WsmContext.Settings.LastSeenVersion);
            Assert.NotEmpty(WpfFixture.Text(news));
            WpfFixture.Click(WpfFixture.ById<Button>(news, "CloseButton"));

            var about = WpfFixture.WithHandle(new AboutWindow());
            Assert.Equal("v" + CliRunner.Version(), about.VersionLabel.Text);
            WpfFixture.Click(about.NewsButton);
            Assert.IsType<WhatsNewWindow>(ui.Dialogs[^1]);
            WpfFixture.Click(about.Languages["es"]);           // ya está en español: nada
            WpfFixture.Pump();
            Assert.Equal("es", Loc.Language);
            WpfFixture.Click(about.Languages["en"]);           // se cierra y se abre otra ya en inglés
            WpfFixture.PumpUntil(() => ui.Dialogs[^1] is AboutWindow);
            Assert.Equal("en", Loc.Language);
            WpfFixture.Click(((AboutWindow)ui.Dialogs[^1]).CloseButton);
        });
    }

    [Fact]
    public void El_selector_ensena_los_cinco_idiomas()
    {
        ui.Run(() =>
        {
            // Los cinco, en su orden, con su bandera y su nombre; el activo va relleno de marca.
            var picker = new LanguagePicker();
            var buttons = picker.Children.OfType<Button>().ToList();
            Assert.Equal(Loc.Languages, buttons.Select(b => (string)b.Tag));
            Assert.Equal(["Español", "English", "Français", "Italiano", "Português (Brasil)"],
                buttons.Select(b => ((StackPanel)b.Content).Children.OfType<TextBlock>().Single().Text));
            Assert.All(buttons, b => Assert.NotNull(((StackPanel)b.Content).Children.OfType<Image>().Single().Source));
            Assert.Same(picker.FindResource("Primary"), picker["es"].Background);
            Assert.All(buttons.Skip(1), b => Assert.NotSame(picker.FindResource("Primary"), b.Background));
            // Cabe entero en el sitio que tiene en el diálogo (340 menos márgenes): no se corta.
            picker.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Assert.InRange(picker.DesiredSize.Width, 150, 256);
        });
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("it")]
    [InlineData("pt-BR")]
    public void Las_ventanas_se_abren_en_los_idiomas_nuevos(string language)
    {
        ui.Run(() =>
        {
            Loc.Use(language);
            var main = WpfFixture.WithHandle(new MainWindow());
            Assert.Equal(Loc.Table(language)["ActionNew"], AutomationProperties.GetName(main.NewButton));
            main.Close();
            Assert.Contains(Loc.Table(language)["LegalText1"], WpfFixture.Text(new AboutWindow()));
            Assert.Contains(Loc.Table(language)["GuideHostTitle"], WpfFixture.Text(new GuideWindow()));
            Assert.NotEmpty(WpfFixture.Text(new WhatsNewWindow()));
            Loc.Use("es");
        });
    }

    [Fact]
    public void Los_botones_de_la_ventana_abren_sus_ventanas()
    {
        ui.Run(() =>
        {
            var w = WpfFixture.WithHandle(new MainWindow());
            WpfFixture.Click(w.NewButton);
            Assert.IsType<ServiceEditorWindow>(ui.Dialogs[^1]);
            WpfFixture.Click(w.ImportButton);
            Assert.IsType<ImportWindow>(ui.Dialogs[^1]);
            WpfFixture.Click(w.GuideButton);
            Assert.IsType<GuideWindow>(ui.Dialogs[^1]);
            WpfFixture.Click(w.NewsButton);
            Assert.IsType<WhatsNewWindow>(ui.Dialogs[^1]);
            WpfFixture.Click(w.AboutButton);
            Assert.IsType<AboutWindow>(ui.Dialogs[^1]);
            Seed.Service("ed");
            w.ShowRows(WsmContext.List.Rows);
            w.ServiceList.SelectedItem = ((IEnumerable<RowView>)w.ServiceList.ItemsSource).Single();
            WpfFixture.Click(w.EditButton);
            Assert.IsType<ServiceEditorWindow>(ui.Dialogs[^1]);
            // El botón del idioma abre los cinco; cerrarlo sin elegir no cambia nada.
            WpfFixture.Click(w.LanguageButton);
            Assert.IsType<LanguageWindow>(ui.Dialogs[^1]);
            Assert.Equal("es", Loc.Language);
            ui.OnDialog = d => { WpfFixture.Click(WpfFixture.ById<Button>(d, "FrenchButton")); return null; };
            WpfFixture.Click(w.LanguageButton);
            ui.OnDialog = null;
            Assert.Equal("fr", Loc.Language);
            WpfFixture.Click(w.StartupToggle);
            Assert.Equal(Loc.Get(w.StartupToggle.IsChecked == true ? "StartupOn" : "StartupOff"), w.StatusText.Text);
            w.Width = 900;
            w.Height = 600;
            w.Close();
            Assert.Equal(900, WsmContext.Settings.WindowWidth);
        });
    }

    // ------------------------------------------------------------------ bandeja y arranque

    [Fact]
    public void El_menu_del_icono_tiene_un_apartado_por_servicio_y_sus_acciones()
    {
        ui.Run(() =>
        {
            var app = (App.App)WpfApplication.Current;
            var empty = app.BuildTrayMenu();
            Assert.False(((MenuItem)empty.Items[0]).IsEnabled);

            Seed.Service("menu");
            var menu = app.BuildTrayMenu();
            var service = (MenuItem)menu.Items[0];
            Assert.Equal(10, service.Items.Count);
            Assert.IsType<Separator>(service.Items[4]);
            var start = (MenuItem)service.Items[0];
            Assert.True(start.IsEnabled);
            string? status = null;
            ServiceActions.Status += s => status = s;
            start.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            WpfFixture.PumpUntil(() => status is not null);
            Assert.Equal(ServiceState.Running, WsmContext.Scm.Status("menu").State);

            var row = Seed.Row("menu");
            foreach (var command in new[] { TrayCommand.Pause, TrayCommand.Continue, TrayCommand.Restart, TrayCommand.Stop })
            {
                status = null;
                app.Execute(new TrayEntry("x", Command: command, Row: row));
                WpfFixture.PumpUntil(() => status is not null);
            }
            Assert.Equal(ServiceState.Stopped, WsmContext.Scm.Status("menu").State);
            app.Execute(new TrayEntry("x", Command: TrayCommand.Stdout, Row: row));
            app.Execute(new TrayEntry("x", Command: TrayCommand.Stderr, Row: row));
            Assert.Equal(2, ui.Dialogs.OfType<PromptWindow>().Count());
            app.Execute(new TrayEntry("x", Command: TrayCommand.Edit, Row: row));
            Assert.IsType<ServiceEditorWindow>(ui.Dialogs[^1]);
            app.Execute(new TrayEntry("x", Command: TrayCommand.New));
            Assert.IsType<ServiceEditorWindow>(ui.Dialogs[^1]);
            app.Execute(new TrayEntry("x", Command: TrayCommand.Import));
            Assert.IsType<ImportWindow>(ui.Dialogs[^1]);
            app.Execute(new TrayEntry("x", Command: TrayCommand.None));
            ui.OnDialog = d => d is PromptWindow p ? WpfFixture.Answer(p, ok: true) : false;
            app.Execute(new TrayEntry("x", Command: TrayCommand.Remove, Row: row));
            WpfFixture.PumpUntil(() => !WsmContext.Scm.Exists("menu"));
        });
    }

    [Fact]
    public void La_guia_sale_la_primera_vez_y_las_novedades_al_cambiar_de_version()
    {
        ui.Run(() =>
        {
            var app = (App.App)WpfApplication.Current;
            var s = WsmContext.Settings;
            s.GuideShown = false;
            app.ShowFirstRunWindows();
            Assert.IsType<GuideWindow>(ui.Dialogs[^1]);
            Assert.True(s.GuideShown);
            s.LastSeenVersion = "2000.1.1.0";
            app.ShowFirstRunWindows();
            Assert.IsType<WhatsNewWindow>(ui.Dialogs[^1]);
            var count = ui.Dialogs.Count;
            app.ShowFirstRunWindows();
            Assert.Equal(count, ui.Dialogs.Count);
            Loc.Use("en");
            app.OnLanguageChanged();
            Assert.Equal("en", s.Language);
            s.Language = "es";
            app.Refresh();
        });
    }

    [Fact]
    public void Lotes_de_ordenes_aqui_mismo_y_como_proceso_elevado()
    {
        ui.Run(() =>
        {
            var empty = Ops.RunAsync(null, []);
            Assert.True(empty.Result.Ok);
            var failed = Ops.RunAsync(null, [["start", "no-existe"]]);
            WpfFixture.PumpUntil(() => failed.IsCompleted);
            Assert.False(failed.Result.Ok);
            Assert.NotEmpty(failed.Result.Output);

            // El proceso elevado lee el lote de un fichero y deja el resultado en otro.
            var batch = Path.Combine(ui.Folder, "lote.batch");
            var result = Path.Combine(ui.Folder, "lote.result");
            File.WriteAllText(batch, ElevatedBatch.Serialize([["install", "lote", @"C:\a.exe"], ["start", "lote"]]));
            Assert.Equal(0, Ops.RunBatchFile(batch, result));
            Assert.All(ElevatedBatch.ParseResults(File.ReadAllText(result)), r => Assert.Equal(ExitCodes.Ok, r.Code));
            File.WriteAllText(batch, ElevatedBatch.Serialize([["start", "no-existe"]]));
            Assert.Equal(1, Ops.RunBatchFile(batch, result));
        });
    }

    [Fact]
    public void Piezas_de_la_interfaz_tema_textos_y_menu()
    {
        ui.Run(() =>
        {
            Assert.Equal(Loc.Get("AppTitle"), new TExtension("AppTitle").ProvideValue(null!));
            Assert.Equal(string.Empty, new TExtension().Key);
            ThemeManager.Apply();
            Assert.NotNull(WpfApplication.Current.Resources["PageBackground"]);
            ThemeManager.ApplyToWindow(new Window());   // sin ventana nativa: no hace nada
            var clicked = false;
            var item = TrayIcon.Item("t", "\uE710", () => clicked = true, enabled: true, danger: true);
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.True(clicked);
            Assert.NotNull(TrayIcon.Dot(ServiceState.Running, unexpected: false).Foreground);
            Assert.NotNull(TrayIcon.Separator().Style);
            _ = WindowsStartup.IsEnabled();
            WindowsStartup.Set(true);   // aislado: no toca el registro
            WsmContext.RefreshAutoImportState();
            Assert.Equal(Path.Combine(ui.Folder, "state"), WsmContext.StateFolder);
            Assert.True(Sandbox.IsOn);
            Assert.Equal(ui.Folder, Sandbox.Folder);
        });
    }
}

[Collection("Wpf")]
public sealed class AppStartupTests(WpfFixture ui) : IDisposable
{
    public void Dispose() => ui.Run(Seed.RemoveAll);

    [Fact]
    public void Un_error_inesperado_se_apunta_y_se_avisa_una_sola_vez()
    {
        ui.Run(() =>
        {
            var app = (App.App)WpfApplication.Current;
            app.GuardAgainstCrashes();
            app.ShowUnexpectedError();
            var alert = Assert.IsType<PromptWindow>(ui.Dialogs.Single());
            Assert.Equal(Loc.Get("UnexpectedErrorTitle"), alert.Title);
            // Si el propio aviso falla, se apunta y la aplicación sigue.
            ui.OnDialog = _ => throw new InvalidOperationException("aviso roto");
            app.ShowUnexpectedError();
            Assert.Contains("aviso roto", File.ReadAllText(AppLog.FilePath));
        });
    }

    [Fact]
    public void Con_la_importacion_automatica_un_servicio_nuevo_del_otro_gestor_se_importa_ya()
    {
        ui.Run(() =>
        {
            var app = (App.App)WpfApplication.Current;
            Seed.Nssm("Nuevo", ui.Folder);
            var cli = new CliRunner(WsmContext.Cli(new StringWriter(), null));
            Assert.Equal(ExitCodes.Ok, cli.Run(["auto-import", "on"]));
            WsmContext.RefreshAutoImportState();
            WsmContext.List.Refresh();
            Assert.NotEmpty(WsmContext.List.NssmServices);
            var scheduler = (SocWsManager.Import.MemoryScheduler)WsmContext.Scheduler;
            var runs = scheduler.Runs.Count;
            app.RunAutoImportIfNeeded();
            Assert.True(Wait.Until(() => scheduler.Runs.Count > runs));
            app.RunAutoImportIfNeeded();   // como mucho una vez por minuto
            Thread.Sleep(100);
            Assert.Equal(runs + 1, scheduler.Runs.Count);
            Assert.Equal(ExitCodes.Ok, cli.Run(["auto-import", "off"]));
            WsmContext.RefreshAutoImportState();
        });
    }

    [Fact]
    public void El_sondeo_refresca_la_lista_cada_poco()
    {
        ui.Run(() =>
        {
            var app = (App.App)WpfApplication.Current;
            app.StartRefresh();
            Seed.Service("sondeo");
            var main = new MainWindow();
            var mainView = typeof(App.App).GetProperty(nameof(App.App.MainView))!;
            mainView.SetValue(null, main);
            try
            {
                WpfFixture.PumpUntil(() => main.ServiceList.Items.Count == 1, 5000);
            }
            finally
            {
                mainView.SetValue(null, null);
                main.Close();
            }
        });
    }

    [Fact]
    public void Tema_claro_y_oscuro()
    {
        ui.Run(() =>
        {
            var r = WpfApplication.Current.Resources;
            ThemeManager.Apply(true);
            Assert.True(ThemeManager.IsDark);
            var dark = ((System.Windows.Media.SolidColorBrush)r["PageBackground"]).Color;
            ThemeManager.Apply(false);
            Assert.False(ThemeManager.IsDark);
            Assert.NotEqual(dark, ((System.Windows.Media.SolidColorBrush)r["PageBackground"]).Color);
            var w = WpfFixture.WithHandle(new Window());
            ThemeManager.ApplyToWindow(w);
            ThemeManager.Apply();
            w.Close();
        });
    }

    [Fact]
    public void Teclado_y_doble_clic_en_la_lista()
    {
        ui.Run(() =>
        {
            Seed.Service("tecla");
            var w = WpfFixture.WithHandle(new MainWindow());
            w.ShowRows(WsmContext.List.Rows);
            w.ServiceList.SelectedItem = ((IEnumerable<RowView>)w.ServiceList.ItemsSource).Single();
            var source = System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(w).Handle);
            void Key(System.Windows.Input.Key key) => w.ServiceList.RaiseEvent(
                new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent });
            Key(System.Windows.Input.Key.Enter);
            Assert.IsType<ServiceEditorWindow>(ui.Dialogs[^1]);
            Key(System.Windows.Input.Key.Delete);
            Assert.IsType<PromptWindow>(ui.Dialogs[^1]);
            var count = ui.Dialogs.Count;
            Key(System.Windows.Input.Key.A);
            Assert.Equal(count, ui.Dialogs.Count);
            w.ServiceList.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
            { RoutedEvent = Control.MouseDoubleClickEvent });
            Assert.Equal(count + 1, ui.Dialogs.Count);
            Assert.IsType<ServiceEditorWindow>(ui.Dialogs[^1]);
            w.Close();
        });
    }
}
