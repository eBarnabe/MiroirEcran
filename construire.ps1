# Construit MiroirEcran.exe à partir de src\*.cs.
#
# Utilisation : powershell -ExecutionPolicy Bypass -File construire.ps1
# Aucun outil à installer : le compilateur C# fait partie de Windows (.NET Framework 4.x).

$ErrorActionPreference = 'Stop'
$ici = $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $ici 'MiroirEcran.exe'
$icone = Join-Path $ici 'MiroirEcran.ico'

& $csc /nologo /target:winexe /optimize+ /codepage:65001 "/out:$exe" "/win32icon:$icone" `
  "/resource:$icone,MiroirEcran.ico" `
  /reference:System.Windows.Forms.dll /reference:System.Drawing.dll `
  (Get-ChildItem (Join-Path $ici 'src') -Filter *.cs | ForEach-Object FullName)
if ($LASTEXITCODE -ne 0) { throw "La compilation a échoué." }

"Miroir d'écran construit : $exe ($((Get-Item $exe).Length) octets)"
