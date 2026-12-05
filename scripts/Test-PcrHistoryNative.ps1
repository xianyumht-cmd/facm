# Offline Native selection and owner checks against an already-built matching GGman.exe.
param([Parameter(Mandatory=$true)][string]$AssemblyPath)
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') {
    throw 'Run with Windows PowerShell -STA.'
}
Add-Type -AssemblyName System.Windows.Forms
$asm = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $AssemblyPath).Path)
$members = [Reflection.BindingFlags]'Public,NonPublic,Instance'
$static = [Reflection.BindingFlags]'Public,NonPublic,Static'
function New-FixtureObject([string]$name, [object[]]$arguments) {
    $type = $asm.GetType($name, $true)
    [Activator]::CreateInstance($type, $members, $null, $arguments, $null)
}
# Construct the existing managed fake. Supplying it as the only reader keeps the form offline.
$api = New-FixtureObject 'FACM.League.LeaguePlayerSmokeTest+FixtureApi' @('{}','{}',$null,$null,$null,$null)
$budgets = New-FixtureObject 'FACM.Performance.PerformanceBudgetProvider' @()
$service = New-FixtureObject 'FACM.League.LeaguePlayerDataService' @($api,$budgets,$null,$null,$null)
$ui = New-FixtureObject 'FACM.Services.UiTextCatalog' @()
$formType = $asm.GetType('FACM.League.LeaguePlayerForm',$true)
$parameters = $formType.GetConstructors($members)[0].GetParameters()
$session = New-FixtureObject 'FACM.League.LeagueClientSession' @('Fixture',1,12345,'fixture','https','fixture','HN10','TENCENT')
$context = @{ Session=$session; Calls=0; Id=0L; Owner=''; Subject='' }
$current = [System.Management.Automation.LanguagePrimitives]::ConvertTo(
    { return $context.Session }.GetNewClosure(), $parameters[2].ParameterType)
