using System.Globalization;
using SocWsManager.Localization;
using SocWsManager.Model;
using SocWsManager.Scm;
using SocWsManager.Services;

namespace SocWsManager.Tests;

/// <summary>El editor de servicios sin WPF (<see cref="EditorForm"/>): rellenar, leer y validar (RF-34, General §6.8).</summary>
public sealed class EditorFormTests : IDisposable
{
    private readonly string _language = Loc.Language;
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public EditorFormTests()
    {
        Lang.Set("en");
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
    }

    public void Dispose()
    {
        Lang.Set(_language);
        CultureInfo.CurrentCulture = _culture;
    }

    private static readonly Func<string, bool> None = _ => false;

    private static ServiceConfig Full() => new()
    {
        Name = "svc",
        DisplayName = "My service",
        Description = "desc",
        Start = StartType.Demand,
        ObjectName = @".\pepe",
        DependOnService = ["a", "b"],
        DependOnGroup = ["g"],
        Application = @"C:\app\x.exe",
        AppDirectory = @"C:\app",
        AppParameters = "-v",
        AppPriority = PriorityClass.High,
        AppAffinity = "0-1",
        AppNoConsole = true,
        AppStopMethodSkip = StopMethods.Window | StopMethods.Terminate,
        AppStopMethodConsole = 100,
        AppStopMethodWindow = 200,
        AppStopMethodThreads = 300,
        AppKillProcessTree = false,
        AppThrottle = 5000,
        AppExitDefault = ExitAction.Ignore,
        AppExitCodes = new() { [0] = ExitAction.Exit, [3] = ExitAction.Suicide },
        AppRestartDelay = 10,
        AppStdin = "in.txt",
        AppStdout = "out.log",
        AppStderr = "err.log",
        AppStdoutCreationDisposition = 2,
        AppStderrCreationDisposition = 1,
        AppTimestampLog = true,
        AppRotateFiles = true,
        AppRotateOnline = 2,
        AppRotateSeconds = 86400,
        AppRotateBytes = 5_000_000_000,
        AppEnvironment = ["A=1"],
        AppEnvironmentExtra = ["B=2", "C=3"],
        AppEvents = new(StringComparer.OrdinalIgnoreCase) { ["Start/Pre"] = "pre.cmd" },
    };

    [Fact]
    public void Rellenar_y_leer_sin_tocar_nada_da_la_misma_configuracion()
    {
        var before = Full();
        var form = EditorForm.FromConfig(before);
        var (after, error) = form.Collect(before, isNew: false, None, elevated: false);

        Assert.Null(error);
        Assert.Equal(Dump(before), Dump(after));
        Assert.NotSame(before.AppExitCodes, after.AppExitCodes);
    }

    [Fact]
    public void El_formulario_tiene_los_textos_de_la_configuracion()
    {
        var f = EditorForm.FromConfig(Full());
        Assert.Equal("My service", f.DisplayName);
        Assert.Equal(AccountKind.User, f.Account);
        Assert.Equal(@".\pepe", f.AccountName);
        Assert.False(f.Interactive);
        Assert.Equal("a" + Environment.NewLine + "b", f.DependServices);
        Assert.False(f.AllCpus);
        Assert.True(f.StopConsole);
        Assert.False(f.StopWindow);
        Assert.True(f.StopThreads);
        Assert.False(f.StopTerminate);
        Assert.Equal("100", f.StopConsoleMs);
        Assert.Equal("5000000000", f.RotateBytes);
        Assert.Equal([new ExitCodeRow("0", ExitAction.Exit), new ExitCodeRow("3", ExitAction.Suicide)], f.ExitCodes);
        Assert.Equal(HookEvents.All.Count, f.Hooks.Count);
        Assert.Equal("pre.cmd", f.Hooks["Start/Pre"]);
        Assert.Equal(string.Empty, f.Hooks["Stop/Pre"]);
    }

    [Fact]
    public void El_nombre_visible_igual_que_el_nombre_queda_vacio_y_vuelve_a_ser_el_nombre()
    {
        var c = new ServiceConfig { Name = "svc", DisplayName = "svc", Application = "x.exe" };
        var f = EditorForm.FromConfig(c);
        Assert.Equal(string.Empty, f.DisplayName);
        Assert.Equal("svc", f.Collect(c, false, None, false).Config.DisplayName);
    }

