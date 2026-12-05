<#
.SYNOPSIS
    Shows the plain text and the encrypted EncryptTrans the portal sends to SBI ePay, to give to SBI support.

.DESCRIPTION
    Reads the SBI settings from Web.config, and SBIEncryptionKey from appSettings.secrets.config,
    in -SiteFolder (the portal's folder on the server), and encrypts exactly as the portal does
    (Payments\SbiEpay.cs: AES-128-ECB, PKCS7, key = the base64-decoded original MEK, base64 output).

    The key itself is never shown: only its length and a short SHA-256 fingerprint, so you can
    check that two copies of the key are the same without showing it.

.EXAMPLE
    .\Get-SbiRequestSample.ps1 -SiteFolder "D:\inetpub\wwwroot\Objections"

.EXAMPLE
    .\Get-SbiRequestSample.ps1 -SiteFolder "D:\inetpub\wwwroot\Objections" -OrderNo K2612051113182525128 -RegNo 123456
#>
param(
    [string]$SiteFolder = (Get-Location).Path,
    [string]$OrderNo,
    [string]$RegNo = 'TEST0001',
    [string]$Amount = '50'
)

$ErrorActionPreference = 'Stop'

function Read-AppSettings([string]$path) {
    $map = @{}
    [xml]$xml = Get-Content -Raw -LiteralPath $path
    foreach ($node in $xml.SelectNodes('//appSettings/add')) {
        $map[$node.GetAttribute('key')] = $node.GetAttribute('value')
    }
    return $map
}

function Protect-SbiText([string]$plain, [string]$keyText) {
    # As the portal (Payments\SbiEpay.cs, Encrypt): AES-128-ECB, PKCS7, key = base64-decoded MEK, base64 out.
    $aes = [System.Security.Cryptography.Aes]::Create()
    $aes.Mode = [System.Security.Cryptography.CipherMode]::ECB
    $aes.Padding = [System.Security.Cryptography.PaddingMode]::PKCS7
    $aes.Key = [Convert]::FromBase64String($keyText)
    $bytes = [Text.Encoding]::UTF8.GetBytes($plain)
    return [Convert]::ToBase64String($aes.CreateEncryptor().TransformFinalBlock($bytes, 0, $bytes.Length))
}

# Self-check against the portal's own code (dummy key, not a real one).
$testKey = 'AAECAwQFBgcICQoLDA0ODw=='
$testPlain = '1002198|DOM|IN|INR|50|NA|https://kpsc.karnataka.gov.in/Objections/Objections/PaymentResponse.aspx|https://kpsc.karnataka.gov.in/Objections/Objections/PaymentResponse.aspx|SBIEPAY|K2612051000001234567|123456|NB|ONLINE|ONLINE'
$testExpected = 'ATF4mWxEdmEvhyxpjhS/tQJIFn9ZsamneerH6sBnE5HZWP3nr9mMubxDwpbgSpo1JwXhpb+RdhOhAx9bBObf5rP++2tA3TYDAWnYzOBmHMAtmzTLGJRVlS5hiEfuEsGJ2TZ8poduzSzX4fRaSloV0KZsKf7B1367E3wnhU65L4zkGwfho1Fh1mwmjkt/gzTsGcXp15w9J0A/gbq5Ew0pZ3ZzfNba7dugudNmbQ+aJwmBxLRKFz0GW3M7k7aNDaO4IWpIHsb2UqV63/dt/0eTT+ce52Tq8qDTC184P8hZFLI='
if ((Protect-SbiText $testPlain $testKey) -ne $testExpected) {
    throw 'Self-check failed: this machine encrypts differently from the portal.'
}

$webConfig = Join-Path $SiteFolder 'Web.config'
$secrets = Join-Path $SiteFolder 'appSettings.secrets.config'
$s = Read-AppSettings $webConfig
$key = (Read-AppSettings $secrets)['SBIEncryptionKey']
if ([string]::IsNullOrWhiteSpace($key)) { throw "SBIEncryptionKey is not set in $secrets" }
$key = $key.Trim()

if ([string]::IsNullOrWhiteSpace($OrderNo)) {
    $OrderNo = 'K' + (Get-Date -Format 'yyMMddHHmmss') + ('{0:D7}' -f (Get-Random -Maximum 10000000))
}

$plain = @(
    $s['SBIMerchantId'], $s['SBIOperatingMode'], $s['SBICountry'], $s['SBICurrency'], $Amount, 'NA',
    $s['SuccessURL'], $s['FailureURL'], $s['SBIAggregatorId'], $OrderNo, $RegNo,
    $s['SBIPayMode'], $s['SBIAccessMedium'], $s['SBITransactionSource']
) | ForEach-Object { "$_".Trim() }
$plain = $plain -join '|'

$encrypted = Protect-SbiText $plain $key

$sha = [System.Security.Cryptography.SHA256]::Create()
$fingerprint = -join ($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($key))[0..3] | ForEach-Object { $_.ToString('x2') })

$lines = @(
    "Payment URL      : $($s['SBIPaymentUrl'])"
    "merchIdVal       : $($s['SBIMerchantId'])"
    "Order number     : $OrderNo"
    ""
    "Plain text (before encryption):"
    $plain
    ""
    "EncryptTrans (encrypted, base64):"
    $encrypted
    ""
    "Encryption       : AES-128-ECB, PKCS7 padding, base64 output; key = the original Merchant"
    "                   Encryption Key (MEK), base64-decoded (16 bytes)"
    "Key used         : $($key.Length) characters, SHA-256 fingerprint $fingerprint (the key itself is not shown)"
)
$lines | ForEach-Object { Write-Output $_ }
