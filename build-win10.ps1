$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    New-Item -ItemType Directory -Force -Path scratch,dist | Out-Null
    & .\native\Win32Acrylic\build.cmd
    if ($LASTEXITCODE) {throw 'Native build failed'}
    dotnet publish src/Lume -c Release -r win-x64 --self-contained true -p:FoxdropTarget=Win10 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o scratch/package10
    if ($LASTEXITCODE) {throw 'Publish failed'}
    $exe=Join-Path $PSScriptRoot 'scratch/package10/Foxdrop.exe'
    $verify=Start-Process -FilePath $exe -ArgumentList '--verify-package' -Wait -WindowStyle Hidden -PassThru
    if ($verify.ExitCode -ne 0) {throw 'Package validation failed'}
    Copy-Item $exe dist/Foxdrop-Setup-Win10.exe
} finally {Pop-Location}
