# Monta a pasta "publicar" com o que vai para o GitHub. Nao envia nada.
# A versao vem do Prisma.cs. Para tudo se achar algum nome dos dados de verdade nos arquivos.
param([Parameter(Mandatory=$true)][string]$Notas)
$ErrorActionPreference = 'Stop'
$raiz = Split-Path $PSScriptRoot; $pub = Join-Path $raiz 'publicar'; $u = New-Object Text.UTF8Encoding $false
$v = [regex]::Match([IO.File]::ReadAllText("$PSScriptRoot\Prisma.cs"), 'AssemblyVersion\("(\d+\.\d+\.\d+)\.0"\)').Groups[1].Value
if (-not $v) { throw 'Nao achei a versao no Prisma.cs.' }
& "$PSScriptRoot\montar.ps1" | Out-Null

# nomes que o proprio programa usa e que tambem aparecem nos dados
$comuns = @(Get-Content "$PSScriptRoot\palavras-comuns.txt" -Encoding UTF8 | Where-Object { $_ })
$nomes = @(); $f = Join-Path $env:APPDATA 'Prisma\dados.json'
if (Test-Path $f) {
  $d = [IO.File]::ReadAllText($f) | ConvertFrom-Json
  $nomes = @($d.items.desc) + @($d.fixed.desc) + @($d.pais.desc) + @($d.metas.desc) + @($d.invs.desc) + @($d.invs.info) + @($d.viagens.desc)
  if ($d.perfis) { $nomes += @($d.perfis.PSObject.Properties.Value.nome) }
  if ($d.icones) { $nomes += $d.icones.PSObject.Properties.Name }
  $nomes = @($nomes | Where-Object { $_ -and $_.Length -gt 3 } | Sort-Object -Unique | Where-Object { $comuns -notcontains $_ })
}
$nomes += $env:USERNAME
$textos = @("$raiz\prototipo-gastos.html") + @(Get-ChildItem $PSScriptRoot -File | Where-Object { $_.Extension -in '.cs', '.ps1', '.manifest', '.txt' } | ForEach-Object FullName) + @(Get-ChildItem "$raiz\celular", "$raiz\github" -Recurse -File | Where-Object { $_.Extension -ne '.png' } | ForEach-Object FullName)
$achei = foreach ($a in $textos) {
  $t = [regex]::Replace([IO.File]::ReadAllText($a), 'base64,[A-Za-z0-9+/=]+', '')
  foreach ($n in $nomes) { if ($t.IndexOf($n, [StringComparison]::OrdinalIgnoreCase) -ge 0) { "$(Split-Path $a -Leaf): $n" } }
}
if ($achei) { throw "Achei nomes dos seus dados. Nada foi montado.`n$($achei -join "`n")" }

New-Item -ItemType Directory -Force "$pub\pacotes", "$pub\codigo\icone", "$pub\codigo\programa\webview2" | Out-Null
$zip = "$pub\pacotes\Prisma-$v.zip"; if (Test-Path $zip) { Remove-Item $zip -Confirm:$false }
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$z = [IO.Compression.ZipFile]::Open($zip, 'Create'); $base = "$raiz\Prisma\"
try { Get-ChildItem $base -Recurse -File | ForEach-Object { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, $_.FullName, $_.FullName.Substring($base.Length).Replace('\', '/')) } } finally { $z.Dispose() }

& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ "/out:$pub\Instalar-Prisma.exe" `
  "/win32icon:$raiz\icone\icone.ico" "/win32manifest:$PSScriptRoot\Prisma.manifest" "/resource:$zip,pacote.zip" /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll `
  /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll "$PSScriptRoot\Instalador.cs" "$PSScriptRoot\Atualizacao.cs"
if ($LASTEXITCODE) { throw 'O instalador nao compilou.' }

$j = [ordered]@{ versao = $v; notas = $Notas; arquivo = "Prisma-$v.zip"; sha256 = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower() } | ConvertTo-Json
[IO.File]::WriteAllText("$pub\versao.json", $j, $u)
Copy-Item "$PSScriptRoot\LEIAME.md" "$pub\README.md" -Force
Copy-Item "$raiz\prototipo-gastos.html" "$pub\codigo" -Force
Copy-Item "$raiz\icone\*" "$pub\codigo\icone" -Force
Copy-Item "$PSScriptRoot\*" "$pub\codigo\programa" -Recurse -Force
Copy-Item "$raiz\celular" "$pub\codigo" -Recurse -Force
New-Item -ItemType Directory -Force "$pub\.github\workflows" | Out-Null; Copy-Item "$raiz\github\android.yml" "$pub\.github\workflows" -Force
Get-ChildItem $pub -Recurse -File | ForEach-Object { "$($_.Length) $($_.FullName.Substring($pub.Length + 1))" }
