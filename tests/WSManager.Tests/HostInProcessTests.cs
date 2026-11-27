using SocWsManager.Cli;
using SocWsManager.Host;
using SocWsManager.Localization;

namespace SocWsManager.Tests;

/// <summary>
/// El host aquí mismo (no como proceso): el manejador de controles del SCM, la consola y los
/// errores de «debug». El servicio de verdad se prueba con tools\prueba-real.ps1 (elevado).
/// </summary>
public sealed unsafe class HostInProcessTests : IDisposable
{
    private readonly string _language = Loc.Language;
    private readonly TextWriter _out = Console.Out;
    private readonly TextWriter _err = Console.Error;
    private readonly StringWriter _console = new();

    public HostInProcessTests()
    {
        Lang.Set("en");
        Console.SetOut(_console);
        Console.SetError(_console);
    }

    public void Dispose()
    {
        Console.SetOut(_out);
        Console.SetError(_err);
        Lang.Set(_language);
    }

    [Theory]
    [InlineData(1u, 0u, 0u)]      // STOP
    [InlineData(2u, 0u, 0u)]      // PAUSE
    [InlineData(3u, 0u, 0u)]      // CONTINUE
    [InlineData(4u, 0u, 0u)]      // INTERROGATE
    [InlineData(5u, 0u, 0u)]      // SHUTDOWN
    [InlineData(0xDu, 0xAu, 0u)]  // POWEREVENT: cambio de energía
    [InlineData(0xDu, 0x12u, 0u)] // POWEREVENT: vuelta de la suspensión
    [InlineData(0xDu, 0x1u, 0u)]  // POWEREVENT: otro, se ignora
    [InlineData(128u, 0u, 0u)]    // rotar
    [InlineData(129u, 0u, 120u)]  // desconocido: ERROR_CALL_NOT_IMPLEMENTED
    public void El_manejador_acepta_los_controles_del_SCM(uint control, uint eventType, uint expected)
    {
        delegate* unmanaged<uint, uint, nint, nint, uint> handler = &ServiceRunner.Handler;
        Assert.Equal(expected, handler(control, eventType, 0, 0));
    }

    [Fact]
    public void Sin_SCM_no_informa_de_nada()
    {
        // Fuera de un servicio no hay a quién informar: no falla.
        ServiceRunner.Report(Scm.ServiceState.Running);
        ServiceRunner.Report(Scm.ServiceState.Stopped, 0, 1066, 3);
    }

    [Fact]
    public void A_mano_sin_argumentos_enseña_la_ayuda_y_version_dice_la_version()
    {
        Assert.Equal(ExitCodes.Ok, Program.Main([]));
        Assert.Contains("sOCServiceHost.exe", _console.ToString());
        Assert.Equal(ExitCodes.Ok, Program.Main(["version"]));
        Assert.Contains(CliRunner.Version(), _console.ToString());
    }

    [Fact]
    public void Debug_sin_servicio_o_con_uno_que_no_existe_falla()
    {
        Assert.Equal(ExitCodes.Error, Program.Main(["debug"]));
        Assert.Contains("debug <service>", _console.ToString());
        using var key = new TestRegistryKey();
        Assert.Equal(ExitCodes.NotFound, Program.Main(["debug", "NoExiste", "--hkcu", key.Path, "--state", Path.GetTempPath()]));
        Assert.Contains(Loc.Format("ErrServiceNotFound", "NoExiste"), _console.ToString());
    }

    [Fact]
    public void La_consola_sin_teclado_no_confirma_ni_da_contraseña()
    {
        if (!Console.IsInputRedirected)
            return;   // con una consola de verdad esperaría al teclado
        var ui = new ConsoleUi();
        Assert.False(ui.Confirm("¿seguro?"));
        Assert.Null(ui.AskPassword("cuenta"));
    }
}
