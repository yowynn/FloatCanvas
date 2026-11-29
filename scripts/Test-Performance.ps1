[CmdletBinding()]
param(
    [string]$OutputDirectory,
    [string]$ArtworkDirectory,
    [switch]$RequireReferenceArtworks,
    [switch]$NoBuild
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (!$OutputDirectory) { $OutputDirectory = Join-Path $repo 'artifacts/performance' }
$output = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Force $output | Out-Null
if ($ArtworkDirectory) { $ArtworkDirectory = (Resolve-Path -LiteralPath $ArtworkDirectory).Path }
if ($RequireReferenceArtworks) {
    if (!$ArtworkDirectory) { throw 'Reference artwork directory is required.' }
    $hashes = @(Get-ChildItem -LiteralPath $ArtworkDirectory -Recurse -File -Filter '*.floatcanvas' | Get-FileHash -Algorithm SHA256 | ForEach-Object Hash)
    foreach ($digest in @('F885430478FDA99C2424992BD5B271D3786E3C1C950EC91045B206D85A9C3977',
        'AA7850EB44C4B2A660A025C66757982D76551E37C6DCDC98894DCADB08A6E409',
        'B172222B76A5271EEC3D0598E3695D5643DB0E6F57BF1C3C655C48B76EA5F3DE')) {
        if ($digest -notin $hashes) { throw "Missing reference project with SHA-256 $digest" }
    }
}
Push-Location $repo
try {
    $appProject = 'tests/FloatCanvas.AppTests/FloatCanvas.AppTests.csproj'
    $benchProject = 'tests/FloatCanvas.RenderingBenchmarks/FloatCanvas.RenderingBenchmarks.csproj'
    if (!$NoBuild) {
        foreach ($project in $appProject,$benchProject) {
            & dotnet build $project -c Release --nologo
            if ($LASTEXITCODE) { throw "Performance build failed: $project" }
        }
    }
    function Invoke-Check([string]$project, [string[]]$arguments, [string]$log) {
        & dotnet run --no-build -c Release --project $project -- @arguments *> (Join-Path $output $log)
        if ($LASTEXITCODE) {
            Get-Content (Join-Path $output $log) -Tail 20
            throw "Performance check failed: $log"
        }
    }
    $projectArgs = @('--project-performance', $output)
    if ($ArtworkDirectory) { $projectArgs += $ArtworkDirectory }
    Invoke-Check $appProject $projectArgs 'projects.log'
    Invoke-Check $benchProject @('--output', (Join-Path $output 'vectors.json')) 'vectors.log'
    Invoke-Check $appProject @('--isolated-ui-desktop','--canvas-systems-lists-perf', $output) 'lists.log'
    Invoke-Check $appProject @('--isolated-ui-desktop','--audit-ux-only') 'stamps.log'

    $lists = Get-Content (Join-Path $output 'lists.json') -Raw | ConvertFrom-Json
    $picker = @($lists.Results | Where-Object { $_.Count -eq 2000 -and $_.Case -eq 'picker-open-layout' })
    if ($picker.Count -ne 1 -or $picker[0].Samples.Count -lt 30) { throw 'Missing 2,000-group picker samples.' }
    $first = @($lists.Results | Where-Object { $_.Count -eq 2000 -and $_.Case -eq 'picker-first-open-layout' })
    if ($first.Count -ne 1 -or $first[0].Samples.Count -ne 1) { throw 'Missing first-open sample.' }
    $firstMs = $first[0].Samples[0].Ms
    $times = @($picker[0].Samples.Ms | Sort-Object)
    $pickerP95 = $times[[math]::Ceiling(0.95 * $times.Count) - 1]
    $line = Select-String -Path (Join-Path $output 'stamps.log') -Pattern '^AUDIT UX STAMP BUDGET (.+)$' | Select-Object -Last 1
    if (!$line) { throw 'Missing stamp latency measurements.' }
    $stamps = @($line.Matches[0].Groups[1].Value | ConvertFrom-Json | ForEach-Object { $_ })
    if (@($stamps | Where-Object Count -eq 100).Count -ne 1) { throw 'Missing small stamp catalog.' }
    if (@($stamps | Where-Object Count -eq 1000).Count -ne 1) { throw 'Missing large stamp catalog.' }
    $failures = @()
    if ($firstMs -gt 100 -or $pickerP95 -gt 100 -or $lists.LargeListRealized -gt 60) { $failures += 'PERF-007 picker latency or virtualization' }
    foreach ($sample in $stamps) {
        if ($sample.RefreshP95Ms -gt 25 -or $sample.SearchP95IncludingDebounceMs -gt 350 -or $sample.RealizedCount -gt 40) {
            $failures += "PERF-008 catalog $($sample.Count)"
        }
    }
    $vectors = Get-Content (Join-Path $output 'vectors.json') -Raw | ConvertFrom-Json
    if (!$vectors.completed -or $vectors.scenarios.Count -ne 2) { $failures += 'Missing vector scenarios' }
    foreach ($case in $vectors.scenarios) {
        if ($case.FrameMilliseconds.P95 -gt 220) { $failures += "Full vector repaint $($case.Width)" }
    }
    [pscustomobject]@{ FirstOpenMs = $firstMs; PickerP95Ms = $pickerP95; Stamps = $stamps; Failures = $failures } |
        ConvertTo-Json -Depth 6 | Set-Content (Join-Path $output 'ui-budgets.json') -Encoding utf8
    if ($failures.Count) { throw ($failures -join ', ') }
    Write-Host "Performance and pixel budgets passed. Evidence: $output"
}
finally { Pop-Location }
