using System.Collections.Generic;
using System.Reflection;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using OTTLabs.UIBuilder;

namespace OTTLabs.VRPhone.Editor
{
    public class VRPhoneDebugWindow : EditorWindow
    {
        // -- State ------------------------------------------------------------
        private GameObject _pinned;
        private bool _followSelection = true;
        private Vector2 _scroll;

        // Foldouts
        private bool _foldRenderers   = true;
        private bool _foldCanvas      = true;
        private bool _foldVRPhone     = true;
        private bool _foldHierarchy   = true;
        private bool _foldRuntime     = true;
        private bool _foldMqttMgr    = true;
        private bool _foldProfiler    = true;

        // Cached UdonMQTTEditorDriver type (different assembly -- accessed via reflection)
        private static System.Type _driverType;

        private static System.Type DriverType
        {
            get
            {
                if (_driverType != null) return _driverType;
                foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
                {
                    var t = asm.GetType("UdonMQTTEditorDriver");
                    if (t != null) { _driverType = t; break; }
                }
                return _driverType;
            }
        }

        // Profiler recorders
        private ProfilerRecorder _recMainThread;
        private ProfilerRecorder _recRenderThread;
        private ProfilerRecorder _recGpuFrame;
        private ProfilerRecorder _recDrawCalls;
        private ProfilerRecorder _recBatches;
        private ProfilerRecorder _recSetPass;
        private ProfilerRecorder _recTris;
        private ProfilerRecorder _recVerts;
        private ProfilerRecorder _recGcAlloc;
        private ProfilerRecorder _recTotalMem;

        // Frametime sparkline ring buffer
        private const int k_SparklineSize = 128;
        private readonly float[] _frametimeHistory = new float[k_SparklineSize];
        private int _frametimeHead = 0;
        private Texture2D _sparklineTex;

        // Cached data (refreshed on demand)
        private List<RendererInfo>   _renderers   = new();
        private List<CanvasInfo>     _canvases    = new();
        private List<GraphicInfo>    _graphics    = new();
        private List<VRPhoneInfo>    _vrPhones    = new();
        private HierarchyStats       _stats;
        private GameObject           _lastTarget;
        private bool                 _dirty = true;

        // Reusable MPB for reading renderer property blocks
        private MaterialPropertyBlock _tmpMpb;

        // -- Data structs -----------------------------------------------------

        private struct RendererInfo
        {
            public Renderer   renderer;
            public string     meshName;
            public int        triangles;
            public int        vertices;
            public int        subMeshCount;
            public Material[] materials;
            public bool       gpuInstancing;
            public bool       staticBatching;
        }

        private struct CanvasInfo
        {
            public Canvas canvas;
            public int    graphicCount;
            public int    raycastCount;
            public int    buttonCount;
            public int    inputFieldCount;
            public int    scrollbarCount;
        }

        private struct GraphicInfo
        {
            public Graphic graphic;
            public string  typeName;
            public bool    raycastTarget;
            public Color   color;
        }

        private struct VRPhoneInfo
        {
            public OTTUICanvasBuilder builder;
            public OTTUIAtlasLayout   layout;
            public int                    screenCount;
            public int                    totalFrames;
            public int                    totalInteractables;
        }

        private struct HierarchyStats
        {
            public int totalObjects;
            public int activeObjects;
            public int totalComponents;
            public int rendererCount;
            public int canvasCount;
            public int buttonCount;
            public int imageCount;
            public int vrPhoneBuilderCount;
        }

        // -- Open -------------------------------------------------------------

        [MenuItem("OTT Labs/VRPhone/OTT Debugger")]
        public static void Open()
        {
            var w = GetWindow<VRPhoneDebugWindow>("OT&T Debugger");
            w.minSize = new Vector2(380, 300);
        }

        // -- Unity callbacks ---------------------------------------------------

        private void OnEnable()
        {
            Selection.selectionChanged += OnSelectionChanged;
            EditorApplication.update   += OnEditorUpdate;

            // k_SampleCount = 1 is fine; we maintain our own history ring buffer
            _recMainThread   = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread",       1);
            _recRenderThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Render Thread",     1);
            _recGpuFrame     = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "GPU Frame Time",    1);
            _recDrawCalls    = ProfilerRecorder.StartNew(ProfilerCategory.Render,   "Draw Calls Count",  1);
            _recBatches      = ProfilerRecorder.StartNew(ProfilerCategory.Render,   "Batches Count",     1);
            _recSetPass      = ProfilerRecorder.StartNew(ProfilerCategory.Render,   "SetPass Calls Count", 1);
            _recTris         = ProfilerRecorder.StartNew(ProfilerCategory.Render,   "Triangles Count",   1);
            _recVerts        = ProfilerRecorder.StartNew(ProfilerCategory.Render,   "Vertices Count",    1);
            _recGcAlloc      = ProfilerRecorder.StartNew(ProfilerCategory.Memory,   "GC Allocated In Frame", 1);
            _recTotalMem     = ProfilerRecorder.StartNew(ProfilerCategory.Memory,   "Total Used Memory", 1);

            _dirty = true;
        }

        private void OnDisable()
        {
            Selection.selectionChanged -= OnSelectionChanged;
            EditorApplication.update   -= OnEditorUpdate;

            _recMainThread.Dispose();
            _recRenderThread.Dispose();
            _recGpuFrame.Dispose();
            _recDrawCalls.Dispose();
            _recBatches.Dispose();
            _recSetPass.Dispose();
            _recTris.Dispose();
            _recVerts.Dispose();
            _recGcAlloc.Dispose();
            _recTotalMem.Dispose();

            if (_sparklineTex != null) DestroyImmediate(_sparklineTex);
        }

        private void OnSelectionChanged()
        {
            if (_followSelection) _dirty = true;
            Repaint();
        }

        // Repaint every frame in play mode so live data stays current; always tick sparkline
        private void OnEditorUpdate()
        {
            if (_recMainThread.Valid && _recMainThread.LastValue > 0)
            {
                float ms = _recMainThread.LastValue * 1e-6f; // nanoseconds -> ms
                _frametimeHistory[_frametimeHead] = ms;
                _frametimeHead = (_frametimeHead + 1) % k_SparklineSize;
            }

            if (Application.isPlaying) Repaint();
        }

        private void OnGUI()
        {
            // -- Toolbar ------------------------------------------------------
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            _followSelection = GUILayout.Toggle(_followSelection, "Follow Selection", EditorStyles.toolbarButton, GUILayout.Width(120));

            GUI.enabled = !_followSelection;
            EditorGUI.BeginChangeCheck();
            var newPin = (GameObject)EditorGUILayout.ObjectField(_pinned, typeof(GameObject), true);
            if (EditorGUI.EndChangeCheck()) { _pinned = newPin; _dirty = true; }
            GUI.enabled = true;

            if (GUILayout.Button("Refresh", EditorStyles.toolbarButton, GUILayout.Width(60)))
                _dirty = true;
            EditorGUILayout.EndHorizontal();

            // -- Resolve target ------------------------------------------------
            var target = _followSelection ? Selection.activeGameObject : _pinned;

            if (target == null)
            {
                EditorGUILayout.HelpBox("Select a GameObject in the Scene or Hierarchy.", MessageType.Info);
                return;
            }

            if (target != _lastTarget || _dirty)
                Rebuild(target);

            // -- Scroll view ---------------------------------------------------
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            DrawTargetHeader(target);

            // Runtime + profiler sections first when in play mode so they're immediately visible
            if (Application.isPlaying)
            {
                DrawRuntimeSection(target);
                DrawProfilerSection();
            }

            DrawRenderersSection();
            DrawCanvasSection();
            DrawVRPhoneSection();
            DrawHierarchySection();

            EditorGUILayout.EndScrollView();
        }

