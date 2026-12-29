$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    & .\native\Win32Acrylic\build.cmd
    if ($LASTEXITCODE) { throw 'Install Visual Studio C++ x64 build tools and Windows SDK.' }
    dotnet run --project tests -c Release
    if ($LASTEXITCODE) { throw 'Checks failed.' }
    dotnet publish src/Lume -c Release -r win-x64 --self-contained false -o dist
    if ($LASTEXITCODE) { throw 'Publish failed.' }
} finally { Pop-Location }
