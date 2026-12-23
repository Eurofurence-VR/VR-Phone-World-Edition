// Scriban template (.sbn) for VRPhone UI renderer with MQTT integration.
// This script is generated via OTT Labs ScribanGen tool
// all data is populated from the Canvas Builder data and partials.
// Do not edit this script directly, edit the template and regenerate instead.
using System;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using TMPro;
using VRC.SDK3.Data;
using VRC.SDK3.UdonNetworkCalling;
using VRC.Udon.Common.Interfaces;
using VRC.SDK3.StringLoading;
namespace VRPhoneUI
{
    [
        UdonBehaviourSyncMode(BehaviourSyncMode.Manual),
        DefaultExecutionOrder(9999)
    ]
    public class VRPhoneController  : UdonSharpBehaviour
    {
        #region Serialized Fields
        [Header("Main Settings")]

        [Tooltip("Renderer (Unlit/VR Phone UI shader)")]
        [SerializeField] private Renderer targetRenderer;

        [Header("Atlas Data")]
        [SerializeField, Tooltip("Screen names in atlas order (populated by Canvas Builder).")]
        private string[] _screenNames;

        [SerializeField, Tooltip("UV rects for all frames, flat array in screen/frame order (populated by Canvas Builder).")]
        private Vector4[] _allFrameUVRects;

        [SerializeField, Tooltip("Start index in _allFrameUVRects for each screen (populated by Canvas Builder).")]
        private int[] _screenFrameOffsets;

        [Header("Main Screen")]
        [SerializeField, Tooltip("Index of Main Screen screen (populated by Canvas Builder).")]
        private int mainScreenIndex = -1;

        [SerializeField, Tooltip("Frame index for Idle (populated by Canvas Builder).")]
        private int idleFrameIndex = -1;

        [SerializeField, Tooltip("Frame index for Outgoing Call (populated by Canvas Builder).")]
        private int dialingFrameIndex = -1;

        [SerializeField, Tooltip("Frame index for Incoming Call (populated by Canvas Builder).")]
        private int incomingFrameIndex = -1;

        [SerializeField, Tooltip("Frame index for Call Active (populated by Canvas Builder).")]
        private int inCallFrameIndex = -1;

        [SerializeField, Tooltip("Frame index for Call Ended (populated by Canvas Builder).")]
        private int callEndedFrameIndex = -1;

        [Header("Maintenance Screen")]
        [SerializeField, Tooltip("Index of Maintenance Screen screen (populated by Canvas Builder).")]
        private int maintenanceModeScreenIndex = -1;

        [SerializeField, Tooltip("Frame index for Laden (populated by Canvas Builder).")]
        private int maintenanceModeFrameIndex = -1;

        [Header("Credits")]
        [SerializeField, Tooltip("Index of Credits screen (populated by Canvas Builder).")]
        private int creditsScreenIndex = -1;

        [SerializeField, Tooltip("Frame index for Credits (populated by Canvas Builder).")]
        private int creditsFrameIndex = -1;

        [SerializeField, Tooltip("Frame index for Credits2 (populated by Canvas Builder).")]
        private int credits2FrameIndex = -1;

        [SerializeField, Tooltip("Frame index for Credits3 (populated by Canvas Builder).")]
        private int credits3FrameIndex = -1;
        // Call state flags (maintained on authorized instance only via MQTT)
        private bool inCall = false;
        private bool incomingCall = false;
        private bool isRinging = false;
        // Cached derived flag: true when neither inCall nor incomingCall — avoids double-negation at every button press
        private bool _dialEnabled = true;

        // Navigation memory: remember the screen/frame shown before entering credits
        private int _preCreditsScreenIndex = -1;
        private int _preCreditsFrameIndex = -1;

        // Phonebook data -- populated at runtime from server response (not serialized)
        private string[] phonebookNames = new string[5];
        private string[] phonebookNumbers = new string[5];
        [UdonSynced] private string _syncedPhonebookData = "";
        // The text the contact arrays were parsed from. The synced copy does not say: a snapshot writes it on the
        // bridge as well, and the bridge parses nobody's snapshot.
        private string _parsedPhonebookData = "";

        [Header("Phonebook")]
        [SerializeField, Tooltip("Phonebook download URL served by the helper app on the authorized player's machine.")]
        private VRCUrl phonebookUrl = new VRCUrl("http://127.0.0.1:9186/phonebook.txt");

        [Header("Conference (experimental)")]
        [SerializeField, Tooltip("Allow starting a conference by tapping a phonebook contact while in a call. Off by default — the conference flow needs more work before the next EF.")]
        private bool conferenceEnabled = false;
        private const float PHONEBOOK_REFRESH_INTERVAL = 60f;
        private float _phonebookRefreshDeadline = -1f;

        // Clog handling: a send skipped because Networking.IsClogged is re-tried from
        // the update loop, so the state sync is delayed rather than lost.
        private bool _callStateSyncPending = false;
        private bool _phonebookSyncPending = false;
#if UNITY_EDITOR
        [NonSerialized] public bool editorInCall;
        [NonSerialized] public bool editorIncomingCall;
        [NonSerialized] public bool editorIsRinging;
#endif
        #region MQTT Connection
        [Header("MQTT")]
        [SerializeField, Tooltip("Connection ID for this MQTT object (0–254).")]
        private int connectionID = -1;

        [SerializeField, Tooltip("UdonMQTT Manager instance.")]
        private UdonMQTTManager mqttManager;

        [SerializeField, Tooltip("Base MQTT topic prefix (e.g. 'udonmqtt/vrphone'). Must match the helper app config.")]
        private string mqttTopicPrefix = "udonmqtt/vrphone";

        [NonSerialized, HideInInspector] public string mqttData = "";

        // Resolved at runtime
        private string mqttPublishTopic;
        private string mqttStateTopic;
        private string mqttDiscoveryTopic;
        private string _localDisplayName = "";

        private bool subscribed = false;
        private bool _subscribeAttempted = false;
        private float _resetRetryDeadline = -1f;

        private const float DISCOVERY_HEARTBEAT_INTERVAL  = 60f;
        private float _discoveryHeartbeatDeadline = -1f;
        private const float CONTROLLER_HEARTBEAT_INTERVAL = 15f;
        private float _controllerHeartbeatDeadline = -1f;

        // Bridge presence (3.2): who bridges right now (playerId) and whether its helper is alive. On the bridge the
        // helper's messages drive it; everywhere else SyncBridgeState / the first trusted state event / the snapshot.
        private bool _bridgeOnline = false;
        private int _bridgePlayerId = -1;
        [UdonSynced] private int _bridgePlayerIdSynced = -1;
        private bool _bridgeStatePending = false;       // a send skipped while clogged, retried from the tick
        private bool _bridgeStatePendingValue = false;
        private bool _snapshotPending = false;          // a snapshot from an owner not (yet) known as the bridge
        #endregion

        #region Bridge station (3.4)
        [Header("Bridge station (optional)")]
        [SerializeField, Tooltip("The VRC Station a manager parks the phone user (SEAT PHONE, the MQTT command t1) or the bridge (SEAT BRIDGE) in: seated, immobilised, no exit. Put a VRPhoneStationRelay on the station's GameObject, so the station's enter / exit events reach the phone. Empty = no station.")]
        private VRCStation bridgeStation;
        [SerializeField, Tooltip("Seat a client that already holds the phone role as it joins (the inspector's phoneUser, or the bridge without a security manager), so a parked bot survives a rejoin. Off: seats happen only through SEAT PHONE / SEAT BRIDGE or the MQTT command t1.")]
        private bool seatOnJoin = true;
        [SerializeField, Tooltip("Seconds after the trigger at which the station entry is retried (after a first try one frame later): entering a station right after joining is unreliable.")]
        private float[] stationRetryDelays = new float[] { 1f, 5f, 10f, 20f, 30f, 45f };
        [SerializeField, Tooltip("Immobilise the seated bridge too (the station does it already); released when it leaves.")]
        private bool stationImmobilize = true;
        private bool _phoneRole = false;   // this client is the phone user (3.5): the one the station holds

        private bool _inStation = false;
        private bool _seatWanted = false;       // a burst's retries act only while this is set; a stand-up clears it
        private int _seatAs = 0;                // whom the burst / the seat is for: 1 = the phone user, 2 = the bridge (3.6)
        #endregion
#if UNITY_EDITOR
        [NonSerialized] public bool   editorSubscribed;
        [NonSerialized] public string editorMqttPublishTopic = "";
        [NonSerialized] public string editorMqttStateTopic   = "";
        [NonSerialized] public bool   editorBridgeOnline;
        [NonSerialized] public int    editorBridgePlayerId = -1;
        [NonSerialized] public bool   editorInStation;
#endif
[Header("Screen Groups")]
        [SerializeField, Tooltip("Screen group GameObjects from the canvas builder (Screens/[ScreenName]). Index must match the atlas screens array order.")]
        private GameObject[] _screenGroups;

        [Header("Misc Settings")]
        [SerializeField, Tooltip("How often the update loop runs (seconds).")]
        private float updateLoopIntervalSeconds = 2f;

        [SerializeField, Tooltip("Duration of button press invert flash in seconds")]
        private float buttonFlashDuration = 0.15f;

        [SerializeField, Tooltip("Set to true to enable debug logs")]
        private bool debugMode = false;

        #region Generated Fields
        [SerializeField]
        private TMP_InputField Main_Screen_NumberField_Field;
        [UdonSynced] private string _syncedNumberField = "";

        [SerializeField]
        private TMP_InputField Main_Screen_StatusField_Field;
        [UdonSynced] private string _syncedStatusField = "";

