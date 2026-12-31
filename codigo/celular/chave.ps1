# Cria a chave que assina o app do celular e copia ela para colar no GitHub (segredo PRISMA_CHAVE).
# O Android so aceita atualizar o Prisma se a versao nova vier assinada com a mesma chave.
# Fica guardada em Documentos\Prisma, protegida pelo Windows: rodar de novo copia a mesma.
param([string]$Arquivo = (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Prisma\chave-do-celular.bin'), [switch]$SemCopiar)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Security
if (-not (Test-Path $Arquivo)) {
  $b = New-Object byte[] 24; $r = [Security.Cryptography.RandomNumberGenerator]::Create(); $r.GetBytes($b); $r.Dispose()
  $senha = -join ($b | ForEach-Object { $_.ToString('x2') })
  $rsa = New-Object Security.Cryptography.RSACng 3072
  $q = New-Object Security.Cryptography.X509Certificates.CertificateRequest 'CN=Prisma', $rsa, ([Security.Cryptography.HashAlgorithmName]::SHA256), ([Security.Cryptography.RSASignaturePadding]::Pkcs1)
  $c = $q.CreateSelfSigned([DateTimeOffset]::Now.AddDays(-1), [DateTimeOffset]::Now.AddYears(30))
  $texto = $senha + ':' + [Convert]::ToBase64String($c.Export('Pfx', $senha))
  New-Item -ItemType Directory -Force (Split-Path $Arquivo) | Out-Null
  [IO.File]::WriteAllBytes($Arquivo, [Security.Cryptography.ProtectedData]::Protect([Text.Encoding]::ASCII.GetBytes($texto), $null, 'CurrentUser'))
  $c.Dispose(); $rsa.Dispose(); 'Chave criada.'
}
if (-not $SemCopiar) {
  Set-Clipboard -Value ([Text.Encoding]::ASCII.GetString([Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($Arquivo), $null, 'CurrentUser')))
  'Chave copiada. Agora cole no GitHub, no campo Secret, com Ctrl+V.'
}
