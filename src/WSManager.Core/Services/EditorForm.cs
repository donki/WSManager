using System.Globalization;
using SocWsManager.Cli;
using SocWsManager.Localization;
using SocWsManager.Model;
using SocWsManager.Supervision;

namespace SocWsManager.Services;

/// <summary>Qué cuenta está marcada en el editor.</summary>
public enum AccountKind
{
    LocalSystem,
    LocalService,
    NetworkService,
    User,
}

/// <summary>Una fila de «códigos de salida» del editor: el texto tal cual y la acción elegida.</summary>
public sealed record ExitCodeRow(string Code, ExitAction Action);

/// <summary>
/// Lo que hay escrito en el editor de un servicio (RF-34), sin WPF: las casillas como texto, las
/// marcas como booleanos y los desplegables como su valor. <see cref="FromConfig"/> rellena el
/// formulario a partir de una configuración y <see cref="Collect"/> lo lee de vuelta validándolo
/// (General §6.8): si algo no vale, devuelve el texto del primer error.
/// </summary>
public sealed class EditorForm
{
    public string Name { get; set; } = string.Empty;
    public string Application { get; set; } = string.Empty;
    public string AppDirectory { get; set; } = string.Empty;
    public string AppParameters { get; set; } = string.Empty;

    /// <summary>Vacío si es igual que el nombre.</summary>
    public string DisplayName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public StartType Start { get; set; } = StartType.Auto;

    public AccountKind Account { get; set; } = AccountKind.LocalSystem;

    /// <summary>La cuenta escrita (solo con <see cref="AccountKind.User"/>).</summary>
    public string AccountName { get; set; } = string.Empty;
    public bool Interactive { get; set; }
    public string Password { get; set; } = string.Empty;
    public string PasswordConfirm { get; set; } = string.Empty;

    /// <summary>Uno por línea.</summary>
    public string DependServices { get; set; } = string.Empty;

    /// <summary>Uno por línea (con o sin «+»).</summary>
    public string DependGroups { get; set; } = string.Empty;

    public PriorityClass Priority { get; set; } = PriorityClass.Normal;
    public bool AllCpus { get; set; } = true;
    public string Affinity { get; set; } = string.Empty;
    public bool NoConsole { get; set; }

    public bool StopConsole { get; set; } = true;
    public bool StopWindow { get; set; } = true;
    public bool StopThreads { get; set; } = true;
    public bool StopTerminate { get; set; } = true;
    public string StopConsoleMs { get; set; } = string.Empty;
    public string StopWindowMs { get; set; } = string.Empty;
    public string StopThreadsMs { get; set; } = string.Empty;
    public bool KillTree { get; set; } = true;

    public string Throttle { get; set; } = string.Empty;
    public ExitAction DefaultAction { get; set; } = ExitAction.Restart;
    public string RestartDelay { get; set; } = string.Empty;
    public List<ExitCodeRow> ExitCodes { get; set; } = [];

    public string Stdin { get; set; } = string.Empty;
    public string Stdout { get; set; } = string.Empty;
    public string Stderr { get; set; } = string.Empty;
    public int StdoutDisposition { get; set; } = ServiceConfig.DefaultDisposition;
    public int StderrDisposition { get; set; } = ServiceConfig.DefaultDisposition;
    public bool Timestamp { get; set; }

    public bool Rotate { get; set; }
    public int RotateOnline { get; set; }
    public string RotateSeconds { get; set; } = string.Empty;
    public string RotateBytes { get; set; } = string.Empty;

    /// <summary>Una variable por línea.</summary>
    public string Environment { get; set; } = string.Empty;
    public string EnvironmentExtra { get; set; } = string.Empty;

    /// <summary>Gancho (<c>Start/Pre</c>…) → orden; los que no están, vacíos.</summary>
    public Dictionary<string, string> Hooks { get; set; } = [];

    /// <summary>Solo la cuenta del sistema puede interactuar con el escritorio.</summary>
    public static bool InteractiveAllowed(AccountKind account) => account == AccountKind.LocalSystem;

    public static AccountKind KindOf(string? objectName) => Accounts.Normalize(objectName) switch
    {
        Accounts.LocalSystem => AccountKind.LocalSystem,
        Accounts.LocalService => AccountKind.LocalService,
        Accounts.NetworkService => AccountKind.NetworkService,
        _ => AccountKind.User,
    };

    private static string N(long n) => n.ToString(CultureInfo.CurrentCulture);

