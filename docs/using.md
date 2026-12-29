# Using the app

The **Guides** page of the app shows the first steps and most functions on its real pages. This is what is good to know besides.

## Wireless

- **Virtual wired DualSense** (experimental), "DualSense (USB)" on the Emulation page: games see a cable while the controller is on Bluetooth, so adaptive triggers and Haptics work in games that want a cable. Windows gets its speaker and microphone as sound devices. If the PC goes silent, choose the previous output in the sound settings of Windows.
- **Sound** (experimental): over Bluetooth Windows cannot send sound to the controller, so the app does it, to the speaker or to headphones plugged into it.

The phone as a remote has [a part of its own](#android-app).

## Diagnostics

- **Tester**: leads through buttons, sticks, triggers, touchpad, gyroscope, rumble, sound and connection. The free view shows everything at once. The report is a picture without serial numbers, for example for a buyer. The full one also tells how many times every button has been pressed in its life.
- **Condition**: how long the battery lasts, how the sticks have changed over the weeks, and what the controller counts itself: time in use, presses, charges.

## Customisation

- **Lighting**: 19 effects, others while charging. Some react to buttons or tilt, some follow the music or the colours of the screen.
- **Paint shop**: 16 ready colours for the 3D model, or your own for every part. By default the app takes the colour of your controller.
- **Adaptive triggers**: a preset for a kind of game, or a resistance of your own. They work while an emulation is on. With the virtual wired DualSense the game can take them over. A graph shows the force along the travel of the trigger and how far it is pressed.
- **Calibration**: sticks, triggers and gyroscope, with dead zones and response curves. It is kept on the PC and corrects what the emulation gives to games. The sticks can also be calibrated [inside the controller](#calibration-inside-the-controller).

## In games

- **Emulation** of Xbox 360, Xbox Series and DualShock 4: other buttons, turbo, keys and mouse, the gyroscope and the touchpad as a mouse or a stick. On Windows it needs [drivers](#drivers).
- **Xbox Series** (experimental, Windows only): when a game vibrates the triggers of the Xbox controller, L2 and R2 push against your finger. Pressing the touchpad is the Share button.
- **Triggers that answer the vibration**: with the emulation of an Xbox controller or DualShock 4, R2, L2 or both push against your finger or shake whenever the game vibrates. Off by default.
- **Haptics from the game's sound** (experimental): shots, impacts and explosions become fine vibration, also without an emulation. The app hears only the program whose window is in front and cannot tell a shot from a drum, so lower **Sensitivity** if you feel too much. Leave it off in games with Haptics of their own. With a cable the controller also has to be a sound device with four channels, and its volume there changes the strength. Many newer Linux systems do not offer that, use Bluetooth there.
- **Game profiles**: lighting, emulation, buttons, sticks and touchpad that turn on together with a game. They can be saved to a file and given to somebody else.
- **PS shortcuts**: hold PS and press another button to change the volume, switch a profile and more.
- **Touchpad as a mouse**, like the trackpad of a laptop. Off by default.

## The app itself

- **Home**: the controller itself is the menu. Click a stick for the calibration, the light bar for the lighting, the speaker for the sound.
- **With the controller**: the D-pad moves, cross chooses, circle goes back, L1 and R1 change the page. In the tester hold circle for a second to leave.
- **Notifications** about the connection, the battery, games, phones and the microphone. You choose which, in what corner and with which sound.
- **Simple mode** for weak computers, and **demo controllers** to look around without a real one. Both are in the settings.

A controller on both cable and Bluetooth uses the cable. One on Bluetooth that nobody touches is turned off after 15 minutes, the settings change that.

## Drivers

Only emulation on Windows needs them. The Emulation page installs and removes them: it downloads the official installer, checks its hash and starts it. The version from the Microsoft Store does not: a choice that needs a driver names it there and stays inactive until you have installed it yourself.

The app does not touch games: it reads and changes nothing in their memory. Still, the anti-cheat of an online game may refuse a virtual controller, and turbo or keys on the controller may be against the rules of the game. Check them first, or leave the emulation off there.

- [USBip](https://github.com/vadimgrn/usbip-win2/releases) 0.9.8.1 makes the virtual controller. While it is installed, all USB devices disconnect for a short time, so finish copying files and calls first. Blue screens have been reported with this version, the confirmed cause is in a mode that the app does not use.
- [HidHide](https://github.com/nefarius/HidHide/releases) hides the real controller, so that a game does not see two. Always use it with the virtual wired DualSense, and turn it on before you start Steam and the game. After you have removed it, it keeps running until you restart the computer. If a controller stays invisible to games after you have removed the app from the Microsoft Store, remove it from the list in **HidHide Configuration Client**.

## Calibration inside the controller

> **At your own risk.** It writes to the controller through undocumented commands. A failure can ruin the calibration or the controller.

It is meant for sticks that were replaced, and needs a cable. Open **Calibration → In the controller** and calibrate the centre, then the range. The app makes a backup before each step. Check the sticks: until you click **Save permanently**, the new calibration lasts only until the controller restarts.

## OBS overlay

Open **OBS overlay**, turn it on and paste the address into a **Browser** source in OBS. If OBS was started first, refresh the page in the properties of the source. Only this computer can open the address (TCP port 47621). If another program uses this port, choose another one there and paste the new address into OBS.

Some games send vibration to the DualSense as sound, and OBS or Discord record it together with the game. On Windows, turn on **Keep vibration out of the stream** on the same page. It mutes both programs on the controller only, you still hear and feel everything.

## Android app

The phone changes lighting, buttons, triggers, sound and profiles, tests and calibrates the controller, shows its battery and tells when it is low. The controller stays connected to the PC.

On the PC open **Phone**. **Download to the phone** shows a code that leads to the app. Then turn on **Allow control from a phone**, press **Connect a phone** and scan the QR code with the phone. Both have to be in the same network. If Windows asks about network access, allow it for private networks.

The connection is encrypted and works only in the home network (TCP and UDP port 47620, the TCP one can be changed). A phone stays on the list until you press **Forget**.

## Linux app

It has the same pages. It is new: with a real controller it was tried on one computer so far. It needs a 64-bit PC with glibc 2.38 or newer, such as Ubuntu 24.04 and Debian 13.

- The **.deb** is installed with `sudo apt install ./dualsmith_<version>_amd64.deb` and removed with `sudo apt purge dualsmith`.
- The **AppImage** is the whole app in one file: allow it to run and open it. Without `fusermount3` start it with `--appimage-extract-and-run`. When you delete it, the rules of **Allow access** stay: `70-dualsmith.rules` and `71-dualsmith-usb.rules` in `/etc/udev/rules.d` and `/etc/modules-load.d/dualsmith.conf`.

**Allow access** at the top of the window asks for the password once and installs rules for the controller. No other drivers are needed.

What differs from Windows:

- The real controller cannot be hidden completely: Steam still sees it.
- Acrylic and Mica need KDE. Without a tray, as in plain GNOME, closing the window ends the app.
- On Wayland the system asks for a permission before the light can follow the colours of the screen.

### Microphone over Bluetooth on Linux

**Use a cable or another microphone for now.** Over Bluetooth the microphone of the controller, also of a headset plugged into it, is silent most of the time or sounds choppy. The speaker and the headphones are fine.

The reason is a bug in `hid-playstation`, the controller driver of the Linux kernel: it takes the sound of the microphone for button presses, also of the Mute button. No app can prevent that. While the microphone is on, Dualsmith keeps the input for itself, so the false presses do no harm, but other programs do not see the real ones either.

[A fix](https://lore.kernel.org/all/SY8PR01MB9299DCC08E94B1569D076B62D1432@SY8PR01MB9299.ausprd01.prod.outlook.com/) has been sent to the kernel developers. We have tested it, and the microphone works with it. Once a kernel has it, this page and the app name its version instead.

## Updates

The app asks GitHub for new versions every day, week or month, or never, as you choose in the settings. **What's new** shows the changes in every version since yours. Nothing is installed until you press **Update now**. On Windows and Android the app then checks the signature and installs the new version, on Windows without any window. On Linux and for the copy from the zip the app opens the download page. The version from the Microsoft Store asks the Store for new versions and installs them through it. The Store may also do that by itself, as its settings say.

## Settings and logs

Everything is in `%LocalAppData%\Dualsmith`, on Linux in `~/.local/share/Dualsmith`:

- `settings.json`, `controllers` with a file for every controller, and `state.json` with what the app remembers by itself
- `colors.json` and `icons`: your own colours and pictures
- `calibration-backups`: copies of the calibration, made by you and before every change
- `settings-before.json`: the settings before you loaded others or reset the app
- `history.json`: how the battery and the sticks have changed
- `phones.json` and `remote.pfx`: the connected phones and the key of this computer
- `Pictures of colors`: small pictures of the controller, the app draws them again when they are gone
- `errors.log` and `events.log`: what **Report a problem** in the settings shows, never bigger than 300 KB together

A damaged file takes nothing else with it, the app keeps a copy that ends with `.broken`.
