<#
.SYNOPSIS
    Compila un assembly del proyecto Unity con Roslyn, sin abrir el Editor.

.DESCRIPTION
    El proyecto pide Unity 6000.0.52f1 y esa version no suele estar instalada, asi que no
    se puede compilar por batchmode. Este script compila un asmdef directamente con el
    csc.dll que trae cualquier Unity 6 del Hub, referenciando los DLL que el proyecto ya
    tiene en Library/ScriptAssemblies. Eso es lo que hace que valga la pena: se compila
    contra la version de Mirror / TMP / VContainer que el proyecto realmente usa, asi que
    un API que no exista ahi falla aca tambien.

    Devuelve exit code 0 si compila, 1 si hay errores.

.PARAMETER Assembly
    Nombre del asmdef a compilar, sin extension. Acepta varios separados por coma.
    Por defecto compila Gameplay y Editor.

.PARAMETER All
    Compila todos los asmdef propios del proyecto, en orden alfabetico. Sirve para mirar, no
    como gate: da falsos positivos que la lista por defecto no tiene, por dos razones.

    El orden alfabetico no es el de dependencias, asi que un assembly puede compilarse contra
    el DLL viejo de Library de otro que todavia no se recompilo en esta corrida.

    Y csc recibe todos los DLL disponibles, no solo los que el asmdef declara, asi que un
    namespace propio puede tapar a uno del paquete. Pasa hoy con
    `Unity.BossRoom.ConnectionManagement`: usa `Mirror.NetworkMessage` del paquete, y como su
    asmdef no referencia `Unity.BossRoom.Mirror`, en Unity resuelve bien. Aca ese namespace
    esta visible y lo tapa. No es un error del codigo.

    Los assembly de test tampoco compilan aca: falta NUnit en las referencias.

.EXAMPLE
    pwsh Tools/check-compile.ps1
    pwsh Tools/check-compile.ps1 -Assembly Unity.BossRoom.Editor
    pwsh Tools/check-compile.ps1 -All
#>
[CmdletBinding()]
param(
    [string[]] $Assembly,
    [switch]   $All
)

$ErrorActionPreference = 'Stop'

$RepoRoot  = Split-Path -Parent $PSScriptRoot
$UnityProj = Join-Path $RepoRoot 'com.unity.multiplayer.samples.coop'
$AssetsDir = Join-Path $UnityProj 'Assets'
$ScriptAsm = Join-Path $UnityProj 'Library/ScriptAssemblies'
$OutDir    = Join-Path $env:TEMP 'versusd-compile-check'

# Gameplay es donde vive casi todo el codigo; Editor es donde viven los pases que
# mutan assets, que es exactamente lo que no queremos que rompa en silencio.
# El orden importa: un assembly se compila contra los que ya se compilaron en esta misma
# corrida (ver $FreshDlls), asi que las dependencias van primero.
$DefaultAssemblies = @(
    'Unity.BossRoom.Gameplay'
    'Unity.BossRoom.CameraUtils'
    'VersusD.UI'
    'VersusD.Bots'
    'Unity.BossRoom.Editor'
)

# DLL recien compilados en esta corrida, por nombre de assembly. Existe porque
# Library/ScriptAssemblies queda vieja apenas se parte un assembly en dos: hasta que Unity
# recompile, el DLL de ahi todavia tiene adentro los tipos que se acaban de mover. Compilar
# contra el se ve como un error que no existe, o peor, tapa uno que si.
$FreshDlls = @{}

# --- Localizar el compilador --------------------------------------------------
# Cualquier Unity 6 sirve: solo se usa su csc.dll y sus DLL de referencia.
function Find-UnityInstall {
    $hub = 'C:\Program Files\Unity\Hub\Editor'
    if (-not (Test-Path $hub)) {
        throw "No se encontro el Hub de Unity en $hub."
    }
    $candidates = Get-ChildItem $hub -Directory |
        Where-Object { $_.Name -match '^6000\.' } |
        Sort-Object Name -Descending
    foreach ($c in $candidates) {
        if (Test-Path (Join-Path $c.FullName 'Editor/Data/DotNetSdkRoslyn/csc.dll')) {
            return $c.FullName
        }
    }
    throw 'Ningun Unity 6 instalado tiene DotNetSdkRoslyn/csc.dll.'
}

$UnityRoot = Find-UnityInstall
$Csc       = Join-Path $UnityRoot 'Editor/Data/DotNetSdkRoslyn/csc.dll'
$UnityMgd  = Join-Path $UnityRoot 'Editor/Data/Managed'
$NetStd    = Join-Path $UnityRoot 'Editor/Data/NetStandard/ref/2.1.0'

if (-not (Test-Path $ScriptAsm)) {
    Write-Host 'SALTEADO: no existe Library/ScriptAssemblies.' -ForegroundColor Yellow
    Write-Host '  Abri el proyecto en Unity una vez para que lo genere.' -ForegroundColor Yellow
    exit 0
}

# --- Resolver que asmdef compilar ---------------------------------------------
$AllAsmdefs = Get-ChildItem $AssetsDir -Recurse -Filter '*.asmdef' -File |
    Where-Object { $_.FullName -notmatch '\\Assets\\Mirror\\' }

if ($All) {
    $targets = $AllAsmdefs | Where-Object {
        $_.BaseName -like 'Unity.BossRoom.*' -or $_.BaseName -like 'VersusD.*'
    }
} elseif ($Assembly) {
    $targets = @()
    foreach ($name in $Assembly) {
        $match = $AllAsmdefs | Where-Object { $_.BaseName -eq $name }
        if (-not $match) { throw "No existe un asmdef llamado '$name' bajo Assets/." }
        $targets += $match
    }
} else {
    $targets = @()
    foreach ($name in $DefaultAssemblies) {
        $match = $AllAsmdefs | Where-Object { $_.BaseName -eq $name }
        if ($match) { $targets += $match }
    }
}

