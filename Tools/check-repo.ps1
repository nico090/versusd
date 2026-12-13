<#
.SYNOPSIS
    Chequeos estructurales del repo que no necesitan Unity instalado.

.DESCRIPTION
    Corre en cualquier maquina y en CI. Cubre exactamente las formas en que se rompe un
    refactor de proyecto Unity:

      1. metas huerfanos   - un .cs movido sin su .cs.meta cambia el GUID y rompe cada
                             prefab y escena que lo referencia. Es el error numero uno
                             al reorganizar carpetas.
      2. asmdef            - JSON valido, sin nombres duplicados, y toda referencia a un
                             assembly propio resuelve. Guarda el corte del monolito.
      3. SyncVar bajo #if  - un SyncVar compilado condicionalmente existe en el cliente
                             (Editor) y no en el servidor dedicado (build release), asi
                             que el Weaver genera OnSerialize distintos y todo spawn
                             falla con "size mismatch". Ya paso una vez.
                             Tambien falla un SyncVar en un archivo partial secundario
                             (Clase.Algo.cs): el orden de campos entre archivos lo decide
                             el compilador, y cliente y DS tienen que coincidir.
      4. escenas del build - toda escena listada en EditorBuildSettings existe en disco.
      5. archivos grandes  - solo avisa: un .cs propio de mas de 1000 lineas es candidato
                             a partirse con partial (docs/plans/PLAN-OPTIMIZACION-Y-ORDEN.md).

    Exit code 0 si esta todo bien, 1 si hay algo roto.

.EXAMPLE
    pwsh Tools/check-repo.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$RepoRoot  = Split-Path -Parent $PSScriptRoot
$UnityProj = Join-Path $RepoRoot 'com.unity.multiplayer.samples.coop'
$AssetsDir = Join-Path $UnityProj 'Assets'
$PkgDir    = Join-Path $UnityProj 'Packages'

$problems = [System.Collections.Generic.List[string]]::new()
function Add-Problem([string] $msg) { $problems.Add($msg) | Out-Null }

function Write-Section([string] $title) {
    Write-Host ''
    Write-Host $title -ForegroundColor Cyan
}

# Unity no genera .meta para estas: ocultos, terminados en ~, y algunos nombres reservados.
function Test-UnityIgnored([string] $relPath) {
    foreach ($seg in ($relPath -split '[\\/]')) {
        if ($seg -eq '') { continue }
        if ($seg.StartsWith('.'))  { return $true }
        if ($seg.EndsWith('~'))    { return $true }
        if ($seg -eq 'cvs')        { return $true }
        if ($seg.EndsWith('.tmp')) { return $true }
    }
    return $false
}

# --- 1. Metas huerfanos -------------------------------------------------------
Write-Section '1. Metas'

$assetFiles = Get-ChildItem $AssetsDir -Recurse -Force -File |
    Where-Object { -not (Test-UnityIgnored $_.FullName.Substring($AssetsDir.Length)) }
$assetDirs = Get-ChildItem $AssetsDir -Recurse -Force -Directory |
    Where-Object { -not (Test-UnityIgnored $_.FullName.Substring($AssetsDir.Length)) }

$metaPaths = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($f in $assetFiles) {
    if ($f.Extension -eq '.meta') { $metaPaths.Add($f.FullName) | Out-Null }
}

$missingMeta = [System.Collections.Generic.List[string]]::new()
foreach ($f in $assetFiles) {
    if ($f.Extension -eq '.meta') { continue }
    if (-not $metaPaths.Contains($f.FullName + '.meta')) {
        $missingMeta.Add($f.FullName.Substring($UnityProj.Length + 1)) | Out-Null
    }
}
foreach ($d in $assetDirs) {
    if (-not $metaPaths.Contains($d.FullName + '.meta')) {
        $missingMeta.Add($d.FullName.Substring($UnityProj.Length + 1) + '  (carpeta)') | Out-Null
    }
}

$orphanMeta = [System.Collections.Generic.List[string]]::new()
foreach ($m in $metaPaths) {
    $companion = $m.Substring(0, $m.Length - 5)
    if (-not (Test-Path -LiteralPath $companion)) {
        $orphanMeta.Add($m.Substring($UnityProj.Length + 1)) | Out-Null
    }
}