    [Theory]
    [InlineData("", AccountKind.LocalSystem)]
    [InlineData(@"NT AUTHORITY\SYSTEM", AccountKind.LocalSystem)]
    [InlineData("LocalService", AccountKind.LocalService)]
    [InlineData(@"NT AUTHORITY\NETWORK SERVICE", AccountKind.NetworkService)]
    [InlineData(@"DOM\ana", AccountKind.User)]
    public void La_cuenta_se_reconoce_por_sus_alias(string objectName, AccountKind kind)
    {
        Assert.Equal(kind, EditorForm.KindOf(objectName));
        var f = EditorForm.FromConfig(new ServiceConfig { Name = "s", ObjectName = objectName, Interactive = true });
        Assert.Equal(kind, f.Account);
        Assert.Equal(kind == AccountKind.User ? objectName : string.Empty, f.AccountName);
        // Interactivo solo con la cuenta del sistema.
        Assert.Equal(kind == AccountKind.LocalSystem, f.Interactive);
        Assert.Equal(kind == AccountKind.LocalSystem, EditorForm.InteractiveAllowed(kind));
    }

    [Theory]
    [InlineData(AccountKind.LocalSystem, Accounts.LocalSystem)]
    [InlineData(AccountKind.LocalService, Accounts.LocalService)]
    [InlineData(AccountKind.NetworkService, Accounts.NetworkService)]
    [InlineData(AccountKind.User, @".\yo")]
    public void La_cuenta_marcada_da_su_nombre(AccountKind kind, string expected)
    {
        var f = Valid();
        f.Account = kind;
        f.AccountName = @"  .\yo  ";
        f.Interactive = true;
        var (c, error) = f.Collect(new ServiceConfig(), true, None, false);
        Assert.Null(error);
        Assert.Equal(expected, c.ObjectName);
        Assert.Equal(kind == AccountKind.LocalSystem, c.Interactive);
    }

    private static EditorForm Valid() => EditorForm.FromConfig(new ServiceConfig { Name = "nuevo", Application = "x.exe" });

    private static string? ErrorOf(Action<EditorForm> change, bool isNew = true, bool elevated = false, Func<string, bool>? exists = null)
    {
        var f = Valid();
        change(f);
        return f.Collect(new ServiceConfig(), isNew, exists ?? None, elevated).Error;
    }

    [Fact]
    public void Un_formulario_valido_no_da_error()
    {
        Assert.Null(ErrorOf(_ => { }));
    }

    [Fact]
    public void El_nombre_se_comprueba_solo_en_un_servicio_nuevo()
    {
        Assert.Equal(Loc.Get("ErrNameRequired"), ErrorOf(f => f.Name = "  "));
        Assert.Equal(Loc.Get("ErrNameInvalid"), ErrorOf(f => f.Name = "a/b"));
        Assert.Equal(Loc.Format("ErrServiceExists", "nuevo"), ErrorOf(_ => { }, exists: n => n == "nuevo"));
        Assert.Null(ErrorOf(f => f.Name = "a/b", isNew: false, exists: _ => true));
    }

    [Fact]
    public void Sin_programa_no_se_guarda_y_las_comillas_se_quitan()
    {
        Assert.Equal(Loc.Get("ErrApplicationRequired"), ErrorOf(f => f.Application = " \"\" "));
        var f = Valid();
        f.Application = "  \"C:\\a b\\x.exe\"  ";
        f.AppDirectory = "\"C:\\a b\"";
        f.Stdout = " \"o.log\" ";
        var c = f.Collect(new ServiceConfig(), true, None, false).Config;
        Assert.Equal(@"C:\a b\x.exe", c.Application);
        Assert.Equal(@"C:\a b", c.AppDirectory);
        Assert.Equal("o.log", c.AppStdout);
    }

    [Fact]
    public void La_cuenta_de_usuario_necesita_nombre_y_las_contraseñas_iguales_si_esta_elevado()
    {
        Assert.Equal(Loc.Get("ErrAccountRequired"), ErrorOf(f => { f.Account = AccountKind.User; f.AccountName = " "; }));
        void Mismatch(EditorForm f)
        {
            f.Account = AccountKind.User;
            f.AccountName = "yo";
            f.Password = "a";
            f.PasswordConfirm = "b";
        }
        Assert.Equal(Loc.Get("PasswordMismatch"), ErrorOf(Mismatch, elevated: true));
        Assert.Null(ErrorOf(Mismatch, elevated: false));   // sin elevar la pide el proceso con UAC
    }

