# User-facing text must use translation keys only, including English. Edit language resources first.
param([Parameter(Mandatory=$true)][string]$Executable)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase,System.Windows.Forms
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Executable).Path)
$type=$assembly.GetType('Yak',$true)
$flags=[Reflection.BindingFlags]'Instance,NonPublic'
$window=[Activator]::CreateInstance($type,$true)
$tray=$type.GetField('tray',$flags).GetValue($window)
try {
    # The window is never shown. Exercise the real terminal handler off screen.
    $tray.Visible=$false
    $pending=$type.GetField('pendingText',$flags)
    $finish=$type.GetMethod('Finish',$flags)
    $mood=$type.GetNestedType('Mood',[Reflection.BindingFlags]::NonPublic)
    foreach($name in @('Halt','Sigh')) {
        $block=[System.Windows.Controls.TextBlock]::new()
        $block.Text='pending'
        $pending.SetValue($window,$block)
        $message='Verified terminal status'
        $finish.Invoke($window,@([Enum]::Parse($mood,$name),$message)) | Out-Null
        if($block.Text -ne $message -or $null -ne $pending.GetValue($window)) {
            throw "Terminal status was not preserved for $name"
        }
    }
    Write-Output 'Reporting boundary passed for Halt and Sigh.'
} finally {
    $tray.Dispose()
    $type.GetField('clock',$flags).GetValue($window).Stop()
}
