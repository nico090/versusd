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
    Nombre del asmdef a compilar, sin extension. Acepta varios separados por coma. Sin esto se
    compilan todos los propios, que es lo recomendado.

.PARAMETER All
    Ya es el comportamiento por defecto; se mantiene por compatibilidad. Compila todos los
    asmdef propios en orden de dependencia y con las mismas referencias que declara cada
    asmdef, asi que si pasa, las listas de referencias estan completas.

    Incluye los assembly de test: sus DLL sueltos —nunit— se resuelven desde PackageCache y
    los shims netfx de Unity cubren el mscorlib que esos builds net40 esperan.

.EXAMPLE
    pwsh Tools/check-compile.ps1
    pwsh Tools/check-compile.ps1 -Assembly VersusD.Editor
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

# DLL recien compilados en esta corrida, por nombre de assembly. Existe porque
# Library/ScriptAssemblies queda vieja apenas se toca la estructura: hasta que Unity
# recompile, los DLL de ahi tienen los tipos donde estaban antes. Compilar contra ellos se ve
# como un error que no existe, o peor, tapa uno que si.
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
$PkgCache  = Join-Path $UnityProj 'Library/PackageCache'
$NetFxShims = Join-Path $UnityRoot 'Editor/Data/NetStandard/compat/2.1.0/shims/netfx'

if (-not (Test-Path $ScriptAsm)) {
    Write-Host 'SALTEADO: no existe Library/ScriptAssemblies.' -ForegroundColor Yellow
    Write-Host '  Abri el proyecto en Unity una vez para que lo genere.' -ForegroundColor Yellow
    exit 0
}

# --- Resolver que asmdef compilar ---------------------------------------------
$AllAsmdefs = Get-ChildItem $AssetsDir -Recurse -Filter '*.asmdef' -File |
    Where-Object { $_.FullName -notmatch '\\Assets\\Mirror\\' }

function Test-OwnName { param($n) $n -like 'VersusD.*' -or $n -like 'Unity.BossRoom.*' }

# Grafo de dependencias propias. Se necesita por dos razones: compilar en orden, para que
# cada assembly vea los DLL recien generados de los que tiene debajo; y pasarle a csc solo
# los assembly propios que su asmdef declara, que es lo que hace Unity. Tirarle todos tapa
# errores y ademas inventa otros — un namespace propio como VersusD.Mirror puede ocultar al
# Mirror del paquete.
$OwnRefs = @{}
foreach ($a in $AllAsmdefs) {
    try { $json = Get-Content $a.FullName -Raw | ConvertFrom-Json } catch { continue }
    if (-not $json.name -or -not (Test-OwnName $json.name)) { continue }
    $direct = @()
    foreach ($r in @($json.references)) {
        if ($r -and -not $r.StartsWith('GUID:') -and (Test-OwnName $r)) { $direct += $r }
    }
    $OwnRefs[$json.name] = $direct
}

function Get-OwnClosure {
    param([string] $Name)
    $seen = [System.Collections.Generic.HashSet[string]]::new()
    $stack = [System.Collections.Generic.Stack[string]]::new()
    foreach ($r in @($OwnRefs[$Name])) { $stack.Push($r) }
    while ($stack.Count -gt 0) {
        $cur = $stack.Pop()
        if (-not $seen.Add($cur)) { continue }
        foreach ($r in @($OwnRefs[$cur])) { $stack.Push($r) }
    }
    # La coma evita que PowerShell desenrolle el HashSet y devuelva sus elementos sueltos.
    return ,$seen
}

# Dependencias primero. Un ciclo no puede existir —Unity no lo compilaria— pero si apareciera,
# lo que quede sin ordenar se agrega al final en vez de colgarse.
function Sort-ByDependency {
    param($Targets)
    $list = @($Targets)
    $byName = @{}
    foreach ($t in $list) { $byName[$t.BaseName] = $t }
    $ordered = [System.Collections.Generic.List[object]]::new()
    $done = [System.Collections.Generic.HashSet[string]]::new()
    $guard = 0
    while ($ordered.Count -lt $list.Count -and $guard -lt 200) {
        $guard++
        foreach ($t in $list) {
            if ($done.Contains($t.BaseName)) { continue }
            $pending = @(@($OwnRefs[$t.BaseName]) | Where-Object { $byName.ContainsKey($_) -and -not $done.Contains($_) })
            if ($pending.Count -eq 0) { [void]$ordered.Add($t); [void]$done.Add($t.BaseName) }
        }
    }
    foreach ($t in $list) { if (-not $done.Contains($t.BaseName)) { [void]$ordered.Add($t) } }
    return $ordered
}

