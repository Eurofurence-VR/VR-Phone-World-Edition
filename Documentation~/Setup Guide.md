# Setting up the VR Phone in a world

The VR Phone is a telephone in a VRChat world that makes real calls over a SIP phone system. This guide places it on a desk, tests it in the editor and connects it to the phone system.

![The demo scene in play mode](images/phone-scene-side.png)

**In a hurry?** The finished result comes with the package. Do step 1, then open **Window > Package Manager > VR Phone World Edition > Samples** and click **Import**. Unity puts the scene into `Assets/Samples/VR Phone World Edition`. Open it, select the object **VR Phone** and continue with [step 3](#3-bake-the-controller).

**How it fits together:** one VRChat account is the phone. On its PC run VRChat, UdonMQTT-Bridge (world and MQTT) and UdonMQTT-VRPhone (MQTT and phone system). Everybody else just uses the phone in the world.

**You need**

- a world with a working UdonMQTT Manager: do steps 1 to 3 of [Setting up UdonMQTT](https://github.com/Eurofurence-VR/UdonMQTT/blob/main/Documentation~/Setup%20Guide.md) first
- a SIP account, for example an extension of a FreePBX or Asterisk
- two virtual audio cables on the phone PC, for example VB-Cable A and B

## 1. Install the package

Add **VR Phone World Edition** to the project in VCC, from the same listing as UdonMQTT. OTT UI Builder and ScribanGen come with it.

Then choose **Window > TextMeshPro > Import TMP Essential Resources** and click **Import**. This is needed once in every project; skip it if you did it for UdonMQTT.

## 2. Place the phone

Open **Packages > VR Phone World Edition > Prefabs** and drag **video-phone-public low poly** into the scene.

![The prefab in the Project window](images/phone-folder.png)

Its child **Udon** shows a missing script (1). That is normal: the package leaves the phone's controller out, and you create it in step 3.

<img src="images/phone-controller-missing.png" width="480" alt="The controller is missing at first">

Select the phone itself and fill in the **Canvas Builder**:

<img src="images/phone-builder.png" width="480" alt="Canvas Builder of the phone">

| | Field | What to enter |
|---|---|---|
| 1 | Mqtt Manager | The UdonMQTT Manager of the scene. |
| 2 | Connection Id, Mqtt Topic Prefix | Nothing: `-1` and an empty field keep the phone's own values, slot `3` and `udonmqtt/vrphone`. Enter others only if another script uses slot 3 or UdonMQTT-VRPhone has another **Base Topic**. |
| 3 | Open Canvas Builder | Opens the window for step 3. |

The phone is about a metre high. You can scale it; its screen follows.

## 3. Bake the controller

The window opens on the tab **Builder & Settings**, with the phone as **Screen Scene Ref** (1). The layout is still read-only, because it lies in the package. Click **Checkout Atlas to Assets/** (2) and choose a folder in `Assets`.

<img src="images/layout-settings-package.png" width="600" alt="Layout in the package: check it out first">

Now tick **Bake & Attach Udon Script** (1) and **Build Canvas & Bake Udon Script values** (2) and click **Build** (3). Unity compiles the new script first. After that the window finishes the build by itself, and the Console says "Attached VRPhoneController".

<img src="images/layout-settings-checkedout.png" width="600" alt="Checked-out layout: bake and build">

The **Editor** tab of the same window shows and changes the phone's screens. After a change there, tick **Bake Texture** as well.

![The Editor tab with the phone's screens](images/layout-editor-package.png)

## 4. Check the controller

Select the child **Udon** again. The missing script is now the **VR Phone Controller**.

<img src="images/phone-controller.png" width="480" alt="The VR Phone Controller">

| | Field | What must be there |
|---|---|---|
| 1 | Phonebook Url | `http://127.0.0.1:9186/phonebook.txt`, where UdonMQTT-VRPhone offers the contacts. |
| 2 | Connection ID, Mqtt Manager, Mqtt Topic Prefix | A number that no other script uses, the manager, and `udonmqtt/vrphone`. |
| 3 | Bridge Station, Seat On Join | Comes with step 5. |

## 5. Give the phone account a seat (optional)

The phone account has to stay near the phone, because VRChat only transmits voices nearby. Create an empty object where it should sit and add:

- a **VRC Station**
- a **Box Collider** with **Is Trigger** on
- a **VR Phone Station Relay**

<img src="images/phone-seat.png" width="480" alt="The seat with station and relay">

| | Field | What to enter |
|---|---|---|
| 1 | Player Mobility, Seated, Disable Station Exit | `Immobilize`, on, on. |
| 2 | Station Enter / Exit Player Location | An empty child object at the height of the seat. |

The relay needs no settings: **Phone** may stay empty, because the phone enters itself there when you join.

Then assign the station as **Bridge Station** in the controller. With **Seat On Join** the phone account sits down by itself when it joins. Without it, it sits down when you click **Seat Phone** in UdonMQTT-VRPhone.

<img src="images/phone-hierarchy.png" width="380" alt="Hierarchy of the demo scene">

## 6. Test it in the editor

Press **Play** with the settings of [UdonMQTT, step 5](https://github.com/Eurofurence-VR/UdonMQTT/blob/main/Documentation~/Setup%20Guide.md#5-test-it-in-the-editor). The **Local Player Name** in ClientSim must be the name of the phone account, `VR Phone` in the demo.

Without UdonMQTT-VRPhone the phone shows its offline screen. Start the app with the same broker (step 7), and it gets ready.

![The phone's screens](images/phone-screens.png)

**OTT Labs > VRPhone > OTT Debugger** shows the phone's state and topics while you play, when the child **Udon** is selected.

<img src="images/phone-debugger-playing.png" width="460" alt="The debugger during a call">

## 7. Connect the phone system

On the phone PC, set up UdonMQTT-Bridge as in [UdonMQTT, step 6](https://github.com/Eurofurence-VR/UdonMQTT/blob/main/Documentation~/Setup%20Guide.md#6-run-it-in-vrchat). Then install UdonMQTT-VRPhone and open its **Settings** tab:

<img src="images/vrphone-settings.png" width="620" alt="UdonMQTT-VRPhone settings">

| | Field | What to enter |
|---|---|---|
| 1 | Broker Address, Port, Username, Password | The same broker as in UdonMQTT-Bridge. |
| 2 | Base Topic | `udonmqtt/vrphone`, the same as **Mqtt Topic Prefix** in the world. |
| 3 | Player Name | The display name of the phone account, letter by letter. |
| 4 | SIP Server, Domain, Username, Password | The account of your phone system. |
| 5 | Playback Device, Recording Device | See the next section. |
| 6 | Seat the ingame phone when it connects | Seats the phone account each time it joins. |
| 7 | Save | Then click **Start** at the top. |

**Sound.** The voices go through two virtual cables:

| From | Through | To |
|---|---|---|
| VRChat's sound output | cable A | **Recording Device** of UdonMQTT-VRPhone |
| **Playback Device** of UdonMQTT-VRPhone | cable B | VRChat's microphone |

Turn world and avatar sounds down in VRChat's audio settings on this account, or the caller hears them. If **Earmuff Mode** is on, its radius must cover the people at the phone.

When everything runs, all lamps on the **Status** tab are green:

<img src="images/vrphone-status.png" width="620" alt="UdonMQTT-VRPhone during a call">

## When it does not work

| You see | Do this |
|---|---|
| The phone stays on "The VR Phone is currently offline" | Compare **Mqtt Topic Prefix** (step 4) with **Base Topic** (step 7), and **Player Name** with the display name. Check that both apps run. |
| Text on the phone is cut off | Tick **Scale With Object** in the Canvas Builder and build the canvas again. |
| Buttons do not react | Build the canvas again (step 3). |
| **Build** ends without "Attached VRPhoneController" | Another script in the project does not compile. Fix the red errors in the Console, then click **Build** again. |
| **Build** is grey | Check the layout out first (step 3). |
| Ingame Phone: "Unreachable" | **Player Name** differs from the display name. |
| The caller hears nothing | Earmuff Mode, or VRChat's sound does not go to the recording device. The meter **From VRChat** must move while somebody speaks. |
| **Seat Phone** does nothing | **Bridge Station** is empty, or the relay is missing on the station's object. |
