# Screen Space Volumetric Light Scattering

**1.0 — Initial release / начальный выпуск.**

Unity HDRP custom post-process by Nikki Jam. Path Tracing is not required.

## Release

[Release notes](https://github.com/Nikki-Jam/Screen-Space-Volumetric-Light-Scattering-for-Unity/releases/tag/v1.0.0) · [Download ZIP](https://github.com/Nikki-Jam/Screen-Space-Volumetric-Light-Scattering-for-Unity/releases/download/v1.0.0/SSVLS-1.0.0.zip)

## Installation

In Unity, open Window → Package Management → Package Manager, choose + → Install package from git URL… and enter:

```text
https://github.com/Nikki-Jam/Screen-Space-Volumetric-Light-Scattering-for-Unity.git?path=/SSVLS#v1.0.0
```

Alternatively, extract the release ZIP and copy SSVLS and SSVLS.meta into your project's Assets directory. Use one installation method.

## Setup

1. Wait for compilation, select a Volume with an assigned Volume Profile, then choose Add Override → Nikki Jam → Screen Space Volumetric Light Scattering.
2. Click Register in HDRP if needed. The effect runs Before Post Process.
3. Enable Volumetric Fog and allow Volumetrics and Custom Post-process in the camera's effective Frame Settings.
4. Enable the Intensity override and set it to 1.

Developed with Unity 6000.7.1f1 and HDRP 17.7.0. Package Manager installation and release ZIP import into a clean project have not been verified. Other versions and XR have not been verified.

[English documentation](https://github.com/Nikki-Jam/Screen-Space-Volumetric-Light-Scattering-for-Unity#readme) · [Документация на русском](https://github.com/Nikki-Jam/Screen-Space-Volumetric-Light-Scattering-for-Unity/blob/main/README.ru.md)

License: GPL-3.0. See LICENSE.md.
