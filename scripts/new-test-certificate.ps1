# Creates a self-signed PFX for SUNAT Beta only, never for production
param(
    [ValidatePattern('^\d{11}$')]
    [string]$Ruc = '20000000001',

    [Parameter(Mandatory = $true)]
    [string]$OutputPath,

    [System.Security.SecureString]$Password,

    [ValidateRange(1, 825)]
    [int]$Days = 365
)

$ErrorActionPreference = 'Stop'

if (-not $Password) {
    $Password = Read-Host -AsSecureString -Prompt 'Contraseña para el PFX'
}

$rsa = [System.Security.Cryptography.RSA]::Create(2048)
try {
    # SUNAT expects the taxpayer RUC in the organizational unit of the subject
    $request = New-Object System.Security.Cryptography.X509Certificates.CertificateRequest(
        "CN=CERTIFICADO DE PRUEBA, OU=$Ruc",
        $rsa,
        [System.Security.Cryptography.HashAlgorithmName]::SHA256,
        [System.Security.Cryptography.RSASignaturePadding]::Pkcs1)

    $now = [System.DateTimeOffset]::UtcNow
    $certificate = $request.CreateSelfSigned($now.AddDays(-1), $now.AddDays($Days))

    $plain = (New-Object System.Net.NetworkCredential('', $Password)).Password
    $bytes = $certificate.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Pfx, $plain)

    $target = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
    [System.IO.File]::WriteAllBytes($target, $bytes)
    Write-Output "Certificado de prueba creado en $target (no lo versiones)."
}
finally {
    $rsa.Dispose()
}
