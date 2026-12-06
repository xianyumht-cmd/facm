<#
.SYNOPSIS
Collects or compares desktop-session League Client process metrics for B1 field trials.
#>
[CmdletBinding(DefaultParameterSetName = 'Capture')]
param(
    [Parameter(ParameterSetName = 'Capture', Mandatory)]
    [ValidateSet('baseline', 'changed', 'restored')]
    [string]$Stage,

    [Parameter(ParameterSetName = 'Capture', Mandatory)]
    [guid]$TrialId,

    [Parameter(ParameterSetName = 'Capture', Mandatory)]
    [ValidatePattern('^[0-9]+(\.[0-9]+){1,4}$')]
    [string]$ClientBuild,

    [Parameter(ParameterSetName = 'Capture', Mandatory)]
    [ValidateSet('landing', 'activity', 'esports', 'skin-recommendations', 'livestream', 'store')]
    [string]$Surface,

    [Parameter(ParameterSetName = 'Capture')]
    [ValidateRange(10, 120)]
    [int]$Seconds = 30,

    [Parameter(ParameterSetName = 'Capture')]
    [ValidateRange(0, 60)]
    [int]$SettleSeconds = 5,

    [Parameter(ParameterSetName = 'Compare', Mandatory)]
    [string[]]$Compare,

    [Parameter(ParameterSetName = 'Test', Mandatory)]
    [switch]$SelfTest
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$Groups = @('LeagueClient', 'LeagueClientUx', 'LeagueClientUxRender')
$MinCoverage = 0.8

function Get-DesktopSample([int]$SessionId) {
    $rows = @{}
    foreach ($group in $Groups) {
        $processes = @(Get-Process -Name $group -ErrorAction SilentlyContinue)
        $entries = @{}
        $complete = $true
        try {
            foreach ($process in $processes) {
                try {
                    if ($process.SessionId -ne $SessionId) { continue }
                    $created = $process.StartTime.ToUniversalTime().Ticks
                    $cpu = $process.TotalProcessorTime.TotalMilliseconds
                    $working = $process.WorkingSet64
                    $private = $process.PrivateMemorySize64
                    if ($process.HasExited) {
                        $complete = $false
                        continue
                    }
                    $entries["$($process.Id)/$created"] = @{
                        Cpu = $cpu
                        Working = $working
                        Private = $private
                    }
                }
                catch [System.ComponentModel.Win32Exception] { $complete = $false }
                catch [System.InvalidOperationException] { $complete = $false }
            }
        }
        finally {
            foreach ($process in $processes) { $process.Dispose() }
        }
        $rows[$group] = @{ Entries = $entries; Complete = $complete }
    }
    return $rows
}

function Get-CpuDelta($Before, $After, [double]$ElapsedMs) {
    if (!$Before.Complete -or !$After.Complete -or $ElapsedMs -le 0) { return $null }
    if ($Before.Entries.Count -eq 0 -or $Before.Entries.Count -ne $After.Entries.Count) { return $null }
    $delta = 0.0
    foreach ($key in $Before.Entries.Keys) {
        if (!$After.Entries.ContainsKey($key)) { return $null }
        $change = $After.Entries[$key].Cpu - $Before.Entries[$key].Cpu
        if ($change -lt 0) { return $null }
        $delta += $change
    }
    return $delta
}

function Test-SamplingCadence([double]$ElapsedMs) {
    # The target is one second. A stalled sampler or a resumed machine must
    # not contribute an unrepresentative long average or falsely raise coverage.
    return ($ElapsedMs -ge 750 -and $ElapsedMs -le 2000)
}

function Add-Observation($Aggregate, $Before, $After, [double]$ElapsedMs) {
    if (!(Test-SamplingCadence $ElapsedMs)) { return $null }
    if ($After.Complete -and $After.Entries.Count -gt 0) {
        $working = 0L
        $private = 0L
        foreach ($entry in $After.Entries.Values) {
            $working += $entry.Working
            $private += $entry.Private
        }
        $Aggregate.MemorySamples++
        $Aggregate.WorkingSum += $working
        $Aggregate.PrivateSum += $private
        $Aggregate.PeakWorking = [Math]::Max($Aggregate.PeakWorking, $working)
    }
    if ($After.Complete) {
        $Aggregate.MinProcesses = [Math]::Min($Aggregate.MinProcesses, $After.Entries.Count)
        $Aggregate.MaxProcesses = [Math]::Max($Aggregate.MaxProcesses, $After.Entries.Count)
    }
    $cpu = Get-CpuDelta $Before $After $ElapsedMs
    if ($null -ne $cpu) {
        $Aggregate.CpuSamples++
        $Aggregate.CpuMs += $cpu
        $Aggregate.ObservedMs += $ElapsedMs
    }
    return $cpu
}

function New-Aggregate {
    return @{
        CpuSamples = 0
        MemorySamples = 0
        CpuMs = 0.0
        ObservedMs = 0.0
        WorkingSum = 0L
        PrivateSum = 0L
        PeakWorking = 0L
        MinProcesses = [int]::MaxValue
        MaxProcesses = 0
    }
}

function Convert-Metrics($Aggregate, [int]$Intervals) {
    $metrics = [ordered]@{
        cpuSamples = $Aggregate.CpuSamples
        memorySamples = $Aggregate.MemorySamples
        minProcesses = $null
        maxProcesses = $null
        cpuPercentOneCore = $null
        averageWorkingSetMiB = $null
        averagePrivateMiB = $null
        peakWorkingSetMiB = $null
    }
    if ($Aggregate.MinProcesses -ne [int]::MaxValue) {
        $metrics.minProcesses = $Aggregate.MinProcesses
        $metrics.maxProcesses = $Aggregate.MaxProcesses
    }
    if ($Aggregate.CpuSamples / $Intervals -ge $MinCoverage) {
        $metrics.cpuPercentOneCore = [Math]::Round(100 * $Aggregate.CpuMs / $Aggregate.ObservedMs, 2)
    }
    if ($Aggregate.MemorySamples / $Intervals -ge $MinCoverage) {
        $metrics.averageWorkingSetMiB = [Math]::Round($Aggregate.WorkingSum / $Aggregate.MemorySamples / 1MB, 2)
        $metrics.averagePrivateMiB = [Math]::Round($Aggregate.PrivateSum / $Aggregate.MemorySamples / 1MB, 2)
        $metrics.peakWorkingSetMiB = [Math]::Round($Aggregate.PeakWorking / 1MB, 2)
    }
    return $metrics
}

function Get-DesktopTotal($Sample) {
    $total = @{ Entries = @{}; Complete = $true }
    foreach ($group in $Groups) {
        $row = $Sample[$group]
        if (!$row.Complete -or $row.Entries.Count -eq 0 -or
            ($group -ne 'LeagueClientUxRender' -and $row.Entries.Count -ne 1)) {
            $total.Complete = $false
            return $total
        }
        foreach ($key in $row.Entries.Keys) { $total.Entries["$group/$key"] = $row.Entries[$key] }
    }
    return $total
}

function Get-FieldCapture {
    if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) {
        throw 'Capture requires Windows. Compare and SelfTest can run with PowerShell on another OS.'
    }
    if ($TrialId -eq [guid]::Empty) { throw 'Use a nonempty trial ID.' }
    $current = Get-Process -Id $PID
    try { $session = $current.SessionId }
    finally { $current.Dispose() }
    if ($session -le 0) { throw 'Run in the interactive Windows session that owns the client.' }
    Start-Sleep -Seconds $SettleSeconds
    $sampleStartedAtUtc = [DateTimeOffset]::UtcNow
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $before = Get-DesktopSample $session
    $beforeTotal = Get-DesktopTotal $before
    $last = $clock.Elapsed.TotalMilliseconds
    $aggregate = @{}
    $discardedCadenceIntervals = 0
    foreach ($group in ($Groups + 'desktopClientTotal')) { $aggregate[$group] = New-Aggregate }
    for ($i = 0; $i -lt $Seconds; $i++) {
        Start-Sleep -Milliseconds 1000
        $after = Get-DesktopSample $session
        $now = $clock.Elapsed.TotalMilliseconds
        $elapsed = $now - $last
        if (!(Test-SamplingCadence $elapsed)) { $discardedCadenceIntervals++ }
        foreach ($group in $Groups) {
            $null = Add-Observation $aggregate[$group] $before[$group] $after[$group] $elapsed
        }
        $afterTotal = Get-DesktopTotal $after
        $null = Add-Observation $aggregate.desktopClientTotal $beforeTotal $afterTotal $elapsed
        $beforeTotal = $afterTotal
        $before = $after
        $last = $now
    }
    $metrics = [ordered]@{}
    foreach ($group in ($Groups + 'desktopClientTotal')) { $metrics[$group] = Convert-Metrics $aggregate[$group] $Seconds }
    return [ordered]@{
        schema = 'hlmd-lobby-field-v1'
        stage = $Stage.ToLowerInvariant()
        trialId = $TrialId.ToString()
        clientBuild = $ClientBuild
        surface = $Surface.ToLowerInvariant()
        sampleStartedAtUtc = $sampleStartedAtUtc.ToString('o')
        sampledAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
        intervals = $Seconds
        discardedCadenceIntervals = $discardedCadenceIntervals
        settleSeconds = $SettleSeconds
        metrics = $metrics
    }
}