if ($All) {
    $targets = $AllAsmdefs | Where-Object {
        $_.BaseName -like 'Unity.BossRoom.*' -or $_.BaseName -like 'VersusD.*'
    }
} elseif ($Assembly) {
    # Se arrastran las dependencias propias: con referencias estrictas, pedir un assembly
    # suelto sin lo que tiene debajo da errores que no existen.
    $wanted = [System.Collections.Generic.HashSet[string]]::new()
    foreach ($name in $Assembly) {
        $match = $AllAsmdefs | Where-Object { $_.BaseName -eq $name }
        if (-not $match) { throw "No existe un asmdef llamado '$name' bajo Assets/." }
        [void]$wanted.Add($name)
        foreach ($dep in (Get-OwnClosure $name)) { [void]$wanted.Add($dep) }
    }
    $targets = $AllAsmdefs | Where-Object { $wanted.Contains($_.BaseName) }
} else {
    # Por defecto, todos los propios. Una lista a mano no sirve: con referencias estrictas
    # cada assembly necesita compilados a los que tiene debajo, asi que elegir un subconjunto
    # es elegir falsos negativos. Tardan segundos.
    $targets = $AllAsmdefs | Where-Object {
        $_.BaseName -like 'Unity.BossRoom.*' -or $_.BaseName -like 'VersusD.*'
    }
}

if (-not $targets) { throw 'No hay nada para compilar.' }

$targets = Sort-ByDependency $targets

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

    # Propios: solo los que el asmdef declara, directa o transitivamente.
    $allowedOwn = Get-OwnClosure $name

    $refPaths = @()
    $refPaths += @(Get-ChildItem $ScriptAsm -Filter '*.dll' -File |
        Where-Object { $_.BaseName -ne $name } |
        Where-Object { -not (Test-OwnName $_.BaseName) -or $allowedOwn.Contains($_.BaseName) } |
        ForEach-Object {
            if ($FreshDlls.ContainsKey($_.BaseName)) { $FreshDlls[$_.BaseName] } else { $_.FullName }
        })
    # Un assembly propio recien creado —o recien renombrado— todavia no tiene DLL en Library.
    foreach ($kv in $FreshDlls.GetEnumerator()) {
        if ($kv.Key -ne $name -and $allowedOwn.Contains($kv.Key) -and
            -not (Test-Path (Join-Path $ScriptAsm ($kv.Key + '.dll')))) {
            $refPaths += $kv.Value
        }
    }

    # precompiledReferences: DLL sueltos que el asmdef nombra por archivo, no por assembly.
    # Los usan los assembly de test para nunit.framework.dll, que vive en PackageCache y no
    # en ScriptAssemblies. Sin esto un assembly de test no compila aca aunque este bien.
    try { $asmJson = Get-Content $Asmdef.FullName -Raw | ConvertFrom-Json } catch { $asmJson = $null }
    $hasPrecompiled = $false
    foreach ($pre in @($asmJson.precompiledReferences)) {
        if (-not $pre) { continue }
        $hit = Get-ChildItem $PkgCache -Recurse -Filter $pre -File -ErrorAction SilentlyContinue |
            Select-Object -First 1
        if ($hit) { $refPaths += $hit.FullName; $hasPrecompiled = $true }
    }

    # Esos DLL sueltos suelen ser builds net40 —nunit lo es— y sus tipos dicen venir de
    # mscorlib, que en un compilado NetStandard no existe. Unity trae shims justo para eso.
    # Solo se agregan a los assembly que los necesitan: sumarlos a todos duplicaria tipos.
    if ($hasPrecompiled -and (Test-Path $NetFxShims)) {
        $refPaths += @(Get-ChildItem $NetFxShims -Filter '*.dll' -File | ForEach-Object { $_.FullName })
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