    /// <summary>El formulario con lo que tiene <paramref name="c"/>.</summary>
    public static EditorForm FromConfig(ServiceConfig c)
    {
        var account = KindOf(c.ObjectName);
        return new EditorForm
        {
            Name = c.Name,
            Application = c.Application,
            AppDirectory = c.AppDirectory,
            AppParameters = c.AppParameters,
            DisplayName = c.DisplayName == c.Name ? string.Empty : c.DisplayName,
            Description = c.Description,
            Start = c.Start,
            Account = account,
            AccountName = account == AccountKind.User ? Accounts.Normalize(c.ObjectName) : string.Empty,
            Interactive = c.Interactive && InteractiveAllowed(account),
            DependServices = string.Join(System.Environment.NewLine, c.DependOnService),
            DependGroups = string.Join(System.Environment.NewLine, c.DependOnGroup),
            Priority = c.AppPriority,
            AllCpus = c.AppAffinity.Length == 0,
            Affinity = c.AppAffinity,
            NoConsole = c.AppNoConsole,
            StopConsole = !c.AppStopMethodSkip.HasFlag(StopMethods.Console),
            StopWindow = !c.AppStopMethodSkip.HasFlag(StopMethods.Window),
            StopThreads = !c.AppStopMethodSkip.HasFlag(StopMethods.Threads),
            StopTerminate = !c.AppStopMethodSkip.HasFlag(StopMethods.Terminate),
            StopConsoleMs = N(c.AppStopMethodConsole),
            StopWindowMs = N(c.AppStopMethodWindow),
            StopThreadsMs = N(c.AppStopMethodThreads),
            KillTree = c.AppKillProcessTree,
            Throttle = N(c.AppThrottle),
            DefaultAction = c.AppExitDefault,
            RestartDelay = N(c.AppRestartDelay),
            ExitCodes = [.. c.AppExitCodes.Select(kv => new ExitCodeRow(kv.Key.ToString(CultureInfo.InvariantCulture), kv.Value))],
            Stdin = c.AppStdin,
            Stdout = c.AppStdout,
            Stderr = c.AppStderr,
            StdoutDisposition = c.AppStdoutCreationDisposition,
            StderrDisposition = c.AppStderrCreationDisposition,
            Timestamp = c.AppTimestampLog,
            Rotate = c.AppRotateFiles,
            RotateOnline = c.AppRotateOnline,
            RotateSeconds = N(c.AppRotateSeconds),
            RotateBytes = N(c.AppRotateBytes),
            Environment = string.Join(System.Environment.NewLine, c.AppEnvironment),
            EnvironmentExtra = string.Join(System.Environment.NewLine, c.AppEnvironmentExtra),
            Hooks = HookEvents.All.ToDictionary(h => h, h => c.AppEvents.TryGetValue(h, out var cmd) ? cmd : string.Empty),
        };
    }

