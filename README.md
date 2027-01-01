# Screen Space Volumetric Light Scattering

**English** · [Русский](README.ru.md)

SSVLS is a volumetric light scattering effect for Unity HDRP. It adds a soft halo around light beams, with controls for intensity, spread, tint, and distance.

The effect uses HDRP’s existing volumetric lighting and preserves the original beam core as the halo expands. It runs as a custom post-process and does not require Path Tracing.

## Comparison

SSVLS OFF on the left, SSVLS ON on the right.

![SSVLS OFF / SSVLS ON — view 1](assets/ssvls-01-off-on.png)

![SSVLS OFF / SSVLS ON — view 2](assets/ssvls-02-off-on.png)

![SSVLS OFF / SSVLS ON](assets/ssvls-03-off-on.png)

## Features

- Adjustable scattering intensity, radius, and color.
- Beam core preservation when increasing Spread.
- Depth checks to reduce scattering across visible obstacles.
- Start and end distances for the processed volumetric segment.
- Replacement and additive compositing through Redistribution.
- Full, Half, and Quarter working resolutions, with a buffer size limit.
- Source lighting, scattered lighting, and difference previews.
- Volume Profile controls and Scene View preview.

## Requirements

Tested with **Unity 6000.7.1f1**, **HDRP 17.7.0**, and **DirectX 12**.

The scene needs Volumetric Fog, lights with a nonzero volumetric contribution, and camera Frame Settings that allow Volumetrics and Custom Post-process. The GPU must support the effect’s shader and RGBA16F render targets, sampling, and filtering.

Other Unity versions, graphics APIs, and XR configurations have not been verified.

## Development status

The current source files are available in [SSVLS](SSVLS). The distribution ZIP has not been reimported into a clean Unity project. Area Light volumetric support is still in development.

## Setup

1. [Download SSVLS (ZIP)](https://github.com/Nikki-Jam/Screen-Space-Volumetric-Light-Scattering-for-Unity/raw/refs/heads/main/Downloads/SSVLS-1.0.0.zip), extract it, and copy its `Assets` folder into your Unity project root. Alternatively, copy the repository’s `SSVLS` folder and `SSVLS.meta` into your project’s `Assets` directory. Wait for compilation to finish.
2. Select a **Volume** with an assigned Volume Profile. Click **Add Override → Nikki Jam → Screen Space Volumetric Light Scattering**.
3. Click **Register in HDRP** if the Inspector reports that registration is missing. The effect belongs in **Before Post Process**.
4. Enable Volumetric Fog and check the camera’s effective Frame Settings.
5. Enable the **Intensity** override and set it to `1`.

Start with a small Spread value and adjust it after setting up the source lighting. To check what HDRP is providing to the effect, select **Volumetric Light** in the preview settings.

## Settings

### Light

| Setting | Description |
| --- | --- |
| **Intensity** | Effect strength. Zero disables processing; values above one boost the scattered layer. |
| **Spread** | Halo radius in full-resolution camera pixels. Zero bypasses the effect in Final view. |
| **Redistribution** | How much of the original volumetric segment is removed before adding the processed result. Use `1` for replacement or `0` for additive compositing. |
| **Tint** | Color multiplier for the scattered light. |
| **Start Distance** | Excludes lighting between the camera and this distance, in meters. |
| **Max Distance** | Far limit of the sampled lighting, also constrained by scene depth and HDRP’s volumetric buffer range. |
| **Affect Sky** | Includes volumetric light in front of sky pixels. The sky color itself is not a light source for the effect. |

### Occlusion

| Setting | Description |
| --- | --- |
| **Shadow Preservation** | Reduces halo transfer across foreground blockers visible in camera depth. |
| **Depth Tolerance** | Depth difference allowed during filtering. Lower values reject transfer between surfaces more strictly. |
| **Obstacle Checks** | Adds depth checks along sample paths to reduce leakage through visible obstacles. |

### Quality and preview

| Setting | Description |
| --- | --- |
| **Resolution** | Full, Half, or Quarter working resolution. |
| **Samples** | Controls circular sampling density together with Iterations. |
| **Iterations** | Adds sampling refinement rather than repeated blurring of the beam core. |
| **Max Buffer Size** | Maximum width or height of the working buffers. |
| **Debug View** | Final, Volumetric Light, Scattered Light, or Difference. |
| **Show In Scene View** | Enables the effect in Scene View. |

The **GPU Information** foldout displays the active GPU, graphics API, and RGBA16F support using Unity’s `SystemInfo`. Quality settings are selected manually.

## Performance

SSVLS uses two temporary RGBA16F buffers. The standard path consists of circular scattering, two smoothing passes, and compositing. Samples and Iterations select between 32 and 96 circular samples per working pixel.

Start with Half Resolution and the default buffer size limit, then increase quality as needed. Higher working resolutions and more samples increase GPU cost. Performance depends on the target hardware and output resolution; cross-hardware benchmarks are not available yet.

## Limitations

SSVLS is an artistic effect. Preserving the beam core while expanding its halo can increase overall brightness, including with Redistribution set to `1`.

Additional occlusion checks use camera depth. Hidden geometry, thin obstacles, and transparent objects without depth writes can allow light leakage. Large radii at low quality settings may reveal sampling artifacts.

The effect processes lighting already present in HDRP’s volumetric buffer. Separate support for Area Light volumetrics without Path Tracing is not implemented in this version.

The implementation reads HDRP’s internal `_VBufferLighting` buffer. Check compatibility after upgrading HDRP.

## Reporting issues

Include your Unity and HDRP versions, GPU, graphics API, output resolution, effect settings, and reproduction steps. For visual issues, screenshots of **Final**, **Volumetric Light**, and **Scattered Light** from the same camera position help identify the cause.

---

NIKKI JAM · Version 1.0
