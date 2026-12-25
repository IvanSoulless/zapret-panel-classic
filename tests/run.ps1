$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot/../src"
$folder = Join-Path $PWD '.build'
$sdk = Join-Path $folder 'sdk'
if (!(Test-Path "$folder/ZapretPanel.exe")) { throw 'Run src/build.ps1 first' }
python fixtures.py
if ($LASTEXITCODE -ne 0) { throw 'Fixture generation failed' }
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$flags = @('/nologo','/platform:x64','/target:exe','/langversion:5','/codepage:65001','/main:Fixtures',"/out:$folder/Fixture.exe")
foreach ($dll in @('System','System.Management','System.Core','System.Windows.Forms','System.Drawing','System.Web.Extensions','System.Security','System.IO.Compression','Microsoft.CSharp')) { $flags += "/r:$dll.dll" }
foreach ($dll in @('Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll')) {
    $flags += "/r:$sdk/lib/net462/$dll"
    $flags += "/resource:$sdk/lib/net462/$dll,PanelWeb.$dll"
}
& $compiler @flags .build/fixtures/PanelFixture.cs Repair.cs YouTubeDns.cs Classic.cs AppStorage.cs PanelInstance.cs PanelHost.cs UiDialog.cs Version.cs ../tests/Fixture.cs
if ($LASTEXITCODE -ne 0) { throw 'Fixture compilation failed' }
& "$folder/Fixture.exe"
if ($LASTEXITCODE -ne 0) { throw 'Fixture tests failed' }