        [SerializeField]
        private TMP_InputField Main_Screen_PhonebookContact0_Field;

        [SerializeField]
        private TMP_InputField Main_Screen_PhonebookContact1_Field;

        [SerializeField]
        private TMP_InputField Main_Screen_PhonebookContact2_Field;

        [SerializeField]
        private TMP_InputField Main_Screen_PhonebookContact3_Field;

        [SerializeField]
        private TMP_InputField Main_Screen_PhonebookContact4_Field;
#endregion Generated Fields
        #endregion

        #region Editor Snapshot Fields
#if UNITY_EDITOR
        // Populated by _u_EditorRefreshState() -- lets the OT&T Debugger window read
        // live runtime values via UdonSharpEditorUtility.CopyUdonToProxy.
        [NonSerialized] public bool editorAuthorized;
        [NonSerialized] public int  editorActiveScreenIndex = -1;
        [NonSerialized] public int  editorActiveFrameIndex  = -1;

        public void _u_EditorRefreshState()
        {
            editorAuthorized        = authorized;
            editorActiveScreenIndex = activeScreenIndex;
            editorActiveFrameIndex  = activeFrameIndex;
            _u_EditorRefreshConnection();
            _u_EditorRefreshCallState();
}
#endif
        #endregion

        #region Private Fields
        private bool authorized = false;

        private bool _isUpdateLoopRunning = false;
        private bool _terminateUpdateLoop = false;

        private int activeScreenIndex = -1;
        private int activeFrameIndex = 0;

        private MaterialPropertyBlock mpb;

        // Shader properties
        private const string P_MainTex_ST   = "_MainTex_ST";
        private const string P_InvertEnable = "_InvertEnable";
        private const string P_InvertRect   = "_InvertRect";

        private int _flashCount = 0;
        private float _resetToMaintenanceDeadline = -1f;

        [SerializeField, Tooltip("Seconds without a heartbeat/state before reverting to the maintenance screen.")]
        private float maintenanceTimeoutSeconds = 60f;
        #endregion
        #region Synced Variables
        [UdonSynced] private int _activeScreenIndexSynced = -1;
        [UdonSynced] private int _activeFrameIndexSynced = -1;
        #endregion Synced Variables

        #region Unity / Udon Events
        private void Start()
        {
            mpb = new MaterialPropertyBlock();
            _u_OnConnectionStart();
                        _u_UpdateScreenGroupVisibility();
            ApplyVisuals();
            _u_OnStart();
                        }

        public override void OnPlayerJoined(VRCPlayerApi player)
        {
            if (player.isLocal)
            {
                if (authorized)
                {
                    Networking.SetOwner(player, gameObject);
                }
                _u_StartUpdateLoop();
                _u_OnLocalJoined();   // 3.4: the bridge sits down in its station (if one is assigned)
                                }
            else
            {
                if (authorized) _u_ScheduleSync();
            }
        }

        public override void OnPlayerLeft(VRCPlayerApi player)
        {
            _u_OnBridgePlayerLeft(player);   // 3.2: the bridge left -> maintenance screen, no timer needed
                        }
        #endregion

        #region Update Loop
        private void _u_StartUpdateLoop()
        {
            if (!_isUpdateLoopRunning)
            {
                _isUpdateLoopRunning = true;
                SendCustomEventDelayedFrames(nameof(_u_UpdateLoop), 1);
                if (debugMode) Debug.Log("[VRPhoneUI] Started update loop");
            }
            if (_terminateUpdateLoop) _terminateUpdateLoop = false;
        }

        private void _u_StopUpdateLoop()
        {
            _terminateUpdateLoop = true;
        }

        public void _u_UpdateLoop()
        {
            if (_terminateUpdateLoop)
            {
                if (debugMode) Debug.Log("[VRPhoneUI] Stopping update loop");
                _isUpdateLoopRunning = false;
                return;
            }

            float now = Time.time;

            _u_RefreshAuthorization();   // the UdonMQTT Manager decides who bridges; the role can move at runtime (3.1)
                        if (authorized)
            {
                if (subscribed) { }
                else if (_subscribeAttempted) { }
                else if (mqttManager._u_MQTTSubscribe(connectionID, mqttStateTopic, this))
                    _subscribeAttempted = true;
                if (_resetRetryDeadline > 0f && now > _resetRetryDeadline)
                {
                    _resetRetryDeadline = now + 15f;
                    if (debugMode) Debug.LogWarning("[VRPhoneUI] No reset response, retrying");
                    _u_OnResetRetry();
                }
                if (subscribed && _discoveryHeartbeatDeadline > 0f && now > _discoveryHeartbeatDeadline)
                    _u_OnDiscoveryHeartbeat();
                if (subscribed && _controllerHeartbeatDeadline > 0f && now > _controllerHeartbeatDeadline)
                {
                    _controllerHeartbeatDeadline = now + CONTROLLER_HEARTBEAT_INTERVAL;
                    _u_OnControllerHeartbeat();
                }
                // Periodic phonebook refresh: at most one download per minute while subscribed.
                // The deadline persists across resubscribes, so a flappy connection cannot trigger
                // more frequent downloads.
                if (subscribed && now > _phonebookRefreshDeadline)
                {
                    _phonebookRefreshDeadline = now + PHONEBOOK_REFRESH_INTERVAL;
                    if (debugMode) Debug.Log("[VRPhoneUI] Downloading phonebook from " + phonebookUrl);
                    VRCStringDownloader.LoadUrl(phonebookUrl, (IUdonEventReceiver)this);
                }
                if (_callStateSyncPending) _u_BroadcastCallState();
                if (_phonebookSyncPending) _u_BroadcastPhonebook();
}
            _u_BridgeTick();   // 3.2: the bridge's helper deadline and pending presence send; everyone else: is the bridge still here?
                        // 3.2: only the bridge keeps a deadline (its helper's silence); everyone else tracks the bridge player instead
            if (_resetToMaintenanceDeadline > 0f && activeScreenIndex != maintenanceModeScreenIndex && now > _resetToMaintenanceDeadline) {
                    SetActiveByIndex(maintenanceModeScreenIndex, maintenanceModeFrameIndex);
                    _resetToMaintenanceDeadline = -1f;
                    _u_OnMaintenanceReverted();
                                        }

            SendCustomEventDelayedSeconds(nameof(_u_UpdateLoop), Mathf.Max(0.02f, updateLoopIntervalSeconds));
        }

        private void ApplyVisuals()
        {
            int offset = _screenFrameOffsets[activeScreenIndex];
            Vector4 uvRect = _allFrameUVRects[offset + activeFrameIndex];

            // Set the UV rect for the shader based on the frames position and size within the atlas
            mpb.SetVector(
                P_MainTex_ST,
                new Vector4(
                    uvRect.z, // tiling X (w)
                    uvRect.w, // tiling Y (h)
                    uvRect.x, // offset X
                    uvRect.y  // offset Y
                )
            );

            targetRenderer.SetPropertyBlock(mpb);
            if (debugMode) Debug.Log(string.Format("[VRPhoneUI] Applied screen {0} frame {1} UVRect {2}", activeScreenIndex, activeFrameIndex, uvRect));
        }
        #endregion

        #region Udon Networking
        /// <summary>
        /// Called when the object is deserialized, updates the local state with the synced data.
        /// </summary>
        public override void OnDeserialization()
        {
            if (debugMode) Debug.Log($"[VRPhoneUI] OnDeserialization called. Synced screen index: {_activeScreenIndexSynced}, frame index: {_activeFrameIndexSynced}");
            // 3.2/3.3: the snapshot is trusted only while the bridge owns the object (anyone can take ownership of a
                        // synced behaviour); it names the bridge for late joiners and is kept pending until the owner is trusted
                        _u_OnSnapshot();
                        }
        public void _u_Serialize()
        {
            if (authorized)
            {
                if (debugMode) Debug.Log("Sending Sync Event");
                VRCPlayerApi local = Networking.LocalPlayer;
                if (!Networking.IsOwner(local, gameObject))
                    Networking.SetOwner(local, gameObject);
                RequestSerialization();
            }
        }
        private void _u_ScheduleSync()
        {
            if (debugMode) Debug.Log("Requesting Sync Event");
            SendCustomEventDelayedSeconds(nameof(_u_Serialize), 0.5f);
            SendCustomEventDelayedSeconds(nameof(_u_Serialize), 2.5f);
            SendCustomEventDelayedSeconds(nameof(_u_Serialize), 5f);
            SendCustomEventDelayedSeconds(nameof(_u_Serialize), 15f);
        }
        [NetworkCallable(maxEventsPerSecond: 5)]
        public void ReceiveInput(string type, string screen, string name, string value) {
            if (debugMode) Debug.Log($"[VRPhoneUI] Received input: screen='{screen}' name='{name}' value='{value}' type='{type}'");
            _u_InputDispatch(type, screen, name, value);
        }
        [NetworkCallable(maxEventsPerSecond: 5)]
        public void ReceivePhonebook(int index) {
            if (debugMode) Debug.Log($"[VRPhoneUI] Received phonebook command, index='{index}'");
            _u_HandlePhonebookContact(index);
        }
        #endregion

