# SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
# SPDX-License-Identifier: GPL-3.0-only

<#
.SYNOPSIS
Photographs the pages of the Windows app for the screenshots of Microsoft Store, into the folder "windows".

.DESCRIPTION
Starts the app as it is in the Store, with made-up settings and a demo controller. Your settings and controllers are
not used. The window is open for about a minute, leave it alone. The display scale of Windows has to be 100%.
Afterwards run make.ps1, it adds the titles.

.EXAMPLE
dotnet publish src\Dualsmith.Windows\Dualsmith.Windows.csproj -c Release -p:Platform=x64
design\store\windows.ps1
#>
param([string]$App = "$PSScriptRoot\..\..\out\app\windows\Dualsmith.exe")

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type -Namespace Native -Name Window -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr window, IntPtr target, uint flags);
[DllImport("user32.dll")] public static extern bool SetWindowPos(
    IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr window, int command);
[DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr window);
'@

$settings = @'
{
  "Language": "en", "Theme": "Dark", "Backdrop": "acrylic", "AcrylicClarity": 0.5, "Snow": false,
  "NotifyConnection": false, "NotifyBattery": false, "NotifyGames": false, "NotifySound": false,
  "PadSkin": "auto", "CloseToTray": false, "DemoPads": -1,
  "OwnDemoPads": [{ "Color": "01", "Battery": 85, "IsCharging": false, "IsBluetooth": true }],
  "OwnSkins": [{
    "Id": "own-1", "Name": "Midnight Run", "Finish": "Matte",
    "Shell": 3487291, "Second": 3487291, "Center": 1907998, "Keys": 1052691, "Ink": 15000808
  }],
  "Profiles": {
    "02:DE:50:00:00:01": {
      "Skin": "own-1",
      "Lighting": { "Mode": "Static", "Color": { "R": 0, "G": 80, "B": 255 } },
      "Emulation": {
        "HapticsFromSound": true, "AnsweringTriggers": "Right",
        "LeftTriggerEffect": { "Type": "SlopeFeedback", "Start": 1, "End": 8, "Strength": 2, "StrengthEnd": 8 },
        "RightTriggerEffect": { "Type": "Weapon", "Start": 2, "End": 6, "Strength": 7 }
      },
      "Games": [
        {
          "Id": "a", "Name": "Night Rally", "Programs": ["rally.exe"], "Icon": "E804",
          "Settings": { "Lighting": { "Mode": "Ocean" } }
        },
        { "Id": "b", "Name": "Sky Patrol", "Programs": ["patrol.exe"], "Icon": "E709" },
        { "Id": "c", "Name": "Lost Valley", "Programs": ["valley.exe"], "Icon": "E805" },
        { "Id": "d", "Name": "Couch co-op", "Icon": "E734" }
      ]
    }
  }
}
'@

# The window belongs to a second process, which the first one starts.
function Get-WindowProcess {
    Get-CimInstance Win32_Process -Filter "ParentProcessId=$($process.Id) and Name='Dualsmith.exe'" |
        ForEach-Object { Get-Process -Id $_.ProcessId } |
        Select-Object -First 1
}

# The process has more windows than this one, such as the popup of the tray.
function Wait-Window {
    foreach ($attempt in 1..50) {
        Start-Sleep -Milliseconds 300
        $owner = Get-WindowProcess
        if (-not $owner) { continue }

        $own = New-Object Windows.Automation.PropertyCondition(
            [Windows.Automation.AutomationElement]::ProcessIdProperty, $owner.Id)
        $found = [Windows.Automation.AutomationElement]::RootElement.FindAll('Children', $own) |
            Where-Object { $_.Current.Name -eq 'Dualsmith' -and $_.Current.ClassName -like 'WinUIDesktop*' } |
            Select-Object -First 1
        if ($found) { return $found }
    }
    throw 'The window of the app did not open'
}

# Selects a page, a tab or an entry of a list. Entries may have more text after their name.
function Select-Item([string]$name) {
    $selectable = New-Object Windows.Automation.PropertyCondition(
        [Windows.Automation.AutomationElement]::IsSelectionItemPatternAvailableProperty, $true)
    $item = $root.FindAll('Descendants', $selectable) |
        Where-Object { $_.Current.Name -like "$name*" } |
        Select-Object -First 1
    if (-not $item) { throw "There is no '$name' in the window" }

    $item.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    # Pages slide in, and the 3D model takes a moment.
    Start-Sleep 3
}

function Save-Window([string]$name) {
    $size = $root.Current.BoundingRectangle
    $picture = New-Object Drawing.Bitmap ([int]$size.Width), ([int]$size.Height)
    $graphics = [Drawing.Graphics]::FromImage($picture)
    $target = $graphics.GetHdc()
    # 2 includes what the graphics card draws.
    [Native.Window]::PrintWindow($window, $target, 2) | Out-Null
    $graphics.ReleaseHdc($target)

    # Without the invisible border that Windows adds for resizing.
    $visible = New-Object Drawing.Rectangle 8, 1, ($picture.Width - 16), ($picture.Height - 9)
    $result = $picture.Clone($visible, $picture.PixelFormat)
    $result.Save("$PSScriptRoot\windows\$name.png")

    foreach ($used in $result, $graphics, $picture) { $used.Dispose() }
    "windows\$name.png"
}

$App = (Resolve-Path $App).Path
$data = Join-Path ([IO.Path]::GetTempPath()) "dualsmith-screenshots-$PID"
New-Item -ItemType Directory $data | Out-Null
[IO.File]::WriteAllText("$data\settings.json", $settings)

$env:DUALSMITH_DATA = $data
$env:DUALSMITH_DEMO_ONLY = '1'
$env:DUALSMITH_STORE = '1'
$process = Start-Process $App -PassThru
try {
    $root = Wait-Window
    $window = [IntPtr]$root.Current.NativeWindowHandle
    if ([Native.Window]::GetDpiForWindow($window) -ne 96) { throw 'Set the display scale of Windows to 100%' }

    # Minimise and show without activating: in an active window WinUI may draw a frame around the selected item.
    [Native.Window]::ShowWindow($window, 6) | Out-Null
    [Native.Window]::ShowWindow($window, 4) | Out-Null
    # 1450 x 840 without the border. 0x16: do not move, reorder or activate the window.
    [Native.Window]::SetWindowPos($window, [IntPtr]::Zero, 0, 0, 1466, 849, 0x16) | Out-Null
    Start-Sleep 5

    Save-Window 'home'
    Select-Item 'Paint shop'
    Save-Window 'paint'
    Select-Item 'Lighting and charging'
    Save-Window 'lighting'
    Select-Item 'Game profiles'
    Select-Item 'Night Rally'
    Save-Window 'games'
    Select-Item 'Tester'
    Select-Item 'Free view'
    Save-Window 'tester'
    Select-Item 'Sound'
    Save-Window 'sound'
    Select-Item 'Emulation'
    Select-Item 'Effects from the game'
    Save-Window 'haptics'
    Select-Item 'Adaptive triggers'
    Save-Window 'triggers'
}
finally {
    foreach ($started in (Get-WindowProcess), $process) {
        if ($started -and -not $started.HasExited) {
            Stop-Process -Id $started.Id
            $started.WaitForExit()
        }
    }
    'DATA', 'DEMO_ONLY', 'STORE' | ForEach-Object { Remove-Item "env:DUALSMITH_$_" }
    Remove-Item $data -Recurse
}
