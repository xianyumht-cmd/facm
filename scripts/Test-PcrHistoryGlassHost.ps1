# Offline export command checks against an already-built Glass GGman.exe.
param([Parameter(Mandatory=$true)][string]$AssemblyPath)
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') {
    throw 'Run with Windows PowerShell -STA.'
}
Add-Type -AssemblyName System.Windows.Forms
$asm = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $AssemblyPath).Path)
$members = [Reflection.BindingFlags]'Public,NonPublic,Instance'
function New-FixtureObject([string]$name, [object[]]$arguments) {
    $type = $asm.GetType($name, $true)
    [Activator]::CreateInstance($type, $members, $null, $arguments, $null)
}
$session = New-FixtureObject 'FACM.League.LeagueClientSession' @('Fixture',1,12345,'fixture','https','fixture','HN10','TENCENT')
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
$regionalFixture = $asm.GetType('FACM.Presentation.Glass.UnifiedWorkspaceRegionalDetailFixture',$true)
$regionalFixture.GetMethod('Run',[Reflection.BindingFlags]'NonPublic,Static').Invoke($null,$null)
Write-Output 'Glass host delayed same-ID regional detail fixture passed.'
