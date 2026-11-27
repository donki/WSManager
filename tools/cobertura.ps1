<#
  Cobertura de toda la aplicación (constitución General 8.6): solo líneas ejecutables, con la medida
  común de Mobile/Shared/cobertura-app.py.

  El banco (tests/WSManager.Tests) se mide con coverlet.console, no con el colector: así cuentan
  también los procesos que lanzan las pruebas (sOCServiceHost.exe en modo «debug» y el programa de
  prueba), que el colector no ve. Con -Interfaz se miden además las pruebas de FlaUI sobre
  sOCWSManager.exe; esas sacan ventanas: solo con el equipo libre.

  Uso:  .\tools\cobertura.ps1 [-Interfaz]
#>
param([switch]$Interfaz)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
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

    dotnet tool run reportgenerator "-reports:$bench" "-targetdir:$out" -reporttypes:TextSummary | Out-Null
    python (Join-Path $root '..\..\Mobile\Shared\cobertura-app.py') --app $root @reports
}
finally {
    Pop-Location
}
