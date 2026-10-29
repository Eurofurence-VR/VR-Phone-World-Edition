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

        [SerializeField, Tooltip("Display names of players authorised to drive this phone.")]
        private string[] whitelistedUsers = new string[] { "VR Phone", "EurofurenceVR" };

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
        #endregion
#if UNITY_EDITOR
        [NonSerialized] public bool   editorSubscribed;
        [NonSerialized] public string editorMqttPublishTopic = "";
        [NonSerialized] public string editorMqttStateTopic   = "";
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
            }
            else
            {
                if (authorized) _u_ScheduleSync();
            }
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
            if (_activeScreenIndexSynced >= 0 && _activeFrameIndexSynced >= 0)
            {
                _resetToMaintenanceDeadline = Time.time + maintenanceTimeoutSeconds;
                SetActiveByIndex(_activeScreenIndexSynced, _activeFrameIndexSynced);
                _u_OnDeserialization();
                                }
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
                        _u_HandlePhonebookContact(0);
                        if (Networking.IsClogged) { }
                        else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceivePhonebook", 0);
                        break;

                    case "PhonebookButton1":
                        _u_HandlePhonebookContact(1);
                        if (Networking.IsClogged) { }
                        else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceivePhonebook", 1);
                        break;

                    case "PhonebookButton2":
                        _u_HandlePhonebookContact(2);
                        if (Networking.IsClogged) { }
                        else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceivePhonebook", 2);
                        break;

                    case "PhonebookButton3":
                        _u_HandlePhonebookContact(3);
                        if (Networking.IsClogged) { }
                        else NetworkCalling.SendCustomNetworkEvent((IUdonEventReceiver)this, NetworkEventTarget.Others, "ReceivePhonebook", 3);
                        break;

                    case "PhonebookButton4":
                        _u_HandlePhonebookContact(4);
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
                

        

        

        

        
        private bool IsUserWhitelisted(string displayName)
        {
            return Array.IndexOf(whitelistedUsers, displayName) != -1;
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
        
            if (IsUserWhitelisted(_localDisplayName))
                authorized = true;
        
            activeScreenIndex = maintenanceModeScreenIndex >= 0 ? maintenanceModeScreenIndex : 0;
            activeFrameIndex  = maintenanceModeFrameIndex  >= 0 ? maintenanceModeFrameIndex  : 0;
        }
        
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
                        _resetToMaintenanceDeadline = Time.time + maintenanceTimeoutSeconds;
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
                                _resetToMaintenanceDeadline = Time.time + maintenanceTimeoutSeconds;
                                _u_OnMQTTStateMessage(state, caller, message);
                            }
                            else { if (debugMode) Debug.LogError("[VRPhoneUI] Unknown state code in: " + data); }
                        }
                        else { if (debugMode) Debug.LogError("[VRPhoneUI] Bad packed state payload: " + data); }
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
        
        private void _u_OnMaintenanceReverted()
        {
            _u_Set_NumberField("");
            _u_Set_StatusField("");
            isRinging = false;
            _dialEnabled = true;
            if (authorized)
                _u_BroadcastCallState();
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
                        // short-circuits on the common (not-on-maintenance) path.
                        if (activeScreenIndex == maintenanceModeScreenIndex && !inCall && !incomingCall && !isRinging)
                        {
                            if (debugMode) Debug.Log($"[VRPhoneUI] Heartbeat while on maintenance screen, returning to idle");
                            SetActiveByIndex(mainScreenIndex, idleFrameIndex);
                            _u_AddTo_StatusField($"{timestamp}: VR Phone ready");
                            _dialEnabled = true;
                        }
                        _u_BroadcastCallState();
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
            if (!IsUserWhitelisted(NetworkCalling.CallingPlayer.displayName))
                return;
            _u_CallStateSync(packedNav >> 8, packedNav & 0xFF, statusField, numberField);
        }
        
        private void _u_CallStateSync(int activeScreen, int activeFrame, string statusField = "", string numberField = "")
        {
            _resetToMaintenanceDeadline = Time.time + maintenanceTimeoutSeconds;
            SetActiveByIndex(activeScreen, activeFrame);
            _u_Set_StatusField(statusField);
            _u_Set_NumberField(numberField);
        }
        
        public override void OnStringLoadSuccess(IVRCStringDownload result)
        {
            string data = result.Result;
            if (debugMode) Debug.Log($"[VRPhoneUI] Phonebook downloaded ({data.Length} chars)");
            // Only parse and broadcast when the content actually changed; the periodic
            // refresh would otherwise resend an identical phonebook to all players every minute.
            if (data != _syncedPhonebookData)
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
            if (!IsUserWhitelisted(NetworkCalling.CallingPlayer.displayName))
                return;
            _u_ParsePhonebook(data);
            _u_RefreshPhonebookDisplay();
        }
        
        [NetworkCallable(maxEventsPerSecond: 8)]
        public void ReceiveDigit(string digit)
        {
            _u_Add_DigitToNumberField(digit);
        }
        
        private void _u_HandlePhonebookContact(int index)
        {
            if (index < 0 || phonebookNumbers == null || index >= phonebookNumbers.Length) return;
            string number = phonebookNumbers[index];
            if (string.IsNullOrEmpty(number)) return;
            if (inCall)
            {
                if (conferenceEnabled)
                {
                    _u_SentInput("f" + number); // startconference command (tag wire format)
                }
            }
            else
            {
                _u_Set_NumberField(number);
            }
        }
        
        private void _u_ParsePhonebook(string data)
        {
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