    private static bool Number(string text, out int value) =>
        int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out value) && value >= 0;

    /// <summary>Las líneas no vacías, sin espacios a los lados.</summary>
    public static List<string> Lines(string text) =>
        [.. text.Split(["\r\n", "\n"], StringSplitOptions.None).Select(l => l.Trim()).Where(l => l.Length > 0)];

    /// <summary>
    /// Lee el formulario sobre una copia de <paramref name="before"/>. Con <paramref name="isNew"/> se
    /// comprueba el nombre y que no exista (<paramref name="exists"/>); con <paramref name="elevated"/>
    /// y una cuenta de usuario, que las contraseñas coincidan. Devuelve el primer error, si lo hay.
    /// </summary>
    public (ServiceConfig Config, string? Error) Collect(ServiceConfig before, bool isNew, Func<string, bool> exists, bool elevated)
    {
        var c = before.Clone();
        string? error = null;
        void Fail(string key, params object[] args) => error ??= Loc.Format(key, args);

        c.Name = Name.Trim();
        if (isNew)
        {
            if (CliRunner.ValidateName(c.Name) is { } bad)
                Fail(bad);
            else if (exists(c.Name))
                Fail("ErrServiceExists", c.Name);
        }
        c.Application = Application.Trim().Trim('"');
        if (c.Application.Length == 0)
            Fail("ErrApplicationRequired");
        c.AppDirectory = AppDirectory.Trim().Trim('"');
        c.AppParameters = AppParameters.Trim();

        c.DisplayName = DisplayName.Trim().Length > 0 ? DisplayName.Trim() : c.Name;
        c.Description = Description.Trim();
        c.Start = Start;

        c.ObjectName = Account switch
        {
            AccountKind.LocalSystem => Accounts.LocalSystem,
            AccountKind.LocalService => Accounts.LocalService,
            AccountKind.NetworkService => Accounts.NetworkService,
            _ => AccountName.Trim(),
        };
        if (Account == AccountKind.User && c.ObjectName.Length == 0)
            Fail("ErrAccountRequired");
        c.Interactive = Account == AccountKind.LocalSystem && Interactive;
        if (elevated && Account == AccountKind.User && Password != PasswordConfirm)
            Fail("PasswordMismatch");

        c.DependOnService = Lines(DependServices);
        c.DependOnGroup = [.. Lines(DependGroups).Select(g => g.TrimStart('+')).Where(g => g.Length > 0)];

        c.AppPriority = Priority;
        c.AppAffinity = AllCpus ? string.Empty : Affinity.Trim();
        if (!AllCpus && (c.AppAffinity.Length == 0 || !Supervision.Affinity.IsValid(c.AppAffinity)))
            Fail("ErrAffinity", c.AppAffinity);
        c.AppNoConsole = NoConsole;

        c.AppStopMethodSkip = (StopConsole ? 0 : StopMethods.Console)
            | (StopWindow ? 0 : StopMethods.Window)
            | (StopThreads ? 0 : StopMethods.Threads)
            | (StopTerminate ? 0 : StopMethods.Terminate);
        if (Number(StopConsoleMs, out var console)) c.AppStopMethodConsole = console; else Fail("ErrNumber", Loc.Get("FieldStopConsole"));
        if (Number(StopWindowMs, out var window)) c.AppStopMethodWindow = window; else Fail("ErrNumber", Loc.Get("FieldStopWindow"));
        if (Number(StopThreadsMs, out var threads)) c.AppStopMethodThreads = threads; else Fail("ErrNumber", Loc.Get("FieldStopThreads"));
        c.AppKillProcessTree = KillTree;

        if (Number(Throttle, out var throttle)) c.AppThrottle = throttle; else Fail("ErrNumber", Loc.Get("FieldThrottle"));
        c.AppExitDefault = DefaultAction;
        if (Number(RestartDelay, out var delay)) c.AppRestartDelay = delay; else Fail("ErrNumber", Loc.Get("FieldRestartDelay"));
        c.AppExitCodes.Clear();
        foreach (var row in ExitCodes)
        {
            if (!int.TryParse(row.Code.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var code))
                Fail("ErrExitCode", row.Code);
            else if (!c.AppExitCodes.TryAdd(code, row.Action))
                Fail("ErrExitCodeRepeated", code);
        }

        c.AppStdin = Stdin.Trim().Trim('"');
        c.AppStdout = Stdout.Trim().Trim('"');
        c.AppStderr = Stderr.Trim().Trim('"');
        c.AppStdoutCreationDisposition = StdoutDisposition;
        c.AppStderrCreationDisposition = StderrDisposition;
        c.AppTimestampLog = Timestamp;

        c.AppRotateFiles = Rotate;
        c.AppRotateOnline = RotateOnline;
        if (Number(RotateSeconds, out var seconds)) c.AppRotateSeconds = seconds; else Fail("ErrNumber", Loc.Get("FieldRotateSeconds"));
        if (long.TryParse(RotateBytes.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var bytes) && bytes >= 0) c.AppRotateBytes = bytes;
        else Fail("ErrNumber", Loc.Get("FieldRotateBytes"));

        c.AppEnvironment = Lines(Environment);
        c.AppEnvironmentExtra = Lines(EnvironmentExtra);
        foreach (var line in c.AppEnvironment.Concat(c.AppEnvironmentExtra))
            if (EnvironmentBuilder.Split(line) is null)
                Fail("ErrEnvLine", line);
        c.AppEvents.Clear();
        foreach (var (hook, text) in Hooks)
            if (text.Trim().Length > 0)
                c.AppEvents[hook] = text.Trim();
        return (c, error);
    }

    /// <summary>La contraseña que se manda con la orden: solo elevado, con cuenta de usuario y escrita.</summary>
    public string? PasswordToSend(bool elevated) =>
        elevated && Account == AccountKind.User && Password.Length > 0 ? Password : null;

    /// <summary>
    /// Las órdenes de guardar (alta o cambios, códigos de salida y ganchos). Si hay contraseña, va
    /// en memoria detrás de <c>set … ObjectName</c> (nunca a un fichero).
    /// </summary>
    public static List<List<string>> SaveCommands(ServiceConfig before, ServiceConfig config, bool isNew, string? password)
    {
        var accountChanged = !string.Equals(Accounts.Normalize(before.ObjectName), Accounts.Normalize(config.ObjectName), StringComparison.OrdinalIgnoreCase)
            || password is not null;
        var commands = Operations.Save(config, isNew, accountChanged);
        commands.AddRange(Operations.SaveExitCodesAndHooks(isNew ? new ServiceConfig { Name = config.Name } : before, config));
        if (password is not null)
        {
            var objectName = commands.FindIndex(c => c.Count >= 3 && c[0] == "set" && c[2] == "ObjectName");
            if (objectName >= 0)
                commands[objectName].Add(password);
        }
        return commands;
    }
}
