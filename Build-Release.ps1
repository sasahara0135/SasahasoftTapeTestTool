# Builds the win-x64 self-contained (.NET runtime included) executable into .\ReleaseBuild
$ErrorActionPreference = 'Stop'

$project = Join-Path $PSScriptRoot 'SasahasoftTapeTestTool.csproj'
$output = Join-Path $PSScriptRoot 'ReleaseBuild'

New-Item -ItemType Directory -Path $output -Force | Out-Null

# DebugType=none keeps local source paths out of the distributed binary.
dotnet publish $project -c Release -r win-x64 --self-contained true `
	-p:PublishSingleFile=true `
	-p:IncludeNativeLibrariesForSelfExtract=true `
	-p:DebugType=none `
	-p:DebugSymbols=false `
	-o $output
if ($LASTEXITCODE -ne 0) {
	Write-Error "dotnet publish failed (exit code $LASTEXITCODE)."
	exit $LASTEXITCODE
}

foreach ($name in 'LICENSE.txt', 'README.md', 'Header.md') {
	Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $output -Force
}

Write-Host "Build completed: $output"