    [Fact]
    public void Los_procesadores_se_validan_si_no_son_todos()
    {
        Assert.Equal(Loc.Format("ErrAffinity", ""), ErrorOf(f => { f.AllCpus = false; f.Affinity = " "; }));
        Assert.Equal(Loc.Format("ErrAffinity", "x"), ErrorOf(f => { f.AllCpus = false; f.Affinity = "x"; }));
        Assert.Null(ErrorOf(f => { f.AllCpus = true; f.Affinity = "x"; }));
        var g = Valid();
        g.AllCpus = true;
        g.Affinity = "0-1";
        Assert.Equal(string.Empty, g.Collect(new ServiceConfig(), true, None, false).Config.AppAffinity);
    }

    [Theory]
    [InlineData("StopConsoleMs", "FieldStopConsole")]
    [InlineData("StopWindowMs", "FieldStopWindow")]
    [InlineData("StopThreadsMs", "FieldStopThreads")]
    [InlineData("Throttle", "FieldThrottle")]
    [InlineData("RestartDelay", "FieldRestartDelay")]
    [InlineData("RotateSeconds", "FieldRotateSeconds")]
    [InlineData("RotateBytes", "FieldRotateBytes")]
    public void Los_numeros_tienen_que_ser_enteros_de_cero_o_mas(string field, string label)
    {
        var property = typeof(EditorForm).GetProperty(field)!;
        foreach (var bad in new[] { "", "abc", "-1", "1.5" })
            Assert.Equal(Loc.Format("ErrNumber", Loc.Get(label)), ErrorOf(f => property.SetValue(f, bad)));
        Assert.Null(ErrorOf(f => property.SetValue(f, " 0 ")));
    }

    [Fact]
    public void Solo_se_dice_el_primer_error()
    {
        var error = ErrorOf(f => { f.Application = ""; f.Throttle = "x"; });
        Assert.Equal(Loc.Get("ErrApplicationRequired"), error);
    }

    [Fact]
    public void Los_codigos_de_salida_tienen_que_ser_numeros_y_no_repetirse()
    {
        Assert.Equal(Loc.Format("ErrExitCode", "x"), ErrorOf(f => f.ExitCodes = [new("x", ExitAction.Exit)]));
        Assert.Equal(Loc.Format("ErrExitCodeRepeated", 2), ErrorOf(f => f.ExitCodes = [new("2", ExitAction.Exit), new(" 2 ", ExitAction.Ignore)]));
        var g = Valid();
        g.ExitCodes = [new("-1", ExitAction.Suicide), new("7", ExitAction.Restart)];
        var c = g.Collect(new ServiceConfig { AppExitCodes = new() { [9] = ExitAction.Exit } }, true, None, false).Config;
        Assert.Equal(new SortedDictionary<int, ExitAction> { [-1] = ExitAction.Suicide, [7] = ExitAction.Restart }, c.AppExitCodes);
    }

    [Fact]
    public void El_entorno_va_por_lineas_y_cada_una_con_nombre_igual_a_valor()
    {
        Assert.Equal(Loc.Format("ErrEnvLine", "MAL"), ErrorOf(f => f.EnvironmentExtra = "A=1\nMAL"));
        var g = Valid();
        g.Environment = "  A=1 \r\n\r\nB=2\n";
        var c = g.Collect(new ServiceConfig(), true, None, false).Config;
        Assert.Equal(["A=1", "B=2"], c.AppEnvironment);
        Assert.Empty(c.AppEnvironmentExtra);
    }

    [Fact]
    public void Dependencias_sin_lineas_vacias_y_grupos_sin_el_mas()
    {
        var f = Valid();
        f.DependServices = "uno\r\n  \r\n dos ";
        f.DependGroups = "+grupo\n+\notro";
        var c = f.Collect(new ServiceConfig(), true, None, false).Config;
        Assert.Equal(["uno", "dos"], c.DependOnService);
        Assert.Equal(["grupo", "otro"], c.DependOnGroup);
    }