        #region Generated Methods via Scriban
        private void _u_InputDispatch(string type, string screen, string name, string value)
        {
            if (debugMode) Debug.Log($"[VRPhoneUI] Button pressed: screen='{screen}' name='{name}' value='{value}' type='{type}'");
            if (screen != _screenNames[activeScreenIndex]) {
                if (debugMode) Debug.LogWarning($"[VRPhoneUI] Ignoring input from inactive screen '{screen}' (active: '{_screenNames[activeScreenIndex]}')");
                return;
            }
            if (_u_CanDispatch()) {
                        switch (type) {
                    case "Button":
                        switch (name) {
                    case "Button1":
                        _u_SentInput("d1"); // dtmf command (tag wire format)
                        break;

                    case "Button2":
                        _u_SentInput("d2"); // dtmf command (tag wire format)
                        break;

                    case "Button3":
                        _u_SentInput("d3"); // dtmf command (tag wire format)
                        break;

                    case "Button4":
                        _u_SentInput("d4"); // dtmf command (tag wire format)
                        break;

                    case "Button5":
                        _u_SentInput("d5"); // dtmf command (tag wire format)
                        break;

                    case "Button6":
                        _u_SentInput("d6"); // dtmf command (tag wire format)
                        break;

                    case "Button7":
                        _u_SentInput("d7"); // dtmf command (tag wire format)
                        break;

                    case "Button8":
                        _u_SentInput("d8"); // dtmf command (tag wire format)
                        break;

                    case "Button9":
                        _u_SentInput("d9"); // dtmf command (tag wire format)
                        break;

                    case "ButtonStar":
                        _u_SentInput("d*"); // dtmf command (tag wire format)
                        break;

                    case "Button0":
                        _u_SentInput("d0"); // dtmf command (tag wire format)
                        break;

                    case "ButtonHash":
                        _u_SentInput("d#"); // dtmf command (tag wire format)
                        break;

                    case "ButtonCall":
                        if ((inCall || isRinging) && !incomingCall)
                            _u_SentInput("e"); // end command (tag wire format)
                        else if (_dialEnabled)
                            _u_SentInput("c" + _syncedNumberField); // call command (tag wire format)
                        else if (incomingCall)
                            _u_SentInput("a"); // answer command (tag wire format)
                        break;

                    case "PhonebookButton0":
                        // CALL dials the bridge's number: the others fill their field only when the bridge filled its own
                        if (!_u_HandlePhonebookContact(0)) break;
                        if (Networking.IsClogged) { }
                        else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceivePhonebook", 0);
                        break;

                    case "PhonebookButton1":
                        // CALL dials the bridge's number: the others fill their field only when the bridge filled its own
                        if (!_u_HandlePhonebookContact(1)) break;
                        if (Networking.IsClogged) { }
                        else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceivePhonebook", 1);
                        break;

                    case "PhonebookButton2":
                        // CALL dials the bridge's number: the others fill their field only when the bridge filled its own
                        if (!_u_HandlePhonebookContact(2)) break;
                        if (Networking.IsClogged) { }
                        else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceivePhonebook", 2);
                        break;

                    case "PhonebookButton3":
                        // CALL dials the bridge's number: the others fill their field only when the bridge filled its own
                        if (!_u_HandlePhonebookContact(3)) break;
                        if (Networking.IsClogged) { }
                        else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceivePhonebook", 3);
                        break;

                    case "PhonebookButton4":
                        // CALL dials the bridge's number: the others fill their field only when the bridge filled its own
                        if (!_u_HandlePhonebookContact(4)) break;
                        if (Networking.IsClogged) { }
                        else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceivePhonebook", 4);
                        break;


                        }
                        break;



                }
            }
        }


        
        public void _u_Main_Screen_Button1_1()
        {
            _u_FlashButton((float)0.5806451, (float)0.516129, (float)0.6979472, (float)0.6217009);
            if (_dialEnabled) {
                _u_Add_DigitToNumberField("1");
                if (Networking.IsClogged) { }
                else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveDigit", "1");
            }
            _u_InputDispatch("Button", "Main Screen", "Button1", "1");
            if (Networking.IsClogged) { }
            else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveInput", "Button", "Main Screen", "Button1", "1");
        }

        public void _u_Main_Screen_Button2_2()
        {
            _u_FlashButton((float)0.7096774, (float)0.516129, (float)0.8269795, (float)0.6217009);
            if (_dialEnabled) {
                _u_Add_DigitToNumberField("2");
                if (Networking.IsClogged) { }
                else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveDigit", "2");
            }
            _u_InputDispatch("Button", "Main Screen", "Button2", "2");
            if (Networking.IsClogged) { }
            else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveInput", "Button", "Main Screen", "Button2", "2");
        }

        public void _u_Main_Screen_Button3_3()
        {
            _u_FlashButton((float)0.8387097, (float)0.516129, (float)0.9560117, (float)0.6217009);
            if (_dialEnabled) {
                _u_Add_DigitToNumberField("3");
                if (Networking.IsClogged) { }
                else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveDigit", "3");
            }
            _u_InputDispatch("Button", "Main Screen", "Button3", "3");
            if (Networking.IsClogged) { }
            else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveInput", "Button", "Main Screen", "Button3", "3");
        }

        public void _u_Main_Screen_Button4_4()
        {
            _u_FlashButton((float)0.5806451, (float)0.398827, (float)0.6979472, (float)0.5043988);
            if (_dialEnabled) {
                _u_Add_DigitToNumberField("4");
                if (Networking.IsClogged) { }
                else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveDigit", "4");
            }
            _u_InputDispatch("Button", "Main Screen", "Button4", "4");
            if (Networking.IsClogged) { }
            else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveInput", "Button", "Main Screen", "Button4", "4");
        }

        public void _u_Main_Screen_Button5_5()
        {
            _u_FlashButton((float)0.7096774, (float)0.398827, (float)0.8269795, (float)0.5043988);
            if (_dialEnabled) {
                _u_Add_DigitToNumberField("5");
                if (Networking.IsClogged) { }
                else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveDigit", "5");
            }
            _u_InputDispatch("Button", "Main Screen", "Button5", "5");
            if (Networking.IsClogged) { }
            else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveInput", "Button", "Main Screen", "Button5", "5");
        }

        public void _u_Main_Screen_Button6_6()
        {
            _u_FlashButton((float)0.8387097, (float)0.398827, (float)0.9560117, (float)0.5043988);
            if (_dialEnabled) {
                _u_Add_DigitToNumberField("6");
                if (Networking.IsClogged) { }
                else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveDigit", "6");
            }
            _u_InputDispatch("Button", "Main Screen", "Button6", "6");
            if (Networking.IsClogged) { }
            else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveInput", "Button", "Main Screen", "Button6", "6");
        }

        public void _u_Main_Screen_Button7_7()
        {
            _u_FlashButton((float)0.5806451, (float)0.2815249, (float)0.6979472, (float)0.3870968);
            if (_dialEnabled) {
                _u_Add_DigitToNumberField("7");
                if (Networking.IsClogged) { }
                else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveDigit", "7");
            }
            _u_InputDispatch("Button", "Main Screen", "Button7", "7");
            if (Networking.IsClogged) { }
            else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveInput", "Button", "Main Screen", "Button7", "7");
        }

        public void _u_Main_Screen_Button8_8()
        {
            _u_FlashButton((float)0.7096774, (float)0.2815249, (float)0.8269795, (float)0.3870968);
            if (_dialEnabled) {
                _u_Add_DigitToNumberField("8");
                if (Networking.IsClogged) { }
                else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveDigit", "8");
            }
            _u_InputDispatch("Button", "Main Screen", "Button8", "8");
            if (Networking.IsClogged) { }
            else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveInput", "Button", "Main Screen", "Button8", "8");
        }

        public void _u_Main_Screen_Button9_9()
        {
            _u_FlashButton((float)0.8387097, (float)0.2815249, (float)0.9560117, (float)0.3870968);
            if (_dialEnabled) {
                _u_Add_DigitToNumberField("9");
                if (Networking.IsClogged) { }
                else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveDigit", "9");
            }
            _u_InputDispatch("Button", "Main Screen", "Button9", "9");
            if (Networking.IsClogged) { }
            else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveInput", "Button", "Main Screen", "Button9", "9");
        }

        public void _u_Main_Screen_ButtonStar_Star()
        {
            _u_FlashButton((float)0.5806451, (float)0.1642229, (float)0.6979472, (float)0.2697947);
            if (_dialEnabled) {
                _u_Add_DigitToNumberField("Star");
                if (Networking.IsClogged) { }
                else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveDigit", "Star");
            }
            _u_InputDispatch("Button", "Main Screen", "ButtonStar", "Star");
            if (Networking.IsClogged) { }
            else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveInput", "Button", "Main Screen", "ButtonStar", "Star");
        }

        public void _u_Main_Screen_Button0_0()
        {
            _u_FlashButton((float)0.7096774, (float)0.1642229, (float)0.8269795, (float)0.2697947);
            if (_dialEnabled) {
                _u_Add_DigitToNumberField("0");
                if (Networking.IsClogged) { }
                else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveDigit", "0");
            }
            _u_InputDispatch("Button", "Main Screen", "Button0", "0");
            if (Networking.IsClogged) { }
            else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveInput", "Button", "Main Screen", "Button0", "0");
        }

        public void _u_Main_Screen_ButtonHash_Hash()
        {
            _u_FlashButton((float)0.8387097, (float)0.1642229, (float)0.9560117, (float)0.2697947);
            if (_dialEnabled) {
                _u_Add_DigitToNumberField("Hash");
                if (Networking.IsClogged) { }
                else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveDigit", "Hash");
            }
            _u_InputDispatch("Button", "Main Screen", "ButtonHash", "Hash");
            if (Networking.IsClogged) { }
            else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveInput", "Button", "Main Screen", "ButtonHash", "Hash");
        }