if ($missingMeta.Count -gt 0) {
    Add-Problem "$($missingMeta.Count) asset sin .meta"
    Write-Host "  $($missingMeta.Count) asset sin .meta (Unity les va a asignar un GUID nuevo):" -ForegroundColor Red
    $missingMeta | Select-Object -First 15 | ForEach-Object { Write-Host "    $_" -ForegroundColor Red }
    if ($missingMeta.Count -gt 15) { Write-Host "    ... y $($missingMeta.Count - 15) mas" -ForegroundColor Red }
}
if ($orphanMeta.Count -gt 0) {
    Add-Problem "$($orphanMeta.Count) .meta huerfano"
    Write-Host "  $($orphanMeta.Count) .meta sin su archivo (quedo de un borrado a medias):" -ForegroundColor Red
    $orphanMeta | Select-Object -First 15 | ForEach-Object { Write-Host "    $_" -ForegroundColor Red }
    if ($orphanMeta.Count -gt 15) { Write-Host "    ... y $($orphanMeta.Count - 15) mas" -ForegroundColor Red }
}
if ($missingMeta.Count -eq 0 -and $orphanMeta.Count -eq 0) {
    Write-Host "  OK  $($assetFiles.Count) archivos y $($assetDirs.Count) carpetas, todos emparejados" -ForegroundColor Green
}

# --- 2. Asmdef ----------------------------------------------------------------
Write-Section '2. Asmdef'

$asmdefFiles = @()
foreach ($root in @($AssetsDir, $PkgDir)) {
    if (Test-Path $root) {
        $asmdefFiles += Get-ChildItem $root -Recurse -Filter '*.asmdef' -File
    }
}

$asmNames = @{}
$parsed   = @()
foreach ($a in $asmdefFiles) {
    try {
        $json = Get-Content $a.FullName -Raw | ConvertFrom-Json
    } catch {
        Add-Problem "asmdef con JSON invalido: $($a.Name)"
        Write-Host "  JSON invalido: $($a.FullName.Substring($UnityProj.Length + 1))" -ForegroundColor Red
        continue
    }
    $parsed += [pscustomobject]@{ File = $a; Json = $json }
    if ($json.name) {
        if ($asmNames.ContainsKey($json.name)) {
            Add-Problem "asmdef duplicado: $($json.name)"
            Write-Host "  Nombre duplicado '$($json.name)'" -ForegroundColor Red
        }
        $asmNames[$json.name] = $a.FullName
    }
}

# Solo se valida lo propio: las referencias a paquetes viven fuera del repo y en CI
# ni siquiera estan descargadas, asi que exigirlas daria falsos positivos.
$isOwn = { param($n) $n -like 'Unity.BossRoom.*' -or $n -like 'VersusD.*' }

$badRefs = 0
foreach ($p in $parsed) {
    foreach ($r in @($p.Json.references)) {
        if (-not $r) { continue }
        if ($r.StartsWith('GUID:')) { continue }
        if (-not (& $isOwn $r)) { continue }
        if (-not $asmNames.ContainsKey($r)) {
            Add-Problem "referencia rota: $($p.Json.name) -> $r"
            Write-Host "  $($p.Json.name) referencia '$r', que no existe" -ForegroundColor Red
            $badRefs++
        }
    }
}
if ($badRefs -eq 0 -and $problems.Count -eq 0) {
    Write-Host "  OK  $($parsed.Count) asmdef, referencias propias resueltas" -ForegroundColor Green
} elseif ($badRefs -eq 0) {
    Write-Host "  OK  $($parsed.Count) asmdef, referencias propias resueltas" -ForegroundColor Green
}

# --- 3. SyncVar bajo compilacion condicional ----------------------------------
Write-Section '3. SyncVar condicionales'

$syncVarHits = [System.Collections.Generic.List[string]]::new()
$partialHits = [System.Collections.Generic.List[string]]::new()
$bigFiles    = [System.Collections.Generic.List[string]]::new()
# El separador se escribe [\\/] a proposito: este script tambien corre en el runner Linux.
$csFiles = Get-ChildItem $AssetsDir -Recurse -Filter '*.cs' -File |
    Where-Object { $_.FullName -notmatch '[\\/]Assets[\\/]Mirror[\\/]' -and $_.FullName -notmatch '[\\/]Assets[\\/]ThirdParty[\\/]' }

foreach ($f in $csFiles) {
    $depth = 0
    $n = 0
    # Clase.Algo.cs con un Clase.cs al lado: es un partial secundario.
    $isSecondaryPartial = $false
    if ($f.Name -match '^([A-Za-z_][A-Za-z0-9_]*)\.[A-Za-z0-9_]+\.cs$') {
        $isSecondaryPartial = Test-Path (Join-Path $f.DirectoryName "$($Matches[1]).cs")
    }
    foreach ($line in [IO.File]::ReadLines($f.FullName)) {
        $n++
        $t = $line.TrimStart()
        if ($t.StartsWith('#if'))     { $depth++; continue }
        if ($t.StartsWith('#endif'))  { if ($depth -gt 0) { $depth-- }; continue }
        $isSync = $t.StartsWith('[SyncVar') -or $t -match '\bSyncList<' -or $t -match '\bSyncDictionary<'
        if ($depth -gt 0 -and $isSync) {
            $syncVarHits.Add("$($f.FullName.Substring($UnityProj.Length + 1)):$n") | Out-Null
        }
        if ($isSecondaryPartial -and $isSync) {
            $partialHits.Add("$($f.FullName.Substring($UnityProj.Length + 1)):$n") | Out-Null
        }
    }
    if ($n -gt 1000 -and $f.FullName -match '[\\/]Assets[\\/]Scripts[\\/]') {
        $bigFiles.Add("$($f.FullName.Substring($UnityProj.Length + 1)) ($n lineas)") | Out-Null
    }
}

