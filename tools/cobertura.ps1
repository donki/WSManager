<#
  Cobertura de toda la aplicación (constitución General 8.6): solo líneas ejecutables, con la medida
  común de Mobile/Shared/cobertura-app.py.

  El banco (tests/WSManager.Tests) se mide con coverlet.console, no con el colector: así cuentan
  también los procesos que lanzan las pruebas (sOCServiceHost.exe en modo «debug» y el programa de
  prueba), que el colector no ve. Con -Interfaz se miden además las pruebas de FlaUI sobre
  sOCWSManager.exe; esas sacan ventanas: solo con el equipo libre.

  Con -Real (PowerShell COMO ADMINISTRADOR): primero la prueba real tal cual (tools\prueba-real.ps1,
  con el host NativeAOT instalado en Archivos de programa) y después las mismas pruebas de
  integración otra vez, medidas: los servicios de prueba ejecutan el host Debug instrumentado
  (SOC_WSM_SERVICE_HOST), así cuentan el SCM, el derecho de iniciar sesión como servicio y el
  ServiceRunner, que solo corren con servicios de verdad. Los servicios sOCWSManagerTest_* se borran
  al acabar pase lo que pase.

  Uso:  .\tools\cobertura.ps1 [-Interfaz] [-Real]
#>
param([switch]$Interfaz, [switch]$Real)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if ($Real) {
    $admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if (-not $admin) { throw 'Con -Real hace falta una PowerShell como administrador.' }
    & (Join-Path $PSScriptRoot 'prueba-real.ps1')   # compila, instala el host y lanza si algo falla
}
Push-Location $root
try {
    $out = Join-Path $root 'cobertura'
    New-Item -ItemType Directory -Force $out | Out-Null
    dotnet tool restore | Out-Null
    dotnet build WSManager.slnx -m:1 -nodeReuse:false -p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) { throw 'no compila' }

    $bin = 'bin\Debug\net10.0-windows'
    $bench = Join-Path $out 'banco.cobertura.xml'
    dotnet coverlet "tests\WSManager.Tests\$bin\WSManager.Tests.dll" --target dotnet `
        --targetargs "test tests\WSManager.Tests --no-build" `
        --include-directory "src\WSManager.Host\$bin" --include-directory "tests\WSManager.TestApp\$bin" `
        --exclude '[WSManager.Tests]*' --format cobertura --output $bench
    if ($LASTEXITCODE -ne 0) { throw 'el banco falla' }
    $reports = @('--report', $bench, '--defines', '')

    if ($Interfaz) {
        $ui = Join-Path $out 'interfaz.cobertura.xml'
        dotnet coverlet "tests\WSManager.UITests\$bin\WSManager.UITests.dll" --target dotnet `
            --targetargs "test tests\WSManager.UITests --no-build" `
            --include-directory "src\WSManager.App\$bin" `
            --exclude '[WSManager.UITests]*' --exclude '[FlaUI*]*' --format cobertura --output $ui
        $reports += @('--report', $ui, '--defines', '')
    }

    if ($Real) {
        $real = Join-Path $out 'real.cobertura.xml'
        $env:SOC_WSM_INTEGRATION = '1'
        $env:SOC_WSM_SERVICE_HOST = Join-Path $root "src\WSManager.Host\$bin\sOCServiceHost.exe"
        try {
            dotnet coverlet "tests\WSManager.Tests\$bin\WSManager.Tests.dll" --target dotnet `
                --targetargs "test tests\WSManager.Tests --no-build --filter FullyQualifiedName~IntegrationTests" `
                --include-directory "src\WSManager.Host\$bin" --include-directory "tests\WSManager.TestApp\$bin" `
                --exclude '[WSManager.Tests]*' --format cobertura --output $real
            $codigo = $LASTEXITCODE
        }
        finally {
            Remove-Item Env:\SOC_WSM_INTEGRATION, Env:\SOC_WSM_SERVICE_HOST -ErrorAction SilentlyContinue
            foreach ($s in Get-Service -Name 'sOCWSManagerTest_*' -ErrorAction SilentlyContinue) {
                Write-Warning "Quedaba $($s.Name): se borra."
                if ($s.Status -ne 'Stopped') { Stop-Service $s.Name -Force -ErrorAction SilentlyContinue }
                sc.exe delete $s.Name | Out-Null
            }
        }
        if ($codigo -ne 0) { throw 'la prueba real medida falla' }
        $reports += @('--report', $real, '--defines', '')
    }

    dotnet tool run reportgenerator "-reports:$bench" "-targetdir:$out" -reporttypes:TextSummary | Out-Null
    python (Join-Path $root '..\..\Mobile\Shared\cobertura-app.py') --app $root @reports
}
finally {
    Pop-Location
}
