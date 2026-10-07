$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$references = @('System.dll','System.Core.dll','System.Net.Http.dll','System.Web.Extensions.dll','System.Security.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Xaml.dll','WPF/WindowsBase.dll','WPF/PresentationCore.dll','WPF/PresentationFramework.dll')
$arguments = @('/nologo','/target:winexe','/optimize+','/out:ClashPet.exe','/resource:Pet.xaml,Pet.xaml')
foreach ($reference in $references) { $arguments += '/reference:' + (Join-Path $framework $reference) }
Push-Location $PSScriptRoot
try {
    & (Join-Path $framework 'csc.exe') @arguments Pet.cs Core.cs
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
    Write-Output 'Built ClashPet.exe'
} finally { Pop-Location }
