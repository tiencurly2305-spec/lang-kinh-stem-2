param(
    [Parameter(Mandatory)][string]$CertificateDirectory,
    [Parameter(Mandatory)][string]$ListenIp,
    [string]$Model = 'qwen3:4b',
    [switch]$CardsOnly
)

$ErrorActionPreference = 'Stop'
$certificate = (Resolve-Path -LiteralPath (Join-Path $CertificateDirectory 'lan.crt')).Path
$tlsKey = (Resolve-Path -LiteralPath (Join-Path $CertificateDirectory 'lan.key')).Path
if (!(Get-NetIPAddress -AddressFamily IPv4 -IPAddress $ListenIp -ErrorAction SilentlyContinue)) {
    throw 'The configured LAN address is not assigned to the Dell.'
}
if (!$CardsOnly -and ($Model -notmatch '^[a-zA-Z0-9][a-zA-Z0-9_.-]{0,89}:[a-zA-Z0-9][a-zA-Z0-9_.-]{0,39}$' -or $Model -match 'cloud')) {
    throw 'Choose an installed Ollama model tag, or use -CardsOnly.'
}

$variables = @('AURA_SESSION','AURA_IP','AURA_CERT','AURA_TLS_KEY','AURA_OLLAMA_MODEL')
$previous = @{}
foreach ($variable in $variables) {
    $previous[$variable] = [Environment]::GetEnvironmentVariable($variable, 'Process')
}
try {
    $bytes = [byte[]]::new(16)
    $random = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $random.GetBytes($bytes) } finally { $random.Dispose() }
    $env:AURA_SESSION = [BitConverter]::ToString($bytes).Replace('-', '').ToLowerInvariant()
    $env:AURA_IP = $ListenIp
    $env:AURA_CERT = $certificate
    $env:AURA_TLS_KEY = $tlsKey
    $env:AURA_OLLAMA_MODEL = if ($CardsOnly) { 'off' } else { $Model }
    Write-Host ("AURA relay https://{0}:8788" -f $ListenIp)
    Write-Host 'Enter this temporary AURA session on HONOR.'
    Write-Host $env:AURA_SESSION
    Write-Host 'Press Ctrl+C to stop the relay.'
    & python -B -X utf8 (Join-Path $PSScriptRoot 'relay.py')
    if ($LASTEXITCODE) { throw 'AURA relay stopped with an error.' }
} finally {
    foreach ($variable in $variables) {
        [Environment]::SetEnvironmentVariable($variable, $previous[$variable], 'Process')
    }
}
