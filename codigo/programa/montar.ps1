# Monta o programa na pasta Prisma. Precisa dos arquivos do WebView2 em programa\webview2.
$ErrorActionPreference = 'Stop'
$raiz = Split-Path $PSScriptRoot
$saida = Join-Path $raiz 'Prisma'
$w = Join-Path $PSScriptRoot 'webview2'
New-Item -ItemType Directory -Force "$saida\telas" | Out-Null
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ `
  "/out:$saida\Prisma.exe" "/win32icon:$raiz\icone\icone.ico" "/win32manifest:$PSScriptRoot\Prisma.manifest" `
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll `
  "/r:$w\Microsoft.Web.WebView2.Core.dll" "/r:$w\Microsoft.Web.WebView2.WinForms.dll" /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Xml.dll /r:System.Security.dll "$PSScriptRoot\Prisma.cs" "$PSScriptRoot\Planilha.cs" "$PSScriptRoot\Atualizacao.cs"
if ($LASTEXITCODE) { throw 'O programa nao compilou.' }
Copy-Item "$w\*.dll" $saida -Force
Copy-Item "$w\LICENSE.txt" "$saida\WebView2-licenca.txt" -Force
Copy-Item "$raiz\prototipo-gastos.html" "$saida\telas\index.html" -Force
Copy-Item "$raiz\icone\icone.ico" $saida -Force
Copy-Item "$PSScriptRoot\modelo.zip" $saida -Force
Get-ChildItem $saida -Recurse -File | ForEach-Object { "$($_.Length) $($_.FullName.Substring($saida.Length + 1))" }