if ($syncVarHits.Count -gt 0) {
    Add-Problem "$($syncVarHits.Count) SyncVar bajo #if"
    Write-Host '  SyncVar/SyncList dentro de un #if. El servidor dedicado es build release' -ForegroundColor Red
    Write-Host '  y el cliente es el Editor: el Weaver genera OnSerialize distintos y todo' -ForegroundColor Red
    Write-Host '  spawn falla con "size mismatch".' -ForegroundColor Red
    $syncVarHits | ForEach-Object { Write-Host "    $_" -ForegroundColor Red }
} else {
    Write-Host "  OK  $($csFiles.Count) archivos, ningun SyncVar compilado condicionalmente" -ForegroundColor Green
}

if ($partialHits.Count -gt 0) {
    Add-Problem "$($partialHits.Count) SyncVar en un partial secundario"
    Write-Host '  SyncVar en un archivo partial secundario. El orden de los campos entre' -ForegroundColor Red
    Write-Host '  archivos lo decide el compilador: dejarlos todos en el archivo principal.' -ForegroundColor Red
    $partialHits | ForEach-Object { Write-Host "    $_" -ForegroundColor Red }
} else {
    Write-Host '  OK  ningun SyncVar en un partial secundario' -ForegroundColor Green
}

# --- 4. Escenas del build -----------------------------------------------------
Write-Section '4. Escenas del build'

$ebs = Join-Path $UnityProj 'ProjectSettings/EditorBuildSettings.asset'
if (Test-Path $ebs) {
    $missingScenes = [System.Collections.Generic.List[string]]::new()
    $danglingOff   = [System.Collections.Generic.List[string]]::new()
    $count   = 0
    $enabled = $true
    foreach ($line in [IO.File]::ReadLines($ebs)) {
        # En el YAML el 'enabled' precede al 'path' de la misma entrada.
        if ($line -match '^\s*-?\s*enabled:\s*(\d+)') { $enabled = ($Matches[1] -eq '1'); continue }
        if ($line -match '^\s*path:\s*(.+?)\s*$') {
            $rel = $Matches[1]
            if ([string]::IsNullOrWhiteSpace($rel)) { continue }
            $count++
            if (-not (Test-Path -LiteralPath (Join-Path $UnityProj $rel))) {
                if ($enabled) { $missingScenes.Add($rel) | Out-Null }
                else          { $danglingOff.Add($rel)   | Out-Null }
            }
        }
    }
    if ($missingScenes.Count -gt 0) {
        Add-Problem "$($missingScenes.Count) escena activa del build no existe"
        Write-Host '  Escenas ACTIVAS en Build Settings que no estan en disco:' -ForegroundColor Red
        $missingScenes | ForEach-Object { Write-Host "    $_" -ForegroundColor Red }
    } else {
        Write-Host "  OK  $count entradas, todas las activas presentes" -ForegroundColor Green
    }
    if ($danglingOff.Count -gt 0) {
        # No rompe el build, pero es config muerta: sacarla al limpiar escenas.
        Write-Host '  AVISO: entradas desactivadas que apuntan a una escena inexistente:' -ForegroundColor Yellow
        $danglingOff | ForEach-Object { Write-Host "    $_" -ForegroundColor Yellow }
    }
} else {
    Write-Host '  SALTEADO: no se encontro EditorBuildSettings.asset' -ForegroundColor Yellow
}

# --- 5. Archivos grandes (solo aviso) ----------------------------------------
Write-Section '5. Archivos grandes'

if ($bigFiles.Count -gt 0) {
    Write-Host '  AVISO: candidatos a partirse con partial (no rompe nada):' -ForegroundColor Yellow
    $bigFiles | ForEach-Object { Write-Host "    $_" -ForegroundColor Yellow }
} else {
    Write-Host '  OK  ningun .cs propio pasa de 1000 lineas' -ForegroundColor Green
}

# --- Resultado ----------------------------------------------------------------
Write-Host ''
if ($problems.Count -gt 0) {
    Write-Host "FALLA: $($problems.Count) problema(s)" -ForegroundColor Red
    $problems | ForEach-Object { Write-Host "  - $_" -ForegroundColor Red }
    exit 1
}
Write-Host 'Todos los chequeos estructurales pasan.' -ForegroundColor Green
exit 0