        public void _u_Main_Screen_ButtonCall_Button_Call()
        {
            _u_FlashButton((float)0.6451613, (float)0.04105572, (float)0.8914956, (float)0.1524927);
            _u_InputDispatch("Button", "Main Screen", "ButtonCall", "Button_Call");
            if (Networking.IsClogged) { }
            else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveInput", "Button", "Main Screen", "ButtonCall", "Button_Call");
        }

        
        [NetworkCallable(maxEventsPerSecond: 2)]
        public void ReceiveClear()
        {
            if (debugMode) Debug.Log($"[VRPhoneUI] Received Clear command");
            if (_dialEnabled) _u_Set_NumberField("");
        }
        
        public void _u_Main_Screen_ButtonClear_Clear()
        {
            _u_FlashButton((float)0.5806451, (float)0.7214077, (float)0.6686217, (float)0.8093842);
            if (_dialEnabled) _u_Set_NumberField("");
            if (Networking.IsClogged) { }
            else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveClear");
        }

        public void _u_Main_Screen_PhonebookButton0()
        {
            _u_FlashButton((float)0.4076246, (float)0.6334311, (float)0.483871, (float)0.7096774);
            _u_InputDispatch("Button", "Main Screen", "PhonebookButton0", "");
            if (Networking.IsClogged) { }
            else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveInput", "Button", "Main Screen", "PhonebookButton0", "");
        }

        public void _u_Main_Screen_PhonebookButton1()
        {
            _u_FlashButton((float)0.4076246, (float)0.5395895, (float)0.483871, (float)0.6158358);
            _u_InputDispatch("Button", "Main Screen", "PhonebookButton1", "");
            if (Networking.IsClogged) { }
            else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveInput", "Button", "Main Screen", "PhonebookButton1", "");
        }

        public void _u_Main_Screen_PhonebookButton2()
        {
            _u_FlashButton((float)0.4076246, (float)0.4457478, (float)0.483871, (float)0.5219941);
            _u_InputDispatch("Button", "Main Screen", "PhonebookButton2", "");
            if (Networking.IsClogged) { }
            else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveInput", "Button", "Main Screen", "PhonebookButton2", "");
        }

        public void _u_Main_Screen_PhonebookButton3()
        {
            _u_FlashButton((float)0.4076246, (float)0.3519062, (float)0.483871, (float)0.4281525);
            _u_InputDispatch("Button", "Main Screen", "PhonebookButton3", "");
            if (Networking.IsClogged) { }
            else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveInput", "Button", "Main Screen", "PhonebookButton3", "");
        }

        public void _u_Main_Screen_PhonebookButton4()
        {
            _u_FlashButton((float)0.4076246, (float)0.2580645, (float)0.483871, (float)0.3343108);
            _u_InputDispatch("Button", "Main Screen", "PhonebookButton4", "");
            if (Networking.IsClogged) { }
            else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveInput", "Button", "Main Screen", "PhonebookButton4", "");
        }

        public void _u_Credits_ReturnToMain()
        {
            _u_FlashButton((float)0.7683284, (float)0.8328446, (float)0.9325513, (float)0.9970675);
            if (_preCreditsScreenIndex >= 0)
                SetActiveByIndex(_preCreditsScreenIndex, _preCreditsFrameIndex);
            else
                SetActiveByIndex(mainScreenIndex, idleFrameIndex);
        }

        public void _u_Credits_PrevButton()
        {
            _u_FlashButton((float)0.5982405, (float)0.8328446, (float)0.7624634, (float)0.914956);
            if (creditsScreenIndex >= 0 && activeScreenIndex == creditsScreenIndex)
            {
                int creditsFrameCount = (creditsScreenIndex + 1 < _screenFrameOffsets.Length)
                    ? _screenFrameOffsets[creditsScreenIndex + 1] - _screenFrameOffsets[creditsScreenIndex]
                    : _allFrameUVRects.Length - _screenFrameOffsets[creditsScreenIndex];
                int prevFrame = activeFrameIndex - 1;
                if (prevFrame < 0) prevFrame = creditsFrameCount - 1;
                SetActiveByIndex(creditsScreenIndex, prevFrame);
            }
        }

        public void _u_Credits_NextButton()
        {
            _u_FlashButton((float)0.5982405, (float)0.914956, (float)0.7624634, (float)0.9970675);
            if (creditsScreenIndex >= 0 && activeScreenIndex == creditsScreenIndex)
            {
                int creditsFrameCount = (creditsScreenIndex + 1 < _screenFrameOffsets.Length)
                    ? _screenFrameOffsets[creditsScreenIndex + 1] - _screenFrameOffsets[creditsScreenIndex]
                    : _allFrameUVRects.Length - _screenFrameOffsets[creditsScreenIndex];
                int nextFrame = activeFrameIndex + 1;
                if (nextFrame >= creditsFrameCount) nextFrame = 0;
                SetActiveByIndex(creditsScreenIndex, nextFrame);
            }
        }
                

        

        
        private void _u_Set_NumberField(string value)
        {
            Main_Screen_NumberField_Field.text = value;
            _syncedNumberField = value;
        }
        
        private void _u_Add_DigitToNumberField(string value)
        {
            if (value == "Plus") value = "+";
            else if (value == "Star") value = "*";
            else if (value == "Hash") value = "#";
            _syncedNumberField = _syncedNumberField + value;
            Main_Screen_NumberField_Field.text = _syncedNumberField;
        }
        
        public void _u_Main_Screen_NumberField()
        {
            string _nv = _syncedNumberField;
            _u_InputDispatch("InputField", "Main Screen", "NumberField", _nv);
            if (Networking.IsClogged) { }
            else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceiveInput", "InputField", "Main Screen", "NumberField", _nv);
        }

        private void _u_Set_StatusField(string value)
        {
            Main_Screen_StatusField_Field.text = value;
            _syncedStatusField = value;
        }
        
        // Max characters kept in the status field. Keeps the synced string well within
        // VRC network limits and prevents unbounded growth from accumulated messages.
        private const int _statusFieldMaxLength = 1000;
        
        private void _u_AddTo_StatusField(string value)
        {
            string newText = value + "\n" + _syncedStatusField;
            if (newText.Length > _statusFieldMaxLength)
                newText = newText.Substring(0, newText.LastIndexOf('\n', _statusFieldMaxLength));
            Main_Screen_StatusField_Field.text = newText;
            _syncedStatusField = newText;
        }

        private void _u_Set_Main_Screen_PhonebookContact0(string value)
        {
            Main_Screen_PhonebookContact0_Field.text = value;
        }

        private void _u_Set_Main_Screen_PhonebookContact1(string value)
        {
            Main_Screen_PhonebookContact1_Field.text = value;
        }

        private void _u_Set_Main_Screen_PhonebookContact2(string value)
        {
            Main_Screen_PhonebookContact2_Field.text = value;
        }

        private void _u_Set_Main_Screen_PhonebookContact3(string value)
        {
            Main_Screen_PhonebookContact3_Field.text = value;
        }

        private void _u_Set_Main_Screen_PhonebookContact4(string value)
        {
            Main_Screen_PhonebookContact4_Field.text = value;
        }
                

        

        

        

        
        // Relayed call state (SyncCallState, SyncPhonebook) is trusted only from the client the manager names as the
        // ingress; any player can send any network event, so every receiver asks.
        private bool _u_IsTrustedSender(VRCPlayerApi player)
        {
            return mqttManager != null && mqttManager._u_IsIngressPlayer(player);
        }
        
        private void _u_OnConnectionStart()
        {
            if (mqttManager == null)
            {
                Debug.LogError("[VRPhoneUI] mqttManager is not assigned!");
                gameObject.SetActive(false);
                return;
            }
        
            _localDisplayName = Networking.LocalPlayer.displayName;
            string hashedDisplayName = mqttManager._u_MD5Hash(_localDisplayName);
        
            mqttPublishTopic   = mqttTopicPrefix + "/command/"   + hashedDisplayName;
            mqttStateTopic     = mqttTopicPrefix + "/state/"     + hashedDisplayName;
            mqttDiscoveryTopic = mqttTopicPrefix + "/discovery/" + hashedDisplayName;
        
            // the manager decides who bridges (its whitelist, or the UdonMQTT Security Manager's choice)
            authorized = mqttManager.IsAuthorized;
            UdonMQTTSecurityManager security = mqttManager._u_GetSecurityManager();
            if (security != null) security._u_RegisterListener(this);   // _u_SecurityChanged: react at once, not on the next tick
            _u_RefreshPhoneRole();
        
            activeScreenIndex = maintenanceModeScreenIndex >= 0 ? maintenanceModeScreenIndex : 0;
            activeFrameIndex  = maintenanceModeFrameIndex  >= 0 ? maintenanceModeFrameIndex  : 0;
        }
        
        // The security manager's listener call: the manager (registered first) has already taken or dropped the role.
        public void _u_SecurityChanged()
        {
            _u_RefreshAuthorization();
        }
        
        // Follows mqttManager.IsAuthorized every tick (called from the main template before the authorized gate) and on
        // _u_SecurityChanged. Gaining the role: own the synced state and hand everyone the current screen (the previous
        // bridge's view stays until our first state arrives). Losing it: the subscription is void (the manager also sent
        // _u_MQTTUnsubscribedTopic); subscribe again when the role comes back.
        private void _u_RefreshAuthorization()
        {
            _u_RefreshBridgeRole();
            _u_RefreshPhoneRole();
        }
        
