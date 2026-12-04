param(
    [string]$OutputPath,
    [switch]$SummaryOnly
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$catalog = Get-Content (Join-Path $root 'docs/storage-catalog.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$files = @(git -C $root ls-files)
if ($LASTEXITCODE -ne 0) { throw 'Storage audit requires a Git checkout.' }
$head = (git -C $root rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve audit commit.' }
$patterns = [ordered]@{
    write = '\bFile\s*\.\s*(?:WriteAll\w*|AppendAll\w*|Create|OpenWrite|Copy|Move|Replace|Delete)\s*\('
    stream = '\b(?:new\s+(?:System\.IO\.)?(?:FileStream|StreamWriter|BinaryWriter)|FileMode\s*\.\s*(?:Create\w*|Append|OpenOrCreate|Truncate)|FileAccess\s*\.\s*(?:Write|ReadWrite))\b'
    directory = '\bDirectory\s*\.\s*(?:CreateDirectory|Move|Delete)\s*\(|\b(?:DirectoryInfo|FileInfo)\b.{0,100}\.(?:Delete|MoveTo|Create)\s*\('
    archive = '\b(?:ExtractToDirectory|ExtractToFile|CreateFromDirectory|ZipArchiveMode\s*\.\s*Create|ZipFile\s*\.\s*Open)\b'
    locations = '\b(?:RuntimePaths|PortablePaths)\s*\.|\b(?:GetFolderPath|GetTempPath|LocalApplicationData|CommonApplicationData|UserDataFolder|CachePath)\b'
    native = '\b(?:MoveFileEx|WritePrivateProfileString|CreateFileW|RegSetValue|RegistryKey\s*\.\s*CreateSubKey)\b'
    browser = '\b(?:localStorage|sessionStorage|indexedDB|CoreWebView2Environment\s*\.\s*CreateAsync)\b'
    script = '\b(?:Set-Content|Add-Content|Out-File|New-Item|Copy-Item|Move-Item|Remove-Item|Expand-Archive|Compress-Archive|Invoke-WebRequest|WriteAllBytes|WriteAllText)\b'
}
$hits = [System.Collections.Generic.List[object]]::new()
$coverage = [System.Collections.Generic.List[object]]::new()
$scanned = 0
$failed = 0
foreach ($path in $files) {
    if ($path -notmatch '^(src|scripts|release|online|cloudbase|\.github/workflows)/' -or
        $path -notmatch '\.(cs|csproj|ps1|json|xml|config|html|js|ts|sql|ya?ml)$') { continue }
    $full = Join-Path $root $path
    $scanned++
    try {
        if ((Get-Item -LiteralPath $full).Length -gt 16MB) { throw 'source exceeds audit budget' }
        $lines = [IO.File]::ReadAllLines($full)
    } catch {
        $failed++
        $coverage.Add([pscustomobject]@{path=$path;status='unread';hits=0})
        continue
    }
    $owners = @($catalog.assets | Where-Object { @($_.owners | Where-Object { $_ -eq $path -or $_ -eq [IO.Path]::GetFileName($path) }).Count -gt 0 } | ForEach-Object id)
    $reviewed = @($catalog.reviewedFiles | Where-Object { $_.path -eq $path } | ForEach-Object reason)
    $scope = if ($path -match '(?i)(SmokeTest|[/-]Test-|/tests?/|check-.*\.ps1$)') {'test-candidate'} elseif ($path -match '^src/') {'runtime-candidate'} else {'deployment-or-service-candidate'}
    $count = 0
    for ($i=0;$i -lt $lines.Length;$i++) {
        $kinds = @($patterns.Keys | Where-Object { $lines[$i] -match $patterns[$_] })
        if ($kinds.Count -eq 0) { continue }
        $count++
        $hits.Add([pscustomobject]@{path=$path;line=$i+1;kinds=$kinds;catalogOwners=$owners;reviewedReasons=$reviewed;scope=$scope})
    }
    $coverage.Add([pscustomobject]@{path=$path;status='read';hits=$count})
}
$unmatched = @($hits | Where-Object { $_.scope -eq 'runtime-candidate' -and $_.catalogOwners.Count -eq 0 -and $_.reviewedReasons.Count -eq 0 } | Group-Object path | Sort-Object Name)
$summary = [ordered]@{head=$head;scanned=$scanned;unread=$failed;hitLines=$hits.Count;unmatchedRuntimeFiles=$unmatched.Count;unmatched=@($unmatched | ForEach-Object { [pscustomobject]@{path=$_.Name;lines=$_.Count} })}
if ($scanned -eq 0) { throw 'No candidate files scanned.' }
if (-not $OutputPath) { $OutputPath = Join-Path ([IO.Path]::GetTempPath()) ('ggman-storage-audit-' + $head.Substring(0,12) + '.json') }
$report = [ordered]@{schema=1;summary=$summary;coverage=@($coverage.ToArray());hits=@($hits.ToArray());limitations='Lexical candidates only; file-level catalog association does not prove each call is reviewed. No source text or user data included. Native libraries and runtime writes require separate review.'}
$report | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $OutputPath -Encoding UTF8
Write-Host ("Storage scan: head={0}; files={1}; unread={2}; hit-lines={3}; unmatched-runtime={4}" -f $head,$scanned,$failed,$hits.Count,$unmatched.Count)
if (-not $SummaryOnly) { $summary.unmatched | ForEach-Object { Write-Host ("STORAGE-REVIEW {0} ({1} candidate lines)" -f $_.path,$_.lines) } }
if ($failed -ne 0) { throw 'Some inventory candidate files were not read.' }

if ($unmatched.Count -ne 0) { throw 'Unassociated runtime storage candidates require catalog review.' }
