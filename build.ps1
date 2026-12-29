$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    & .\native\Win32Acrylic\build.cmd
    if ($LASTEXITCODE) { throw 'Install Visual Studio C++ x64 build tools and Windows SDK.' }
    dotnet run --project tests -c Release
    if ($LASTEXITCODE) { throw 'Checks failed.' }
    $folder=Join-Path $PSScriptRoot 'src\Lume\obj\setup-stage'
    New-Item -ItemType Directory -Path 'dist' -Force | Out-Null
    dotnet publish src/Lume -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o $folder
    if ($LASTEXITCODE) { throw 'Publish failed.' }
    $exe=Join-Path $folder 'Foxdrop.exe'
    $verify=Start-Process -FilePath $exe -ArgumentList '--verify-package' -Wait -WindowStyle Hidden -PassThru
    if ($verify.ExitCode -ne 0) { throw 'Package validation failed.' }
    Copy-Item $exe 'dist\Foxdrop-Setup.exe'
} finally { Pop-Location }