    [Fact]
    public void Los_ganchos_vacios_se_quitan()
    {
        var f = Valid();
        f.Hooks["Start/Pre"] = "  ";
        f.Hooks["Exit/Post"] = " fin.cmd ";
        var c = f.Collect(new ServiceConfig { AppEvents = new(StringComparer.OrdinalIgnoreCase) { ["Start/Pre"] = "viejo" } }, true, None, false).Config;
        Assert.Equal(["Exit/Post"], c.AppEvents.Keys);
        Assert.Equal("fin.cmd", c.AppEvents["Exit/Post"]);
    }

    [Fact]
    public void La_contraseña_solo_se_manda_elevado_con_cuenta_de_usuario_y_escrita()
    {
        var f = Valid();
        f.Password = "pw";
        Assert.Null(f.PasswordToSend(elevated: true));    // cuenta del sistema
        f.Account = AccountKind.User;
        Assert.Equal("pw", f.PasswordToSend(elevated: true));
        Assert.Null(f.PasswordToSend(elevated: false));
        f.Password = string.Empty;
        Assert.Null(f.PasswordToSend(elevated: true));
    }

    [Fact]
    public void Guardar_uno_nuevo_lo_instala_y_añade_codigos_y_ganchos()
    {
        var f = Valid();
        f.ExitCodes = [new("5", ExitAction.Exit)];
        f.Hooks["Stop/Pre"] = "s.cmd";
        var (c, _) = f.Collect(new ServiceConfig(), true, None, false);
        var commands = EditorForm.SaveCommands(new ServiceConfig(), c, isNew: true, password: null);
        Assert.Equal(["install", "nuevo", "x.exe"], commands[0]);
        Assert.Contains(commands, x => x.SequenceEqual(["set", "nuevo", "AppExit", "5", "Exit"]));
        Assert.Contains(commands, x => x.SequenceEqual(["set", "nuevo", "AppEvents", "Stop/Pre", "s.cmd"]));
        Assert.DoesNotContain(commands, x => x.Count >= 3 && x[2] == "ObjectName");   // LocalSystem nuevo: no hace falta
    }

    [Fact]
    public void Guardar_con_otra_cuenta_pone_la_cuenta_y_la_contraseña_en_memoria()
    {
        var before = Full();
        var f = EditorForm.FromConfig(before);
        Assert.DoesNotContain(EditorForm.SaveCommands(before, f.Collect(before, false, None, false).Config, false, null),
            x => x.Count >= 3 && x[2] == "ObjectName");

        f.AccountName = @".\otro";
        var (c, _) = f.Collect(before, false, None, true);
        var changed = EditorForm.SaveCommands(before, c, false, null);
        Assert.Contains(changed, x => x.SequenceEqual(["set", "svc", "ObjectName", @".\otro"]));

        // Misma cuenta con contraseña nueva: también se manda, con la contraseña detrás.
        var withPassword = EditorForm.SaveCommands(before, before.Clone(), false, "secreto");
        Assert.Contains(withPassword, x => x.SequenceEqual(["set", "svc", "ObjectName", @".\pepe", "secreto"]));
        // Quita los códigos y ganchos que ya no están.
        var cleared = before.Clone();
        cleared.AppExitCodes.Clear();
        cleared.AppEvents.Clear();
        var removed = EditorForm.SaveCommands(before, cleared, false, null);
        Assert.Contains(removed, x => x.SequenceEqual(["reset", "svc", "AppExit", "3"]));
        Assert.Contains(removed, x => x.SequenceEqual(["reset", "svc", "AppEvents", "Start/Pre"]));
    }

    [Fact]
    public void Lineas_quita_vacias_y_espacios()
    {
        Assert.Equal(["a", "b"], EditorForm.Lines(" a \r\n\n\tb\t\n"));
        Assert.Empty(EditorForm.Lines(string.Empty));
    }

    private static string Dump(ServiceConfig c) => string.Join("|",
        typeof(ServiceConfig).GetProperties().OrderBy(p => p.Name).Select(p => p.Name + "=" + Show(p.GetValue(c))));

    private static string Show(object? v) => v switch
    {
        System.Collections.IDictionary d => string.Join(",", d.Keys.Cast<object>().Select(k => $"{k}:{d[k]}")),
        System.Collections.IEnumerable e and not string => string.Join(",", e.Cast<object>()),
        _ => v?.ToString() ?? "null",
    };
}

/// <summary>El menú del icono y los textos de la lista, sin WPF (RF-31, RF-33).</summary>
public sealed class TrayMenuTests : IDisposable
{
    private readonly string _language = Loc.Language;

