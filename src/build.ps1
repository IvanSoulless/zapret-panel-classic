$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$folder = Join-Path $PSScriptRoot '.build'
New-Item -ItemType Directory -Force $folder | Out-Null
$zip = Join-Path $folder 'sdk.zip'
$sdk = Join-Path $folder 'sdk'
if (!(Test-Path $zip)) {
    Invoke-WebRequest -UseBasicParsing 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.4022.49/microsoft.web.webview2.1.0.4022.49.nupkg' -OutFile $zip
}
if ((Get-FileHash $zip -Algorithm SHA256).Hash -ne 'ee9de67e5bb9ef3a96c5689b2efc8188e2df160a0e79234c0404243782fde5fb') {throw 'Wrong SDK hash'}
Expand-Archive -LiteralPath $zip -DestinationPath $sdk -Force
python render.py
if ($LASTEXITCODE -ne 0) {throw 'UI build failed'}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$flags = @('/nologo','/optimize+','/langversion:5','/platform:x64','/target:winexe','/codepage:65001','/win32manifest:dpi.manifest','/win32icon:Panel.ico','/resource:page.html,PanelWeb.page',"/out:$folder/FlowLink.exe","/resource:$sdk/runtimes/win-x64/native/WebView2Loader.dll,PanelWeb.Loader.dll")
foreach ($dll in @('System','System.Management','System.Core','System.Windows.Forms','System.Drawing','System.Web.Extensions','System.Security','System.IO.Compression','Microsoft.CSharp')) { $flags += "/r:$dll.dll" }
foreach ($dll in @('Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll')) {
    $flags += "/r:$sdk/lib/net462/$dll"
    $flags += "/resource:$sdk/lib/net462/$dll,PanelWeb.$dll"
}
foreach ($notice in @(Get-ChildItem ../licenses/*.txt)) { $flags += "/resource:$($notice.FullName),FlowLink.License.$($notice.Name)" }
& $compiler @flags ZapretPanel.cs Repair.cs YouTubeDns.cs Classic.cs AppStorage.cs PanelInstance.cs PanelHost.cs UiDialog.cs Version.cs
if ($LASTEXITCODE -ne 0) {throw 'Compilation failed'}
Write-Host "FlowLink.exe: self-contained distribution (system WebView2 runtime required)."
