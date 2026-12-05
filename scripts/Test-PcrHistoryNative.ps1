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
    $list.Items[1].Selected = $false
    if ($null -ne $selected.Invoke($form,$null)) { throw 'Cleared selection retained a match.' }
} finally {
    $form.Dispose()
}
# Exercise the compiled Glass host export command without opening a save dialog.
# Two distinct selections share a decimal game ID as they can across regions.
$gate = [pscustomobject]@{ Published = [Collections.Generic.List[string]]::new() }
$publish = [Action[string]]({ param($json) $gate.Published.Add($json) }.GetNewClosure())
$canPublish = [Func[bool]]{ return $true }
$extras = New-FixtureObject 'FACM.Presentation.Glass.UnifiedWorkspaceHistoryExtrasAdapter' @($canPublish,$publish)
$extrasType = $extras.GetType()
$remember = $extrasType.GetMethod('Remember',$members)
$clear = $extrasType.GetMethod('Clear',$members)
$save = $extrasType.GetMethod('SaveMatch',$members)
$regionA = New-FixtureObject 'FACM.League.LeagueEncounterMatchDetailResult' @()
$regionB = New-FixtureObject 'FACM.League.LeagueEncounterMatchDetailResult' @()
$gameId = '9007199254740993'
$allowCheck = [Func[bool]]{ return $true }
try {
    $remember.Invoke($extras,@($gameId,$regionA,$session,'fixture-a'))
    $clear.Invoke($extras,$null)
    $save.Invoke($extras,@($null,$null,$gameId,'fixture-a',$false,$allowCheck))
    if ($gate.Published.Count -ne 0) {
        throw 'Clearing the selected region allowed an old export request to reach the host gate.'
    }
    $remember.Invoke($extras,@($gameId,$regionB,$session,'fixture-b'))
    $save.Invoke($extras,@($null,$null,$gameId,'fixture-a',$false,$allowCheck))
    if ($gate.Published.Count -ne 0) {
        throw 'The same numeric game ID in a new region revived old export eligibility.'
    }
    # The new revision must reach the ordinary owner/session validation, rather than
    # being dropped like the stale command. No live module is attached by design.
    $save.Invoke($extras,@($null,$null,$gameId,'fixture-b',$false,$allowCheck))
    if ($gate.Published.Count -ne 1) { throw 'The current export revision did not reach the host validation.' }
    $status = ConvertFrom-Json $gate.Published[0]
    if ($status.type -ne 'history-match-save' -or $status.id -ne $gameId -or
        $status.revision -ne 'fixture-b' -or $status.status -ne 'unavailable') {
        throw 'The current export revision did not fail closed without a live owner.'
    }
} finally {
    $clear.Invoke($extras,$null)
}
Write-Output 'Glass host same-ID export generation fence passed.'
# Reuse the production assembly's existing synthetic data-service checks.
$tests = $asm.GetType('FACM.League.LeaguePlayerSmokeTest',$true)
foreach ($name in @('ValidateHistoryDeadlinesAndSessionCache','ValidateHistoryDetailsAndSparseCompletion','ValidateRemotePlayerHistory')) {
    $tests.GetMethod($name,$static).Invoke($null,$null)
}
Write-Output 'Native virtual-list selection and managed history fixtures passed.'