    public TrayMenuTests() => Lang.Set("en");

    public void Dispose() => Lang.Set(_language);

    private static ServiceRow Row(string name, ServiceState state, string stdout = "", string stderr = "", bool imported = false, int restarts = 0, string phase = "") =>
        new(name, name.ToUpperInvariant(), state, StartType.Auto, Accounts.LocalSystem, 10, 20, restarts, phase, stdout, stderr, imported);

    [Fact]
    public void Sin_servicios_lo_dice_desactivado_y_deja_nuevo_importar_abrir_y_salir()
    {
        var menu = TrayMenu.Build([]);
        Assert.Equal(Loc.Get("TrayNoServices"), menu[0].Text);
        Assert.False(menu[0].Enabled);
        Assert.True(menu[1].IsSeparator);
        Assert.Equal([TrayCommand.New, TrayCommand.Import, TrayCommand.Open, TrayCommand.None, TrayCommand.Exit], menu.Skip(2).Select(e => e.Command));
        Assert.True(menu[5].IsSeparator);
        Assert.All(menu.Where(e => !e.IsSeparator), e => Assert.NotEmpty(e.Glyph));
    }

    [Fact]
    public void Un_apartado_por_servicio_con_su_estado()
    {
        var menu = TrayMenu.Build([Row("a", ServiceState.Running), Row("b", ServiceState.Stopped)]);
        Assert.Equal(["A", "B"], menu.Take(2).Select(e => e.Text));
        Assert.Equal(Loc.Get("StateRunning"), menu[0].StateText);
        Assert.Equal(Loc.Get("StateStopped"), menu[1].StateText);
        Assert.False(menu[0].IsSeparator);
        Assert.Equal(10, menu[0].Children!.Count);
        Assert.All(menu[0].Children!.Where(e => !e.IsSeparator), e => Assert.Equal("a", e.Row!.Name));
    }

    private static Dictionary<TrayCommand, TrayEntry> Items(ServiceRow row) =>
        TrayMenu.ServiceItems(row).Where(e => !e.IsSeparator).ToDictionary(e => e.Command);

    [Fact]
    public void En_marcha_se_puede_parar_pausar_y_reiniciar_pero_no_arrancar()
    {
        var items = Items(Row("a", ServiceState.Running));
        Assert.False(items[TrayCommand.Start].Enabled);
        Assert.True(items[TrayCommand.Stop].Enabled);
        Assert.True(items[TrayCommand.Stop].Danger);
        Assert.True(items[TrayCommand.Pause].Enabled);
        Assert.False(items.ContainsKey(TrayCommand.Continue));
        Assert.True(items[TrayCommand.Restart].Enabled);
        Assert.True(items[TrayCommand.Remove].Danger);
        Assert.True(items[TrayCommand.Edit].Enabled);
    }

    [Fact]
    public void Parado_solo_se_puede_arrancar()
    {
        var items = Items(Row("a", ServiceState.Stopped));
        Assert.True(items[TrayCommand.Start].Enabled);
        Assert.False(items[TrayCommand.Stop].Enabled);
        Assert.False(items[TrayCommand.Pause].Enabled);
        Assert.False(items[TrayCommand.Restart].Enabled);
    }

    [Fact]
    public void En_pausa_sale_continuar_en_vez_de_pausar()
    {
        var items = Items(Row("a", ServiceState.Paused));
        Assert.True(items[TrayCommand.Continue].Enabled);
        Assert.False(items.ContainsKey(TrayCommand.Pause));
        Assert.Equal(Loc.Get("ActionContinue"), items[TrayCommand.Continue].Text);
    }

    [Fact]
    public void Las_salidas_solo_si_tienen_fichero()
    {
        var none = Items(Row("a", ServiceState.Running));
        Assert.False(none[TrayCommand.Stdout].Enabled);
        Assert.False(none[TrayCommand.Stderr].Enabled);
        var both = Items(Row("a", ServiceState.Running, "o.log", "e.log"));
        Assert.True(both[TrayCommand.Stdout].Enabled);
        Assert.True(both[TrayCommand.Stderr].Enabled);
    }