        private void _u_RefreshBridgeRole()
        {
            bool now = mqttManager != null && mqttManager.IsAuthorized;
            if (now == authorized) return;
            authorized = now;
            if (authorized)
            {
                if (debugMode) Debug.Log("[VRPhoneUI] This client is the MQTT bridge now");
                // the helper has to prove itself first: online is announced on its first message
                _bridgeOnline = false;
                _bridgePlayerId = -1;
                _bridgePlayerIdSynced = -1;
                _resetToMaintenanceDeadline = -1f;
                _u_ScheduleSync();
            }
            else
            {
                if (debugMode) Debug.Log("[VRPhoneUI] This client is no longer the MQTT bridge");
                subscribed = false;
                _subscribeAttempted = false;
                _resetRetryDeadline = -1f;
                _controllerHeartbeatDeadline = -1f;
                _discoveryHeartbeatDeadline = -1f;
                _resetToMaintenanceDeadline = -1f;
                _bridgeStatePending = false;
                _u_BridgeLost("this client stopped bridging");   // maintenance until the new bridge announces itself
                if (_seatAs == 2) _u_LeaveStation();              // 3.6: seated as the bridge - the station goes with the role
            }
        }
        
        // The phone role (3.5): the security manager names the phone user (SET / phoneUser / the bridge); without one the
        // bridge is the phone. Gaining it seats nobody (3.6: SEAT PHONE, SEAT BRIDGE or the MQTT command t1 do); losing it
        // frees the station when this client sat as the phone user.
        private void _u_RefreshPhoneRole()
        {
            bool now;
            UdonMQTTSecurityManager security = mqttManager != null ? mqttManager._u_GetSecurityManager() : null;
            if (security != null) now = security._u_IsLocalPhone();
            else now = mqttManager != null && mqttManager.IsAuthorized;
            if (now == _phoneRole) return;
            _phoneRole = now;
            if (debugMode) Debug.Log("[VRPhoneUI] This client is " + (now ? "the phone user now" : "no longer the phone user"));
            if (!now && _seatAs == 1) _u_LeaveStation();
        }
        
        // The phone user (3.5): who sits in the station - the security manager's choice, else the bridge.
        public bool _u_IsLocalPhoneUser()
        {
            return _phoneRole;
        }
        
        public string _u_GetPhoneUserName()
        {
            UdonMQTTSecurityManager security = mqttManager != null ? mqttManager._u_GetSecurityManager() : null;
            if (security != null) return security._u_GetPhoneName();
            return _u_GetBridgeName();
        }
        
        #region Bridge station (3.4)
        // The phone user or the bridge is parked in a VRC station (the VR Phone bot at its desk), as Reimajo's PhoneStation
        // script did with a hardcoded name: here a manager's seat order decides (3.6), and with seatOnJoin a client that already
        // holds the phone role as it joins still sits down (the inspector's phoneUser, or the bridge without a security manager),
        // so a parked bot survives a rejoin. Entering a station right after joining is unreliable, so the entry is a burst of retries; every try
        // re-checks the role. The station's enter / exit events reach this behaviour through a VRPhoneStationRelay on the
        // station's GameObject (VRChat delivers them only there).
        private void _u_OnLocalJoined()
        {
            if (bridgeStation != null)
            {
                VRPhoneStationRelay relay = bridgeStation.gameObject.GetComponent<VRPhoneStationRelay>();
                if (relay != null) relay._u_SetPhone(this);
                else Debug.LogWarning("[VRPhoneUI] The bridge station has no VRPhoneStationRelay: the phone cannot tell whether somebody sits in it.");
            }
            if (seatOnJoin && _phoneRole) _u_StationBurst(1);
        }
        
        // The retries of an older burst stay queued (delayed events cannot be cancelled); they act only while _seatWanted is
        // set, so a stand-up in between is not undone by them.
        private void _u_StationBurst(int seatAs)
        {
            if (bridgeStation == null || seatAs == 0) return;
            _seatAs = seatAs;
            _seatWanted = true;
            SendCustomEventDelayedFrames(nameof(_EnterStation), 1);
            if (stationRetryDelays == null) return;
            for (int i = 0; i < stationRetryDelays.Length; i++)
                SendCustomEventDelayedSeconds(nameof(_EnterStation), stationRetryDelays[i]);
        }
        
        // Seats the local player if, and only if, this client still holds the role the seat is for. Underscore-prefixed: not reachable over the network.
        public void _EnterStation()
        {
            if (!_seatWanted || _inStation || bridgeStation == null) return;
            if (_seatAs == 1 ? !_phoneRole : !authorized) return;
            VRCPlayerApi local = Networking.LocalPlayer;
            if (!Utilities.IsValid(local)) return;
            bridgeStation.UseStation(local);
        }
        
        // A stand-up (the MQTT command t0, NetLeaveStation, losing the seated role): the station is free until the next seat order.
        private void _u_LeaveStation()
        {
            _seatWanted = false;
            _seatAs = 0;
            VRCPlayerApi local = Networking.LocalPlayer;
            if (bridgeStation != null && _inStation && Utilities.IsValid(local)) bridgeStation.ExitStation(local);
            _inStation = false;
            if (stationImmobilize && Utilities.IsValid(local)) local.Immobilize(false);
        }
        
        // VRPhoneStationRelay: the local player entered / left the station.
        public void _u_BridgeStationEntered()
        {
            _inStation = true;
            if (stationImmobilize) Networking.LocalPlayer.Immobilize(true);
            if (debugMode) Debug.Log("[VRPhoneUI] Seated in the bridge station");
        }
        
        public void _u_BridgeStationExited()
        {
            _inStation = false;
            if (stationImmobilize) Networking.LocalPlayer.Immobilize(false);   // the bot can walk after a respawn
            if (debugMode) Debug.Log("[VRPhoneUI] Left the bridge station");
            // a respawn is the bot's way out of the no-exit station; the stand-up holds (3.6: nothing re-seats by itself), also
            // against an older burst's queued retries
            _seatWanted = false;
            _seatAs = 0;
        }
        
        // Who may seat the phone user or the bridge: the security manager's managers (instance owner, whitelisted masters
        // when enabled); without a security manager the manager's whitelisted players.
        private bool _u_IsStationManager(VRCPlayerApi player)
        {
            if (!Utilities.IsValid(player) || mqttManager == null) return false;
            UdonMQTTSecurityManager security = mqttManager._u_GetSecurityManager();
            if (security != null) return security._u_CanManage(player);
            return mqttManager._u_IsIngressPlayer(player);
        }
        
        public bool _u_HasStation()
        {
            return bridgeStation != null;
        }
        
        public bool _u_IsBridgeSeated()
        {
            return _inStation;
        }
        
        // 1 while the phone user sits, 2 while the bridge does, 0 when the station is free (3.6)
        public int _u_GetSeatedAs()
        {
            return _inStation ? _seatAs : 0;
        }
        
        public bool _u_CanLocalManageStation()
        {
            return _phoneRole || authorized || _u_IsStationManager(Networking.LocalPlayer);
        }
        
        // SEAT PHONE: the phone user into the station - locally when this client is it, otherwise as an event the phone user
        // validates (a manager or the bridge may order it).
        public bool _u_RequestSeatPhone()
        {
            if (bridgeStation == null || !_u_CanLocalManageStation()) return false;
            if (_phoneRole)
            {
                _u_StationBurst(1);
                return true;
            }
            if (Networking.IsClogged) return false;
            SendCustomNetworkEvent(NetworkEventTarget.Others, nameof(NetSeatPhone));
            return true;
        }
        
        // SEAT BRIDGE (3.6): the bridge client into the station the same way (until 3.5 this method seated the phone user).
        public bool _u_RequestSeatBridge()
        {
            if (bridgeStation == null || !_u_CanLocalManageStation()) return false;
            if (authorized)
            {
                _u_StationBurst(2);
                return true;
            }
            if (Networking.IsClogged) return false;
            SendCustomNetworkEvent(NetworkEventTarget.Others, nameof(NetSeatBridge));
            return true;
        }
        
        // A seat order from the helper (the MQTT commands t1 / t0, on the bridge): t1 seats the phone user (here when this client
        // is it, else over the network), t0 stands up whoever sits (here, or the seated client over the network).
        private void _u_OrderStation(bool seat)
        {
            if (seat)
            {
                if (_phoneRole) { _u_StationBurst(1); return; }
                if (Networking.IsClogged) return;
                SendCustomNetworkEvent(NetworkEventTarget.Others, nameof(NetSeatPhone));
                return;
            }
            if (_inStation || _seatWanted) { _u_LeaveStation(); return; }
            if (Networking.IsClogged) return;
            SendCustomNetworkEvent(NetworkEventTarget.Others, nameof(NetLeaveStation));
        }
        
        // Any client can send these; only the addressed client acts (the phone user, the bridge, the seated one), and only for a
        // player who may manage or for the bridge.
        [NetworkCallable(maxEventsPerSecond: 2)]
        public void NetSeatPhone()
        {
            if (!_phoneRole) return;
            VRCPlayerApi caller = NetworkCalling.CallingPlayer;
            if (!_u_IsStationManager(caller) && !_u_IsTrustedSender(caller)) return;
            _u_StationBurst(1);
        }
        
        [NetworkCallable(maxEventsPerSecond: 2)]
        public void NetSeatBridge()
        {
            if (!authorized) return;
            VRCPlayerApi caller = NetworkCalling.CallingPlayer;
            if (!_u_IsStationManager(caller) && !_u_IsTrustedSender(caller)) return;
            _u_StationBurst(2);
        }
        
        [NetworkCallable(maxEventsPerSecond: 2)]
        public void NetLeaveStation()
        {
            if (!_inStation && !_seatWanted) return;
            VRCPlayerApi caller = NetworkCalling.CallingPlayer;
            if (!_u_IsStationManager(caller) && !_u_IsTrustedSender(caller)) return;
            _u_LeaveStation();
        }
        
