$ErrorActionPreference = 'Stop'
trap {
  $failedLine = $_.InvocationInfo.ScriptLineNumber
  $detail = $_.Exception.Message.Replace('%', '%25').Replace("`r", '%0D').Replace("`n", '%0A')
  Write-Host "::error file=scripts/Test-UnifiedWorkspaceBrowser.ps1,line=${failedLine}::$detail"
  throw
}
$asset = 'src/FACM/Presentation/Glass/GGman-Unified-Workspace.html'
$source = Get-Content -LiteralPath $asset -Raw -Encoding utf8
# The compact interface must be action-first without losing bridge controls.
$tiles = @([regex]::Matches($source, '<button class="tile(?: subroute)?"[\s\S]*?</button>'))
$homeSource = [regex]::Match($source, '<section id="home">[\s\S]*?</section>').Value
$moreSource = [regex]::Match($source, '<section id="other"[^>]*>[\s\S]*?</section>').Value
$homeTiles = @([regex]::Matches($homeSource, '<button class="tile"'))
$moreRoutes = @([regex]::Matches($moreSource, '<button class="tile" data-route="([^"]+)"') | ForEach-Object { $_.Groups[1].Value })
if ($homeTiles.Count -ne 4 -or $moreRoutes.Count -ne 23 -or @($moreRoutes | Sort-Object -Unique).Count -ne 23 -or
    @([regex]::Matches($moreSource, '<button class="tile subroute"')).Count -ne 14 -or
    $tiles.Count -ne 41 -or @($tiles | Where-Object { $_.Value.Contains('<small>') }).Count) {
  throw 'Launcher or browse cards regressed to redundant subcaptions.'
}
$repairActions = @([regex]::Matches($source, '<div class="tool-row"><button[^>]*data-repair-action="([^"]+)"') | ForEach-Object { $_.Groups[1].Value })
$expectedRepairActions = @('window','auto','window-pin','window-unpin','window-center','window-next-monitor','window-smaller','window-larger','window-save-placement','window-load-placement','window-borderless','window-opacity-85','window-opacity-70','window-appearance-reset','window-reset','queue-minimize','queue-tray','queue-restore','launch-recovery','ux-status','ux-low-on','ux-low-off','ux-motion-on','ux-motion-off','ux-unload-on','ux-unload-off','ux-preview-on','ux-preview-off','ux-audio-status','ux-lobby-music-on','ux-lobby-music-off','ux-login-music-on','ux-login-music-off','ux-selection-music-on','ux-selection-music-off','ux-friend-toast-status','ux-friend-toast-on','ux-friend-toast-off','ux-notifications-status','ux-esports-off','ux-esports-on','ux-collections-off','ux-collections-on','ux-invites-block','ux-invites-allow', 'ux-communication-status', 'ux-chat-premade', 'ux-chat-team', 'ux-chat-all', 'ux-emotes-on', 'ux-emotes-silent', 'ux-emotes-off', 'ux-enemy-emotes-hide', 'ux-enemy-emotes-show','settlement','restart','crash-watch','client-incidents','inspect-local-dump','exit')
if ($repairActions.Count -ne $expectedRepairActions.Count -or
    @(Compare-Object -ReferenceObject ($expectedRepairActions | Sort-Object) -DifferenceObject ($repairActions | Sort-Object) -CaseSensitive).Count) {
  throw 'Repair direct-action allowlist mismatch.'
}
if (-not $source.Contains('main>section:not(#home)>h2{display:none}') -or
    $source.Contains('轻触即可进入') -or
    $source.Contains('游戏运行时禁止上传')) {
  throw 'Compact title, instruction, or game-lobby upload copy contract regressed.'
}
if (-not $source.Contains('window.GGmanUnifiedShell={setMode:setMode') -or -not $source.Contains('</body>')) { throw 'Missing unified HTML router.' }
$programFilesX86 = [Environment]::GetFolderPath('ProgramFilesX86')
$programFiles = [Environment]::GetFolderPath('ProgramFiles')
$edge = @(
  (Join-Path $programFilesX86 'Microsoft\Edge\Application\msedge.exe'),
  (Join-Path $programFiles 'Microsoft\Edge\Application\msedge.exe')
) | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
if (-not $edge) { throw 'Edge missing from Windows visual runner.' }
$target = New-Item -ItemType Directory -Path 'artifacts/Visual-Checks' -Force
Add-Type -AssemblyName System.Drawing

function Wait-VisualPng([string]$Path, [string]$Label) {
  # Edge is a GUI executable; it can finish writing after the invocation returns.
  # A plateau in file size is not proof that the output stream is closed.
  $clock = [System.Diagnostics.Stopwatch]::StartNew()
  $iend = '00-00-00-00-49-45-4E-44-AE-42-60-82'
  $lastState = 'not created'
  do {
    if (Test-Path -LiteralPath $Path -PathType Leaf) {
      $stream = $null
      try {
        $stream = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::None)
        $lastState = "$($stream.Length) bytes; PNG not complete"
        if ($stream.Length -gt 1536) {
          $null = $stream.Seek(-12, [System.IO.SeekOrigin]::End)
          $footer = [byte[]]::new(12)
          if ($stream.Read($footer, 0, $footer.Length) -eq $footer.Length -and [System.BitConverter]::ToString($footer) -eq $iend) { return }
        }
      } catch [System.IO.IOException] {
        $lastState = 'not yet exclusively readable'
      } finally {
        if ($null -ne $stream) { $stream.Dispose() }
      }
    }
    Start-Sleep -Milliseconds 250
  } while ($clock.Elapsed.TotalSeconds -lt 25)
  throw "${Label} screenshot missing or incomplete (25 s; $lastState)."
}

function Clear-VisualPng([string]$Path) {
  if (Test-Path -LiteralPath $Path) { Remove-Item -LiteralPath $Path -Force }
}
$cases = @(
  @{ Mode='home'; Width=342; Height=410; Tag='home-v2-collapsed' },
  @{ Mode='home'; Width=420; Height=400 },
  @{ Mode='more'; Width=440; Height=560; Tag='browse-compact' },
  @{ Mode='more'; Width=762; Height=510; Tag='sidebar-expanded' },
  @{ Mode='more'; Width=1143; Height=765; Dpi=1.5; Tag='sidebar-dpi150' },
  @{ Mode='client-status'; Width=440; Height=370; Tag='status-compact' },
  @{ Mode='repair'; Width=520; Height=530; Tag='repair-compact' },
  @{ Mode='postgame-settings'; Width=490; Height=450; Tag='postgame-compact' },
  @{ Mode='dashboard'; Width=660; Height=680 },
  @{ Mode='quicktools'; Width=630; Height=650 },
  @{ Mode='matchmaking-settings'; Width=640; Height=740 },
  @{ Mode='auto-selection'; Width=600; Height=680 },
  @{ Mode='postgame-settings'; Width=580; Height=610 },
  @{ Mode='presence'; Width=620; Height=730 },
  @{ Mode='repair'; Width=620; Height=710 },
  @{ Mode='live'; Width=680; Height=760 },
  @{ Mode='player'; Width=680; Height=760 },
  @{ Mode='mayhem'; Width=680; Height=760 },
  @{ Mode='recommendation'; Width=680; Height=760 },
  @{ Mode='cloud-sync'; Width=630; Height=740 },
  @{ Mode='updates'; Width=640; Height=730 },
  @{ Mode='cloud-sync'; Width=420; Height=620 },
  @{ Mode='updates'; Width=420; Height=620 },
  @{ Mode='cleanup'; Width=680; Height=760 },
  @{ Mode='cleanup'; Width=420; Height=620 },
  @{ Mode='profile'; Width=660; Height=730 },
  @{ Mode='profile'; Width=420; Height=620 },
  @{ Mode='advanced-tools'; Width=680; Height=760 },
  @{ Mode='advanced-tools'; Width=420; Height=620 },
  @{ Mode='quick-messages'; Width=680; Height=760 },
  @{ Mode='quick-messages'; Width=420; Height=620 },
  @{ Mode='bench'; Width=660; Height=730 },
  @{ Mode='bench'; Width=420; Height=620 },
  @{ Mode='dashboard-advanced'; Width=700; Height=760 },
  @{ Mode='dashboard-advanced'; Width=420; Height=620 },
  @{ Mode='profile-customization'; Width=690; Height=760 },
  @{ Mode='profile-customization'; Width=420; Height=620 },
  @{ Mode='player-advanced'; Width=740; Height=790 },
  @{ Mode='player-advanced'; Width=420; Height=620 },
  @{ Mode='player-advanced'; Width=680; Height=820; Tag='player-advanced-extras' },
  @{ Mode='player-advanced'; Width=420; Height=680; Tag='player-region-narrow' },
  # Emulate Windows display scale factors. Physical window dimensions remain
  # realistic while the Chromium CSS viewport is reduced at 125–200% DPI.
  @{ Mode='home'; Width=525; Height=500; Dpi=1.25; Tag='home-dpi125' },
  @{ Mode='home'; Width=630; Height=600; Dpi=1.50; Tag='home-dpi150' },
  @{ Mode='home'; Width=840; Height=800; Dpi=2.00; Tag='home-dpi200' },
  @{ Mode='bench'; Width=525; Height=775; Dpi=1.25; Tag='bench-dpi125' },
  @{ Mode='advanced-tools'; Width=630; Height=900; Dpi=1.50; Tag='advanced-dpi150' },
  @{ Mode='cleanup'; Width=840; Height=840; Dpi=2.00; Tag='cleanup-dpi200' },
  @{ Mode='quick-messages'; Width=840; Height=840; Dpi=2.00; Tag='quick-dpi200' }
)
foreach ($scene in $cases) {
  $mode = $scene.Mode
  $caseName = if ($scene.Tag) { [string]$scene.Tag } else { "$mode-w$($scene.Width)-h$($scene.Height)" }
  $htmlPath = Join-Path $target.FullName "unified-$caseName.html"
  $imagePath = Join-Path $target.FullName "unified-$caseName.png"
  $visualProbe = @'
<script>
window.GGmanUnifiedShell.setMode('SCENE','SCENE');
var shell = document.getElementById('shell');
var main = document.querySelector('main');
var secondaryScrollOwners = main ? Array.from(main.querySelectorAll('*')).filter(function(node) {
  var overflow = window.getComputedStyle(node).overflowY;
  return (overflow === 'auto' || overflow === 'scroll') && node.scrollHeight > node.clientHeight + 2;
}) : [];
var documentFits = document.documentElement.scrollWidth <= window.innerWidth + 2 &&
  document.documentElement.scrollHeight <= window.innerHeight + 2 &&
  document.body.scrollHeight <= window.innerHeight + 2 &&
  shell.scrollWidth <= shell.clientWidth + 2 &&
  main && main.scrollWidth <= main.clientWidth + 2 &&
  secondaryScrollOwners.length === 0;
var marker = document.createElement('span');
marker.style.cssText = 'position:fixed;left:0;top:0;width:10px;height:10px;z-index:2147483647;background:' +
  (documentFits ? '#00ff00' : '#ff0000');
document.body.appendChild(marker);
</script>
'@
  $visualProbe = $visualProbe.Replace('SCENE', $mode)
  $page = $source.Replace('</body>', $visualProbe + '</body>')
  Set-Content -LiteralPath $htmlPath -Value $page -Encoding utf8 -NoNewline
  $uri = ([System.Uri]::new($htmlPath)).AbsoluteUri
  $profile = Join-Path $env:RUNNER_TEMP "ggman-unified-$caseName"
  $windowSize = "$($scene.Width),$($scene.Height)"
  $edgeArgs = @('--headless=new','--disable-gpu','--no-first-run','--no-default-browser-check','--hide-scrollbars',"--user-data-dir=$profile","--screenshot=$imagePath","--window-size=$windowSize")
  if ($scene.Dpi) { $edgeArgs += "--force-device-scale-factor=$($scene.Dpi.ToString([System.Globalization.CultureInfo]::InvariantCulture))" }
  $edgeArgs += $uri
  Clear-VisualPng $imagePath
  & $edge @edgeArgs
  Wait-VisualPng $imagePath "Unified browser ($caseName)"
  $image = [System.Drawing.Bitmap]::FromFile($imagePath)
  try {
    $sample = $image.GetPixel(20,70)
    if ($sample.R -ge 230 -and $sample.G -ge 230 -and $sample.B -ge 230) { throw "Unified view rendered white: $mode" }
    $layout = $image.GetPixel(4,4)
    if ($layout.G -lt 180 -or $layout.R -gt 140) { throw "Unified view horizontal overflow or inactive script: $mode" }
  } finally { $image.Dispose() }
  Write-Host "Unified browser rendered: $caseName"
}

# Exercise the separate Champion Select overlay in a real Edge renderer. The
# mock is a local bridge only; no LCU/network fixture or account data is used.
$companion = Get-Content -LiteralPath 'src/FACM/Presentation/Glass/GGman-Runtime-Companion.html' -Raw -Encoding utf8
if (-not $companion.Contains('shell-ready') -or -not $companion.Contains('swap:') -or
    -not $companion.Contains('assets-reset')) { throw 'Champion Select HTML bridge missing.' }
$companionMock = @'
<script>
window.chrome={webview:{
  postMessage:function(value){(window.__companionCommands||(window.__companionCommands=[])).push(value);},
  addEventListener:function(kind,cb){if(kind==='message')window.__companionReceive=cb;}
}};
</script>
'@
$companionProbe = @'
<script>
var sample={type:'snapshot',connected:true,championId:22,name:'Ashe',timerMs:14000,timerValidForMs:3000,timerPrecise:false,phase:'FINALIZATION',
  bench:true,benchSurface:true,guideKind:'Mayhem',allowsRunes:false,canApply:true,canApplyLoadout:true,canApplyItems:true,buildRevision:9,
  choices:[99,81,51,12,15,1,2,3,4,5],selectable:[99,81,51,12,15,1,2,3,4,5],
  benchRatings:[{id:99,label:'S+',detail:'S+ · #2 · fixture · 16.23'},{id:81,label:'A',detail:'A · #42 · fixture · 16.23'}],benchEpoch:1,
  initialPick:false,choiceRevision:2,teams:[],build:{
    status:'ready',source:'local-test',version:'16.23',position:'none',mode:'ARAM',tier:'B',rank:42,rows:[
      {category:'runes',title:'Rune fixture',evidence:'local'},
      {category:'core',title:'Build fixture',evidence:'local',iconCount:2}]},
  guide:{champion:'Ashe',tier:'S',winRate:0.52,core:['A','B'],augments:[
    {id:'fixture',assetKey:'augment:0',name:'Augment fixture',rank:1,rarity:'gold',winRate:54,pickRate:0.5,description:'Fixture detail'}]}};
window.__companionReceive({data:sample});
var imageValue='data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAusB9WW3h8kAAAAASUVORK5CYII=';
var avatarPass=!document.querySelector('#champAvatar').hidden &&
 document.querySelector('#tier').textContent==='B' &&
 document.querySelector('#champAvatar #tier')===document.querySelector('#tier') &&
 !document.querySelector('#champ > #tier');
window.__companionReceive({data:{type:'icon',id:22,value:imageValue}});
var championAvatar=document.querySelector('#champAvatar'),championBadge=document.querySelector('#tier'),
 championIcon=document.querySelector('#champIcon');
if(championAvatar&&!championAvatar.hidden&&championBadge&&championIcon&&championAvatar.contains(championBadge)){
 var championBadgeRect=championBadge.getBoundingClientRect(),championIconRect=championIcon.getBoundingClientRect(),
  championAvatarRect=championAvatar.getBoundingClientRect();
 avatarPass=avatarPass&&championBadge.textContent==='B'&&championBadge.title.includes('#42')&&
  championBadgeRect.top>=championIconRect.top&&championBadgeRect.left<championIconRect.right&&
  championBadgeRect.right<=championIconRect.right&&championBadgeRect.bottom<=championIconRect.bottom&&
  championBadgeRect.left>=championAvatarRect.left;
}else avatarPass=false;
window.__companionReceive({data:Object.assign({},sample,{build:null})});
avatarPass=avatarPass&&document.querySelector('#tier').textContent==='S';
window.__companionReceive({data:Object.assign({},sample,{build:null,guide:Object.assign({},sample.guide,{tier:null})})});
avatarPass=avatarPass&&document.querySelector('#tier').textContent==='';
window.__companionReceive({data:sample});
window.__companionReceive({data:{type:'skin',id:'cloud-light',light:true,
 background:'#F4F7FD',surface:'#FFFFFF',surfaceRaised:'#EBF2FF',
 text:'#1A2743',muted:'#667797',accent:'#4E7EFF',border:'#D3DCEE',warning:'#EA8B39'}});
window.__companionReceive({data:{type:'asset',key:'augment:0',value:
  'data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAusB9WW3h8kAAAAASUVORK5CYII='}});
var initialBuild=document.querySelector('#recommend .rec'),initialAugment=document.querySelector('#augments .augment');
var initialTeam=document.querySelector('#teams').firstChild;
window.__companionReceive({data:Object.assign({},sample,{timerMs:13000,guideChanged:false,guide:null})});
var stablePass=document.querySelector('#recommend .rec')===initialBuild &&
 document.querySelector('#augments .augment')===initialAugment &&
 document.querySelector('#teams').firstChild===initialTeam &&
 document.querySelector('#timer').textContent==='13s';
window.__companionReceive({data:Object.assign({},sample,{timerMs:12000,busy:true,guideChanged:false,guide:null})});
stablePass=stablePass&&document.querySelector('#recommend .rec')===initialBuild &&
 document.querySelector('#items').disabled;
window.__companionReceive({data:Object.assign({},sample,{timerMs:3300,timerPrecise:true,guideChanged:false,guide:null})});
var timerPass=/^3\.[0-3]s$/.test(document.querySelector('#timer').textContent);
window.__companionReceive({data:Object.assign({},sample,{canMute:true,choiceRevision:17})});
var beforeMute=window.__companionCommands.length;
document.querySelector('#mute').click();
var mutePass=window.__companionCommands.slice(beforeMute).join(',')==='mute:all:17';
window.__companionReceive({data:Object.assign({},sample,{canMute:true,choiceRevision:18,busy:true})});
document.querySelector('#mute').click();
mutePass=mutePass&&window.__companionCommands.slice(beforeMute).join(',')==='mute:all:17';
window.__companionReceive({data:{type:'window',voiceLabel:'Voice fixture'}});
var beforeVoice=window.__companionCommands.length;
document.querySelector('#timer').click();
document.querySelector('#timer').dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true}));
timerPass=timerPass&&document.querySelector('#timer').getAttribute('aria-label')==='Voice fixture'&&
 window.__companionCommands.slice(beforeVoice).join(',')==='timer-voice,timer-voice';
window.__companionReceive({data:Object.assign({},sample,{timerMs:3300,timerValidForMs:0,timerPrecise:true,guideChanged:false,guide:null})});
timerPass=timerPass&&document.querySelector('#timer').textContent==='--';
window.__companionReceive({data:Object.assign({},sample,{timerMs:null,guideChanged:false,guide:null})});
timerPass=timerPass&&document.querySelector('#timer').textContent==='--';
window.__companionReceive({data:Object.assign({},sample,{connected:false,guideChanged:false,guide:null})});
timerPass=timerPass&&document.querySelector('#timer').textContent==='--';
window.__companionReceive({data:Object.assign({},sample,{assetGeneration:2,guideChanged:false,guide:null})});
var generationPass=!document.querySelector('#augments img');
window.__companionReceive({data:{type:'asset',generation:0,key:'augment:0',value:
 'data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAusB9WW3h8kAAAAASUVORK5CYII='}});
generationPass=generationPass&&!document.querySelector('#augments img');
var retainedBuild=document.querySelector('#recommend .rec');
var retainedAugment=document.querySelector('#augments .augment');
var detail=retainedAugment.querySelector('details');detail.open=true;
window.__companionReceive({data:{type:'asset',generation:2,key:'augment:0',value:
 'data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAusB9WW3h8kAAAAASUVORK5CYII='}});
generationPass=generationPass&&!!document.querySelector('#augments img')&&document.querySelector('#recommend .rec')===retainedBuild&&
 document.querySelector('#augments .augment')===retainedAugment&&detail.open&&detail.isConnected;

window.__companionReceive({data:{type:'asset',generation:2,key:'build:1:1',value:imageValue}});
window.__companionReceive({data:{type:'asset',generation:2,key:'build:1:0',value:imageValue}});
window.__companionReceive({data:{type:'asset',generation:2,key:'build:1:0',value:imageValue}});
var iconOrder=Array.from(retainedBuild.querySelectorAll('.iconline img')).map(x=>x.dataset.assetIndex).join(',');
generationPass=generationPass&&iconOrder==='0,1'&&document.querySelector('#recommend .rec')===retainedBuild&&
 document.querySelector('#augments .augment')===retainedAugment;
var commandCount=window.__companionCommands.length;
window.__companionReceive({data:{type:'assets-reset',generation:3}});
document.querySelector('[data-tab="build"]').click();
window.__companionReceive({data:{type:'asset',generation:3,key:'build:1:0',value:imageValue}});
generationPass=generationPass&&window.__companionCommands.length===commandCount&&
 document.querySelector('#recommend .rec')===retainedBuild&&retainedBuild.querySelectorAll('img').length===2;
window.__companionReceive({data:Object.assign({},sample,{assetGeneration:3,guideChanged:false,guide:null})});
generationPass=generationPass&&!document.querySelector('#recommend img')&&
 window.__companionCommands.slice(commandCount).some(x=>x.startsWith('asset-request:3:'));
document.querySelector('[data-tab="augments"]').click();
window.__companionReceive({data:sample});
var slots=Array.from(document.querySelectorAll('#bench button'));
var gridPass=slots.length===10 && slots[0].offsetTop===slots[4].offsetTop &&
 slots[5].offsetTop===slots[9].offsetTop && slots[5].offsetTop>slots[0].offsetTop &&
 slots.every(x=>x.getBoundingClientRect().right<=document.querySelector('#content').getBoundingClientRect().right) &&
 slots[9].getBoundingClientRect().bottom<=document.querySelector('#content').getBoundingClientRect().bottom;
var ratedButton=document.querySelector('[data-champion-id="99"]');
var ratingPass=ratedButton.querySelector('.bench-rating').textContent==='S+' &&
 document.querySelector('[data-champion-id="81"] .bench-rating').textContent==='A' &&
 !document.querySelector('[data-champion-id="51"] .bench-rating') &&
 ratedButton.title.includes('16.23');
ratedButton.focus();
window.__companionReceive({data:{type:'icon',id:99,value:imageValue}});
var badge=ratedButton.querySelector('.bench-rating');
var badgeRect=badge.getBoundingClientRect(),portraitRect=ratedButton.querySelector('img').getBoundingClientRect();
var hit=document.elementFromPoint(badgeRect.left+badgeRect.width/2,badgeRect.top+badgeRect.height/2);
ratingPass=ratingPass&&document.querySelector('[data-champion-id="99"]')===ratedButton &&
 document.activeElement===ratedButton&&badge.textContent==='S+'&&
 badgeRect.top>=portraitRect.top&&badgeRect.right<=portraitRect.right&&
 badgeRect.bottom<=portraitRect.bottom&&badgeRect.left>=portraitRect.left&&
 hit&&hit.closest('button')===ratedButton&&getComputedStyle(badge).pointerEvents==='none';
window.__companionReceive({data:Object.assign({},sample,{benchRatings:[{id:99,label:'A'}]})});
ratingPass=ratingPass&&document.querySelector('[data-champion-id="99"]')===ratedButton &&
 ratedButton.querySelector('.bench-rating').textContent==='A';
var oldSlot=ratedButton.dataset.slot,oldRect=ratedButton.getBoundingClientRect();
var beforePress=window.__companionCommands.length;
ratedButton.dispatchEvent(new PointerEvent('pointerdown',{button:0,bubbles:true}));
window.__companionReceive({data:Object.assign({},sample,{choices:[81,99,12,33],selectable:[99,81,12,33],choiceRevision:4})});
ratedButton.dispatchEvent(new MouseEvent('click',{detail:1,bubbles:true}));
ratingPass=ratingPass&&ratedButton.dataset.slot===oldSlot&&ratedButton.getBoundingClientRect().left===oldRect.left&&
 document.querySelector('[data-champion-id="99"]')===ratedButton&&
 !window.__companionCommands.slice(beforePress).some(x=>x.startsWith('swap:'));
ratedButton.click();
ratingPass=ratingPass&&window.__companionCommands.includes('swap:99:4');
window.__companionReceive({data:Object.assign({},sample,{guideKind:'AramBalance',benchEpoch:2,benchRatings:[]})});
ratingPass=ratingPass&&!document.querySelector('[data-champion-id="99"] .bench-rating');
window.__companionReceive({data:Object.assign({},sample,{choices:[],benchSlots:[]})});
var emptyPass=document.querySelector('#bench').childElementCount===0 &&
 document.querySelector('#bench').getBoundingClientRect().height===0;
var partialPass=[1,3,5,6,10].every((size,i)=>{
 window.__companionReceive({data:Object.assign({},sample,{benchEpoch:10+i,choices:sample.choices.slice(0,size)})});
 const buttons=Array.from(document.querySelectorAll('#bench button'));
 return buttons.length===size&&buttons.every(x=>!x.disabled&&x.tabIndex===0&&
   getComputedStyle(x).borderTopWidth==='0px')&&
   buttons[size-1].style.gridRow===String(Math.ceil(size/5));
});
window.__companionReceive({data:Object.assign({},sample,{phase:'BAN_PICK',championId:0,name:'',build:null,guide:null,
 initialPick:true,choiceRevision:3,choices:[22,55,99,88],selectable:[22,55],canApply:false})});
var cardPass=document.querySelector('#champTitle').textContent==='选择英雄' &&
 document.querySelector('[data-champion-id="99"] .bench-rating').textContent==='S+' &&
 document.querySelectorAll('#bench button:not([disabled])').length===2 &&
 document.querySelector('[data-champion-id="88"]').disabled;
document.querySelector('[data-champion-id="22"]').click();
document.querySelector('[data-champion-id="88"]').click();
cardPass=cardPass&&window.__companionCommands.includes('pick:22:3')&&
 !window.__companionCommands.includes('pick:88:3');
window.__companionReceive({data:Object.assign({},sample,{guideKind:'None',bench:false,benchSurface:false,choices:[],allowsRunes:true,guide:null})});
var normalPass=document.querySelector('#benchSection').hidden &&
 document.querySelector('[data-tab="augments"]').hidden && !document.querySelector('#runes').hidden;
window.__companionReceive({data:sample});
document.querySelector('[data-champion-id="99"]').click();
var swapPass=window.__companionCommands.includes('swap:99:2');
var extra=Array.from({length:26},(_,i)=>({id:'id'+i,assetKey:'augment:'+i,name:'Augment '+i,rank:i+1,rarity:i<24?'gold':'silver',winRate:54,pickRate:0.5}));
window.__companionReceive({data:Object.assign({},sample,{guide:Object.assign({},sample.guide,{augments:extra})})});
var morePass=!document.querySelector('#augmentMore').hidden&&document.querySelectorAll('#augments .augment').length===20;
document.querySelector('[data-filter="silver"]').click();
var filterPass=document.querySelectorAll('#augments .augment').length===2&&document.querySelector('#augments').textContent.includes('0.5%');
var search=document.querySelector('#augmentSearch');search.value='25';search.dispatchEvent(new Event('input'));
var searchPass=document.querySelectorAll('#augments .augment').length===1&&document.querySelector('#augments').textContent.includes('Augment 25');
search.value='';search.dispatchEvent(new Event('input'));document.querySelector('[data-filter="all"]').click();
window.__companionReceive({data:sample});
var firstRow=document.querySelector('#augments .augment');
var defaultVisible=!document.querySelector('#augmentSection').hidden &&
 document.querySelector('#buildSection').hidden && firstRow &&
 firstRow.getBoundingClientRect().bottom<=document.querySelector('#content').getBoundingClientRect().bottom &&
 document.querySelector('#status').classList.contains('connected');
document.querySelector('[data-tab="build"]').click();
window.__companionReceive({data:sample});
var explicitTabKept=!document.querySelector('#buildSection').hidden &&
 document.querySelector('#augmentSection').hidden &&
 document.querySelector('#runes').hidden &&
 document.querySelector('#items').getBoundingClientRect().bottom<=document.querySelector('#content').getBoundingClientRect().bottom;
document.querySelector('[data-tab="augments"]').click();
window.__companionReceive({data:Object.assign({},sample,{buildRevision:19})});
var beforeApply=window.__companionCommands.length;
document.querySelector('#items').click();
var applyPass=window.__companionCommands.slice(beforeApply).join(',')==='apply:items:19' &&
 document.querySelector('#source').textContent.includes('16.23');
window.__companionReceive({data:Object.assign({},sample,{buildRevision:20,busy:true})});
document.querySelector('#items').click();
applyPass=applyPass&&window.__companionCommands.slice(beforeApply).join(',')==='apply:items:19';
window.__companionReceive({data:Object.assign({},sample,{buildRevision:21,canApplyItems:false})});
document.querySelector('#items').click();
applyPass=applyPass&&window.__companionCommands.slice(beforeApply).join(',')==='apply:items:19';
window.__companionReceive({data:sample});
window.__companionReceive({data:Object.assign({},sample,{connected:true,composition:{title:'阵容分析',summary:'物理 3 / 魔法 2',warnings:'阵容未齐',evidence:'Data Dragon 16.23.1'}})});
var compositionPass=!document.querySelector('#composition').hidden&&document.querySelector('#composition').textContent.includes('物理 3 / 魔法 2');
window.__companionReceive({data:Object.assign({},sample,{connected:false,composition:null,draftObservationWarning:'选人数据中断，连接状态未确认'})});
compositionPass=compositionPass&&document.querySelector('#composition').hidden&&document.querySelector('#statusText').textContent.includes('连接状态未确认');
window.__companionReceive({data:sample});
var pass=avatarPass && ratingPass && compositionPass && applyPass && mutePass && timerPass && stablePass && generationPass && morePass && filterPass && searchPass && gridPass && emptyPass && partialPass && cardPass && swapPass && normalPass && defaultVisible && explicitTabKept &&
 document.querySelectorAll('#bench button').length===10 &&
 document.querySelectorAll('#recommend .rec').length===1 &&
 document.querySelectorAll('#augments .augment').length===1 &&
 document.querySelectorAll('#augmentFilters button').length===4 &&
 document.querySelector('#timer').textContent==='14s' &&
 getComputedStyle(document.documentElement).getPropertyValue('--bg').trim()==='#F4F7FD' &&
 document.documentElement.dataset.skin==='cloud-light';
var namedChecks={avatar:avatarPass,rating:ratingPass,composition:compositionPass,apply:applyPass,mute:mutePass,
 timer:timerPass,stable:stablePass,generation:generationPass,more:morePass,filter:filterPass,search:searchPass,
 grid:gridPass,empty:emptyPass,partial:partialPass,card:cardPass,swap:swapPass,normal:normalPass,
 defaultVisible:defaultVisible,explicitTab:explicitTabKept};
Object.keys(namedChecks).forEach(function(label,i){
 var result=document.createElement('span');
 result.style.cssText='position:fixed;left:'+((i+1)*14)+'px;top:0;width:10px;height:10px;z-index:2147483647;background:'+
  (namedChecks[label]?'#00ff00':'#ff0000');
 document.body.appendChild(result);
});
var mark=document.createElement('div');
mark.style.cssText='position:fixed;left:0;top:0;width:12px;height:12px;z-index:2147483647;background:'+
 (pass?'#00ff00':'#ff0000');
