# Builds ChargeDiagnostic.exe with the compiler that ships with Windows.
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$fonts = "$PSScriptRoot\assets\fonts"
& $csc /nologo /target:winexe /optimize+ "/out:$PSScriptRoot\ChargeDiagnostic.exe" `
    "/win32icon:$PSScriptRoot\assets\logos\gcb-cat.ico" `
    "/resource:$fonts\VCR_OSD_MONO.ttf,VCR_OSD_MONO.ttf" "/resource:$fonts\Saira-Regular.ttf,Saira-Regular.ttf" `
    /r:System.Management.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll `
    "$PSScriptRoot\ChargeDiagnostic.cs"
exit $LASTEXITCODE