        #endregion
        
        #region Bridge presence (3.2)
        // Any message from the helper proves it is alive: refresh the bridge's deadline and, on the first one after silence,
        // tell everyone this client bridges. One event per transition, nothing periodic.
        private void _u_HelperAlive()
        {
            _resetToMaintenanceDeadline = Time.time + maintenanceTimeoutSeconds;
            if (!_bridgeOnline) _u_SetBridgeOnline(true);
        }
        
        // The bridge's own transitions: announce them and refresh the late-joiner snapshot.
        private void _u_SetBridgeOnline(bool on)
        {
            VRCPlayerApi local = Networking.LocalPlayer;
            _bridgeOnline = on;
            _bridgePlayerId = (on && Utilities.IsValid(local)) ? local.playerId : -1;
            _bridgePlayerIdSynced = _bridgePlayerId;
            if (debugMode) Debug.Log("[VRPhoneUI] Bridge " + (on ? "online" : "offline") + ": telling everyone");
            _u_SendBridgeState(on);
            _u_Serialize();
        }
        
        private void _u_SendBridgeState(bool on)
        {
            if (Networking.IsClogged)
            {
                _bridgeStatePending = true;
                _bridgeStatePendingValue = on;
                return;
            }
            _bridgeStatePending = false;
            NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, nameof(SyncBridgeState), on);
        }
        
        // The bridge's one presence event: its helper came alive (true) or was lost (false).
        [NetworkCallable(maxEventsPerSecond: 2)]
        public void SyncBridgeState(bool online)
        {
            VRCPlayerApi caller = NetworkCalling.CallingPlayer;
            if (!_u_IsTrustedSender(caller)) return;
            if (online) _u_NoteBridge(caller);
            else _u_BridgeLost("the bridge reported its helper offline");
        }
        
        // A trusted event from the bridge: remember who bridges. Late joiners who missed the online event learn it from the
        // first state they see.
        private void _u_NoteBridge(VRCPlayerApi caller)
        {
            if (authorized) return;
            int id = Utilities.IsValid(caller) ? caller.playerId : -1;
            if (id < 0) return;
            if (_bridgeOnline && _bridgePlayerId == id) return;
            _bridgeOnline = true;
            _bridgePlayerId = id;
            if (debugMode) Debug.Log("[VRPhoneUI] The bridge is " + caller.displayName + " (#" + id + ")");
        }
        
        // No bridge any more (it said so, it left, the role moved, or we stopped bridging): maintenance screen.
        private void _u_BridgeLost(string why)
        {
            if (!_bridgeOnline && _bridgePlayerId < 0) return;
            if (debugMode) Debug.Log("[VRPhoneUI] Bridge lost: " + why);
            _bridgeOnline = false;
            _bridgePlayerId = -1;
            _u_ShowMaintenance();
        }
        
        // Every tick, on every client (the main template calls it outside the authorized gate). The bridge: a pending
        // presence send and its helper deadline (also while already on the maintenance screen). Everyone else: is the
        // bridge player still here and still the ingress? OnPlayerLeft covers the normal case; this catches a missed
        // event and a role that moved.
        private void _u_BridgeTick()
        {
            if (authorized)
            {
                if (_bridgeStatePending) _u_SendBridgeState(_bridgeStatePendingValue);
                if (_bridgeOnline && !mqttManager.Online)
                {
                    // the UdonMQTT link itself is gone (pong timeout): the phone helper cannot reach us either, say so now
                    _resetToMaintenanceDeadline = -1f;
                    if (debugMode) Debug.LogWarning("[VRPhoneUI] UdonMQTT link lost");
                    _u_ShowMaintenance();
                    _u_SetBridgeOnline(false);
                }
                else if (_bridgeOnline && _resetToMaintenanceDeadline > 0f && Time.time > _resetToMaintenanceDeadline)
                {
                    _resetToMaintenanceDeadline = -1f;
                    if (debugMode) Debug.LogWarning("[VRPhoneUI] No helper message for " + maintenanceTimeoutSeconds + " s");
                    _u_ShowMaintenance();
                    _u_SetBridgeOnline(false);
                }
                return;
            }
            if (_snapshotPending && _u_IsTrustedSender(Networking.GetOwner(gameObject))) _u_ApplySnapshot();
            if (_bridgePlayerId < 0) return;
            VRCPlayerApi p = VRCPlayerApi.GetPlayerById(_bridgePlayerId);
            if (!Utilities.IsValid(p)) _u_BridgeLost("the bridge player left");
            else if (!_u_IsTrustedSender(p)) _u_BridgeLost("the bridge role moved");
        }
        
        // The main template's OnDeserialization lands here. The snapshot is trusted only while the bridge owns the object;
        // right after joining, this client's security manager may not know the ingress yet, so an untrusted snapshot is
        // kept pending and re-checked every tick until the owner is trusted (or the next snapshot replaces it).
        private void _u_OnSnapshot()
        {
            if (authorized)
            {
                _snapshotPending = false;   // the bridge applies nobody's snapshot
                return;
            }
            if (_u_IsTrustedSender(Networking.GetOwner(gameObject))) _u_ApplySnapshot();
            else
            {
                _snapshotPending = true;
                if (debugMode) Debug.Log("[VRPhoneUI] Snapshot from an owner not known as the bridge: kept pending");
            }
        }
        
        private void _u_ApplySnapshot()
        {
            _snapshotPending = false;
            _u_OnBridgeSnapshot(_bridgePlayerIdSynced);
            if (_activeScreenIndexSynced >= 0 && _activeFrameIndexSynced >= 0)
            {
                SetActiveByIndex(_activeScreenIndexSynced, _activeFrameIndexSynced);
                _u_OnDeserialization();
            }
        }
        
        // For other behaviours (panels, debuggers): is the phone's bridge online, and who bridges?
        public bool _u_IsBridgeOnline()
        {
            return _bridgeOnline;
        }
        
        public int _u_GetBridgePlayerId()
        {
            return _bridgePlayerId;
        }
        
        public string _u_GetBridgeName()
        {
            if (_bridgePlayerId < 0) return "";
            VRCPlayerApi p = VRCPlayerApi.GetPlayerById(_bridgePlayerId);
            return Utilities.IsValid(p) ? p.displayName : "";
        }
        
        private void _u_OnBridgePlayerLeft(VRCPlayerApi player)
        {
            if (authorized || _bridgePlayerId < 0 || player == null) return;
            if (player.playerId == _bridgePlayerId) _u_BridgeLost("the bridge player left");
        }
        
        // Late joiners: the bridge's snapshot names the bridge (-1 while its helper is offline).
        private void _u_OnBridgeSnapshot(int bridgePlayerId)
        {
            if (authorized) return;
            if (bridgePlayerId < 0)
            {
                _u_BridgeLost("the snapshot says the bridge is offline");
                return;
            }
            VRCPlayerApi p = VRCPlayerApi.GetPlayerById(bridgePlayerId);
            if (Utilities.IsValid(p)) _u_NoteBridge(p);
        }
        #endregion
        
        private bool _u_CanDispatch()
        {
            return authorized;
        }
        
        public void _u_MQTTSubscribedTopic()  { _u_OnMQTTConnected(); }
        public void _u_MQTTResubscribedTopic() { _u_OnMQTTConnected(); }
        
        private void _u_OnMQTTConnected()
        {
            subscribed = true;
            _subscribeAttempted = false;
            float now = Time.time;
            _resetRetryDeadline        = now + 15f;
            _controllerHeartbeatDeadline = now + CONTROLLER_HEARTBEAT_INTERVAL;
            _u_OnMQTTSubscribed();
        }
        
        public void _u_MQTTUnsubscribedTopic()
        {
            subscribed = false;
            _resetRetryDeadline        = -1f;
            _controllerHeartbeatDeadline = -1f;
        }
        
        public void _u_HelperReconnected()
        {
            subscribed = false;
            _subscribeAttempted = false;
            _resetRetryDeadline = -1f;
        }
        