document.body.appendChild(mark);
</script>
'@
function Get-CompanionFixtureFailures([System.Drawing.Bitmap]$Picture,[double]$Dpi) {
  $names=@('avatar','rating','composition','apply','mute','timer','stable','generation','more','filter','search',
    'grid','empty','partial','card','swap','normal','defaultVisible','explicitTab')
  for ($i=0; $i -lt $names.Length; $i++) {
    $x=[int](((($i+1)*14)+4)*$Dpi)
    $y=[int](4*$Dpi)
    if ($x -ge $Picture.Width -or $y -ge $Picture.Height) { "out-of-frame:$($names[$i])"; continue }
    $pixel=$Picture.GetPixel($x,$y)
    if ($pixel.G -lt 180 -or $pixel.R -gt 140) { "$($names[$i])=$($pixel.R),$($pixel.G),$($pixel.B)" }
  }
}
$companionPage=$companion.Replace('<script>', $companionMock + '<script>').Replace('</body>', $companionProbe + '</body>')
$companionPath=Join-Path $target.FullName 'champselect-companion.html'
$companionPng=Join-Path $target.FullName 'champselect-companion.png'
Set-Content -LiteralPath $companionPath -Value $companionPage -Encoding utf8 -NoNewline
$companionUri=([System.Uri]::new($companionPath)).AbsoluteUri
$companionProfile=Join-Path $env:RUNNER_TEMP 'ggman-companion-browser-fixture'
Clear-VisualPng $companionPng
& $edge '--headless=new' '--disable-gpu' '--no-first-run' '--no-default-browser-check' '--hide-scrollbars' "--user-data-dir=$companionProfile" "--screenshot=$companionPng" '--force-device-scale-factor=1' '--window-size=380,480' $companionUri
Wait-VisualPng $companionPng 'Champion Select overlay'
$picture=[System.Drawing.Bitmap]::FromFile($companionPng)
try {
  $mark=$picture.GetPixel(4,4)
  if ($mark.G -lt 180 -or $mark.R -gt 140) {
    throw "Champion Select overlay JS fixture or visual rendering failed. Checks: $((Get-CompanionFixtureFailures $picture 1) -join '; ')"
  }
  $background=$picture.GetPixel($picture.Width-18,53)
  if ($background.R -lt 200 -or $background.G -lt 200 -or $background.B -lt 200) {
    throw 'Champion Select overlay ignored the light skin palette.'
  }
} finally { $picture.Dispose() }
$compactCompanionPng=Join-Path $target.FullName 'champselect-companion-compact-150.png'
$compactCompanionProfile=Join-Path $env:RUNNER_TEMP 'ggman-companion-browser-fixture-150'
Clear-VisualPng $compactCompanionPng
& $edge '--headless=new' '--disable-gpu' '--no-first-run' '--no-default-browser-check' '--hide-scrollbars' '--force-device-scale-factor=1.5' "--user-data-dir=$compactCompanionProfile" "--screenshot=$compactCompanionPng" '--window-size=480,630' $companionUri
Wait-VisualPng $compactCompanionPng 'Champion Select compact overlay at 150% DPI'
$compactPicture=[System.Drawing.Bitmap]::FromFile($compactCompanionPng)
try {
  $mark=$compactPicture.GetPixel(5,5)
  if ($mark.G -lt 180 -or $mark.R -gt 140) {
    throw "Champion Select compact overlay fixture failed at 150% DPI. Checks: $((Get-CompanionFixtureFailures $compactPicture 1.5) -join '; ')"
  }
} finally { $compactPicture.Dispose() }
Write-Host 'Champion Select WebView2 overlay HTML fixture rendered.'


# Verify home skin messages actually recolor the running page, without
# navigating to the skin chooser. The marker detects a broken JS bridge
# and a palette that was accepted without changing computed CSS values.
$skinMock = @'
<script>
window.chrome={webview:{
  postMessage:function(value){(window.__sceneCommands||(window.__sceneCommands=[])).push(value);},
  addEventListener:function(kind,cb){if(kind==='message')window.__skinReceive=cb;}
}};
</script>
'@
$skinProbe = @'
<script>
var palette={id:'SKIN',name:'Skin fixture',background:'BACKGROUND',
 surface:'SURFACE',surfaceRaised:'RAISED',text:'TEXT',
 muted:'MUTED',accent:'ACCENT',border:'BORDER',light:ISLIGHT};
window.__skinReceive({data:{type:'themes',selected:palette.id,items:[palette]}});
var actual=getComputedStyle(document.documentElement);
var pass=document.body.dataset.mode==='home' &&
 document.documentElement.dataset.skin===palette.id &&
 document.documentElement.dataset.skinLight===String(palette.light) &&
 actual.getPropertyValue('--canvas').trim().toLowerCase()===palette.background.toLowerCase() &&
 actual.getPropertyValue('--accent').trim().toLowerCase()===palette.accent.toLowerCase() &&
 document.querySelectorAll('#themeList .theme-card.selected').length===1 &&
 document.getElementById('themeResult').textContent.indexOf('当前皮肤：')===0;
var sendFixture=function(data){window.__skinReceive({data:data});};
sendFixture('detail:appearance');
var skinChoices=[palette,{id:'alternate',name:'Alternate'}];
// Match the production catalogue length: short fixtures hide off-screen feedback.
for(let i=2;i<10;i++)skinChoices.push({id:'skin-'+i,name:'Skin '+i});
function choiceFeedbackVisible(status){
 const viewport=document.getElementById('pages').getBoundingClientRect();
 return [document.activeElement,status].every(function(el){
  const r=el.getBoundingClientRect();
  return r.height>0&&r.top>=viewport.top-0.5&&r.bottom<=viewport.bottom+0.5&&
   el.contains(document.elementFromPoint(r.left+r.width/2,r.top+r.height/2));
 });
}
var skinAck={type:'themes',selected:palette.id,items:skinChoices};
sendFixture(skinAck);
var alternateSkin=document.querySelector('#themeList [data-theme="alternate"]');
alternateSkin.focus();
sendFixture({type:'theme-error'});
pass=pass&&choiceFeedbackVisible(document.getElementById('themeResult'));
var heldSkin=new KeyboardEvent('keydown',{key:'Enter',repeat:true,bubbles:true,cancelable:true});
alternateSkin.dispatchEvent(heldSkin);
sendFixture(skinAck);
pass=pass&&heldSkin.defaultPrevented&&document.activeElement.dataset.theme==='alternate'&&
 document.activeElement.getAttribute('aria-pressed')==='false'&&
 document.querySelector('#themeList .selected').getAttribute('aria-pressed')==='true';
document.getElementById('routeTitle').focus();
sendFixture(skinAck);
pass=pass&&document.activeElement.id==='routeTitle';
var petAck={type:'pets',enabled:true,selected:'bee',name:'Bee',items:[{id:'bee',name:'Bee'},{id:'moth',name:'Moth'}]};
for(let i=2;i<7;i++)petAck.items.push({id:'pet-'+i,name:'Pet '+i});
sendFixture(petAck);
var petChoice=document.querySelector('#petList [data-pet-id="moth"]');
petChoice.focus();petChoice.click();
var heldPet=new KeyboardEvent('keydown',{key:'Enter',repeat:true,bubbles:true,cancelable:true});
petChoice.dispatchEvent(heldPet);
sendFixture({type:'pet-result',status:'failed'});sendFixture(petAck);
var petFeedback=document.getElementById('petResult');
pass=pass&&choiceFeedbackVisible(petFeedback);
pass=pass&&heldPet.defaultPrevented&&document.activeElement.dataset.petId==='moth'&&
 document.activeElement.getAttribute('aria-pressed')==='false'&&
 document.querySelector('#petList .selected').getAttribute('aria-pressed')==='true'&&
 petFeedback.textContent.includes('失败')&&petFeedback.textContent.includes('Bee')&&!petFeedback.textContent.includes('悬浮球');
var petReset=document.querySelector('[data-action="pet-reset"]');
petReset.focus();petReset.click();
sendFixture({type:'pet-result',status:'reset'});sendFixture(petAck);
pass=pass&&choiceFeedbackVisible(petFeedback);
pass=pass&&document.activeElement===petReset&&petFeedback.textContent.includes('重置');
sendFixture(petAck);
pass=pass&&!petFeedback.textContent.includes('重置')&&petFeedback.textContent.includes('Bee');
petReset.click();sendFixture('home');sendFixture('detail:appearance');
sendFixture({type:'pet-result',status:'failed'});sendFixture(petAck);
pass=pass&&!petFeedback.textContent.includes('失败');
sendFixture('home');
var tiles=Array.from(document.querySelectorAll('#home .tile')).map(x=>x.dataset.route).join(',');
var scenePass=tiles==='live,player,mayhem,cleanup';
var cases=[['Lobby','matchmaking-settings'],['Matchmaking','matchmaking-settings'],['ReadyCheck','matchmaking-settings'],
 ['ChampSelect','live'],['InProgress','live'],['EndOfGame','postgame-settings']];
cases.forEach(function(pair){
 sendFixture({type:'status',connected:true,phase:pair[0]});
 scenePass=scenePass&&document.querySelector('#sceneShortcut').dataset.route===pair[1]&&
  Array.from(document.querySelectorAll('#home .tile')).map(x=>x.dataset.route).join(',')===tiles;
});
sendFixture('detail:live');
sendFixture({type:'status',connected:true,phase:'InProgress'});
var capturePanel=document.querySelector('#liveHighlightPanel');
var captureArm=document.querySelector('#highlightArm'),captureStop=document.querySelector('#highlightStop');
var capturePicture=capturePanel.querySelector('[data-highlight-option="8"]'),captureClip=capturePanel.querySelector('[data-highlight-option="16"]');
capturePicture.click();
scenePass=scenePass&&captureArm.disabled;
captureClip.click();
captureArm.click();
scenePass=scenePass&&window.__sceneCommands[window.__sceneCommands.length-1]==='live-highlight-arm:23';
sendFixture({type:'highlight-status',Status:'armed',Running:true,Saved:1,SavedPictures:1,SavedClips:0,Skipped:2,LastSkip:'Fixture <b>skip</b>'});
scenePass=scenePass&&captureArm.disabled&&!captureStop.disabled&&captureClip.disabled&&
 document.querySelector('#highlightStatus').textContent.includes('已保存截图 1 · 已保存短片 0 · 已跳过 2 · Fixture <b>skip</b>')&&
 !document.querySelector('#highlightStatus b');
captureStop.click();
scenePass=scenePass&&window.__sceneCommands[window.__sceneCommands.length-1]==='live-highlight-stop';
sendFixture({type:'live-failed'});
sendFixture({type:'highlight-status',Status:'off',Running:false});
scenePass=scenePass&&!captureArm.disabled&&captureStop.disabled&&
 !document.querySelector('#highlightStatus').textContent.includes('Fixture');
sendFixture({type:'live-details',connected:true,phase:'InProgress',gameId:'9007199254740993',players:[
 {side:'enemy',name:'Opponent',champion:55},{side:'ally',name:'Ally',champion:22,score:'补刀 37'},
 {side:'ally',local:true,name:'Self',champion:99,score:'等级 6 · KDA 0/1/2 · 视野 0'},
 {side:'team-2',name:'Unconfirmed',score:'<img src=x>'}]});
var liveFixtureRows=document.querySelector('#livePlayers');
scenePass=scenePass&&liveFixtureRows.children.length===4&&liveFixtureRows.textContent.includes('KDA 0/1/2')&&
 liveFixtureRows.textContent.includes('队伍 2')&&document.querySelector('#liveSummary').textContent.includes('未确认 1')&&
 !liveFixtureRows.querySelector('img')&&!document.querySelector('#liveSgpRefresh').disabled;
document.querySelector('[data-live-filter="their-team"]').click();
scenePass=scenePass&&liveFixtureRows.children.length===1&&liveFixtureRows.textContent.includes('Opponent')&&
 !liveFixtureRows.textContent.includes('Ally');
document.querySelector('[data-live-filter="all"]').click();
sendFixture({type:'live-loading'});
scenePass=scenePass&&liveFixtureRows.children.length===0&&document.querySelector('#liveRefresh').disabled;
sendFixture({type:'live-details',connected:true,phase:'InProgress',gameId:'9007199254740993',players:[{side:'ally',score:'补刀 37'}]});
scenePass=scenePass&&liveFixtureRows.children.length===1;
sendFixture({type:'status',connected:true,phase:'EndOfGame'});
scenePass=scenePass&&liveFixtureRows.children.length===0&&document.querySelector('#liveSgpRefresh').disabled&&captureArm.disabled;
sendFixture('home');
sendFixture({type:'status',connected:true,phase:'GameStart',launchDelayed:true});
scenePass=scenePass&&document.querySelector('#statusHint').textContent.includes('30 秒')&&
 document.querySelector('#sceneShortcut').dataset.route==='repair';
sendFixture({type:'status',connected:true,phase:'GameStart',rankedLoading:true,launchStatus:'Unobservable'});
scenePass=scenePass&&document.querySelector('#sceneShortcut').dataset.route==='recommendation'&&
 document.querySelector('#statusHint').textContent.includes('状态待确认');
sendFixture({type:'status',connected:true,phase:'GameStart',launchStatus:'ProcessPresent'});
scenePass=scenePass&&document.querySelector('#statusHint').textContent.includes('画面是否加载完成仍待确认')&&
 document.querySelector('#sceneShortcut').dataset.route!=='repair';
sendFixture({type:'status',connected:true,phase:'FailedToLaunch',launchDelayed:false});
scenePass=scenePass&&document.querySelector('#statusHint').textContent===''&&
 document.querySelector('#statusConnection').textContent==='游戏启动失败'&&
 document.querySelector('#sceneShortcut').dataset.route==='repair';
sendFixture({type:'status',connected:false,observed:false,clientProcess:false,gameProcess:false});
scenePass=scenePass&&document.querySelector('#homeSessionTitle').textContent==='检测中'&&
  !document.querySelector('#clientPhase').textContent&&document.querySelector('#homeGameState').textContent==='—';
sendFixture({type:'status',connected:false,observed:true,clientProcess:true,gameProcess:false});
scenePass=scenePass&&document.querySelector('#sceneShortcut').dataset.route==='repair'&&
  document.querySelector('#homeSessionTitle').textContent==='大厅已启动'&&
  document.querySelector('#clientPhase').textContent==='大厅接口未连接'&&
  document.querySelector('#clientConnection').textContent==='LOL · 连接异常';
sendFixture({type:'status',connected:true,observed:true,phase:'GameStart',gameProcess:false,launchStatus:'Unobservable'});
scenePass=scenePass&&document.querySelector('#homeGameState').textContent==='游戏进程待确认'&&
  document.querySelector('#statusHint').textContent.includes('状态待确认');
sendFixture({type:'status',connected:false,observed:true,clientProcess:false,gameProcess:false});
scenePass=scenePass&&document.querySelector('#homeSessionTitle').textContent==='等待客户端'&&
  document.querySelector('#sceneShortcut').dataset.route==='client-status'&&!document.querySelector('#statusHint').textContent;
sendFixture('detail:repair');
sendFixture({type:'repair-state',available:true,auto:false});
['window-pin','window-unpin','window-center','window-next-monitor','window-reset','window-smaller','window-larger','window-save-placement','window-load-placement','window-borderless','window-opacity-85','window-opacity-70','window-appearance-reset','ux-status','ux-low-on','ux-low-off','ux-motion-on','ux-motion-off','ux-unload-on','ux-unload-off','ux-preview-on','ux-preview-off','ux-audio-status','ux-lobby-music-on','ux-lobby-music-off','ux-login-music-on','ux-login-music-off','ux-selection-music-on','ux-selection-music-off','ux-friend-toast-status','ux-friend-toast-on','ux-friend-toast-off','ux-notifications-status','ux-esports-off','ux-esports-on','ux-collections-off','ux-collections-on','ux-invites-block','ux-invites-allow', 'ux-communication-status', 'ux-chat-premade', 'ux-chat-team', 'ux-chat-all', 'ux-emotes-on', 'ux-emotes-silent', 'ux-emotes-off', 'ux-enemy-emotes-hide', 'ux-enemy-emotes-show','queue-restore','launch-recovery'].forEach(function(action){
 var button=document.querySelector('#repairPage [data-repair-action="'+action+'"]');
 scenePass=scenePass&&!!button&&!button.disabled;
 if(button)button.click();
 scenePass=scenePass&&window.__sceneCommands[window.__sceneCommands.length-1]==='repair-action:'+action;
 sendFixture({type:'repair-result',status:'success',message:'已确认窗口操作'});
 scenePass=scenePass&&document.querySelector('#repairResult').textContent==='已确认窗口操作';
});
sendFixture({type:'repair-state',available:true,auto:false,queueMinimize:true});
var uxRecovery=document.querySelector('#repairPage [data-repair-action="restart"]');
uxRecovery.click();
scenePass=scenePass&&window.__sceneCommands.at(-1)==='repair-action:restart';
sendFixture({type:'repair-result',status:'failed',message:'已尝试恢复，尚未确认新的客户端界面进程'});
scenePass=scenePass&&document.querySelector('#repairResult').textContent.includes('尚未确认新的客户端界面进程');
var clientIncidents=document.querySelector('#repairPage [data-repair-action="client-incidents"]');
clientIncidents.click();
scenePass=scenePass&&window.__sceneCommands.at(-1)==='repair-action:client-incidents';
sendFixture({type:'repair-result',status:'success',message:'当前桌面进程数 · 后台 1 · 界面 0 · 渲染 0\n本机 Windows 最近 15 分钟的客户端记录\n界面渲染进程 · 未响应 · 12-02 18:30:00'});
var incidentResult=document.querySelector('#repairResult');
scenePass=scenePass&&incidentResult.textContent.includes('\n界面渲染进程 · 未响应')&&
 incidentResult.textContent.includes('后台 1 · 界面 0')&&
 getComputedStyle(incidentResult).whiteSpace==='pre-line';
var incidentPane=document.querySelector('#pages'),previousIncidentHeight=incidentPane.style.maxHeight;
incidentPane.style.maxHeight='300px';
incidentPane.scrollTop=incidentPane.scrollHeight;
sendFixture({type:'repair-result',status:'success',message:Array(8).fill('Fixture incident').join('\n')+'\nPartial fixture'});
var incidentBox=incidentResult.getBoundingClientRect(),incidentView=incidentPane.getBoundingClientRect();
scenePass=scenePass&&incidentBox.top>=incidentView.top-1&&incidentBox.bottom<=incidentView.bottom&&
 incidentBox.height<=incidentPane.clientHeight/2+1&&incidentResult.tabIndex===0;
incidentResult.scrollTop=incidentResult.scrollHeight;
scenePass=scenePass&&incidentResult.scrollTop>0;
incidentPane.style.maxHeight=previousIncidentHeight;
sendFixture({type:'repair-result',status:'failed',message:'Unavailable fixture'});
scenePass=scenePass&&incidentResult.scrollTop===0&&incidentResult.tabIndex===-1&&incidentResult.textContent==='Unavailable fixture';
incidentPane.scrollTop=0;
var inspectDump=document.querySelector('#repairPage [data-repair-action="inspect-local-dump"]');
inspectDump.click();
scenePass=scenePass&&window.__sceneCommands.at(-1)==='repair-action:inspect-local-dump';
sendFixture({type:'repair-result',status:'success',message:'转储元数据\nException=0xC0000005'});
scenePass=scenePass&&incidentResult.textContent.includes('Exception=0xC0000005');
var watch=document.querySelector('#repairPage [data-repair-action="crash-watch"]');
var cancelWatch=document.querySelector('#repairPage [data-repair-action="crash-unwatch"]');
sendFixture({type:'repair-state',available:true,queueMinimize:true,watchLabel:'Watch once',cancelWatchLabel:'Cancel watch'});
scenePass=scenePass&&watch.textContent==='Watch once'&&!watch.disabled&&cancelWatch.hidden&&cancelWatch.disabled;
watch.click();
scenePass=scenePass&&window.__sceneCommands.at(-1)==='repair-action:crash-watch';
sendFixture({type:'repair-state',available:true,busy:true,crashWatching:true,watchLabel:'Watch once',cancelWatchLabel:'Cancel watch'});
scenePass=scenePass&&watch.disabled&&!cancelWatch.hidden&&!cancelWatch.disabled&&cancelWatch.textContent==='Cancel watch';
cancelWatch.click();
scenePass=scenePass&&window.__sceneCommands.at(-1)==='repair-action:crash-unwatch';
sendFixture({type:'repair-state',available:true,queueMinimize:true});
scenePass=scenePass&&cancelWatch.hidden&&cancelWatch.disabled;
// Native route changes stop the one-shot observer without a terminal reply.
['home','detail:efficiency'].forEach(function(route){
  var beforeWatch=window.__sceneCommands.length;
  sendFixture({type:'repair-result',status:'success',message:'Waiting for fixture'});
  sendFixture({type:'repair-state',available:true,busy:true,crashWatching:true});
  sendFixture('detail:repair');
  scenePass=scenePass&&incidentResult.textContent==='Waiting for fixture'&&!cancelWatch.hidden;
  sendFixture(route);
  sendFixture({type:'quick-tools',values:{},message:'Other view'});
  sendFixture({type:'repair-state',available:true,busy:false});
  scenePass=scenePass&&document.getElementById(route==='home'?'homeActionResult':'toolResult').textContent==='Other view';
  sendFixture('detail:repair');
  sendFixture({type:'repair-state',available:true,queueMinimize:true});
  scenePass=scenePass&&!incidentResult.textContent&&!watch.disabled&&cancelWatch.hidden;
  sendFixture({type:'repair-state',available:true,busy:true,crashWatching:true});
  sendFixture({type:'repair-result',status:'failed',message:'Terminal fixture'});
  sendFixture(route);sendFixture('detail:repair');
  sendFixture({type:'repair-state',available:true,queueMinimize:true});
  scenePass=scenePass&&incidentResult.textContent==='Terminal fixture'&&window.__sceneCommands.length===beforeWatch;
});
// A query can lose its result when leaving the page. Never claim an operation was undone.
['client-incidents','ux-status','ux-audio-status','ux-friend-toast-status','ux-notifications-status','ux-communication-status'].forEach(function(action,index){
  var query=document.querySelector('#repairPage [data-repair-action="'+action+'"]');
  var beforeQuery=window.__sceneCommands.length,route=index%2?'home':'detail:efficiency';
  query.click();
  sendFixture({type:'repair-state',available:true,busy:true});
  sendFixture('detail:repair');
  scenePass=scenePass&&query.disabled&&incidentResult.textContent==='\u6b63\u5728\u6267\u884c';
  sendFixture(route);
  sendFixture({type:'quick-tools',values:{},message:'Other view'});
  sendFixture({type:'repair-state',available:true,busy:false});
  scenePass=scenePass&&document.getElementById(index%2?'homeActionResult':'toolResult').textContent==='Other view';
  sendFixture('detail:repair');
  sendFixture({type:'repair-state',available:true,queueMinimize:true});
  scenePass=scenePass&&!query.disabled&&incidentResult.textContent.includes('\u91cd\u65b0\u67e5\u8be2')&&
    window.__sceneCommands.length===beforeQuery+1&&window.__sceneCommands.at(-1)==='repair-action:'+action;
  query.click();
  sendFixture({type:'repair-result',status:'success',message:'Query complete'});
  sendFixture(route);sendFixture('detail:repair');
  sendFixture({type:'repair-state',available:true,queueMinimize:true});
  scenePass=scenePass&&incidentResult.textContent==='Query complete'&&window.__sceneCommands.length===beforeQuery+2;
});
var queueMinimize=document.querySelector('#queueMinimize');
scenePass=scenePass&&queueMinimize.textContent==='关闭排队自动最小化'&&!queueMinimize.disabled;
queueMinimize.click();
scenePass=scenePass&&window.__sceneCommands[window.__sceneCommands.length-1]==='repair-action:queue-minimize';
sendFixture({type:'repair-state',available:true,auto:false,queueMinimize:true,queueTray:true});
var queueTray=document.querySelector('#queueTray');
scenePass=scenePass&&queueTray.textContent==='关闭排队托盘收纳'&&!queueTray.disabled;
queueTray.click();
scenePass=scenePass&&window.__sceneCommands[window.__sceneCommands.length-1]==='repair-action:queue-tray';
sendFixture({type:'repair-state',available:true,busy:true});
var queueRestore=document.querySelector('#repairPage [data-repair-action="queue-restore"]');
scenePass=scenePass&&document.querySelector('#repairPage [data-repair-action="ux-invites-block"]').disabled&&queueMinimize.disabled&&queueRestore.disabled&&queueTray.disabled;
sendFixture({type:'repair-state',available:true,busy:false});
scenePass=scenePass&&!document.querySelector('#repairPage [data-repair-action="ux-invites-block"]').disabled&&!queueRestore.disabled;
sendFixture({type:'repair-state',available:false});
scenePass=scenePass&&document.querySelector('#repairPage [data-repair-action="window-pin"]').disabled&&queueMinimize.disabled&&queueRestore.disabled&&queueTray.disabled;
sendFixture('detail:postgame-settings');
sendFixture({type:'postgame-settings',autoHonor:true,autoReturn:false,strategy:'all-member',voteLimit:2,maxVoteLimit:10,
 strategies:[{value:'all-member',label:'Fixture strategy'}]});
var postgameLimit=document.querySelector('#postgameVoteLimit');
var postgameSave=document.querySelector('#savePostgame');
scenePass=scenePass&&postgameLimit.value==='2';
postgameLimit.value='1.5';
var postgameCommands=window.__sceneCommands.length;
postgameSave.click();
scenePass=scenePass&&window.__sceneCommands.length===postgameCommands;
postgameLimit.value='3';
postgameSave.click();
scenePass=scenePass&&window.__sceneCommands[window.__sceneCommands.length-1]===
 'save-postgame:{"autoHonor":true,"autoReturn":false,"strategy":"all-member","voteLimit":3}';
sendFixture('detail:dashboard-advanced');
var dashBase=document.querySelector('#refreshDashboard');
var dashMore=document.querySelector('#advancedDashboardPage [data-action="refresh-dashboard"]');
dashMore.click();
scenePass=scenePass&&dashMore.disabled&&window.__sceneCommands.at(-1)==='dashboard-refresh';
sendFixture({type:'dashboard-details',connected:true,account:'Fixture dashboard',server:'Fixture region',
 phase:'Lobby',activity:'Queueing',level:12,budget:'Fixture budget',observedAt:'2026-12-14'});
scenePass=scenePass&&!dashMore.disabled&&!dashBase.disabled&&document.querySelector('#dbAccount').textContent==='Fixture dashboard'&&
 document.querySelector('#advancedDbAccount').textContent==='Fixture dashboard';
dashMore.click();
sendFixture({type:'dashboard-failed'});
scenePass=scenePass&&!dashMore.disabled&&!dashBase.disabled&&
 ['dbAccount','dbServer','dbLevel','dbBudget','advancedDbAccount','advancedDbPlatform','advancedDbIdentity',
  'advancedDbPlatformId','advancedDbBudget','advancedDbUpdated'].every(id=>document.getElementById(id).textContent==='—');
sendFixture('detail:dashboard');
var dashRetryGroup=document.querySelector('#dashboardActions');
dashBase.focus();dashBase.click();
scenePass=scenePass&&window.__sceneCommands.at(-1)==='dashboard-refresh'&&dashBase.disabled&&
 !!dashRetryGroup&&document.activeElement===dashRetryGroup&&dashRetryGroup.getAttribute('aria-describedby')==='dashboardResult';
sendFixture({type:'dashboard-details',connected:false,phase:null,activity:'None',clientProcess:true});
scenePass=scenePass&&!dashBase.disabled&&!dashMore.disabled&&document.querySelector('#dbAccount').textContent==='—'&&
 document.querySelector('#dbPhase').textContent==='未连接'&&document.querySelector('#advancedDbPhase').textContent==='未连接'&&
 document.querySelector('#advancedDbActivity').textContent==='待确认';
sendFixture('detail:dashboard-advanced');
sendFixture({type:'dashboard-details',connected:true,phase:'InProgress'});
var respawnRead=document.querySelector('#advancedRespawnRefresh'),respawnText=document.querySelector('#advancedRespawnStatus');
var respawnInitial=respawnText.textContent,respawnCount=()=>window.__sceneCommands.filter(m=>m==='dashboard-respawn-refresh').length;
var respawnBefore=respawnCount();
respawnRead.click();respawnRead.click();
scenePass=scenePass&&respawnRead.disabled&&respawnCount()===respawnBefore+1&&respawnText.textContent!==respawnInitial;
sendFixture('detail:dashboard'); // Native cancels the pending read without publishing a terminal message.
sendFixture('detail:dashboard-advanced');
sendFixture({type:'dashboard-details',connected:false});
scenePass=scenePass&&!respawnRead.disabled&&respawnCount()===respawnBefore+1&&respawnText.textContent===respawnInitial;
sendFixture({type:'dashboard-details',connected:true,phase:'InProgress'});
respawnRead.click();
scenePass=scenePass&&respawnRead.disabled&&respawnCount()===respawnBefore+2;
sendFixture({type:'advanced-respawn',status:'dead',seconds:17});
scenePass=scenePass&&!respawnRead.disabled&&respawnText.textContent.includes('17');
sendFixture({type:'dashboard-details',connected:false,phase:null,activity:'None'});
scenePass=scenePass&&!respawnRead.disabled&&respawnText.textContent===respawnInitial;
sendFixture('home');sendFixture('detail:dashboard-advanced');
scenePass=scenePass&&!respawnRead.disabled&&respawnText.textContent===respawnInitial&&respawnCount()===respawnBefore+2;
sendFixture('detail:quick-messages');
var quickButton=document.querySelector('#quickSave'),commandCount=window.__sceneCommands.length;
sendFixture({type:'quick-message-result',status:'unavailable'});
quickButton.click();
scenePass=scenePass&&quickButton.disabled&&window.__sceneCommands.length===commandCount;
var quickFixture={type:'quick-message-settings',panelLabel:'喊话面板',panelKey:'',panelSlots:Array(10).fill(''),panelOff:'关闭',presets:['Fixture'],hotkeys:['Ctrl+1','','','',''],intervalMs:0};
sendFixture(quickFixture);
var quickDraft=document.querySelector('#quickPreset0');
var panelEntry=document.querySelector('#quickPanel');
scenePass=scenePass&&!panelEntry.hidden&&panelEntry.textContent===quickFixture.panelLabel;
panelEntry.click();
var panelFields=document.querySelectorAll('#quickPanelRows input');
scenePass=scenePass&&panelFields.length===10&&panelFields[9].maxLength===120&&!document.querySelector('#quickPanelPage').hidden;
document.querySelector('#quickPanelKey').value='Ctrl';panelFields[9].value='集合';
document.querySelector('#quickPanelSave').click();
scenePass=scenePass&&window.__sceneCommands.at(-1)==='quick-panel-save:'+JSON.stringify(['Ctrl',...Array(9).fill(''),'集合']);
sendFixture({type:'quick-panel-result',saved:true,message:'OK'});
document.querySelector('#quickRandom').click();
var randomField=document.querySelector('#randomLines'),randomKey=document.querySelector('#randomKey');
scenePass=scenePass&&randomKey.value===''&&randomField.value==='';
parseRandomFile('lines.txt',new TextEncoder().encode(' A01\r\n\nA02\nA01'));
parseRandomFile('extra.json',new TextEncoder().encode('["A02","A03"]'));
scenePass=scenePass&&randomField.value==='A01\nA02\nA03';
var beforeInvalid=randomField.value;
try{parseRandomFile('bad.json',new TextEncoder().encode('[3]'));scenePass=false;}catch(e){}
scenePass=scenePass&&randomField.value===beforeInvalid;
randomKey.value='F8';
document.querySelector('#randomSave').click();
scenePass=scenePass&&window.__sceneCommands.at(-1)==='quick-random-save:F8:["A01","A02","A03"]';
sendFixture({type:'quick-random-result',status:'saved'});
document.querySelector('#quickFixed').click();
scenePass=scenePass&&document.querySelector('#quickPanelPage').hidden&&quickDraft.value==='Fixture';
// A light raised surface paired with this palette's pale text used to hide presets.
{
 const grid={id:'brutalist-grid',background:'#0A0A0A',surface:'#0F0F0F',surfaceRaised:'#EFECE0',
  text:'#F7F4EA',muted:'#C3BFB3',accent:'#2449DC',border:'#F5F2E8',light:false};
 const ink=getComputedStyle(quickDraft),fg=ink.color,bg=ink.backgroundColor;
 const sample=document.createElement('canvas').getContext('2d',{willReadFrequently:true});
 const luminance=color=>{
  sample.fillStyle=color;sample.fillRect(0,0,1,1);
  return Array.from(sample.getImageData(0,0,1,1).data.slice(0,3),v=>v/255)
   .map(v=>v<=.04045?v/12.92:Math.pow((v+.055)/1.055,2.4))
   .reduce((sum,v,i)=>sum+v*[.2126,.7152,.0722][i],0);
 };
 try{
  sendFixture({type:'themes',selected:grid.id,items:[grid]});
  const a=luminance(ink.color),b=luminance(ink.backgroundColor);
  scenePass=scenePass&&document.documentElement.dataset.skin===grid.id&&
   (Math.max(a,b)+.05)/(Math.min(a,b)+.05)>=4.5;
 }finally{sendFixture(skinAck);}
 scenePass=scenePass&&document.documentElement.dataset.skin===palette.id&&ink.color===fg&&ink.backgroundColor===bg;
}
var quickInvalid=document.querySelector('#quickPreset2'),invalidCommandCount=window.__sceneCommands.length;
quickInvalid.value='\u4e2d'.repeat(301);
quickButton.focus();quickButton.click();
scenePass=scenePass&&document.activeElement===quickInvalid&&quickInvalid.getAttribute('aria-invalid')==='true'&&
 document.getElementById(quickInvalid.getAttribute('aria-describedby')).textContent.includes('301/300')&&
 quickInvalid.value.length===301&&window.__sceneCommands.length===invalidCommandCount;