        // -- Rebuild cache -----------------------------------------------------

        private void Rebuild(GameObject root)
        {
            _lastTarget = root;
            _dirty      = false;

            _renderers.Clear();
            _canvases.Clear();
            _graphics.Clear();
            _vrPhones.Clear();
            _stats = default;

            var all = root.GetComponentsInChildren<Transform>(includeInactive: true);
            _stats.totalObjects = all.Length;

            foreach (var t in all)
            {
                if (t.gameObject.activeInHierarchy) _stats.activeObjects++;
                var comps = t.GetComponents<Component>();
                _stats.totalComponents += comps.Length;
                foreach (var c in comps)
                {
                    if (c is Renderer)              _stats.rendererCount++;
                    if (c is Canvas)                _stats.canvasCount++;
                    if (c is Button)                _stats.buttonCount++;
                    if (c is Image)                 _stats.imageCount++;
                    if (c is OTTUICanvasBuilder) _stats.vrPhoneBuilderCount++;
                }
            }

            foreach (var r in root.GetComponentsInChildren<Renderer>(includeInactive: true))
            {
                var info = new RendererInfo
                {
                    renderer       = r,
                    materials      = r.sharedMaterials,
                    gpuInstancing  = r.sharedMaterials.Length > 0 && r.sharedMaterial != null && r.sharedMaterial.enableInstancing,
                    staticBatching = GameObjectUtility.GetStaticEditorFlags(r.gameObject).HasFlag(StaticEditorFlags.BatchingStatic),
                };

                Mesh mesh = null;
                if (r is MeshRenderer && r.GetComponent<MeshFilter>() is MeshFilter mf && mf.sharedMesh != null)
                    mesh = mf.sharedMesh;
                else if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null)
                    mesh = smr.sharedMesh;

                if (mesh != null)
                {
                    info.meshName     = mesh.name;
                    info.triangles    = mesh.triangles.Length / 3;
                    info.vertices     = mesh.vertexCount;
                    info.subMeshCount = mesh.subMeshCount;
                }
                else
                {
                    info.meshName     = r.GetType().Name;
                    info.subMeshCount = r.sharedMaterials.Length;
                }

                _renderers.Add(info);
            }

            foreach (var canvas in root.GetComponentsInChildren<Canvas>(includeInactive: true))
            {
                var ci = new CanvasInfo { canvas = canvas };
                foreach (var g in canvas.GetComponentsInChildren<Graphic>(true))
                {
                    ci.graphicCount++;
                    if (g.raycastTarget) ci.raycastCount++;
                }
                ci.buttonCount     = canvas.GetComponentsInChildren<Button>(true).Length;
                ci.inputFieldCount = canvas.GetComponentsInChildren<TMPro.TMP_InputField>(true).Length;
                ci.scrollbarCount  = canvas.GetComponentsInChildren<Scrollbar>(true).Length;
                _canvases.Add(ci);
            }

            foreach (var g in root.GetComponentsInChildren<Graphic>(includeInactive: true))
            {
                _graphics.Add(new GraphicInfo
                {
                    graphic       = g,
                    typeName      = g.GetType().Name,
                    raycastTarget = g.raycastTarget,
                    color         = g.color,
                });
            }