$resultType = $asm.GetType('FACM.League.LeagueEncounterMatchDetailResult',$true)
$response = [Activator]::CreateInstance($resultType,$true)
$status = $resultType.GetField('Status',$members)
$status.SetValue($response,[Enum]::Parse($status.FieldType,'Unavailable'))
$completion = [Activator]::CreateInstance([Threading.Tasks.TaskCompletionSource[int]].GetGenericTypeDefinition().MakeGenericType($resultType))
$completion.SetResult($response)
$read = [System.Management.Automation.LanguagePrimitives]::ConvertTo({
    param($expected,$owner,$subject,$match,$token)
    $context.Calls++
    $context.Id = $match.GameId
    $context.Owner = $owner
    $context.Subject = $subject
    return $completion.Task
}.GetNewClosure(), $parameters[4].ParameterType)
$form = New-FixtureObject 'FACM.League.LeaguePlayerForm' @($service,$ui,$current,$null,$read,$null,$null)
try {
    $type = $form.GetType()
    $list = $type.GetField('_matchesList',$members).GetValue($form)
    $rows = $type.GetField('_rows',$members).GetValue($form)
    $selected = $type.GetMethod('SelectedReplayMatch',$members)
    $first = New-FixtureObject 'FACM.League.LeaguePlayerMatchSummary' @()
    $second = New-FixtureObject 'FACM.League.LeaguePlayerMatchSummary' @()
    $first.GameId = [long]9007199254740993
    $second.GameId = [long]9007199254740992
    # A sorted/filtered projection can have the older match first.
    $rows.Add($second)
    $rows.Add($first)
    $list.VirtualListSize = $rows.Count
    $null = $list.Handle
    if ($null -ne $selected.Invoke($form,$null)) { throw 'Empty selection yielded a match.' }
    $list.Items[1].Selected = $true
    if (![object]::ReferenceEquals($first,$selected.Invoke($form,$null))) {
        throw 'Second displayed row lost its exact selected match.'
    }
    $profile = New-FixtureObject 'FACM.League.LeaguePlayerProfile' @()
    $profile.PuuId = 'fixture-self'
    $type.GetField('_profile',$members).SetValue($form,$profile)
    $type.GetField('_pageSession',$members).SetValue($form,$session)
    $doubleClick = [Windows.Forms.Control].GetMethod('OnDoubleClick',$members)
    $doubleClick.Invoke($list,@([EventArgs]::Empty))
    if ($context.Calls -ne 1 -or $context.Id -ne $first.GameId -or
        $context.Owner -ne 'fixture-self' -or $context.Subject -ne 'fixture-self') {
        throw 'Native double-click lost its selected game or owner.'
    }
    $context.Session = $null
    $doubleClick.Invoke($list,@([EventArgs]::Empty))
    if ($context.Calls -ne 1) { throw 'Stale selection dispatched another detail read.' }
    # Re-enter with a ready synthetic result. Drive the real modal message
    # loop through its own close button and verify the list is usable on return.
    $context.Session = $session
    $first.GameMode = 'ARAM'
    $first.GameDurationSeconds = 1200
    $status.SetValue($response,[Enum]::Parse($status.FieldType,'Ready'))
    $resultType.GetField('Match',$members).SetValue($response,$first)
    $participantType = $asm.GetType('FACM.League.LeaguePlayerMatchParticipant',$true)
    $participantList = [Activator]::CreateInstance([Collections.Generic.List[int]].GetGenericTypeDefinition().MakeGenericType($participantType))
    $resultType.GetField('Participants',$members).SetValue($response,$participantList)
    $scoreboardType = $asm.GetType('FACM.League.LeagueEncounterMatchScoreboardDialog',$true)
    $modal = @{ Seen=$false; Forced=$false; Watch=[Diagnostics.Stopwatch]::StartNew() }
    $timer = [Windows.Forms.Timer]::new()
    $timer.Interval = 40
    $tick = [EventHandler]({
        $dialog = [Windows.Forms.Application]::OpenForms | Where-Object {
            $_.GetType() -eq $scoreboardType
        } | Select-Object -First 1
        if ($null -eq $dialog) { return }
        if ($modal.Watch.ElapsedMilliseconds -gt 3000) {
            $modal.Forced = $true
            $dialog.Close()
        } elseif ($dialog.Visible -and $null -ne $dialog.CancelButton) {
            $modal.Seen = $true
            $dialog.CancelButton.PerformClick()
        }
    }.GetNewClosure())
    $timer.add_Tick($tick)
    try {
        $timer.Start()
        $doubleClick.Invoke($list,@([EventArgs]::Empty))
    } finally {
        $timer.Stop()
        $timer.remove_Tick($tick)
        $timer.Dispose()
    }
    $returned = $type.GetField('_statusLabel',$members).GetValue($form)
    if (!$modal.Seen -or $modal.Forced -or
        $returned.Text -ne $ui.Get('LeaguePlayerMatchDetailReady') -or
        $type.GetField('_replayRunning',$members).GetValue($form) -or
        ![object]::ReferenceEquals($first,$selected.Invoke($form,$null)) -or
        $context.Calls -ne 2 -or $context.Id -ne $first.GameId -or
        $context.Owner -ne 'fixture-self' -or $context.Subject -ne 'fixture-self') {
        throw 'Native scoreboard failed to return to the original selection and release its busy state.'
    }
    Write-Output 'Native ready scoreboard modal return fixture passed.'
    $list.Items[1].Selected = $false
    if ($null -ne $selected.Invoke($form,$null)) { throw 'Cleared selection retained a match.' }

    # Search narrows the choice menu, not the already applied match filter.
    $first.ChampionId = 22
    $first.ChampionName = 'Ashe'
    $first.MatchChampionIds = [int[]]@(22)
    $second.ChampionId = 99
    $second.ChampionName = 'Lux'
    $second.MatchChampionIds = [int[]]@(99)
    $page = New-FixtureObject 'FACM.League.LeaguePlayerMatchPage' @()
    $page.Matches.Add($second)
    $page.Matches.Add($first)
    $type.GetField('_loadedPage',$members).SetValue($form,$page)
    $search = $type.GetField('_championSearch',$members).GetValue($form)
    $checks = $type.GetField('_championChecks',$members).GetValue($form)
    # Without a cached roster, match-wide IDs appear as numeric options.
    $search.Text = '22'
    if ($checks.Items.Count -ne 1 -or $checks.Items[0].ToString() -ne '#22') {
        throw 'Native champion menu lost its offline numeric fallback.'
    }
    $names = [Collections.Generic.Dictionary[int,string]]::new()
    $names.Add(22,'Ashe')
    $names.Add(99,'Lux')
    $service.GetType().GetField('_cachedChampionNames',$members).SetValue($service,$names)
    $search.Text = 'ashe'
    if ($checks.Items.Count -ne 1 -or $checks.Items[0].ToString() -notmatch '^Ashe') {
        throw 'Native champion menu search did not select the expected option.'
    }
    $checks.SetItemChecked(0,$true)
    if ($rows.Count -ne 1 -or ![object]::ReferenceEquals($first,$rows[0])) {
        throw 'Native checked champion filtered to the wrong match.'
    }
    $search.Text = 'lux'
    if ($checks.Items.Count -ne 1 -or $checks.Items[0].ToString() -notmatch '^Lux' -or
        $rows.Count -ne 1 -or ![object]::ReferenceEquals($first,$rows[0])) {
        throw 'Changing choice search reset or switched the applied match filter.'
    }
    $search.Text = 'ashe'
    if (!$checks.GetItemChecked(0)) { throw 'Returning to the option lost its checked state.' }
    $checks.SetItemChecked(0,$false)
    if ($rows.Count -ne 2) { throw 'Unchecking the option did not restore both matches.' }
    Write-Output 'Native champion search and applied filter context passed.'
} finally {
    $form.Dispose()
}
# Reuse the production assembly's existing synthetic data-service checks.
$tests = $asm.GetType('FACM.League.LeaguePlayerSmokeTest',$true)
foreach ($name in @('ValidateHistoryDeadlinesAndSessionCache','ValidateHistoryDetailsAndSparseCompletion','ValidateRemotePlayerHistory')) {
    $tests.GetMethod($name,$static).Invoke($null,$null)
}
Write-Output 'Native virtual-list selection and managed history fixtures passed.'