quickInvalid.value='A\nB\nC\nD\nE';quickInvalid.dispatchEvent(new Event('input'));
scenePass=scenePass&&quickInvalid.getAttribute('aria-invalid')==='true'&&window.__sceneCommands.length===invalidCommandCount;
quickInvalid.value='';quickInvalid.dispatchEvent(new Event('input'));
scenePass=scenePass&&!quickInvalid.hasAttribute('aria-invalid')&&!quickInvalid.hasAttribute('aria-describedby');
quickDraft.value='Fixture draft';
var quickOriginalConfirm=window.confirm,quickPrompts=[],quickCommandTotal=window.__sceneCommands.length;
window.confirm=function(message){quickPrompts.push(message);return false;};
var quickReadButton=document.querySelector('[data-action="quick-message-refresh"]');
quickReadButton.focus();quickReadButton.click();
scenePass=scenePass&&document.activeElement===quickReadButton&&window.__sceneCommands.length===quickCommandTotal;
document.querySelector('#detail [data-action="back"]').click();
window.confirm=quickOriginalConfirm;
scenePass=scenePass&&quickPrompts.length===2&&window.__sceneCommands.length===quickCommandTotal&&quickDraft.value==='Fixture draft';
var quickRouteChoice=document.querySelector('#quickMessagePage [data-route="efficiency"]');
var quickWasOpen=document.body.dataset.sidebar==='open',quickRouteAsks=[];
window.confirm=function(text){quickRouteAsks.push(text);return false;};
quickRouteChoice.click();
sendFixture('sidebar:open');
document.querySelector('#other [data-route="appearance"]').click();
document.querySelector('#other [data-route="quick-messages"]').click();
scenePass=scenePass&&quickRouteAsks.length===3&&quickRouteAsks[2]===quickPrompts[0]&&
 window.__sceneCommands.length===quickCommandTotal&&document.body.dataset.sidebar==='open'&&quickDraft.value==='Fixture draft';
sendFixture('sidebar:close');
window.confirm=function(){return true;};
quickRouteChoice.click();
window.confirm=quickOriginalConfirm;
scenePass=scenePass&&window.__sceneCommands.length===quickCommandTotal+1&&window.__sceneCommands.at(-1)==='open:efficiency';
if(quickWasOpen)sendFixture('sidebar:open');
quickButton.click();
sendFixture({type:'quick-message-result',status:'hotkey-conflict'});
sendFixture(quickFixture);
scenePass=scenePass&&!quickButton.disabled&&document.querySelector('#quickPreset0').value==='Fixture draft';
sendFixture('detail:efficiency-advanced');
var rankFixture={type:'advanced-settings',loginRankEnabled:false,loginRankQueue:'RANKED_SOLO_5x5',rankedQueues:['RANKED_SOLO_5x5'],
 loginRankTier:'CHALLENGER',rankedTiers:['GOLD','MASTER','GRANDMASTER','CHALLENGER'],loginRankDivision:'',rankedDivisions:['I','II','III','IV']};
var restoreTier=document.querySelector('#advancedRankTier'),restoreDivision=document.querySelector('#advancedRankDivision');
var restoreButton=document.querySelector('#advancedToolsPage button[data-advanced-group="rank"]'),restoreCount=window.__sceneCommands.length;
sendFixture(rankFixture);document.querySelector('#advancedRankEnabled').click();
scenePass=scenePass&&restoreDivision.disabled&&restoreDivision.value===''&&window.__sceneCommands.length===restoreCount;
restoreButton.click();
scenePass=scenePass&&window.__sceneCommands.at(-1)==='advanced-save:rank:{"enabled":true,"queue":"RANKED_SOLO_5x5","tier":"CHALLENGER","division":""}';
sendFixture({type:'advanced-result',group:'rank',status:'saved'});
restoreTier.value='GOLD';restoreTier.dispatchEvent(new Event('change'));restoreDivision.value='III';
restoreTier.value='MASTER';restoreTier.dispatchEvent(new Event('change'));
scenePass=scenePass&&restoreDivision.disabled&&restoreDivision.value==='';
restoreTier.value='GOLD';restoreTier.dispatchEvent(new Event('change'));
scenePass=scenePass&&!restoreDivision.disabled&&restoreDivision.value==='III'&&window.__sceneCommands.length===restoreCount+1;
sendFixture('detail:presence-advanced');
sendFixture({type:'profile-customization-options',kind:'champions',items:[{id:22,name:'Ashe'},{id:23,name:'Other'}]});
var customizationChampion=document.querySelector('#profileChampion'),customizationStatus=document.querySelector('#profileCustomizationStatus');
scenePass=scenePass&&customizationChampion.value===''&&customizationChampion.options[0].disabled&&
 getComputedStyle(customizationStatus).position==='sticky';
customizationChampion.value='22';customizationChampion.dispatchEvent(new Event('change'));
scenePass=scenePass&&window.__sceneCommands.at(-1)==='profile-customization-champion:22';
var profileSkinFixture={type:'profile-customization-options',kind:'skins',items:[{id:22001,name:'FixtureSkin'}]};
var profileReadButton=document.querySelector('[data-action="profile-customization-refresh"]');
var profileCanApply=document.querySelector('#profileSkinApply'),profilePreview=document.querySelector('#profileUnownedPreview');
var profileCatalogCleared=function(){return !customizationChampion.options.length&&!document.querySelector('#profileSkin').options.length&&
 profileCanApply.disabled&&profilePreview.disabled&&document.querySelector('#profileUnownedArt').hidden&&!profileReadButton.disabled&&
 !document.querySelector('#profileCustomizationPage [data-route]').disabled&&
 Array.from(document.querySelectorAll('#profileCustomizationPage [data-profile-action]')).every(b=>b.disabled);};
sendFixture({type:'profile-customization-result',status:'loading'});
var profileReadCount=window.__sceneCommands.length,profileChoice=document.querySelector('#profileSkin');
customizationChampion.value='23';customizationChampion.dispatchEvent(new Event('change'));
scenePass=scenePass&&!customizationChampion.disabled&&window.__sceneCommands.length===profileReadCount;
sendFixture(profileSkinFixture);
scenePass=scenePass&&customizationChampion.value==='23'&&!profileChoice.options.length&&profileCanApply.disabled&&profilePreview.disabled&&
 window.__sceneCommands.length===profileReadCount+1&&window.__sceneCommands.at(-1)==='profile-customization-champion:23';
sendFixture({type:'profile-customization-result',status:'loading'});
sendFixture({type:'profile-customization-options',kind:'skins',items:[{id:23001,name:'OtherSkin'}]});
scenePass=scenePass&&profileChoice.value==='23001'&&!profileCanApply.disabled&&!profilePreview.disabled;
customizationChampion.value='22';customizationChampion.dispatchEvent(new Event('change'));
sendFixture({type:'profile-customization-result',status:'failed'});
scenePass=scenePass&&customizationChampion.value===''&&!customizationChampion.disabled&&!profileChoice.options.length&&profileCanApply.disabled;
customizationChampion.value='22';customizationChampion.dispatchEvent(new Event('change'));
sendFixture({type:'profile-customization-result',status:'loading'});
sendFixture({type:'profile-customization-options',kind:'skins',items:[{id:22001,name:'First'},{id:22002,name:'Next'}]});
var artGroup=document.querySelector('#profileArtReview'),artChoice=document.querySelector('#profileSkin');
var artCommands=window.__sceneCommands.length;
profilePreview.focus();profilePreview.click();
scenePass=scenePass&&profilePreview.disabled&&document.activeElement===artGroup&&artGroup.getAttribute('aria-busy')==='true'&&
 window.__sceneCommands.at(-1)==='profile-unowned-preview:22001';
artChoice.focus();artChoice.value='22002';artChoice.dispatchEvent(new Event('change'));
scenePass=scenePass&&!profilePreview.disabled&&document.activeElement===artChoice&&!artGroup.hasAttribute('aria-busy')&&
 window.__sceneCommands.length===artCommands+1&&!customizationStatus.textContent.includes('正在读取');
profilePreview.focus();profilePreview.click();
sendFixture({type:'profile-unowned-preview',skin:22001,jpeg:null});
scenePass=scenePass&&profilePreview.disabled&&artGroup.getAttribute('aria-busy')==='true'&&
 window.__sceneCommands.length===artCommands+2&&window.__sceneCommands.at(-1)==='profile-unowned-preview:22002';
sendFixture({type:'profile-customization-result',status:'preview-unavailable'});
scenePass=scenePass&&!profileCanApply.disabled&&!profilePreview.disabled&&customizationChampion.value==='22'&&
 document.activeElement===artGroup&&!artGroup.hasAttribute('aria-busy')&&customizationStatus.textContent.includes('重试');
sendFixture('home');sendFixture('detail:presence-advanced');
sendFixture({type:'profile-customization-result',status:'unavailable'});
scenePass=scenePass&&profileCatalogCleared()&&customizationStatus.textContent.includes('重新读取');
profileReadButton.click();
scenePass=scenePass&&window.__sceneCommands.at(-1)==='profile-customization-refresh';
sendFixture({type:'profile-customization-options',kind:'champions',items:[{id:22,name:'Ashe'}]});
customizationChampion.value='22';customizationChampion.dispatchEvent(new Event('change'));
sendFixture(profileSkinFixture);
scenePass=scenePass&&!profileCanApply.disabled&&!profilePreview.disabled;
sendFixture({type:'profile-customization-result',status:'session-changed'});
sendFixture(profileSkinFixture);
scenePass=scenePass&&profileCatalogCleared()&&customizationStatus.textContent.includes('会话');
sendFixture('detail:profile');
var profileStatValues=function(){return Array.from(document.querySelectorAll('#profilePage .dashboard-card strong'),x=>x.textContent).join(',');};
sendFixture({type:'local-profile-unavailable'});
scenePass=scenePass&&profileStatValues()==='—,—,—,—,—,—'&&document.querySelector('#profileDates').textContent==='暂不可用';
sendFixture({type:'local-profile',localOnly:false,played:2,activeDays:13,streak:3,recent7:5,recent30:8,newThisMonth:1,
 firstSeen:'2025-03-02',lastSeen:'2025-03-15',accounts:[{name:'FixtureProfile',seen:4}]});
scenePass=scenePass&&profileStatValues()==='2,13,3,5,8,1'&&document.querySelector('#profileAccountList').textContent.includes('FixtureProfile');
sendFixture({type:'local-profile-unavailable'});
scenePass=scenePass&&profileStatValues()==='—,—,—,—,—,—'&&document.querySelector('#profileMode').textContent==='本地统计暂不可用'&&
 document.querySelector('#profileDates').textContent==='暂不可用'&&document.querySelector('#profileAccountList').textContent==='近期账号暂不可用'&&
 document.querySelector('#profileStatus').textContent.includes('稍后刷新');
document.querySelector('[data-action="profile-refresh"]').click();
scenePass=scenePass&&window.__sceneCommands.at(-1)==='profile-refresh';
sendFixture({type:'local-profile',localOnly:true,played:0,activeDays:0,streak:0,recent7:0,recent30:0,newThisMonth:0,accounts:[]});
scenePass=scenePass&&profileStatValues()==='0,0,0,0,0,0'&&document.querySelector('#profileAccountList').textContent==='暂无本地游戏账号记录'&&
 document.querySelector('#profileStatus').textContent==='本地使用数据已更新';
sendFixture({type:'local-esc-state',exists:false,enabled:false,result:'idle'});
scenePass=scenePass&&!document.querySelector('#localEscSave').disabled&&document.querySelector('#localEscApply').disabled;
{
 const pages=document.getElementById('pages'),limit=pages.style.maxHeight,top=pages.scrollTop;
 const save=document.getElementById('localEscSave'),count=window.__sceneCommands.length;
 pages.style.maxHeight='212px';
 save.focus({preventScroll:true});save.scrollIntoView({block:'end'});
 save.click();
 scenePass=scenePass&&save.disabled&&window.__sceneCommands.slice(count).join(',')==='local-esc-save';
 sendFixture({type:'local-esc-state',exists:true,files:3,savedAt:'2026-12-04T05:00:00Z',enabled:false,result:'saved'});
 scenePass=scenePass&&document.activeElement.id==='localEscActions'&&choiceFeedbackVisible(document.getElementById('localEscResult'));
 pages.style.maxHeight=limit;pages.scrollTop=top;
}
scenePass=scenePass&&!document.querySelector('#localEscApply').disabled&&document.querySelector('#localEscPrimary').textContent.includes('3');
document.querySelector('#localEscApply').click();
scenePass=scenePass&&window.__sceneCommands[window.__sceneCommands.length-1]==='local-esc-apply';
sendFixture({type:'local-esc-state',exists:true,files:3,enabled:false,result:'applied'});
document.querySelector('#localEscAuto').click();
scenePass=scenePass&&window.__sceneCommands[window.__sceneCommands.length-1]==='local-esc-auto:true';
sendFixture({type:'local-esc-state',exists:true,files:3,enabled:true,result:'enabled'});
scenePass=scenePass&&document.querySelector('#localEscAuto').checked;
sendFixture({type:'local-esc-state',exists:false,invalid:true,enabled:true,result:'failed'});
scenePass=scenePass&&document.querySelector('#localEscApply').disabled&&!document.querySelector('#localEscSave').disabled;
var confirmOriginal=window.confirm,invalidEscPrompt='',escCommands=window.__sceneCommands.length;
window.confirm=function(message){invalidEscPrompt=message;return false;};
document.querySelector('#localEscSave').click();
window.confirm=confirmOriginal;
scenePass=scenePass&&invalidEscPrompt.includes('可能替换原配置')&&window.__sceneCommands.length===escCommands;
var escRead=document.querySelector('#localEscCard [data-action="profile-refresh"]');
var escBounds=document.querySelector('#pages').getBoundingClientRect();
scenePass=scenePass&&!!escRead&&escRead.getBoundingClientRect().top>=escBounds.top&&escRead.getBoundingClientRect().bottom<=escBounds.bottom;
escRead.focus();escRead.click();
[escRead,document.querySelector('#localEscSave')].forEach(function(button){
 var held=new KeyboardEvent('keydown',{key:'Enter',repeat:true,bubbles:true,cancelable:true});
 var fresh=new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true});
 button.dispatchEvent(held);button.dispatchEvent(fresh);
 scenePass=scenePass&&held.defaultPrevented&&!fresh.defaultPrevented;
});
sendFixture({type:'local-esc-state',exists:true,files:3,enabled:true,result:'failed'});
scenePass=scenePass&&document.activeElement===escRead&&window.__sceneCommands.slice(escCommands).join(',')==='profile-refresh'&&
 !document.querySelector('#localEscApply').disabled&&document.querySelector('#localEscPrimary').textContent.includes('3');
sendFixture({type:'local-esc-state',exists:true,enabled:true,conflict:true,result:'directory-missing'});
scenePass=scenePass&&document.querySelector('#localEscApply').disabled&&!document.querySelector('#localEscAuto').disabled&&
 document.querySelector('#localEscResult').textContent.includes('未找到')&&document.querySelector('#localEscConflict').textContent.includes('自动恢复');
sendFixture({type:'local-esc-state',exists:true,enabled:false,conflict:false,result:'conflict'});
scenePass=scenePass&&!document.querySelector('#localEscApply').disabled&&!document.querySelector('#localEscResult').textContent&&
 !document.querySelector('#localEscConflict').textContent;
var escReceipt=document.querySelector('#localEscResult'),escPrimary=document.querySelector('#localEscPrimary');
sendFixture({type:'local-esc-state',exists:false,enabled:false,result:'saved'});
scenePass=scenePass&&escPrimary.textContent.includes('未找到')&&escReceipt.textContent.includes('上次保存')&&document.querySelector('#localEscApply').disabled;
sendFixture({type:'local-esc-state',exists:false,invalid:true,enabled:false,result:'saved'});
scenePass=scenePass&&escPrimary.textContent.includes('无法读取')&&escReceipt.textContent.includes('上次保存')&&document.querySelector('#localEscApply').disabled;
sendFixture({type:'local-esc-state',exists:false,invalid:true,enabled:false,result:'failed'});
scenePass=scenePass&&escReceipt.textContent.includes('失败');
sendFixture({type:'local-esc-state',exists:true,files:3,enabled:false,result:'missing'});
scenePass=scenePass&&escPrimary.textContent.includes('3')&&!escReceipt.textContent.includes('请先保存')&&!document.querySelector('#localEscApply').disabled;
sendFixture('detail:cloud-sync');
sendFixture({type:'cloud-result',status:'failed'});
var cloudFeedback=document.querySelector('#cloudResult');
scenePass=scenePass&&cloudFeedback.textContent.length>0&&getComputedStyle(cloudFeedback).position==='sticky'&&
 cloudFeedback.compareDocumentPosition(document.querySelector('#cloudAutoSync'))===Node.DOCUMENT_POSITION_FOLLOWING;
var mockCloudState=function(account){sendFixture({type:'cloud-state',available:true,loggedIn:!!account,
 account:account,localOnly:false,busy:false,status:'Fixture cloud ready'});};
mockCloudState('one@example.invalid');
sendFixture({type:'cloud-result',status:'published',version:42});
mockCloudState('one@example.invalid');
scenePass=scenePass&&cloudFeedback.textContent.includes('42');
mockCloudState('two@example.invalid');
scenePass=scenePass&&!cloudFeedback.textContent;
document.querySelector('#cloudPublish').click();
scenePass=scenePass&&!!cloudFeedback.textContent&&window.__sceneCommands.at(-1)==='cloud-publish';
sendFixture('detail:profile');
sendFixture({type:'cloud-result',status:'published',version:99});
sendFixture('detail:cloud-sync');
scenePass=scenePass&&!cloudFeedback.textContent&&document.querySelector('#cloudPublish').disabled;
mockCloudState('two@example.invalid');
scenePass=scenePass&&!document.querySelector('#cloudPublish').disabled&&!cloudFeedback.textContent;
sendFixture('detail:cleanup');
document.querySelector('#storageCleanupPreview').click();
scenePass=scenePass&&window.__sceneCommands[window.__sceneCommands.length-1]==='storage-cleanup-preview';
document.querySelector('#storageCensusRefresh').click();
scenePass=scenePass&&window.__sceneCommands[window.__sceneCommands.length-1]==='storage-census';
sendFixture({type:'storage-census',groups:[{Id:'app-data',State:'complete',Files:2,Bytes:1048576},
 {Id:'legacy-webview',State:'partial_budget',Files:1,Bytes:2097152}],availableBytes:1073741824});
scenePass=scenePass&&document.querySelector('#storageCensusSummary').textContent.includes('3.00 MiB')&&
 document.querySelector('#storageCensusSummary').textContent.includes('部分')&&
 !document.querySelector('#storageCensusRefresh').disabled;
// Reopening a detached census does not start a scan or renew old disk readings.
var censusSample=document.querySelector('#storageCensusSummary'),censusRetry=document.querySelector('#storageCensusRefresh');
var censusRows=document.querySelector('#storageCensusGroups'),censusVolume=document.querySelector('#storageCensusVolume');
var censusBefore=window.__sceneCommands.length;
censusRetry.click();
scenePass=scenePass&&censusRetry.disabled&&censusSample.textContent.includes('\u4e0a\u6b21')&&
 censusSample.textContent.includes('3.00 MiB')&&censusRows.childElementCount===2&&censusVolume.textContent.includes('1.00 GiB');
sendFixture('home');
sendFixture({type:'storage-census',groups:[],availableBytes:10737418240});
sendFixture('detail:cleanup');
sendFixture({type:'cleanup-state',valid:false,configured:true,administrator:false,busy:false,previewActive:false});
scenePass=scenePass&&!censusRetry.disabled&&censusSample.textContent.includes('\u91cd\u65b0\u626b\u63cf')&&
 censusSample.textContent.includes('3.00 MiB')&&censusRows.childElementCount===2&&window.__sceneCommands.length===censusBefore+1;
censusRetry.click();
sendFixture({type:'storage-census',unavailable:true});
scenePass=scenePass&&!censusRetry.disabled&&!censusRows.childElementCount&&!censusVolume.textContent&&
 !document.querySelector('#storageCensusMaintenance').textContent&&!censusSample.textContent.includes('3.00 MiB');
censusRetry.click();
sendFixture({type:'storage-census',groups:[{Id:'app-data',State:'complete',Files:1,Bytes:4194304}],availableBytes:null});
scenePass=scenePass&&!censusRetry.disabled&&censusSample.textContent.includes('4.00 MiB')&&
 !censusSample.textContent.includes('\u4e0a\u6b21')&&censusRows.childElementCount===1&&
 window.__sceneCommands.slice(censusBefore).join(',')==='storage-census,storage-census,storage-census';
// The next scenarios start with a valid synthetic game directory.
sendFixture({type:'cleanup-state',valid:true,path:'Fixture directory',configured:true,administrator:false,busy:false,previewActive:false});
var driverReceipt=document.querySelector('#cleanupStatus');
sendFixture({type:'cleanup-result',status:'driver-failed'});
scenePass=scenePass&&driverReceipt.textContent.includes('启动失败')&&!driverReceipt.textContent.includes('已启动');
sendFixture({type:'cleanup-result',status:'driver-started'});
scenePass=scenePass&&driverReceipt.textContent.includes('已启动')&&!driverReceipt.textContent.includes('失败');
sendFixture({type:'cleanup-result',status:'driver-retry-failed'});
scenePass=scenePass&&driverReceipt.textContent.includes('曾启动')&&driverReceipt.textContent.includes('本次启动失败');
var cleanupTokenFixture='0123456789abcdef0123456789abcdef';
var cleanupFixture={type:'cleanup-preview',token:cleanupTokenFixture,count:10000,blocked:7500,
 files:23000,directories:500,bytes:4290000};
sendFixture(cleanupFixture);
var cleanupReview=document.querySelector('#cleanupReview');
var cleanupConfirm=document.querySelector('#cleanupConfirm');
var cleanupCancel=document.querySelector('#cleanupCancel');
scenePass=scenePass&&!cleanupReview.hidden&&document.querySelector('#cleanupSetup').hidden&&
 document.querySelector('#cleanupEligible').textContent.replace(/[^0-9]/g,'')==='10000'&&
 document.querySelector('#cleanupProtected').textContent.replace(/[^0-9]/g,'')==='7500'&&
 !document.querySelector('#cleanupTargets')&&cleanupReview.querySelectorAll('dd').length===4;
var cleanupMain=document.querySelector('main');
cleanupMain.style.width='300px';cleanupMain.style.maxHeight='208px';
var cleanupBounds=cleanupMain.getBoundingClientRect();
scenePass=scenePass&&cleanupMain.scrollTop===0&&[cleanupConfirm,cleanupCancel].every(function(button){
 var rect=button.getBoundingClientRect();
 return rect.width>0&&rect.top>=cleanupBounds.top&&rect.bottom<=cleanupBounds.bottom;
});
cleanupMain.style.width='';cleanupMain.style.maxHeight='';
cleanupConfirm.click();cleanupConfirm.click();
scenePass=scenePass&&window.__sceneCommands[window.__sceneCommands.length-1]==='cleanup-confirm:'+cleanupTokenFixture&&
 window.__sceneCommands.filter(function(command){return command==='cleanup-confirm:'+cleanupTokenFixture;}).length===1;
sendFixture({type:'cleanup-result',status:'context-changed'});
scenePass=scenePass&&cleanupReview.hidden&&!document.querySelector('#cleanupSetup').hidden&&
 document.querySelector('#cleanupStatus').textContent.includes('权限发生变化');
sendFixture({type:'cleanup-preview',token:null,count:0,blocked:1234,files:0,directories:0,bytes:0});
cleanupConfirm.click();
scenePass=scenePass&&!cleanupReview.hidden&&cleanupConfirm.disabled&&
 document.querySelector('#cleanupEligible').textContent.replace(/[^0-9]/g,'')==='0'&&
 window.__sceneCommands[window.__sceneCommands.length-1]==='cleanup-confirm:'+cleanupTokenFixture;
var cleanupScan=document.querySelector('#cleanupPreviewButton');
var cleanupStart=window.__sceneCommands.length;
scenePass=scenePass&&document.activeElement===cleanupCancel;
cleanupCancel.click();
scenePass=scenePass&&document.activeElement===cleanupScan;
sendFixture(cleanupFixture);
cleanupCancel.click();
cleanupConfirm.click();
var heldCleanupEnter=new KeyboardEvent('keydown',{key:'Enter',repeat:true,bubbles:true,cancelable:true});
var freshCleanupEnter=new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true});
document.activeElement.dispatchEvent(heldCleanupEnter);
document.activeElement.dispatchEvent(freshCleanupEnter);
scenePass=scenePass&&cleanupReview.hidden&&document.activeElement===cleanupScan&&
 heldCleanupEnter.defaultPrevented&&!freshCleanupEnter.defaultPrevented&&
 window.__sceneCommands.slice(cleanupStart).join(',')==='cleanup-cancel,cleanup-cancel';
[cleanupCancel,cleanupConfirm].forEach(function(button){
 sendFixture(cleanupFixture);
 button.focus();
 var start=window.__sceneCommands.length;
 var escape=new KeyboardEvent('keydown',{key:'Escape',bubbles:true,cancelable:true});
 scenePass=scenePass&&document.activeElement===button;
 document.activeElement.dispatchEvent(escape);
 scenePass=scenePass&&escape.defaultPrevented&&cleanupReview.hidden&&document.activeElement===cleanupScan&&
  window.__sceneCommands.length===start+1&&window.__sceneCommands.at(-1)==='cleanup-cancel';
});
{
 const scope={type:'cleanup-state',valid:true,path:'X:/Mock/Root',configured:true,administrator:true,busy:false,previewActive:false};
 const counts=document.getElementById('cleanupResultCounts'),receipt=document.getElementById('cleanupResultDetail');
 const pages=document.getElementById('pages'),limit=pages.style.maxHeight,start=window.__sceneCommands.length;
 pages.style.maxHeight='210px';
 const token='abcdef0123456789abcdef0123456789';
 sendFixture({...cleanupFixture,token});sendFixture({...scope,path:null,previewActive:true});
 cleanupConfirm.focus();cleanupConfirm.click();
 sendFixture({type:'cleanup-result',status:'deleting'});sendFixture({...scope,busy:true,executing:true});
 sendFixture({type:'cleanup-complete',deletedFiles:1,failures:2,partial:true});sendFixture(scope);
 scenePass=scenePass&&document.activeElement.id==='cleanupReceipt'&&choiceFeedbackVisible(counts)&&
  choiceFeedbackVisible(document.getElementById('cleanupStatus'))&&counts.textContent.includes('失败 2');
 sendFixture({...scope,path:'x:\\mock\\ROOT\\'});sendFixture({...scope,path:null,previewActive:true});sendFixture(scope);
 scenePass=scenePass&&!receipt.hidden&&!!counts.textContent;
 sendFixture({type:'cleanup-result',status:'directory-saved'});sendFixture({...scope,path:'X:/Mock/Elsewhere'});
 scenePass=scenePass&&receipt.hidden&&!counts.textContent&&document.getElementById('cleanupStatus').textContent.includes('已保存')&&
  window.__sceneCommands.slice(start).join(',')==='cleanup-confirm:'+token;
 pages.style.maxHeight=limit;
}
{
 const scope={type:'cleanup-state',valid:true,path:'X:/Mock/Root',configured:true,administrator:false,busy:false,previewActive:false};
 const pages=document.getElementById('pages'),limit=pages.style.maxHeight,start=window.__sceneCommands.length;
 const select=document.getElementById('cleanupSelect'),detect=document.getElementById('cleanupDetect');
 const feedback=document.getElementById('cleanupStatus');
 pages.style.maxHeight='210px';sendFixture(scope);
 select.focus();select.scrollIntoView({block:'end'});select.click();
 sendFixture({type:'cleanup-result',status:'invalid-directory'});
 scenePass=scenePass&&document.activeElement===select&&choiceFeedbackVisible(feedback)&&feedback.textContent.includes('仍显示原目录')&&
  document.getElementById('cleanupPath').textContent===scope.path;
 detect.focus();detect.click();sendFixture({...scope,busy:true});
 sendFixture({type:'cleanup-result',status:'directory-saved'});sendFixture(scope);
 scenePass=scenePass&&document.activeElement.id==='cleanupLocation'&&choiceFeedbackVisible(feedback)&&feedback.textContent.includes('已保存');
 select.focus();select.click();
 scenePass=scenePass&&!feedback.textContent.includes('已保存')&&window.__sceneCommands.slice(start).join(',')==='cleanup-select,cleanup-detect,cleanup-select';
 pages.style.maxHeight=limit;
}
sendFixture('detail:efficiency');
var honorToggle=document.querySelector('#quickSettings [data-setting="autoHonor"]');
var returnToggle=document.querySelector('#quickSettings [data-setting="autoReturn"]');
sendFixture({type:'quick-tools',values:{autoHonor:false,autoReturn:false}});
honorToggle.click();returnToggle.click();
sendFixture({type:'quick-tools',values:{autoHonor:false,autoReturn:false}});
sendFixture({type:'tool-error',setting:'autoHonor'});
scenePass=scenePass&&!!honorToggle.parentElement.querySelector('.setting-error')&&
 !returnToggle.parentElement.querySelector('.setting-error')&&!honorToggle.disabled;
