# VR Phone World Edition

A functional SIP/VoIP phone prop for VRChat worlds. One authorized player's client bridges the in-world phone UI to a real SIP phone system via MQTT, while all other visitors see live call state updates.

---

## Architecture

```
VRChat World (Udon)  <-MQTT->  Helper App  <-SIP->  Phone Network
```

- **`VRPhoneController`** runs on the authorized player's client. It subscribes to an MQTT state topic, receives call state updates from the helper app, and relays them to all other players via VRChat network events.
- **The helper app**, [UdonMQTT-VRPhone](https://github.com/Eurofurence-VR/UdonMQTT-VRPhone), bridges MQTT and SIP: it receives commands (call, answer, end, heartbeat) and publishes state updates (dialing, ringing, in-call, ended, idle, ...).
- **All other players** see the phone state via `SyncCallState` network events and `[UdonSynced]` late-join catchup. They can press canvas buttons freely - button presses propagate via `ReceiveInput`/`ReceiveDigit`/`ReceiveClear`, but only the authorized player's instance actually publishes MQTT commands.

The phone screen is **not a real-time canvas**. It is a flat quad with a custom shader that pans and zooms over a pre-baked texture atlas. Switching screens or call states simply updates the UV rect on the shader via `MaterialPropertyBlock`.

### Player roles

| Role | Behavior |
|---|---|
| **Authorized (the bridge)** | Subscribes to MQTT, sends commands, relays state to others via network events and `RequestSerialization`. Since 3.1 the **UdonMQTT Manager** decides who that is (`mqttManager.IsAuthorized`): its `whitelistedUsers`, or, with a **UdonMQTT Security Manager** (UdonMQTT 2.2) in the scene, exactly one whitelisted client at a time, chosen automatically or by the instance owner. The role can move at runtime; the phone follows it every tick and at once through the security manager's `_u_SecurityChanged`. |
| **Phone user (3.5)** | The client the phone's station is meant for: the SIP bot. With a UdonMQTT Security Manager (2.3) its `phoneUser` / in-world SET names it, else it is the bridge. Since 3.6 it is seated only by SEAT PHONE or the MQTT command `t1`, never by gaining the role; losing the role frees the station. No MQTT trust of its own. |
| **Non-authorized** | Can press any canvas button. Button presses replicate to all via `ReceiveInput`/`ReceiveDigit`/`ReceiveClear`. The authorized player's instance gates them against MQTT. |

---

## Installation

Distributed as a VPM package (`de.ott-labs.vr-phone-world-edition`). Add these two listings to VCC or ALCOM, then add **VR Phone World Edition** to a world project; the dependencies below are resolved by name across all enabled listings:

- https://eurofurence-vr.pages.ott-labs.de/vpm/index.json
- https://ott-labs.pages.ott-labs.de/vpm/index.json

The same packages from GitHub (add both):

- https://eurofurence-vr.github.io/vpm/index.json
- https://ot-t-labs.github.io/vpm/index.json

**Upgrading from 2.x:** update VR Phone World Edition to 3.x; OTT UI Builder is pulled in as a dependency. Do not install OTT UI Builder manually while VR Phone 2.x is still installed - remove one first, otherwise duplicate asset GUIDs corrupt references.

### Dependencies

| Package | Version | Provides |
|---|---|---|
| `com.vrchat.worlds` | >= 3.7.0 | VRChat Worlds SDK, UdonSharp |
| `de.ott-labs.udonmqtt` | >= 2.2.0 | UdonMQTT (MQTT bridge, `UdonMQTTManager`, the optional `UdonMQTTSecurityManager`) |
| `de.ott-labs.scriban-gen` | >= 1.0.4 | ScribanGen (`.sbn` template importer and engine) |
| `de.ott-labs.ott-ui-builder` | >= 1.0.0 | OTT UI Builder (layout asset, atlas baker, script generation, canvas builder) |
| `com.unity.textmeshpro` | 3.0.6 | TextMeshPro, comes with the VRChat world template (not declarable via VPM) |

### Post-install: bake the controller

The release ZIP deliberately does **not** include the generated `VRPhoneController.cs`/`.asset` (they would clash with any baked output in `Assets/`). After installing into `Packages/`, the layout asset is read-only: open it in the layout editor (`OTT Labs -> UI Builder -> Layout Editor`) and use **Checkout Atlas to Assets/**, or just bake - packaged layouts are checked out automatically to `Assets/OTT UI Generated/<layout name>`. Then bake the script and build the canvas.

---

## Components

The generic UI tooling (layout ScriptableObject, atlas baker, Scriban script generation, canvas builder, layout editor window) lives in the **OTT UI Builder** package (`de.ott-labs.ott-ui-builder`); see its README for the template system and the controller contract. This package contains the phone itself:

| Component | Description |
|---|---|
| `VRPhoneController` (Udon) | Generated UdonSharp behaviour. Handles screen/state machine, MQTT callbacks, networking, phonebook, and button dispatch. Do not edit directly - regenerate from templates. |
| `EF2026 VR Phone Atlas.asset` | The OTT UI Builder layout asset: screens, frames, layers, interactables and the templates below. Canonical controller GUIDs are pinned in it. |
| `ScribanGen Templates/` | Main, connection, application and interactable templates the controller is generated from. |
| `video-phone-public low poly.prefab` | Pre-configured low-poly phone model with materials and canvas. |
| `VRPhoneDebugWindow` (Editor) | `OTT Labs -> VRPhone -> OTT Debugger`: live view of the controller state in Play Mode. |
| `WireframeShaderSetupWindow` (Editor) | `OTT Labs -> Wireframe Shader -> Wireframe Setup`: generates the hologram wireframe assets. |

---

## Setup

### 1. Place prefabs

Drop **video-phone-public low poly.prefab** into your scene. An `UdonMQTTManager` must also be present - it ships with the **UdonMQTT** package.

### 2. Configure `VRPhoneController` inspector

| Field | Description |
|---|---|
| `targetRenderer` | The phone's mesh renderer (uses the VR Phone UI shader). |
| `mqttManager` | Reference to the `UdonMQTTManager` in the scene. |
| `connectionID` | MQTT subscription slot (0-254). Must be unique per UdonMQTT consumer. |
| `mqttTopicPrefix` | Base topic, e.g. `udonmqtt/vrphone`. Must match the helper app config. |
| `phonebookUrl` | HTTP URL the authorized client downloads the phonebook from (default `http://127.0.0.1:9186/phonebook.txt`). |

The phone's own `whitelistedUsers` list is gone in 3.1: the `UdonMQTTManager` (and its security manager, if any) decides which client bridges. Put the bridge account's display name on the manager's whitelist instead. After regenerating a controller from the 3.1 templates, prune the stale `whitelistedUsers` entry from the UdonBehaviour's variable table (it keeps no assets, so it is harmless if left).
| `updateLoopIntervalSeconds` | Update loop tick rate (default: 2s). |
| `maintenanceTimeoutSeconds` | Seconds without a heartbeat/state before reverting to the maintenance screen (default: 60s). |
| `debugMode` | Enable verbose logging. |

Screen/frame index fields and atlas arrays are populated automatically by the canvas builder - do not set them manually.

### 3. Build the canvas

Open `OTT Labs -> UI Builder -> Layout Editor`, assign the atlas layout asset (**EF2026 VR Phone Atlas.asset** in `Textures/VR Phone EF30 Atlas/`, or its checkout under `Assets/`), select the prefab's `OTTUICanvasBuilder` scene reference and press **Build** with *Build Canvas & Bake Udon Script values* ticked. This rebuilds the hit-detection canvas and populates the controller's index fields and UV arrays.

### 4. Configure the helper app

The helper app must use the same `mqttTopicPrefix` and MQTT broker credentials, and must be running on the same machine as the authorized player when in VRChat.

---

## Tag MQTT Wire Format

Payloads are plain strings, not JSON: the first character is the message tag, followed by
a positional comma-separated payload with the free-text field last. Enum-like data travels
as one packed decimal int (TicTacToe v3 pattern) - no JSON parse or `DataDictionary`
allocation anywhere on the Udon hot path. Topics are unchanged.

### Commands sent to the helper app

| Payload | Meaning |
|---|---|
| `h` | heartbeat |
| `R` | reset |
| `a` | answer |
| `e` | end |
| `c+1234567890` | call number |
| `d1` | DTMF digit(s) |
| `f+1234567890` | start conference with number |
| `x+1234567890` | transfer to number (helper supports it; the prop does not send it) |

### State messages received from the helper app

| Payload | Meaning |
|---|---|
| `h` | heartbeat reply (bare - refreshes the maintenance deadline) |
| `s<packed>,<caller>,<message>` | every other state |
| `t1` / `t0` | bridge station (3.4): seat the bridge client in its `bridgeStation` / let it stand up. An operator's command, not a liveness signal: it does not refresh the deadline. |

`<packed>` is a decimal int: bits 0-3 = state code, bits 4-7 = flags (reserved), bits
8-19 = call duration in seconds (reserved) - only the code is populated today.
`<caller>` is the display name if known, else the number; the sender keeps it comma-free.
`<message>` is the last field and may contain anything (used by `sip` service messages).

| Code | State | | Code | State |
|---|---|---|---|---|
| 0 | `idle` | | 7 | `dtmf` |
| 1 | `dial` | | 8 | `rst` |
| 2 | `inc` | | 9 | `sip` |
| 3 | `ring` | | 10 | `xfer` |
| 4 | `call` | | 11 | `conf` |
| 5 | `busy` | | 12 | `alost` |
| 6 | `end` | | 13 | `aok` |

Examples: `s3,Alice,` (ringing, caller Alice) / `s0,_,` (idle) / `s9,Alice,Service text` (SIP message).

The prop still accepts the legacy compact-JSON state format (first char `{`) as a cold
fallback branch; the helper app speaks tag format only.

### Discovery

Published to the discovery topic every 60 s while subscribed - player name last, unrestricted:

```
p<state topic>,<command topic>,<PlayerName>
```

---

## Screen / State Machine

The phone shows one screen and frame at a time, tracked by `activeScreenIndex` / `activeFrameIndex`. All transitions come from MQTT state messages dispatched through `_u_OnMQTTStateMessage`.

| State (`s`) | Screen / frame | Notes |
|---|---|---|
| `rst` | Main screen - idle frame | Phone initialized |
| `idle` | Main screen - idle frame | Phone ready |
| `dial` | Call screen - dialing frame | Outgoing call started |
| `ring` | (no frame change) | Sets `isRinging` flag |
| `inc` | Call screen - incoming frame | Sets `incomingCall` flag |
| `call` | Call screen - in-call frame | Sets `inCall` flag |
| `busy` | (no frame change) | Appends to status field |
| `end` | Call screen - ended frame | Clears number field |
| `conf` | Main screen - idle frame | Sets number field to conference number |
| `xfer` | (no frame change) | Transfer notification |
| `alost` / `aok` | (no frame change) | Audio lost / restored notification |
| `hb` | (no change) | Refreshes maintenance deadline; recovers from the maintenance screen if no call is active |
| `sip` | (no change) | Appends service message to status field |
| `dtmf` | (no change) | Appends DTMF digit to status field |

The **maintenance screen** is not a wire state - it is the startup default and the heartbeat-timeout fallback (see below).

The **credits screen** is local-only navigation: the `GoToCredits`/`ReturnToMain` buttons switch only the pressing player's view and are intentionally not broadcast, so every visitor can browse credits on their own client.

---

## Networking

Three sync paths run in parallel; none of them is periodic (3.2):

| Path | Method | Sender | Receivers |
|---|---|---|---|
| Call state | `NetworkCalling.SendCustomNetworkEvent -> SyncCallState` on every state change | The bridge | All others immediately |
| Presence | `SyncBridgeState(true)` once when the bridge's helper comes alive, `SyncBridgeState(false)` once when it is lost | The bridge | All others immediately |
| Late-join catchup | `[UdonSynced]` + `RequestSerialization` (screen, fields, phonebook, the bridge's player id) | The bridge (owner) | Late joiners via `OnDeserialization`, applied only while the bridge owns the object |

`SyncCallState` and `SyncPhonebook` accept the event only when `mqttManager._u_IsIngressPlayer(NetworkCalling.CallingPlayer)` is true - the player the UdonMQTT Manager names as the ingress (resolved to a `playerId` by the security manager, so a look-alike name cannot pass). Any client can send any network event; this receiver-side check is what makes the relayed call state trustworthy. When the bridge role moves to another client, the new bridge takes ownership of the synced state and re-sends the current screen (`_u_ScheduleSync`).

### Network-callable methods

| Method | Rate | Purpose |
|---|---|---|
| `ReceiveInput(type, screen, name, value)` | 5/s | Replicate button presses |
| `SyncCallState(screen, frame, status, number)` | 5/s | Replicate call state and field text (state changes only) |
| `SyncBridgeState(online)` | 2/s | The bridge's helper came alive / was lost (once per transition) |
| `SyncPhonebook(data)` | 1/s | Push phonebook contents to all players (sent only when the bridge's download is new) |
| `ReceivePhonebook(index)` | 5/s | Replicate a phonebook contact press (sent by the bridge once it filled its own number field) |
| `ReceiveDigit(digit)` | 8/s | Replicate keypad digit input |
| `ReceiveClear()` | 2/s | Replicate clear button |

---

## Heartbeat / Maintenance Timeout

Two links have to be up for the phone to work: the **UdonMQTT bridge app** on the bridge player's machine (the manager's `Online`) and, over it, the **VR Phone helper** (SIP). The phone helper can only reach the world while UdonMQTT is up, so its heartbeat is the one liveness source the phone watches; the manager's `Online` flag is checked too, only so a dropped UdonMQTT link shows at once instead of after the 60 s deadline.

The keepalive with the helper app is **local to the bridge** (3.2); nothing periodic crosses the VRChat network.

On the bridge:

- On subscribe, the bridge sends the reset command `R` and retries every 15 seconds until a `rst` state response arrives.
- Every **15 seconds** (`CONTROLLER_HEARTBEAT_INTERVAL`) the bridge sends the heartbeat command `h` over MQTT.
- The helper app must respond with the bare tag `h` on the state topic - any unrecognized payload is silently ignored and the deadline will not refresh.
- Any received MQTT message (`h` or a state) refreshes `_resetToMaintenanceDeadline` to `Time.time + maintenanceTimeoutSeconds` (default 60 s). The first message after silence announces `SyncBridgeState(true)` to everyone and refreshes the snapshot.
- If the deadline expires, the bridge shows the maintenance screen and announces `SyncBridgeState(false)` once.
- A heartbeat received while stuck on the maintenance screen (and no call active) returns the phone to idle, and that screen change is broadcast like any other.

On every other client there is **no timer**. The phone shows the maintenance screen when

- the bridge announces its helper offline,
- the bridge player leaves the instance (`OnPlayerLeft`, plus a check every update tick that the remembered bridge player is still present and still the ingress named by the UdonMQTT Manager, which also covers a bridge role that moved),
- the late-join snapshot names no bridge.

Any trusted event from the bridge (`SyncBridgeState(true)`, `SyncCallState`, `SyncPhonebook`) marks it online again, so a late joiner who missed the announcement catches up with the first state it sees.

How the other clients know, in order of arrival:

1. **Present when the helper comes alive:** `SyncBridgeState(true)` from the bridge; the sender's `playerId` (server-authenticated `CallingPlayer`) is remembered as the bridge.
2. **Joining later:** the bridge re-serializes on every join (`_u_ScheduleSync`, retries at 0.5 / 2.5 / 5 / 15 s); the snapshot carries `_bridgePlayerIdSynced` (the bridge, or -1 while its helper is offline) plus the screen and the fields. It is applied only while the object's owner is the ingress named by the UdonMQTT Manager. If the joiner's own security manager does not know the ingress yet, the snapshot is kept pending and applied on the first tick where the owner is trusted.
3. **Any later state** (`SyncCallState`, `SyncPhonebook`) from a trusted sender marks that sender as the online bridge.

**Who owns the phone:** the bridge takes ownership of the controller's GameObject whenever it serializes (`_u_Serialize`), so `Networking.GetOwner` on the phone is the bridge while one is active; when the bridge leaves, VRChat hands the object to the master, whose snapshots are ignored (not the ingress). Other behaviours can read the phone's view through `_u_IsBridgeOnline()`, `_u_GetBridgePlayerId()` and `_u_GetBridgeName()`; the OTT Debugger shows *Bridge* and *Owner* in Play Mode.

---

## Bridge station (3.4, manual seats since 3.6)

The phone's bot account is usually parked at a desk. The controller can hold a client in a **VRC Station** itself, replacing the old PhoneStation script (a hardcoded display name). Since 3.6 nobody sits down on a role change: a manager's **SEAT PHONE** parks the phone user, **SEAT BRIDGE** parks the bridge client, the MQTT command `t1` seats the phone user through the bridge and `t0` stands up whoever sits. Losing the seated role or a respawn frees the station and nothing re-seats by itself (RE-SEAT is gone). With `seatOnJoin` (default on) a client that already holds the phone role as it joins (the inspector's `phoneUser`, or the bridge without a security manager) still sits down, so a parked bot survives a rejoin; off, seats happen only through the buttons or `t1`. Entering a station right after joining is unreliable, so every seat is a burst of retries (next frame, then 1 / 5 / 10 / 20 / 30 / 45 s), each re-checking the role.

| Field | Description |
|---|---|
| `bridgeStation` | The `VRCStation` (seated, immobilised, no exit). Empty = no station handling. |
| `seatOnJoin` | Seat a client that holds the phone role as it joins (default on). Off: manual seats or `t1` only. |
| `stationRetryDelays` | The retry burst. |
| `stationImmobilize` | Also `Immobilize` the seated player; released on exit. |

Put a **`VRPhoneStationRelay`** (this package, `Udon/`) on the station's GameObject with the controller as its `phone`: VRChat delivers a station's enter / exit events only to behaviours on that object, and the relay forwards the local player's to the controller.

API: `_u_RequestSeatPhone()` and `_u_RequestSeatBridge()` from a world button (locally when the caller holds that role, otherwise the `NetSeatPhone` / `NetSeatBridge` event, which the addressed client accepts only from a player the UdonMQTT Security Manager lets manage, or from the bridge); `NetLeaveStation` stands the seated client up the same way. Read `_u_HasStation()`, `_u_IsBridgeSeated()` (anyone seated), `_u_GetSeatedAs()` (1 the phone user, 2 the bridge, 0 free), `_u_CanLocalManageStation()`, `_u_IsLocalPhoneUser()`, `_u_GetPhoneUserName()`.

---|---|
| `bridgeStation` | The `VRCStation` (seated, immobilised, no exit). Empty = no station handling. |
| `reseatAfterExit` | Default for RE-SEAT. Off: a respawn lets the bot leave the no-exit station, as with the original script. On: it sits down again. |
| `stationRetryDelays` | The retry burst. |
| `stationImmobilize` | Also `Immobilize` the seated player; released on exit. |

Put a **`VRPhoneStationRelay`** (this package, `Udon/`) on the station's GameObject with the controller as its `phone`: VRChat delivers a station's enter / exit events only to behaviours on that object, and the relay forwards the local player's to the controller.

Since 3.5 the station holds the **phone user**, which can be another client than the bridge (UdonMQTT 2.3: the security manager's `phoneUser` or an in-world SET; without one the bridge is the phone). The bridge forwards the MQTT `t1` / `t0` commands to it (`NetSeatBridge` / `NetLeaveStation`, accepted from the bridge or a manager). `_u_IsLocalPhoneUser()`, `_u_GetPhoneUserName()`.

Ways to seat the bridge: `_u_RequestSeatBridge()` from a world button (locally when the caller is the bridge, otherwise the `NetSeatBridge` event, which the bridge accepts only from a player the UdonMQTT Security Manager lets manage, or a whitelisted player without one); the MQTT command `t1` on the state topic (`t0` releases it); a bridge role change. RE-SEAT is changed in-world with `_u_RequestSetReseat(bool)` (`NetSetReseat`, validated the same way, and carried in the bridge's snapshot for late joiners). Read `_u_HasStation()`, `_u_IsBridgeSeated()`, `_u_GetReseat()`, `_u_CanLocalManageStation()`.

---

## MQTT Topics

Topics are derived at runtime from the local player's display name (MD5 hashed):

| Topic | Direction | Purpose |
|---|---|---|
| `{prefix}/command/{md5(name)}` | Publish | Commands to the helper app |
| `{prefix}/state/{md5(name)}` | Subscribe | State updates from the helper app |
| `{prefix}/discovery/{md5(name)}` | Publish | Discovery heartbeat every 60s |

---

## Phonebook

Up to 5 contacts. The authorized player's client downloads the phonebook via `VRCStringDownloader` from `phonebookUrl` (served by the helper app, default `http://127.0.0.1:9186/phonebook.txt`) at most once per minute while subscribed. Format: one contact per line, `name<TAB>number`.

The bridge parses a download whenever its contact list does not hold that text, and pushes it to all other players via `SyncPhonebook` when it is new to the contact list or to the synced copy (so not on every refresh). Tapping a contact in idle state fills the number field: the bridge fills its own and relays the press (`ReceivePhonebook`) only then, so every client shows the number CALL dials. Tapping while in-call sends the `f<number>` (startconference) command - but only when the serialized `conferenceEnabled` toggle (inspector: *Conference (experimental)*) is on. It defaults to **off** because the conference flow needs more work; with it off, in-call contact taps are ignored.

---

## Code Generation Pipeline

**Do not edit `VRPhoneController.cs` directly** - it is regenerated from Scriban templates and any manual changes will be overwritten.

The pipeline itself (section markers, partial groups and keys, template context, controller contract) is documented in the **OTT UI Builder** README.

### Pipeline

1. **Atlas layout asset** (`EF2026 VR Phone Atlas.asset`) defines all screens, frames, layers, and interactables with positions and assigned Scriban templates.
2. **`OTTUIAtlasBaker`** (OTT UI Builder) renders each interactable's template, groups the output by `InteractableType` into named partials, then renders the main template with those partials injected.
3. **`VRPhone Scriban Template.sbn`** is the main template that produces the final `VRPhoneController.cs`.

Two layout-level templates contribute alongside the interactables:

| Template | Owns |
|---|---|
| `VRPhoneMQTTConnection.sbn` (connection) | Transport: MQTT fields, subscribe/unsubscribe, update-loop ticks, receive -> tag parse -> dispatch |
| `VRPhoneCallState.sbn` (application) | Call state machine (`_u_OnMQTTStateMessage`), networking callables, phonebook |

### Making changes

1. Edit the main template, the connection/application templates, and/or the partials in `ScribanGen Templates/Interactables/`.
2. In Unity Editor open `OTT Labs -> UI Builder -> Layout Editor` with the phone layout assigned, tick *Bake & Attach Udon Script* in the *Builder & Settings* tab and press **Build** (or **Bake All** in the toolbar). The baker reads templates through the asset database, so make sure the edited `.sbn` files were reimported (focus the editor once) before baking.
3. UdonSharp recompiles automatically.
4. Test in Play Mode or upload to VRChat.

### Interactable templates

| Template | Generates |
|---|---|
| `KeyPadButton.sbn` | DTMF keys - digit entry / `d<digit>` command while in call |
| `ButtonCall.sbn` | Call / answer / end button |
| `ClearButton.sbn` | Clears number field; `ReceiveClear` NetworkCallable |
| `NumberField.sbn` | Dial input field (`_u_Set/Get_NumberField`) |
| `StatusField.sbn` | Call log display (`_u_Set/Get/AddTo_StatusField`) |
| `PhonebookContactButton.sbn` / `PhonebookContactField.sbn` | Phonebook contact rows |
| `GoToCredits.sbn` / `ReturnToMain.sbn` / `NextCredits.sbn` / `PrevCredits.sbn` | Local-only credits navigation (not networked, not MQTT-gated) |

### Constraints

- **Required interactables:** `NumberField` and `StatusField` must be present in the canvas - the main template calls their generated methods unconditionally. Removing either will produce a compile error.
- **Duplicate method risk:** `ClearButton.sbn` emits `ReceiveClear` as a class-level method. Adding more than one Clear button to the canvas produces duplicate definitions and a compile error.
- **Frame/screen names generate field names:** the baker derives index fields from display names (frame "Credits" -> `creditsFrameIndex`). Renaming a frame breaks template references to those fields - use the `fieldName` override instead.
- **Legacy `api` keys:** the phone templates use the VR Phone specific `api.*` names (`flag_*`, `idx_*`, `add_digit`, ...) that OTT UI Builder still provides; only `flash_button`, `input_dispatch`, `sent_input` and `ev_receive_input` are part of the generic contract.

---

## Wireframe Shader

The phone model includes holographic wireframe materials for a sci-fi aesthetic:

- **`VR Phone Hologram Wireframe PC/Mobile.shader`** - platform-specific variants

Wireframe asset generation (noise texture, color ramp, wireframe mask, barycentric UV2 mesh) is handled by the **Wireframe Shader Setup Window** (`Editor/WireframeShaderSetupWindow.cs`).

---

## File Reference

```
VR Phone World Edition/
├── package.json
├── LICENSE.md                         <- MIT license
├── VR Phone UI.shader                 <- Root unlit UI shader
│
├── Editor/
│   ├── OttLabs.VRPhone.Editor.asmdef
│   ├── VRPhoneDebugWindow.cs
│   └── WireframeShaderSetupWindow.cs
│
├── Udon/
│   ├── OttLabs.VRPhone.asmdef
│   ├── VRPhoneController.cs           <- GENERATED - do not edit manually
│   └── VRPhoneController.asset        <- GENERATED UdonSharp program asset
│
├── ScribanGen Templates/
│   ├── VRPhone Scriban Template.sbn   <- Root code generation template (edit this)
│   ├── VRPhoneMQTTConnection.sbn      <- Connection template (MQTT transport)
│   ├── VRPhoneCallState.sbn           <- Application template (state machine, phonebook)
│   └── Interactables/
│       ├── KeyPadButton.sbn
│       ├── ButtonCall.sbn
│       ├── ClearButton.sbn
│       ├── NumberField.sbn
│       ├── StatusField.sbn
│       ├── PhonebookContactButton.sbn
│       ├── PhonebookContactField.sbn
│       ├── GoToCredits.sbn
│       ├── ReturnToMain.sbn
│       ├── NextCredits.sbn
│       └── PrevCredits.sbn
│
├── Fonts/
│   └── IBM/                           <- IBM Plex TMP SDF assets (OFL 1.1, see LICENSE.txt inside)
│
├── Prefabs/
│   └── video-phone-public low poly.prefab
│
├── Meshes/
│   ├── video-phone-public low poly.fbx
│   └── Low Poly VR Phone Base_BaryUV2.asset  <- Baked barycentric UV2 mesh
│
├── Shaders/
│   ├── VR Phone UI PC.shader
│   ├── VR Phone UI PC Lite.shader     <- Lightweight PC variant
│   ├── VR Phone UI Mobile.shader
│   ├── VR Phone Hologram Wireframe PC.shader
│   └── VR Phone Hologram Wireframe Mobile.shader
│
├── Materials/
│   ├── VR Phone UI PC.mat
│   ├── VR Phone UI Mobile.mat
│   ├── VR Phone Model Wireframe PC.mat
│   └── VR Phone Model Wireframe Mobile.mat
│
└── Textures/
    ├── Atlas Tiles/                   <- Source art for the baker
    ├── Wireframe Shader/              <- Generated wireframe shader assets
    └── VR Phone EF30 Atlas/
        ├── EF2026 VR Phone Atlas.asset <- Canonical layout asset (OTT UI Builder)
        └── VRPhoneUI.png              <- Baked atlas texture
```

The screen template (`Screen.sbn`) and all builder code (`Runtime/`, `SceneComponents/`, the `VRPhoneUI*` editor scripts) moved to the **OTT UI Builder** package in 3.0.0.

---

## Changes

### 3.6.2

- **Phonebook contacts dial on a bridge that joined late.** A bridge that joined an instance whose owner already held the phonebook got the text into its synced copy from the snapshot, took its own download for unchanged and never parsed it: a contact filled the number field of every client but the bridge's, and CALL sent an empty number. The bridge now parses a download whenever its contact list does not hold that text.
- A contact press is relayed (`ReceivePhonebook`) only when the bridge filled its own number field, so no client shows a number CALL would not dial (an empty slot, a tap during a call).
- Bake the controller again after the update (see *Post-install: bake the controller*).

### 3.6.1

- Template comments describe the code only. No change in behaviour.

### 3.6.0

- **Manual seats**: nobody sits down on a role change any more. `_u_RequestSeatPhone()` / `NetSeatPhone` park the phone user, `_u_RequestSeatBridge()` / `NetSeatBridge` the bridge (until 3.5 that method seated the phone user); the MQTT `t1` / `t0` commands seat and free the phone user through the bridge; losing the seated role or a respawn frees the station. **RE-SEAT is gone** (`reseatAfterExit`, `_u_GetReseat`, `_u_RequestSetReseat`, `NetSetReseat`, its snapshot fields). New `_u_GetSeatedAs()`. A client holding the phone role as it joins still sits down unless `seatOnJoin` is off.

### 3.5.0

- The **phone user** is separate from the bridge (UdonMQTT 2.3): the security manager's `phoneUser` or an in-world SET names the client the station holds, else it is the bridge as before. The station burst, RE-SEAT, `NetSeatBridge` and the MQTT `t1` / `t0` seat commands follow the phone role; the bridge forwards `t1` / `t0` (`NetLeaveStation` is new). `_u_IsLocalPhoneUser()`, `_u_GetPhoneUserName()`.
- The shipped phone prefab no longer carries the stale `whitelistedUsers` names of 3.0 (the whitelist lives in UdonMQTT since 3.1). Requires UdonMQTT >= 2.3.0.

### 3.4.0

- **Bridge station** inside the controller (`bridgeStation`, `reseatAfterExit`, `stationRetryDelays`, `stationImmobilize`) with the new `VRPhoneStationRelay`: the bridge sits down on join and on gaining the role, stands up on losing it, respawn behaviour configurable (RE-SEAT, in-world via `NetSetReseat`), seat orders from world buttons (`NetSeatBridge`, manager-validated) and over MQTT (`t1` / `t0`).

### 3.3.0

- The bridge also goes offline (one `SyncBridgeState(false)`) the moment the UdonMQTT link itself drops (`mqttManager.Online` false), instead of only after 60 s of phone-helper silence.
- A late-join snapshot that arrives before the joiner's security manager knows the ingress is kept pending and applied on the first tick where the owner is trusted (no extra network traffic).
- `_u_IsBridgeOnline()`, `_u_GetBridgePlayerId()`, `_u_GetBridgeName()` for other behaviours; the OTT Debugger shows *Bridge* and *Owner*.

### 3.2.0

- The helper keepalive is local to the bridge: the `h` heartbeat reply no longer triggers a `SyncCallState` broadcast every 15 seconds. The bridge sends one `SyncBridgeState(true)` when its helper comes alive and one `SyncBridgeState(false)` when it is lost; everything else on the network is a real state change.
- Other clients keep no maintenance timer. They show the maintenance screen when the bridge says offline, when the bridge player leaves (`OnPlayerLeft` + a presence check every tick, which also catches a moved bridge role), or when the late-join snapshot names no bridge. The snapshot now carries the bridge's player id and is applied only while the bridge owns the object.
- Any trusted event from the bridge marks it online, so late joiners catch up with the first state they see.

### 3.1.0

- Authorization comes from the UdonMQTT Manager (`IsAuthorized`), so the phone works with the UdonMQTT 2.2 **Security Manager**: one bridge client at a time, chosen automatically or by the instance owner, and the role can move at runtime (the phone re-subscribes, takes ownership of the synced state and re-sends the screen). The phone's own `whitelistedUsers` field is gone.
- `SyncCallState` / `SyncPhonebook` trust only the ingress player (`mqttManager._u_IsIngressPlayer(CallingPlayer)`) instead of comparing display names.
- Requires `de.ott-labs.udonmqtt` 2.2.0 or newer. Regenerate the controller from the templates after updating (see *Making changes*).

---

## License

This package is licensed under the **MIT License** - see [LICENSE.md](LICENSE.md).

The bundled **IBM Plex** font assets (`Fonts/IBM/`) are Copyright (c) 2017 IBM Corp. and licensed separately under the **SIL Open Font License 1.1** - see `Fonts/IBM/LICENSE.txt`. The character stickers belong to their artists and are not covered by the MIT License either.