if (-not $targets) { throw 'No hay nada para compilar.' }

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

# --- Compilar un asmdef -------------------------------------------------------
function Invoke-CompileAsmdef {
    param([System.IO.FileInfo] $Asmdef)

    $name     = $Asmdef.BaseName
    $dir      = $Asmdef.Directory.FullName
    $isEditor = $name -match 'Editor'

    # Fuentes: todo .cs bajo la carpeta del asmdef, menos lo que pertenece a un asmdef
    # anidado (esos son otro assembly, como Gameplay/DebugCheats).
    $nestedDirs = @(Get-ChildItem $dir -Recurse -Filter '*.asmdef' -File |
        Where-Object { $_.FullName -ne $Asmdef.FullName } |
        ForEach-Object { $_.Directory.FullName + [IO.Path]::DirectorySeparatorChar })

    $sources = @(Get-ChildItem $dir -Recurse -Filter '*.cs' -File | Where-Object {
        $full = $_.FullName
        $inNested = $false
        foreach ($nd in $nestedDirs) {
            if ($full.StartsWith($nd, [StringComparison]::OrdinalIgnoreCase)) { $inNested = $true; break }
        }
        -not $inNested
    })

    if ($sources.Count -eq 0) {
        Write-Host "  $name : sin fuentes, salteado." -ForegroundColor DarkGray
        return $true
    }

    # Referencias: todo lo que Unity ya compilo, menos el assembly propio.
    $refs = [System.Collections.Generic.List[string]]::new()
    $seen = [System.Collections.Generic.HashSet[string]]::new()

    $refPaths = @()
    $refPaths += @(Get-ChildItem $ScriptAsm -Filter '*.dll' -File |
        Where-Object { $_.BaseName -ne $name } | ForEach-Object {
            if ($FreshDlls.ContainsKey($_.BaseName)) { $FreshDlls[$_.BaseName] } else { $_.FullName }
        })
    # Un assembly nuevo todavia no tiene DLL en Library: se agrega desde lo compilado aca.
    foreach ($kv in $FreshDlls.GetEnumerator()) {
        if ($kv.Key -ne $name -and -not (Test-Path (Join-Path $ScriptAsm ($kv.Key + '.dll')))) {
            $refPaths += $kv.Value
        }
    }
    $refPaths += @(Get-ChildItem (Join-Path $UnityMgd 'UnityEngine') -Filter 'UnityEngine*.dll' -File -ErrorAction SilentlyContinue |
        ForEach-Object { $_.FullName })

    if ($isEditor) {
        $ueDll = Join-Path $UnityMgd 'UnityEditor.dll'
        if (Test-Path $ueDll) { $refPaths += $ueDll }
        $refPaths += @(Get-ChildItem (Join-Path $UnityMgd 'UnityEditor') -Filter '*.dll' -File -ErrorAction SilentlyContinue |
            ForEach-Object { $_.FullName })
    }

    $refPaths += @(Get-ChildItem $NetStd -Filter '*.dll' -File -ErrorAction SilentlyContinue |
        ForEach-Object { $_.FullName })

    # csc se queja si le pasas dos assemblies con el mismo nombre: deduplicar por archivo.
    foreach ($p in $refPaths) {
        if ($seen.Add((Split-Path $p -Leaf))) { $refs.Add($p) }
    }

    # Las rutas van en un .rsp entrecomillado y en formato Windows.
    $rsp   = Join-Path $OutDir "$name.rsp"
    $out   = Join-Path $OutDir "$name.dll"
    $lines = [System.Collections.Generic.List[string]]::new()
    $lines.Add('-target:library')
    $lines.Add('-nostdlib+')
    $lines.Add('-nowarn:0169,0649,0414,1701,1702')
    $lines.Add('-langversion:9.0')
    $lines.Add('-out:"' + $out + '"')
    foreach ($r in $refs)    { $lines.Add('-r:"' + $r + '"') }
    foreach ($s in $sources) { $lines.Add('"' + $s.FullName + '"') }
    Set-Content -Path $rsp -Value $lines -Encoding utf8

    Write-Host "  $name : $($sources.Count) fuentes, $($refs.Count) referencias" -ForegroundColor DarkGray

    $raw    = & dotnet $Csc "@$rsp" 2>&1 | Out-String
    $errors = @($raw -split "`r?`n" | Where-Object { $_ -match ': error ' })

    if ($errors.Count -gt 0) {
        Write-Host "FALLA  $name" -ForegroundColor Red
        $errors | Select-Object -First 40 | ForEach-Object { Write-Host "    $_" -ForegroundColor Red }
        if ($errors.Count -gt 40) {
            Write-Host "    ... y $($errors.Count - 40) errores mas" -ForegroundColor Red
        }
        return $false
    }

    Write-Host "OK     $name" -ForegroundColor Green
    $FreshDlls[$name] = $out
    return $true
}

# --- Correr -------------------------------------------------------------------
Write-Host ''
Write-Host "Compilando con $(Split-Path $UnityRoot -Leaf)" -ForegroundColor Cyan
Write-Host ''

$failed = @()
foreach ($t in $targets) {
    if (-not (Invoke-CompileAsmdef $t)) { $failed += $t.BaseName }
}

Write-Host ''
if ($failed.Count -gt 0) {
    Write-Host "$($failed.Count) assembly con errores: $($failed -join ', ')" -ForegroundColor Red
    exit 1
}
Write-Host "$($targets.Count) assembly compilan limpio." -ForegroundColor Green
exit 0