sendFixture({type:'quick-tools',values:{autoHonor:false,autoReturn:true}});
sendFixture({type:'tool-error',setting:'autoReturn'});
scenePass=scenePass&&!returnToggle.parentElement.querySelector('.setting-error');
honorToggle.click();
sendFixture({type:'quick-tools',values:{autoHonor:true,autoReturn:true}});
scenePass=scenePass&&!honorToggle.parentElement.querySelector('.setting-error');
returnToggle.click();
sendFixture('home');
sendFixture({type:'tool-error',setting:'autoReturn'});
scenePass=scenePass&&!document.getElementById('homeActionResult').textContent;
var homeHonor=document.querySelector('#homeAutomation [data-setting="autoHonor"]');
var homeReturn=document.querySelector('#homeAutomation [data-setting="autoReturn"]');
sendFixture({type:'quick-tools',values:{autoHonor:false,autoReturn:false}});
homeHonor.click();homeReturn.click();
sendFixture({type:'quick-tools',values:{autoHonor:false,autoReturn:false}});
sendFixture({type:'tool-error',setting:'autoHonor'});
sendFixture({type:'quick-tools',values:{autoHonor:false,autoReturn:true}});
var homeFailure=homeHonor.parentElement.querySelector('.setting-error');
scenePass=scenePass&&!!homeFailure&&!!homeFailure.title&&homeFailure.title===homeHonor.getAttribute('aria-description')&&
 !homeReturn.parentElement.querySelector('.setting-error')&&!document.getElementById('homeActionResult').textContent;
homeHonor.click();
sendFixture({type:'quick-tools',values:{autoHonor:true,autoReturn:true}});
scenePass=scenePass&&!homeFailure.isConnected&&!homeHonor.hasAttribute('aria-description');
sendFixture('detail:efficiency');
var hotkeyGrid=document.querySelector('#quicktools .quick-hotkeys');
hotkeyGrid.style.maxWidth='300px';
var hotkeyChord='Ctrl+Alt+Shift+Win+NumPad';
sendFixture({type:'quick-tools',values:{},exitHotkey:hotkeyChord+'1',lobbyHotkey:hotkeyChord+'0'});
var hotkeyFits=[document.querySelector('#closeLobbyHotkey'),document.querySelector('#exitGameHotkey')].every(function(field,index){
 return field.value===hotkeyChord+index&&field.clientWidth>0&&field.scrollWidth<=field.clientWidth+1;
});
hotkeyGrid.style.maxWidth='';
sendFixture({type:'quick-tools',values:{autoSearch:true,autoAccept:true,autoReconnect:false,autoHonor:false,autoReturn:false},exitHotkey:'Ctrl+F8',lobbyHotkey:'Ctrl+F9'});
document.querySelector('[data-quick-action="close-lobby"]').click();
scenePass=scenePass&&window.__sceneCommands.at(-1)==='quick-action:close-lobby'&&
 document.querySelector('#toolResult').textContent.includes('正在关闭大厅');
sendFixture({type:'quick-action-result',status:'partial',message:'部分大厅进程仍在运行'});
scenePass=scenePass&&document.querySelector('#toolResult').textContent==='部分大厅进程仍在运行';
sendFixture({type:'quick-action-result',status:'restarted',message:'检测到新的大厅进程'});
scenePass=scenePass&&document.querySelector('#toolResult').textContent==='检测到新的大厅进程';
var hotkey=document.querySelector('#exitGameHotkey');
hotkey.dispatchEvent(new KeyboardEvent('keydown',{key:'F7',code:'F7',ctrlKey:true,bubbles:true,cancelable:true}));
sendFixture({type:'quick-tools',values:{autoSearch:true,autoAccept:true},exitHotkey:'Ctrl+F8',lobbyHotkey:'Ctrl+F9'});
var keysPass=hotkeyFits&&hotkey.value==='Ctrl+F7';
sendFixture({type:'status',connected:true,phase:'ReadyCheck'});
var automationPass=document.querySelector('[data-phase-note="autoSearch"]').textContent==='等待组队大厅'&&
 document.querySelector('[data-phase-note="autoAccept"]').textContent==='当前阶段 · 等待条件';
document.querySelector('[data-action="insight-open"]').click();
var postgameSocialPanel=document.querySelector('#postgameSocialPanel');
var postgamePlayer=document.querySelector('#postgameSocialPlayer'), postgameComment=document.querySelector('#postgameSocialComment');
var postgameReport=postgameSocialPanel.querySelector('[data-postgame-social="Report"]');
scenePass=scenePass&&postgameSocialPanel.hidden;
sendFixture({type:'postgame-social-availability',available:true});
postgameSocialPanel.querySelector('[data-postgame-social="read"]').click();
scenePass=scenePass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:postgame:read'&&postgamePlayer.disabled;
sendFixture({type:'postgame-social-state',revision:7,players:[{index:1,label:'Fixture ally',request:true,block:true,report:true},
 {index:2,label:'<img src=x> Fixture opponent',unblock:true,report:true}],categories:[{id:'LEAVING_AFK',label:'挂机或离开'},
 {id:'VERBAL_ABUSE',label:'文字辱骂'},{id:'RANK_MANIPULATION',label:'操纵段位'},{id:'BOTTING',label:'脚本挂机'}]});
var postgameActions=document.querySelector('#postgameSocialActions');
scenePass=scenePass&&postgamePlayer.value===''&&!postgamePlayer.querySelector('img')&&postgameReport.disabled&&
 postgameActions.hidden&&getComputedStyle(postgameActions).display==='none';
postgamePlayer.value='1';postgamePlayer.dispatchEvent(new Event('change',{bubbles:true}));
var why=postgameSocialPanel.querySelectorAll('#postgameSocialReasons input');
why[0].click();why[1].click();why[2].click();
scenePass=scenePass&&why[3].disabled&&!postgameReport.disabled&&!postgameActions.hidden&&getComputedStyle(postgameActions).display==='grid';
postgameComment.value='old draft';postgamePlayer.value='2';postgamePlayer.dispatchEvent(new Event('change',{bubbles:true}));
scenePass=scenePass&&postgameComment.value===''&&postgameReport.disabled&&
 postgameSocialPanel.querySelector('[data-postgame-social="Block"]').disabled&&
 !postgameSocialPanel.querySelector('[data-postgame-social="Unblock"]').disabled;
why[0].click();postgameComment.value='invalid\u0085control';postgameComment.dispatchEvent(new Event('input'));
scenePass=scenePass&&postgameReport.disabled;
postgameComment.value='explicit details';postgameComment.dispatchEvent(new Event('input'));postgameReport.click();
scenePass=scenePass&&postgameReport.disabled&&window.__sceneCommands[window.__sceneCommands.length-1]===
 'room:postgame:apply:{"revision":7,"index":2,"action":"Report","categories":["LEAVING_AFK"],"comment":"explicit details"}';
sendFixture({type:'postgame-social-availability',available:false});
scenePass=scenePass&&postgameSocialPanel.hidden&&postgameComment.value==='';
sendFixture({type:'quick-insights',server:'客户端报告平台即将维护 · 观测 12-02 15:00:00 · 客户端服务公告未知',postgame:'单双排本局胜点 +24 LP · 评级趋势样本不足（1 胜 / 0 负，各需 3 场）\n对英雄伤害 · 己方 100 / 对方 120'});
scenePass=scenePass&&document.querySelector('#insightPostgame').textContent.includes('+24 LP')&&
 document.querySelector('#insightServer').textContent.includes('客户端报告平台即将维护')&&
 document.querySelector('#insightPostgame').textContent.includes('样本不足')&&
 document.querySelector('#insightPostgame').textContent.includes('\n对英雄伤害 · 己方 100 / 对方 120')&&
 getComputedStyle(document.querySelector('#insightPostgame')).whiteSpace==='pre-line';
var reviewCard=document.querySelector('#postgameReviewCard'),reviewButton=document.querySelector('#postgameReviewButton');
var reviewRows=document.querySelector('#postgameReviewEvents'),reviewStatus=document.querySelector('#postgameReviewStatus');
var reviewNav=document.querySelector('#postgameReviewNavigation'),reviewPrev=document.querySelector('#postgameReviewPrevious'),reviewNext=document.querySelector('#postgameReviewNext'),reviewFilter=document.querySelector('#postgameReviewFilter');
scenePass=scenePass&&reviewCard.hidden;
sendFixture({type:'quick-insights',canReviewPostgame:true});
reviewButton.click();
scenePass=scenePass&&!reviewCard.hidden&&reviewButton.disabled&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:review:read';
var reviewFirst={type:'postgame-review',revision:7,page:1,pages:2,canFilterPersonal:true,status:'第 1 / 2 页 · 事件 1–24 / 25',
 rating:['MVP 参考 · Fixture','KDA 1/1'],economy:['10:03 · 团队经济 己方 10000 / 对方 9000'],events:['10:00 · 己方纳什男爵','<img src=x>'].concat(Array(22).fill('defense tower'))};
sendFixture(reviewFirst);
scenePass=scenePass&&reviewRows.children.length===24&&!reviewButton.disabled&&!reviewRows.querySelector('img')&&
 !reviewNav.hidden&&getComputedStyle(reviewNav).display==='grid'&&reviewPrev.disabled&&!reviewNext.disabled&&reviewRows.start===1&&
 document.querySelector('#postgameReviewRating').textContent.includes('\nKDA 1/1')&&
 document.querySelector('#postgameReviewEconomy').textContent.includes('10:03');
reviewNext.click();
scenePass=scenePass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:review:page:7:2';
sendFixture({type:'postgame-review',revision:7,page:2,pages:2,status:'第 2 / 2 页 · 事件 25–25 / 25',rating:reviewFirst.rating,events:['22:00 · 基地水晶摧毁']});
sendFixture({type:'postgame-review',revision:6,page:1,pages:2,status:'stale',events:['stale']});
scenePass=scenePass&&reviewRows.children.length===1&&reviewRows.start===25&&reviewRows.textContent.includes('22:00')&&
 reviewStatus.textContent.includes('25 / 25')&&!reviewPrev.disabled&&reviewNext.disabled;
reviewPrev.click();
scenePass=scenePass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:review:page:7:1';
sendFixture(reviewFirst);
reviewFilter.click();
scenePass=scenePass&&window.__sceneCommands.at(-1)==='room:review:filter:7:personal'&&reviewFilter.disabled;
sendFixture(reviewFirst);
scenePass=scenePass&&reviewFilter.disabled&&reviewRows.children.length===24;
sendFixture({type:'postgame-review',revision:8,page:1,pages:1,personalOnly:true,canFilterPersonal:true,events:['只显示本人事件']});
scenePass=scenePass&&!reviewFilter.disabled&&reviewFilter.textContent==='查看全部事件'&&reviewRows.children.length===1&&reviewNav.hidden&&
 getComputedStyle(reviewNav).display==='none';
reviewFilter.click();
scenePass=scenePass&&window.__sceneCommands.at(-1)==='room:review:filter:8:all';
sendFixture(Object.assign({},reviewFirst,{revision:9}));
scenePass=scenePass&&reviewFilter.textContent==='仅看本人事件'&&reviewRows.children.length===24;
sendFixture({type:'quick-insights-loading'});
sendFixture(reviewFirst);
scenePass=scenePass&&reviewCard.hidden&&reviewNav.hidden&&reviewRows.children.length===0&&reviewStatus.textContent==='';
sendFixture({type:'quick-insights',canReviewPostgame:true});
reviewButton.click();
sendFixture(reviewFirst);
scenePass=scenePass&&reviewButton.disabled&&reviewRows.children.length===0&&reviewNav.hidden;
sendFixture({type:'postgame-review',revision:10,page:1,pages:1,status:'unavailable'});
scenePass=scenePass&&!reviewButton.disabled&&reviewRows.children.length===0&&reviewNav.hidden&&reviewStatus.textContent==='unavailable';
sendFixture({type:'quick-insights',ranked:'单双排 黄金 II 50 LP · 评级相对段位参考 +12 LP',rewards:'Reward overview',
 rewardDetails:{summary:'Fixture totals',loot:['Essence ×23','<img src=x> shard ×2'],missions:['Active task · 0/5']}});
scenePass=scenePass&&document.querySelector('#insightRanked').textContent.includes('参考 +12 LP')&&
 !document.querySelector('#insightPostgame').textContent.includes('+24 LP');
var rewardPanel=document.querySelector('#rewardDetailPanel'),rewardList=document.querySelector('#rewardDetailList'),rewardFilter=document.querySelector('#rewardFilter'),rewardKind=document.querySelector('#rewardKind');
var rewardPass=!rewardPanel.hidden&&rewardList.children.length===2&&rewardList.textContent.includes('<img src=x>')&&!rewardList.querySelector('img');
rewardFilter.value='essence';rewardFilter.dispatchEvent(new Event('input'));
rewardPass=rewardPass&&rewardList.children.length===1&&rewardList.textContent.includes('Essence');
rewardFilter.value='';rewardFilter.dispatchEvent(new Event('input'));rewardKind.value='missions';rewardKind.dispatchEvent(new Event('change'));
rewardPass=rewardPass&&rewardList.children.length===1&&rewardList.textContent.includes('0/5');
sendFixture({type:'quick-insights',rewardDetails:{summary:'Partial',loot:null,missions:[]}});
rewardKind.value='loot';rewardKind.dispatchEvent(new Event('change'));rewardPass=rewardPass&&rewardList.textContent==='数据不可用';
rewardKind.value='missions';rewardKind.dispatchEvent(new Event('change'));rewardPass=rewardPass&&rewardList.textContent==='无匹配记录';
sendFixture({type:'quick-insights',rewardDetails:{summary:'Inventory',revision:7,canRefresh:true,loot:['Old item','New chest'],newIndices:[2],missions:[]}});
rewardKind.value='loot';rewardKind.dispatchEvent(new Event('change'));
rewardPanel.open=true;rewardFilter.value='new';rewardFilter.dispatchEvent(new Event('input'));
var lootAck=rewardList.querySelector('button'),lootRefresh=document.querySelector('#lootRefresh');
rewardPass=rewardPass&&!!lootAck&&!lootRefresh.disabled;
if(lootAck)lootAck.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:ack:7:2'&&lootRefresh.disabled&&rewardPanel.open&&rewardFilter.value==='new';
sendFixture({type:'quick-insights',lootStatus:'Confirmed',rewardDetails:{summary:'Inventory',revision:8,canRefresh:true,loot:['Old item','New chest'],newIndices:[],missions:[]}});
rewardPass=rewardPass&&!rewardList.querySelector('button')&&rewardPanel.open&&rewardFilter.value==='new'&&!lootRefresh.disabled;
lootRefresh.click();rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:refresh:8:0'&&lootRefresh.disabled;
sendFixture({type:'quick-insights',rewardDetails:{summary:'Inventory',revision:50,canRefresh:true,loot:['New A','New B'],newIndices:[1,2],lootMarkBatchCount:2,missions:[]}});
var markBatch=document.querySelector('#lootAckBatch');
rewardKind.value='missions';rewardKind.dispatchEvent(new Event('change'));rewardPass=rewardPass&&markBatch.hidden;
rewardKind.value='loot';rewardKind.dispatchEvent(new Event('change'));
rewardPass=rewardPass&&!markBatch.hidden&&!markBatch.disabled&&markBatch.textContent.includes('2');
markBatch.click();rewardPass=rewardPass&&markBatch.disabled&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:ack-batch:50:0';
sendFixture({type:'quick-insights',rewardDetails:{summary:'Inventory',revision:51,canRefresh:true,loot:['A','B'],newIndices:[],lootMarkBatchCount:0,missions:[]}});
rewardPass=rewardPass&&markBatch.disabled;
sendFixture({type:'quick-insights',rewardDetails:{summary:'Inventory',revision:63,canRefresh:true,loot:['First page'],lootPage:1,lootPages:2,lootPrevious:false,lootNext:true}});
rewardKind.value='loot';rewardKind.dispatchEvent(new Event('change'));
rewardFilter.value='First';rewardFilter.dispatchEvent(new Event('input'));
var lootPrev=rewardList.querySelector('[data-loot-page="previous"]'),lootNext=rewardList.querySelector('[data-loot-page="next"]');
rewardPass=rewardPass&&!!lootPrev&&lootPrev.disabled&&!!lootNext&&!lootNext.disabled;
if(lootNext)lootNext.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:loot-next:63:0'&&rewardFilter.value==='';
sendFixture({type:'quick-insights',rewardDetails:{summary:'Inventory',revision:64,canRefresh:true,loot:['Last item'],lootPage:2,lootPages:2,lootPrevious:true,lootNext:false,recipeIndices:[1]}});
lootPrev=rewardList.querySelector('[data-loot-page="previous"]');lootNext=rewardList.querySelector('[data-loot-page="next"]');
rewardPass=rewardPass&&!!lootPrev&&!lootPrev.disabled&&!!lootNext&&lootNext.disabled&&!!rewardList.querySelector('[data-loot-recipes="1"]');
if(lootPrev)lootPrev.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:loot-previous:64:0';
sendFixture({type:'quick-insights',rewardDetails:{summary:'Inventory',revision:9,canRefresh:true,loot:['Old item','Forge material'],newIndices:[],recipeIndices:[2],missions:[]}});
rewardKind.value='loot';rewardKind.dispatchEvent(new Event('change'));rewardFilter.value='forge';rewardFilter.dispatchEvent(new Event('input'));
var recipeInspect=rewardList.querySelector('button');
rewardPass=rewardPass&&!!recipeInspect&&recipeInspect.textContent==='查看配方';if(recipeInspect)recipeInspect.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:recipes:9:2'&&lootRefresh.disabled;
sendFixture({type:'quick-insights',rewardDetails:{revision:65,canRefresh:true,recipes:[{label:'First recipe',maxRepeat:0}],recipePage:1,recipePages:2,recipePrevious:false,recipeNext:true}});
var recipePrev=rewardList.querySelector('[data-recipe-page="previous"]'),recipeNext=rewardList.querySelector('[data-recipe-page="next"]');
rewardPass=rewardPass&&!!recipePrev&&recipePrev.disabled&&!!recipeNext&&!recipeNext.disabled;
if(recipeNext)recipeNext.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:recipe-next:65:0';
sendFixture({type:'quick-insights',rewardDetails:{revision:66,canRefresh:true,recipes:[{label:'Last recipe',maxRepeat:1,costs:[]}],recipePage:2,recipePages:2,recipePrevious:true,recipeNext:false}});
recipePrev=rewardList.querySelector('[data-recipe-page="previous"]');recipeNext=rewardList.querySelector('[data-recipe-page="next"]');
rewardPass=rewardPass&&!!recipePrev&&!recipePrev.disabled&&!!recipeNext&&recipeNext.disabled&&!!rewardList.querySelector('[data-loot-craft="1"]');
if(recipePrev)recipePrev.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:recipe-previous:66:0';
sendFixture({type:'quick-insights',lootStatus:'Recipes',rewardDetails:{summary:'Inventory',revision:10,canRefresh:true,loot:['Old item','Forge material'],recipeIndices:[2],newIndices:[],missions:[],recipes:[{label:'Locked',maxRepeat:0},{label:'Forge output',maxRepeat:3,costs:[{name:'Material',quantity:2},{name:'Second material',quantity:1}]}]}});
var craftButton=rewardList.querySelector('[data-loot-craft="2"]'),craftRepeat=rewardList.querySelector('input[type=number]');
rewardPass=rewardPass&&rewardKind.value==='recipes'&&rewardFilter.value===''&&!!craftButton&&!!craftRepeat&&!rewardList.querySelector('[data-loot-craft="1"]');
if(craftButton&&craftRepeat){
 craftRepeat.value='4';craftRepeat.dispatchEvent(new Event('input'));rewardPass=rewardPass&&craftButton.disabled;
 craftRepeat.value='3';craftRepeat.dispatchEvent(new Event('input'));rewardPass=rewardPass&&!craftButton.disabled&&craftButton.textContent.includes('×6')&&craftButton.textContent.includes('Second material ×3');
 craftButton.click();rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:craft:10:2:3'&&lootRefresh.disabled;
}
sendFixture({type:'quick-insights',rewardDetails:{summary:'Inventory',revision:11,canRefresh:true,loot:['Remaining material'],recipeIndices:[1],newIndices:[],missions:[]}});
rewardPass=rewardPass&&rewardKind.value==='loot'&&!rewardList.querySelector('[data-loot-craft]');
sendFixture({type:'quick-insights',rewardDetails:{summary:'Inventory',revision:12,canRefresh:true,loot:['Rental','Permanent item'],redeemIndices:[2],recipeIndices:[],newIndices:[],missions:[]}});
rewardFilter.value='permanent';rewardFilter.dispatchEvent(new Event('input'));
var redeemButton=rewardList.querySelector('[data-loot-redeem="2"]');
rewardPass=rewardPass&&!!redeemButton&&!rewardList.querySelector('[data-loot-redeem="1"]');
if(redeemButton)redeemButton.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:redeem:12:2'&&lootRefresh.disabled;
sendFixture({type:'quick-insights',rewardDetails:{summary:'Inventory',revision:25,canRefresh:true,loot:['Rental skin · 7 days'],redeemIndices:[1],rentalIndices:[1],recipeIndices:[],newIndices:[],missions:[]}});
rewardFilter.value='rental';rewardFilter.dispatchEvent(new Event('input'));
var rentButton=rewardList.querySelector('[data-loot-redeem="1"]');
rewardPass=rewardPass&&!!rentButton&&rentButton.textContent==='租用 1 件';
if(rentButton)rentButton.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:redeem:25:1';
sendFixture({type:'quick-insights',lootStatus:'Redeemed',rewardDetails:{summary:'Inventory',revision:13,canRefresh:true,loot:['Permanent item'],redeemIndices:[],recipeIndices:[],newIndices:[],missions:[]}});
rewardFilter.value='permanent';rewardFilter.dispatchEvent(new Event('input'));
rewardPass=rewardPass&&rewardList.textContent.includes('Permanent item')&&!rewardList.querySelector('[data-loot-redeem]')&&!lootRefresh.disabled;
var milestoneButton=document.querySelector('#lootMilestones');
rewardPass=rewardPass&&!!milestoneButton&&!milestoneButton.disabled;
if(milestoneButton)milestoneButton.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:milestones:13:0'&&milestoneButton.disabled;
sendFixture({type:'quick-insights',lootStatus:'Milestones',rewardDetails:{revision:14,canRefresh:true,loot:['Permanent item'],missions:[],milestonesLoaded:true,milestones:['<img src=x> goal 10','Goal 20']}});
rewardPass=rewardPass&&rewardKind.value==='milestones'&&rewardFilter.value===''&&!rewardList.querySelector('img,button')&&rewardList.textContent.includes('<img src=x>');
rewardFilter.value='20';rewardFilter.dispatchEvent(new Event('input'));
rewardPass=rewardPass&&rewardList.textContent==='Goal 20';
sendFixture({type:'quick-insights',rewardDetails:{revision:15,canRefresh:true,milestonesLoaded:true,milestones:null}});
rewardPass=rewardPass&&rewardKind.value==='milestones'&&rewardList.textContent==='数据不可用';
sendFixture({type:'quick-insights',rewardDetails:{revision:16,canRefresh:true,milestonesLoaded:true,milestones:['Group A tier 1','Group A tier 2'],milestoneClaimCounts:[2,2]}});
var milestoneClaim=rewardList.querySelector('[data-milestone-claim="2"]');
rewardPass=rewardPass&&!!milestoneClaim&&milestoneClaim.textContent.includes('2');
if(milestoneClaim)milestoneClaim.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:milestone-claim:16:2';
sendFixture({type:'quick-insights',rewardDetails:{revision:16,canRefresh:true,milestonesLoaded:true,milestones:[]}});
rewardPass=rewardPass&&rewardList.textContent==='无匹配记录';
sendFixture({type:'quick-insights',rewardDetails:{revision:67,canRefresh:true,milestonesLoaded:true,milestones:['Group directory'],milestoneDetailIndices:[1]}});
var milestoneInspect=rewardList.querySelector('[data-milestone-details="1"]');
rewardPass=rewardPass&&!!milestoneInspect&&!rewardList.querySelector('[data-milestone-claim]');
if(milestoneInspect)milestoneInspect.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:milestone-details:67:1';
sendFixture({type:'quick-insights',rewardDetails:{revision:68,canRefresh:true,milestonesLoaded:true,milestones:['Tier page one'],milestoneClaimCounts:[2],milestoneScoped:true,milestonePage:1,milestonePages:2,milestonePrevious:false,milestoneNext:true}});
var milestonePrev=rewardList.querySelector('[data-milestone-page="previous"]'),milestoneNext=rewardList.querySelector('[data-milestone-page="next"]');
rewardPass=rewardPass&&!!milestonePrev&&milestonePrev.disabled&&!!milestoneNext&&!milestoneNext.disabled&&milestoneButton.textContent==='返回里程碑目录';
if(milestoneNext)milestoneNext.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:milestone-next:68:0';
sendFixture({type:'quick-insights',rewardDetails:{revision:69,canRefresh:true,milestonesLoaded:true,milestones:['Tier page two'],milestoneClaimCounts:[2],milestoneScoped:true,milestonePage:2,milestonePages:2,milestonePrevious:true,milestoneNext:false}});
milestonePrev=rewardList.querySelector('[data-milestone-page="previous"]');milestoneNext=rewardList.querySelector('[data-milestone-page="next"]');
rewardPass=rewardPass&&!!milestonePrev&&!milestonePrev.disabled&&!!milestoneNext&&milestoneNext.disabled&&!!rewardList.querySelector('[data-milestone-claim="1"]');
milestoneButton.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:milestones:69:0';
sendFixture({type:'quick-insights',rewardDetails:{revision:16,canRefresh:true,milestonesLoaded:true,milestones:[]}});
var objectiveButton=document.querySelector('#objectivesRead');
rewardPass=rewardPass&&!!objectiveButton&&!objectiveButton.disabled;
if(objectiveButton)objectiveButton.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:objectives:16:0'&&objectiveButton.disabled;
sendFixture({type:'quick-insights',rewardDetails:{revision:17,canRefresh:true,objectivesLoaded:true,missions:['Old task','New reward'],missionClaimIndices:[2],missionViewedIndices:[2]}});
rewardPass=rewardPass&&rewardKind.value==='missions';
rewardFilter.value='new';rewardFilter.dispatchEvent(new Event('input'));
var missionClaim=rewardList.querySelector('[data-mission-claim="2"]');
rewardPass=rewardPass&&!!missionClaim&&!!rewardList.querySelector('[data-mission-viewed="2"]');
if(missionClaim)missionClaim.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:mission-claim:17:2';
sendFixture({type:'quick-insights',rewardDetails:{revision:40,canRefresh:true,objectivesLoaded:true,missions:['Task · 奖励 1/2 · First ×3','Task · 奖励 2/2 · Second ×2'],missionClaimIndices:[1,2],missionViewedIndices:[1,2],missionViewBatchCount:1}});
var choiceClaim=rewardList.querySelector('[data-mission-claim="2"]');
var claimBatch=document.querySelector('#missionClaimBatch');
rewardPass=rewardPass&&claimBatch.disabled&&!claimBatch.hidden;
rewardPass=rewardPass&&!!choiceClaim&&!!rewardList.querySelector('[data-mission-claim="1"]')&&rewardList.textContent.includes('Second ×2');
if(choiceClaim)choiceClaim.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:mission-claim:40:2';
sendFixture({type:'quick-insights',rewardDetails:{revision:42,canRefresh:true,assetViewRequested:true,assets:['点券 · 0','英雄 · 未知','已拥有头像 · 1','已拥有表情 · 未知']}});
var assetRead=document.querySelector('#assetRead');
rewardPass=rewardPass&&rewardKind.value==='assets'&&rewardList.textContent.includes('点券 · 0')&&
 rewardList.textContent.includes('已拥有头像 · 1')&&rewardList.textContent.includes('已拥有表情 · 未知')&&
 !!assetRead&&!assetRead.disabled&&!rewardList.querySelector('button');
