$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    dotnet build -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    & .\tests\bin\Release\net48\ConverterTests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Converter checks failed.' }

    $output = New-Item -ItemType Directory -Force -Path 'artifacts\release'
    $exe = Join-Path $output.FullName 'WTFullUnitNameConverter.exe'
    $readme = Join-Path $output.FullName 'Readme.txt'
    Copy-Item -LiteralPath 'src\bin\Release\net48\WTFullUnitNameConverter.exe' -Destination $exe
    $guide = (Get-Content -LiteralPath README.md -Encoding UTF8 -Raw) -split '(?m)^## Development', 2
    $text = $guide[0] -replace '(?m)^#+ |^```(?:bat)?\r?\n|\*\*|`', ''
    Set-Content -LiteralPath $readme -Value $text.TrimEnd() -Encoding UTF8
    Compress-Archive -LiteralPath $exe,$readme -DestinationPath 'artifacts\WTFullUnitNameConverter-release.zip' -Force
}
finally {
    Pop-Location
}