    [Theory]
    [InlineData(ServiceState.Running, "", "StateRunning")]
    [InlineData(ServiceState.Running, "Throttled", "StateThrottled")]
    [InlineData(ServiceState.Running, "NoApp", "StateNoApp")]
    [InlineData(ServiceState.Stopped, "", "StateStopped")]
    [InlineData(ServiceState.Paused, "", "StatePaused")]
    [InlineData(ServiceState.StartPending, "", "StateStarting")]
    [InlineData(ServiceState.StopPending, "", "StateStopping")]
    [InlineData(ServiceState.PausePending, "", "StatePausing")]
    [InlineData(ServiceState.ContinuePending, "", "StateContinuing")]
    [InlineData(ServiceState.Unknown, "", "StateUnknown")]
    public void Texto_del_estado(ServiceState state, string phase, string key) =>
        Assert.Equal(Loc.Get(key), ServiceTexts.State(state, phase));

    [Theory]
    [InlineData(StartType.Auto, "StartAuto")]
    [InlineData(StartType.DelayedAuto, "StartDelayed")]
    [InlineData(StartType.Demand, "StartDemand")]
    [InlineData(StartType.Disabled, "StartDisabled")]
    public void Texto_del_inicio(StartType start, string key) => Assert.Equal(Loc.Get(key), ServiceTexts.Start(start));

    [Fact]
    public void Texto_de_la_cuenta()
    {
        Assert.Equal(Loc.Get("AccountSystem"), ServiceTexts.Account(""));
        Assert.Equal(Loc.Get("AccountLocalService"), ServiceTexts.Account("LocalService"));
        Assert.Equal(Loc.Get("AccountNetworkService"), ServiceTexts.Account("NetworkService"));
        Assert.Equal(@".\ana", ServiceTexts.Account(@".\ana"));
    }

    [Theory]
    [InlineData(ServiceState.Running, false, "Success")]
    [InlineData(ServiceState.Stopped, false, "Neutral")]
    [InlineData(ServiceState.Stopped, true, "Danger")]
    [InlineData(ServiceState.Paused, false, "Warning")]
    [InlineData(ServiceState.StartPending, true, "Warning")]
    public void Color_del_punto(ServiceState state, bool unexpected, string key) =>
        Assert.Equal(key, ServiceTexts.StateColorKey(state, unexpected));

    [Fact]
    public void Columnas_de_la_lista()
    {
        Assert.Equal("a", ServiceTexts.NameLine(Row("a", ServiceState.Running)));
        Assert.Equal("a · " + Loc.Get("ImportedTag"), ServiceTexts.NameLine(Row("a", ServiceState.Running, imported: true)));
        Assert.Equal("42", ServiceTexts.Pid(42));
        Assert.Equal("—", ServiceTexts.Pid(0));
        Assert.Equal("—", ServiceTexts.Restarts(Row("a", ServiceState.Stopped)));
        Assert.Equal("0", ServiceTexts.Restarts(Row("a", ServiceState.Running)));
        Assert.Equal("3", ServiceTexts.Restarts(Row("a", ServiceState.Stopped, restarts: 3)));
    }

    [Fact]
    public void Aviso_del_icono_y_recortes()
    {
        Assert.Equal(Loc.Format("TrayTip", 2, 1), ServiceTexts.TrayTip([Row("a", ServiceState.Running), Row("b", ServiceState.Stopped)]));
        Assert.Equal("abc", ServiceTexts.Clip("abc", 5));
        Assert.Equal("ab", ServiceTexts.Clip("abc", 2));
        Assert.Equal(127, ServiceTexts.Clip(new string('x', 300), 127).Length);
    }

    [Fact]
    public void Botones_de_la_ventana_segun_la_fila()
    {
        Assert.Equal(new ServiceButtons(false, false, false, false, false, false, false, false), ServiceButtons.For(null));
        Assert.Equal(new ServiceButtons(true, true, false, false, true, true, true, true), ServiceButtons.For(Row("a", ServiceState.Running)));
        Assert.Equal(new ServiceButtons(true, true, true, true, false, false, false, false), ServiceButtons.For(Row("a", ServiceState.Stopped, stderr: "e")));
        Assert.Equal(new ServiceButtons(true, true, true, true, false, true, true, false), ServiceButtons.For(Row("a", ServiceState.Paused, stdout: "o")));
        Assert.Equal(new ServiceButtons(true, true, false, false, false, true, false, false), ServiceButtons.For(Row("a", ServiceState.StartPending)));
    }
}
