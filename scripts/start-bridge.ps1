# Start-Script fuer KofiDiscordBridge.exe
#
# Wird typischerweise vom ResthirnRCON GlobalTask-Scheduler aufgerufen.
# Verhindert Doppel-Starts: wenn schon eine Instanz laeuft, passiert nichts.
#
# Anpassen: $BridgeDir und $BridgeExe auf den Ablageort auf deinem Server setzen.
# Dann diese .ps1 als GlobalTask in ResthirnRCON eintragen (Typ Ps1).
#
# Logging: schreibt was passiert in $BridgeDir\start-bridge.log (rotiert nicht,
# anfangs ok, spaeter ggf. manuell loeschen).

$BridgeDir = "C:\KofiDiscordBridge"
$BridgeExe = "KofiDiscordBridge.exe"

$exePath  = Join-Path $BridgeDir $BridgeExe
$logPath  = Join-Path $BridgeDir "start-bridge.log"
$procName = [System.IO.Path]::GetFileNameWithoutExtension($BridgeExe)

function Log($msg) {
    $line = "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') $msg"
    Write-Output $line
    try { Add-Content -Path $logPath -Value $line -ErrorAction SilentlyContinue } catch { }
}

if (-not (Test-Path $exePath)) {
    Log "ERROR: $exePath nicht gefunden. Bitte BridgeDir/BridgeExe oben pruefen."
    exit 1
}

# Schon-Laueft-Check: alle Prozesse mit passendem Namen suchen. Wenn der Path
# lesbar ist (gleicher User wie der laufende Prozess), pruefen wir zusaetzlich
# dass es derselbe Pfad ist - vermeidet false positives wenn jemand zufaellig
# einen gleichnamigen Prozess woanders laufen hat. Wenn Path nicht lesbar ist
# (Prozess wurde elevated gestartet, wir laufen non-elevated), reicht Namens-
# Match - EXE-Name ist eindeutig genug.
$running = Get-Process -Name $procName -ErrorAction SilentlyContinue
$existing = $running | Where-Object {
    $null -eq $_.Path -or ([string]::IsNullOrEmpty($_.Path)) -or ($_.Path -ieq $exePath)
}

if ($existing) {
    Log "INFO: Bridge laeuft bereits (PID $($existing.Id)). Kein Start noetig."
    exit 0
}

Log "INFO: Starte Bridge: $exePath"
try {
    Start-Process -FilePath $exePath -WorkingDirectory $BridgeDir -WindowStyle Hidden | Out-Null
    Start-Sleep -Seconds 2
    $started = Get-Process -Name $procName -ErrorAction SilentlyContinue | Where-Object {
        $null -eq $_.Path -or ([string]::IsNullOrEmpty($_.Path)) -or ($_.Path -ieq $exePath)
    }
    if ($started) {
        Log "INFO: Bridge laeuft jetzt (PID $($started.Id))."
        exit 0
    } else {
        Log "ERROR: Bridge konnte nicht gestartet werden (kein Prozess nach Start sichtbar)."
        exit 2
    }
} catch {
    Log "ERROR: Start fehlgeschlagen: $($_.Exception.Message)"
    exit 3
}
