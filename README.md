# Interaction SDK Physical Interactions

Interaction SDK Physical Interactions (preview) adds cross-platform physics hand interactions to Interaction SDK, supported by a revised core interactor and interactable architecture and new editor tooling.

> [!NOTE]
> This is a preview. The package version is 0.0.1.

## What is Physical Interactions?

In Interaction SDK Essentials, your hands are kinematic "ghosts" that pass through the environment, and you author each object's interactions yourself. With Physical Interactions, your hands interact with the world by default, in a realistic and predictable way: they push, lift, and press physical objects.

When you need finer control, you can still use kinematic interactions such as poke, ray, and grab. These interactions hand off smoothly with the hand physics simulation. While a near interaction poses the hand, the physics hand stops being driven and stops colliding, and the visible hand switches to the kinematic hand.

![Physical Interactions GIF](./Media/PIGif.gif "Physical Interactions")

## New interaction architecture

Physical Interactions is built on Interaction SDK Essentials and shares many of its conventions and primitives. However, the Physical Interactions features required several core architecture improvements, so many Essentials components don't work with the new architecture.

The largest change is that there's only one `Interactable` component, and every interactor connects to it. Essentials, by contrast, requires a separate interactable component for each interactor type. Together with a simplified editor, the single `Interactable` component streamlines interaction authoring and makes interaction behavior easier to modify.

![Interactable Editor GIF](./Media/EditorGif.gif "Interactable Editor")

### New interaction rig

Physical Interactions has its own interaction rig, `UnityXRCameraRig.prefab`, which contains a new set of interactors and the physics hand components. The Essentials rig isn't compatible with the new `Interactable` component, so you must use this rig.

### Updated interactions

The rig contains these interactors, each revised for the new architecture:

- Ray
- Grab, including near, distance, and gaze grab
- Gaze pointing
- Poke

These Essentials features haven't been revised for the new architecture, but they're supported through adapter components, so you can use them with the rig:

- Hand pose detection
- Locomotion
- Pointables, such as `Grabbable` and `PointableCanvas`

Other Essentials features might also work through these adapters, but they aren't supported.

## Requirements

The table lists the versions this project uses, not stated minimums. The package doesn't depend on Meta XR Core SDK.

| Item | Version this project uses |
| --- | --- |
| Unity Editor | 6000.3.24f1 |
| Interaction SDK Essentials (`com.meta.xr.sdk.interaction`) | 210.0.0 |
| Unity XR Hands (`com.unity.xr.hands`) | 1.7.2 |
| Unity OpenXR (`com.unity.xr.openxr`) | 1.17.1 |
| Unity Input System (`com.unity.inputsystem`) | 1.20.0 |
| Universal Render Pipeline (`com.unity.render-pipelines.universal`) | 17.3.0 |

## Using this package

This repository is a Unity project that contains an embedded package, **Meta XR Interaction SDK Physical Interactions** (`com.meta.xr.sdk.interaction.physical`), in `Packages/com.meta.xr.sdk.interaction.physical`. The package supplements Interaction SDK Essentials: it adds new architecture components and physics interactions.

We recommend that you clone the entire Unity project and reference the package locally from your clone. That way, you can pull improvements and fixes as they're released.

### Try the sample scene

1. Clone this repository.
1. Open the project in Unity. The project uses Unity 6000.3.24f1.
1. In the **Project** window, open `Packages/Meta XR Interaction SDK Physical Interactions/Samples/ExampleScenes/ComprehensivePhysicalInteractions.unity`.

### Use the package in your own project

1. Install the packages listed in [Requirements](#requirements). The package doesn't declare Unity XR Hands or Universal Render Pipeline as dependencies, so install those yourself.
1. In **Package Manager**, select **+** > **Install package from disk**, and then select `Packages/com.meta.xr.sdk.interaction.physical/package.json` in your clone.
1. In **Project Settings** > **XR Plug-in Management**, select the **OpenXR** loader, and enable the same OpenXR features and interaction profiles that this project enables.

## Licenses

The [OCULUS SDK LICENSE](./LICENSE) applies to the majority of the project, however files from [Text Mesh Pro](https://unity.com/legal/licenses/unity-companion-license) are licensed under their respective licensing terms.