if(assetRead)assetRead.click();
rewardPass=rewardPass&&assetRead.disabled&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:asset-overview:42:0';
sendFixture({type:'quick-insights',rewardDetails:{revision:53,canRefresh:true,loot:['Item'],missions:[]}});
var seriesRead=document.querySelector('#seriesRead');
rewardPass=rewardPass&&!!seriesRead&&!seriesRead.disabled;
if(seriesRead)seriesRead.click();
rewardPass=rewardPass&&seriesRead.disabled&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:series-catalog:53:0';
sendFixture({type:'quick-insights',rewardDetails:{revision:54,canRefresh:true,objectivesLoaded:true,missions:['Series only'],seriesDetailIndices:[1]}});
rewardPass=rewardPass&&rewardKind.value==='missions'&&!seriesRead.disabled&&!!rewardList.querySelector('[data-series-details="1"]')&&!rewardList.querySelector('[data-mission-claim]');
sendFixture({type:'quick-insights',rewardDetails:{revision:55,canRefresh:true,objectivesLoaded:true,missions:['Series first page'],seriesDetailIndices:[1],seriesPage:1,seriesPages:3,seriesPrevious:false,seriesNext:true}});
var seriesPrev=rewardList.querySelector('[data-series-page="previous"]'),seriesNext=rewardList.querySelector('[data-series-page="next"]');
rewardPass=rewardPass&&!!seriesPrev&&seriesPrev.disabled&&!!seriesNext&&!seriesNext.disabled;
if(seriesNext)seriesNext.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:series-next:55:0'&&!rewardList.querySelector('[data-series-page]');
sendFixture({type:'quick-insights',rewardDetails:{revision:56,canRefresh:true,objectivesLoaded:true,missions:['Last series'],seriesDetailIndices:[1],seriesPage:3,seriesPages:3,seriesPrevious:true,seriesNext:false}});
seriesPrev=rewardList.querySelector('[data-series-page="previous"]');seriesNext=rewardList.querySelector('[data-series-page="next"]');
rewardPass=rewardPass&&!!seriesPrev&&!seriesPrev.disabled&&!!seriesNext&&seriesNext.disabled;
if(seriesPrev)seriesPrev.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:series-previous:56:0';
sendFixture({type:'quick-insights',rewardDetails:{revision:61,canRefresh:true,objectivesLoaded:true,missions:['Task page one'],missionPage:1,missionPages:2,missionPrevious:false,missionNext:true,missionViewBatchCount:128,missionViewBatchTotal:501}});
var missionPrev=rewardList.querySelector('[data-mission-page="previous"]'),missionNext=rewardList.querySelector('[data-mission-page="next"]');
rewardPass=rewardPass&&!!missionPrev&&missionPrev.disabled&&!!missionNext&&!missionNext.disabled&&document.querySelector('#missionViewedAll').textContent==='批量标记已查看（128/501）';
if(missionNext)missionNext.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:mission-next:61:0';
sendFixture({type:'quick-insights',rewardDetails:{revision:62,canRefresh:true,objectivesLoaded:true,missions:['Task page two'],missionPage:2,missionPages:2,missionPrevious:true,missionNext:false,missionClaimIndices:[1]}});
missionPrev=rewardList.querySelector('[data-mission-page="previous"]');missionNext=rewardList.querySelector('[data-mission-page="next"]');
rewardPass=rewardPass&&!!missionPrev&&!missionPrev.disabled&&!!missionNext&&missionNext.disabled&&!!rewardList.querySelector('[data-mission-claim="1"]');
if(missionPrev)missionPrev.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:mission-previous:62:0';
sendFixture({type:'quick-insights',rewardDetails:{revision:43,canRefresh:true,objectivesLoaded:true,missions:['Daily series','Scoped child'],seriesDetailIndices:[1]}});
var seriesDetails=rewardList.querySelector('[data-series-details="1"]');
rewardPass=rewardPass&&!!seriesDetails&&!rewardList.querySelector('[data-series-details="2"]');
if(seriesDetails)seriesDetails.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:series-details:43:1';
sendFixture({type:'quick-insights',rewardDetails:{revision:41,canRefresh:true,objectivesLoaded:true,missions:['Unknown series','Daily series'],seriesOptIndices:[2]}});
var seriesOpt=rewardList.querySelector('[data-series-opt="2"]');
rewardPass=rewardPass&&!!seriesOpt&&!rewardList.querySelector('[data-series-opt="1"]');
if(seriesOpt)seriesOpt.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:series-opt:41:2';
sendFixture({type:'quick-insights',rewardDetails:{revision:18,canRefresh:true,objectivesLoaded:true,missions:['Pending reward'],missionClaimIndices:[],missionViewedIndices:[1]}});
var missionViewed=rewardList.querySelector('[data-mission-viewed="1"]');
rewardPass=rewardPass&&!!missionViewed&&!rewardList.querySelector('[data-mission-claim]');
if(missionViewed)missionViewed.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:mission-viewed:18:1';
sendFixture({type:'quick-insights',rewardDetails:{revision:26,canRefresh:true,objectivesLoaded:true,missions:['Task A','Task B'],missionViewedIndices:[1,2],missionViewBatchCount:2}});
var viewedAll=document.querySelector('#missionViewedAll');
rewardPass=rewardPass&&!viewedAll.hidden&&!viewedAll.disabled&&viewedAll.textContent.includes('2');
rewardFilter.value='Task A';rewardFilter.dispatchEvent(new Event('input'));
rewardPass=rewardPass&&viewedAll.textContent.includes('2')&&rewardList.children.length===1;
viewedAll.click();
rewardPass=rewardPass&&viewedAll.disabled&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:mission-viewed-all:26:0';
sendFixture({type:'quick-insights',rewardDetails:{revision:27,canRefresh:true,objectivesLoaded:true,missions:['Task A','Task B'],missionViewBatchCount:0}});
rewardPass=rewardPass&&viewedAll.disabled&&!viewedAll.hidden;
sendFixture({type:'quick-insights',rewardDetails:{revision:46,canRefresh:true,objectivesLoaded:true,missions:['Task A','Task B'],missionClaimIndices:[1,2],missionClaimBatchCount:2}});
rewardPass=rewardPass&&!claimBatch.hidden&&!claimBatch.disabled&&claimBatch.textContent.includes('2');
claimBatch.click();
rewardPass=rewardPass&&claimBatch.disabled&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:mission-claim-batch:46:0';
sendFixture({type:'quick-insights',rewardDetails:{revision:47,canRefresh:true,objectivesLoaded:true,missions:['Task A','Task B'],missionClaimBatchCount:0}});
rewardPass=rewardPass&&claimBatch.disabled;
var progressRead=document.querySelector('#progressRead');
rewardPass=rewardPass&&!progressRead.disabled;
progressRead.click();
rewardPass=rewardPass&&progressRead.disabled&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:progress-rewards:47:0';
sendFixture({type:'quick-insights',rewardDetails:{revision:48,canRefresh:true,progressRewardsLoaded:true,progressRewards:['Activity','Unknown event'],eventClaimCounts:[3,0]}});
var eventRead=document.querySelector('#eventRead'),eventClaim=rewardList.querySelector('[data-event-claim="1"]');
rewardPass=rewardPass&&!!eventRead&&!eventRead.disabled&&!!eventClaim&&eventClaim.textContent==='领取活动 3 项奖励'&&!rewardList.querySelector('[data-event-claim="2"]');
if(eventClaim)eventClaim.click();
rewardPass=rewardPass&&eventRead.disabled&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:event-claim:48:1';
sendFixture({type:'quick-insights',rewardDetails:{revision:49,canRefresh:true,progressRewardsLoaded:true,progressRewards:['Activity pending'],eventClaimCounts:[0]}});
rewardPass=rewardPass&&!eventRead.disabled&&!rewardList.querySelector('[data-event-claim]');
eventRead.click();
rewardPass=rewardPass&&eventRead.disabled&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:event-rewards:49:0';
sendFixture({type:'quick-insights',rewardDetails:{revision:149,canRefresh:true,progressRewardsLoaded:true,progressRewards:['First activity'],eventPage:1,eventPages:2,eventPrevious:false,eventNext:true,eventClaimCounts:[0]}});
var eventPrev=rewardList.querySelector('[data-event-page="previous"]'),eventNext=rewardList.querySelector('[data-event-page="next"]');
rewardPass=rewardPass&&!!eventPrev&&eventPrev.disabled&&!!eventNext&&!eventNext.disabled;
rewardFilter.value='previous page';
if(eventNext)eventNext.click();
rewardPass=rewardPass&&rewardFilter.value===''&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:event-next:149:0'&&!rewardList.querySelector('[data-event-page]');
sendFixture({type:'quick-insights',rewardDetails:{revision:150,canRefresh:true,progressRewardsLoaded:true,progressRewards:['Late activity','Other activity'],eventPage:2,eventPages:2,eventPrevious:true,eventNext:false,eventClaimCounts:[3,0]}});
eventPrev=rewardList.querySelector('[data-event-page="previous"]');eventNext=rewardList.querySelector('[data-event-page="next"]');
eventClaim=rewardList.querySelector('[data-event-claim="1"]');
rewardPass=rewardPass&&!!eventPrev&&!eventPrev.disabled&&!!eventNext&&eventNext.disabled&&!!eventClaim;
if(eventClaim)eventClaim.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:event-claim:150:1';
sendFixture({type:'quick-insights',rewardDetails:{revision:151,canRefresh:true,progressRewardsLoaded:true,progressRewards:['Late activity','Other activity'],eventPage:2,eventPages:2,eventPrevious:true,eventNext:false,eventClaimCounts:[0,0]}});
eventPrev=rewardList.querySelector('[data-event-page="previous"]');
rewardPass=rewardPass&&!!eventPrev&&!rewardList.querySelector('[data-event-claim]');
if(eventPrev)eventPrev.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:event-previous:151:0';
sendFixture({type:'quick-insights',rewardDetails:{revision:152,canRefresh:true,progressRewardsLoaded:true,progressRewards:['Activity'],eventDetailIndices:[1],eventClaimCounts:[3]}});
var eventDetails=rewardList.querySelector('[data-event-details="1"]');
rewardPass=rewardPass&&!!eventDetails;
if(eventDetails)eventDetails.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:event-details:152:1';
sendFixture({type:'quick-insights',rewardDetails:{revision:153,canRefresh:true,progressRewardsLoaded:true,progressRewards:['Activity details','Reward option'],eventDetailOpen:true,eventPage:1,eventPages:2,eventPrevious:false,eventNext:true}});
rewardPass=rewardPass&&eventRead.textContent==='返回奖励目录'&&!rewardList.querySelector('[data-event-details]')&&!rewardList.querySelector('[data-event-claim]');
eventNext=rewardList.querySelector('[data-event-page="next"]');
if(eventNext)eventNext.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:event-next:153:0';
sendFixture({type:'quick-insights',rewardDetails:{revision:154,canRefresh:true,progressRewardsLoaded:true,progressRewards:['Activity details','Bonus option'],eventDetailOpen:true,eventPage:2,eventPages:2,eventPrevious:true,eventNext:false}});
eventRead.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:event-rewards:154:0';
sendFixture({type:'quick-insights',rewardDetails:{revision:28,canRefresh:true,progressRewardsLoaded:true,progressRewards:['Main track','Locked track'],progressClaimCounts:[2,0]}});
var progressClaim=rewardList.querySelector('[data-progress-claim="1"]');
rewardPass=rewardPass&&rewardKind.value==='progressRewards'&&rewardFilter.value===''&&!!progressClaim&&
 progressClaim.textContent==='领取 2 组奖励'&&!rewardList.querySelector('[data-progress-claim="2"]');
if(progressClaim)progressClaim.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:progress-claim:28:1';
sendFixture({type:'quick-insights',rewardDetails:{revision:57,canRefresh:true,progressRewardsLoaded:true,progressRewards:['Track','First page'],grantPage:1,grantPages:2,grantPrevious:false,grantNext:true}});
var grantPrev=rewardList.querySelector('[data-grant-page="previous"]'),grantNext=rewardList.querySelector('[data-grant-page="next"]');
rewardPass=rewardPass&&!!grantPrev&&grantPrev.disabled&&!!grantNext&&!grantNext.disabled;
if(grantNext)grantNext.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:grant-next:57:0'&&!rewardList.querySelector('[data-grant-page]');
sendFixture({type:'quick-insights',rewardDetails:{revision:58,canRefresh:true,progressRewardsLoaded:true,progressRewards:['Track','Last page'],grantPage:2,grantPages:2,grantPrevious:true,grantNext:false}});
grantPrev=rewardList.querySelector('[data-grant-page="previous"]');grantNext=rewardList.querySelector('[data-grant-page="next"]');
rewardPass=rewardPass&&!!grantPrev&&!grantPrev.disabled&&!!grantNext&&grantNext.disabled;
if(grantPrev)grantPrev.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:grant-previous:58:0';
sendFixture({type:'quick-insights',rewardDetails:{revision:59,canRefresh:true,progressRewardsLoaded:true,progressRewards:['Track','Nested reward'],grantDetailIndices:[2]}});
var inspectGrant=rewardList.querySelector('[data-grant-details="2"]');
rewardPass=rewardPass&&!!inspectGrant&&!rewardList.querySelector('[data-grant-details="1"]');
if(inspectGrant)inspectGrant.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:grant-details:59:2';
sendFixture({type:'quick-insights',rewardDetails:{revision:60,canRefresh:true,progressRewardsLoaded:true,progressRewards:['Random group','Child definition'],grantDetailOpen:true}});
rewardPass=rewardPass&&rewardList.textContent.includes('Child definition')&&!rewardList.querySelector('[data-grant-open]')&&!rewardList.querySelector('[data-grant-details]')&&progressRead.textContent==='返回奖励目录';
progressRead.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:progress-rewards:60:0';
sendFixture({type:'quick-insights',rewardDetails:{revision:44,canRefresh:true,progressRewardsLoaded:true,progressRewards:['Track','Reward choice','Other choice'],progressClaimCounts:[0,0,0],genericChoices:[null,{minimum:2,maximum:2,labels:['One ×1','Two ×1','Three ×1']},{minimum:1,maximum:1,labels:['Other ×1']}]}});
rewardPass=rewardPass&&!rewardList.querySelector('[data-grant-option]')&&rewardList.querySelectorAll('[data-grant-open]').length===2;
var otherGrant=rewardList.querySelector('[data-grant-open="3"]');if(otherGrant)otherGrant.click();
rewardPass=rewardPass&&rewardList.querySelectorAll('[data-grant-option]').length===1;
var openGrant=rewardList.querySelector('[data-grant-open="2"]');if(openGrant)openGrant.click();
var grantClaim=rewardList.querySelector('[data-grant-claim="2"]'),grantOptions=rewardList.querySelectorAll('[data-grant-option]');
rewardPass=rewardPass&&!rewardList.querySelector('[data-grant-claim="3"]');
rewardPass=rewardPass&&!!grantClaim&&grantClaim.disabled&&grantOptions.length===3&&!rewardList.querySelector('[data-grant-claim="1"]');
if(grantOptions.length===3){grantOptions[0].click();rewardPass=rewardPass&&grantClaim.disabled;grantOptions[2].click();rewardPass=rewardPass&&!grantClaim.disabled;grantOptions[1].click();rewardPass=rewardPass&&!grantOptions[1].checked;grantClaim.click();}
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:grant-claim:44:2:1,3';
sendFixture({type:'quick-insights',rewardDetails:{revision:52,canRefresh:true,progressRewardsLoaded:true,progressRewards:['All rewards'],genericChoices:[{minimum:3,maximum:3,all:true,labels:['One','Two','Three']}] }});
var allGrant=rewardList.querySelector('[data-grant-open="1"]');if(allGrant)allGrant.click();
var allOptions=Array.from(rewardList.querySelectorAll('[data-grant-option]')),allClaim=rewardList.querySelector('[data-grant-claim="1"]');
rewardPass=rewardPass&&allOptions.length===3&&allOptions.every(function(x){return x.checked&&x.disabled;})&&!!allClaim&&!allClaim.disabled&&allClaim.textContent==='领取全部奖励';
if(allClaim)allClaim.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:grant-claim:52:1:1,2,3';
sendFixture({type:'quick-insights',rewardDetails:{revision:29,canRefresh:true,progressRewardsLoaded:true,progressRewards:['Main track'],progressClaimCounts:[0]}});
rewardPass=rewardPass&&rewardKind.value==='progressRewards'&&!rewardList.querySelector('[data-progress-claim]')&&!progressRead.disabled;
var storeRead=document.getElementById('storeRead');
storeRead.click();
rewardPass=rewardPass&&storeRead.disabled&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:store-catalog:29:0';
sendFixture({type:'quick-insights',rewardDetails:{revision:30,canRefresh:true,storeCatalogLoaded:true,storeCatalog:Array.from({length:201},function(_,i){return 'Store item '+i;})}});
rewardPass=rewardPass&&rewardKind.value==='storeCatalog'&&rewardList.querySelectorAll('[role=listitem]').length===200;
var nextStorePage=Array.from(rewardList.querySelectorAll('button')).find(function(b){return b.textContent==='下一页';});
if(nextStorePage)nextStorePage.click();
rewardPass=rewardPass&&!!nextStorePage&&rewardList.textContent.includes('Store item 200');
rewardFilter.value='Store item 200';rewardFilter.dispatchEvent(new Event('input'));
rewardPass=rewardPass&&rewardList.querySelectorAll('[role=listitem]').length===1&&rewardList.textContent.includes('Store item 200');
rewardFilter.value='';rewardFilter.dispatchEvent(new Event('input'));
sendFixture({type:'quick-insights',rewardDetails:{revision:31,canRefresh:true,storeCatalogLoaded:true,storeCatalog:['Icon','Skin'],storePreviewIndices:[1]}});
var previewStore=rewardList.querySelector('[data-store-preview="1"]');
rewardPass=rewardPass&&!!previewStore&&!rewardList.querySelector('[data-store-purchase]')&&!rewardList.querySelector('[data-store-preview="2"]');
if(previewStore)previewStore.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:store-preview:31:1';
sendFixture({type:'quick-insights',rewardDetails:{revision:32,canRefresh:true,storeCatalogLoaded:true,storeCatalog:['Icon RP','Icon BE'],storePurchaseLabels:['100 点券','50 蓝色精萃']}});
var buyStore=rewardList.querySelector('[data-store-purchase="2"]');
rewardPass=rewardPass&&!!buyStore&&buyStore.textContent==='购买 · 50 蓝色精萃';
if(buyStore)buyStore.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:store-purchase:32:2'&&storeRead.disabled;
sendFixture({type:'quick-insights',rewardDetails:{revision:34,canRefresh:true,storeCatalogLoaded:true,storeCatalog:['Chroma + Skin + Champion'],storePurchaseLabels:['100 点券 + 150 蓝色精萃']}});
var mixedBuy=rewardList.querySelector('[data-store-purchase="1"]');
rewardPass=rewardPass&&!!mixedBuy&&mixedBuy.textContent==='购买 · 100 点券 + 150 蓝色精萃'&&rewardList.textContent.includes('Chroma + Skin + Champion');
sendFixture({type:'quick-insights',rewardDetails:{revision:35,canRefresh:true,storeCatalogLoaded:true,storeCatalog:['Rune · 1 件','Rune · 2 件','Rune · 3 件'],storePurchaseLabels:['20 玉石商城代币 · 1 件','40 玉石商城代币 · 2 件','60 玉石商城代币 · 3 件']}});
var quantityBuy=rewardList.querySelector('[data-store-purchase="3"]');
rewardPass=rewardPass&&!!quantityBuy&&quantityBuy.textContent==='购买 · 60 玉石商城代币 · 3 件';
if(quantityBuy)quantityBuy.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:store-purchase:35:3'&&storeRead.disabled;
sendFixture({type:'quick-insights',rewardDetails:{revision:36,canRefresh:true,storeCatalogLoaded:true,storeCatalog:['Jade icon · 可购买','Jade SKU · 需在大厅核对支付方式','Special reward · 含特殊奖励选择'],storePreviewIndices:[1]}});
rewardPass=rewardPass&&!!rewardList.querySelector('[data-store-preview="1"]')&&!rewardList.querySelector('[data-store-preview="2"]')&&!rewardList.querySelector('[data-store-preview="3"]')&&!rewardList.querySelector('[data-store-purchase]')&&rewardList.textContent.includes('需在大厅核对支付方式');
sendFixture({type:'quick-insights',rewardDetails:{revision:37,canRefresh:true,storeCatalogLoaded:true,storeCatalog:['Material · 到账 5','Material · 到账 10'],storePurchaseLabels:['40 点券 · 1 份','80 点券 · 2 份']}});
var grantBuy=rewardList.querySelector('[data-store-purchase="2"]');
rewardPass=rewardPass&&!!grantBuy&&grantBuy.textContent==='购买 · 80 点券 · 2 份'&&rewardList.textContent.includes('到账 10');
if(grantBuy)grantBuy.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:store-purchase:37:2'&&storeRead.disabled;
sendFixture({type:'quick-insights',rewardDetails:{revision:38,canRefresh:true,storeCatalogLoaded:true,storeCatalog:['Skin bundle · Skin 已拥有 / Icon 待领取'],storePurchaseLabels:['0 点券']}});
var bundleBuy=rewardList.querySelector('[data-store-purchase="1"]');
rewardPass=rewardPass&&!!bundleBuy&&bundleBuy.textContent==='购买 · 0 点券'&&rewardList.textContent.includes('Icon 待领取');
if(bundleBuy)bundleBuy.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:store-purchase:38:1'&&storeRead.disabled;
sendFixture({type:'quick-insights',rewardDetails:{revision:39,canRefresh:true,storeCatalogLoaded:true,storeCatalog:['Jade bundle · Skin 已拥有 / Icon 待领取'],storePurchaseLabels:['80 点券 · 同意不可退款']}});
var jadeBundleBuy=rewardList.querySelector('[data-store-purchase="1"]');
rewardPass=rewardPass&&!!jadeBundleBuy&&jadeBundleBuy.textContent==='购买 · 80 点券 · 同意不可退款'&&rewardList.textContent.includes('Icon 待领取');
if(jadeBundleBuy)jadeBundleBuy.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:store-purchase:39:1'&&storeRead.disabled;
sendFixture({type:'quick-insights',rewardDetails:{revision:33,canRefresh:true,storeCatalogLoaded:true,storeCatalog:['Icon pending'],storePurchaseLabels:[null]}});
rewardPass=rewardPass&&!rewardList.querySelector('[data-store-purchase]')&&!storeRead.disabled;
sendFixture({type:'quick-insights',rewardDetails:{revision:19,canRefresh:true,loot:[]}});
var massButton=document.querySelector('#massPreview');
rewardPass=rewardPass&&!!massButton&&!massButton.disabled;
if(massButton)massButton.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:mass-preview:19:0'&&massButton.disabled;
sendFixture({type:'quick-insights',rewardDetails:{revision:20,canRefresh:true,recipes:[{label:'Batch A',mass:true,maxRepeat:1,costs:[{name:'Shard',quantity:2}]}]}});
var batchButton=rewardList.querySelector('[data-loot-craft="1"]');
rewardPass=rewardPass&&rewardKind.value==='recipes'&&!!batchButton&&batchButton.textContent==='分解本组'&&rewardList.querySelector('input').hidden;
if(batchButton)batchButton.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:craft:20:1:1';
sendFixture({type:'quick-insights',rewardDetails:{revision:22,canRefresh:true,recipes:[{label:'Editable batch',mass:true,maxRepeat:1,massCap:3,
massOptions:[{name:'Shard A',quantity:2,maximum:2,unitValue:20,currency:'Essence',currencyKey:'E'},{name:'Shard B',quantity:1,maximum:2,unitValue:30,currency:'Essence',currencyKey:'E'}]}]}});
var edit=rewardList.querySelector('details');edit.open=true;edit.ontoggle();
var massChoices=edit.querySelector('select'),massAmount=edit.querySelector('input[type=number]'),editedButton=rewardList.querySelector('[data-loot-craft="1"]');
rewardPass=rewardPass&&!!massChoices&&!!massAmount&&!!editedButton&&rewardList.textContent.includes('Essence +70');
massChoices.value='2';massChoices.dispatchEvent(new Event('change'));massAmount.value='2';massAmount.dispatchEvent(new Event('change'));
rewardPass=rewardPass&&editedButton.disabled;
massChoices.value='1';massChoices.dispatchEvent(new Event('change'));massAmount.value='0';massAmount.dispatchEvent(new Event('change'));
rewardPass=rewardPass&&!editedButton.disabled&&rewardList.textContent.includes('Essence +60');
if(!editedButton.disabled)editedButton.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:mass-craft:22:1:2=2';
sendFixture({type:'quick-insights',rewardDetails:{revision:21,canRefresh:true,recipes:[{label:'Open chest',recipeType:'OPEN',maxRepeat:10,costs:[{name:'Chest',quantity:1}]}]}});
var openButton=rewardList.querySelector('[data-loot-craft="1"]');
var openRepeat=rewardList.querySelector('input');
rewardPass=rewardPass&&!!openButton&&openButton.textContent.includes('开启 1 次')&&openRepeat.max==='10';
openRepeat.value='2';openRepeat.dispatchEvent(new Event('input'));
if(openButton)openButton.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:craft:21:1:2';
sendFixture({type:'quick-insights',rewardDetails:{revision:24,canRefresh:true,recipes:[{label:'Key fragments',recipeType:'FORGE',forceMaximum:true,maxRepeat:37,costs:[{name:'Fragment',quantity:2}]}]}});
var maxButton=rewardList.querySelector('[data-loot-craft="1"]'),maxRepeat=rewardList.querySelector('input[type=number]');
rewardPass=rewardPass&&!!maxButton&&maxRepeat.disabled&&maxRepeat.value==='37'&&maxRepeat.max==='37'&&maxButton.textContent.includes('Fragment ×74');
maxRepeat.value='20';maxRepeat.dispatchEvent(new Event('input'));
rewardPass=rewardPass&&maxButton.disabled;
maxRepeat.value='37';maxRepeat.dispatchEvent(new Event('input'));maxButton.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:craft-max:24:1:37';
sendFixture({type:'quick-insights',rewardDetails:{revision:23,canRefresh:true,recipes:[{label:'Free slots',recipeType:'FORGE',maxRepeat:20,slots:[
{quantity:2,options:[{key:'A',name:'Shard A',count:4},{key:'B',name:'Shard B',count:4}]},
{quantity:1,options:[{key:'A',name:'Shard A',count:4},{key:'B',name:'Shard B',count:4}]},
{quantity:1,options:[{key:'C',name:'Chest',count:10}]}]}]}});
var slotEdit=rewardList.querySelector('details'),slotButton=rewardList.querySelector('[data-loot-craft="1"]');
rewardPass=rewardPass&&!!slotEdit&&!!slotButton&&slotButton.disabled;
slotEdit.open=true;slotEdit.ontoggle();
var slot1=slotEdit.querySelector('[data-loot-slot="1"]'),slot2=slotEdit.querySelector('[data-loot-slot="2"]'),slot3=slotEdit.querySelector('[data-loot-slot="3"]');
var slotRepeat=rewardList.querySelector('input[type=number]');
rewardPass=rewardPass&&slot3.disabled&&slot3.value==='1';
slot1.value='2';slot1.dispatchEvent(new Event('change'));slot2.value='2';slot2.dispatchEvent(new Event('change'));
rewardPass=rewardPass&&!slotButton.disabled&&slotRepeat.max==='1'&&rewardList.textContent.includes('Shard B ×3');
slotRepeat.value='2';slotRepeat.dispatchEvent(new Event('input'));
rewardPass=rewardPass&&slotRepeat.value==='1';
slot2.value='1';slot2.dispatchEvent(new Event('change'));
rewardPass=rewardPass&&slotRepeat.max==='2';
slotRepeat.value='2';slotRepeat.dispatchEvent(new Event('input'));slotButton.click();
rewardPass=rewardPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:loot:slot-craft:23:1:2:2,1,1';
sendFixture({type:'quick-insights-loading'});rewardPass=rewardPass&&rewardPanel.hidden&&rewardList.textContent===''&&rewardFilter.value==='';
document.querySelector('[data-room-action="read"]').click();
sendFixture({type:'room-state',revision:2,available:true,canCreateCustom:true,canStartCustom:false,listedRoomStatus:'自定义房间 · 1 间',listedRooms:[{id:1,label:'Friendly match · 3/10 人 · 需密码',canJoin:false,canJoinLocked:true},{id:2,label:'Open match · 1/10 人',canJoin:true}]});
var createCustom=document.querySelector('[data-room-action="CustomCreate"]'),startCustom=document.querySelector('[data-room-action="CustomStart"]');
var listedRoom=document.querySelector('#roomListed'),listedRow=document.querySelector('#roomListedRow');
var roomPass=!createCustom.disabled&&startCustom.disabled&&!listedRow.hidden&&!listedRoom.disabled&&
 listedRoom.options.length===2&&listedRoom.options[0].textContent.includes('3/10')&&listedRoom.options[0].textContent.includes('需密码');
var listedJoin=document.querySelector('[data-room-action="JoinListedRoom"]');
function fitsRoomRow(element){
 var row=listedRow.getBoundingClientRect(),r=element.getBoundingClientRect();
 return r.width>0&&r.left>=row.left&&r.right<=row.right;
}
roomPass=roomPass&&listedJoin.disabled&&fitsRoomRow(listedRoom)&&fitsRoomRow(listedJoin)&&
 fitsRoomRow(document.querySelector('[data-room-action="JoinLockedListedRoom"]'));
listedRoom.value='1';listedRoom.dispatchEvent(new Event('change'));roomPass=roomPass&&listedJoin.disabled;
var lockedJoin=document.querySelector('[data-room-action="JoinLockedListedRoom"]');
roomPass=roomPass&&!lockedJoin.disabled;
lockedJoin.click();
roomPass=roomPass&&window.__sceneCommands.at(-1)==='room:apply:2:JoinLockedListedRoom:1'&&lockedJoin.disabled;
sendFixture({type:'room-state',revision:2,available:true,canCreateCustom:true,canStartCustom:false,listedRoomStatus:'自定义房间 · 1 间',listedRooms:[{id:2,label:'Open match · 1/10 人',canJoin:true}]});

listedRoom.value='2';listedRoom.dispatchEvent(new Event('change'));roomPass=roomPass&&!listedJoin.disabled;
listedJoin.click();
roomPass=roomPass&&window.__sceneCommands.at(-1)==='room:apply:2:JoinListedRoom:2'&&listedJoin.disabled;
sendFixture({type:'room-state',revision:2,available:true,canCreateCustom:true,canStartCustom:false});
createCustom.click();
var customMessage=window.__sceneCommands[window.__sceneCommands.length-1];
roomPass=roomPass&&customMessage.startsWith('room:custom:')&&createCustom.disabled;
if(customMessage.startsWith('room:custom:')){
 var customCommand=JSON.parse(customMessage.substring('room:custom:'.length));
 roomPass=roomPass&&customCommand.Revision===2&&customCommand.Action==='CustomCreate'&&customCommand.Value===5&&customCommand.Password==='';
}
sendFixture({type:'room-state',revision:3,available:true,canCreateCustom:false,canStartCustom:true});
roomPass=roomPass&&createCustom.disabled&&!startCustom.disabled&&listedRow.hidden&&
 getComputedStyle(listedRow).display==='none'&&listedRoom.options.length===0;
startCustom.click();
roomPass=roomPass&&window.__sceneCommands[window.__sceneCommands.length-1]==='room:apply:3:CustomStart:0'&&startCustom.disabled;
sendFixture({type:'room-state',revision:4,available:true,recentInvitees:[{id:'3000000002',label:'Recent player'}]});
var recentInvitee=document.querySelector('#roomRecentInvitee'),recentInvite=document.querySelector('[data-room-action="InviteRecent"]');
roomPass=roomPass&&!recentInvitee.disabled&&recentInvite.disabled;
recentInvitee.value='3000000002';recentInvitee.dispatchEvent(new Event('change'));recentInvite.click();
roomPass=roomPass&&window.__sceneCommands.at(-1)==='room:apply:4:InviteRecent:3000000002'&&recentInvite.disabled;
sendFixture({type:'room-state',revision:4,available:false});
roomPass=roomPass&&createCustom.disabled&&startCustom.disabled;
sendFixture({type:'room-state',revision:4,available:true,canSwitchRed:true,canSwitchBlue:false});
var switchRed=document.querySelector('[data-room-action="SwitchCustomTeam"][data-team="200"]');
var switchBlue=document.querySelector('[data-room-action="SwitchCustomTeam"][data-team="100"]');
roomPass=roomPass&&!switchRed.disabled&&switchBlue.disabled;
switchRed.click();
roomPass=roomPass&&window.__sceneCommands.at(-1)==='room:apply:4:SwitchCustomTeam:200'&&switchRed.disabled;
sendFixture({type:'room-state',revision:5,available:true,canCreateCustomQueue:true,customQueues:[{id:1235,label:'ARAM',maxSize:3}]});
var modernCustom=document.querySelector('[data-room-action="CustomQueue"]'),customSize=document.querySelector('#roomCustomSize'),customPolicy=document.querySelector('#roomCustomPolicy');
roomPass=roomPass&&modernCustom.disabled&&createCustom.disabled;
customSize.value='3';customSize.dispatchEvent(new Event('change'));customPolicy.value='3';customPolicy.dispatchEvent(new Event('change'));
var customName=document.querySelector('#roomCustomName'),customPassword=document.querySelector('#roomCustomPassword');
customName.value=' ';customName.dispatchEvent(new Event('input'));roomPass=roomPass&&modernCustom.disabled;
customName.value='Named room';customName.dispatchEvent(new Event('input'));customPassword.value='test:123';customPassword.dispatchEvent(new Event('input'));
roomPass=roomPass&&!modernCustom.disabled;modernCustom.click();
customMessage=window.__sceneCommands[window.__sceneCommands.length-1];
roomPass=roomPass&&customMessage.startsWith('room:custom:')&&modernCustom.disabled&&customPassword.value==='';
if(customMessage.startsWith('room:custom:')){
 var customCommand=JSON.parse(customMessage.substring('room:custom:'.length));
 roomPass=roomPass&&customCommand.Revision===5&&customCommand.Action==='CustomQueue'&&customCommand.Value===123533&&customCommand.Name==='Named room'&&customCommand.Password==='test:123';
}
sendFixture({type:'room-state',revision:6,available:false});roomPass=roomPass&&modernCustom.disabled;
document.querySelector('[data-chat-action="read"]').click();
var chatPass=window.__sceneCommands.includes('room:chat:read');
sendFixture({type:'conversation-state',revision:3,available:true,active:'Fixture',selected:1,detailIndex:1,historyKnown:true,historyLimited:false,
 rows:[{index:1,label:'Friend',canActivate:true,canDeactivate:true,canSend:true},{index:2,label:'Room',canActivate:true,canDeactivate:false,canSend:true}],
 members:['Friend'],history:[{sender:'Friend',time:'12:00',body:'<img src=x> hello'}],presets:['Preset']});
