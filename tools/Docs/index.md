---
title: The code of Dualsmith
_layout: landing
---

<div class="text-center py-4">
  <img src="top.webp" alt="Dualsmith" class="img-fluid rounded-3 mb-4" style="max-height: 320px">
  <h1>The code of Dualsmith</h1>
  <p class="lead">API reference and guides.</p>
  <p>
    <a class="btn btn-primary" href="guide/developing.html">Build it</a>
    <a class="btn btn-outline-primary" href="guide/developing.html#the-code">What each folder is for</a>
  </p>
</div>

## Four parts

<div class="row row-cols-1 row-cols-md-2 row-cols-xl-4 g-3 mb-5">
  <div class="col"><a class="card h-100 text-decoration-none" href="core/Dualsmith.Core.html"><div class="card-body">
    <h3 class="card-title h5"><i class="bi bi-cpu"></i> Core</h3>
    <p class="card-text text-body-secondary">Talks to the controller, calibrates, lights, emulates. Shared by all, knows no system and no window.</p>
  </div></a></div>
  <div class="col"><a class="card h-100 text-decoration-none" href="windows/Dualsmith.html"><div class="card-body">
    <h3 class="card-title h5"><i class="bi bi-windows"></i> Windows</h3>
    <p class="card-text text-body-secondary">Pages in WinUI 3, the tray, the drivers and the sound of Windows.</p>
  </div></a></div>
  <div class="col"><a class="card h-100 text-decoration-none" href="linux/Dualsmith.html"><div class="card-body">
    <h3 class="card-title h5"><i class="bi bi-terminal"></i> Linux</h3>
    <p class="card-text text-body-secondary">The same pages shown by Uno Platform, on top of hidraw, uinput, uhid and PipeWire.</p>
  </div></a></div>
  <div class="col"><a class="card h-100 text-decoration-none" href="android/Dualsmith.Droid.html"><div class="card-body">
    <h3 class="card-title h5"><i class="bi bi-phone"></i> Phone</h3>
    <p class="card-text text-body-secondary">A remote for the PC app. It never talks to the controller itself.</p>
  </div></a></div>
</div>

## How it works together

```mermaid
flowchart LR
  pad([DualSense]) <--> device[DualSenseDevice]
  device <--> context[DeviceContext<br>one for every controller]
  context --> game[Emulation<br>for games]
  context --> light[Light, sound<br>and triggers]
  context --> overlay[Overlay<br>for OBS]
  context <--> pages[View models<br>and pages]
  context <--> phone[Server<br>for the phone]
```

<xref:Dualsmith.Core.DeviceManager> finds a controller and opens it as a <xref:Dualsmith.Core.DualSense.DualSenseDevice>. That one reads an <xref:Dualsmith.Core.DualSense.InputState> with every report and sends an <xref:Dualsmith.Core.DualSense.OutputState> back. Everything else that belongs to this controller hangs on its <xref:Dualsmith.Core.DeviceContext>: the profile, the effects, the emulation, the sound.

## Where to begin

| You want to change | Look at |
| --- | --- |
| an effect of the light | <xref:Dualsmith.Core.Effects.LightEffects>, <xref:Dualsmith.Core.Effects.LightingLayer> |
| what games get | <xref:Dualsmith.Core.Emulation.InputMapper>, <xref:Dualsmith.Core.Emulation.IVirtualPadBackend> |
| the calibration of the sticks | <xref:Dualsmith.Core.Calibration.SoftwareCalibration> on the PC, <xref:Dualsmith.Core.Calibration.HardwareCalibration> in the controller |
| sound and haptics over Bluetooth | <xref:Dualsmith.Core.Audio.BluetoothSound> |
| what a combination with PS does | <xref:Dualsmith.Core.Emulation.PadShortcuts> |
| a setting | <xref:Dualsmith.Core.Settings.DeviceProfile> for one controller, <xref:Dualsmith.Core.Settings.AppSettings> for the app |
| what the phone can do | <xref:Dualsmith.Core.Remote.RemotePads>, <xref:Dualsmith.Core.Remote.RemoteClient> |
| the overlay for OBS | <xref:Dualsmith.Core.Overlay.OverlayServer> |
| something that Windows and Linux do differently | <xref:Dualsmith.Core.IPlatform> |

## A page and its settings

1. A page in `Views` is only XAML. It shows a view model from `ViewModels`.
2. One setting in it is a <xref:Dualsmith.ViewModels.Setting`1>: the control reads and changes it, the view model saves it.
3. View models know no WinUI. So the tests cover them, and the phone shows the same.

What moves with the controller, such as sticks and the 3D model, is drawn directly in every frame and not through a view model.
