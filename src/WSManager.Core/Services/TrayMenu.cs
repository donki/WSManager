using SocWsManager.Localization;
using SocWsManager.Model;
using SocWsManager.Scm;

namespace SocWsManager.Services;

/// <summary>Los textos de la interfaz para un servicio: estado, inicio, cuenta y columnas de la lista.</summary>
public static class ServiceTexts
{
    public static string State(ServiceState state, string phase) => state switch
    {
        ServiceState.Running when phase == "Throttled" => Loc.Get("StateThrottled"),
        ServiceState.Running when phase == "NoApp" => Loc.Get("StateNoApp"),
        ServiceState.Running => Loc.Get("StateRunning"),
        ServiceState.Stopped => Loc.Get("StateStopped"),
        ServiceState.Paused => Loc.Get("StatePaused"),
        ServiceState.StartPending => Loc.Get("StateStarting"),
        ServiceState.StopPending => Loc.Get("StateStopping"),
        ServiceState.PausePending => Loc.Get("StatePausing"),
        ServiceState.ContinuePending => Loc.Get("StateContinuing"),
        _ => Loc.Get("StateUnknown"),
    };

    public static string Start(StartType start) => start switch
    {
        StartType.DelayedAuto => Loc.Get("StartDelayed"),
        StartType.Demand => Loc.Get("StartDemand"),
        StartType.Disabled => Loc.Get("StartDisabled"),
        _ => Loc.Get("StartAuto"),
    };

    public static string Account(string account) => Accounts.Normalize(account) switch
    {
        Accounts.LocalSystem => Loc.Get("AccountSystem"),
        Accounts.LocalService => Loc.Get("AccountLocalService"),
        Accounts.NetworkService => Loc.Get("AccountNetworkService"),
        var other => other,
    };

    /// <summary>Recurso del color del punto de estado: verde en marcha, rojo si se paró sin pedirlo, gris parado, ámbar lo demás.</summary>
    public static string StateColorKey(ServiceState state, bool unexpected) => state switch
    {
        ServiceState.Running => "Success",
        ServiceState.Stopped => unexpected ? "Danger" : "Neutral",
        _ => "Warning",
    };

    public static string NameLine(ServiceRow row) => row.Imported ? row.Name + " · " + Loc.Get("ImportedTag") : row.Name;

    public static string Pid(int pid) => pid > 0 ? pid.ToString() : "—";

    public static string Restarts(ServiceRow row) => row.State == ServiceState.Stopped && row.Restarts == 0 ? "—" : row.Restarts.ToString();

    /// <summary>Lo que se ve al pasar el ratón por el icono: cuántos servicios y cuántos en marcha.</summary>
    public static string TrayTip(IReadOnlyList<ServiceRow> rows) =>
        Loc.Format("TrayTip", rows.Count, rows.Count(r => r.State == ServiceState.Running));

    /// <summary>Corta un texto al largo que admite Shell_NotifyIcon.</summary>
    public static string Clip(string text, int max) => text.Length > max ? text[..max] : text;
}

/// <summary>Qué botones de la ventana principal están activos con la fila elegida (o ninguna).</summary>
public sealed record ServiceButtons(bool Edit, bool Remove, bool Logs, bool Start, bool Pause, bool Stop, bool Restart, bool Rotate)
{
    public static ServiceButtons For(ServiceRow? row)
    {
        var state = row?.State;
        return new ServiceButtons(
            Edit: row is not null,
            Remove: row is not null,
            Logs: row is not null && (row.Stdout.Length > 0 || row.Stderr.Length > 0),
            Start: state is ServiceState.Stopped or ServiceState.Paused,
            Pause: state == ServiceState.Running,
            Stop: state is not null and not ServiceState.Stopped,
            Restart: state is ServiceState.Running or ServiceState.Paused,
            Rotate: state == ServiceState.Running);
    }
}

/// <summary>Lo que hace un elemento del menú del icono.</summary>
public enum TrayCommand
{
    None,
    Start,
    Stop,
    Pause,
    Continue,
    Restart,
    Edit,
    Stdout,
    Stderr,
    Remove,
    New,
    Import,
    Open,
    Exit,
}

/// <summary>
/// Un elemento del menú del icono: un separador, una acción (texto, glifo de Segoe Fluent Icons,
/// activo, en rojo) o un servicio con su estado y su submenú.
/// </summary>
public sealed record TrayEntry(
    string Text,
    string Glyph = "",
    TrayCommand Command = TrayCommand.None,
    bool Enabled = true,
    bool Danger = false,
    ServiceRow? Row = null,
    string StateText = "",
    IReadOnlyList<TrayEntry>? Children = null)
{
    public bool IsSeparator => Text.Length == 0 && Children is null;

    public static TrayEntry Separator { get; } = new(string.Empty);
}

/// <summary>
/// El menú del icono junto al reloj (RF-31), sin WPF: un apartado por servicio con su estado y
/// sus acciones según el estado, y al final nuevo, importar, abrir y salir.
/// </summary>
public static class TrayMenu
{
    public static IReadOnlyList<TrayEntry> Build(IReadOnlyList<ServiceRow> rows)
    {
        var menu = new List<TrayEntry>();
        if (rows.Count == 0)
            menu.Add(new TrayEntry(Loc.Get("TrayNoServices"), "", Enabled: false));
        foreach (var row in rows)
            menu.Add(new TrayEntry(row.DisplayName, Row: row, StateText: ServiceTexts.State(row.State, row.Phase), Children: ServiceItems(row)));
        menu.Add(TrayEntry.Separator);
        menu.Add(new TrayEntry(Loc.Get("ActionNew"), "", TrayCommand.New));
        menu.Add(new TrayEntry(Loc.Get("ActionImport"), "", TrayCommand.Import));
        menu.Add(new TrayEntry(Loc.Get("TrayOpen"), "", TrayCommand.Open));
        menu.Add(TrayEntry.Separator);
        menu.Add(new TrayEntry(Loc.Get("TrayExit"), "", TrayCommand.Exit));
        return menu;
    }

    /// <summary>El submenú de un servicio.</summary>
    public static IReadOnlyList<TrayEntry> ServiceItems(ServiceRow row)
    {
        var running = row.State == ServiceState.Running;
        var stopped = row.State == ServiceState.Stopped;
        var paused = row.State == ServiceState.Paused;
        return
        [
            new(Loc.Get("ActionStart"), "", TrayCommand.Start, stopped, Row: row),
            new(Loc.Get("ActionStop"), "", TrayCommand.Stop, !stopped, Danger: true, Row: row),
            paused
                ? new(Loc.Get("ActionContinue"), "", TrayCommand.Continue, Row: row)
                : new(Loc.Get("ActionPause"), "", TrayCommand.Pause, running, Row: row),
            new(Loc.Get("ActionRestart"), "", TrayCommand.Restart, !stopped, Row: row),
            TrayEntry.Separator,
            new(Loc.Get("ActionEdit"), "", TrayCommand.Edit, Row: row),
            new(Loc.Get("ActionStdout"), "", TrayCommand.Stdout, row.Stdout.Length > 0, Row: row),
            new(Loc.Get("ActionStderr"), "", TrayCommand.Stderr, row.Stderr.Length > 0, Row: row),
            TrayEntry.Separator,
            new(Loc.Get("ActionRemove"), "", TrayCommand.Remove, Danger: true, Row: row),
        ];
    }
}
