param(
    [Parameter(Mandatory)][string]$CertificateDirectory,
    [Parameter(Mandatory)][string]$ListenIp,
    [string]$Model = 'qwen3:4b',
    [switch]$CardsOnly,
    [switch]$OllamaOnly,
    [switch]$University18Plus,
    [switch]$TraceSources
)

$ErrorActionPreference = 'Stop'
$certificate = (Resolve-Path -LiteralPath (Join-Path $CertificateDirectory 'lan.crt')).Path
$tlsKey = (Resolve-Path -LiteralPath (Join-Path $CertificateDirectory 'lan.key')).Path
$lan = Get-NetIPAddress -AddressFamily IPv4 -IPAddress $ListenIp -ErrorAction SilentlyContinue
if (!$lan) {
    throw 'The configured LAN address is not assigned to the Dell.'
}
if ($University18Plus -and !$CardsOnly -and !$OllamaOnly) {
    $profiles = @($lan | ForEach-Object { Get-NetConnectionProfile -InterfaceIndex $_.InterfaceIndex -ErrorAction SilentlyContinue })
    if (!($profiles | Where-Object { $_.NetworkCategory -in @('Private', 'DomainAuthenticated') })) {
        throw 'Gemma pilot requires the configured address on a trusted Private or domain network.'
    }
}
if (!$CardsOnly -and ($Model -notmatch '^[a-zA-Z0-9][a-zA-Z0-9_.-]{0,89}:[a-zA-Z0-9][a-zA-Z0-9_.-]{0,39}$' -or $Model -match 'cloud')) {
    throw 'Choose an installed Ollama model tag, or use -CardsOnly.'
}

$variables = @('AURA_SESSION','AURA_IP','AURA_CERT','AURA_TLS_KEY','AURA_OLLAMA_MODEL','AURA_PRIMARY','AURA_UNIVERSITY_18_PLUS','AURA_GEMMA_API_KEY','AURA_TRACE')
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
    $env:AURA_PRIMARY = $null
    $env:AURA_UNIVERSITY_18_PLUS = $null
    $env:AURA_GEMMA_API_KEY = $null
    $env:AURA_TRACE = if ($TraceSources) { '1' } else { $null }
    if (!$CardsOnly -and !$OllamaOnly -and $University18Plus) {
        $apiKey = $previous['AURA_GEMMA_API_KEY']
        if (!$apiKey) {
            $secret = Read-Host 'Paste Gemini API key for this University 18+ session' -AsSecureString
            $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secret)
            try {
                $apiKey = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer).Trim()
            } finally {
                [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer)
                $secret.Dispose()
            }
        }
        if ($apiKey -match '^(?:AIza[A-Za-z0-9_-]{35}|AQ\.[A-Za-z0-9_-]{40,})$') {
            $env:AURA_GEMMA_API_KEY = $apiKey
            $env:AURA_PRIMARY = 'gemma26b'
            $env:AURA_UNIVERSITY_18_PLUS = '1'
        } else {
            Write-Warning 'Gemma credential is unavailable. AURA is using its local model.'
        }
        Remove-Variable apiKey
    }
    $source = if ($CardsOnly) { 'Saved cards' } elseif ($env:AURA_PRIMARY) { 'Gemma 26B, Ollama, saved cards' } else { 'Ollama, saved cards' }
    Write-Host "AURA sources: $source"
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
