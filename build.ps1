param([switch]$Test, [string]$Compiler = "$env:ProgramFiles\Windhawk\Compiler\bin\clang++.exe")
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    New-Item -ItemType Directory -Force bin | Out-Null
    if (!(Test-Path -LiteralPath $Compiler)) { throw "Pass -Compiler with the full path to LLVM-MinGW clang++.exe" }
    & $Compiler --target=x86_64-w64-mingw32 -std=c++23 -O2 -shared -static -D_WIN32_WINNT=0x0A00 -DWINVER=0x0A00 -DUNICODE -D_UNICODE -include windows.h src\Petals.cpp -ld2d1 -ld3d11 -ldcomp -ldwmapi -luser32 -lole32 -loleaut32 -lshell32 -lwtsapi32 -lshcore -o bin\BloomWeather.dll
    if ($LASTEXITCODE) { throw 'Petal engine build failed' }
    $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    $flags = @('/nologo','/platform:x64','/optimize+','/win32icon:assets\Sakura.ico',
        '/resource:assets\SakuraAtlas.png,atlas','/resource:assets\Solo.png,solo',
        '/resource:assets\Play.png,play','/resource:assets\Games.png,games',
        '/resource:assets\Emotes.png,emotes','/resource:bin\BloomWeather.dll,weather',
        '/resource:THIRD_PARTY_NOTICES.txt,notices')
    & $csc @flags /target:winexe /out:bin\Sakura.exe src\Sakura.cs
    if ($LASTEXITCODE) { throw 'Pet build failed' }
    if ($Test) {
        & $csc @flags /target:exe /define:PET_TESTS /main:PetTest /out:bin\Checks.exe src\Sakura.cs tests\Checks.cs
        if ($LASTEXITCODE) { throw 'Test build failed' }
        & .\bin\Checks.exe
        if ($LASTEXITCODE) { throw 'Checks failed' }
    }
} finally { Pop-Location }
