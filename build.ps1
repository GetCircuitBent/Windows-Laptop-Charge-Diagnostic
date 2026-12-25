# Builds ChargeDiagnostic.exe, then the installer that contains it, with the compiler that ships with Windows.
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$fonts = "$PSScriptRoot\assets\fonts"
$common = @(
    '/nologo', '/target:winexe', '/optimize+',
    "/win32icon:$PSScriptRoot\assets\logos\gcb-cat.ico",
    "/resource:$fonts\VCR_OSD_MONO.ttf,VCR_OSD_MONO.ttf", "/resource:$fonts\Saira-Regular.ttf,Saira-Regular.ttf",
    '/r:System.Management.dll', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Core.dll', '/r:Microsoft.CSharp.dll',
    "$PSScriptRoot\Shared.cs"
)

& $csc "/out:$PSScriptRoot\ChargeDiagnostic.exe" $common "$PSScriptRoot\ChargeDiagnostic.cs"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

& $csc "/out:$PSScriptRoot\WindowsLaptopChargeDiagnosticSetup.exe" $common `
    "/resource:$PSScriptRoot\ChargeDiagnostic.exe,ChargeDiagnostic.exe" `
    "/resource:$PSScriptRoot\LICENSE,LICENSE.txt" "/resource:$fonts\Saira-OFL.txt,Saira-OFL.txt" `
    "$PSScriptRoot\Setup.cs"
exit $LASTEXITCODE
