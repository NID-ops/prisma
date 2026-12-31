# Instala o Prisma so para este usuario e cria os atalhos. Nao mexe nos dados (%APPDATA%\Prisma).
$ErrorActionPreference = 'Stop'
$origem = Join-Path (Split-Path $PSScriptRoot) 'Prisma'
$destino = Join-Path $env:LOCALAPPDATA 'Programs\Prisma'
if (Get-Process Prisma -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$destino\*" }) { throw 'Feche o Prisma antes de instalar.' }
New-Item -ItemType Directory -Force $destino | Out-Null
Copy-Item "$origem\*" $destino -Recurse -Force
$nome = 'Prisma.lnk'
$shell = New-Object -ComObject WScript.Shell
foreach ($pasta in [Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('Programs')) {
  # o atalho nasce sem acento e depois ganha o nome certo, porque o WScript.Shell pode trocar o acento
  $tmp = Join-Path $pasta 'Prisma-novo.lnk'
  $a = $shell.CreateShortcut($tmp)
  $a.TargetPath = "$destino\Prisma.exe"; $a.WorkingDirectory = $destino; $a.IconLocation = "$destino\icone.ico"
  $a.Save()
  Move-Item -LiteralPath $tmp -Destination (Join-Path $pasta $nome) -Force
}
"INSTALADO em $destino"
Get-ChildItem $destino -Recurse -File | ForEach-Object { "$($_.Length) $($_.Name)" }