            foreach (var b in root.GetComponentsInChildren<OTTUICanvasBuilder>(includeInactive: true))
            {
                var layout = b.atlasLayout as OTTUIAtlasLayout;
                var vi     = new VRPhoneInfo { builder = b, layout = layout };
                if (layout != null)
                {
                    vi.screenCount = layout.screens?.Count ?? 0;
                    if (layout.screens != null)
                        foreach (var s in layout.screens)
                        {
                            vi.totalFrames        += s.frames?.Count ?? 0;
                            vi.totalInteractables += s.interactables?.Count ?? 0;
                        }
                }
                _vrPhones.Add(vi);
            }
        }

        // -- Draw sections -----------------------------------------------------

        private static readonly Color s_headerBg      = new Color(0.18f, 0.18f, 0.18f, 1f);
        private static readonly Color s_runtimeBg     = new Color(0.10f, 0.22f, 0.10f, 1f);
        private static readonly Color s_altRow        = new Color(0.24f, 0.24f, 0.24f, 0.3f);
        private static readonly Color s_warnColor     = new Color(1f,    0.75f, 0.2f,  1f);
        private static readonly Color s_okColor       = new Color(0.4f,  1f,    0.4f,  1f);
        private static readonly Color s_badColor      = new Color(1f,    0.4f,  0.4f,  1f);
        private static readonly Color s_inactiveColor = new Color(0.5f,  0.5f,  0.5f,  1f);

        private static readonly BindingFlags k_AllInstance =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // -- Target header ----------------------------------------------------

        private void DrawTargetHeader(GameObject target)
        {
            EditorGUILayout.Space(2);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Target:", EditorStyles.boldLabel, GUILayout.Width(50));
                if (GUILayout.Button(target.name, EditorStyles.linkLabel))
                    EditorGUIUtility.PingObject(target);
            }
            DrawHSeparator();
        }

        // -- Runtime section ---------------------------------------------------

        private void DrawRuntimeSection(GameObject root)
        {
            // Custom green header for play mode
            var headerRect = GUILayoutUtility.GetRect(0, 20, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(headerRect, s_runtimeBg);
            headerRect.x += 4;
            _foldRuntime = EditorGUI.Foldout(headerRect, _foldRuntime, "  Runtime State  [PLAY MODE]", true, EditorStyles.foldoutHeader);

            if (!_foldRuntime) return;

            // Collect unique (controller GameObject, builder) pairs -- deduplicate by GO
            // so two builders pointing at the same controller only draw one entry.
            var seen     = new HashSet<GameObject>();
            var pairs    = new List<(OTTUICanvasBuilder builder, Component ctrl)>();

            foreach (var b in root.GetComponentsInChildren<OTTUICanvasBuilder>(includeInactive: true))
            {
                var ctrl = b.targetScreenController;
                if (ctrl == null) continue;
                if (seen.Add(ctrl.gameObject))
                    pairs.Add((b, ctrl));
            }

            // Also catch any VRPhoneController not linked via a builder
            foreach (var comp in root.GetComponentsInChildren<Component>(includeInactive: true))
            {
                if (comp == null) continue;
                if (comp.GetType().Name != "VRPhoneController") continue;
                if (seen.Add(comp.gameObject))
                    pairs.Add((null, comp));
            }

            bool anyFound = pairs.Count > 0;
            foreach (var (b, ctrl) in pairs)
                DrawControllerRuntime(b, ctrl);

            if (!anyFound)
                EditorGUILayout.HelpBox("No VRPhoneController found (assign targetScreenController on the Canvas Builder).", MessageType.None);

            DrawMQTTManagerOverview();

            EditorGUILayout.Space(4);
        }

        private void DrawControllerRuntime(OTTUICanvasBuilder builder, Component ctrl)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                // -- Resolve the actual C# proxy -------------------------------
                // targetScreenController may point to a UdonBehaviour wrapper rather
                // than the C# UdonSharpBehaviour proxy, so reflection would miss all
                // fields. ResolveProxyByName walks the GO to find the real type.
                var reflComp = ResolveProxyByName(ctrl, "VRPhoneController") ?? ctrl;

                // -- Header ----------------------------------------------------
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("Controller:", EditorStyles.miniBoldLabel, GUILayout.Width(72));
                    if (GUILayout.Button(ctrl.gameObject.name, EditorStyles.linkLabel))
                        EditorGUIUtility.PingObject(ctrl.gameObject);
                    GUILayout.Label($"({reflComp.GetType().Name})", EditorStyles.miniLabel);
                }

                var type = reflComp.GetType();

                // Sync VM heap -> C# proxy fields so all ReflectBool/Int/String calls below
                // read live runtime values rather than stale serialized defaults.
                RefreshUdonProxy(reflComp, "_u_EditorRefreshState");

                // -- Screen & Frame ---------------------------------------------
                int  activeScreen = ReflectInt(reflComp, type, "editorActiveScreenIndex");
                int  activeFrame  = ReflectInt(reflComp, type, "editorActiveFrameIndex");
                int  syncScreen   = ReflectInt(reflComp, type, "_activeScreenIndexSynced");
                int  syncFrame    = ReflectInt(reflComp, type, "_activeFrameIndexSynced");
                var  screenNames  = ReflectField<string[]>(reflComp, type, "_screenNames");

                string screenLabel = NameFromArray(screenNames, activeScreen);
                string syncLabel   = NameFromArray(screenNames, syncScreen);
                bool   desynced    = syncScreen >= 0 && syncScreen != activeScreen;

                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("  Active screen:", EditorStyles.miniLabel, GUILayout.Width(100));
                    ColorLabel($"[{activeScreen}] {screenLabel}", s_okColor);
                    GUILayout.Label($"frame {activeFrame}", EditorStyles.miniLabel);
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("  Synced screen:", EditorStyles.miniLabel, GUILayout.Width(100));
                    ColorLabel($"[{syncScreen}] {syncLabel}", desynced ? s_warnColor : s_inactiveColor);
                    GUILayout.Label($"frame {syncFrame}", EditorStyles.miniLabel);
                    if (desynced) ColorLabel(" DESYNC", s_warnColor);
                }

                // -- UdonMQTT connection (read from the manager component) -----
                var mqttMgr = builder?.mqttManager != null
                    ? (ResolveProxyByName(builder.mqttManager, "UdonMQTTManager") ?? builder.mqttManager)
                    : null;
                if (mqttMgr != null)
                {
                    RefreshUdonProxy(mqttMgr, "_u_EditorRefreshState");
                    var mqttT     = mqttMgr.GetType();
                    bool online   = ReflectBool(mqttMgr, mqttT, "editorOnline");
                    bool connLost = ReflectBool(mqttMgr, mqttT, "editorConnectionLost");
                    bool keyDone  = ReflectBool(mqttMgr, mqttT, "editorKeyExchangeDone");
                    bool awaitPong= ReflectBool(mqttMgr, mqttT, "editorAwaitingPong");
                    bool mqttAuth = ReflectBool(mqttMgr, mqttT, "editorAuthorized");

                    EditorGUILayout.Space(2);
                    EditorGUILayout.LabelField("  UdonMQTT Manager:", EditorStyles.miniBoldLabel);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label("    Connected:", EditorStyles.miniLabel, GUILayout.Width(80));
                        if (connLost)
                            ColorLabel("LOST", s_badColor, 50);
                        else
                            ColorLabel(online ? "Online" : "Offline", online ? s_okColor : s_badColor, 50);

                        GUILayout.Label("  Auth:", EditorStyles.miniLabel, GUILayout.Width(38));
                        ColorLabel(mqttAuth ? "Yes" : "No", mqttAuth ? s_okColor : s_warnColor, 30);

                        GUILayout.Label("  Key:", EditorStyles.miniLabel, GUILayout.Width(32));
                        ColorLabel(keyDone ? "Done" : "Pending", keyDone ? s_okColor : s_warnColor, 50);

                        if (awaitPong) ColorLabel("  await pong", s_warnColor);
                    }
                }

                // -- Call & phone state ----------------------------------------
                bool authorized   = ReflectBool  (reflComp, type, "editorAuthorized");
                bool subscribed   = ReflectBool  (reflComp, type, "editorSubscribed");
                bool inCall       = ReflectBool  (reflComp, type, "editorInCall");
                bool incomingCall = ReflectBool  (reflComp, type, "editorIncomingCall");
                bool isRinging    = ReflectBool  (reflComp, type, "editorIsRinging");
                bool debugMode    = ReflectBool  (reflComp, type, "debugMode");

                EditorGUILayout.Space(2);
                using (new EditorGUILayout.HorizontalScope())
                {
                    // "authorized" here = the UdonMQTT Manager names this client as the bridge (3.1: no phone whitelist)
                    GUILayout.Label("  Bridge:", EditorStyles.miniLabel, GUILayout.Width(72));
                    ColorLabel(authorized ? "Yes" : "No", authorized ? s_okColor : s_warnColor, 30);

                    GUILayout.Label("  Subscribed:", EditorStyles.miniLabel, GUILayout.Width(70));
                    ColorLabel(subscribed ? "Yes" : "No", subscribed ? s_okColor : s_warnColor, 30);

                    GUILayout.Label("  Debug:", EditorStyles.miniLabel, GUILayout.Width(46));
                    ColorLabel(debugMode ? "On" : "Off", debugMode ? s_warnColor : s_inactiveColor);
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("  Call:", EditorStyles.miniLabel, GUILayout.Width(38));
                    ColorLabel(inCall ? "IN CALL" : "Idle", inCall ? s_okColor : s_inactiveColor, 55);

                    GUILayout.Label("  Incoming:", EditorStyles.miniLabel, GUILayout.Width(58));
                    ColorLabel(incomingCall ? "YES" : "No", incomingCall ? s_warnColor : s_inactiveColor, 35);

                    GUILayout.Label("  Ringing:", EditorStyles.miniLabel, GUILayout.Width(55));
                    ColorLabel(isRinging ? "YES" : "No", isRinging ? s_warnColor : s_inactiveColor);
                }

                // -- Bridge presence (3.2 / 3.3) -----------------------------------
                bool   bridgeOnline = ReflectBool(reflComp, type, "editorBridgeOnline");
                int    bridgeId     = ReflectInt (reflComp, type, "editorBridgePlayerId");
                string bridgeName   = "";
                string ownerName    = "";
                var    reflGo       = (reflComp as Component)?.gameObject;
                if (Application.isPlaying)
                {
                    var bp = bridgeId >= 0 ? VRC.SDKBase.VRCPlayerApi.GetPlayerById(bridgeId) : null;
                    if (VRC.SDKBase.Utilities.IsValid(bp)) bridgeName = bp.displayName;
                    var owner = reflGo != null ? VRC.SDKBase.Networking.GetOwner(reflGo) : null;
                    if (VRC.SDKBase.Utilities.IsValid(owner)) ownerName = owner.displayName;
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("  Bridge:", EditorStyles.miniLabel, GUILayout.Width(46));
                    ColorLabel(bridgeOnline ? "ONLINE " + (bridgeName.Length > 0 ? bridgeName : "#" + bridgeId) : "offline", bridgeOnline ? s_okColor : s_warnColor, 160);
                    GUILayout.Label("  Owner:", EditorStyles.miniLabel, GUILayout.Width(44));
                    ColorLabel(ownerName.Length > 0 ? ownerName : "-", s_inactiveColor);
                }
                // -- MQTT Topics & Data -----------------------------------------
                string publishTopic = ReflectString(reflComp, type, "editorMqttPublishTopic");
                string stateTopic   = ReflectString(reflComp, type, "editorMqttStateTopic");
                string mqttData     = ReflectString(reflComp, type, "mqttData");

                if (!string.IsNullOrEmpty(publishTopic))
                {
                    EditorGUILayout.Space(2);
                    EditorGUILayout.LabelField("  MQTT Topics:", EditorStyles.miniBoldLabel);
                    GUILayout.Label($"    Publish: {publishTopic}", EditorStyles.miniLabel);
                    GUILayout.Label($"    State:   {stateTopic}",   EditorStyles.miniLabel);
                }

                if (!string.IsNullOrEmpty(mqttData))
                {
                    EditorGUILayout.Space(2);
                    EditorGUILayout.LabelField("  Last MQTT payload:", EditorStyles.miniBoldLabel);
                    // Truncate long payloads so they fit
                    var display = mqttData.Length > 220 ? mqttData[..220] + "..." : mqttData;
                    EditorGUILayout.LabelField(display, EditorStyles.wordWrappedMiniLabel);
                }

                // -- Screen Groups ----------------------------------------------
                var screenGroups = ReflectField<GameObject[]>(reflComp, type, "_screenGroups");
                if (screenGroups != null && screenGroups.Length > 0)
                {
                    EditorGUILayout.Space(2);
                    EditorGUILayout.LabelField("  Screen Groups:", EditorStyles.miniBoldLabel);
                    for (int i = 0; i < screenGroups.Length; i++)
                    {
                        var sg = screenGroups[i];
                        if (sg == null) continue;
                        bool active = sg.activeInHierarchy;
                        string label = NameFromArray(screenNames, i);
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            GUILayout.Space(12);
                            ColorLabel(active ? "*" : "o", active ? s_okColor : s_inactiveColor, 14);
                            if (GUILayout.Button($"[{i}] {label}", EditorStyles.linkLabel, GUILayout.Width(180)))
                                EditorGUIUtility.PingObject(sg);
                            ColorLabel(active ? "active" : "inactive", active ? s_okColor : s_inactiveColor);
                        }
                    }
                }

                // -- Render Quad Material Property Block ------------------------
                if (builder?.renderQuadRenderer != null)
                    DrawMpbState(builder.renderQuadRenderer);
            }
        }

        private void DrawMpbState(Renderer r)
        {
            _tmpMpb ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(_tmpMpb);

            EditorGUILayout.Space(2);
            EditorGUILayout.LabelField("  Render Quad MPB:", EditorStyles.miniBoldLabel);

            // _MainTex_ST: xy = tiling, zw = offset -- this is the atlas UV the shader is currently showing
            var st          = _tmpMpb.GetVector("_MainTex_ST");
            bool invertOn   = _tmpMpb.GetFloat("_InvertEnable") > 0.5f;
            var  invertRect = _tmpMpb.GetVector("_InvertRect");

            GUILayout.Label($"    Atlas UV -- tiling: ({st.x:F4}, {st.y:F4})  offset: ({st.z:F4}, {st.w:F4})", EditorStyles.miniLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("    Invert flash:", EditorStyles.miniLabel, GUILayout.Width(90));
                ColorLabel(invertOn ? "ON" : "off", invertOn ? s_warnColor : s_inactiveColor, 30);
                if (invertOn)
                    GUILayout.Label($"rect ({invertRect.x:F3}, {invertRect.y:F3}, {invertRect.z:F3}, {invertRect.w:F3})", EditorStyles.miniLabel);
            }
        }

        // -- UdonMQTT Manager overview -----------------------------------------

        private void DrawMQTTManagerOverview()
        {
            // Collect unique UdonMQTTManager C# proxy instances.
            // In editor play mode UdonSharp runs the C# proxy directly; we use
            // ReflectBool/Float/String on the proxy -- not GetProgramVariable on
            // the UdonBehaviour (that only works when the Udon VM is running).
            var managers = new List<Component>(); // C# proxy instances
            var seenGOs  = new HashSet<GameObject>();

            // Prefer managers linked via builders (direct reference in the inspector)
            foreach (var b in _vrPhones)
            {
                var mgr = b.builder.mqttManager;
                if (mgr == null) continue;
                if (!seenGOs.Add(mgr.gameObject)) continue;
                // Resolve to the C# proxy (type name "UdonMQTTManager") on the same GO.
                var proxy = ResolveProxyByName(mgr, "UdonMQTTManager") ?? mgr;
                managers.Add(proxy);
            }

            // Scene-wide fallback: FindObjectsByType returns the C# proxy MonoBehaviours
            // directly when UdonSharp is in editor play mode.
            foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mb == null) continue;
                if (mb.GetType().Name != "UdonMQTTManager") continue;
                if (!seenGOs.Add(mb.gameObject)) continue;
                managers.Add(mb);
            }

            _foldMqttMgr = DrawFoldoutHeader($"UdonMQTT Manager  ({managers.Count})", _foldMqttMgr);

            if (!_foldMqttMgr) return;

            // -- Editor Driver (broker-side) -----------------------------------
            var dt = DriverType;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Editor Driver  (broker connection)", EditorStyles.miniBoldLabel);

                if (dt == null)
                {
                    ColorLabel("  UdonMQTTEditorDriver not found in loaded assemblies", s_warnColor);
                }
                else
                {
                    // ConnectionState enum: Disconnected / Connecting / Connected / Reconnecting
                    var stateProp  = dt.GetProperty("State", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                    var stateVal   = stateProp?.GetValue(null);
                    string stateStr = stateVal?.ToString() ?? "?";
                    bool isConnected   = stateStr == "Connected";
                    bool isConnecting  = stateStr is "Connecting" or "Reconnecting";

                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label("  Broker state:", EditorStyles.miniLabel, GUILayout.Width(90));
                        ColorLabel(stateStr,
                            isConnected  ? s_okColor :
                            isConnecting ? s_warnColor : s_badColor);
                    }

                    // Reconnect attempt + deadline
                    int    reconnectAttempt = ReflectStaticInt(dt,    "_reconnectAttempt");
                    double reconnectAt      = ReflectStaticDouble(dt, "_reconnectAt");
                    if (reconnectAttempt > 0 || isConnecting)
                    {
                        double secsUntil = reconnectAt - System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            GUILayout.Label("  Reconnect:", EditorStyles.miniLabel, GUILayout.Width(90));
                            ColorLabel($"attempt #{reconnectAttempt}", s_warnColor, 90);
                            if (secsUntil > 0)
                                GUILayout.Label($"in {secsUntil:F1}s", EditorStyles.miniLabel);
                        }
                    }

                    // Flap test
                    var flapProp  = dt.GetProperty("FlapActive", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                    var dropsProp = dt.GetProperty("FlapDropsLeft", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                    bool flapActive  = flapProp  != null && (bool)flapProp.GetValue(null);
                    int  dropsLeft   = dropsProp != null ? (int)dropsProp.GetValue(null) : 0;
                    if (flapActive)
                    {
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            ColorLabel("  Flap test active", s_warnColor, 130);
                            GUILayout.Label($"{dropsLeft} drops left", EditorStyles.miniLabel);
                        }
                    }

                    // Blackhole
                    bool blackhole      = ReflectStaticBool(dt, "_blackholeActive");
                    int  blackholeDrop  = ReflectStaticInt(dt,  "_blackholeDropCount");
                    if (blackhole)
                        ColorLabel($"  Blackhole active -- {blackholeDrop} msgs dropped", s_warnColor);

                    // Ping suppression
                    var suppressProp = dt.GetProperty("SuppressPingUntil",    BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                    var suppressDropProp = dt.GetProperty("SuppressPingDropCount", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                    double suppressUntil = suppressProp     != null ? (double)suppressProp.GetValue(null)     : -1;
                    int    suppressDrops = suppressDropProp != null ? (int)suppressDropProp.GetValue(null)    : 0;
                    double now = System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
                    bool pingsSuppressed = suppressUntil < 0 || suppressUntil > now;
                    if (pingsSuppressed && suppressDrops > 0)
                        ColorLabel($"  Ping suppressed -- {suppressDrops} dropped", s_warnColor);
                }
            }

            // -- Per-manager Udon state ----------------------------------------
            if (managers.Count == 0)
            {
                EditorGUILayout.HelpBox("No UdonMQTTManager component found in scene.", MessageType.None);
                return;
            }

            foreach (var mgr in managers)
            {
                var t = mgr.GetType();
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField("Udon Manager:", EditorStyles.miniBoldLabel, GUILayout.Width(95));
                        if (GUILayout.Button(mgr.gameObject.name, EditorStyles.linkLabel))
                            EditorGUIUtility.PingObject(mgr.gameObject);
                    }

                    // CopyUdonToProxy syncs the live VM heap into the C# proxy fields so
                    // ReflectBool/Float/Int can read runtime values without GetProgramVariable.
                    RefreshUdonProxy(mgr, "_u_EditorRefreshState");

                    bool online      = ReflectBool (mgr, t, "editorOnline");
                    bool connLost    = ReflectBool (mgr, t, "editorConnectionLost");
                    bool authd       = ReflectBool (mgr, t, "editorAuthorized");
                    bool keyDone     = ReflectBool (mgr, t, "editorKeyExchangeDone");
                    bool awaitPong   = ReflectBool (mgr, t, "editorAwaitingPong");
                    bool debugMode   = ReflectBool (mgr, t, "debugMode");
                    float pingAge    = ReflectFloat(mgr, t, "editorSecondsSinceLastPing");
                    float pongAge    = ReflectFloat(mgr, t, "editorSecondsSinceAwaitingPong");

                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label("  Udon online:", EditorStyles.miniLabel, GUILayout.Width(90));
                        if (connLost)
                            ColorLabel("LOST", s_badColor, 50);
                        else
                            ColorLabel(online ? "Online" : "Offline", online ? s_okColor : s_badColor, 50);

                        GUILayout.Label("  Auth:", EditorStyles.miniLabel, GUILayout.Width(38));
                        ColorLabel(authd ? "Yes" : "No", authd ? s_okColor : s_warnColor, 28);

                        GUILayout.Label("  Debug:", EditorStyles.miniLabel, GUILayout.Width(46));
                        ColorLabel(debugMode ? "On" : "Off", debugMode ? s_warnColor : s_inactiveColor);
                    }

                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label("  Key exchange:", EditorStyles.miniLabel, GUILayout.Width(90));
                        ColorLabel(keyDone ? "Done" : "Pending", keyDone ? s_okColor : s_warnColor, 55);

                        GUILayout.Label("  Ping age:", EditorStyles.miniLabel, GUILayout.Width(62));
                        ColorLabel($"{pingAge:F1}s", pingAge > 10f ? s_warnColor : s_inactiveColor, 38);

                        if (awaitPong)
                            ColorLabel($"  awaiting pong ({pongAge:F1}s)", s_warnColor);
                    }

                    string topicPrefix = ReflectString(mgr, t, "managerTopicPrefix");
                    string worldId     = ReflectString(mgr, t, "managerWorldId");
                    if (!string.IsNullOrEmpty(topicPrefix))
                        GUILayout.Label($"  Topic prefix: {topicPrefix}    World ID: {worldId}", EditorStyles.miniLabel);

                    // Requesters
                    var requestersRaw = ReflectRaw(mgr, t, "connectionRequesters") as System.Array;
                    if (requestersRaw != null && requestersRaw.Length > 0)
                    {
                        EditorGUILayout.Space(2);
                        EditorGUILayout.LabelField("  Requesters:", EditorStyles.miniBoldLabel);
                        for (int i = 0; i < requestersRaw.Length; i++)
                        {
                            var req = requestersRaw.GetValue(i) as Component;
                            if (req == null) continue;
                            using (new EditorGUILayout.HorizontalScope())
                            {
                                GUILayout.Space(12);
                                ColorLabel($"[{i}]", s_inactiveColor, 22);
                                if (GUILayout.Button(req.gameObject.name, EditorStyles.linkLabel, GUILayout.Width(160)))
                                    EditorGUIUtility.PingObject(req.gameObject);
                            }
                        }
                    }
                }
            }
        }

        // -- Profiler section --------------------------------------------------

        private void DrawProfilerSection()
        {
            _foldProfiler = DrawFoldoutHeader("Profiler  [live]", _foldProfiler);
            if (!_foldProfiler) return;

            // -- Frametime values ----------------------------------------------
            float mainMs   = _recMainThread.Valid   ? _recMainThread.LastValue   * 1e-6f : 0f;
            float renderMs = _recRenderThread.Valid  ? _recRenderThread.LastValue  * 1e-6f : 0f;
            float gpuMs    = _recGpuFrame.Valid      ? _recGpuFrame.LastValue      * 1e-6f : 0f;
            float fps      = mainMs > 0f ? 1000f / mainMs : 0f;

            // Compute sparkline stats over the ring buffer
            float sparkMin = float.MaxValue, sparkMax = 0f, sparkSum = 0f;
            int   sparkCount = 0;
            for (int i = 0; i < k_SparklineSize; i++)
            {
                float v = _frametimeHistory[i];
                if (v <= 0f) continue;
                sparkMin  = Mathf.Min(sparkMin, v);
                sparkMax  = Mathf.Max(sparkMax, v);
                sparkSum += v;
                sparkCount++;
            }
            float sparkAvg = sparkCount > 0 ? sparkSum / sparkCount : 0f;
            if (sparkMin == float.MaxValue) sparkMin = 0f;

            // -- Frametime numbers ---------------------------------------------
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Frame Time", EditorStyles.miniBoldLabel);

                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("  Main Thread:", EditorStyles.miniLabel, GUILayout.Width(90));
                    ColorLabel($"{mainMs:F2} ms", FrametimeColor(mainMs), 65);
                    GUILayout.Label($"({fps:F1} FPS)", EditorStyles.miniLabel);
                }

                if (renderMs > 0f)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label("  Render Thread:", EditorStyles.miniLabel, GUILayout.Width(90));
                        ColorLabel($"{renderMs:F2} ms", FrametimeColor(renderMs));
                    }
                }

                if (gpuMs > 0f)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label("  GPU:", EditorStyles.miniLabel, GUILayout.Width(90));
                        ColorLabel($"{gpuMs:F2} ms", FrametimeColor(gpuMs));
                    }
                }

                if (sparkCount > 0)
                    GUILayout.Label($"  Last {sparkCount} samples -- avg: {sparkAvg:F2} ms   min: {sparkMin:F2}   max: {sparkMax:F2}", EditorStyles.miniLabel);
            }

            // -- Sparkline graph -----------------------------------------------
            const int graphH = 48;
            var graphRect = GUILayoutUtility.GetRect(0, graphH, GUILayout.ExpandWidth(true));
            graphRect = EditorGUI.IndentedRect(graphRect);

            // Background
            EditorGUI.DrawRect(graphRect, new Color(0.1f, 0.1f, 0.1f, 1f));

            if (sparkMax > 0f)
            {
                // Target lines at 33ms (30fps) and 16.6ms (60fps)
                DrawSparklineHLine(graphRect, 16.6f, sparkMax, new Color(0.3f, 0.8f, 0.3f, 0.5f));
                DrawSparklineHLine(graphRect, 33.3f, sparkMax, new Color(0.8f, 0.5f, 0.1f, 0.5f));

                // Bars -- walk ring buffer in chronological order
                float barW = graphRect.width / k_SparklineSize;
                for (int i = 0; i < k_SparklineSize; i++)
                {
                    int   idx = (_frametimeHead + i) % k_SparklineSize;
                    float v   = _frametimeHistory[idx];
                    if (v <= 0f) continue;

                    float norm    = Mathf.Clamp01(v / Mathf.Max(sparkMax, 33.4f));
                    float barH    = norm * graphRect.height;
                    var   barRect = new Rect(
                        graphRect.x + i * barW,
                        graphRect.yMax - barH,
                        Mathf.Max(barW - 1f, 1f),
                        barH);

                    EditorGUI.DrawRect(barRect, FrametimeColor(v));
                }

                // Labels
                var style = new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = new Color(0.7f, 0.7f, 0.7f) } };
                GUI.Label(new Rect(graphRect.x + 2, graphRect.y + 1,            80, 12), $"{sparkMax:F1} ms",  style);
                GUI.Label(new Rect(graphRect.x + 2, graphRect.yMax - 13,        80, 12), "0 ms",               style);
                GUI.Label(new Rect(graphRect.xMax - 42, graphRect.yMax - 13,    40, 12), "now ->",              style);
            }

            EditorGUILayout.Space(2);

            // -- Rendering counters --------------------------------------------
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Rendering", EditorStyles.miniBoldLabel);

                long drawCalls = _recDrawCalls.Valid ? _recDrawCalls.LastValue : -1;
                long batches   = _recBatches.Valid   ? _recBatches.LastValue   : -1;
                long setPass   = _recSetPass.Valid   ? _recSetPass.LastValue   : -1;
                long tris      = _recTris.Valid      ? _recTris.LastValue      : -1;
                long verts     = _recVerts.Valid     ? _recVerts.LastValue     : -1;

                DrawProfilerRow("  Draw Calls:",    drawCalls >= 0 ? drawCalls.ToString()         : "--", drawCalls > 100 ? s_warnColor : s_okColor);
                DrawProfilerRow("  Batches:",       batches   >= 0 ? batches.ToString()           : "--", s_okColor);
                DrawProfilerRow("  SetPass Calls:", setPass   >= 0 ? setPass.ToString()           : "--", setPass > 50 ? s_warnColor : s_okColor);
                DrawProfilerRow("  Triangles:",     tris      >= 0 ? $"{tris:N0}"                 : "--", s_inactiveColor);
                DrawProfilerRow("  Vertices:",      verts     >= 0 ? $"{verts:N0}"                : "--", s_inactiveColor);
            }

            // -- Memory --------------------------------------------------------
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Memory", EditorStyles.miniBoldLabel);

                long gcAlloc  = _recGcAlloc.Valid  ? _recGcAlloc.LastValue  : -1;
                long totalMem = _recTotalMem.Valid  ? _recTotalMem.LastValue : -1;

                DrawProfilerRow("  GC Alloc/frame:", gcAlloc  >= 0 ? FormatBytes(gcAlloc)  : "--", gcAlloc > 0 ? s_warnColor : s_okColor);
                DrawProfilerRow("  Total Used:",     totalMem >= 0 ? FormatBytes(totalMem) : "--", s_inactiveColor);
            }

            EditorGUILayout.Space(4);
        }

        private static Color FrametimeColor(float ms)
        {
            if (ms <= 16.7f) return s_okColor;
            if (ms <= 33.3f) return s_warnColor;
            return s_badColor;
        }

        private static void DrawSparklineHLine(Rect graph, float ms, float maxMs, Color col)
        {
            float norm = Mathf.Clamp01(ms / Mathf.Max(maxMs, 33.4f));
            float y    = graph.yMax - norm * graph.height;
            EditorGUI.DrawRect(new Rect(graph.x, y, graph.width, 1f), col);
        }

        private static void DrawProfilerRow(string label, string value, Color valueColor)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(label, EditorStyles.miniLabel, GUILayout.Width(110));
                ColorLabel(value, valueColor);
            }
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes < 1024)         return $"{bytes} B";
            if (bytes < 1024 * 1024)  return $"{bytes / 1024.0:F1} KB";
            return                           $"{bytes / (1024.0 * 1024.0):F1} MB";
        }

        // -- Other sections ----------------------------------------------------

        private void DrawRenderersSection()
        {
            _foldRenderers = DrawFoldoutHeader($"Renderers & Draw Calls  ({_renderers.Count} renderers)", _foldRenderers);
            if (!_foldRenderers) return;

            if (_renderers.Count == 0)
            {
                EditorGUILayout.HelpBox("No Renderers found.", MessageType.None);
                return;
            }

            int rawDC = 0, tris = 0, verts = 0;
            foreach (var r in _renderers) { rawDC += r.subMeshCount; tris += r.triangles; verts += r.vertices; }

            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField($"Raw draw calls (no batching): {rawDC}", EditorStyles.miniLabel);
                EditorGUILayout.LabelField($"Tris: {tris:N0}  Verts: {verts:N0}", EditorStyles.miniLabel);
            }

            DrawColumnHeader("Object", "Mesh", "Tris", "SubMeshes", "Instancing", "StaticBatch");

            for (int i = 0; i < _renderers.Count; i++)
            {
                var ri = _renderers[i];
                if (i % 2 == 1) DrawAltRowBg();
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(ri.renderer.gameObject.name, EditorStyles.linkLabel, GUILayout.Width(130)))
                        EditorGUIUtility.PingObject(ri.renderer.gameObject);
                    GUILayout.Label(ri.meshName,             EditorStyles.miniLabel, GUILayout.Width(110));
                    GUILayout.Label(ri.triangles.ToString(), EditorStyles.miniLabel, GUILayout.Width(55));
                    ColorLabel(ri.subMeshCount.ToString(), ri.subMeshCount > 1 ? s_warnColor : s_okColor, 65);
                    ColorLabel(ri.gpuInstancing  ? "Yes" : "No", ri.gpuInstancing  ? s_okColor : s_altRow, 65);
                    ColorLabel(ri.staticBatching ? "Yes" : "No", ri.staticBatching ? s_okColor : s_altRow, 70);
                }

                if (ri.materials != null)
                    foreach (var mat in ri.materials)
                    {
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            GUILayout.Space(14);
                            GUILayout.Label("  mat:", EditorStyles.miniLabel, GUILayout.Width(32));
                            if (mat != null && GUILayout.Button(mat.name, EditorStyles.linkLabel, GUILayout.Width(180)))
                                EditorGUIUtility.PingObject(mat);
                            else if (mat == null)
                                ColorLabel("(missing)", s_badColor, 120);
                            if (mat != null)
                                GUILayout.Label(mat.shader?.name ?? "?", EditorStyles.miniLabel);
                        }
                    }
            }
            EditorGUILayout.Space(4);
        }

        private void DrawCanvasSection()
        {
            _foldCanvas = DrawFoldoutHeader($"Canvas & UI  ({_canvases.Count} canvases, {_graphics.Count} graphics)", _foldCanvas);
            if (!_foldCanvas) return;

            if (_canvases.Count == 0)
            {
                EditorGUILayout.HelpBox("No Canvases found.", MessageType.None);
            }
            else
            {
                foreach (var ci in _canvases)
                {
                    using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                    {
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            if (GUILayout.Button(ci.canvas.gameObject.name, EditorStyles.linkLabel, GUILayout.Width(180)))
                                EditorGUIUtility.PingObject(ci.canvas.gameObject);
                            GUILayout.Label($"Mode: {ci.canvas.renderMode}", EditorStyles.miniLabel);
                        }
                        if (ci.canvas.renderMode == RenderMode.WorldSpace)
                        {
                            var rt = ci.canvas.GetComponent<RectTransform>();
                            if (rt != null)
                                GUILayout.Label($"  Size: {rt.sizeDelta.x:F1} x {rt.sizeDelta.y:F1} units", EditorStyles.miniLabel);
                        }
                        GUILayout.Label($"  Graphics: {ci.graphicCount}  |  Raycast targets: {ci.raycastCount}  |  Buttons: {ci.buttonCount}  |  InputFields: {ci.inputFieldCount}  |  Scrollbars: {ci.scrollbarCount}", EditorStyles.miniLabel);
                    }
                }
            }

            if (_graphics.Count > 0)
            {
                EditorGUILayout.Space(2);
                EditorGUILayout.LabelField("Graphic Detail", EditorStyles.miniBoldLabel);
                DrawColumnHeader("Object", "Type", "Raycast");

                for (int i = 0; i < _graphics.Count; i++)
                {
                    var gi = _graphics[i];
                    if (i % 2 == 1) DrawAltRowBg();
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button(gi.graphic.gameObject.name, EditorStyles.linkLabel, GUILayout.Width(150)))
                            EditorGUIUtility.PingObject(gi.graphic.gameObject);
                        GUILayout.Label(gi.typeName, EditorStyles.miniLabel, GUILayout.Width(80));
                        ColorLabel(gi.raycastTarget ? "Yes" : "No", gi.raycastTarget ? s_okColor : Color.gray, 55);
                    }
                }
            }
            EditorGUILayout.Space(4);
        }

        private void DrawVRPhoneSection()
        {
            _foldVRPhone = DrawFoldoutHeader($"VR Phone Components  ({_vrPhones.Count} builders)", _foldVRPhone);
            if (!_foldVRPhone) return;

            if (_vrPhones.Count == 0)
            {
                EditorGUILayout.HelpBox("No OTTUICanvasBuilder components found.", MessageType.None);
                return;
            }

            foreach (var vi in _vrPhones)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField("Builder:", EditorStyles.miniBoldLabel, GUILayout.Width(55));
                        if (GUILayout.Button(vi.builder.gameObject.name, EditorStyles.linkLabel))
                            EditorGUIUtility.PingObject(vi.builder.gameObject);
                    }

                    var b = vi.builder;

                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label("  Layout:", EditorStyles.miniLabel, GUILayout.Width(60));
                        if (vi.layout != null)
                        {
                            if (GUILayout.Button(vi.layout.name, EditorStyles.linkLabel))
                                EditorGUIUtility.PingObject(vi.layout);
                            GUILayout.Label($"({vi.screenCount} screens, {vi.totalFrames} frames, {vi.totalInteractables} interactables)", EditorStyles.miniLabel);
                        }
                        else ColorLabel(b.atlasLayout != null ? "Wrong type" : "NOT ASSIGNED", s_badColor, 120);
                    }

                    DrawRefRow("  Render Quad:", b.renderQuadRenderer);
                    DrawRefRow("  Canvas Root:", b.canvasRoot != null ? b.canvasRoot.gameObject : null, b.canvasRoot == null ? "(auto-find)" : null);
                    DrawRefRow("  Screen Ctrl:", b.targetScreenController);

                    GUILayout.Label($"  Canvas offset: {b.canvasForwardOffsetMeters * 1000f:F2} mm   UI units/m: {b.uiUnitsPerMeter}", EditorStyles.miniLabel);

                    if (b.connectionId >= 0)
                        GUILayout.Label($"  MQTT -- connId: {b.connectionId}  prefix: {b.mqttTopicPrefix}", EditorStyles.miniLabel);

                    if (vi.layout?.screens != null && vi.layout.screens.Count > 0)
                    {
                        EditorGUILayout.Space(2);
                        EditorGUILayout.LabelField("  Screens:", EditorStyles.miniBoldLabel);
                        foreach (var s in vi.layout.screens)
                        {
                            int btns = 0, inputs = 0, outputs = 0, scrolls = 0;
                            if (s.interactables != null)
                                foreach (var it in s.interactables)
                                    switch (it.type)
                                    {
                                        case OTTUIAtlasLayout.Interactable.InteractableType.Button:           btns++;    break;
                                        case OTTUIAtlasLayout.Interactable.InteractableType.InputField:       inputs++;  break;
                                        case OTTUIAtlasLayout.Interactable.InteractableType.OutputField:      outputs++; break;
                                        case OTTUIAtlasLayout.Interactable.InteractableType.ScrollVertical:
                                        case OTTUIAtlasLayout.Interactable.InteractableType.ScrollHorizontal: scrolls++; break;
                                    }
                            GUILayout.Label($"    * {s.name}  --  {s.frames?.Count ?? 0} frame(s)  |  {btns} btn  {inputs} input  {outputs} output  {scrolls} scroll", EditorStyles.miniLabel);
                        }
                    }
                }
            }
            EditorGUILayout.Space(4);
        }

        private void DrawHierarchySection()
        {
            _foldHierarchy = DrawFoldoutHeader("Hierarchy Stats", _foldHierarchy);
            if (!_foldHierarchy) return;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                var s = _stats;
                GUILayout.Label($"GameObjects:  {s.totalObjects}  (active: {s.activeObjects})", EditorStyles.miniLabel);
                GUILayout.Label($"Components:   {s.totalComponents}", EditorStyles.miniLabel);
                GUILayout.Label($"Renderers:    {s.rendererCount}", EditorStyles.miniLabel);
                GUILayout.Label($"Canvases:     {s.canvasCount}", EditorStyles.miniLabel);
                GUILayout.Label($"Images:       {s.imageCount}", EditorStyles.miniLabel);
                GUILayout.Label($"Buttons:      {s.buttonCount}", EditorStyles.miniLabel);
                GUILayout.Label($"VR Builders:  {s.vrPhoneBuilderCount}", EditorStyles.miniLabel);
            }
            EditorGUILayout.Space(4);
        }

        // -- Reflection helpers -------------------------------------------------
        // All instance helpers try field first, then property -- this lets us read
        // both plain private fields AND the Editor_* properties added to UdonMQTTManager.

        private static object ReflectRaw(object obj, System.Type type, string name)
        {
            var fi = type.GetField(name, k_AllInstance)
                  ?? type.BaseType?.GetField(name, k_AllInstance);
            if (fi != null) return fi.GetValue(obj);
            var pi = type.GetProperty(name, k_AllInstance)
                  ?? type.BaseType?.GetProperty(name, k_AllInstance);
            return pi?.GetValue(obj);
        }

        private static T ReflectField<T>(object obj, System.Type type, string fieldName) where T : class
            => ReflectRaw(obj, type, fieldName) as T;

        private static int ReflectInt(object obj, System.Type type, string fieldName)
        {
            var v = ReflectRaw(obj, type, fieldName);
            return v is int i ? i : -1;
        }

        private static bool ReflectBool(object obj, System.Type type, string fieldName)
        {
            var v = ReflectRaw(obj, type, fieldName);
            return v is bool b && b;
        }

        private static string ReflectString(object obj, System.Type type, string fieldName)
            => ReflectRaw(obj, type, fieldName) as string ?? "";

        private static float ReflectFloat(object obj, System.Type type, string fieldName)
        {
            var v = ReflectRaw(obj, type, fieldName);
            return v is float f ? f : 0f;
        }

        // Static field helpers for editor-only driver types
        private static bool ReflectStaticBool(System.Type type, string field)
        {
            var fi = type.GetField(field, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            return fi != null && (bool)fi.GetValue(null);
        }

        private static int ReflectStaticInt(System.Type type, string field)
        {
            var fi = type.GetField(field, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            return fi != null ? (int)fi.GetValue(null) : 0;
        }

        private static double ReflectStaticDouble(System.Type type, string field)
        {
            var fi = type.GetField(field, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            return fi != null ? (double)fi.GetValue(null) : 0.0;
        }

        // Walk components on the same GO to find the C# UdonSharpBehaviour proxy
        // when the stored reference is a UdonBehaviour wrapper.
        private static Component ResolveProxyByName(Component comp, string typeName)
        {
            if (comp.GetType().Name == typeName) return comp;
            foreach (var c in comp.gameObject.GetComponents<Component>())
                if (c != null && c.GetType().Name == typeName) return c;
            return null;
        }

        // -- UdonBehaviour VM helpers -------------------------------------------
        // Live runtime state lives in the Udon VM heap (same mechanism as the driver).
        // We find the UdonBehaviour on the GO, SendCustomEvent to trigger the snapshot,
        // then GetProgramVariable to read the public editor* fields back out.

        private static Component GetUdonBehaviour(GameObject go)
        {
            foreach (var c in go.GetComponents<Component>())
                if (c != null && c.GetType().Name == "UdonBehaviour") return c;
            return null;
        }

        // GetProgramVariable is non-functional in UdonSharp 2.x editor play mode.
        // Use UdonSharpEditorUtility.CopyUdonToProxy(proxy) instead -- it reads
        // from the VM's internal heap and writes live values into the C# proxy fields.
        private static MethodInfo _sendCustomEventMI;
        private static MethodInfo _copyUdonToProxyMI;

        private static void EnsureUdonSharpMethods(Component ub)
        {
            if (_sendCustomEventMI == null && ub != null)
                _sendCustomEventMI = ub.GetType().GetMethod("SendCustomEvent",
                    BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(string) }, null);

            if (_copyUdonToProxyMI != null) return;
            foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType("UdonSharpEditor.UdonSharpEditorUtility");
                if (t == null) continue;
                // Find the single-argument overload CopyUdonToProxy(UdonSharpBehaviour)
                foreach (var mi in t.GetMethods(BindingFlags.Public | BindingFlags.Static))
                {
                    if (mi.Name != "CopyUdonToProxy") continue;
                    var parms = mi.GetParameters();
                    if (parms.Length == 1) { _copyUdonToProxyMI = mi; break; }
                }
                if (_copyUdonToProxyMI != null) break;
            }
        }

        /// <summary>
        /// Triggers the snapshot event in the Udon VM, then copies the VM heap
        /// into the C# proxy so that ReflectBool/Float/Int can read live values.
        /// </summary>
        private static void RefreshUdonProxy(Component proxy, string snapshotEvent = null)
        {
            if (proxy == null) return;
            var ub = GetUdonBehaviour(proxy.gameObject);
            EnsureUdonSharpMethods(ub);

            // Ask the VM to copy private->public editor* snapshot fields
            if (ub != null && snapshotEvent != null)
                try { _sendCustomEventMI?.Invoke(ub, new object[] { snapshotEvent }); } catch { }

            // Sync VM heap -> C# proxy fields
            try { _copyUdonToProxyMI?.Invoke(null, new object[] { proxy }); } catch { }
        }



        private static string NameFromArray(string[] names, int index)
        {
            if (names == null || index < 0 || index >= names.Length) return "";
            return names[index];
        }

        // -- GUI helpers --------------------------------------------------------

        private static bool DrawFoldoutHeader(string label, bool state)
        {
            var rect = GUILayoutUtility.GetRect(0, 20, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(rect, s_headerBg);
            rect.x += 4;
            return EditorGUI.Foldout(rect, state, label, true, EditorStyles.foldoutHeader);
        }

        private static void DrawHSeparator()
        {
            var r = GUILayoutUtility.GetRect(0, 1, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(r, new Color(0.1f, 0.1f, 0.1f, 1f));
        }

        private static void DrawAltRowBg()
        {
            var rect = GUILayoutUtility.GetRect(0, EditorGUIUtility.singleLineHeight, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(rect, s_altRow);
            GUILayout.Space(-EditorGUIUtility.singleLineHeight);
        }

        private static void DrawColumnHeader(params string[] cols)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                bool first = true;
                foreach (var c in cols)
                {
                    if (first) { GUILayout.Label(c, EditorStyles.miniBoldLabel, GUILayout.Width(130)); first = false; }
                    else GUILayout.Label(c, EditorStyles.miniBoldLabel);
                }
            }
        }

        private static void ColorLabel(string text, Color col, float width = 0)
        {
            var old = GUI.color;
            GUI.color = col;
            if (width > 0) GUILayout.Label(text, EditorStyles.miniLabel, GUILayout.Width(width));
            else           GUILayout.Label(text, EditorStyles.miniLabel);
            GUI.color = old;
        }

        private static void DrawRefRow(string label, UnityEngine.Object obj, string fallback = null)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(label, EditorStyles.miniLabel, GUILayout.Width(90));
                if (obj != null)
                {
                    if (GUILayout.Button(obj.name, EditorStyles.linkLabel))
                        EditorGUIUtility.PingObject(obj);
                }
                else if (fallback != null)
                    ColorLabel(fallback, Color.gray, 120);
                else
                    ColorLabel("NOT ASSIGNED", s_badColor, 120);
            }
        }
    }
}
