// VRPhoneStationRelay (3.4): put it on the bridge station's GameObject, next to the VRCStation.
// Developed by Cyrie. MIT licensed, see LICENSE.md in the package root.
//
// VRChat delivers a station's OnStationEntered / OnStationExited only to behaviours on the station's own GameObject.
// The VRPhoneController sits elsewhere (on the phone), so this relay forwards the LOCAL player's enter / exit to it
// (_u_BridgeStationEntered / _u_BridgeStationExited), which keeps the phone's seated flag right and lets RE-SEAT work.
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class VRPhoneStationRelay : UdonSharpBehaviour
{
    [SerializeField, Tooltip("The VRPhoneController whose bridgeStation this is. The controller enters itself here when the player joins, so the field can stay empty.")]
    private UdonSharpBehaviour phone;

    public void _u_SetPhone(UdonSharpBehaviour controller)
    {
        phone = controller;
    }

    public override void OnStationEntered(VRCPlayerApi player)
    {
        if (player == null || !player.isLocal || phone == null) return;
        phone.SendCustomEvent("_u_BridgeStationEntered");
    }

    public override void OnStationExited(VRCPlayerApi player)
    {
        if (player == null || !player.isLocal || phone == null) return;
        phone.SendCustomEvent("_u_BridgeStationExited");
    }
}
