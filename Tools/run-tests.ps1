<#
.SYNOPSIS
    Corre los tests del proyecto Unity sin abrir el Editor.

.DESCRIPTION
    Compila VersusD.Tests.Runtime con check-compile.ps1 y despues ejecuta sus [Test] con un
    runner propio (Tools/TestRunner) que los invoca por reflexion sobre .NET, resolviendo
    UnityEngine, Mirror y nunit desde donde el proyecto los tiene.

    Lo que corre aca son los tests sobre funciones puras: reglas de puntaje, eleccion del punto de
    respawn, pisos de cooldown y eleccion de objetivo de los bots. Lo que necesita el Editor
    —[UnityTest], escenas, un servidor levantado— se saltea y se informa al final; eso sigue
    siendo trabajo del Test Runner de Unity.

    Como check-compile, necesita que Unity haya abierto el proyecto al menos una vez
    (Library/ScriptAssemblies) y el SDK de .NET, asi que corre en local y no en CI.

    Devuelve exit code 0 si pasan todos, 1 si falla alguno.

.PARAMETER Filter
    Corre solo las clases de test cuyo nombre contenga este texto.

.PARAMETER NoCompile
    Reusa los DLL de la corrida anterior de check-compile en vez de recompilar.

.EXAMPLE
    pwsh Tools/run-tests.ps1
    pwsh Tools/run-tests.ps1 -Filter Deathmatch
#>
[CmdletBinding()]
param(
    [string] $Filter,
    [switch] $NoCompile
)

$ErrorActionPreference = 'Stop'

$RepoRoot  = Split-Path -Parent $PSScriptRoot
$UnityProj = Join-Path $RepoRoot 'com.unity.multiplayer.samples.coop'
$OutDir    = Join-Path $env:TEMP 'versusd-compile-check'
$TestDll   = Join-Path $OutDir 'VersusD.Tests.Runtime.dll'
$RunnerSrc = Join-Path $PSScriptRoot 'TestRunner'
$RunnerOut = Join-Path $env:TEMP 'versusd-test-runner'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host 'SALTEADO: no hay dotnet en el PATH; hace falta el SDK de .NET.' -ForegroundColor Yellow
    exit 0
}

# --- Compilar --------------------------------------------------------------------------------
if (-not $NoCompile) {
    & (Join-Path $PSScriptRoot 'check-compile.ps1') -Assembly VersusD.Tests.Runtime
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    Write-Host ''
}

if (-not (Test-Path $TestDll)) {
    Write-Host "SALTEADO: no existe $TestDll." -ForegroundColor Yellow
    Write-Host '  Corre Tools/check-compile.ps1 primero (y abri el proyecto en Unity una vez).' -ForegroundColor Yellow
    exit 0
}

# --- El runner -------------------------------------------------------------------------------
dotnet build $RunnerSrc -c Release -o $RunnerOut -v quiet --nologo | Out-Null
if ($LASTEXITCODE -ne 0) {
    Write-Host 'No compilo el runner de tests.' -ForegroundColor Red
    exit 1
}

# --- Donde buscar UnityEngine, Mirror y nunit ------------------------------------------------
# El mismo Unity que eligio check-compile: cualquier Unity 6 del Hub sirve, porque de ahi solo
# salen los DLL managed de UnityEngine.
$hub = 'C:\Program Files\Unity\Hub\Editor'
$unityRoot = Get-ChildItem $hub -Directory -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -match '^6000\.' } |
    Sort-Object Name -Descending |
    Where-Object { Test-Path (Join-Path $_.FullName 'Editor/Data/Managed/UnityEngine') } |
    Select-Object -First 1 -ExpandProperty FullName

$probe = @(
    $OutDir                                                # los DLL recien compilados
    (Join-Path $UnityProj 'Library/ScriptAssemblies')       # lo que no se recompilo en esta corrida
    (Join-Path $UnityProj 'Library/PackageCache')           # Mirror, VContainer, nunit
)
if ($unityRoot) {
    $probe += (Join-Path $unityRoot 'Editor/Data/Managed/UnityEngine')
    $probe += (Join-Path $unityRoot 'Editor/Data/Managed')
}

$runnerArgs = @((Join-Path $RunnerOut 'TestRunner.dll'), $TestDll)
foreach ($dir in $probe) { $runnerArgs += @('--probe', $dir) }
if ($Filter) { $runnerArgs += @('--filter', $Filter) }

& dotnet @runnerArgs
exit $LASTEXITCODE