function Compare-FieldCaptures($Captures) {
    if ($Captures.Count -ne 3) { throw 'Provide exactly three captures.' }
    $byStage = @{}
    foreach ($capture in $Captures) {
        if ($capture.schema -cne 'hlmd-lobby-field-v1' -or
            $capture.stage -cnotin @('baseline', 'changed', 'restored') -or
            $byStage.ContainsKey($capture.stage)) { throw 'Expected one v1 capture per stage.' }
        if ($capture.trialId -notmatch '^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$' -or
            [guid]$capture.trialId -eq [guid]::Empty -or $capture.clientBuild -notmatch '^[0-9]+(\.[0-9]+){1,4}$' -or
            $capture.surface -cnotin @('landing', 'activity', 'esports', 'skin-recommendations', 'livestream', 'store') -or
            $null -eq $capture.sampledAtUtc -or
            ($capture.intervals -isnot [int] -and $capture.intervals -isnot [long]) -or
            $capture.intervals -lt 10 -or $capture.intervals -gt 120 -or
            ($capture.settleSeconds -isnot [int] -and $capture.settleSeconds -isnot [long]) -or
            $capture.settleSeconds -lt 0 -or $capture.settleSeconds -gt 60) {
            throw 'Invalid capture metadata.'
        }
        $byStage[$capture.stage] = $capture
    }
    $baseline = $byStage.baseline
    foreach ($capture in @($byStage.changed, $byStage.restored)) {
        foreach ($key in @('trialId', 'clientBuild', 'surface', 'intervals', 'settleSeconds')) {
            if ($capture.$key -cne $baseline.$key) { throw "Capture metadata differs: $key." }
        }
    }
    if (([DateTimeOffset]$baseline.sampledAtUtc) -ge ([DateTimeOffset]$byStage.changed.sampledAtUtc) -or
        ([DateTimeOffset]$byStage.changed.sampledAtUtc) -ge ([DateTimeOffset]$byStage.restored.sampledAtUtc)) {
        throw 'Capture timestamps must be in baseline, changed, restored order.'
    }
    $ordered = @($baseline, $byStage.changed, $byStage.restored)
    $started = @($ordered | Where-Object { $null -ne $_.PSObject.Properties['sampleStartedAtUtc'] })
    $windowEvidence = 'legacy_unverified'
    if ($started.Count -gt 0) {
        if ($started.Count -ne $ordered.Count) { throw 'Do not mix captures with and without sampling windows.' }
        $previousEnd = $null
        foreach ($capture in $ordered) {
            if ([string]::IsNullOrWhiteSpace([string]$capture.sampleStartedAtUtc)) { throw 'Invalid sampling window.' }
            $start = [DateTimeOffset]$capture.sampleStartedAtUtc
            $end = [DateTimeOffset]$capture.sampledAtUtc
            if ($start -ge $end) { throw 'Invalid sampling window.' }
            if ($null -ne $previousEnd -and $start -lt $previousEnd) { throw 'Sampling windows overlap.' }
            if (($end - $start).TotalSeconds -lt ($capture.intervals - 2)) {
                throw 'Sampling window is shorter than the claimed one-second intervals.'
            }
            $previousEnd = $end
        }
        $windowEvidence = 'confirmed_disjoint'
    }
    $discardedByStage = [ordered]@{}
    foreach ($capture in $ordered) {
        $property = $capture.PSObject.Properties['discardedCadenceIntervals']
        $discarded = $null
        if ($null -ne $property) {
            $discarded = $property.Value
            if ($discarded -isnot [ValueType] -or $discarded -is [bool] -or
                $discarded -lt 0 -or $discarded -gt $capture.intervals -or
                $discarded -ne [Math]::Floor([double]$discarded)) { throw 'Invalid discarded cadence interval count.' }
        }
        $discardedByStage[$capture.stage] = $discarded
    }
    $result = [ordered]@{}
    foreach ($group in ($Groups + 'desktopClientTotal')) {
        $changes = [ordered]@{}
        foreach ($metric in @('cpuPercentOneCore', 'averageWorkingSetMiB', 'averagePrivateMiB', 'peakWorkingSetMiB')) {
            $values = @{}
            $samples = @{}
            foreach ($capture in $ordered) {
                $row = $capture.metrics.$group
                $used = if ($metric -eq 'cpuPercentOneCore') { $row.cpuSamples } else { $row.memorySamples }
                $value = $row.$metric
                if ($used -isnot [ValueType] -or $used -is [bool] -or $used -lt 0 -or
                    $used -gt $capture.intervals -or $used -ne [Math]::Floor([double]$used)) { throw 'Invalid capture sample count.' }
                $discarded = $discardedByStage[$capture.stage]
                if ($null -ne $discarded -and $used -gt ($capture.intervals - $discarded)) {
                    throw 'Sample count exceeds the intervals remaining after cadence filtering.'
                }
                if ($null -ne $value) {
                    if ($value -isnot [ValueType] -or $value -is [bool] -or
                        [double]::IsNaN($value) -or [double]::IsInfinity($value) -or $value -lt 0 -or
                        $used / $capture.intervals -lt $MinCoverage) { throw 'Invalid or under-sampled metric.' }
                }
                $values[$capture.stage] = $value
                $samples[$capture.stage] = [int]$used
            }
            $first = $values.baseline
            $changed = $values.changed
            $restored = $values.restored
            $changes[$metric] = [ordered]@{
                baseline = $first
                changed = $changed
                restored = $restored
                baselineSamples = $samples.baseline
                changedSamples = $samples.changed
                restoredSamples = $samples.restored
                changedMinusBaseline = $null
                restoredMinusBaseline = $null
            }
            if ($null -ne $first -and $null -ne $changed) {
                $changes[$metric].changedMinusBaseline = [Math]::Round($changed - $first, 2)
            }
            if ($null -ne $first -and $null -ne $restored) {
                $changes[$metric].restoredMinusBaseline = [Math]::Round($restored - $first, 2)
            }
        }
        $result[$group] = $changes
    }
    return [ordered]@{
        schema = 'hlmd-lobby-field-comparison-v1'
        trialId = $baseline.trialId
        clientBuild = $baseline.clientBuild
        surface = $baseline.surface
        samplingWindows = $windowEvidence
        intervalsPerStage = $baseline.intervals
        discardedCadenceIntervalsByStage = $discardedByStage
        metrics = $result
    }
}