        // Tag wire format (TicTacToe v3 pattern — no JSON parse on the hot receive path):
        //   "h"                            heartbeat reply, pure liveness signal
        //   "s<packed>,<caller>,<message>" state message; packed bits 0-3 = state code,
        //                                  4-7 = flags (reserved), 8-19 = duration s (reserved);
        //                                  caller = display name or number (comma-free),
        //                                  message = free text, last field, may contain commas
        // State codes: 0 idle, 1 dial, 2 inc, 3 ring, 4 call, 5 busy, 6 end, 7 dtmf,
        //              8 rst, 9 sip, 10 xfer, 11 conf, 12 alost, 13 aok (hb = bare "h")
        public void _u_MQTTDataReceived()
        {
            if (authorized)
            {
                if (debugMode) Debug.Log("[VRPhoneUI] MQTT Data received: " + mqttData);
                string data = mqttData;
                if (data.Length > 0)
                {
                    char tag = data[0];
                    if (tag == 'h')
                    {
                        _u_HelperAlive();
                        _u_OnMQTTStateMessage("hb", "", "");
                    }
                    else if (tag == 's')
                    {
                        string rest = data.Substring(1);
                        string packedStr = rest;
                        string caller = "";
                        string message = "";
                        int comma = rest.IndexOf(',');
                        if (comma >= 0)
                        {
                            packedStr = rest.Substring(0, comma);
                            string tail = rest.Substring(comma + 1);
                            int comma2 = tail.IndexOf(',');
                            if (comma2 >= 0)
                            {
                                caller = tail.Substring(0, comma2);
                                message = tail.Substring(comma2 + 1);
                            }
                            else
                            {
                                caller = tail;
                            }
                        }
                        int packed = 0;
                        if (int.TryParse(packedStr, out packed))
                        {
                            string state = "";
                            switch (packed & 0xF)
                            {
                                case 0:  state = "idle";  break;
                                case 1:  state = "dial";  break;
                                case 2:  state = "inc";   break;
                                case 3:  state = "ring";  break;
                                case 4:  state = "call";  break;
                                case 5:  state = "busy";  break;
                                case 6:  state = "end";   break;
                                case 7:  state = "dtmf";  break;
                                case 8:  state = "rst";   break;
                                case 9:  state = "sip";   break;
                                case 10: state = "xfer";  break;
                                case 11: state = "conf";  break;
                                case 12: state = "alost"; break;
                                case 13: state = "aok";   break;
                            }
                            if (state.Length > 0)
                            {
                                if (debugMode) Debug.Log($"[VRPhoneUI] MQTT state update: state='{state}' caller='{caller}'");
                                _u_HelperAlive();
                                _u_OnMQTTStateMessage(state, caller, message);
                            }
                            else { if (debugMode) Debug.LogError("[VRPhoneUI] Unknown state code in: " + data); }
                        }
                        else { if (debugMode) Debug.LogError("[VRPhoneUI] Bad packed state payload: " + data); }
                    }
                    else if (tag == 't')
                    {
                        // the bridge station over MQTT (3.4): t1 = seat the bridge, t0 = let it stand up. An operator's command on
                        // the state topic; it says nothing about the phone helper's liveness, so no _u_HelperAlive here.
                        if (data.Length > 1 && data[1] == '1') _u_OrderStation(true);
                        else if (data.Length > 1 && data[1] == '0') _u_OrderStation(false);
                        else { if (debugMode) Debug.LogError("[VRPhoneUI] Bad station payload: " + data); }
                    }
                    else { if (debugMode) Debug.LogError("[VRPhoneUI] Unknown wire tag in: " + data); }
                }
            }
        }
        
        private void _u_SentInput(string data)
        {
            if (authorized)
                mqttManager._u_MQTTPublish(mqttPublishTopic, data, false);
        }
        
        #if UNITY_EDITOR
        public void _u_EditorRefreshConnection()
        {
            editorSubscribed        = subscribed;
            editorMqttPublishTopic  = mqttPublishTopic;
            editorMqttStateTopic    = mqttStateTopic;
            editorBridgeOnline      = _bridgeOnline;
            editorBridgePlayerId    = _bridgePlayerId;
            editorInStation         = _inStation;
        }
        #endif
                

        
        private void _u_OnStart()
        {
            _u_RefreshPhonebookDisplay();
        }
        
        private void _u_OnMQTTSubscribed()
        {
            _u_PublishDiscovery();
            _u_SentInput("R"); // reset command (tag wire format)
        }
        
        private void _u_OnDiscoveryHeartbeat()
        {
            _u_PublishDiscovery();
        }
        
        private void _u_OnControllerHeartbeat()
        {
            _u_SentInput("h"); // heartbeat command (tag wire format)
        }
        
        private void _u_OnResetRetry()
        {
            _u_SentInput("R"); // reset command (tag wire format)
        }
        
        private void _u_PublishDiscovery()
        {
            // Tag discovery format: p<state topic>,<command topic>,<player name> — name last so it
            // is unrestricted; a tag discovery also tells the helper app to answer in tag format.
            string discovery = "p" + mqttStateTopic + "," + mqttPublishTopic + "," + _localDisplayName;
            if (debugMode) Debug.Log("[VRPhoneUI] Published discovery: " + discovery + " -> " + mqttDiscoveryTopic);
            mqttManager._u_MQTTPublish(mqttDiscoveryTopic, discovery, false);
            _discoveryHeartbeatDeadline = Time.time + DISCOVERY_HEARTBEAT_INTERVAL;
        }
        
        // The main template's deadline ran out (the bridge only since 3.2: nobody else keeps a timer). The bridge tells
        // everyone its helper is gone with one presence event instead of pushing the maintenance screen.
        private void _u_OnMaintenanceReverted()
        {
            _u_Set_NumberField("");
            _u_Set_StatusField("");
            isRinging = false;
            _dialEnabled = true;
            if (authorized && _bridgeOnline)
                _u_SetBridgeOnline(false);
        }
        
        // The maintenance screen, locally: receivers when the bridge is lost, the bridge when its helper is.
        private void _u_ShowMaintenance()
        {
            SetActiveByIndex(maintenanceModeScreenIndex, maintenanceModeFrameIndex);
            _u_Set_NumberField("");
            _u_Set_StatusField("");
            isRinging = false;
            _dialEnabled = true;
        }
        
        private void _u_OnDeserialization()
        {
            _u_Set_StatusField(_syncedStatusField);
            _u_Set_NumberField(_syncedNumberField);
            if (!string.IsNullOrEmpty(_syncedPhonebookData))
            {
                _u_ParsePhonebook(_syncedPhonebookData);
                _u_RefreshPhonebookDisplay();
            }
        }
        
        
        private void _u_OnMQTTStateMessage(string state, string caller, string message = "")
        {
            string timestamp = DateTime.Now.ToString("HH:mm");
            // Navigate to the atlas-defined frame for this state (no-op if state has no mqttState mapping).
            _u_NavigateByMQTTState(state);
            // Compact wire states (s):
            // "dial" (dialing) / "inc" (incoming) / "ring" (ringing) / "call" (in call) / "busy" / "end" (ended) / "idle"
            // "rst" (reset) / "hb" (heartbeat) / "conf" (conference) / "xfer" (transfer)
            // "dtmf" / "sip" (sip message) / "alost" (audio lost) / "aok" (audio restored) — status-only, no screen change
            switch(state) {
                    case "sip":
                        if (debugMode) Debug.Log($"[VRPhoneUI] Received SIP message from '{caller}': '{message}'");
                        _u_AddTo_StatusField($"{timestamp}: Service Message: {message}");
                        _u_BroadcastCallState();
                        break;
                    case "dtmf":
                        if (debugMode) Debug.Log($"[VRPhoneUI] Received DTMF input '{caller}'");
                        _u_AddTo_StatusField($"{timestamp}: Received DTMF: {caller}");
                        _u_BroadcastCallState();
                        break;
                    case "dial":
                        if (debugMode) Debug.Log($"[VRPhoneUI] Dialing number '{caller}'");
                        _u_AddTo_StatusField($"{timestamp}: Dialing {caller}");
                        _u_BroadcastCallState();
                        break;
                    case "inc":
                        if (debugMode) Debug.Log($"[VRPhoneUI] Incoming call from '{caller}'");
                        _u_AddTo_StatusField($"{timestamp}: Incoming call from {caller}");
                        _u_BroadcastCallState();
                        incomingCall = true;
                        _dialEnabled = false;
                        break;
                    case "ring":
                        if (debugMode) Debug.Log($"[VRPhoneUI] Ringing call with '{caller}'");
                        _u_AddTo_StatusField($"{timestamp}: Ringing {caller}");
                        _u_BroadcastCallState();
                        inCall = false;
                        isRinging = true;
                        _dialEnabled = false;
                        break;
                    case "call":
                        if (debugMode) Debug.Log($"[VRPhoneUI] In call with '{caller}'");
                        _u_AddTo_StatusField($"{timestamp}: In Call with {caller}");
                        _u_BroadcastCallState();
                        inCall = true;
                        incomingCall = false;
                        isRinging = false;
                        _dialEnabled = false;
                        break;
                    case "busy":
                        if (debugMode) Debug.Log($"[VRPhoneUI] Call with '{caller}' is busy");
                        _u_AddTo_StatusField($"{timestamp}: Call with {caller} is busy");
                        _u_BroadcastCallState();
                        incomingCall = false;
                        isRinging = false;
                        _dialEnabled = true;
                        break;
                    case "end":
                        if (debugMode) Debug.Log($"[VRPhoneUI] Call with '{caller}' ended");
                        _u_Set_NumberField("");
                        _u_AddTo_StatusField($"{timestamp}: Call with {caller} ended");
                        _u_BroadcastCallState();
                        inCall = false;
                        incomingCall = false;
                        isRinging = false;
                        _dialEnabled = true;
                        break;
                    case "idle":
                        if (debugMode) Debug.Log($"[VRPhoneUI] Resetting to idle");
                        _u_AddTo_StatusField($"{timestamp}: VR Phone ready");
                        _u_BroadcastCallState();
                        inCall = false;
                        incomingCall = false;
                        isRinging = false;
                        _dialEnabled = true;
                        break;
                    case "conf":
                        if (debugMode) Debug.Log($"[VRPhoneUI] Transfering to a conference at {caller}");
                        _u_Set_NumberField(caller);
                        _u_AddTo_StatusField($"{timestamp}: Creating conference {caller}");
                        _u_BroadcastCallState();
                        break;
                    case "xfer":
                        if (debugMode) Debug.Log($"[VRPhoneUI] Call transferred to '{caller}'");
                        _u_AddTo_StatusField($"{timestamp}: Call transferred to {caller}");
                        _u_BroadcastCallState();
                        break;
                    case "alost":
                        if (debugMode) Debug.Log($"[VRPhoneUI] Audio device lost");
                        _u_AddTo_StatusField($"{timestamp}: Audio lost, please wait");
                        _u_BroadcastCallState();
                        break;
                    case "aok":
                        if (debugMode) Debug.Log($"[VRPhoneUI] Audio restored");
                        _u_AddTo_StatusField($"{timestamp}: Audio restored");
                        _u_BroadcastCallState();
                        break;
                    case "rst":
                        if (debugMode) Debug.Log($"[VRPhoneUI] Resetting VR Phone");
                        _u_Set_NumberField("");
                        _u_Set_StatusField($"{timestamp}: VR Phone initialized, resetting to idle state");
                        _u_BroadcastCallState();
                        _resetRetryDeadline = -1f;
                        inCall = false;
                        incomingCall = false;
                        isRinging = false;
                        _dialEnabled = true;
                        break;
                    case "hb":
                        if (debugMode) Debug.Log($"[VRPhoneUI] Heartbeat received from controller");
                        // Recover from a transient maintenance revert: a heartbeat means the controller is
                        // alive again, so if we're stuck on the maintenance screen with no active call,
                        // return to idle instead of waiting for the next reset. The leading screen check
                        // short-circuits on the common (not-on-maintenance) path. 3.2: the heartbeat itself
                        // is local to the bridge; only this screen change is broadcast.
                        if (activeScreenIndex == maintenanceModeScreenIndex && !inCall && !incomingCall && !isRinging)
                        {
                            if (debugMode) Debug.Log($"[VRPhoneUI] Heartbeat while on maintenance screen, returning to idle");
                            SetActiveByIndex(mainScreenIndex, idleFrameIndex);
                            _u_AddTo_StatusField($"{timestamp}: VR Phone ready");
                            _dialEnabled = true;
                            _u_BroadcastCallState();
                        }
                        break;
            }
            if (debugMode) Debug.Log($"[VRPhoneUI] Call state: {state} caller='{caller}'");
        }
        
