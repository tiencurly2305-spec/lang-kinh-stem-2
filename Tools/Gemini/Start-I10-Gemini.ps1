param(
    [Parameter(Mandatory)][string]$CertificateDirectory,
    [Parameter(Mandatory)][string]$ListenIp,
    [string]$Model
)
$ErrorActionPreference = 'Stop'

$cert = (Resolve-Path -LiteralPath (Join-Path $CertificateDirectory 'lan.crt')).Path
$tlsKey = (Resolve-Path -LiteralPath (Join-Path $CertificateDirectory 'lan.key')).Path
if (!(Get-NetIPAddress -AddressFamily IPv4 -IPAddress $ListenIp -ErrorAction SilentlyContinue)) {
    throw 'The configured LAN address is not assigned to the Dell.'
}

function Confirm-GeminiKey {
    $evidence = Join-Path (Split-Path $PSScriptRoot) 'Evidence'
    for ($attempt = 0; $attempt -lt 4; $attempt++) {
        $secret = Read-Host 'Paste Gemini API key and press Enter (blank to exit)' -AsSecureString
        $secretPtr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secret)
        try {
            $env:GEMINI_API_KEY = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($secretPtr).Trim()
        } finally {
            [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($secretPtr)
            $secret.Dispose()
        }
        if ([string]::IsNullOrWhiteSpace($env:GEMINI_API_KEY)) { return }
        try {
            $headers = @{ 'x-goog-api-key' = $env:GEMINI_API_KEY }
            $catalog = Invoke-RestMethod -TimeoutSec 10 -Method Get -Uri 'https://generativelanguage.googleapis.com/v1beta/models?pageSize=100' -Headers $headers
            if (Test-Path -LiteralPath $evidence) {
                'Gemini models endpoint: HTTP 200' | Set-Content -LiteralPath (Join-Path $evidence 'Gemini-Catalog.txt')
            }
            return $catalog
        } catch {
            $status = if ($_.Exception.Response -and $_.Exception.Response.StatusCode) {
                'HTTP ' + [int]$_.Exception.Response.StatusCode
            } else { 'Transport error: ' + $_.Exception.GetType().Name }
            if (Test-Path -LiteralPath $evidence) {
                "Gemini models endpoint: $status" | Set-Content -LiteralPath (Join-Path $evidence 'Gemini-Catalog.txt')
            }
            Write-Host "Gemini model check failed ($status). Paste a new key to retry or press Enter to exit."
            $env:GEMINI_API_KEY = $null
        } finally {
            $headers = $null
        }
    }
}

try {
    $catalog = Confirm-GeminiKey
    if (!$catalog) { return }
    $models = $catalog.models | Where-Object { 'generateContent' -in $_.supportedGenerationMethods }
    if (!$Model) {
        $Model = $models.name | Where-Object { $_ -match '^models/gemini-[0-9.]+-flash(-lite)?$' } |
            Sort-Object -Property { $_ -notlike '*-lite' }, @{Expression={$_};Descending=$true} |
            Select-Object -First 1
        if ($Model) { $Model = $Model.Substring('models/'.Length) }
    }
    if (!$Model -or !(('models/' + $Model) -in $models.name)) {
        throw 'No supported Gemini Flash model found. Choose an available generateContent model with -Model.'
    }
    $bytes = [byte[]]::new(16)
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    $env:AURA_SESSION = [BitConverter]::ToString($bytes).Replace('-', '').ToLowerInvariant()
    $env:AURA_IP = $ListenIp
    $env:AURA_CERT = $cert
    $env:AURA_TLS_KEY = $tlsKey
    $env:AURA_GEMINI = '1'
    $env:AURA_GEMINI_MODEL = $Model
    Write-Host ("Gemini relay https://{0}:8788 using {1}" -f $ListenIp, $Model)
    Write-Host 'Enter this temporary AURA session on HONOR. It is separate from the Google key.'
    Write-Host $env:AURA_SESSION
    Write-Host 'Press Ctrl+C to stop the relay.'
    & python -B -X utf8 (Join-Path $PSScriptRoot 'relay.py')
    if ($LASTEXITCODE) { throw 'Gemini relay stopped with an error.' }
} finally {
    foreach ($variable in @('GEMINI_API_KEY','AURA_SESSION','AURA_IP','AURA_CERT','AURA_TLS_KEY','AURA_GEMINI','AURA_GEMINI_MODEL')) {
        [Environment]::SetEnvironmentVariable($variable, $null, 'Process')
    }
}