var chatTarget=document.querySelector('#conversationTarget'),chatText=document.querySelector('#conversationText'),chatHistory=document.querySelector('#conversationHistory');
var chatSend=document.querySelector('[data-chat-action="Send"]'),historyNode=chatHistory.firstChild;
chatPass=chatPass&&!document.querySelector('#conversationPanel').hidden&&chatHistory.textContent.includes('<img src=x>')&&
 !chatHistory.querySelector('img')&&chatSend.disabled;
chatText.value='draft';chatText.dispatchEvent(new Event('input'));
chatPass=chatPass&&!chatSend.disabled&&chatHistory.firstChild===historyNode;
chatTarget.value='2';chatTarget.dispatchEvent(new Event('change'));
chatPass=chatPass&&chatText.value===''&&!chatHistory.textContent&&chatSend.disabled;
var commandCount=window.__sceneCommands.length;
document.querySelector('[data-chat-action="preset"]').click();
chatPass=chatPass&&chatText.value==='Preset'&&window.__sceneCommands.length===commandCount&&!chatSend.disabled;
chatSend.click();
var chatCommand=window.__sceneCommands[window.__sceneCommands.length-1];
chatPass=chatPass&&chatCommand.startsWith('room:chat:apply:')&&chatSend.disabled;
if(chatCommand.startsWith('room:chat:apply:')){
 var parsedChat=JSON.parse(chatCommand.substring('room:chat:apply:'.length));
 chatPass=chatPass&&parsedChat.Revision===3&&parsedChat.Index===2&&parsedChat.Action==='Send'&&parsedChat.Message==='Preset';
}
sendFixture({type:'conversation-state',revision:4,result:'observed',available:true,selected:2,detailIndex:2,historyKnown:true,rows:[{index:2,label:'Room',canSend:true}],history:[],presets:[]});
chatPass=chatPass&&chatText.value===''&&chatSend.disabled;
sendFixture({type:'conversation-state',revision:5,available:true,archiveAvailable:true,selected:1,detailIndex:1,historyKnown:true,
 rows:[{index:1,label:'Friend'}],history:[{sender:'Friend',body:'message'}],presets:[]});
var archiveSave=document.querySelector('[data-chat-action="ArchiveSave"]');
chatPass=chatPass&&!archiveSave.disabled;
archiveSave.click();
chatPass=chatPass&&window.__sceneCommands.at(-1)==='room:chat:archive:{"Revision":5,"Index":1,"Action":"Save","Query":"","Confirm":false}';
sendFixture({type:'conversation-state',revision:6,available:true,archiveAvailable:true,rows:[],presets:[],
 archive:{query:'',matched:3,count:4,summaryTemplate:'共 {0} 条 · 匹配 {1} 条 · 已显示 {2} 条',
 moreMatchesTemplate:'还有 {0} 条匹配未载入，缩小搜索范围可查看。',rows:[{conversation:'Friend',sender:'Ally',body:'<img src=x>',note:'再次保存时发现内容变化'}]}});
var archiveQuery=document.querySelector('#conversationArchiveQuery'),archiveResults=document.querySelector('#conversationArchiveResults');
var archiveSummary=document.querySelector('#conversationArchiveSummary');
var archiveExport=document.querySelector('[data-chat-action="ArchiveExport"]'),archiveClear=document.querySelector('[data-chat-action="ArchiveClear"]');
chatPass=chatPass&&archiveResults.textContent.includes('<img src=x>')&&!archiveResults.querySelector('img')&&!archiveExport.disabled&&archiveClear.disabled;
chatPass=chatPass&&archiveResults.textContent.includes('再次保存时发现内容变化')&&archiveResults.textContent.includes('还有 2 条匹配未载入');
var archiveKeywords=document.querySelector('#conversationDisplayKeywords');
var beforeKeyword=window.__sceneCommands.length;
archiveKeywords.value='img';archiveKeywords.dispatchEvent(new Event('input'));
chatPass=chatPass&&!archiveKeywords.disabled&&!archiveExport.disabled&&archiveResults.textContent.includes('已隐藏 1 条消息')&&
 !archiveResults.textContent.includes('img src=x')&&archiveResults.textContent.includes('还有 2 条匹配未载入')&&
 archiveSummary.textContent==='共 4 条 · 匹配 3 条 · 已显示 0 条'&&
 window.__sceneCommands.length===beforeKeyword;
archiveKeywords.value='';archiveKeywords.dispatchEvent(new Event('input'));
chatPass=chatPass&&archiveResults.textContent.includes('<img src=x>')&&!archiveResults.querySelector('img')&&
 archiveSummary.textContent==='共 4 条 · 匹配 3 条 · 已显示 1 条';
archiveQuery.value='Ally';archiveQuery.dispatchEvent(new Event('input'));
chatPass=chatPass&&archiveExport.disabled;
document.querySelector('[data-chat-action="ArchiveSearch"]').click();
chatPass=chatPass&&window.__sceneCommands.at(-1)==='room:chat:archive:{"Revision":6,"Index":0,"Action":"Search","Query":"Ally","Confirm":false}';
sendFixture({type:'conversation-state',revision:8,available:true,archiveAvailable:true,rows:[],history:[],archive:{
 query:'Ally',matched:1,count:4,canClearMatches:true,rows:[{sender:'Ally',body:'match'}]}});
var clearMatches=document.querySelector('[data-chat-action="ArchiveClearMatches"]');
chatPass=chatPass&&!clearMatches.disabled&&archiveClear.disabled;
clearMatches.click();
chatPass=chatPass&&window.__sceneCommands.at(-1)==='room:chat:archive:{"Revision":8,"Index":0,"Action":"ClearMatches","Query":"Ally","Confirm":false}';
sendFixture({type:'conversation-reset'});
chatPass=chatPass&&document.querySelector('#conversationPanel').hidden&&chatTarget.options.length===0&&!chatHistory.textContent&&
 !archiveResults.textContent&&archiveQuery.value==='';
document.querySelector('[data-social-action="read"]').click();
sendFixture({type:'social-state',revision:5,available:true,canRequest:true,canCreate:true,
 rows:[{index:1,label:'Friend',kind:'friend',group:0,note:'old',canMove:true,canNote:true,presenceReminder:false},
 {index:2,label:'Group',kind:'group',canToggle:true,canGroupEdit:true,canGroupRemove:true},
 {index:3,label:'Missing group',kind:'friend',group:42,note:' preserved ',canMove:true,canNote:false}],
 groups:[{id:0,label:'Default'},{id:2,label:'Group'}]});
var socialTarget=document.querySelector('#socialTarget'),socialText=document.querySelector('#socialText');
var socialPass=socialText.value==='old'&&document.querySelector('[data-social-action="SetNote"]').disabled;
socialTarget.value='3';socialTarget.dispatchEvent(new Event('change'));
var socialGroup=document.querySelector('#socialGroup'),moveFriend=document.querySelector('[data-social-action="MoveFriend"]');
socialPass=socialPass&&socialGroup.value===''&&moveFriend.disabled&&document.querySelector('[data-social-action="SetNote"]').disabled;
socialGroup.value='2';socialGroup.dispatchEvent(new Event('change'));socialPass=socialPass&&!moveFriend.disabled;
socialTarget.value='1';socialTarget.dispatchEvent(new Event('change'));socialPass=socialPass&&socialGroup.value==='0'&&moveFriend.disabled;
socialTarget.value='2';socialTarget.dispatchEvent(new Event('change'));
var toggleGroup=document.querySelector('[data-social-action="ToggleGroup"]');
socialPass=socialPass&&!toggleGroup.disabled&&socialText.value==='';
toggleGroup.click();
var socialCommand=window.__sceneCommands[window.__sceneCommands.length-1];
socialPass=socialPass&&socialCommand.startsWith('room:social:apply:');
if(socialCommand.startsWith('room:social:apply:')){
 var parsedSocial=JSON.parse(socialCommand.substring('room:social:apply:'.length));
 socialPass=socialPass&&parsedSocial.Revision===5&&parsedSocial.Index===2&&parsedSocial.Action==='ToggleGroup';
}
sendFixture({type:'social-state',revision:5,available:true,selected:2,rows:[
 {index:1,label:'Default',kind:'group'}, {index:2,label:'Group',kind:'group',canPrioritizeGroup:true}]});
var prioritizeGroup=document.querySelector('[data-social-action="PrioritizeGroup"]');
socialPass=socialPass&&!prioritizeGroup.disabled;
prioritizeGroup.click();
var prioritizeCommand=window.__sceneCommands.at(-1);
socialPass=socialPass&&prioritizeCommand.startsWith('room:social:apply:');
if(prioritizeCommand.startsWith('room:social:apply:')){
 var parsedPriority=JSON.parse(prioritizeCommand.substring('room:social:apply:'.length));
 socialPass=socialPass&&parsedPriority.Revision===5&&parsedPriority.Index===2&&parsedPriority.Action==='PrioritizeGroup';
}
sendFixture({type:'social-state',revision:6,available:true,selected:2,rows:[
 {index:1,label:'Group',kind:'group'}, {index:2,label:'Watched',kind:'friend',note:'private note',presenceReminder:false}]});
var presenceOn=document.querySelector('[data-social-action="FriendPresenceOn"]');
var presenceOff=document.querySelector('[data-social-action="FriendPresenceOff"]');
socialPass=socialPass&&socialTarget.value==='2'&&!presenceOn.disabled&&presenceOff.disabled;
presenceOn.click();
socialPass=socialPass&&window.__sceneCommands.at(-1)==='room:social:apply:{"Revision":6,"Action":"FriendPresenceOn","Index":2,"Group":-1,"Text":""}';
sendFixture({type:'social-state',revision:7,available:true,selected:2,rows:[
 {index:1,label:'Group',kind:'group'}, {index:2,label:'Watched',kind:'friend',presenceReminder:true}]});
socialPass=socialPass&&socialTarget.value==='2'&&presenceOn.disabled&&!presenceOff.disabled;
sendFixture({type:'conversation-state',revision:8,available:true,selected:1,detailIndex:1,historyKnown:true,
 rows:[{index:1,label:'Old friend',canSend:true}],history:[],presets:[]});
chatText.value='old draft';chatText.dispatchEvent(new Event('input'));
sendFixture({type:'social-state',revision:8,available:true,groups:[{id:7,label:'Party'},{id:8,label:'Other'}],rows:[
 {index:1,label:'Other friend',kind:'friend',group:8,canOpenChat:true},
 {index:2,label:'Chosen friend',kind:'friend',group:7,canOpenChat:true,note:'private note'}]});
var socialFilter=document.querySelector('#socialFilter'),openFriend=document.querySelector('[data-social-action="OpenFriendChat"]');
socialFilter.value='7';socialFilter.dispatchEvent(new Event('change'));
socialPass=socialPass&&socialTarget.options.length===1&&socialTarget.value==='2'&&!openFriend.disabled;
openFriend.click();
socialPass= socialPass&&window.__sceneCommands.at(-1)==='room:social:apply:{"Revision":8,"Action":"OpenFriendChat","Index":2,"Group":7,"Text":""}';
sendFixture({type:'conversation-state',revision:9,result:'friend-chat-open',friendTarget:true,available:true,selected:1,detailIndex:1,
 historyKnown:true,rows:[{index:1,label:'Chosen friend',canSend:true}],history:[],presets:[]});
socialPass=socialPass&&chatText.value===''&&chatSend.disabled&&chatTarget.options.length===1&&chatTarget.options[0].textContent==='Chosen friend';
var socialSearch=document.querySelector('#socialSearch'),socialSort=document.querySelector('#socialSort');
var socialActivity=document.querySelector('#socialActivity'),socialOnline=document.querySelector('#socialOnlineOnly');
var rosterFixture={type:'social-state',revision:9,available:true,hasFriends:true,maxRemoval:8,selected:1,
 friendOrders:[[2,1],[1,2],[2,1]],rows:[
 {index:1,label:'好友 · Zulu#CN1 · Weekly duo',kind:'friend',friendIdentity:'Zulu#CN1',note:'Weekly duo',rosterLabel:'好友 · Zulu#CN1 · 游戏中 · Weekly duo',online:true,activity:'在线 · 游戏中 · 英雄 #22',canQueueRemoval:true},
 {index:2,label:'好友 · Alpha#CN1',kind:'friend',friendIdentity:'Alpha#CN1',rosterLabel:'好友 · Alpha#CN1 · 离线',activity:'离线',canQueueRemoval:true},
 {index:3,label:'分组 · Team',kind:'group'}]};
sendFixture(rosterFixture);
socialText.value='draft note';
socialSort.value='3';socialSort.dispatchEvent(new Event('change'));
socialPass=socialPass&&socialTarget.options[0].value==='2'&&socialTarget.options[0].textContent.includes('离线')&&
 socialTarget.options[1].textContent.includes('游戏中')&&socialTarget.options[2].textContent==='分组 · Team'&&
 socialTarget.value==='1'&&socialText.value==='draft note'&&socialActivity.textContent.includes('英雄 #22');
var onlineCommands=window.__sceneCommands.length;
socialOnline.checked=true;socialOnline.dispatchEvent(new Event('change'));
socialPass=socialPass&&socialTarget.options.length===1&&socialTarget.value==='1'&&socialText.value==='draft note'&&window.__sceneCommands.length===onlineCommands;
socialOnline.checked=false;socialOnline.dispatchEvent(new Event('change'));
socialPass=socialPass&&socialTarget.options.length===3;
socialSearch.value='好友';socialSearch.dispatchEvent(new Event('input'));
socialPass=socialPass&&socialTarget.disabled&&socialActivity.textContent.includes('没有符合条件');
socialSearch.value=' weekly DUO ';socialSearch.dispatchEvent(new Event('input'));
socialPass=socialPass&&socialTarget.options.length===1&&socialTarget.options[0].value==='1';
socialSearch.value='Ｗｅｅｋｌｙ　ＤＵＯ';socialSearch.dispatchEvent(new Event('input'));
socialPass=socialPass&&socialTarget.options.length===1&&socialTarget.options[0].value==='1'&&
 window.__sceneCommands.length===onlineCommands;
socialSearch.value='　ＡＬＰＨＡ＃ｃｎ１　';socialSearch.dispatchEvent(new Event('input'));
var removeFriend=document.querySelector('[data-social-action="RemoveFriend"]');
socialPass=socialPass&&socialTarget.options.length===1&&socialTarget.options[0].value==='2'&&
 socialTarget.value===''&&removeFriend.disabled&&socialActivity.hidden;
socialTarget.value='2';socialTarget.dispatchEvent(new Event('change'));
socialPass=socialPass&&socialActivity.textContent==='离线';
var batchAdd=document.querySelector('#socialBatchAdd'),batchList=document.querySelector('#socialBatchList');
var batchUnmark=document.querySelector('#socialBatchUnmark'),batchDelete=document.querySelector('#socialBatchDelete');
batchAdd.click();
socialPass=socialPass&&batchAdd.disabled&&batchList.options.length===1&&batchList.options[0].value==='2';
socialSearch.value='';socialSearch.dispatchEvent(new Event('input'));
socialTarget.value='1';socialTarget.dispatchEvent(new Event('change'));batchAdd.click();
socialPass=socialPass&&batchList.options.length===2&&batchList.options[1].value==='1';
batchUnmark.click();
socialPass=socialPass&&batchList.options.length===1&&batchList.options[0].value==='2';
batchAdd.click();batchDelete.click();
socialPass=socialPass&&batchDelete.disabled&&window.__sceneCommands.at(-1)==='room:social:remove:{"Revision":9,"Indices":[2,1]}';
sendFixture(Object.assign({},rosterFixture,{revision:10,sameOwner:true}));
socialPass=socialPass&&batchList.options.length===0;
socialTarget.value='2';socialTarget.dispatchEvent(new Event('change'));
document.querySelector('#socialPanel [data-social-action="read"]').click();
socialPass=socialPass&&window.__sceneCommands.at(-1)==='room:social:read:10:2';
sendFixture(Object.assign({},rosterFixture,{revision:13,sameOwner:true,selected:0}));
socialPass=socialPass&&socialTarget.selectedIndex===-1&&removeFriend.disabled;
socialSearch.value='absent';socialSearch.dispatchEvent(new Event('input'));
socialPass=socialPass&&socialTarget.disabled&&socialActivity.textContent.includes('没有符合条件');
socialOnline.checked=true;socialOnline.dispatchEvent(new Event('change'));
sendFixture({type:'social-state',revision:11,available:true,hasFriends:false,sameOwner:false,filter:-1,
 rows:[{index:1,label:'Incoming',kind:'request',direction:'in',canRequestAction:true}]});
socialPass=socialPass&&socialSearch.value===''&&socialSearch.disabled&&!socialOnline.checked&&socialOnline.disabled&&socialTarget.options.length===1&&socialActivity.hidden;
sendFixture(Object.assign({},rosterFixture,{revision:12,sameOwner:false,selected:0}));
socialPass=socialPass&&socialSort.value==='0'&&socialSearch.value===''&&socialTarget.options.length===3&&socialTarget.selectedIndex===-1;
sendFixture({type:'social-reset'});
socialPass=socialPass&&document.querySelector('#socialPanel').hidden&&socialTarget.options.length===0&&socialFilter.options.length===0;
sendFixture('detail:player');
var analysisFixture=function(groups){
 sendFixture({type:'history-details',name:'Fixture',level:30,analysis:groups,rows:[]});
};
analysisFixture([{queue:420,mode:'CLASSIC',wins:1,losses:4},{queue:450,mode:'ARAM',wins:3,losses:0}]);
var analysisQueue=document.querySelector('#historyAnalysisQueue');
analysisQueue.value='1';analysisQueue.dispatchEvent(new Event('change'));
analysisFixture([{queue:450,mode:'ARAM',wins:9,losses:0},{queue:420,mode:'CLASSIC',wins:1,losses:4}]);
scenePass=scenePass&&analysisQueue.selectedIndex===0&&document.querySelector('#historyAnalysisRate').textContent==='100%';
sendFixture({type:'history-details',name:'MockPrevious',level:20,hasMore:true,rows:[{gameId:'12',champion:'MockPreviousHero',outcome:'win'}]});
var reentrySearch=document.getElementById('historySearch');
reentrySearch.value='absent';reentrySearch.dispatchEvent(new Event('input'));
sendFixture('home');sendFixture('detail:player');sendFixture({type:'history-loading',status:'loading'});
reentrySearch.dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',bubbles:true,cancelable:true}));
scenePass=scenePass&&!reentrySearch.value&&!document.querySelector('#historyList button')&&document.getElementById('historyMore').hidden&&
 !document.getElementById('historyRefresh').disabled&&document.getElementById('historyAccount').textContent!=='MockPrevious';
sendFixture({type:'history-failed'});
var offlineMessage=document.querySelector('#historyResult').textContent;
var historySearchFixture=document.querySelector('#historySearch'),historySortFixture=document.querySelector('#historySort');
var searchLayout=historySearchFixture.getBoundingClientRect(),sortLayout=historySortFixture.getBoundingClientRect();
scenePass=scenePass&&searchLayout.height>=36&&sortLayout.height>=36&&sortLayout.top>searchLayout.top&&
 Math.abs(searchLayout.left-sortLayout.left)<1&&Math.abs(searchLayout.right-sortLayout.right)<1;
historySearchFixture.value='absent';historySearchFixture.dispatchEvent(new Event('input'));
scenePass=scenePass&&offlineMessage===document.querySelector('#historyResult').textContent;
historySearchFixture.value='';
var gameId='9007199254740993';
sendFixture({type:'history-details',name:'Fixture',level:30,analysis:[{queue:420,mode:'CLASSIC',wins:6,losses:4,recentFive:80,previousFive:40,champions:[{id:22,name:'Ashe',games:6,wins:4,kda:3.2}]},{queue:450,mode:'ARAM',wins:1,losses:0,champions:[]}],rows:[
 {gameId:gameId,champion:'Ashe',outcome:'win',played:'2026-12-12 19:45',kills:3,deaths:2,assists:8},
 {gameId:'9007199254740992',champion:'Ashe',outcome:'win',played:'2026-12-12 18:45',kills:3,deaths:2,assists:8}]});
var recentCards=document.querySelectorAll('#historyList [data-recent-game-id]');
scenePass=scenePass&&recentCards.length===2&&['19:45','18:45'].every(function(time,i){
 var label=recentCards[i].getAttribute('aria-label')||'';
 return label.includes(time)&&label.includes('3 / 2 / 8')&&!label.includes(recentCards[i].dataset.recentGameId);
});
var analysisPass=!document.querySelector('#historyAnalysis').hidden&&document.querySelector('#historyAnalysisRate').textContent==='60%'&&document.querySelector('#historyAnalysisTrend').textContent.includes('80%')&&document.querySelector('#historyAnalysisHeroes').textContent.includes('Ashe');
var queue=document.querySelector('#historyAnalysisQueue');queue.value='1';queue.dispatchEvent(new Event('change'));analysisPass=analysisPass&&document.querySelector('#historyAnalysisRate').textContent==='100%'&&document.querySelector('#historyAnalysisTrend').textContent.includes('不足10场');
document.querySelector('[data-recent-game-id]').click();
var historyPass=analysisPass&&window.__sceneCommands.includes('history-open-detail:'+gameId);
sendFixture('detail:player-advanced');
sendFixture({type:'history-advanced-list',name:'Fixture',rows:[{id:gameId,champion:'Ashe',outcome:'win',queue:450}]});
document.querySelector('#advancedHistoryRefresh').click();
var pendingList=document.querySelector('#advancedHistoryRows'),pendingStatus=document.querySelector('#advancedHistoryStatus');
var advancedSearchFixture=document.querySelector('#advancedHistorySearch');
advancedSearchFixture.value='Ashe';advancedSearchFixture.dispatchEvent(new Event('input'));
scenePass=scenePass&&pendingList.children.length===0&&pendingStatus.textContent.includes('正在读取')&&document.querySelector('#historyChampionStats').hidden;
advancedSearchFixture.value='';
sendFixture({type:'history-advanced-list',name:'Fixture',rows:[{id:gameId,champion:'Ashe',outcome:'win',queue:450}]});
sendFixture({type:'history-select-local',id:gameId});
historyPass=historyPass&&!document.querySelector('#advancedHistoryDetail').hidden&&
 document.querySelector('#advancedHistoryDetailTitle').textContent.includes(gameId)&&
 !document.querySelector('#advancedHistoryPage details.history-extra').open;
var saveRevision='1234567890abcdef1234567890abcdef';
var radarChoice=document.querySelector('#advancedHistoryRadarPlayer'),radarNotice=document.querySelector('#advancedRadarStatus');
var radarRequests=function(){return window.__sceneCommands.filter(function(c){return String(c).startsWith('history-advanced-radar:');}).length;};
var radarStart=radarRequests();
historyPass=historyPass&&document.querySelector('#advancedHistoryExtras').hidden&&
 document.querySelector('#advancedHistoryDetailStatus').textContent.includes('正在读取');
sendFixture({type:'history-advanced-detail',id:gameId,status:'Ready',players:[],teams:[]});
historyPass=historyPass&&radarChoice.disabled&&!radarChoice.options.length&&radarRequests()===radarStart&&
 radarNotice.textContent.includes('没有可核实')&&document.querySelector('#advancedHistoryRadar').getBoundingClientRect().height===0&&
 document.querySelector('#historyMatchSave').hidden;
sendFixture({type:'history-advanced-detail',id:gameId,status:'Ready',mode:'CLASSIC',queue:420,duration:1200,canExport:true,canShare:true,saveRevision:saveRevision,review:{champion:'Ashe',outcome:'win',kills:4,deaths:2,assists:8,kda:6,damage:15000,damageShare:0.3,participation:0.6,csPerMinute:7,vision:null,dragons:2},players:[{participantId:1,local:true,champion:'Ashe',team:100,kills:4,deaths:2,assists:8}],teams:[]});
historyPass=historyPass&&!radarChoice.disabled&&radarChoice.value==='1'&&radarRequests()===radarStart+1&&
 radarNotice.textContent.includes('正在读取');
sendFixture({type:'history-advanced-radar',id:gameId,status:'ready',player:[1,1,1,1,1,1,1]});
historyPass=historyPass&&document.querySelector('#advancedHistoryRadar').getBoundingClientRect().height>0;
var historyExport=document.querySelector('#historyMatchExport'),historyShare=document.querySelector('#historyMatchShare');
historyExport.click();historyShare.click();
sendFixture({type:'history-match-save',id:gameId,revision:saveRevision,status:'saving'});
sendFixture({type:'history-match-save',id:'123',revision:saveRevision,status:'saved'});
sendFixture({type:'history-match-save',id:gameId,revision:'stale',status:'saved'});
historyPass=historyPass&&historyExport.disabled&&historyShare.disabled&&
 window.__sceneCommands.includes('history-match-export:'+gameId+':'+saveRevision)&&
 window.__sceneCommands.includes('history-match-share:'+gameId+':'+saveRevision);
var saveNotice=document.querySelector('#historyMatchSaveStatus');
sendFixture({type:'history-match-save',id:gameId,revision:'stale',status:'canceled'});
historyPass=historyPass&&historyExport.disabled&&historyShare.disabled&&saveNotice.textContent==='正在保存';
sendFixture({type:'history-match-save',id:gameId,revision:saveRevision,status:'canceled'});
historyPass=historyPass&&!historyExport.disabled&&!historyShare.disabled&&!saveNotice.hidden&&saveNotice.textContent==='已取消保存';
historyShare.click();
sendFixture({type:'history-match-save',id:gameId,revision:saveRevision,status:'saving'});
sendFixture({type:'history-match-save',id:gameId,revision:saveRevision,status:'saved'});
historyPass=historyPass&&!historyExport.disabled&&!historyShare.disabled&&
 document.querySelector('#historyMatchSaveStatus').textContent.includes('已保存');
historyPass=historyPass&&!document.querySelector('#advancedHistoryReview').hidden&&
 document.querySelector('#advancedReviewMetrics').textContent.includes('30.0%')&&
 document.querySelector('#advancedReviewMetrics').textContent.includes('每分钟补刀')&&
 !document.querySelector('#advancedReviewMetrics').textContent.includes('视野得分')&&
 document.querySelector('#advancedReviewObjectives').textContent.includes('小龙 2');
sendFixture({type:'history-advanced-timeline',id:gameId,status:'ready',review:{deaths:1,takedowns:2,objectives:1,clusters:1,nodeCount:3,checkpoints:[{time:600000,gold:4000,cs:80}],nodes:[{time:600000,kind:'death',value:''},{time:610000,kind:'DRAGON',value:'enemy'},{time:620000,kind:'cluster',value:'3'}]},frames:[],events:[]});
historyPass=historyPass&&!document.querySelector('#advancedTimelineReview').hidden&&
 document.querySelector('#advancedTimelineCheckpoints').textContent.includes('10:00 · 经济 4000')&&
 document.querySelector('#advancedTimelineKeyEvents').textContent.includes('敌方取得')&&
 document.querySelector('#advancedTimelineKeyEvents').textContent.includes('30秒内 3 次击杀');
sendFixture({type:'history-advanced-timeline',id:'123',status:'unavailable'});
historyPass=historyPass&&!document.querySelector('#advancedTimelineReview').hidden;
sendFixture({type:'history-advanced-timeline',id:gameId,status:'maintenance'});
historyPass=historyPass&&document.querySelector('#advancedTimelineStatus').textContent.includes('维护');
sendFixture({type:'history-advanced-radar',id:gameId,status:'maintenance'});
historyPass=historyPass&&document.querySelector('#advancedRadarStatus').textContent.includes('维护');
sendFixture({type:'history-advanced-timeline',id:gameId,status:'unavailable'});
historyPass=historyPass&&document.querySelector('#advancedTimelineReview').hidden;
sendFixture({type:'history-advanced-detail',id:'123',status:'Unavailable'});
historyPass=historyPass&&!document.querySelector('#advancedHistoryReview').hidden;
sendFixture({type:'history-advanced-detail',id:gameId,status:'Unavailable'});
historyPass=historyPass&&document.querySelector('#advancedHistoryReview').hidden&&
 !document.querySelector('#advancedReviewMetrics').textContent&&document.querySelector('#historyMatchSave').hidden;
var extended=Array.from({length:30},(_,i)=>({id:String(100+i),champion:'Ashe',championId:22,outcome:i===29?'unknown':i%2?'win':'loss',queue:450,kills:4,deaths:2,assists:6}));
sendFixture({type:'history-advanced-list',name:'Fixture',rows:extended,hasMore:true});
historyPass=historyPass&&document.querySelectorAll('#advancedHistoryRows [data-advanced-game-id]').length===30&&
 document.querySelector('#historyChampionStatsRows').textContent.includes('29 场')&&
 !document.querySelector('#advancedHistoryMore').hidden;
document.querySelector('#advancedHistoryMore').click();
historyPass=historyPass&&window.__sceneCommands.includes('history-advanced-more');
var localModePass=[false,true].every(function(advanced){
 sendFixture(advanced?'detail:player-advanced':'detail:player');
 sendFixture({type:advanced?'history-advanced-list':'history-details',rows:[
  {id:'101',gameId:'101',champion:'Ashe',mode:'ARAM',outcome:'win',queue:450,queueId:450},
  {id:'102',gameId:'102',champion:'Lux',mode:'CLASSIC',outcome:'loss',queue:420,queueId:420}]});
 var input=advanced?advancedSearchFixture:historySearchFixture;
 var results=advanced?'#advancedHistoryRows [data-advanced-game-id]':'#historyList [data-recent-game-id]';
 var localFilter=function(query){
  input.value=query;input.dispatchEvent(new Event('input'));
  return Array.from(document.querySelectorAll(results),b=>b.dataset.advancedGameId||b.dataset.recentGameId).join(',');
 };
 var matched=localFilter('absent')===''&&localFilter('大乱斗')==='101'&&localFilter('aRaM')==='101'&&localFilter('召唤师峡谷')==='102';
 localFilter('');return matched;
});
historyPass=historyPass&&localModePass;
sendFixture({type:'history-advanced-list',rows:['remake','abort','unknown','win','loss'].map(function(outcome,i){
 return {id:String(301+i),champion:'Ashe',championId:22,mode:'ARAM',outcome:outcome,queue:450,kills:4-i,deaths:1,assists:0};
})});
var setOutcomeControl=function(id,value){
 var control=document.getElementById(id);control.value=value;control.dispatchEvent(new Event('change'));
 return Array.from(document.querySelectorAll('#advancedHistoryRows [data-advanced-game-id]'),b=>b.dataset.advancedGameId).join(',');
};
var outcomeRows=document.getElementById('advancedHistoryRows');
var visibleResults=setOutcomeControl('advancedHistorySort','kda')==='304,305,301,302,303'&&
 setOutcomeControl('advancedHistoryOutcome','remake')==='301'&&outcomeRows.textContent.includes('\u91cd\u5f00')&&!outcomeRows.textContent.includes('K/D/A')&&
 setOutcomeControl('advancedHistoryOutcome','abort')==='302'&&outcomeRows.textContent.includes('\u4e2d\u6b62')&&!outcomeRows.textContent.includes('K/D/A')&&
 setOutcomeControl('advancedHistoryOutcome','unknown')==='303'&&document.getElementById('historyChampionStats').hidden;
