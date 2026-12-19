param([switch]$Test, [switch]$LiveTest)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    $mi = (Get-ChildItem "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\Microsoft.Management.Infrastructure" -Filter 'Microsoft.Management.Infrastructure.dll' -Recurse | Select-Object -First 1).FullName
    $options = @('/nologo','/optimize+','/platform:x64','/codepage:65001',"/lib:$fx\WPF",'/r:WindowsBase.dll','/r:PresentationCore.dll','/r:PresentationFramework.dll','/r:System.Xaml.dll')
    & "$fx\csc.exe" @options /out:Icon.exe Icon.cs Art.cs
    if ($LASTEXITCODE) { throw 'Icon compilation failed.' }
    & .\Icon.exe
    if ($LASTEXITCODE) { throw 'Icon generation failed.' }
    $source = @("/r:$mi",'/resource:Window.xaml,Window.xaml','/win32manifest:App.manifest','/win32icon:Campus.ico','Desktop.cs','Ras.cs','Network.cs','Routing.cs','Provider.cs','Setup.cs','Art.cs','Preferences.cs','RulesEditor.cs')
    & "$fx\csc.exe" @options /target:winexe /out:Campus.exe @source
    if ($LASTEXITCODE) { throw 'App compilation failed.' }
    if ($Test -or $LiveTest) {
        & "$fx\csc.exe" @options /out:Tests.exe /main:Campus.Tests @source Tests.cs RouteTests.cs SetupTests.cs
        if ($LASTEXITCODE) { throw 'Test compilation failed.' }
        if ($LiveTest) { & .\Tests.exe --live } else { & .\Tests.exe }
        if ($LASTEXITCODE) { throw 'Tests failed.' }
    }
} finally { Pop-Location }
