# Builds ChargeDiagnostic.exe with the compiler that ships with Windows.
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:winexe /optimize+ "/out:$PSScriptRoot\ChargeDiagnostic.exe" /r:System.Management.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll "$PSScriptRoot\ChargeDiagnostic.cs"
exit $LASTEXITCODE