setOutcomeControl('advancedHistoryOutcome','all');setOutcomeControl('advancedHistorySort','recent');
historyPass=historyPass&&visibleResults;
var sampleTitle=document.querySelector('#historyChampionStats>summary');
var unfilteredSample=sampleTitle.textContent;
var sampleScope=unfilteredSample.includes('2 \u573a')&&!unfilteredSample.includes('\u7b5b\u9009')&&
 setOutcomeControl('advancedHistoryOutcome','win')==='304'&&sampleTitle.textContent.includes('\u4ec5\u80dc\u5229')&&
 sampleTitle.textContent.includes('1 \u573a')&&sampleTitle.textContent.includes('\u7b5b\u9009')&&
 setOutcomeControl('advancedHistoryOutcome','loss')==='305'&&sampleTitle.textContent.includes('\u4ec5\u5931\u8d25');
setOutcomeControl('advancedHistoryOutcome','all');
historyPass=historyPass&&sampleScope&&sampleTitle.textContent===unfilteredSample;
var keyboardMatch=document.querySelector('#advancedHistoryRows [data-advanced-game-id="304"]');
keyboardMatch.focus();keyboardMatch.click();
var heldMatch=new KeyboardEvent('keydown',{key:'Enter',bubbles:true,repeat:true,cancelable:true});
var freshMatch=new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true});
keyboardMatch.dispatchEvent(heldMatch);keyboardMatch.dispatchEvent(freshMatch);
historyPass=historyPass&&heldMatch.defaultPrevented&&!freshMatch.defaultPrevented&&window.__sceneCommands.includes('history-advanced-detail:304');
sendFixture({type:'history-advanced-detail',id:'304',status:'Unavailable'});
historyPass=historyPass&&document.activeElement===keyboardMatch;
keyboardMatch.click();sendFixture({type:'history-advanced-detail',id:'304',status:'Ready',players:[],teams:[]});
historyPass=historyPass&&document.activeElement===document.getElementById('advancedHistoryDetailTitle');
sendFixture('detail:mayhem');
sendFixture({type:'status',connected:true,phase:'InProgress'});
var currentGuide=document.querySelector('#mayhemCurrent');
var guidePass=!currentGuide.disabled;
currentGuide.click();guidePass=guidePass&&currentGuide.disabled&&window.__sceneCommands.includes('mayhem-current');
sendFixture({type:'mayhem-failed',status:'current-unavailable'});
guidePass=guidePass&&!currentGuide.disabled;
var visualFixture='data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAusB9WW3h8kAAAAASUVORK5CYII=';
sendFixture({type:'mayhem-details',generation:70,champion:'Fixture',items:['Item'],augments:['Augment']});
sendFixture({type:'mayhem-icon',generation:69,kind:'champion',index:0,image:visualFixture});
guidePass=guidePass&&!document.querySelector('#mayhemChampionIcon img');
sendFixture({type:'mayhem-icon',generation:70,kind:'champion',index:0,image:visualFixture});
guidePass=guidePass&&!!document.querySelector('#mayhemChampionIcon img');
sendFixture({type:'mayhem-details',generation:71,champion:'Next',items:['Item'],augments:['Augment']});
sendFixture({type:'mayhem-icon',generation:70,kind:'item',index:0,image:visualFixture});
guidePass=guidePass&&!document.querySelector('#mayhemItems img');
sendFixture({type:'mayhem-icon',generation:71,kind:'item',index:0,image:visualFixture});
guidePass=guidePass&&!!document.querySelector('#mayhemItems img');
var augmentSearch=document.querySelector('#mayhemAugmentSearch'),augmentReset=document.querySelector('#mayhemAugmentReset');
var guideQuery=document.querySelector('#mayhemChampion');
guidePass=guidePass&&document.querySelector('#mayhemAugmentRarity').hidden;
augmentSearch.value='no matching fixture';
augmentSearch.dispatchEvent(new Event('input'));
guidePass=guidePass&&document.querySelector('#mayhemAugments').textContent.includes('无匹配')&&!augmentReset.hidden;
augmentReset.click();
guidePass=guidePass&&document.activeElement===augmentSearch&&augmentReset.hidden&&
 document.querySelector('#mayhemAugments').textContent.includes('Augment');
var blankGuideCommands=window.__sceneCommands.length;
guideQuery.value='   ';
document.querySelector('#mayhemQuery').click();
guidePass=guidePass&&document.querySelector('#mayhemOutput').hidden&&document.activeElement===guideQuery&&
 window.__sceneCommands.length===blankGuideCommands;
sendFixture({type:'mayhem-failed',status:'canceled'});
sendFixture({type:'mayhem-icon',generation:71,kind:'champion',index:0,image:visualFixture});
guidePass=guidePass&&!document.querySelector('#mayhemChampionIcon img');
sendFixture({type:'mayhem-details',champion:'Paging',augmentDetails:Array.from({length:21},function(_,i){return {name:'Item '+i,description:'Fixture'};})});
var guidePages=document.querySelector('#mayhemAugments'),guideMore=document.querySelector('#mayhemAugmentMore');
guidePages.querySelector('details').open=true;
guideMore.focus();guideMore.click();
guidePass=guidePass&&guideMore.hidden&&guidePages.children.length===21&&guidePages.querySelector('details').open&&
 document.activeElement===guidePages.children[20]&&guidePages.children[20].tabIndex===-1;
sendFixture({type:'mayhem-failed',status:'canceled'});
sendFixture({type:'status',connected:true,phase:'Lobby'});
guidePass=guidePass&&currentGuide.disabled;
sendFixture('detail:recommendation');
sendFixture({type:'status',connected:true,phase:'ChampSelect'});
sendFixture({type:'recommendation-details',status:'ready',canApply:true,allowsRunes:true,rows:[{category:'runes',title:'Fixture',evidence:'Fixture evidence'}]});
var apply=document.querySelector('#recommendationApply');
var recommendationPass=!apply.disabled&&apply.getBoundingClientRect().top<document.querySelector('#recommendationRows').getBoundingClientRect().top;
apply.click();document.querySelector('#applyItems').dispatchEvent(new Event('change'));
recommendationPass=recommendationPass&&apply.disabled;
var applyFeedback=document.querySelector('#recommendationFeedback'),recommendationNotice=document.querySelector('#recommendationResult');
sendFixture({type:'recommendation-apply-result',status:'success',runes:'success',spells:'success',items:'not-selected'});
recommendationPass=recommendationPass&&!applyFeedback.hidden&&applyFeedback.querySelectorAll('[data-result="success"]').length===2;
apply.click();
recommendationPass=recommendationPass&&apply.disabled&&applyFeedback.hidden&&!applyFeedback.textContent;
sendFixture({type:'recommendation-result',status:'failed'});
recommendationPass=recommendationPass&&!apply.disabled&&applyFeedback.hidden&&recommendationNotice.textContent.includes('未成功');
sendFixture('home');
sendFixture({type:'status',connected:true,phase:'InProgress'});
sendFixture('detail:recommendation');
recommendationPass=recommendationPass&&apply.disabled;
sendFixture({type:'recommendation-details',status:'ready',canApply:true,allowsRunes:true,rows:[]});
recommendationPass=recommendationPass&&apply.disabled;
sendFixture({type:'recommendation-details',status:'loading-matchup',canApply:false,version:'16.16',
 rows:[{category:'matchup',title:'Fixture opponent',evidence:'321 games'}]});
recommendationPass=recommendationPass&&apply.disabled&&
 document.querySelector('#recommendationRows').textContent.includes('同位置对手')&&
 document.querySelector('#recommendationRows').textContent.includes('321 games')&&
 document.querySelector('#recommendationResult').textContent.includes('仅供查看');
sendFixture({type:'status',connected:true,phase:'ChampSelect'});
recommendationPass=recommendationPass&&document.querySelector('#recommendationOutput').hidden&&
 !document.querySelector('#recommendationRows').textContent.includes('Fixture opponent');
var manualRead=document.querySelector('#recommendationRefresh');
sendFixture({type:'status',connected:true,phase:'GameStart'});
sendFixture({type:'recommendation-details',status:'loading-matchup',canApply:false,rows:[{category:'matchup',title:'Fixture opponent'}]});
manualRead.click();
sendFixture({type:'status',connected:true,phase:'Lobby'});
recommendationPass=recommendationPass&&manualRead.disabled&&apply.disabled&&recommendationNotice.textContent.includes('正在读取');
sendFixture({type:'status',connected:true,phase:'GameStart'});
sendFixture({type:'recommendation-details',status:'loading-matchup',canApply:false,rows:[{category:'matchup',title:'Fixture opponent'}]});
sendFixture({type:'recommendation-failed',status:'unavailable'});
sendFixture({type:'status',connected:true,phase:'ChampSelect'});
recommendationPass=recommendationPass&&!manualRead.disabled&&apply.disabled&&recommendationNotice.textContent.includes('读取失败');
sendFixture({type:'recommendation-details',status:'ready',canApply:true,allowsRunes:true,rows:[{category:'runes',title:'Fixture'}]});
recommendationPass=recommendationPass&&!apply.disabled;
var applyRunesChoice=document.querySelector('#applyRunes');
applyRunesChoice.checked=false;
applyRunesChoice.dispatchEvent(new Event('change'));
sendFixture({type:'recommendation-details',status:'ready',canApply:true,allowsRunes:false,rows:[]});
sendFixture({type:'recommendation-details',status:'ready',canApply:true,allowsRunes:false,rows:[]});
recommendationPass=recommendationPass&&applyRunesChoice.disabled&&!applyRunesChoice.checked;
sendFixture({type:'recommendation-details',status:'ready',canApply:true,allowsRunes:true,rows:[]});
recommendationPass=recommendationPass&&!applyRunesChoice.disabled&&!applyRunesChoice.checked;
sendFixture({type:'status',connected:false,observed:true});
recommendationPass=recommendationPass&&apply.disabled;
sendFixture('home');
sendFixture('detail:client-status');
var startupButton=document.querySelector('#startupDiagnosticCheck');
var startupSummary=document.querySelector('#startupDiagnosticResult');
var startupRows=document.querySelector('#startupDiagnosticRows');
var startupPass=startupButton.disabled&&startupSummary.hidden&&startupRows.hidden;
var statusDashboard=document.querySelector('#clientStatus [data-route^="dashboard"]'),statusStart=window.__sceneCommands.length;
statusDashboard.click();
startupPass=startupPass&&statusDashboard.textContent.includes(document.querySelector('#advancedDashboardPage h2').textContent)&&
 window.__sceneCommands.slice(statusStart).join(',')===(innerWidth<=650&&!document.querySelector('#other').hidden?'sidebar:close,':'')+'open:dashboard-advanced';
sendFixture({type:'status',observed:true,connected:false});
sendFixture({type:'startup-diagnostic',action:'Startup check fixture',busy:false});
var startupGroup=document.querySelector('#startupDiagnosticActions');
startupButton.focus();
var startupCommands=window.__sceneCommands.length;
startupButton.click();startupButton.click();
startupPass=startupPass&&document.activeElement===startupGroup&&startupGroup.tabIndex===-1&&
 startupGroup.getAttribute('aria-describedby')===startupSummary.id&&
 startupButton.disabled&&startupButton.textContent==='Startup check fixture'&&
 window.__sceneCommands.slice(startupCommands).join(',')==='startup-diagnostics';
sendFixture({type:'startup-diagnostic',busy:true,summary:'Reading fixture'});
startupPass=startupPass&&startupButton.disabled&&!startupSummary.hidden&&startupSummary.textContent==='Reading fixture'&&startupRows.hidden;
sendFixture({type:'status',observed:true,connected:true,phase:'Lobby'});
startupPass=startupPass&&startupButton.disabled&&startupSummary.textContent==='Reading fixture';
sendFixture({type:'startup-diagnostic',busy:false,summary:'Readiness fixture',rows:['Login ready','<b>Config pending</b>','Settings ready','Summoner ready']});
startupPass=startupPass&&document.activeElement===startupGroup&&!startupButton.disabled&&!startupRows.hidden&&startupRows.children.length===4&&
 startupRows.children[1].textContent==='<b>Config pending</b>'&&!startupRows.querySelector('b');
sendFixture({type:'status',observed:true,connected:true,phase:'ReadyCheck'});
sendFixture({type:'status',observed:false,connected:false});
startupPass=startupPass&&startupSummary.textContent==='Readiness fixture'&&startupRows.children.length===4;
sendFixture({type:'status',observed:true,connected:false});
startupPass=startupPass&&!startupButton.disabled&&!startupSummary.hidden&&startupSummary.textContent.includes('连接状态已变化')&&
 startupRows.hidden&&!startupRows.childElementCount&&document.activeElement===startupGroup&&window.__sceneCommands.length===startupCommands+1;
sendFixture({type:'startup-diagnostic',busy:false,summary:'客户端报告正在排队登录，请等待。',rows:[
 '登录会话 · 尚未就绪 · 预计位置超过 1000 · 预计等待约 73 秒','Fixture config','Fixture settings','Fixture summoner']});
startupPass=startupPass&&startupSummary.textContent.includes('正在排队登录')&&
 startupRows.children.length===4&&startupRows.children[0].textContent.includes('预计位置超过 1000');
sendFixture('home');
sendFixture({type:'startup-diagnostic',busy:false,summary:'Stale fixture',rows:['stale']});
sendFixture('detail:client-status');
startupPass=startupPass&&startupButton.disabled&&startupSummary.hidden&&startupRows.hidden&&!startupRows.textContent;
sendFixture({type:'startup-diagnostic',busy:false,summary:'Ready fixture'});
startupButton.focus();
startupButton.dispatchEvent(new MouseEvent('click',{bubbles:true,detail:1}));
startupPass=startupPass&&startupButton.disabled&&document.activeElement!==startupGroup;
var diagnosticTitle=document.getElementById('routeTitle');
diagnosticTitle.focus();
sendFixture({type:'status',observed:true,connected:false});
sendFixture({type:'startup-diagnostic',busy:false,summary:'No local session fixture'});
startupPass=startupPass&&document.activeElement===diagnosticTitle;
startupPass=startupPass&&!startupButton.disabled&&!startupSummary.hidden&&startupRows.hidden;
sendFixture({type:'status',observed:true,connected:true,phase:'Lobby'});
startupPass=startupPass&&document.activeElement===diagnosticTitle&&!startupButton.disabled&&
 startupSummary.textContent.includes('连接状态已变化')&&startupRows.hidden;
var fieldButton=document.querySelector('#fieldDiagnosticExport');
var draftConsentButton=document.querySelector('#draftEvidenceToggle');
var fieldResult=document.querySelector('#fieldDiagnosticResult');
startupPass=startupPass&&fieldButton.disabled&&draftConsentButton.disabled;
sendFixture({type:'field-diagnostic',action:'Export fixture',collectionAction:'Enable fixture',busy:false});
var fieldCommands=window.__sceneCommands.length;
fieldButton.click();fieldButton.click();draftConsentButton.click();
startupPass=startupPass&&fieldButton.disabled&&draftConsentButton.disabled&&
 window.__sceneCommands.slice(fieldCommands).join(',')==='field-diagnostics,draft-evidence-toggle';
sendFixture({type:'field-diagnostic',action:'Export fixture',collectionAction:'Stop fixture',
  busy:false,collectionEnabled:true,summary:'<b>Saved fixture</b>'});
startupPass=startupPass&&!fieldButton.disabled&&!draftConsentButton.disabled&&
 draftConsentButton.getAttribute('aria-pressed')==='true'&&fieldResult.textContent==='<b>Saved fixture</b>'&&
 !fieldResult.querySelector('b');
sendFixture('home');
sendFixture({type:'field-diagnostic',summary:'Late fixture'});
sendFixture('detail:client-status');
startupPass=startupPass&&fieldButton.disabled&&draftConsentButton.disabled&&
 fieldResult.hidden&&!fieldResult.textContent&&!draftConsentButton.hasAttribute('aria-pressed')&&
 draftConsentButton.textContent!=='Stop fixture';
sendFixture({type:'field-diagnostic',action:'Export fixture',collectionAction:'Enable fixture',busy:true,summary:''});
startupPass=startupPass&&fieldButton.disabled&&!draftConsentButton.disabled&&
 !fieldResult.hidden&&fieldResult.textContent==='正在收集实机诊断…';
sendFixture({type:'field-diagnostic',action:'Export fixture',collectionAction:'Enable fixture',busy:false,summary:''});
startupPass=startupPass&&!fieldButton.disabled&&fieldResult.hidden&&!fieldResult.textContent&&
 draftConsentButton.getAttribute('aria-pressed')==='false';
sendFixture('detail:updates');
var announcementPass=true,announcementCopy='<b>Release fixture</b>';
[null,'',' \u3000'].forEach(function(title){
 sendFixture({type:'online-state',announcement:{title:title,body:announcementCopy}});
 var body=document.querySelector('#announcementBody');
 announcementPass=announcementPass&&document.querySelector('#announcementTitle').textContent==='公告'&&
  body.textContent===announcementCopy&&body.childElementCount===0;
});
sendFixture({type:'online-state',announcement:null});
announcementPass=announcementPass&&document.querySelector('#announcementTitle').textContent==='暂无公告'&&
 document.querySelector('#announcementBody').textContent==='暂无公告内容';
announcementPass=announcementPass&&[false,true].every(function(forced){
 var link=document.querySelector('#announcementLink'),feedback=document.querySelector('#announcementLinkResult');
 var status=document.querySelector('#updateStatus'),install=document.querySelector('#updateInstall');
 sendFixture({type:'online-state',canInstall:!forced,expired:forced,forced:forced,available:true,latest:'3.5.103',
  announcementLink:true,announcement:{title:'Fixture',body:announcementCopy}});
 var current=status.textContent,before=window.__sceneCommands.length;
 sendFixture({type:'online-status',status:'link-failed'});
 var unsolicited=feedback&&!feedback.textContent&&status.textContent===current;
 link.focus();link.click();
 var held=new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true,repeat:true});
 link.dispatchEvent(held);
 sendFixture({type:'online-status',status:'link-failed'});
 var scoped=unsolicited&&held.defaultPrevented&&window.__sceneCommands.length===before+1&&window.__sceneCommands.at(-1)==='updates-link'&&
  document.activeElement===link&&status.textContent===current&&install.disabled===forced&&
  feedback&&feedback.textContent.includes('无法打开公告链接')&&link.getAttribute('aria-describedby')===feedback.id;
 link.click();
 var retry=scoped&&!feedback.textContent;
 sendFixture({type:'online-announcement',announcement:{title:'Replacement',body:announcementCopy},announcementLink:true});
 sendFixture({type:'online-status',status:'link-failed'});
 retry=retry&&!feedback.textContent;
 if(!forced){
  link.click();sendFixture('home');sendFixture('detail:updates');
  sendFixture({type:'online-status',status:'link-failed'});
  retry=retry&&!feedback.textContent;
 }
 sendFixture({type:'online-announcement',announcement:null,announcementLink:false});
 return retry&&link.hidden&&!feedback.textContent&&status.textContent===current&&install.disabled===forced;
});
announcementPass=announcementPass&&[false,true].every(function(forced){
 var link=document.querySelector('#announcementLink'),refresh=document.querySelector('#updateRefresh');
 var valid={type:'online-state',canInstall:true,forced:forced,announcementLink:true,announcement:{title:'Last',body:announcementCopy}};
 var status=function(value){sendFixture({type:'online-status',status:value});};
 var blocked=function(title){
  var n=window.__sceneCommands.length;link.click();
  return link.disabled&&!link.hidden&&window.__sceneCommands.length===n&&
   document.querySelector('#announcementTitle').textContent===title&&document.querySelector('#announcementBody').textContent===announcementCopy;
 };
 sendFixture(valid);refresh.click();
 var auto=document.querySelector('#updateAuto');
 var pass=auto.disabled&&blocked('Last');
 status('checking');pass=pass&&blocked('Last');
 status('unavailable');pass=pass&&auto.disabled===forced&&!refresh.disabled&&blocked('Last');
 if(!forced){status('saved');pass=pass&&blocked('Last');}
 sendFixture(valid);pass=pass&&!link.disabled;
 document.querySelector('#updateInstall').click();pass=pass&&auto.disabled&&blocked('Last');
 status('downloading');sendFixture({type:'online-announcement',announcementLink:true,announcement:{title:'Next',body:announcementCopy}});
 pass=pass&&blocked('Next');
 status(forced?'failed':'canceled');
 var n=window.__sceneCommands.length;link.click();
 return pass&&auto.disabled===forced&&!link.disabled&&window.__sceneCommands.length===n+1&&window.__sceneCommands.at(-1)==='updates-link';
});
var onlineLifecyclePass=[false,true].every(function(forced){
 var bar=document.querySelector('#updateProgress'),result=document.querySelector('#updateResult');
 var status=document.querySelector('#updateStatus'),stop=document.querySelector('#updateCancelDownload');
 var install=document.querySelector('#updateInstall'),refresh=document.querySelector('#updateRefresh');
 sendFixture({type:'online-state',canInstall:true,forced:forced,announcement:null});
 sendFixture({type:'online-status',status:'downloading'});
 sendFixture({type:'online-progress',percent:37});
 var phase=status.textContent,copy=result.textContent;
 sendFixture({type:'online-announcement',announcement:{title:null,body:announcementCopy}});
 var during=!bar.hidden&&bar.value===37&&copy.includes('37%')&&result.textContent===copy&&status.textContent===phase&&
  refresh.disabled&&install.disabled&&!stop.hidden&&!stop.disabled&&
  document.querySelector('#updateForcedBanner').hidden===!forced&&document.querySelector('#announcementBody').textContent===announcementCopy;
 stop.focus();
 var cancelBefore=stop.getBoundingClientRect(),updateView=document.querySelector('#pages').getBoundingClientRect();
 sendFixture({type:'online-announcement',announcement:{title:'Fixture',body:Array(9).fill('Fixture update note').join('\n')}});
 var cancelAfter=stop.getBoundingClientRect();
 during=during&&document.activeElement===stop&&cancelBefore.top<updateView.bottom&&
  cancelAfter.top<updateView.bottom&&Math.abs(cancelAfter.top-cancelBefore.top)<2;
 sendFixture({type:'online-status',status:'canceled'});
 var canceled=status.textContent;
 sendFixture({type:'online-announcement',announcement:null});
 return during&&canceled!==phase&&status.textContent===canceled&&!result.textContent&&bar.hidden&&stop.hidden&&
  !refresh.disabled&&!install.disabled&&document.querySelector('#announcementTitle').textContent==='暂无公告';
});
var onlineExpiryPass=[false,true].every(function(forced){
 var install=document.querySelector('#updateInstall'),refresh=document.querySelector('#updateRefresh');
 var banner=document.querySelector('#updateForcedBanner'),exit=document.querySelector('#updateExit');
 var progress=document.querySelector('#updateProgress'),stop=document.querySelector('#updateCancelDownload');
 var state=function(canInstall,extra){sendFixture(Object.assign({type:'online-state',canInstall:canInstall,
  forced:forced,available:true,latest:'3.5.103',announcement:null},extra));};
 var status=function(value){sendFixture({type:'online-status',status:value});};
 var stuck=function(){return install.disabled&&!refresh.disabled&&banner.hidden===!forced&&
  exit.hidden===!forced&&progress.hidden&&stop.hidden;};
 state(true);
 install.click();
 var clicked=window.__sceneCommands.at(-1)==='updates-install'&&install.disabled&&refresh.disabled;
 status('expired');
 var expired=stuck()&&document.querySelector('#updateStatus').textContent.includes('\u8fc7\u671f');
 var n=window.__sceneCommands.length;
 install.click();
 sendFixture({type:'online-announcement',announcement:{body:announcementCopy}});
 var notice=stuck()&&window.__sceneCommands.length===n;
 state(false,{expired:true});
 var cached=stuck()&&document.querySelector('#updateStatus').textContent.includes('\u8fc7\u671f');
 state(true);
 refresh.click();
 status('checking');
 var checking=window.__sceneCommands.at(-1)==='updates-refresh'&&install.disabled&&refresh.disabled;
 status('unavailable');
 n=window.__sceneCommands.length;
 install.click();
 var unavailable=stuck()&&n===window.__sceneCommands.length;
 refresh.click();
 status('checking');
 state(true);
 var fresh=!install.disabled&&!refresh.disabled;
 install.click();
 status('downloading');
 status('canceled');
 var retry=!install.disabled;
 refresh.click();
 status('checking');
 state(false,{error:true});
 return clicked&&expired&&notice&&cached&&checking&&unavailable&&fresh&&retry&&stuck();
});
var onlineFocusPass=[false,true].every(function(forced){
 var refresh=document.querySelector('#updateRefresh'),group=document.querySelector('#updateActions');
 sendFixture({type:'online-state',canInstall:true,forced:forced,announcement:null});
 refresh.focus();
 refresh.click();
 var keyboard=document.activeElement===group&&group.tabIndex===-1&&
  group.getAttribute('aria-describedby')==='updateStatus';
 sendFixture({type:'online-status',status:'checking'});
 sendFixture({type:'online-status',status:'unavailable'});
 var stillThere=document.activeElement===group&&!refresh.disabled;
 refresh.focus();
 refresh.dispatchEvent(new MouseEvent('click',{bubbles:true,detail:1}));
 var pointer=document.activeElement!==group;
 sendFixture({type:'online-status',status:'unavailable'});
 var noSteal=pointer&&document.activeElement!==group;
 var stop=document.querySelector('#updateCancelDownload'),n=window.__sceneCommands.length;
 sendFixture({type:'online-state',canInstall:true,forced:forced,announcement:null});
 sendFixture({type:'online-status',status:'downloading'});
 stop.focus();stop.click();
 var parked=stop.disabled&&document.activeElement===group&&window.__sceneCommands.length===n+1&&
  window.__sceneCommands.at(-1)==='updates-stop';
 sendFixture({type:'online-status',status:'canceled'});
 var before=refresh.getBoundingClientRect(),view=document.querySelector('#pages').getBoundingClientRect();
 sendFixture({type:'online-announcement',announcement:{body:Array(24).fill('Fixture notice').join('\n')}});
 var retry=refresh.getBoundingClientRect();
 return keyboard&&stillThere&&noSteal&&parked&&stop.hidden&&!refresh.disabled&&document.activeElement===group&&
  before.top<view.bottom&&retry.top<view.bottom&&retry.bottom>view.top;
});
sendFixture({type:'online-state',canInstall:false,forced:false,announcement:null});
sendFixture('home');
sendFixture('detail:efficiency');
sendFixture({type:'automation-presets',current:'自定义',rows:[
 {key:'basic',name:'基础自动化',changed:true,preview:'开启　自动接受'},
 {key:'full',name:'全自动化',changed:true,preview:'需配置　自动禁用'},
 {key:'undo',name:'恢复上一次配置',changed:true,preview:'关闭　自动开始匹配'}]});
var preset=document.querySelector('#automationPreset'),presetButton=document.querySelector('#automationPresetApply');
var presetPass=presetButton.disabled;
preset.value='full';preset.dispatchEvent(new Event('change'));
presetPass=presetPass&&document.querySelector('#automationPresetPreview').textContent.includes('需配置')&&!presetButton.disabled;
presetButton.click();
presetPass=presetPass&&window.__sceneCommands.at(-1)==='automation-preset:full'&&presetButton.disabled;
sendFixture({type:'automation-presets',previewOnly:true,current:'自定义',rows:[
 {key:'full',name:'全自动化',changed:true,preview:'需配置　自动禁用'}]});
presetPass=presetPass&&presetButton.disabled&&preset.value==='full';
sendFixture({type:'automation-presets',current:'全自动化',rows:[
 {key:'full',name:'全自动化',changed:false,preview:''},
 {key:'undo',name:'恢复上一次配置',changed:true,preview:'关闭　自动开始匹配'}]});
presetPass=presetPass&&document.querySelector('#automationPresetCurrent').textContent==='全自动化'&&presetButton.disabled;
sendFixture({type:'automation-presets',previewOnly:true,current:'自定义',rows:[
 {key:'full',name:'全自动化',changed:true,preview:'开启　自动点赞'},
 {key:'undo',name:'恢复上一次配置',changed:true,preview:'关闭　自动开始匹配'}]});
presetPass=presetPass&&document.querySelector('#automationPresetCurrent').textContent==='自定义'&&
 preset.value==='full'&&!presetButton.disabled&&document.querySelector('#automationPresetPreview').textContent==='开启　自动点赞';
preset.value='undo';preset.dispatchEvent(new Event('change'));
presetButton.click();
presetPass=presetPass&&window.__sceneCommands.at(-1)==='automation-preset:undo';
var expectedRoutes=["player","player-advanced","live","live-advanced","mayhem","recommendation","dashboard","dashboard-advanced","efficiency","matchmaking-settings","auto-selection","postgame-settings","quick-messages","efficiency-advanced","presence","presence-advanced","client-status","repair","cleanup","updates","profile","appearance","cloud-sync"];
var actualRoutes=Array.from(document.querySelectorAll('#other .tile:not(.subroute)')).map(x=>x.dataset.route);
var indexPass=presetPass&&actualRoutes.length===expectedRoutes.length&&new Set(actualRoutes).size===expectedRoutes.length&&expectedRoutes.every(x=>actualRoutes.includes(x));
sendFixture('more');
var search=document.querySelector('#toolSearch');search.value='自动选禁';search.dispatchEvent(new Event('input',{bubbles:true}));
var found=Array.from(document.querySelectorAll('#other .tile')).filter(x=>!x.hidden);
indexPass=indexPass&&found.length===1&&found[0].dataset.route==='auto-selection';
if(found.length===1){found[0].click();indexPass=indexPass&&window.__sceneCommands.at(-1)==='open:auto-selection';}
var aliasStart=window.__sceneCommands.length;
search.value='ＣＰＵ　内存';search.dispatchEvent(new Event('input',{bubbles:true}));
var aliasMatches=Array.from(document.querySelectorAll('#other .tile:not([hidden])'));
indexPass=indexPass&&aliasMatches.length===1&&aliasMatches[0].dataset.section==='performance';
search.value='重连　卡住';search.dispatchEvent(new Event('input',{bubbles:true}));
aliasMatches=Array.from(document.querySelectorAll('#other .tile:not([hidden])'));
indexPass=indexPass&&aliasMatches.length===1&&aliasMatches[0].dataset.route==='repair'&&
 window.__sceneCommands.length===aliasStart;