function Test-FieldCapture {
    $before = @{ Complete = $true; Entries = @{ '12/1000' = @{ Cpu = 25 } } }
    $after = @{ Complete = $true; Entries = @{ '12/1000' = @{ Cpu = 525; Working = 2MB; Private = 1MB } } }
    $stats = New-Aggregate
    $null = Add-Observation $stats $before $after 1000
    $metrics = Convert-Metrics $stats 1
    if ($metrics.cpuPercentOneCore -ne 50 -or $metrics.peakWorkingSetMiB -ne 2) { throw 'Canonical sample failed.' }
    if ($null -ne (Convert-Metrics $stats 2).cpuPercentOneCore) { throw 'Insufficient samples produced an estimate.' }
    $stalled = New-Aggregate
    foreach ($gap in @(700.0, 2000.01, 15000.0, [double]::NaN, [double]::PositiveInfinity)) {
        $null = Add-Observation $stalled $before $after $gap
    }
    if ($stalled.CpuSamples -ne 0 -or $stalled.MemorySamples -ne 0 -or $stalled.ObservedMs -ne 0) {
        throw 'An off-cadence interval contributed to field metrics.'
    }
    foreach ($gap in @(750.0, 2000.0)) {
        $null = Add-Observation $stalled $before $after $gap
    }
    $resumed = Convert-Metrics $stalled 2
    if ($resumed.cpuSamples -ne 2 -or $resumed.memorySamples -ne 2 -or $resumed.cpuPercentOneCore -ne 36.36) {
        throw 'An on-cadence sample did not resume normally with measured elapsed time.'
    }
    $reusedId = @{ Complete = $true; Entries = @{ '12/2000' = @{ Cpu = 900 } } }
    if ($null -ne (Get-CpuDelta $before $reusedId 1000)) { throw 'A replaced process contributed to CPU.' }
    $empty = @{ Complete = $true; Entries = @{} }
    if ($null -ne (Get-CpuDelta $empty $empty 1000)) { throw 'Absent processes were counted as a zero CPU sample.' }
    $sample = @{ LeagueClient = $after; LeagueClientUx = $after; LeagueClientUxRender = $after }
    $total = Get-DesktopTotal $sample
    if (!$total.Complete -or $total.Entries.Count -ne 3) { throw 'Process groups were lost from the desktop total.' }
    $sample.LeagueClientUxRender = $empty
    if ((Get-DesktopTotal $sample).Complete) { throw 'A desktop total hid the missing renderer group.' }

    $captures = @()
    $stamp = [DateTimeOffset]::UtcNow
    foreach ($stageName in @('baseline', 'changed', 'restored')) {
        $rows = @{}
        foreach ($group in ($Groups + 'desktopClientTotal')) { $rows[$group] = Convert-Metrics $stats 1 }
        $captures += [pscustomobject]@{
            schema = 'hlmd-lobby-field-v1'; stage = $stageName; trialId = '00000000-0000-0000-0000-000000000001'
            clientBuild = '16.23'; surface = 'landing'; intervals = 30; settleSeconds = 5
            sampleStartedAtUtc = $stamp.AddMinutes($captures.Count).AddSeconds(-30).ToString('o')
            sampledAtUtc = $stamp.AddMinutes($captures.Count).ToString('o'); metrics = $rows
            discardedCadenceIntervals = 0
        }
    }
    foreach ($capture in $captures) {
        foreach ($row in $capture.metrics.Values) { $row.cpuSamples = 30; $row.memorySamples = 30 }
    }
    $captures[1].metrics.desktopClientTotal.cpuPercentOneCore = 35
    $captures[1].metrics.LeagueClient.cpuPercentOneCore = $null
    $captures[1].metrics.LeagueClient.cpuSamples = 0
    $decoded = @(
        foreach ($capture in $captures) {
            ConvertTo-Json -InputObject $capture -Depth 8 | ConvertFrom-Json
        }
    )
    $comparison = Compare-FieldCaptures $decoded
    if ($comparison.samplingWindows -cne 'confirmed_disjoint' -or $comparison.intervalsPerStage -ne 30 -or
        $comparison.metrics.desktopClientTotal.cpuPercentOneCore.baselineSamples -ne 30 -or
        $comparison.metrics.LeagueClient.cpuPercentOneCore.changedSamples -ne 0 -or
        $comparison.metrics.LeagueClient.averagePrivateMiB.changedSamples -ne 30 -or
        $comparison.metrics.desktopClientTotal.cpuPercentOneCore.changedMinusBaseline -ne -15 -or
        $comparison.metrics.desktopClientTotal.cpuPercentOneCore.restoredMinusBaseline -ne 0 -or
        $null -ne $comparison.metrics.LeagueClient.cpuPercentOneCore.changedMinusBaseline) {
        throw 'Comparison lost stage direction, restored evidence, or missingness.'
    }
    foreach ($key in @('intervals', 'settleSeconds')) {
        $original = $captures[1].$key
        foreach ($invalid in @($null, [string]$original, ([double]$original + 0.5))) {
            $captures[1].$key = $invalid
            $rejected = $false
            try { $null = Compare-FieldCaptures $captures }
            catch { $rejected = $_.Exception.Message -eq 'Invalid capture metadata.' }
            if (!$rejected) { throw "Non-integer capture metadata was accepted: $key." }
        }
        $captures[1].$key = $original
    }
    $captures[1].discardedCadenceIntervals = 2
    $rejected = $false
    try { $null = Compare-FieldCaptures $captures }
    catch { $rejected = $_.Exception.Message -eq 'Sample count exceeds the intervals remaining after cadence filtering.' }
    if (!$rejected) { throw 'Discarded intervals contributed to reported coverage.' }
    foreach ($row in $captures[1].metrics.Values) {
        if ($row.cpuSamples -gt 28) { $row.cpuSamples = 28 }
        $row.memorySamples = 28
    }
    $captures[2].PSObject.Properties.Remove('discardedCadenceIntervals')
    $cadence = (Compare-FieldCaptures $captures).discardedCadenceIntervalsByStage
    if ($cadence.baseline -ne 0 -or $cadence.changed -ne 2 -or $null -ne $cadence.restored) {
        throw 'Comparison must distinguish known cadence losses from legacy unknown evidence.'
    }
    $captures[1].discardedCadenceIntervals = 31
    $rejected = $false
    try { $null = Compare-FieldCaptures $captures }
    catch { $rejected = $_.Exception.Message -eq 'Invalid discarded cadence interval count.' }
    if (!$rejected) { throw 'An impossible count of discarded intervals was accepted.' }
    $captures[1].discardedCadenceIntervals = 0
    $captures[1].sampleStartedAtUtc = $stamp.AddSeconds(59).ToString('o')
    $rejected = $false
    try { $null = Compare-FieldCaptures $captures }
    catch { $rejected = $_.Exception.Message -eq 'Sampling window is shorter than the claimed one-second intervals.' }
    if (!$rejected) { throw 'A one-second window was accepted for 30 samples.' }
    $captures[1].sampleStartedAtUtc = $stamp.AddSeconds(-1).ToString('o')
    $rejected = $false
    try { $null = Compare-FieldCaptures $captures }
    catch { $rejected = $_.Exception.Message -eq 'Sampling windows overlap.' }
    if (!$rejected) { throw 'Two overlapping sampling stages were compared.' }
    $captures[1].PSObject.Properties.Remove('sampleStartedAtUtc')
    $rejected = $false
    try { $null = Compare-FieldCaptures $captures }
    catch { $rejected = $_.Exception.Message -eq 'Do not mix captures with and without sampling windows.' }
    if (!$rejected) { throw 'Mixed sampling evidence was accepted.' }
    foreach ($capture in @($captures[0], $captures[2])) { $capture.PSObject.Properties.Remove('sampleStartedAtUtc') }
    if ((Compare-FieldCaptures $captures).samplingWindows -cne 'legacy_unverified') {
        throw 'A legacy comparison must not claim verified sampling windows.'
    }
    $captures[1].metrics.desktopClientTotal.cpuSamples = 1
    $rejected = $false
    try { $null = Compare-FieldCaptures $captures }
    catch { $rejected = $_.Exception.Message -eq 'Invalid or under-sampled metric.' }
    if (!$rejected) { throw 'An under-sampled comparison was accepted.' }
    $captures[1].metrics.desktopClientTotal.cpuSamples = 30
    $captures[1].clientBuild = '16.24'
    $rejected = $false
    try { $null = Compare-FieldCaptures $captures }
    catch { $rejected = $_.Exception.Message -eq 'Capture metadata differs: clientBuild.' }
    if (!$rejected) { throw 'Cross-build comparison was accepted.' }
    Write-Output 'HLMD lobby field diagnostic self-test passed.'
}

if ($SelfTest) {
    Test-FieldCapture
}
elseif ($PSCmdlet.ParameterSetName -eq 'Compare') {
    $captures = @(
        foreach ($path in $Compare) {
            $file = Get-Item -LiteralPath $path
            if ($file -isnot [IO.FileInfo] -or $file.Length -gt 65536) { throw 'Invalid capture file.' }
            Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
        }
    )
    Compare-FieldCaptures $captures | ConvertTo-Json -Depth 8
}
else {
    Get-FieldCapture | ConvertTo-Json -Depth 8
}