        private void _u_BroadcastCallState()
        {
            if (Networking.IsClogged)
            {
                _callStateSyncPending = true;
            }
            else
            {
                _callStateSyncPending = false;
                NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, nameof(SyncCallState), (activeScreenIndex << 8) | activeFrameIndex, _syncedStatusField, _syncedNumberField);
            }
        }
        
        private void _u_BroadcastPhonebook()
        {
            if (Networking.IsClogged)
            {
                _phonebookSyncPending = true;
            }
            else
            {
                _phonebookSyncPending = false;
                NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, nameof(SyncPhonebook), _syncedPhonebookData);
            }
        }
        
        // Screen and frame index travel packed into one int (screen << 8 | frame) — one
        // parameter copy less per event on every player (TicTacToe v3 packing pattern).
        [NetworkCallable(maxEventsPerSecond: 5)]
        public void SyncCallState(int packedNav, string statusField, string numberField) {
            // only the client the UdonMQTT Manager names as the ingress drives the call state (3.1)
            VRCPlayerApi caller = NetworkCalling.CallingPlayer;
            if (!_u_IsTrustedSender(caller))
                return;
            _u_NoteBridge(caller);   // 3.2: a state from the bridge means it is online (late joiners may have missed the announcement)
            _u_CallStateSync(packedNav >> 8, packedNav & 0xFF, statusField, numberField);
        }
        
        // 3.2: no maintenance deadline here - receivers track the bridge player instead of timing out on silence
        private void _u_CallStateSync(int activeScreen, int activeFrame, string statusField = "", string numberField = "")
        {
            SetActiveByIndex(activeScreen, activeFrame);
            _u_Set_StatusField(statusField);
            _u_Set_NumberField(numberField);
        }
        
        public override void OnStringLoadSuccess(IVRCStringDownload result)
        {
            string data = result.Result;
            if (debugMode) Debug.Log($"[VRPhoneUI] Phonebook downloaded ({data.Length} chars)");
            // Parse and broadcast only what is new, so the periodic refresh does not resend the same phonebook to all
            // players every minute. New = not what the contact arrays hold, or not what the synced copy holds.
            if (data != _parsedPhonebookData || data != _syncedPhonebookData)
            {
                _syncedPhonebookData = data;
                _u_ParsePhonebook(data);
                _u_RefreshPhonebookDisplay();
                _u_BroadcastPhonebook();
            }
        }
        
        public override void OnStringLoadError(IVRCStringDownload result)
        {
            if (debugMode) Debug.LogError($"[VRPhoneUI] Phonebook download failed ({result.ErrorCode}): {result.Error}");
            // No special retry handling: the next periodic refresh (PHONEBOOK_REFRESH_INTERVAL) tries again.
        }
        
        [NetworkCallable(maxEventsPerSecond: 1)]
        public void SyncPhonebook(string data)
        {
            VRCPlayerApi caller = NetworkCalling.CallingPlayer;
            if (!_u_IsTrustedSender(caller))
                return;
            _u_NoteBridge(caller);
            _u_ParsePhonebook(data);
            _u_RefreshPhonebookDisplay();
        }
        
        [NetworkCallable(maxEventsPerSecond: 8)]
        public void ReceiveDigit(string digit)
        {
            _u_Add_DigitToNumberField(digit);
        }
        
        // True when the contact's number went into the number field.
        private bool _u_HandlePhonebookContact(int index)
        {
            if (index < 0 || phonebookNumbers == null || index >= phonebookNumbers.Length) return false;
            string number = phonebookNumbers[index];
            if (string.IsNullOrEmpty(number)) return false;
            if (inCall)
            {
                if (conferenceEnabled)
                {
                    _u_SentInput("f" + number); // startconference command (tag wire format)
                }
                return false;
            }
            _u_Set_NumberField(number);
            return true;
        }
        
        private void _u_ParsePhonebook(string data)
        {
            _parsedPhonebookData = data;
            string[] lines = data.Split('\n');
            int count = Mathf.Min(lines.Length, 5);
            for (int i = 0; i < 5; i++) { phonebookNames[i] = ""; phonebookNumbers[i] = ""; }
            for (int i = 0; i < count; i++)
            {
                string line = lines[i].Trim();
                if (string.IsNullOrEmpty(line)) continue;
                int tab = line.IndexOf('\t');
                if (tab >= 0)
                {
                    phonebookNames[i]   = line.Substring(0, tab);
                    phonebookNumbers[i] = line.Substring(tab + 1);
                }
                else
                {
                    phonebookNames[i]   = line;
                    phonebookNumbers[i] = "";
                }
            }
        }
        
        private void _u_RefreshPhonebookDisplay()
        {
            int len = phonebookNames != null ? phonebookNames.Length : 0;
            _u_Set_Main_Screen_PhonebookContact0(len > 0 ? phonebookNames[0] : "");
            _u_Set_Main_Screen_PhonebookContact1(len > 1 ? phonebookNames[1] : "");
            _u_Set_Main_Screen_PhonebookContact2(len > 2 ? phonebookNames[2] : "");
            _u_Set_Main_Screen_PhonebookContact3(len > 3 ? phonebookNames[3] : "");
            _u_Set_Main_Screen_PhonebookContact4(len > 4 ? phonebookNames[4] : "");
        }
        #if UNITY_EDITOR
        public void _u_EditorRefreshCallState()
        {
            editorInCall       = inCall;
            editorIncomingCall = incomingCall;
            editorIsRinging    = isRinging;
        }
        #endif
                

        
        private void _u_NavigateByMQTTState(string state)
        {
            switch (state)
            {
                case "idle": SetActiveByIndex(mainScreenIndex, idleFrameIndex); break;
                case "rst": SetActiveByIndex(mainScreenIndex, idleFrameIndex); break;
                case "conf": SetActiveByIndex(mainScreenIndex, idleFrameIndex); break;
                case "dial": SetActiveByIndex(mainScreenIndex, dialingFrameIndex); break;
                case "inc": SetActiveByIndex(mainScreenIndex, incomingFrameIndex); break;
                case "call": SetActiveByIndex(mainScreenIndex, inCallFrameIndex); break;
                case "end": SetActiveByIndex(mainScreenIndex, callEndedFrameIndex); break;
                case "maintenance": SetActiveByIndex(maintenanceModeScreenIndex, maintenanceModeFrameIndex); break;
            }
        }
                

        #endregion
        #region Screen Group Visibility
        private void _u_UpdateScreenGroupVisibility()
        {
            if (_screenGroups == null) return;
            for (int i = 0; i < _screenGroups.Length; i++)
            {
                if (_screenGroups[i] == null) continue;
                _screenGroups[i].SetActive(i == activeScreenIndex);
            }
        }
        #endregion

        #region Button Flash
        private void _u_FlashButton(float xMin, float yMin, float xMax, float yMax)
        {
            _flashCount++;
            mpb.SetFloat(P_InvertEnable, 1f);
            mpb.SetVector(P_InvertRect, new Vector4(xMin, yMin, xMax, yMax));
            targetRenderer.SetPropertyBlock(mpb);
            SendCustomEventDelayedSeconds(nameof(_u_ClearButtonFlash), buttonFlashDuration);
        }

        public void _u_ClearButtonFlash()
        {
            _flashCount--;
            if (_flashCount <= 0)
            {
                _flashCount = 0;
                mpb.SetFloat(P_InvertEnable, 0f);
                targetRenderer.SetPropertyBlock(mpb);
            }
        }
        #endregion

        #region Screen Navigation
        private void SetActiveByIndex(int screenIndex, int frameIndex)
        {
            // Index fields default to -1 until the Canvas Builder binds them; a disabled or
            // not-yet-rebuilt screen must not index into the UV/offset arrays.
            if (screenIndex >= 0 && frameIndex >= 0)
            {
                activeScreenIndex = screenIndex;
                activeFrameIndex = frameIndex;
                _activeScreenIndexSynced = activeScreenIndex;
                _activeFrameIndexSynced = activeFrameIndex;
                _u_UpdateScreenGroupVisibility();
                ApplyVisuals();
            }
        }
        #endregion
    }
}