var routeTitlePass=[['高级战绩与对局详情','player-advanced'],['ARAM 替补席','live-advanced'],
 ['排队详细设置','matchmaking-settings'],['高级工具设置','efficiency-advanced'],['LOL 个性资料','presence-advanced'],
 ['游戏配置同步','profile'],['主要配置','profile'],['换号后自动应用','profile'],['同步','cloud-sync'],
 ['清理与修复','cleanup'],['LOL','dashboard'],['工具','efficiency'],['游戏修复','repair']].every(function(pair){
  search.value=pair[0];search.dispatchEvent(new Event('input',{bubbles:true}));
  var results=document.querySelectorAll('#other .tile:not([hidden])');
  return results.length===1&&results[0].dataset.route===pair[1]&&!results[0].dataset.section;
 });
indexPass=indexPass&&routeTitlePass&&window.__sceneCommands.length===aliasStart;
search.value='';search.dispatchEvent(new Event('input',{bubbles:true}));sendFixture('home');sendFixture('sidebar:close');
var toolKeysStart=window.__sceneCommands.length;
document.querySelector('#sidebarToggle').dispatchEvent(new KeyboardEvent('keydown',{key:'k',ctrlKey:true,bubbles:true,cancelable:true}));
indexPass=indexPass&&window.__sceneCommands.at(-1)==='sidebar:open'&&window.__sceneCommands.length===toolKeysStart+1;
sendFixture('sidebar:open');
indexPass=indexPass&&document.activeElement===search;
function toolSlashKey(target,repeat){
 var e=new KeyboardEvent('keydown',{key:'/',repeat:repeat,bubbles:true,cancelable:true});
 target.dispatchEvent(e);return e.defaultPrevented;
}
indexPass=indexPass&&toolSlashKey(document.querySelector('#sidebarToggle'),false)&&
 toolSlashKey(search,true)&&!toolSlashKey(search,false)&&!toolSlashKey(search,true);
search.value='客户端状态';search.dispatchEvent(new Event('input',{bubbles:true}));
search.dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowDown',bubbles:true,cancelable:true}));
indexPass=indexPass&&document.activeElement.dataset.route==='client-status'&&window.__sceneCommands.length===toolKeysStart+1;
document.activeElement.dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowUp',bubbles:true,cancelable:true}));
indexPass=indexPass&&document.activeElement===search;
search.value='战绩';search.dispatchEvent(new Event('input',{bubbles:true}));
search.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true}));
indexPass=indexPass&&document.activeElement.dataset.route==='player'&&window.__sceneCommands.length===toolKeysStart+1;
var heldResultEnter=new KeyboardEvent('keydown',{key:'Enter',repeat:true,bubbles:true,cancelable:true});
var freshResultEnter=new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true});
document.activeElement.dispatchEvent(heldResultEnter);
document.activeElement.dispatchEvent(freshResultEnter);
indexPass=indexPass&&heldResultEnter.defaultPrevented&&!freshResultEnter.defaultPrevented&&
 document.activeElement.dataset.route==='player'&&window.__sceneCommands.length===toolKeysStart+1;
search.focus();
search.dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowDown',bubbles:true,cancelable:true}));
var firstSearchMatch=document.activeElement;
firstSearchMatch.dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowDown',bubbles:true,cancelable:true}));
indexPass=indexPass&&firstSearchMatch.dataset.route==='player'&&document.activeElement.dataset.route==='player-advanced';
document.activeElement.dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowUp',bubbles:true,cancelable:true}));
indexPass=indexPass&&document.activeElement===firstSearchMatch&&window.__sceneCommands.length===toolKeysStart+1;
var enabledSearchTiles=Array.from(document.querySelectorAll('#other .tile:not([hidden]):not([disabled])'));
var endResult=new KeyboardEvent('keydown',{key:'End',bubbles:true,cancelable:true});
firstSearchMatch.dispatchEvent(endResult);
indexPass=indexPass&&endResult.defaultPrevented&&document.activeElement===enabledSearchTiles.at(-1);
var homeResult=new KeyboardEvent('keydown',{key:'Home',bubbles:true,cancelable:true});
document.activeElement.dispatchEvent(homeResult);
indexPass=indexPass&&homeResult.defaultPrevented&&document.activeElement===firstSearchMatch;
search.focus();
var searchCaretHome=new KeyboardEvent('keydown',{key:'Home',bubbles:true,cancelable:true});
var searchCaretEnd=new KeyboardEvent('keydown',{key:'End',bubbles:true,cancelable:true});
search.dispatchEvent(searchCaretHome);search.dispatchEvent(searchCaretEnd);
indexPass=indexPass&&!searchCaretHome.defaultPrevented&&!searchCaretEnd.defaultPrevented&&
 document.activeElement===search&&window.__sceneCommands.length===toolKeysStart+1;
search.setSelectionRange(1,1);
var composingSearchShortcut=new KeyboardEvent('keydown',{key:'k',ctrlKey:true,isComposing:true,bubbles:true,cancelable:true});
search.dispatchEvent(composingSearchShortcut);
indexPass=indexPass&&!composingSearchShortcut.defaultPrevented&&search.selectionStart===1&&search.selectionEnd===1;
var searchAgain=new KeyboardEvent('keydown',{key:'k',ctrlKey:true,bubbles:true,cancelable:true});
search.dispatchEvent(searchAgain);
indexPass=indexPass&&searchAgain.defaultPrevented&&search.value==='战绩'&&search.selectionStart===0&&
 search.selectionEnd===search.value.length&&window.__sceneCommands.length===toolKeysStart+1;
firstSearchMatch.focus();
firstSearchMatch.dispatchEvent(new KeyboardEvent('keydown',{key:'k',ctrlKey:true,bubbles:true,cancelable:true}));
indexPass=indexPass&&document.activeElement===search&&search.selectionStart===0&&
 search.selectionEnd===search.value.length&&window.__sceneCommands.length===toolKeysStart+1;
firstSearchMatch.focus();
var escapeFromResult=new KeyboardEvent('keydown',{key:'Escape',bubbles:true,cancelable:true});
firstSearchMatch.dispatchEvent(escapeFromResult);
indexPass=indexPass&&escapeFromResult.defaultPrevented&&search.value===''&&document.activeElement===search&&
 window.__sceneCommands.length===toolKeysStart+1;
search.value='战绩';search.dispatchEvent(new Event('input',{bubbles:true}));
search.dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',bubbles:true,cancelable:true}));
indexPass=indexPass&&search.value===''&&window.__sceneCommands.length===toolKeysStart+1;
search.dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',bubbles:true,cancelable:true}));
indexPass=indexPass&&window.__sceneCommands.length===toolKeysStart+2&&window.__sceneCommands.at(-1)==='sidebar:close';
sendFixture('sidebar:close');
indexPass=indexPass&&document.activeElement===document.querySelector('#sidebarToggle')&&document.querySelector('#other').hidden;
var repeatAfterClose=new KeyboardEvent('keydown',{key:'Escape',repeat:true,bubbles:true,cancelable:true});
document.activeElement.dispatchEvent(repeatAfterClose);
indexPass=indexPass&&repeatAfterClose.defaultPrevented&&
 window.__sceneCommands.length===toolKeysStart+2&&window.__sceneCommands.at(-1)==='sidebar:close';
sendFixture('sidebar:open');
var enterStart=window.__sceneCommands.length;
search.value='客户端状态';search.dispatchEvent(new Event('input',{bubbles:true}));
search.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',isComposing:true,bubbles:true,cancelable:true}));
search.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',repeat:true,bubbles:true,cancelable:true}));
indexPass=indexPass&&window.__sceneCommands.length===enterStart;
search.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true}));
var enterCommands=window.__sceneCommands.slice(enterStart);
// The normal route click also requests sidebar dismissal in narrow layouts.
var expectedEnterCommands=innerWidth<=650?'sidebar:close,open:client-status':'open:client-status';
indexPass=indexPass&&enterCommands.join(',')===expectedEnterCommands;
search.value='';search.dispatchEvent(new Event('input',{bubbles:true}));
sendFixture('sidebar:close');
sendFixture('detail:presence');
sendFixture({type:'presence-state',connected:true,message:'原签名'});
var editingSignature=document.querySelector('#presenceSignature');
var savedSignature=editingSignature.value;
editingSignature.value='未保存的签名';editingSignature.focus();
var editEscapeStart=window.__sceneCommands.length;
var editEscape=new KeyboardEvent('keydown',{key:'Escape',bubbles:true,cancelable:true});
editingSignature.dispatchEvent(editEscape);
indexPass=indexPass&&!editEscape.defaultPrevented&&document.activeElement===editingSignature&&
 editingSignature.value==='未保存的签名'&&window.__sceneCommands.length===editEscapeStart;
var editCtrlHome=new KeyboardEvent('keydown',{key:'Home',ctrlKey:true,bubbles:true,cancelable:true});
var editAltLeft=new KeyboardEvent('keydown',{key:'ArrowLeft',altKey:true,bubbles:true,cancelable:true});
editingSignature.dispatchEvent(editCtrlHome);editingSignature.dispatchEvent(editAltLeft);
indexPass=indexPass&&!editCtrlHome.defaultPrevented&&!editAltLeft.defaultPrevented&&
 document.activeElement===editingSignature&&editingSignature.value==='未保存的签名'&&window.__sceneCommands.length===editEscapeStart;
var passiveCtrlHome=new KeyboardEvent('keydown',{key:'Home',ctrlKey:true,bubbles:true,cancelable:true});
document.body.dispatchEvent(passiveCtrlHome);
indexPass=indexPass&&passiveCtrlHome.defaultPrevented&&window.__sceneCommands.length===editEscapeStart+1&&
 window.__sceneCommands.at(-1)==='home';
editingSignature.value=savedSignature;
var navTop=document.querySelector('#homeTopStatus'),navStart=window.__sceneCommands.length;
var heldNav=function(node,options){
 var key=new KeyboardEvent('keydown',Object.assign({bubbles:true,cancelable:true,repeat:true},options));
 node.dispatchEvent(key);return key.defaultPrevented;
};
indexPass=indexPass&&heldNav(document.querySelector('#detail .back'),{key:'Enter'})&&
 heldNav(document.querySelector('#detail .home'),{key:'Enter'});
sendFixture('home');
indexPass=indexPass&&heldNav(navTop,{key:'Enter'})&&heldNav(navTop,{key:'ArrowLeft',altKey:true})&&
 window.__sceneCommands.length===navStart;
var joinGroupButton=document.getElementById('joinGroup');
sendFixture({type:'group-invite-text',button:'加入测试群',title:'Group 12345678',accessible:'Join',web:'Web',opening:'Opening',desktop:'Desktop',browser:'Browser',failed:'Failed'});
indexPass=indexPass&&joinGroupButton.textContent==='加入测试群'&&joinGroupButton.title==='Group 12345678';
indexPass=indexPass&&heldNav(joinGroupButton,{key:'Enter'})&&joinGroupButton.offsetWidth>0;
joinGroupButton.click();joinGroupButton.click();
indexPass=indexPass&&window.__sceneCommands.length===navStart+1&&window.__sceneCommands.at(-1)==='join-ggking';
sendFixture('group-invite:desktop');
indexPass=indexPass&&document.querySelector('#groupStatus').textContent==='Desktop';
document.querySelector('[data-action="join-ggking-web"]').click();
indexPass=indexPass&&window.__sceneCommands.at(-1)==='join-ggking-web';
sendFixture('group-invite:browser');
sendFixture('detail:auto-selection');
indexPass=indexPass&&joinGroupButton.offsetWidth===0&&document.getElementById('groupNote').hidden;
document.querySelector('#openSelectionProfiles').click();
var profileEditorPass=window.__sceneCommands.at(-1)==='selection-profiles-read';
sendFixture({type:'selection-profiles',profiles:[],modes:[{id:'default',label:'默认',roles:false,bench:true,noBan:true,bravery:false}]});
sendFixture({type:'auto-selection-catalog',champions:[{id:22,name:'Ashe'},{id:51,name:'Caitlyn'}]});
document.querySelector('#selectionProfileChampion').value='22';
document.querySelector('[data-profile-edit="add"]').click();
document.querySelector('#selectionProfileChampion').value='51';
document.querySelector('[data-profile-edit="add"]').click();
document.querySelector('[data-profile-edit="up"]').click();
var profileNumber=document.querySelector('#selectionProfileDelay'),draftWarning=document.querySelector('#selectionProfileDelayError');
var profileCmdStart=window.__sceneCommands.length;
[['15001','save'],['','export'],['1.25','import']].forEach(function(sample){
  profileNumber.value=sample[0];profileNumber.dispatchEvent(new Event('change',{bubbles:true}));
  document.querySelector('[data-profile-edit="'+sample[1]+'"]').click();
  var warningRect=draftWarning.getBoundingClientRect(),inputRect=profileNumber.getBoundingClientRect(),view=document.querySelector('main').getBoundingClientRect();
  profileEditorPass=profileEditorPass&&window.__sceneCommands.length===profileCmdStart&&
    profileNumber.value===sample[0]&&document.activeElement===profileNumber&&
    !draftWarning.hidden&&profileNumber.getAttribute('aria-invalid')==='true'&&profileNumber.getAttribute('aria-describedby')===draftWarning.id&&
    warningRect.height>0&&warningRect.bottom<=view.bottom&&inputRect.top>=view.top&&!document.querySelector('#selectionProfileFields').disabled;
});
var profileAction=document.querySelector('#selectionProfileAction');
profileAction.value='ban';profileAction.dispatchEvent(new Event('change',{bubbles:true}));
document.querySelector('#selectionProfileEnabled').click();
profileEditorPass=profileEditorPass&&profileAction.value==='pick'&&profileNumber.value==='1.25'&&!draftWarning.hidden;
profileNumber.value='15000';profileNumber.dispatchEvent(new Event('change',{bubbles:true}));
profileEditorPass=profileEditorPass&&draftWarning.hidden&&!profileNumber.hasAttribute('aria-invalid')&&!profileNumber.hasAttribute('aria-describedby');
document.querySelector('[data-profile-edit="save"]').click();
var draftCommand=window.__sceneCommands.at(-1);
profileEditorPass=profileEditorPass&&draftCommand.startsWith('selection-profiles-save:')&&
 JSON.parse(draftCommand.substring('selection-profiles-save:'.length))[0].PickDelayMs===15000&&
 JSON.parse(draftCommand.substring('selection-profiles-save:'.length))[0].Picks.join(',')==='51,22';
sendFixture({type:'selection-profiles-result',ok:true,saved:true,message:'saved'});
profileEditorPass=profileEditorPass&&document.querySelector('#selectionProfiles').hidden;
var priorityOpen=document.querySelector('#openSelectionProfiles');
var priorityCancel=document.querySelector('[data-profile-edit="cancel"]');
var priorityStart=window.__sceneCommands.length;
priorityOpen.click();priorityCancel.focus();
var heldOnCancel=new KeyboardEvent('keydown',{key:'Enter',repeat:true,bubbles:true,cancelable:true});
priorityCancel.dispatchEvent(heldOnCancel);
profileEditorPass=profileEditorPass&&heldOnCancel.defaultPrevented&&document.activeElement===priorityCancel;
priorityCancel.click();
var priorityHeld=new KeyboardEvent('keydown',{key:'Enter',repeat:true,bubbles:true,cancelable:true});
var priorityFresh=new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true});
document.activeElement.dispatchEvent(priorityHeld);document.activeElement.dispatchEvent(priorityFresh);
profileEditorPass=profileEditorPass&&priorityHeld.defaultPrevented&&!priorityFresh.defaultPrevented&&
 document.activeElement===priorityOpen&&document.querySelector('#selectionProfiles').hidden;
priorityOpen.click();
sendFixture({type:'selection-profiles',profiles:[],modes:[{id:'default',label:'test',roles:false}]});
var priorityDelay=document.querySelector('#selectionProfileDelay');priorityDelay.focus();
var delayEscape=new KeyboardEvent('keydown',{key:'Escape',bubbles:true,cancelable:true});
priorityDelay.dispatchEvent(delayEscape);
profileEditorPass=profileEditorPass&&!delayEscape.defaultPrevented&&document.activeElement===priorityDelay;
priorityCancel.focus();
var priorityEscape=new KeyboardEvent('keydown',{key:'Escape',bubbles:true,cancelable:true});
document.activeElement.dispatchEvent(priorityEscape);
profileEditorPass=profileEditorPass&&priorityEscape.defaultPrevented&&document.activeElement===priorityOpen&&
 document.querySelector('#selectionProfiles').hidden&&window.__sceneCommands.slice(priorityStart).join(',')===
 'selection-profiles-read,selection-profiles-cancel,selection-profiles-read,selection-profiles-cancel';
sendFixture('home');
sendFixture('detail:live');
var reopen=document.querySelector('#companionReopen');
sendFixture({type:'status',connected:true,phase:'Lobby',gameProcess:false});
var reopenPass=reopen.disabled;
sendFixture({type:'status',connected:true,phase:'ChampSelect',gameProcess:false});
reopenPass=reopenPass&&!reopen.disabled;
reopen.click();
reopenPass=reopenPass&&window.__sceneCommands.at(-1)==='live-companion-open';
sendFixture({type:'companion-reopen-result',opened:true});
reopenPass=reopenPass&&!reopen.disabled&&document.querySelector('#companionReopenResult').textContent==='已打开选人助手';
sendFixture({type:'status',connected:true,phase:'InProgress',gameProcess:true});
reopenPass=reopenPass&&reopen.disabled&&!document.querySelector('#companionReopenResult').textContent;
sendFixture('home');
sendFixture('home');sendFixture('sidebar:open');
var sidebarPass=!document.querySelector('#other').hidden&&document.querySelectorAll('#other .tile').length===37&&
 !document.querySelector('.brand-name')&&document.querySelector('#sidebarToggle').getAttribute('aria-expanded')==='true';
if(innerWidth<=650){
  var overlayStart=window.__sceneCommands.length;
  document.querySelector('#dragHandle [data-action="close"]').focus();
  document.activeElement.dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',bubbles:true,cancelable:true}));
  sidebarPass=sidebarPass&&window.__sceneCommands.slice(overlayStart).join(',')==='sidebar:close';
  sendFixture('sidebar:close');
  sidebarPass=sidebarPass&&document.activeElement===document.querySelector('#sidebarToggle')&&
    getComputedStyle(document.querySelector('#pages')).visibility==='visible';
}
function checkSidebarHome(shortcut){
  sendFixture('detail:client-status');sendFixture('sidebar:open');
  var start=window.__sceneCommands.length;
  var home=document.querySelector('#other [data-action="home"]');
  if(shortcut)home.dispatchEvent(new KeyboardEvent('keydown',{key:'Home',ctrlKey:true,bubbles:true,cancelable:true}));
  else home.click();
  var sent=window.__sceneCommands.slice(start);
  var narrow=innerWidth<=650;
  var open=true;
  sent.forEach(function(command){
    if(command==='sidebar:close'){open=false;sendFixture(command);}
    if(command==='home'){sendFixture(command);sendFixture(open?'sidebar:open':'sidebar:close');}
  });
  return sent.join(',')===(narrow?'sidebar:close,home':'home')&&document.body.dataset.mode==='home'&&
    getComputedStyle(document.querySelector('#pages')).visibility==='visible'&&
    document.querySelector('#sidebarToggle').getAttribute('aria-expanded')===String(!narrow);
}
var homeClickPass=checkSidebarHome(false);
var homeKeyPass=checkSidebarHome(true);
sidebarPass=sidebarPass&&homeClickPass&&homeKeyPass;
sendFixture('sidebar:open');
document.querySelector('#other [data-section="room"]').click();
sidebarPass=sidebarPass&&window.__sceneCommands.at(-1)==='open-section:efficiency#room';
sendFixture('detail:efficiency');sendFixture('section:efficiency#room');
sidebarPass=sidebarPass&&window.__sceneCommands.includes('insight:open')&&window.__sceneCommands.at(-1)==='room:read';
sendFixture('detail:live');sendFixture('section:live#highlight');
sidebarPass=sidebarPass&&document.querySelector('#liveHighlightPanel').open;
sendFixture('home');sendFixture('sidebar:close');
sidebarPass=sidebarPass&&document.querySelector('#other').hidden&&document.querySelector('#sidebarToggle').getAttribute('aria-expanded')==='false';
sendFixture({type:'quick-tools',values:{autoAccept:false,autoPick:false,autoHonor:true,autoReturn:false}});
document.querySelector('#home [data-setting="autoPick"]').click();
sidebarPass=sidebarPass&&window.__sceneCommands.at(-1)==='toggle:autoPick:true';
sendFixture({type:'quick-tools',values:{autoAccept:false,autoPick:true,autoHonor:true,autoReturn:false}});
sidebarPass=sidebarPass&&document.querySelector('#home [data-setting="autoPick"]').getAttribute('aria-pressed')==='true';
sendFixture('sidebar:open');sendFixture('detail:efficiency');sendFixture('section:efficiency#store');
sendFixture({type:'quick-insights',rewardDetails:null});
sidebarPass=sidebarPass&&!document.querySelector('#directEntryStatus').hidden&&document.querySelector('#directEntryStatus').textContent.includes('不可用');
sendFixture('detail:efficiency');
sidebarPass=sidebarPass&&document.querySelector('#quickInsights').style.display==='none';
sendFixture('sidebar:close');sendFixture('home');
var sidebarButton=document.querySelector('#sidebarToggle'),sidebarBefore=window.__sceneCommands.length;
sidebarButton.focus();
var heldSidebar=new KeyboardEvent('keydown',{key:'Enter',repeat:true,bubbles:true,cancelable:true});
sidebarButton.dispatchEvent(heldSidebar);
sidebarPass=sidebarPass&&heldSidebar.defaultPrevented&&window.__sceneCommands.length===sidebarBefore;
var freshSidebar=new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true});
sidebarButton.dispatchEvent(freshSidebar);
sidebarPass=sidebarPass&&!freshSidebar.defaultPrevented;
sendFixture('sidebar:open');
search.focus();search.value='闪退';search.dispatchEvent(new Event('input',{bubbles:true}));
var incidentStart=window.__sceneCommands.length;
search.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true}));
if(innerWidth<=650)sendFixture('sidebar:close');
sendFixture('detail:repair');sendFixture({type:'repair-state',available:true});
// Flush the section's scroll and focus callbacks before this synchronous probe writes its marker.
var incidentFrames=[],savedIncidentFrame=window.requestAnimationFrame;
try {
 window.requestAnimationFrame=function(fn){return incidentFrames.push(fn);};
 sendFixture('section:repair#incidents');
} finally {window.requestAnimationFrame=savedIncidentFrame;}
incidentFrames.forEach(function(fn){fn(performance.now());});
var heldIncident=new KeyboardEvent('keydown',{key:'Enter',repeat:true,bubbles:true,cancelable:true});
document.activeElement.dispatchEvent(heldIncident);
sidebarPass=sidebarPass&&document.activeElement===clientIncidents&&heldIncident.defaultPrevented&&
 window.__sceneCommands.slice(incidentStart).join(',')===(innerWidth<=650?'sidebar:close,':'')+'open-section:repair#incidents';
// Read-only settings results must be keyboard-ready, but the initial Enter must not query.
[['settings','ux-audio-status'],['performance','ux-status']].forEach(function(pair){
 sendFixture('sidebar:open');
 var entry=document.querySelector('#other [data-route="repair"][data-section="'+pair[0]+'"]');
 var query=document.querySelector('#repairPage [data-repair-action="'+pair[1]+'"]');
 search.focus();search.value=entry.textContent.trim();search.dispatchEvent(new Event('input',{bubbles:true}));
 var start=window.__sceneCommands.length,frames=[];
 search.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true}));
 if(innerWidth<=650)sendFixture('sidebar:close');
 try {
  window.requestAnimationFrame=function(fn){return frames.push(fn);};
  sendFixture('detail:repair');sendFixture({type:'repair-state',available:true});sendFixture('section:repair#'+pair[0]);
 } finally {window.requestAnimationFrame=savedIncidentFrame;}
 frames.forEach(function(fn){fn(performance.now());});
 var held=new KeyboardEvent('keydown',{key:'Enter',repeat:true,bubbles:true,cancelable:true});
 document.activeElement.dispatchEvent(held);
 sidebarPass=sidebarPass&&document.activeElement===query&&held.defaultPrevented&&
  window.__sceneCommands.slice(start).join(',')===(innerWidth<=650?'sidebar:close,':'')+'open-section:repair#'+pair[0];
});
// A delayed roster must not bury the chosen highlight panel or override a deliberate scroll.
function checkHighlightHandoff(scrollAway){
 sendFixture('home');sendFixture('sidebar:open');
 var entry=document.querySelector('#other [data-route="live"][data-section="highlight"]');
 var panel=document.querySelector('#liveHighlightPanel'),summary=panel.querySelector('summary');
 var pages=document.querySelector('#pages'),start=window.__sceneCommands.length;
 search.focus();search.value=entry.textContent.trim();search.dispatchEvent(new Event('input',{bubbles:true}));
 search.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true}));
 if(innerWidth<=650)sendFixture('sidebar:close');
 var frames=[],saved=window.requestAnimationFrame;
 try {
  window.requestAnimationFrame=function(fn){return frames.push(fn);};
  sendFixture('detail:live');sendFixture({type:'live-loading'});sendFixture('section:live#highlight');
 } finally {window.requestAnimationFrame=saved;}
 frames.forEach(function(fn){fn(performance.now());});
 var held=new KeyboardEvent('keydown',{key:'Enter',repeat:true,bubbles:true,cancelable:true});
 document.activeElement.dispatchEvent(held);
 var opened=panel.open&&document.activeElement===summary&&held.defaultPrevented&&pages.scrollTop>0;
 if(scrollAway)pages.scrollTop=0;
 var rows=Array.from({length:10},function(_,i){return {name:'Fixture'+i,side:i<5?'ally':'enemy'};});
 sendFixture({type:'live-details',connected:true,phase:'InProgress',gameId:'1',players:rows});
 var rect=summary.getBoundingClientRect(),viewport=pages.getBoundingClientRect();
 return opened&&panel.open&&document.activeElement===summary&&
  (scrollAway?pages.scrollTop===0:rect.top>=viewport.top-0.5&&rect.bottom<=viewport.bottom+0.5)&&
  window.__sceneCommands.slice(start).join(',')===(innerWidth<=650?'sidebar:close,':'')+'open-section:live#highlight';
}
var revealHighlight=checkHighlightHandoff(false),leaveHighlight=checkHighlightHandoff(true);
sidebarPass=sidebarPass&&revealHighlight&&leaveHighlight;
search.value='';search.dispatchEvent(new Event('input',{bubbles:true}));sendFixture('sidebar:close');sendFixture('home');
sendFixture('detail:live');
var viewLiveRefresh=document.querySelector('#liveRefresh'),viewLiveGroup=document.querySelector('#liveActions');
var liveRequeryCount=window.__sceneCommands.length;
viewLiveRefresh.focus();viewLiveRefresh.click();
sendFixture({type:'live-loading'});
sendFixture({type:'live-failed'});
scenePass=scenePass&&document.activeElement===viewLiveGroup&&!viewLiveRefresh.disabled&&
 window.__sceneCommands.length===liveRequeryCount+1&&window.__sceneCommands.at(-1)==='live-refresh'&&
 getComputedStyle(document.querySelector('#liveBans')).display==='none';
sendFixture('home');
var checks=[pass,scenePass,keysPass,automationPass,historyPass,recommendationPass,guidePass,chatPass,socialPass,roomPass,rewardPass,startupPass,indexPass,profileEditorPass,reopenPass,sidebarPass];
checks.push(announcementPass,onlineLifecyclePass,onlineExpiryPass,onlineFocusPass);
pass=checks.every(Boolean);
checks.forEach(function(ok,i){
 var mark=document.createElement('span');
 mark.style.cssText='position:fixed;left:'+((i+1)*16)+'px;top:0;width:12px;height:12px;z-index:2147483647;background:'+(ok?'#00ff00':'#ff0000');
 document.body.appendChild(mark);
});
var marker=document.createElement('span');
marker.style.cssText='position:fixed;left:0;top:0;width:12px;height:12px;z-index:2147483647;background:'+
 (pass?'#00ff00':'#ff0000');
document.body.appendChild(marker);
</script>
'@
$skins=@(
  @{ Id='cloud-light'; Light='true'; Background='#F4F7FD'; Surface='#FFFFFF'; Raised='#EBF2FF'; Text='#1A2743'; Muted='#667797'; Accent='#4E7EFF'; Border='#D3DCEE' },
  @{ Id='obsidian-gold'; Light='false'; Background='#090A0A'; Surface='#181816'; Raised='#231F18'; Text='#F8DEA1'; Muted='#B09B6F'; Accent='#CC9636'; Border='#B18132' }
)
foreach ($skin in $skins) {
  $probe=$skinProbe.Replace('SKIN',$skin.Id).Replace('ISLIGHT',$skin.Light)
  foreach ($field in @('Background','Surface','Raised','Text','Muted','Accent','Border')) {
    $probe=$probe.Replace($field.ToUpperInvariant(),[string]$skin[$field])
  }
  $instrumented=$source.Replace('function parseRandomFile(name,bytes){','window.parseRandomFile=parseRandomFile; function parseRandomFile(name,bytes){')
  $page=$instrumented.Replace('<script>', $skinMock + '<script>').Replace('</body>', $probe + '</body>')
  $htmlPath=Join-Path $target.FullName "skin-$($skin.Id).html"
  $imagePath=Join-Path $target.FullName "skin-$($skin.Id).png"
  Set-Content -LiteralPath $htmlPath -Value $page -Encoding utf8 -NoNewline
  $uri=([System.Uri]::new($htmlPath)).AbsoluteUri
  $profile=Join-Path $env:RUNNER_TEMP "ggman-skin-$($skin.Id)"
  Clear-VisualPng $imagePath
  & $edge '--headless=new' '--disable-gpu' '--no-first-run' '--no-default-browser-check' '--hide-scrollbars' "--user-data-dir=$profile" "--screenshot=$imagePath" '--window-size=420,400' $uri
  Wait-VisualPng $imagePath "Skin ($($skin.Id))"
  $bitmap=[System.Drawing.Bitmap]::FromFile($imagePath)
  try{
    $marker=$bitmap.GetPixel(4,4)
    if($marker.G -lt 180 -or $marker.R -gt 140){
      $checks=@('skin','scene','hotkeys','automation','history','recommendation','guide','chat','social','room','rewards','startup','index','advanced-selection','companion-reopen','sidebar')
      $checks+='announcement'
      $checks+='online-lifecycle'
      $checks+='online-expiry'
      $checks+='online-focus'
      $failed=@(for($i=0;$i -lt $checks.Length;$i++){
        $pixel=$bitmap.GetPixel((($i+1)*16)+4,4)
        if($pixel.G -lt 180 -or $pixel.R -gt 140){$checks[$i]}
      })
      throw "Unified browser fixture failed: $($skin.Id); checks: $($failed -join ', ')"
    }
  }finally{$bitmap.Dispose()}
  Write-Host "GGman skin rendered with simulated bridge: $($skin.Id)"
}

exit 0
